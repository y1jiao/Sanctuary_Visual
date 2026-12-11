using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace MSModKit
{
    /// <summary>
    /// 开发期数据导出器。只有在游戏目录下存在 MSModKit/dump_request.txt 时才会运行，
    /// 平时完全静默。用途：把「怪物 -> 技能树 -> 每个节点的技能」以及技能图标导出成
    /// JSON + PNG，供工具内置（打包时烤进 exe），这样用户端不需要再跑游戏。
    ///
    /// 全部走反射，因为 MSModKit.dll 不引用 Assembly-CSharp。
    /// </summary>
    internal static class Dumper
    {
        private const BindingFlags F =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        public static void MaybeRun(string root)
        {
            try
            {
                if (string.IsNullOrEmpty(root)) return;
                if (!File.Exists(Path.Combine(root, "dump_request.txt"))) return;

                var go = new GameObject("MSDumpRunner");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<DumpRunner>();
            }
            catch (Exception e)
            {
                try
                {
                    File.WriteAllText(Path.Combine(root, "dump_error.txt"), e.ToString(),
                        new UTF8Encoding(false));
                }
                catch { }
            }
        }

        internal static Type Resolve(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var t = asm.GetType(name, false);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        internal static object Field(object o, string n)
        {
            if (o == null) return null;
            try
            {
                var f = o.GetType().GetField(n, F);
                return f == null ? null : f.GetValue(o);
            }
            catch { return null; }
        }

        internal static string Str(object o, string n)
        {
            var v = Field(o, n);
            return v as string;
        }

        internal static int Int(object o, string n)
        {
            var v = Field(o, n);
            if (v == null) return 0;
            try { return Convert.ToInt32(v); } catch { return 0; }
        }

        internal static IList ListOf(object o, string n)
        {
            var v = Field(o, n);
            return v as IList;
        }

        /// <summary>沿 transform 父链找某个组件</summary>
        internal static object FindUp(Component c, Type t)
        {
            try
            {
                var tr = c.transform;
                for (int i = 0; i < 8 && tr != null; i++)
                {
                    var got = tr.GetComponent(t);
                    if (got != null) return got;
                    tr = tr.parent;
                }
            }
            catch { }
            return null;
        }

        internal static string Chain(Component c)
        {
            try
            {
                var sb = new StringBuilder();
                var tr = c == null ? null : c.transform;
                for (int i = 0; i < 6 && tr != null; i++)
                {
                    if (sb.Length > 0) sb.Append('<');
                    sb.Append(tr.gameObject.name);
                    tr = tr.parent;
                }
                return sb.ToString();
            }
            catch { return "?"; }
        }
    }

    /// <summary>协程宿主：等游戏把资源加载完再导出，避免拿到半截数据</summary>
    public class DumpRunner : MonoBehaviour
    {
        private void Start()
        {
            StartCoroutine(Work());
        }

        private IEnumerator Work()
        {
            var root = Path.Combine(Path.GetDirectoryName(Application.dataPath), "MSModKit");
            var outDir = Path.Combine(root, "dump");
            try { Directory.CreateDirectory(outDir); } catch { }

            object[] monsters = null;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                yield return new WaitForSeconds(6f);
                try
                {
                    var tMonster = Dumper.Resolve("Monster");
                    if (tMonster == null) continue;
                    monsters = Resources.FindObjectsOfTypeAll(tMonster);
                    if (monsters != null && monsters.Length >= 20) break;
                }
                catch { }
            }

            try { Build(monsters, outDir); }
            catch (Exception e)
            {
                try
                {
                    File.AppendAllText(Path.Combine(outDir, "error.txt"), e.ToString() + "\n",
                        new UTF8Encoding(false));
                }
                catch { }
            }

            try { File.Delete(Path.Combine(root, "dump_request.txt")); } catch { }
        }

        // ---------------------------------------------------------------- 主体
        private static readonly HashSet<string> SkipFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "TotalDamage", "CalculatedDamage", "CalculatedTotalDamage", "DamageDealt",
            "DamagePreview", "CurrentHit", "BaseAttackMultiplier", "CurrentHeal",
            "startedAnimElement", "timer", "checkedDeath", "executingQueue",
            "actionQueue", "Target", "Caster", "Timer", "ActionQueueCounter",
            "action", "monster", "targetCount", "currentSFX", "spawnCounter",
            "totalDistance", "dTimeAcc", "flashCounter", "counter",
            "scaleBeforeSlowdown", "shakeCount", "DurationTillCollapse",
        };

        private static void Build(object[] monsters, string outDir)
        {
            var tMonster = Dumper.Resolve("Monster");
            var tBaseSkill = Dumper.Resolve("BaseSkill");
            var tSkillTree = Dumper.Resolve("SkillTree");
            var wantIcons = !File.Exists(Path.Combine(outDir, "structure_only.txt"));

            var diag = new StringBuilder();
            int probeLeft = 4;   // 只探测前几只怪的立绘命名
            var sprite = new SpriteIndex();
            diag.Append("精灵索引=").Append(sprite.Count).Append(" 贴图=").Append(sprite.TexCount).Append('\n');

            object[] trees = tSkillTree == null ? new object[0] : Resources.FindObjectsOfTypeAll(tSkillTree);

            var skills = new Dictionary<string, string>(StringComparer.Ordinal);
            var skillOrder = new List<string>();
            var entries = new List<string>();
            int multiTree = 0, maxTrees = 0;

            if (monsters != null)
            {
                foreach (var mo in monsters)
                {
                    var comp = mo as Component;
                    if (comp == null) continue;

                    var goName = comp.gameObject.name;
                    var disp = Dumper.Str(mo, "Name");
                    if (string.IsNullOrEmpty(disp)) disp = goName;

                    // 把所有父链指向这只怪的 SkillTree 都收上来，按内容去重
                    var mine = new List<object>();
                    foreach (var t in trees)
                    {
                        var tc = t as Component;
                        if (tc == null) continue;
                        if (Dumper.FindUp(tc, tMonster) != mo) continue;
                        // 有的树不是从第 1 层开始的，第 1 层可能是空的，
                        // 所以要看 5 层里有没有任何一层有东西，不能只看第 1 层
                        bool any = false;
                        for (int tier = 1; tier <= 5 && !any; tier++)
                        {
                            var l = Dumper.ListOf(t, "Tier" + tier + "Skills");
                            if (l != null && l.Count > 0) any = true;
                        }
                        if (!any) continue;
                        mine.Add(t);
                    }
                    if (mine.Count == 0) continue;

                    var sigs = new HashSet<string>(StringComparer.Ordinal);
                    var treeJson = new List<string>();
                    foreach (var tree in mine)
                    {
                        var tiers = new List<string>();
                        var sig = new StringBuilder();
                        for (int tier = 1; tier <= 5; tier++)
                        {
                            // 空层要保留占位，否则后面的层号会整体前移，和游戏里的行对不上
                            var list = Dumper.ListOf(tree, "Tier" + tier + "Skills");
                            var keys = new List<string>();
                            if (list != null)
                            {
                                foreach (var el in list)
                                {
                                    var g = el as GameObject;
                                    if (g == null) continue;
                                    var key = Skill(g, tBaseSkill, sprite, skills, skillOrder);
                                    if (key != null) { keys.Add(Q(key)); sig.Append(key).Append('|'); }
                                }
                            }
                            tiers.Add("[" + string.Join(",", keys.ToArray()) + "]");
                            sig.Append('\n');
                        }
                        if (!sigs.Add(sig.ToString())) continue;   // 内容相同，忽略
                        treeJson.Add("[" + string.Join(",", tiers.ToArray()) + "]");
                    }
                    if (treeJson.Count == 0) continue;

                    if (treeJson.Count > 1) multiTree++;
                    if (treeJson.Count > maxTrees) maxTrees = treeJson.Count;

                    // 光/暗转化也要进技能表，否则工具里只能显示英文的内部名
                    var lightGo = ShiftGo(comp, "LightSkill");
                    var darkGo = ShiftGo(comp, "DarkSkill");
                    var lightKey = lightGo == null ? "" : (Skill(lightGo, tBaseSkill, sprite, skills, skillOrder) ?? "");
                    var darkKey = darkGo == null ? "" : (Skill(darkGo, tBaseSkill, sprite, skills, skillOrder) ?? "");

                    // 怪物立绘：精灵名就是怪物名，找不到就退到动画第 0 帧
                    var pic = sprite.PickPortrait(goName, disp);
                    if (!string.IsNullOrEmpty(pic)) sprite.Want(pic, "monster_" + goName);
                    if (probeLeft > 0)
                    {
                        probeLeft--;
                        diag.Append("立绘 ").Append(goName).Append(" -> ").Append(pic ?? "未找到")
                            .Append('\n');
                    }

                    // 必杀技：SkillManager.Ultimates 是个 GameObject 列表
                    var ultJson = new List<string>();
                    try
                    {
                        var tSm2 = Dumper.Resolve("SkillManager");
                        var sm2 = tSm2 == null ? null : comp.GetComponent(tSm2);
                        var ults = sm2 == null ? null : Dumper.ListOf(sm2, "Ultimates");
                        if (ults != null)
                        {
                            for (int ui = 0; ui < ults.Count; ui++)
                            {
                                var ug = ults[ui] as GameObject;
                                if (ug == null) continue;
                                var uk = Skill(ug, tBaseSkill, sprite, skills, skillOrder);
                                if (!string.IsNullOrEmpty(uk)) ultJson.Add(Q(uk));
                            }
                        }
                    }
                    catch { }

                    entries.Add("{\"en\":" + Q(disp) + ",\"go\":" + Q(goName) +
                                ",\"light\":" + Q(lightKey) +
                                ",\"dark\":" + Q(darkKey) +
                                ",\"pic\":" + Q(pic ?? "") +
                                ",\"ult\":[" + string.Join(",", ultJson.ToArray()) + "]" +
                                ",\"trees\":[" + string.Join(",", treeJson.ToArray()) + "]}");
                }
            }

            var sb = new StringBuilder();
            sb.Append("{\n\"skills\":{\n");
            for (int i = 0; i < skillOrder.Count; i++)
            {
                if (i > 0) sb.Append(",\n");
                sb.Append(Q(skillOrder[i])).Append(':').Append(skills[skillOrder[i]]);
            }
            sb.Append("\n},\n\"monsters\":[\n")
              .Append(string.Join(",\n", entries.ToArray()))
              .Append("\n]\n}\n");
            File.WriteAllText(Path.Combine(outDir, "skilltrees.json"), sb.ToString(), new UTF8Encoding(false));

            diag.Append("怪物=").Append(entries.Count)
                .Append(" 多棵树怪物=").Append(multiTree)
                .Append(" 最多树=").Append(maxTrees)
                .Append(" 技能=").Append(skillOrder.Count)
                .Append(" 大小=").Append(new FileInfo(Path.Combine(outDir, "skilltrees.json")).Length).Append('\n');

            int icons = wantIcons ? sprite.ExportAll(outDir, diag) : 0;
            diag.Append("导出图标=").Append(icons).Append(wantIcons ? "" : "（本次只取结构）").Append('\n');
            File.WriteAllText(Path.Combine(outDir, "diag.txt"), diag.ToString(), new UTF8Encoding(false));
        }

        /// <summary>
        /// 光/暗转化被动：挂在 SkillManager 的 LightSkill / DarkSkill 上（都是 GameObject）。
        /// 返回技能预制体的名字，空则返回空串。
        /// </summary>
        /// <summary>
        /// 怪物立绘的精灵名。Monster.Sprite 是 tk2dClippedSprite，
        /// 它当前用的那张精灵在 CurrentSprite 属性里。
        /// </summary>
        private static string PortraitOf(Component monster)
        {
            try
            {
                var sp = Dumper.Field(monster, "<Sprite>k__BackingField");
                if (sp == null) return null;
                var t = sp.GetType();
                var p = t.GetProperty("CurrentSprite",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (p != null)
                {
                    var d = p.GetValue(sp, null);
                    if (d != null)
                    {
                        var nm = Dumper.Str(d, "name");
                        if (!string.IsNullOrEmpty(nm)) return nm;
                    }
                }
            }
            catch { }
            return null;
        }

        private static GameObject ShiftGo(Component monster, string field)
        {
            try
            {
                var tSm = Dumper.Resolve("SkillManager");
                if (tSm == null) return null;
                var sm = monster.GetComponent(tSm);
                if (sm == null) return null;
                return Dumper.Field(sm, field) as GameObject;
            }
            catch { return null; }
        }

        /// <summary>把一个技能预制体写进 skills 表，返回它的 GameObject 名（作为键）</summary>
        private static string Skill(GameObject g, Type tBaseSkill, SpriteIndex sprite,
                                    Dictionary<string, string> skills, List<string> order)
        {
            var key = g.name;
            if (string.IsNullOrEmpty(key)) return null;
            if (skills.ContainsKey(key)) return key;

            object skill = null;
            var comps = g.GetComponents(typeof(Component));
            foreach (var c in comps)
            {
                if (c == null) continue;
                if (tBaseSkill.IsAssignableFrom(c.GetType())) { skill = c; break; }
            }
            if (skill == null) return null;

            var type = skill.GetType().Name;
            var disp = Dumper.Str(skill, "Name");
            if (string.IsNullOrEmpty(disp)) disp = key;
            var icon = Dumper.Str(skill, "Icon");
            string kind = type.StartsWith("Passive") ? "p" : "a";
            var desc = Dumper.Str(skill, "Description");
            if (string.IsNullOrEmpty(desc)) desc = Dumper.Str(skill, "Tooltip");
            int mana = 0;
            var mv = Dumper.Field(skill, "Mana");
            if (mv != null) { try { mana = Convert.ToInt32(mv); } catch { } }

            if (string.IsNullOrEmpty(icon)) icon = sprite.Guess(disp, key);
            else sprite.Want(icon);

            var o = new StringBuilder();
            o.Append("{\"n\":").Append(Q(disp)).Append(",\"k\":\"").Append(kind).Append('"');
            if (!string.IsNullOrEmpty(icon)) o.Append(",\"i\":").Append(Q(icon));
            if (mana > 0) o.Append(",\"m\":").Append(mana);
            if (!string.IsNullOrEmpty(desc)) o.Append(",\"d\":").Append(Q(desc));

            // 该技能身上的所有可改数值组件
            var parts = new List<string>();
            foreach (var c in comps)
            {
                if (c == null) continue;
                var ct = c.GetType();
                if (ct == tBaseSkill) continue;
                var tn = ct.Name;
                if (!tn.StartsWith("Action") && !tn.StartsWith("Passive")) continue;
                if (tn == "BaseAction" || tn == "PassiveSkill") continue;

                var fs = new List<string>();
                FieldInfo[] fis;
                try
                {
                    fis = ct.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.Instance);
                }
                catch { continue; }

                foreach (var f in fis)
                {
                    if (f.FieldType != typeof(int) && f.FieldType != typeof(float)) continue;
                    if (f.Name.StartsWith("<")) continue;
                    if (SkipFields.Contains(f.Name)) continue;
                    object v;
                    try { v = f.GetValue(c); } catch { continue; }
                    if (v == null) continue;
                    string num = f.FieldType == typeof(int)
                        ? ((int)v).ToString()
                        : ((float)v).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
                    fs.Add("[" + Q(f.Name) + ",\"" + (f.FieldType == typeof(int) ? "int" : "float") + "\"," + num + "]");
                    if (fs.Count >= 12) break;
                }
                if (fs.Count == 0) continue;
                parts.Add("{\"t\":" + Q(tn) + ",\"f\":[" + string.Join(",", fs.ToArray()) + "]}");
                if (parts.Count >= 6) break;
            }
            if (parts.Count > 0)
                o.Append(",\"c\":[").Append(string.Join(",", parts.ToArray())).Append(']');
            o.Append('}');

            skills[key] = o.ToString();
            order.Add(key);
            return key;
        }

        // ---------------------------------------------------------------- 图标
        private sealed class SpriteIndex
        {
            private readonly Dictionary<string, object[]> _map =
                new Dictionary<string, object[]>(StringComparer.OrdinalIgnoreCase);
            // 名字 -> 导出文件名前缀（技能图标用空串，怪物立绘用 "monster_"）
            private readonly Dictionary<string, string> _wanted =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public int TexCount;

            public SpriteIndex()
            {
                try
                {
                    var tColl = Dumper.Resolve("tk2dSpriteCollectionData");
                    if (tColl == null) return;
                    var colls = Resources.FindObjectsOfTypeAll(tColl);
                    var texs = new HashSet<Texture>();
                    foreach (var c in colls)
                    {
                        if (c == null) continue;
                        var defs = Dumper.Field(c, "spriteDefinitions") as Array;
                        if (defs == null) continue;
                        for (int i = 0; i < defs.Length; i++)
                        {
                            var d = defs.GetValue(i);
                            if (d == null) continue;
                            var nm = Dumper.Str(d, "name");
                            if (string.IsNullOrEmpty(nm)) continue;
                            if (_map.ContainsKey(nm)) continue;
                            _map[new string(nm.ToCharArray())] = new object[] { c, d };
                            var t = TexOf(c, d);
                            if (t != null) texs.Add(t);
                        }
                    }
                    TexCount = texs.Count;
                }
                catch { }
            }

            public int Count { get { return _map.Count; } }

            /// <summary>stem = 导出文件名（不含扩展名），留空就用精灵名</summary>
            public void Want(string name, string stem = null)
            {
                if (string.IsNullOrEmpty(name)) return;
                if (!_wanted.ContainsKey(name)) _wanted[name] = string.IsNullOrEmpty(stem) ? name : stem;
            }

            /// <summary>
            /// 怪物立绘：游戏里精灵名就是怪物名（Stolby / Imori …），
            /// 没有独立的就退到动画第 0 帧（名字/0）。
            /// </summary>
            public string PickPortrait(string go, string en)
            {
                foreach (var n in new[] { go, en })
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    if (_map.ContainsKey(n)) return n;
                    if (_map.ContainsKey(n + "/0")) return n + "/0";
                }
                return null;
            }

            /// <summary>调试用：列出名字里含关键字的精灵</summary>
            public string Probe(string kw)            {
                if (string.IsNullOrEmpty(kw)) return "";
                var hits = new List<string>();
                foreach (var k in _map.Keys)
                    if (k.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(k);
                hits.Sort(StringComparer.OrdinalIgnoreCase);
                if (hits.Count > 10) hits = hits.GetRange(0, 10);
                return string.Join(",", hits.ToArray());
            }

            /// <summary>技能没写图标时，按名字猜一个</summary>
            public string Guess(string disp, string go)
            {
                var cands = new List<string>();
                foreach (var baseName in new[] { disp, go })
                {
                    if (string.IsNullOrEmpty(baseName)) continue;
                    var s = Snake(baseName);
                    cands.Add("icon_" + s);
                    var noDigit = s.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_');
                    if (noDigit != s) cands.Add("icon_" + noDigit);
                    cands.Add(s);
                }
                foreach (var c in cands)
                {
                    object[] hit;
                    if (_map.TryGetValue(c, out hit)) { _wanted[c] = c; return c; }
                }
                return null;
            }

            public int ExportAll(string outDir, StringBuilder diag)
            {
                if (_wanted.Count == 0) return 0;
                var iconDir = Path.Combine(outDir, "icons");
                Directory.CreateDirectory(iconDir);

                int ok = 0, miss = 0;
                var cache = new Dictionary<Texture, Texture2D>();
                var missList = new StringBuilder();
                int diagLeft = 4;

                foreach (var kvp in _wanted)
                {
                    var w = kvp.Key;
                    var stem = kvp.Value ?? w;
                    object[] hit;
                    if (!_map.TryGetValue(w, out hit)) { miss++; continue; }
                    try
                    {
                        var tex = TexOf(hit[0], hit[1]);
                        if (tex == null) { miss++; continue; }

                        if (diagLeft > 0)
                        {
                            diagLeft--;
                            diag.Append("  贴图 ").Append(tex.name).Append(' ')
                                .Append(tex.width).Append('x').Append(tex.height)
                                .Append(" 可读=").Append(tex is Texture2D && ((Texture2D)tex).isReadable)
                                .Append('\n');
                        }

                        Texture2D readable;
                        if (!cache.TryGetValue(tex, out readable))
                        {
                            readable = MakeReadable(tex);
                            cache[tex] = readable;
                        }
                        if (readable == null) { miss++; continue; }

                        var rect = RectOf(hit[1], readable.width, readable.height);
                        if (rect == null) { miss++; continue; }
                        if (Save(readable, rect, Path.Combine(iconDir, SafeName(stem) + ".png"))) ok++;
                        else miss++;
                    }
                    catch (Exception e)
                    {
                        miss++;
                        if (missList.Length < 2000) missList.Append(w).Append(" : ").Append(e.Message).Append('\n');
                    }
                }
                if (missList.Length > 0) diag.Append("图标失败明细:\n").Append(missList).Append('\n');
                diag.Append("iconOk=").Append(ok).Append(" iconMiss=").Append(miss).Append('\n');
                return ok;
            }

            private static Texture TexOf(object coll, object def)
            {
                var mat = Dumper.Field(def, "material") ?? Dumper.Field(def, "materialInst");
                if (mat == null) mat = Dumper.Field(coll, "material");
                if (mat != null)
                {
                    var m = mat as Material;
                    if (m != null && m.mainTexture != null) return m.mainTexture;
                }
                var insts = Dumper.Field(coll, "textureInsts") as Array;
                if (insts != null && insts.Length > 0)
                {
                    var t = insts.GetValue(0) as Texture;
                    if (t != null) return t;
                }
                var texs = Dumper.Field(coll, "textures") as Array;
                if (texs != null && texs.Length > 0) return texs.GetValue(0) as Texture;
                return null;
            }

            private sealed class RectI { public int x, y, w, h; }

            private static RectI RectOf(object def, int W, int H)
            {
                var uvs = Dumper.Field(def, "uvs") as Array;
                if (uvs != null && uvs.Length >= 4)
                {
                    float minx = 1e9f, miny = 1e9f, maxx = -1e9f, maxy = -1e9f;
                    for (int i = 0; i < uvs.Length; i++)
                    {
                        var v = uvs.GetValue(i);
                        if (v == null) continue;
                        var t = v.GetType();
                        float u = (float)t.GetField("x").GetValue(v);
                        float w2 = (float)t.GetField("y").GetValue(v);
                        if (u < minx) minx = u;
                        if (u > maxx) maxx = u;
                        if (w2 < miny) miny = w2;
                        if (w2 > maxy) maxy = w2;
                    }
                    int x = (int)Math.Round(minx * W);
                    int y = (int)Math.Round(miny * H);
                    int w = (int)Math.Round((maxx - minx) * W);
                    int h = (int)Math.Round((maxy - miny) * H);
                    if (w > 0 && h > 0) return new RectI { x = x, y = y, w = w, h = h };
                }
                bool ex = false;
                var exv = Dumper.Field(def, "extractRegion");
                if (exv is bool) ex = (bool)exv;
                if (ex)
                {
                    int rx = Dumper.Int(def, "regionX"), ry = Dumper.Int(def, "regionY");
                    int rw = Dumper.Int(def, "regionW"), rh = Dumper.Int(def, "regionH");
                    if (rw > 0 && rh > 0) return new RectI { x = rx, y = ry, w = rw, h = rh };
                }
                return null;
            }

            private static Texture2D MakeReadable(Texture tex)
            {
                // 首选：贴图本身可读，直接拿像素（不依赖显卡）
                var t2 = tex as Texture2D;
                if (t2 != null && t2.isReadable) return t2;

                // 退路：经过 RenderTexture 拷贝（需要图形设备）
                RenderTexture rt = null;
                var prev = RenderTexture.active;
                try
                {
                    rt = RenderTexture.GetTemporary(tex.width, tex.height, 0,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    var t3 = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                    t3.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                    t3.Apply();
                    return t3;
                }
                catch { return null; }
                finally
                {
                    RenderTexture.active = prev;
                    if (rt != null) RenderTexture.ReleaseTemporary(rt);
                }
            }

            private static bool Save(Texture2D src, RectI r, string path)
            {
                int x = Mathf.Clamp(r.x, 0, src.width - 1);
                int y = Mathf.Clamp(r.y, 0, src.height - 1);
                int w = Mathf.Min(r.w, src.width - x);
                int h = Mathf.Min(r.h, src.height - y);
                if (w <= 0 || h <= 0) return false;

                var dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
                dst.SetPixels(src.GetPixels(x, y, w, h));
                dst.Apply();
                var png = ImageConversion.EncodeToPNG(dst);
                UnityEngine.Object.Destroy(dst);
                if (png == null || png.Length == 0) return false;
                File.WriteAllBytes(path, png);
                return true;
            }
        }

        // ---------------------------------------------------------------- 工具
        private static string Snake(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsUpper(c))
                {
                    if (i > 0 && (char.IsLower(s[i - 1]) || char.IsDigit(s[i - 1]))) sb.Append('_');
                    sb.Append(char.ToLowerInvariant(c));
                }
                else if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        private static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (var c in s)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else sb.Append('_');
            }
            return sb.Length == 0 ? "x" : sb.ToString();
        }

        private static string Q(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder("\"");
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
