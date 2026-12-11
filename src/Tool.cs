using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MSModTool
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // 必须先挂解析器，Cecil 是内嵌资源，任何用到它的代码都需要它
            AppDomain.CurrentDomain.AssemblyResolve += ResolveCecil;

            // --en：强制英文界面（截图/测试用）
            if (Array.IndexOf(args, "--en") >= 0) { Lang.IsEn = true; Lang.Forced = true; }

            if (args.Length > 0 && args[0] == "--selftest")
                return SelfTest.Run();

            // 供脚本 / 高级用户使用的命令行入口
            if (args.Length > 1 && args[0] == "--install")
            {
                var r = Core.Install(args[1]);
                Console.WriteLine(r);
                return r.StartsWith("错误") ? 1 : 0;
            }
            if (args.Length > 1 && args[0] == "--uninstall")
            {
                Console.WriteLine(Core.Uninstall(args[1]));
                return 0;
            }
            if (args.Length > 1 && args[0] == "--state")
            {
                Console.WriteLine(Core.IsInstalled(args[1]) ? "INSTALLED" : "CLEAN");
                return 0;
            }

            if (args.Length > 1 && args[0] == "--screenshot")
                return Shot(args[1], args.Length > 2 ? args[2] : "");

            if (args.Length > 1 && args[0] == "--dump")
                return Dump.Run(args[1], args.Length > 2 && args[2] == "structure");

            // 随机打乱：--randomize <游戏目录> [种子] [trees|ults|stats 逗号分隔]
            if (args.Length > 1 && args[0] == "--randomize")
            {
                int seed = args.Length > 2 ? int.Parse(args[2]) : Environment.TickCount;
                var what = args.Length > 3 ? args[3] : "trees,ults,stats";
                var data = SkillTreeData.Load();
                if (data == null) { Console.WriteLine("错误：读不到技能数据"); return 1; }
                var opt = new Randomizer.Options
                {
                    Trees = what.Contains("trees"),
                    Ultimates = what.Contains("ults"),
                    Stats = what.Contains("stats"),
                };
                var edits = new Dictionary<string, Dictionary<string, StatEdit>>();
                var res = Randomizer.Run(data, opt, new Random(seed), edits);
                var msg = Core.WriteMod(args[1], edits);
                Core.SaveState(args[1], edits);
                Console.WriteLine("种子=" + seed + " 树=" + res.TreeSlots + " 必杀=" +
                                  res.UltimateSlots + " 数值=" + res.StatSlots + " | " + msg);
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>开发期自检用：把界面渲染成 PNG，便于验证布局</summary>
        private static int Shot(string path, string mode)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var f = new MainForm())
            {
                f.Show();
                Application.DoEvents();
                if (mode == "comp") { f.DevShowCompTab(); Application.DoEvents(); }
                else if (mode.StartsWith("tree"))
                {
                    var parts = mode.Split(':');
                    int tri = parts.Length > 2 ? int.Parse(parts[2]) : 0;
                    int ti = parts.Length > 3 ? int.Parse(parts[3]) : 2;
                    int ni = parts.Length > 4 ? int.Parse(parts[4]) : 0;
                    int mi;
                    if (parts.Length > 1 && int.TryParse(parts[1], out mi))
                        f.DevShowTreeTab(mi, tri, ti, ni);
                    else if (parts.Length > 1)
                        f.DevShowTreeTabByGo(parts[1], tri, ti, ni);   // 用怪物英文名指定
                    Application.DoEvents();
                }
                System.Threading.Thread.Sleep(700);
                Application.DoEvents();
                using (var bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
            }
            return 0;
        }

        private static Assembly ResolveCecil(object sender, ResolveEventArgs e)
        {
            var name = new AssemblyName(e.Name).Name;
            if (name != "Mono.Cecil") return null;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mono.Cecil.dll"))
            {
                if (s == null) return null;
                var buf = new byte[s.Length];
                s.Read(buf, 0, buf.Length);
                return Assembly.Load(buf);
            }
        }
    }

    /// <summary>单个属性的修改</summary>
    internal sealed class StatEdit
    {
        public string Mode = "mul";   // mul / set / add / swap
        public double Value = 1.0;
        public string Text;           // swap 时存目标技能名
    }

    /// <summary>怪物条目</summary>
    internal sealed class MonsterInfo
    {
        public string Id, En, Zh;
        public string Display { get { return string.IsNullOrEmpty(Zh) ? En : Zh + "（" + En + "）"; } }
    }

    /// <summary>可修改的组件（技能效果 / 被动技能）</summary>
    internal sealed class CompInfo
    {
        public string Type, Zh, En, Group;
        public readonly List<string> Fields = new List<string>();
        public readonly List<string> Types = new List<string>();
        public string Display { get { return string.IsNullOrEmpty(Zh) ? En : Zh; } }
    }

    internal static class Core
    {
        public const string TargetDll = "Assembly-CSharp.dll";
        public const string RuntimeDll = "MSModKit.dll";
        public const string ModFile = "custom.json";
        public const string StateFile = "ui_state.txt";

        public static readonly string[] StatKeys = { "health", "attack", "magic", "defense", "mana" };
        public static readonly string[] StatNames = { "生命", "攻击", "魔力", "防御", "法力" };

        // ---------- 路径 ----------
        public static string ManagedDir(string game)
        {
            return Path.Combine(game, "Monster Sanctuary_Data", "Managed");
        }

        public static string KitDir(string game) { return Path.Combine(game, "MSModKit"); }
        public static string ModsDir(string game) { return Path.Combine(KitDir(game), "mods"); }

        public static string DetectGame()
        {
            var candidates = new List<string>();
            foreach (var drive in new[] { "C", "D", "E", "F", "G" })
            {
                candidates.Add(drive + @":\steam\steamapps\common\Monster Sanctuary");
                candidates.Add(drive + @":\Steam\steamapps\common\Monster Sanctuary");
                candidates.Add(drive + @":\SteamLibrary\steamapps\common\Monster Sanctuary");
                candidates.Add(drive + @":\Program Files (x86)\Steam\steamapps\common\Monster Sanctuary");
                candidates.Add(drive + @":\Program Files\Steam\steamapps\common\Monster Sanctuary");
            }
            foreach (var c in candidates)
                if (IsGameDir(c)) return c;
            return "";
        }

        public static bool IsGameDir(string p)
        {
            try
            {
                return !string.IsNullOrEmpty(p)
                       && File.Exists(Path.Combine(p, "Monster Sanctuary.exe"))
                       && Directory.Exists(ManagedDir(p));
            }
            catch { return false; }
        }

        // ---------- 内嵌数据 ----------
        public static List<MonsterInfo> LoadMonsters()
        {
            var list = new List<MonsterInfo>();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("monsters.tsv"))
                {
                    if (s == null) return list;
                    using (var r = new StreamReader(s, Encoding.UTF8))
                    {
                        string line;
                        while ((line = r.ReadLine()) != null)
                        {
                            var p = line.Split('\t');
                            if (p.Length < 2) continue;
                            list.Add(new MonsterInfo
                            {
                                Id = p[0],
                                En = p[1],
                                Zh = p.Length > 2 ? p[2] : ""
                            });
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static List<CompInfo> LoadComponents()
        {
            var list = new List<CompInfo>();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("components.tsv"))
                {
                    if (s == null) return list;
                    using (var r = new StreamReader(s, Encoding.UTF8))
                    {
                        string line;
                        while ((line = r.ReadLine()) != null)
                        {
                            var p = line.Split('\t');
                            if (p.Length < 5) continue;
                            var c = new CompInfo { Group = p[0], Type = p[1], Zh = p[2], En = p[3] };
                            foreach (var f in p[4].Split(','))
                            {
                                if (f.Length == 0) continue;
                                var fp = f.Split(':');
                                c.Fields.Add(fp[0]);
                                c.Types.Add(fp.Length > 1 ? fp[1] : "float");
                            }
                            if (c.Fields.Count > 0) list.Add(c);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        // ---------- 安装状态 ----------
        public static bool IsInstalled(string game)
        {
            if (!IsGameDir(game)) return false;
            var dll = Path.Combine(ManagedDir(game), TargetDll);
            return File.Exists(dll + ".msmodkit.bak");
        }

        public static bool GameRunning()
        {
            try
            {
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    try
                    {
                        if (p.ProcessName.IndexOf("Monster Sanctuary", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        // ---------- 安装 / 卸载 ----------
        public static string Install(string game)
        {
            if (!IsGameDir(game)) return "错误：游戏目录无效";
            if (GameRunning()) return "错误：游戏正在运行，请先关闭游戏";

            var md = ManagedDir(game);
            var dllPath = Path.Combine(md, TargetDll);
            var bakPath = dllPath + ".msmodkit.bak";

            // 1) 写入运行时库
            var rtDst = Path.Combine(md, RuntimeDll);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(RuntimeDll))
            {
                if (s == null) return "错误：安装包损坏（缺少运行时库）";
                var buf = new byte[s.Length];
                s.Read(buf, 0, buf.Length);
                File.WriteAllBytes(rtDst, buf);
            }

            // 2) 备份原文件
            if (!File.Exists(bakPath))
            {
                File.Copy(dllPath, bakPath, false);
            }

            // 3) 注入挂钩
            var log = new StringBuilder();
            var bytes = File.ReadAllBytes(dllPath);
            using (var src = new MemoryStream(bytes))
            using (var asm = AssemblyDefinition.ReadAssembly(src))
            {
                var mod = asm.MainModule;
                if (HasHook(mod))
                {
                    log.AppendLine("已是最新版本，无需重复注入。");
                }
                else
                {
                    var asmRef = mod.AssemblyReferences.FirstOrDefault(r => r.Name == "MSModKit");
                    if (asmRef == null)
                    {
                        asmRef = new AssemblyNameReference("MSModKit", new Version(1, 0, 0, 0));
                        mod.AssemblyReferences.Add(asmRef);
                    }
                    var hooksType = new TypeReference("MSModKit", "Hooks", mod, asmRef);

                    // (类型, 方法, 钩子) 见 HookTargets
                    var targets = HookTargets;

                    int injectedAny = 0;
                    foreach (var tg in targets)
                    {
                        var ty = mod.GetType(tg[0]);
                        if (ty == null) { log.AppendLine("跳过(无类型)：" + tg[0]); continue; }
                        var m = ty.Methods.FirstOrDefault(x => x.Name == tg[1]);
                        if (m == null || !m.HasBody) { log.AppendLine("跳过(无方法)：" + tg[0] + "." + tg[1]); continue; }
                        if (m.Body.Instructions.Any(ins => ins.OpCode == OpCodes.Call &&
                            ins.Operand is MethodReference mr0 && mr0.Name == tg[2])) continue;

                        var call = new MethodReference(tg[2], mod.TypeSystem.Void, hooksType) { HasThis = false };
                        call.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Object));
                        var il = m.Body.GetILProcessor();
                        var first = m.Body.Instructions[0];
                        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                        il.InsertBefore(first, il.Create(OpCodes.Call, call));
                        if (m.Body.MaxStackSize < 8) m.Body.MaxStackSize = 8;
                        log.AppendLine("已注入挂钩：" + tg[0] + "." + tg[1] + " -> " + tg[2]);
                        injectedAny++;
                    }

                    if (injectedAny == 0 && !HasHook(mod))
                    {
                        return "错误：没有找到可注入的方法，这个游戏版本可能不匹配";
                    }

                    using (var dst = new MemoryStream())
                    {
                        asm.Write(dst);
                        File.WriteAllBytes(dllPath, dst.ToArray());
                    }
                }
            }
            return log.Length > 0 ? log.ToString().TrimEnd() : "安装完成";
        }

        private static readonly string[][] HookTargets =
        {
            new[] { "Monster", "Awake", "OnAwake" },
            new[] { "Monster", "CalculateBaseStats", "OnCalc" },
            new[] { "GameController", "Awake", "OnBoot" },
        };

        /// <summary>三个挂钩是否都已注入（旧版本只注入了两个，需要补上）</summary>
        private static bool HasHook(ModuleDefinition mod)
        {
            if (!mod.AssemblyReferences.Any(r => r.Name == "MSModKit")) return false;
            foreach (var tg in HookTargets)
            {
                var ty = mod.GetType(tg[0]);
                if (ty == null) continue;
                var m = ty.Methods.FirstOrDefault(x => x.Name == tg[1]);
                if (m == null || !m.HasBody) continue;
                var hit = m.Body.Instructions.Any(i => i.OpCode == OpCodes.Call &&
                    i.Operand is MethodReference mr && mr.Name == tg[2]);
                if (!hit) return false;   // 缺任何一个都要重新补
            }
            return true;
        }

        public static string Uninstall(string game)
        {
            if (!IsGameDir(game)) return "错误：游戏目录无效";
            if (GameRunning()) return "错误：游戏正在运行，请先关闭游戏";
            var md = ManagedDir(game);
            var dllPath = Path.Combine(md, TargetDll);
            var bakPath = dllPath + ".msmodkit.bak";
            if (!File.Exists(bakPath)) return "未安装，无需卸载";
            File.Copy(bakPath, dllPath, true);
            File.Delete(bakPath);
            var rt = Path.Combine(md, RuntimeDll);
            try { if (File.Exists(rt)) File.Delete(rt); } catch { }
            return "已恢复原版游戏文件";
        }

        /// <summary>把保存的规则和界面状态一起清掉，让「恢复原版」是真正的原版</summary>
        public static string ClearRules(string game)
        {
            try
            {
                var md = ModsDir(game);
                if (Directory.Exists(md))
                    foreach (var f in Directory.GetFiles(md, "*.json"))
                        try { File.Delete(f); } catch { }
                var st = Path.Combine(KitDir(game), StateFile);
                try { if (File.Exists(st)) File.Delete(st); } catch { }
                return "已清空修改规则";
            }
            catch { return "清空规则时出错"; }
        }

        // ---------- 存档 / 读档 ----------
        public static void SaveState(string game, Dictionary<string, Dictionary<string, StatEdit>> edits)
        {
            try
            {
                Directory.CreateDirectory(KitDir(game));
                var sb = new StringBuilder();
                foreach (var kv in edits)
                {
                    foreach (var sk in kv.Value)
                    {
                        sb.Append(kv.Key).Append('\t')
                          .Append(sk.Key).Append('\t')
                          .Append(sk.Value.Mode).Append('\t')
                          .Append(sk.Value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                          .Append('\t')
                          .Append(sk.Value.Text ?? "")
                          .Append('\n');
                    }
                }
                File.WriteAllText(Path.Combine(KitDir(game), StateFile), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static Dictionary<string, Dictionary<string, StatEdit>> LoadState(string game)
        {
            var result = new Dictionary<string, Dictionary<string, StatEdit>>();
            try
            {
                var p = Path.Combine(KitDir(game), StateFile);
                if (!File.Exists(p)) return result;
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 4) continue;
                    double v;
                    double.TryParse(parts[3], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out v);
                    // 旧版本没有前缀，按怪物处理
                    var key = (parts[0].StartsWith("M:") || parts[0].StartsWith("C:") ||
                               parts[0].StartsWith("S:") || parts[0].StartsWith("T:") ||
                               parts[0].StartsWith("L:") || parts[0].StartsWith("B:"))
                        ? parts[0] : "M:" + parts[0];
                    if (!result.ContainsKey(key))
                        result[key] = new Dictionary<string, StatEdit>();
                    result[key][parts[1]] = new StatEdit
                    {
                        Mode = parts[2],
                        Value = v,
                        Text = parts.Length > 4 ? parts[4] : null,
                    };
                }
            }
            catch { }
            return result;
        }

        // ---------- 生成 mod 文件 ----------
        // 键格式： M:怪物名   或   C:组件类型名   或   S:技能预制体名
        public static string WriteMod(string game, Dictionary<string, Dictionary<string, StatEdit>> edits)
        {
            Directory.CreateDirectory(ModsDir(game));
            var path = Path.Combine(ModsDir(game), ModFile);

            var rules = new List<string>();
            var shiftRules = new List<string>();
            var ultRules = new List<string>();
            foreach (var kv in edits)
            {
                // 技能树换技能（键 = 树的身份证）
                if (kv.Key.StartsWith("B:"))
                {
                    // 必杀技：键 = 怪物 GameObject 名|序号，值里只有一个 to
                    var raw = kv.Key.Substring(2);
                    int bar = raw.LastIndexOf('|');
                    if (bar <= 0) continue;
                    var go = raw.Substring(0, bar);
                    int idx;
                    if (!int.TryParse(raw.Substring(bar + 1), out idx)) continue;
                    StatEdit e3;
                    if (!kv.Value.TryGetValue("to", out e3) || e3 == null ||
                        string.IsNullOrEmpty(e3.Text)) continue;
                    ultRules.Add("      { \"monster\": \"" + Esc(go) + "\", \"index\": " + idx +
                                 ", \"to\": \"" + Esc(e3.Text) + "\" }");
                    continue;
                }

                if (kv.Key.StartsWith("L:"))
                {
                    // 键 = 怪物 GameObject 名|light 或 |dark，值里只有一个 to
                    var raw = kv.Key.Substring(2);
                    int bar = raw.LastIndexOf('|');
                    if (bar <= 0) continue;
                    var go = raw.Substring(0, bar);
                    var kind = raw.Substring(bar + 1);
                    StatEdit e2;
                    if (!kv.Value.TryGetValue("to", out e2) || e2 == null ||
                        string.IsNullOrEmpty(e2.Text)) continue;
                    shiftRules.Add("      { \"monster\": \"" + Esc(go) + "\", \"kind\": \"" +
                                   Esc(kind) + "\", \"to\": \"" + Esc(e2.Text) + "\" }");
                    continue;
                }

                if (kv.Key.StartsWith("T:"))
                {
                    // 键 = 怪物名/技能名#内容指纹，指纹用 '#' 分隔
                    var raw = kv.Key.Substring(2);
                    var treeId = raw;
                    string sig = null;
                    int h = raw.LastIndexOf('#');
                    if (h >= 0) { treeId = raw.Substring(0, h); sig = raw.Substring(h + 1); }

                    var swaps = new List<string>();
                    foreach (var sk in kv.Value)
                    {
                        var e = sk.Value;
                        if (e.Mode != "swap" || string.IsNullOrEmpty(e.Text)) continue;
                        var parts = sk.Key.Split('|');
                        if (parts.Length != 2) continue;
                        swaps.Add("      { \"tree\": \"" + Esc(treeId) + "\", " +
                                  (string.IsNullOrEmpty(sig) ? "" : "\"sig\": \"" + Esc(sig) + "\", ") +
                                  "\"tier\": " + parts[0] + ", \"index\": " + parts[1] +
                                  ", \"to\": \"" + Esc(e.Text) + "\" }");
                    }
                    if (swaps.Count > 0)
                        rules.Add("    { \"treeSwap\": [\n" + string.Join(",\n", swaps) + "\n    ] }");
                    continue;
                }

                var arr = new List<string>();
                foreach (var sk in kv.Value)
                {
                    var e = sk.Value;
                    if (e.Mode == "mul" && Math.Abs(e.Value - 1.0) < 1e-9) continue;
                    arr.Add("        { \"%K%\": \"" + Esc(sk.Key) + "\", \"op\": \"" + e.Mode + "\", \"value\": " +
                            e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " }");
                }
                if (arr.Count == 0) continue;

                if (kv.Key.StartsWith("S:"))
                {
                    // 技能树规则：字段键是「组件名.字段名」，要拆开写
                    var skill = kv.Key.Substring(2);
                    var items = new List<string>();
                    foreach (var sk in kv.Value)
                    {
                        var e = sk.Value;
                        if (e.Mode == "mul" && Math.Abs(e.Value - 1.0) < 1e-9) continue;
                        int dot = sk.Key.LastIndexOf('.');
                        if (dot <= 0) continue;
                        items.Add("        { \"component\": \"" + Esc(sk.Key.Substring(0, dot)) +
                                  "\", \"field\": \"" + Esc(sk.Key.Substring(dot + 1)) +
                                  "\", \"op\": \"" + e.Mode + "\", \"value\": " +
                                  e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " }");
                    }
                    if (items.Count == 0) continue;
                    rules.Add("    { \"skill\": \"" + Esc(skill) + "\", \"fields\": [\n" +
                              string.Join(",\n", items) + "\n    ] }");
                    continue;
                }

                var isComp = kv.Key.StartsWith("C:");
                var name = kv.Key.Substring(2);
                var keyName = isComp ? "field" : "stat";
                var arrText = string.Join(",\n", arr).Replace("%K%", keyName);
                if (isComp)
                    rules.Add("    { \"component\": \"" + Esc(name) + "\", \"fields\": [\n" + arrText + "\n    ] }");
                else
                    rules.Add("    { \"monster\": \"" + Esc(name) + "\", \"stats\": [\n" + arrText + "\n    ] }");
            }

            if (shiftRules.Count > 0)
                rules.Add("    { \"shift\": [\n" + string.Join(",\n", shiftRules) + "\n    ] }");
            if (ultRules.Count > 0)
                rules.Add("    { \"ult\": [\n" + string.Join(",\n", ultRules) + "\n    ] }");

            if (rules.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return "没有需要保存的修改";
            }

            var json = "{\n  \"id\": \"custom\",\n  \"name\": \"我的修改\",\n  \"rules\": [\n" +
                       string.Join(",\n", rules) + "\n  ]\n}\n";
            File.WriteAllText(path, json, new UTF8Encoding(false));
            return "已保存 " + rules.Count + " 条规则";
        }

        private static string Esc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // ---------- 运行状态 ----------
        public sealed class Status
        {
            public string Time = "";
            public int Mods;
            public int Count;
            public readonly List<string> Monsters = new List<string>();
            public readonly List<string> Errors = new List<string>();
            public bool Found;
        }

        public static Status ReadStatus(string game)
        {
            var st = new Status();
            try
            {
                var p = Path.Combine(KitDir(game), "status.txt");
                if (!File.Exists(p)) return st;
                st.Found = true;
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    var k = line.Substring(0, i);
                    var v = line.Substring(i + 1);
                    switch (k)
                    {
                        case "time": st.Time = v; break;
                        case "mods": int.TryParse(v, out st.Mods); break;
                        case "count": int.TryParse(v, out st.Count); break;
                        case "monster": st.Monsters.Add(v); break;
                        case "error": st.Errors.Add(v); break;
                    }
                }
            }
            catch { }
            return st;
        }
    }

    // ================= 窗口可见性探测（用来证明「屏幕上什么都没有」） =================
    internal static class Win
    {
        private delegate bool EnumProc(IntPtr h, IntPtr p);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc cb, IntPtr p);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        public static int VisibleCount(int pid)
        {
            int n = 0;
            try
            {
                EnumWindows(delegate (IntPtr h, IntPtr l)
                {
                    int wp;
                    GetWindowThreadProcessId(h, out wp);
                    if (wp == pid && IsWindowVisible(h)) n++;
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return n;
        }
    }

    // ================= 开发期数据导出（无界面） =================
    /// <summary>
    /// 让游戏自己把「怪物 -> 技能树 -> 技能」和技能图标吐出来。
    /// 用 -batchmode -nographics 跑，屏幕上不会出现任何画面，也不出声。
    /// </summary>
    internal static class Dump
    {
        public static int Run(string game, bool structureOnly)
        {
            if (!Core.IsGameDir(game)) { Console.WriteLine("错误：游戏目录无效"); return 1; }
            if (Core.GameRunning()) { Console.WriteLine("错误：游戏正在运行，请先关闭"); return 1; }

            Console.WriteLine(Core.Install(game));

            var kit = Core.KitDir(game);
            Directory.CreateDirectory(kit);
            var outDir = Path.Combine(kit, "dump");

            // 只取结构时，保留上一轮已经导好的图标
            if (structureOnly)
            {
                Directory.CreateDirectory(outDir);
                try { File.Delete(Path.Combine(outDir, "skilltrees.json")); } catch { }
                try { File.Delete(Path.Combine(outDir, "diag.txt")); } catch { }
                File.WriteAllText(Path.Combine(outDir, "structure_only.txt"), "1", new UTF8Encoding(false));
            }
            else
            {
                try { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); } catch { }
            }
            File.WriteAllText(Path.Combine(kit, "dump_request.txt"), "1", new UTF8Encoding(false));

            var appid = Path.Combine(game, "steam_appid.txt");
            bool appidExisted = File.Exists(appid);
            if (!appidExisted) File.WriteAllText(appid, "814370");

            var logPath = Path.Combine(kit, "dump_run.log");
            var exe = Path.Combine(game, "Monster Sanctuary.exe");
            System.Diagnostics.Process p = null;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(exe,
                    structureOnly
                        ? "-batchmode -nographics -silent-crashes -logFile \"" + logPath + "\""
                        : "-batchmode -silent-crashes -logFile \"" + logPath + "\"");
                psi.WorkingDirectory = game;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                p = System.Diagnostics.Process.Start(psi);
                Console.WriteLine("已静默启动游戏，PID=" + p.Id);
            }
            catch (Exception e)
            {
                Console.WriteLine("启动失败: " + e.Message);
                Cleanup(appid, appidExisted);
                return 1;
            }

            var target = Path.Combine(outDir, "skilltrees.json");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool done = false;
            int maxVisible = 0;
            while (sw.Elapsed.TotalSeconds < 260)
            {
                System.Threading.Thread.Sleep(1500);
                // 全程盯着：这个进程有没有弹出任何「可见」窗口
                try { maxVisible = Math.Max(maxVisible, Win.VisibleCount(p.Id)); } catch { }
                if (File.Exists(target)) { done = true; break; }
                try { if (p.HasExited) break; } catch { }
            }
            Console.WriteLine("全程可见窗口数最大值 = " + maxVisible);

            // 收工
            try { if (!p.HasExited) Kill(p.Id); } catch { }
            Cleanup(appid, appidExisted);

            Console.WriteLine("耗时 " + (int)sw.Elapsed.TotalSeconds + "s，结果=" + (done ? "有数据" : "无数据"));
            var att = Path.Combine(outDir, "attempts.txt");
            if (File.Exists(att)) Console.WriteLine(File.ReadAllText(att, Encoding.UTF8));
            if (File.Exists(target))
                Console.WriteLine("skilltrees.json = " + new FileInfo(target).Length + " bytes");
            var err = Path.Combine(outDir, "error.txt");
            if (File.Exists(err)) Console.WriteLine("导出异常:\n" + File.ReadAllText(err, Encoding.UTF8));
            return done ? 0 : 1;
        }

        private static void Cleanup(string appid, bool existed)
        {
            if (!existed) { try { File.Delete(appid); } catch { } }
        }

        private static void Kill(int pid)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("taskkill",
                    "/F /T /PID " + pid);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                System.Diagnostics.Process.Start(psi).WaitForExit(8000);
            }
            catch { }
        }
    }

    // ================= 自检（无界面，供构建期验证） =================
    /// <summary>用于验证运行时 Modify 逻辑的假数值结构</summary>
    public class FakeStats
    {
        public int health;
        public int attack;
        public int magic;
        public int defense;
        public int mana;
    }

    internal static class SelfTest
    {
        private static readonly StringBuilder Report = new StringBuilder();
        private static void W(string s)
        {
            Report.AppendLine(s);
            try { Console.WriteLine(s); } catch { }
        }

        /// <summary>验证运行时库里的匹配与数值计算逻辑（真正在游戏里跑的那段代码）</summary>
        private static int RuntimeLogic()
        {
            int fail = 0;
            string tmpDll = Path.Combine(Path.GetTempPath(), "msmodkit_rt_" + Guid.NewGuid().ToString("N") + ".dll");
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MSModKit.dll"))
                {
                    if (s == null) { W("FAIL: 找不到内嵌运行时库"); return 1; }
                    using (var fs = File.Create(tmpDll)) s.CopyTo(fs);
                }
                var asm = Assembly.LoadFrom(tmpDll);
                var hooks = asm.GetType("MSModKit.Hooks");
                if (hooks == null) { W("FAIL: 运行时库缺少 Hooks 类型"); return 1; }

                var mMatches = hooks.GetMethod("Matches", BindingFlags.NonPublic | BindingFlags.Static);
                if (mMatches == null) { W("FAIL: 缺少 Matches 方法"); return 1; }

                var cases = new[]
                {
                    new object[] { "Yowie", "Yowie", true,  "同名匹配" },
                    new object[] { "*", "任意怪物", true,    "通配符" },
                    new object[] { "Mega Rock", "Megarock", true, "空格归一化" },
                    new object[] { "G'rulu", "GRulu", true,  "撇号归一化" },
                    new object[] { "Yowie", "Catzerker", false, "不同名不匹配" },
                };
                foreach (var c in cases)
                {
                    bool got = (bool)mMatches.Invoke(null, new object[] { c[0], c[1] });
                    bool want = (bool)c[2];
                    if (got != want) { W("FAIL: 匹配 " + c[3] + " 期望 " + want + " 实际 " + got); fail++; }
                    else W("匹配 OK: " + c[3] + " -> " + got);
                }

                // 数值计算
                var mModify = hooks.GetMethod("Modify", BindingFlags.NonPublic | BindingFlags.Static);
                var scType = asm.GetType("MSModKit.StatChange");
                var listType = typeof(List<>).MakeGenericType(scType);
                var list = (System.Collections.IList)Activator.CreateInstance(listType);

                Func<string, string, double, object> mk = (stat, op, val) =>
                {
                    var o = Activator.CreateInstance(scType);
                    scType.GetField("stat").SetValue(o, stat);
                    scType.GetField("op").SetValue(o, op);
                    scType.GetField("value").SetValue(o, (float)val);
                    return o;
                };
                list.Add(mk("health", "mul", 2));
                list.Add(mk("attack", "set", 500));
                list.Add(mk("defense", "add", 10));

                var original = new FakeStats { health = 100, attack = 30, magic = 40, defense = 25, mana = 20 };
                var result = (FakeStats)mModify.Invoke(null, new object[] { original, list });

                W("计算: health 100*2=" + result.health + " attack 固定500=" + result.attack +
                  " defense 25+10=" + result.defense + " magic 未改=" + result.magic);
                if (result.health != 200) { W("FAIL: 倍率计算错误"); fail++; }
                if (result.attack != 500) { W("FAIL: 固定值计算错误"); fail++; }
                if (result.defense != 35) { W("FAIL: 加法计算错误"); fail++; }
                if (result.magic != 40) { W("FAIL: 未指定属性被误改"); fail++; }
                if (original.health != 100) { W("FAIL: 原始对象被污染"); fail++; }

                // 自带的 JSON 解析器（不依赖 JsonUtility）必须真的能解出规则
                var parseMod = hooks.GetMethod("ParseMod", BindingFlags.NonPublic | BindingFlags.Static);
                var sample = "{\"id\":\"t\",\"name\":\"测试\",\"rules\":[" +
                    "{\"monster\":\"*\",\"stats\":[{\"stat\":\"health\",\"op\":\"mul\",\"value\":2}]}," +
                    "{\"component\":\"PassiveAcidSpit\",\"fields\":[{\"field\":\"Chance\",\"op\":\"mul\",\"value\":3}]}" +
                    "]}";
                var mod = parseMod.Invoke(null, new object[] { sample });
                var rules = (Array)mod.GetType().GetField("rules").GetValue(mod);
                W("解析器解出规则数: " + rules.Length);
                if (rules.Length != 2) { W("FAIL: 规则数不对"); fail++; }
                else
                {
                    var r0 = rules.GetValue(0);
                    var r1 = rules.GetValue(1);
                    var m0 = (string)r0.GetType().GetField("monster").GetValue(r0);
                    var s0 = (Array)r0.GetType().GetField("stats").GetValue(r0);
                    var c1 = (string)r1.GetType().GetField("component").GetValue(r1);
                    var f1 = (Array)r1.GetType().GetField("fields").GetValue(r1);
                    var v0 = (float)s0.GetValue(0).GetType().GetField("value").GetValue(s0.GetValue(0));
                    var fn = (string)f1.GetValue(0).GetType().GetField("field").GetValue(f1.GetValue(0));
                    W($"  rule0.monster={m0} health={v0} | rule1.component={c1} field={fn}");
                    if (m0 != "*") { W("FAIL: monster 解析错误"); fail++; }
                    if (Math.Abs(v0 - 2f) > 1e-6) { W("FAIL: value 解析错误"); fail++; }
                    if (c1 != "PassiveAcidSpit") { W("FAIL: component 解析错误"); fail++; }
                    if (fn != "Chance") { W("FAIL: field 解析错误"); fail++; }
                }

                // JSON 反序列化靠字段名，字段名错了就静默失效 —— 这里逐个核对
                var ruleDef = asm.GetType("MSModKit.RuleDef");
                var fieldChange = asm.GetType("MSModKit.FieldChange");
                var need = new[]
                {
                    new object[] { ruleDef, "monster" }, new object[] { ruleDef, "stats" },
                    new object[] { ruleDef, "component" }, new object[] { ruleDef, "fields" },
                    new object[] { fieldChange, "field" }, new object[] { fieldChange, "op" },
                    new object[] { fieldChange, "value" },
                };
                foreach (var nd in need)
                {
                    var t = (Type)nd[0];
                    var n = (string)nd[1];
                    if (t == null || t.GetField(n) == null) { W("FAIL: 缺少字段 " + t + "." + n); fail++; }
                }
                if (fail == 0) W("JSON 字段名核对通过（monster/stats/component/fields/field/op/value）");
            }
            catch (Exception e)
            {
                W("运行时逻辑测试异常: " + e.Message);
                fail++;
            }
            finally
            {
                try { File.Delete(tmpDll); } catch { }
            }
            return fail;
        }

        public static int Run()
        {
            int fail = 0;
            var tmp = Path.Combine(Path.GetTempPath(), "msmodkit_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 造一个假游戏目录
                var md = Path.Combine(tmp, "Monster Sanctuary_Data", "Managed");
                Directory.CreateDirectory(md);
                File.WriteAllBytes(Path.Combine(tmp, "Monster Sanctuary.exe"), new byte[] { 0x4D, 0x5A });
                var real = @"D:\steam\steamapps\common\Monster Sanctuary\Monster Sanctuary_Data\Managed\Assembly-CSharp.dll";
                if (!File.Exists(real)) { W("SKIP: 找不到真实程序集"); return 0; }
                File.Copy(real, Path.Combine(md, Core.TargetDll));

                W("IsGameDir = " + Core.IsGameDir(tmp));
                if (!Core.IsGameDir(tmp)) fail++;

                var r1 = Core.Install(tmp);
                W("Install -> " + r1.Replace("\n", " | "));
                if (!Core.IsInstalled(tmp)) { W("FAIL: 安装后状态不对"); fail++; }
                if (!File.Exists(Path.Combine(md, Core.RuntimeDll))) { W("FAIL: 运行时库未释放"); fail++; }

                var r2 = Core.Install(tmp);
                W("Install(重复) -> " + r2.Replace("\n", " | "));

                // 写 mod
                var edits = new Dictionary<string, Dictionary<string, StatEdit>>();
                edits["M:*"] = new Dictionary<string, StatEdit> {
                    { "health", new StatEdit { Mode = "mul", Value = 2 } } };
                edits["M:Yowie"] = new Dictionary<string, StatEdit> {
                    { "attack", new StatEdit { Mode = "set", Value = 500 } } };
                edits["C:PassiveAcidSpit"] = new Dictionary<string, StatEdit> {
                    { "Chance", new StatEdit { Mode = "mul", Value = 3 } } };
                W("WriteMod -> " + Core.WriteMod(tmp, edits));
                var mf = Path.Combine(Core.ModsDir(tmp), Core.ModFile);
                if (!File.Exists(mf)) { W("FAIL: mod 文件未生成"); fail++; }
                else
                {
                    var body = File.ReadAllText(mf, Encoding.UTF8);
                    W("mod 内容:\n" + body);
                    if (!body.Contains("\"component\": \"PassiveAcidSpit\"")) { W("FAIL: 缺少组件规则"); fail++; }
                    if (!body.Contains("\"monster\": \"Yowie\"")) { W("FAIL: 缺少怪物规则"); fail++; }
                    if (!body.Contains("\"field\": \"Chance\"")) { W("FAIL: 组件字段名错误"); fail++; }
                }

                Core.SaveState(tmp, edits);
                var back = Core.LoadState(tmp);
                W("状态往返: " + back.Count + " 个对象, Yowie.attack=" +
                    (back.ContainsKey("M:Yowie") ? back["M:Yowie"]["attack"].Value.ToString() : "?"));
                if (back.Count != 3) { W("FAIL: 状态往返不一致"); fail++; }

                // 技能树换技能：写盘 -> 读回 -> 生成 JSON
                var swapEdits = new Dictionary<string, Dictionary<string, StatEdit>>();
                swapEdits["T:Blob/PoisonBomb1#0a1b2c3d"] = new Dictionary<string, StatEdit>
                {
                    { "1|0", new StatEdit { Mode = "swap", Value = 0, Text = "FirePunches1" } },
                };
                W("WriteMod(换技能) -> " + Core.WriteMod(tmp, swapEdits));
                var sf = Path.Combine(Core.ModsDir(tmp), Core.ModFile);
                var sbody = File.Exists(sf) ? File.ReadAllText(sf, Encoding.UTF8) : "";
                if (!sbody.Contains("\"treeSwap\"")) { W("FAIL: 没有生成 treeSwap"); fail++; }
                if (!sbody.Contains("\"tree\": \"Blob/PoisonBomb1\"")) { W("FAIL: 树的身份证丢失"); fail++; }
                if (!sbody.Contains("\"sig\": \"0a1b2c3d\"")) { W("FAIL: 树的指纹丢失"); fail++; }
                if (!sbody.Contains("\"index\": 0")) { W("FAIL: 节点序号丢失"); fail++; }
                if (!sbody.Contains("\"to\": \"FirePunches1\"")) { W("FAIL: 目标技能丢失"); fail++; }
                else W("换技能 JSON 正确");

                // 光/暗转化：写盘 -> 读回 -> 生成 JSON
                var shiftEdits = new Dictionary<string, Dictionary<string, StatEdit>>();
                shiftEdits["L:Blob|light"] = new Dictionary<string, StatEdit>
                {
                    { "to", new StatEdit { Mode = "swap", Value = 0, Text = "DivineShield" } },
                };
                shiftEdits["L:Blob|dark"] = new Dictionary<string, StatEdit>
                {
                    { "to", new StatEdit { Mode = "swap", Value = 0, Text = "DebuffMastery" } },
                };
                W("WriteMod(光暗转化) -> " + Core.WriteMod(tmp, shiftEdits));
                var sbody2 = File.Exists(sf) ? File.ReadAllText(sf, Encoding.UTF8) : "";
                if (!sbody2.Contains("\"shift\"")) { W("FAIL: 没有生成 shift"); fail++; }
                if (!sbody2.Contains("\"kind\": \"light\"") || !sbody2.Contains("\"kind\": \"dark\""))
                { W("FAIL: 光暗种类丢失"); fail++; }
                if (!sbody2.Contains("\"to\": \"DivineShield\"")) { W("FAIL: 转化目标丢失"); fail++; }
                else W("光暗转化 JSON 正确");
                Core.SaveState(tmp, shiftEdits);
                var sback2 = Core.LoadState(tmp);
                if (!sback2.ContainsKey("L:Blob|light") || sback2["L:Blob|light"]["to"].Text != "DivineShield")
                { W("FAIL: 光暗转化状态往返失败"); fail++; }
                else W("光暗转化状态往返 OK");

                Core.SaveState(tmp, swapEdits);
                var sback = Core.LoadState(tmp);
                if (!sback.ContainsKey("T:Blob/PoisonBomb1#0a1b2c3d") ||
                    sback["T:Blob/PoisonBomb1#0a1b2c3d"]["1|0"].Text != "FirePunches1")
                { W("FAIL: 换技能状态往返失败"); fail++; }
                else W("换技能状态往返 OK");

                var r3 = Core.Uninstall(tmp);
                W("Uninstall -> " + r3);
                if (Core.IsInstalled(tmp)) { W("FAIL: 卸载后仍显示已安装"); fail++; }

                fail += RuntimeLogic();
            }
            catch (Exception e)
            {
                W("EXCEPTION: " + e);
                fail++;
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
            W(fail == 0 ? "SELFTEST=PASS" : "SELFTEST=FAIL(" + fail + ")");
            try
            {
                var outp = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),
                                        "_selftest_result.txt");
                File.WriteAllText(outp, Report.ToString(), new UTF8Encoding(false));
            }
            catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
