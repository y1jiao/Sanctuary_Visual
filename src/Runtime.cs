using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace MSModKit
{
    /// <summary>
    /// 游戏内的 mod 运行时。由补丁工具注入到 Monster.Awake / Monster.CalculateBaseStats 的开头。
    /// 刻意不引用 Assembly-CSharp，全部走反射，避免循环引用与版本耦合。
    /// 任何异常都被吞掉并记录，绝不把游戏搞崩。
    ///
    /// 两类修改：
    ///   1) 怪物五围：改写 Monster 的 baseStats / lightShift / darkShift 结构体
    ///   2) 组件字段：按类型名找到「技能效果 / 被动技能」组件，改写其数值字段
    /// </summary>
    public static class Hooks
    {
        private static List<ModDef> _mods;
        private static string _root;
        private static string _logPath;
        private static string _statusPath;
        private static int _applied;
        private static readonly HashSet<string> _seen = new HashSet<string>();
        private static readonly List<string> _errors = new List<string>();

        private const BindingFlags F =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly ConditionalWeakTable<object, object> _live =
            new ConditionalWeakTable<object, object>();

        private sealed class Snap { public object bs, ls, ds; }
        private static readonly ConditionalWeakTable<object, Snap> _snap =
            new ConditionalWeakTable<object, Snap>();

        // 组件补丁相关
        private sealed class CompRule
        {
            public string type;
            public string skill;        // 非空 = 只改这个技能预制体上的组件
            public FieldChange[] fields;
        }
        private static List<CompRule> _compRules;
        private static bool _compDone;
        private static readonly Dictionary<Type, object[]> _compCache = new Dictionary<Type, object[]>();
        private static readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>();
        private static readonly ConditionalWeakTable<object, Dictionary<string, object>> _compOrig =
            new ConditionalWeakTable<object, Dictionary<string, object>>();

        // 技能树换技能
        private static List<SwapDef> _swaps;
        private static Dictionary<string, object> _skillIndex;
        // 树的身份证缓存：第 1 层被换掉之后 name 会变，必须记住最初的身份
        private static readonly Dictionary<int, string> _treeIds = new Dictionary<int, string>();
        // 整棵树的内容指纹缓存（同上，换过之后内容就变了）
        private static readonly Dictionary<int, string> _treeSigs = new Dictionary<int, string>();
        // 光/暗转化
        private static List<ShiftDef> _shifts;
        private static bool _shiftIdxDone;
        // 必杀技
        private static List<UltDef> _ults;
        private static int _swapLog;   // 逐条日志限流，随机打乱后可能有几千条
        // 换技能按「树的指纹」建索引：规则可能上万条，逐条遍历太慢
        private static Dictionary<string, List<SwapDef>> _swapBySig;
        private static List<SwapDef> _swapNoSig;
        // 全局扫描次数：预制体分批加载，前几次多扫几遍
        private static int _scans;
        // 条目诊断最多打几条，避免刷屏
        private static int _entryDiag;
        // 每只怪的诊断最多打几只
        private static int _monLog;
        // 正在导出原版数据：此时不允许应用任何 mod
        private static bool _dumping;

        // ---------------- 初始化 ----------------
        private static void EnsureLoaded()
        {
            if (_mods != null) return;
            _mods = new List<ModDef>();
            _compRules = new List<CompRule>();
            _swaps = new List<SwapDef>();
            _shifts = new List<ShiftDef>();
            _ults = new List<UltDef>();
            _shiftIdxDone = false;
            _treeIds.Clear();
            _treeSigs.Clear();
            _monLog = 0;
            _entryDiag = 0;
            _scans = 0;
            try
            {
                var gameRoot = Path.GetDirectoryName(Application.dataPath);
                _root = Path.Combine(gameRoot, "MSModKit");
                _logPath = Path.Combine(_root, "last_run.log");
                _statusPath = Path.Combine(_root, "status.txt");
                var modDir = Path.Combine(_root, "mods");
                Directory.CreateDirectory(modDir);
                Log("mods 目录: " + modDir + " | 存在=" + Directory.Exists(modDir) +
                    " | json=" + Directory.GetFiles(modDir, "*.json").Length);

                foreach (var f in Directory.GetFiles(modDir, "*.json"))
                {
                    try
                    {
                        var txt = File.ReadAllText(f, Encoding.UTF8);
                        var m = ParseMod(txt);
                        if (m == null || m.rules == null || m.rules.Length == 0)
                        {
                            _errors.Add(Path.GetFileName(f) + ": 内容为空或没有 rules");
                            continue;
                        }
                        if (string.IsNullOrEmpty(m.name)) m.name = Path.GetFileNameWithoutExtension(f);
                        _mods.Add(m);
                        foreach (var r in m.rules)
                        {
                            if (r == null) continue;
                            if (!string.IsNullOrEmpty(r.component) && r.fields != null && r.fields.Length > 0)
                                _compRules.Add(new CompRule { type = r.component, fields = r.fields });
                            // 技能树规则：只改指定技能预制体上的组件
                            if (r.treeSwap != null)
                                foreach (var sw in r.treeSwap)
                                    if (sw != null && !string.IsNullOrEmpty(sw.to)) _swaps.Add(sw);
                            // 光/暗转化
                            if (r.shift != null)
                                foreach (var sh in r.shift)
                                    if (sh != null && !string.IsNullOrEmpty(sh.to)) _shifts.Add(sh);
                            // 必杀技
                            if (r.ult != null)
                                foreach (var u in r.ult)
                                    if (u != null && !string.IsNullOrEmpty(u.to)) _ults.Add(u);
                            if (!string.IsNullOrEmpty(r.skill) && r.fields != null)
                            {
                                foreach (var fc in r.fields)
                                {
                                    if (fc == null || string.IsNullOrEmpty(fc.component)) continue;
                                    _compRules.Add(new CompRule
                                    {
                                        type = fc.component,
                                        skill = r.skill,
                                        fields = new[] { fc },
                                    });
                                }
                            }
                        }
                        Log("读取 mod: " + m.name + " (" + m.rules.Length + " 条规则)");
                    }
                    catch (Exception e) { _errors.Add(Path.GetFileName(f) + ": 解析失败 " + e.Message); }
                }
                // 换技能规则按指纹分桶，避免每棵树都去遍历上万条
                _swapBySig = new Dictionary<string, List<SwapDef>>(StringComparer.Ordinal);
                _swapNoSig = new List<SwapDef>();
                foreach (var sw in _swaps)
                {
                    if (!string.IsNullOrEmpty(sw.sig))
                    {
                        List<SwapDef> lst;
                        if (!_swapBySig.TryGetValue(sw.sig, out lst))
                        {
                            lst = new List<SwapDef>();
                            _swapBySig[sw.sig] = lst;
                        }
                        lst.Add(sw);
                    }
                    else _swapNoSig.Add(sw);
                }

                Log("载入 mod 数量: " + _mods.Count + "，组件规则: " + _compRules.Count +
                    "，换技能: " + _swaps.Count + "，必杀技: " + _ults.Count);
            }
            catch (Exception e) { _errors.Add("初始化失败: " + e.Message); }
        }

        // ---------------- 注入点 ----------------
        /// <summary>游戏启动时调用一次：提前应用技能/被动补丁，并留下运行痕迹</summary>
        public static void OnBoot(object ctrl)
        {
            try
            {
                EnsureLoaded();

                // 导出数据时必须拍「原版」。如果这时还在打 mod，
                // 导出来的就是改过的技能树，工具里的数据会跟着一起错乱。
                bool dumping = false;
                try
                {
                    dumping = _root != null && File.Exists(Path.Combine(_root, "dump_request.txt"));
                }
                catch { }

                if (dumping)
                {
                    _dumping = true;
                    Log("检测到导出请求：本次不应用任何 mod，保证导出的是原版数据");
                }
                else
                {
                    ApplyComponents();
                    ApplyTreeSwaps();
                    ApplyShiftAll();
                    ApplyUltAll();
                }

                Log("OnBoot 已执行，组件规则 " + (_compRules == null ? 0 : _compRules.Count) + " 条");
                WriteStatus();
                Dumper.MaybeRun(_root);   // 只有存在 dump_request.txt 时才动作
            }
            catch (Exception e) { SafeError(e); }
        }

        public static void OnAwake(object m)
        {
            try
            {
                EnsureLoaded();
                if (_dumping) return;     // 导出原版数据期间不碰任何东西
                ApplyComponents();
                ApplyTreeSwaps();
                ApplyTreeSwapsUnder(m);
                ApplyShiftUnder(m);
                ApplyUltUnder(m);
                if (m == null) return;
                _live.GetValue(m, _ => new object());
                Apply(m);
            }
            catch (Exception e) { SafeError(e); }
        }

        public static void OnCalc(object m)
        {
            try
            {
                if (m == null || _live == null) return;
                object dummy;
                if (!_live.TryGetValue(m, out dummy)) return;   // 预制体：跳过
                EnsureLoaded();
                Apply(m);
            }
            catch (Exception e) { SafeError(e); }
        }

        // ---------------- 组件字段补丁 ----------------
        private static void ApplyComponents()
        {
            if (_compDone || _compRules == null || _compRules.Count == 0) return;
            _compDone = true;

            foreach (var r in _compRules)
            {
                try
                {
                    var t = ResolveType(r.type);
                    if (t == null) { _errors.Add("找不到组件类型: " + r.type); continue; }

                    object[] objs;
                    if (!_compCache.TryGetValue(t, out objs))
                    {
                        objs = Resources.FindObjectsOfTypeAll(t);
                        _compCache[t] = objs;
                    }
                    if (objs == null || objs.Length == 0) continue;

                    int touched = 0;
                    foreach (var o in objs)
                    {
                        if (o == null) continue;
                        // 技能规则：只处理挂在目标技能预制体上的那一个
                        if (r.skill != null)
                        {
                            var c0 = o as Component;
                            if (c0 == null || c0.gameObject.name != r.skill) continue;
                        }
                        var orig = _compOrig.GetValue(o, _ => new Dictionary<string, object>());
                        bool any = false;
                        foreach (var fc in r.fields)
                        {
                            if (fc == null || string.IsNullOrEmpty(fc.field)) continue;
                            var f = t.GetField(fc.field, F);
                            if (f == null) { _errors.Add(r.type + " 没有字段 " + fc.field); continue; }
                            if (f.FieldType != typeof(int) && f.FieldType != typeof(float)) continue;

                            object cur;
                            if (!orig.TryGetValue(fc.field, out cur))
                            {
                                cur = f.GetValue(o);
                                orig[fc.field] = cur;
                            }
                            double baseVal = Convert.ToDouble(cur);
                            double v;
                            switch ((fc.op ?? "mul").Trim().ToLowerInvariant())
                            {
                                case "set": v = fc.value; break;
                                case "add": v = baseVal + fc.value; break;
                                case "sub": v = baseVal - fc.value; break;
                                default: v = baseVal * (double)fc.value; break;
                            }
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (f.FieldType == typeof(int))
                            {
                                if (v < int.MinValue) v = int.MinValue;
                                if (v > int.MaxValue) v = int.MaxValue;
                                f.SetValue(o, (int)Math.Round(v));
                            }
                            else
                            {
                                f.SetValue(o, (float)v);
                            }
                            any = true;
                        }
                        if (any) touched++;
                    }
                    if (touched > 0)
                    {
                        _applied += touched;
                        var tag = r.skill != null ? "技能:" + r.skill : "组件:" + r.type;
                        if (_seen.Add(tag)) Log("已修改" + (r.skill != null ? "技能 " : "组件 ") +
                            (r.skill ?? r.type) + " ×" + touched);
                    }
                }
                catch (Exception e) { _errors.Add("组件 " + r.type + " 失败: " + e.Message); }
            }
            WriteStatus();
        }

        // ---------------- 技能树换技能 ----------------
        /// <summary>
        /// 把技能树上某个节点换成另一个技能。改的是技能树里的 TierNSkills 列表，
        /// 所以游戏之后实例化出来的怪物都会拿到换过的版本。
        /// 开机时先扫一遍场上已有的技能树；每只怪 Awake 时再单独补一次，
        /// 因为怪物的预制体是分批加载的，一次扫不全。
        /// </summary>
        private static void ApplyTreeSwaps()
        {
            if (_swaps == null || _swaps.Count == 0) return;
            // 预制体是分批加载的，所以开局前几次多扫几遍；之后靠每只怪 Awake 时单独补
            if (_scans >= 12) return;
            _scans++;

            var tTree = ResolveType("SkillTree");
            if (tTree == null) { _errors.Add("换技能失败：找不到 SkillTree"); return; }

            object[] trees;
            try { trees = Resources.FindObjectsOfTypeAll(tTree); }
            catch (Exception e) { _errors.Add("找技能树失败: " + e.Message); return; }
            if (trees == null) return;

            BuildSkillIndex(trees);

            int hit = 0;
            foreach (var t in trees)
            {
                if (t == null) continue;
                hit += ApplyOne(t, TreeIdOf(t), TreeSigOf(t));
            }
            if (hit > 0)
            {
                _applied += hit;
                Log("换技能：本轮命中 " + hit + " 处，累计 " + DoneSwapCount() + "/" + _swaps.Count);
                WriteStatus();
            }
        }

        /// <summary>针对某一只具体的怪，把它身下的技能树都补一遍（处理运行时实例）</summary>
        private static void ApplyTreeSwapsUnder(object monster)
        {
            // 注意：这里不能因为「全部规则都打过了」就跳过。
            // 开局扫到的是预制体库里的实例，玩家存档里的怪是之后才实例化的新对象，
            // 那些新对象必须单独再打一遍，否则界面上看不到任何变化。
            if (_swaps == null || _swaps.Count == 0) return;
            var mc = monster as Component;
            if (mc == null) return;
            var tTree = ResolveType("SkillTree");
            if (tTree == null) return;

            object[] trees;
            try { trees = mc.GetComponentsInChildren(tTree); }
            catch { return; }
            if (trees == null || trees.Length == 0) return;

            BuildSkillIndex(trees);

            int hit = 0;
            int matched = 0, withEntries = 0;
            foreach (var t in trees)
            {
                if (t == null) continue;
                string tid = TreeIdOf(t);
                string sig = TreeSigOf(t);
                foreach (var r in _swaps)
                {
                    bool ok = !string.IsNullOrEmpty(r.sig) ? r.sig == sig
                            : !string.IsNullOrEmpty(r.tree) ? r.tree == tid
                            : SameName(r.monster, tid);
                    if (ok) { matched++; break; }
                }
                var ents = ReadField(t, "Tier1SkillEntries") as System.Collections.IList;
                if (ents != null && ents.Count > 0) withEntries++;

                hit += ApplyOne(t, tid, sig);
            }

            // 前几只怪打一条诊断，方便确认存档里的实例到底有没有被补到
            if (_monLog < 8)
            {
                _monLog++;
                Log("怪物 " + (ReadString(monster, "Name") ?? "?") + "：树 " + trees.Length +
                    " 棵，规则命中 " + matched + " 棵，有条目 " + withEntries + " 棵，改动 " + hit + " 处");
            }

            if (hit > 0)
            {
                _applied += hit;
                Log("怪物 " + (ReadString(monster, "Name") ?? "?") + "：补打 " + trees.Length +
                    " 棵技能树，换 " + hit + " 处");
                WriteStatus();
            }
        }

        /// <summary>
        /// 光/暗转化：改的是 SkillManager 上的 LightSkill / DarkSkill 两个 GameObject 引用。
        /// 这两个技能不在技能树里，所以还要单独把它们登记进技能索引，否则按名字找不到。
        /// </summary>
        private static void ApplyShiftUnder(object monster)
        {
            if (_shifts == null || _shifts.Count == 0) return;
            var mc = monster as Component;
            if (mc == null) return;
            var tSm = ResolveType("SkillManager");
            if (tSm == null) return;

            object sm = null;
            try { sm = mc.GetComponent(tSm); } catch { }
            if (sm == null) return;

            BuildShiftIndex();
            ApplyShiftOne(sm);
        }

        /// <summary>
        /// 开局把所有 SkillManager 扫一遍。转化被动挂在怪物预制体上，
        /// 改预制体就能传给之后实例化出来的怪，和换技能是同一个道理。
        /// </summary>
        private static void ApplyShiftAll()
        {
            if (_shifts == null || _shifts.Count == 0) return;
            var tSm = ResolveType("SkillManager");
            if (tSm == null) return;
            BuildShiftIndex();

            object[] sms;
            try { sms = Resources.FindObjectsOfTypeAll(tSm); } catch { return; }
            if (sms == null) return;

            int hit = 0;
            foreach (var sm in sms)
            {
                if (sm == null) continue;
                hit += ApplyShiftOne(sm);
            }
            if (hit > 0) { _applied += hit; WriteStatus(); }
        }

        /// <summary>返回实际改了几处</summary>
        private static int ApplyShiftOne(object sm)
        {
            var c = sm as Component;
            if (c == null) return 0;
            string go = c.gameObject.name;
            int n = 0;

            foreach (var r in _shifts)
            {
                if (!SameName(r.monster, go)) continue;
                bool dark = string.Equals(r.kind, "dark", StringComparison.OrdinalIgnoreCase);
                string field = dark ? "DarkSkill" : "LightSkill";

                object target;
                if (_skillIndex == null || !_skillIndex.TryGetValue(r.to, out target) || target == null)
                {
                    if (_errors.Count < 30) _errors.Add("找不到转化技能: " + r.to);
                    continue;
                }
                var tg = target as GameObject;
                if (tg == null) continue;

                var cur = ReadField(sm, field) as GameObject;
                r.applied = true;
                if (cur == tg) continue;                 // 已经换过了
                WriteField(sm, field, tg);
                n++;
                Log("已替换转化: " + go + " " + (dark ? "黑暗" : "光明") +
                    " " + (cur == null ? "?" : cur.name) + " -> " + r.to);
            }
            return n;
        }

        /// <summary>把每只怪的光/暗转化技能登记进技能索引（只做一次）</summary>
        private static void BuildShiftIndex()
        {
            if (_shiftIdxDone) return;
            _shiftIdxDone = true;
            try
            {
                var tSm = ResolveType("SkillManager");
                if (tSm == null) return;
                if (_skillIndex == null)
                    _skillIndex = new Dictionary<string, object>(StringComparer.Ordinal);

                var sms = Resources.FindObjectsOfTypeAll(tSm);
                foreach (var sm in sms)
                {
                    if (sm == null) continue;
                    AddSkillGo(ReadField(sm, "LightSkill") as GameObject);
                    AddSkillGo(ReadField(sm, "DarkSkill") as GameObject);
                }
            }
            catch { }
        }

        /// <summary>必杀技不在技能树里，也要登记进索引，否则按名字找不到</summary>
        private static void BuildUltIndex()
        {
            try
            {
                var tSm = ResolveType("SkillManager");
                if (tSm == null) return;
                if (_skillIndex == null)
                    _skillIndex = new Dictionary<string, object>(StringComparer.Ordinal);
                var sms = Resources.FindObjectsOfTypeAll(tSm);
                foreach (var sm in sms)
                {
                    if (sm == null) continue;
                    var l = ReadField(sm, "Ultimates") as System.Collections.IList;
                    if (l == null) continue;
                    for (int i = 0; i < l.Count; i++) AddSkillGo(l[i] as GameObject);
                }
            }
            catch { }
        }

        private static void ApplyUltUnder(object monster)
        {
            if (_ults == null || _ults.Count == 0) return;
            var mc = monster as Component;
            if (mc == null) return;
            var tSm = ResolveType("SkillManager");
            if (tSm == null) return;
            object sm = null;
            try { sm = mc.GetComponent(tSm); } catch { }
            if (sm == null) return;
            BuildUltIndex();
            ApplyUltOne(sm);
        }

        private static void ApplyUltAll()
        {
            if (_ults == null || _ults.Count == 0) return;
            var tSm = ResolveType("SkillManager");
            if (tSm == null) return;
            BuildUltIndex();
            object[] sms;
            try { sms = Resources.FindObjectsOfTypeAll(tSm); } catch { return; }
            if (sms == null) return;
            int hit = 0;
            foreach (var sm in sms) { if (sm == null) continue; hit += ApplyUltOne(sm); }
            if (hit > 0) { _applied += hit; WriteStatus(); }
        }

        private static int ApplyUltOne(object sm)
        {
            var c = sm as Component;
            if (c == null) return 0;
            string go = c.gameObject.name;
            int n = 0;
            foreach (var r in _ults)
            {
                if (!SameName(r.monster, go)) continue;
                var list = ReadField(sm, "Ultimates") as System.Collections.IList;
                if (list == null || r.index < 0 || r.index >= list.Count) continue;

                object target;
                if (_skillIndex == null || !_skillIndex.TryGetValue(r.to, out target) || target == null)
                {
                    if (_errors.Count < 30) _errors.Add("找不到必杀技: " + r.to);
                    continue;
                }
                var tg = target as GameObject;
                if (tg == null) continue;

                var cur = list[r.index] as GameObject;
                r.applied = true;
                if (cur == tg) continue;
                list[r.index] = tg;
                n++;
                Log("已替换必杀技: " + go + " #" + (r.index + 1) + " " +
                    (cur == null ? "?" : cur.name) + " -> " + r.to);
            }
            return n;
        }

        private static void AddSkillGo(GameObject g)
        {
            if (g == null || _skillIndex == null) return;
            if (!_skillIndex.ContainsKey(g.name)) _skillIndex[g.name] = g;
        }

        private static int ApplyOne(object tree, string treeId, string sig)
        {
            if (string.IsNullOrEmpty(treeId)) return 0;

            // 命中这棵树的规则：同指纹的一桶 + 没有指纹的旧规则
            List<SwapDef> bucket = null;
            if (_swapBySig != null && !string.IsNullOrEmpty(sig)) _swapBySig.TryGetValue(sig, out bucket);
            if ((bucket == null || bucket.Count == 0) &&
                (_swapNoSig == null || _swapNoSig.Count == 0)) return 0;

            int n = 0;
            n += ApplyBucket(tree, treeId, bucket);
            n += ApplyBucket(tree, treeId, _swapNoSig);
            return n;
        }

        private static int ApplyBucket(object tree, string treeId, List<SwapDef> rules)
        {
            if (rules == null) return 0;
            int n = 0;
            foreach (var r in rules)
            {
                if (string.IsNullOrEmpty(r.sig))
                {
                    if (!string.IsNullOrEmpty(r.tree))
                    {
                        if (r.tree != treeId) continue;
                    }
                    else if (!SameName(r.monster, treeId)) continue;
                }

                var list = ReadField(tree, "Tier" + r.tier + "Skills") as System.Collections.IList;
                if (list == null || r.index < 0 || r.index >= list.Count)
                {
                    if (_errors.Count < 30)
                        _errors.Add("技能树位置无效: " + treeId + " 第" + r.tier + "层 #" + r.index);
                    r.applied = true;   // 位置不存在，不再重试
                    continue;
                }
                object goObj;
                if (_skillIndex == null || !_skillIndex.TryGetValue(r.to, out goObj) || goObj == null)
                {
                    if (_errors.Count < 30) _errors.Add("找不到技能: " + r.to);
                    continue;           // 技能还没加载到，下次再试
                }
                var go = goObj as GameObject;
                if (go == null) continue;

                r.applied = true;
                var before = list[r.index] as GameObject;
                if (before == go)
                {
                    // 这棵树上已经换过了（可能上一轮就打过），只补条目，不重复记日志
                    PatchEntry(tree, r.tier, r.index, null, go);
                    continue;
                }

                list[r.index] = go;
                bool entryOk = PatchEntry(tree, r.tier, r.index, before, go);
                n++;
                if (_swapLog < 60)
                {
                    _swapLog++;
                    Log("已替换技能树: " + treeId + " 第" + r.tier + "层 #" + (r.index + 1) +
                        " " + (before == null ? "?" : before.name) + " -> " + r.to +
                        (entryOk ? "" : "（条目未找到）"));
                }
                if (!entryOk && _entryDiag < 4)
                {
                    _entryDiag++;
                    var ents = ReadField(tree, "Tier" + r.tier + "SkillEntries") as System.Collections.IList;
                    Log("  诊断 " + treeId + "：skills=" + (list == null ? "null" : list.Count.ToString()) +
                        " entries=" + (ents == null ? "null" : ents.Count.ToString()) +
                        " 请求位置=" + r.index);
                }
            }
            return n;
        }

        /// <summary>
        /// SkillTree 里有两套并列数据：TierNSkills 是 GameObject 列表，
        /// TierNSkillEntries 是 SkillTreeEntry 列表（里面存的是 BaseSkill 组件）。
        /// 技能树界面渲染走的是后者，所以两套都得换，只换一套界面上看不出变化。
        /// </summary>
        private static bool PatchEntry(object tree, int tier, int index, GameObject oldGo, GameObject go)
        {
            var entries = ReadField(tree, "Tier" + tier + "SkillEntries") as System.Collections.IList;
            if (entries == null || index < 0 || index >= entries.Count) return false;
            var entry = entries[index];
            if (entry == null) return false;

            var tBase = ResolveType("BaseSkill");
            if (tBase == null) return false;
            object comp = null;
            try { comp = go.GetComponent(tBase); } catch { }
            if (comp == null) return false;

            // 条目列表的顺序未必和 TierNSkills 一致，写错会把整棵树搞乱。
            // 只有当条目里存的正好是「被换掉的那个技能」时才写，对不上就宁可不写。
            if (oldGo != null)
            {
                object oldComp = null;
                try { oldComp = oldGo.GetComponent(tBase); } catch { }
                var curComp = ReadField(entry, "<Skill>k__BackingField");
                if (oldComp != null && curComp != null && !ReferenceEquals(curComp, oldComp))
                    return false;
            }

            WriteField(entry, "<Skill>k__BackingField", comp);
            return true;
        }

        /// <summary>
        /// 树的身份证 = 怪物名 + "/" + 第一个非空层的第一个技能。
        /// 只用来显示和记日志；真正定位靠 TreeSigOf 算出的内容指纹。
        /// </summary>
        private static string TreeIdOf(object tree)
        {
            int id = 0;
            try { var uo = tree as UnityEngine.Object; if (uo != null) id = uo.GetInstanceID(); }
            catch { }
            if (id != 0)
            {
                string cached;
                if (_treeIds.TryGetValue(id, out cached)) return cached;
            }

            string first = null;
            for (int tier = 1; tier <= 5 && first == null; tier++)
            {
                var l = ReadField(tree, "Tier" + tier + "Skills") as System.Collections.IList;
                if (l == null || l.Count == 0) continue;
                var g = l[0] as GameObject;
                if (g != null) first = g.name;
            }
            if (first == null) return null;

            string owner = OwnerOf(tree);
            string v = string.IsNullOrEmpty(owner) ? first : owner + "/" + first;

            if (id != 0) _treeIds[id] = v;
            return v;
        }

        /// <summary>
        /// 整棵树的内容指纹：5 层技能名按顺序拼起来再取哈希。
        /// 用它定位才不会串到别的怪的同名树上 —— 好几只怪共用同一个起手技能，
        /// 但后面几层的技能并不一样。空层也算进指纹，所以「不从第一行开始」的树同样能认。
        /// </summary>
        private static string TreeSigOf(object tree)
        {
            int id = 0;
            try { var uo = tree as UnityEngine.Object; if (uo != null) id = uo.GetInstanceID(); }
            catch { }
            if (id != 0 && _treeSigs.ContainsKey(id)) return _treeSigs[id];

            var sb = new StringBuilder();
            for (int tier = 1; tier <= 5; tier++)
            {
                var l = ReadField(tree, "Tier" + tier + "Skills") as System.Collections.IList;
                if (l != null)
                {
                    for (int i = 0; i < l.Count; i++)
                    {
                        var g = l[i] as GameObject;
                        if (i > 0) sb.Append('|');
                        if (g != null) sb.Append(g.name);
                    }
                }
                sb.Append('\n');
            }
            string sig = Fnv(sb.ToString());
            if (id != 0) _treeSigs[id] = sig;
            return sig;
        }

        private static string Fnv(string s)
        {
            uint h = 2166136261;
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619; }
            return h.ToString("x8");
        }

        /// <summary>往上找挂着 Monster 组件的那个对象，返回它的 GameObject 名字</summary>
        private static string OwnerOf(object treeComp)
        {
            try
            {
                var c = treeComp as Component;
                if (c == null) return null;
                var t = c.transform;
                int guard = 0;
                while (t != null && guard++ < 24)
                {
                    var m = t.GetComponent("Monster");
                    if (m != null) return ((Component)m).gameObject.name;
                    t = t.parent;
                }
            }
            catch { }
            return null;
        }

        private static void BuildSkillIndex(object[] trees)
        {
            if (_skillIndex == null) _skillIndex = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var t in trees)
            {
                if (t == null) continue;
                for (int tier = 1; tier <= 5; tier++)
                {
                    var list = ReadField(t, "Tier" + tier + "Skills") as System.Collections.IList;
                    if (list == null) continue;
                    foreach (var o in list)
                    {
                        var g = o as GameObject;
                        if (g == null) continue;
                        if (!_skillIndex.ContainsKey(g.name)) _skillIndex[g.name] = g;
                    }
                }
            }
        }

        private static bool AllSwapsDone()
        {
            foreach (var r in _swaps) if (!r.applied) return false;
            return true;
        }

        private static int DoneSwapCount()
        {
            int n = 0;
            foreach (var r in _swaps) if (r.applied) n++;
            return n;
        }

        private static Type ResolveType(string name)
        {
            Type t;
            if (_typeCache.TryGetValue(name, out t)) return t;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    t = asm.GetType(name, false);
                    if (t != null) { _typeCache[name] = t; return t; }
                }
                catch { }
            }
            _typeCache[name] = null;
            return null;
        }

        // ---------------- 怪物五围 ----------------
        private static void Apply(object m)
        {
            if (_mods == null || _mods.Count == 0) return;

            var name = ReadString(m, "Name");
            if (string.IsNullOrEmpty(name)) return;

            List<StatChange> changes = null;
            foreach (var mod in _mods)
            {
                if (mod.rules == null) continue;
                foreach (var r in mod.rules)
                {
                    if (r == null || r.stats == null) continue;
                    if (!Matches(r.monster, name)) continue;
                    if (changes == null) changes = new List<StatChange>();
                    changes.AddRange(r.stats);
                }
            }
            if (changes == null || changes.Count == 0) return;

            Snap snap;
            if (!_snap.TryGetValue(m, out snap))
            {
                snap = new Snap
                {
                    bs = ReadField(m, "baseStats"),
                    ls = ReadField(m, "lightShift"),
                    ds = ReadField(m, "darkShift"),
                };
                _snap.Add(m, snap);
            }

            WriteField(m, "baseStats", Modify(snap.bs, changes));
            if (snap.ls != null) WriteField(m, "lightShift", Modify(snap.ls, changes));
            if (snap.ds != null) WriteField(m, "darkShift", Modify(snap.ds, changes));

            _applied++;
            if (_seen.Add(name)) Log("已修改怪物: " + name);
            WriteStatus();
        }

        private static object Modify(object original, List<StatChange> changes)
        {
            if (original == null) return null;
            var t = original.GetType();
            var copy = Activator.CreateInstance(t);
            foreach (var f in t.GetFields(F))
            {
                if (f.FieldType != typeof(int)) continue;
                f.SetValue(copy, f.GetValue(original));
            }
            foreach (var c in changes)
            {
                if (c == null || string.IsNullOrEmpty(c.stat)) continue;
                var f = t.GetField(c.stat.Trim(), F);
                if (f == null || f.FieldType != typeof(int)) continue;
                int cur = (int)f.GetValue(copy);
                double v;
                switch ((c.op ?? "mul").Trim().ToLowerInvariant())
                {
                    case "set": v = c.value; break;
                    case "add": v = cur + c.value; break;
                    case "sub": v = cur - c.value; break;
                    default: v = cur * (double)c.value; break;
                }
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < 1) v = 1;
                if (v > int.MaxValue) v = int.MaxValue;
                f.SetValue(copy, (int)Math.Round(v));
            }
            return copy;
        }

        internal static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        internal static bool Matches(string rule, string actual)
        {
            if (string.IsNullOrEmpty(rule) || rule == "*") return true;
            var a = Norm(rule); var b = Norm(actual);
            if (a.Length == 0) return true;
            return a == b || (b.Length > 0 && (b.Contains(a) || a.Contains(b)));
        }

        /// <summary>
        /// 严格的怪物名匹配：归一化后必须相等（或只多一个 Unity 的 Clone 后缀）。
        /// Matches 里的 Contains 兜底会把 Blob 匹配到 TarBlob / IceBlob / KingBlob，
        /// 换转化、换技能这种「一改就出错」的场景必须用这个。
        /// </summary>
        internal static bool SameName(string rule, string actual)
        {
            if (string.IsNullOrEmpty(rule) || rule == "*") return true;
            var a = Norm(rule); var b = Norm(actual);
            if (a.Length == 0) return true;
            if (a == b) return true;
            if (b.Length > a.Length && b.StartsWith(a, StringComparison.Ordinal) &&
                b.Substring(a.Length) == "clone") return true;
            return false;
        }

        // ---------------- 反射小工具 ----------------
        private static object ReadField(object o, string n)
        {
            try
            {
                var f = o.GetType().GetField(n, F);
                return f == null ? null : f.GetValue(o);
            }
            catch { return null; }
        }

        private static void WriteField(object o, string n, object v)
        {
            if (v == null) return;
            try { o.GetType().GetField(n, F)?.SetValue(o, v); } catch { }
        }

        private static string ReadString(object o, string n)
        {
            try
            {
                var f = o.GetType().GetField(n, F);
                return f == null ? null : f.GetValue(o) as string;
            }
            catch { return null; }
        }

        // ---------------- 日志 / 状态 ----------------
        private static void Log(string msg)
        {
            try
            {
                if (_logPath == null) return;
                File.AppendAllText(_logPath,
                    DateTime.Now.ToString("HH:mm:ss") + "  " + msg + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private static void SafeError(Exception e)
        {
            try
            {
                if (_errors.Count < 40) _errors.Add(e.GetType().Name + ": " + e.Message);
            }
            catch { }
        }

        private static void WriteStatus()
        {
            try
            {
                if (_statusPath == null) return;
                var sb = new StringBuilder();
                sb.Append("time=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\n');
                sb.Append("mods=").Append(_mods == null ? 0 : _mods.Count).Append('\n');
                sb.Append("count=").Append(_applied).Append('\n');
                int i = 0;
                foreach (var s in _seen)
                {
                    if (i++ >= 80) break;
                    sb.Append("monster=").Append(s.Replace("\n", " ")).Append('\n');
                }
                for (int k = 0; k < _errors.Count && k < 20; k++)
                    sb.Append("error=").Append(_errors[k].Replace("\n", " ")).Append('\n');
                File.WriteAllText(_statusPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // ---------------- 规则解析（自带 JSON，不依赖 JsonUtility） ----------------
        private static ModDef ParseMod(string text)
        {
            var root = Json.Parse(text) as Dictionary<string, object>;
            if (root == null) return null;

            var m = new ModDef { id = Json.Str(root, "id"), name = Json.Str(root, "name") };
            var list = new List<RuleDef>();
            var rs = Json.Arr(root, "rules");
            if (rs != null)
            {
                foreach (var ro in rs)
                {
                    var rd = ro as Dictionary<string, object>;
                    if (rd == null) continue;
                    var rule = new RuleDef
                    {
                        monster = Json.Str(rd, "monster"),
                        component = Json.Str(rd, "component"),
                        skill = Json.Str(rd, "skill"),
                    };

                    var shs = Json.Arr(rd, "shift");
                    if (shs != null)
                    {
                        var shl = new List<ShiftDef>();
                        foreach (var so in shs)
                        {
                            var sd = so as Dictionary<string, object>;
                            if (sd == null) continue;
                            var to = Json.Str(sd, "to");
                            if (string.IsNullOrEmpty(to)) continue;
                            shl.Add(new ShiftDef
                            {
                                monster = Json.Str(sd, "monster"),
                                kind = Json.Str(sd, "kind") ?? "light",
                                to = to,
                            });
                        }
                        rule.shift = shl.ToArray();
                    }

                    var us = Json.Arr(rd, "ult");
                    if (us != null)
                    {
                        var ul = new List<UltDef>();
                        foreach (var uo in us)
                        {
                            var ud = uo as Dictionary<string, object>;
                            if (ud == null) continue;
                            var to = Json.Str(ud, "to");
                            if (string.IsNullOrEmpty(to)) continue;
                            ul.Add(new UltDef
                            {
                                monster = Json.Str(ud, "monster"),
                                index = (int)Json.Num(ud, "index", 0),
                                to = to,
                            });
                        }
                        rule.ult = ul.ToArray();
                    }

                    var sws = Json.Arr(rd, "treeSwap");
                    if (sws != null)
                    {
                        var sl2 = new List<SwapDef>();
                        foreach (var so in sws)
                        {
                            var sd = so as Dictionary<string, object>;
                            if (sd == null) continue;
                            sl2.Add(new SwapDef
                            {
                                monster = Json.Str(sd, "monster"),
                                tree = Json.Str(sd, "tree"),
                                sig = Json.Str(sd, "sig"),
                                tier = (int)Json.Num(sd, "tier", 1),
                                index = (int)Json.Num(sd, "index", 0),
                                to = Json.Str(sd, "to"),
                            });
                        }
                        rule.treeSwap = sl2.ToArray();
                    }

                    var stats = Json.Arr(rd, "stats");
                    if (stats != null)
                    {
                        var sl = new List<StatChange>();
                        foreach (var so in stats)
                        {
                            var sd = so as Dictionary<string, object>;
                            if (sd == null) continue;
                            sl.Add(new StatChange
                            {
                                stat = Json.Str(sd, "stat"),
                                op = Json.Str(sd, "op"),
                                value = (float)Json.Num(sd, "value", 1.0),
                            });
                        }
                        rule.stats = sl.ToArray();
                    }

                    var fields = Json.Arr(rd, "fields");
                    if (fields != null)
                    {
                        var fl = new List<FieldChange>();
                        foreach (var fo in fields)
                        {
                            var fd = fo as Dictionary<string, object>;
                            if (fd == null) continue;
                            fl.Add(new FieldChange
                            {
                                component = Json.Str(fd, "component"),
                                field = Json.Str(fd, "field"),
                                op = Json.Str(fd, "op"),
                                value = (float)Json.Num(fd, "value", 1.0),
                            });
                        }
                        rule.fields = fl.ToArray();
                    }
                    list.Add(rule);
                }
            }
            m.rules = list.ToArray();
            return m;
        }
    }

    /// <summary>极简 JSON 解析器：对象->Dictionary，数组->List，字符串->string，数字->double</summary>
    internal static class Json
    {
        public static object Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            int i = 0;
            return Value(s, ref i);
        }

        public static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v) && v is string) ? (string)v : null;
        }

        public static List<object> Arr(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v)) ? v as List<object> : null;
        }

        public static double Num(Dictionary<string, object> d, string k, double def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v is double) return (double)v;
            return def;
        }

        private static void Ws(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') { i++; continue; }
                break;
            }
        }

        private static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr2(s, ref i);
            if (c == '"') return Str2(s, ref i);
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return Number(s, ref i);
        }

        private static Dictionary<string, object> Obj(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; // {
            while (true)
            {
                Ws(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                var k = Str2(s, ref i);
                Ws(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                d[k ?? ""] = Value(s, ref i);
            }
            return d;
        }

        private static List<object> Arr2(string s, ref int i)
        {
            var list = new List<object>();
            i++; // [
            while (true)
            {
                Ws(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                list.Add(Value(s, ref i));
            }
            return list;
        }

        private static string Str2(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length || s[i] != '"') return null;
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.HexNumber,
                                    System.Globalization.CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }

        private static double Number(string s, ref int i)
        {
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') i++;
                else break;
            }
            double v;
            double.TryParse(s.Substring(start, i - start), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v);
            return v;
        }
    }

    [Serializable]
    public class ModDef
    {
        public string id;
        public string name;
        public RuleDef[] rules;
    }

    [Serializable]
    public class RuleDef
    {
        public string monster;      // 怪物规则
        public StatChange[] stats;
        public string component;    // 组件规则：类型名（影响所有同类组件）
        public string skill;        // 技能树规则：限定到某个技能预制体（gameObject 名）
        public SwapDef[] treeSwap;  // 技能树规则：把某个节点换成另一个技能
        public ShiftDef[] shift;    // 光/暗转化：换掉这只怪的转化被动
        public UltDef[] ult;        // 必杀技：换掉第 N 个必杀技
        public FieldChange[] fields;
    }

    [Serializable]
    public class UltDef
    {
        public string monster;      // 哪只怪
        public int index;           // 第几个必杀技（0 起）
        public string to;           // 换成哪个
        [NonSerialized] public bool applied;
    }

    [Serializable]
    public class ShiftDef
    {
        public string monster;      // 哪只怪
        public string kind;         // "light" 或 "dark"
        public string to;           // 换成哪个技能（技能预制体的名字）
        [NonSerialized] public bool applied;
    }

    [Serializable]
    public class SwapDef
    {
        public string monster;
        public string tree;     // 可读身份：怪物名/第 1 层第一个技能的名字（仅用于显示和兜底匹配）
        public string sig;      // 整棵树的内容指纹，真正用来唯一定位这棵树
        public int tier;
        public int index;
        public string to;
        [NonSerialized] public bool applied;
    }

    [Serializable]
    public class StatChange
    {
        public string stat;
        public string op;
        public float value;
    }

    [Serializable]
    public class FieldChange
    {
        public string component;    // 仅 skill 规则用：组件类型名
        public string field;
        public string op;
        public float value;
    }
}
