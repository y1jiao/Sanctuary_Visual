using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MSModTool
{
    /// <summary>
    /// 中英切换。做法是「记下每个控件原本的中文，切换时按字典替换」，
    /// 这样界面代码不用到处写 if，新增控件只要在字典里补一条译文就行。
    /// </summary>
    internal static class Lang
    {
        internal static bool IsEn;
        /// <summary>被强制指定时，不读配置文件</summary>
        internal static bool Forced;

        private static readonly Dictionary<string, string> Map =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // 标题
                { "圣所可视化", "Sanctuary Visual" },
                { "圣所可视化　by y1jiao", "Sanctuary Visual　by y1jiao" },
                { "Sanctuary Visual　·　Monster Sanctuary 可视化 Mod 编辑器　·　by y1jiao",
                  "Sanctuary Visual　·　a visual mod editor for Monster Sanctuary　·　by y1jiao" },

                // 页签 / 步骤
                { "① 怪物数值", "① Stats" },
                { "② 技能 / 被动", "② Skills" },
                { "③ 技能树（看图改）", "③ Trees" },
                { "第 1 步　安装 Mod 环境（只需一次）", "Step 1　Install the mod environment (once)" },
                { "第 3 步　保存，然后进游戏", "Step 3　Save, then launch the game" },

                // 按钮
                { "安装 / 修复", "Install" },
                { "卸载恢复原版", "Restore" },
                { "选择目录", "Browse" },
                { "保存并生效", "Apply" },
                { "查看是否生效", "Verify" },
                { "清空所有修改", "Clear" },
                { "🎲 随机打乱全部", "🎲 Randomize" },
                { "换成别的技能…", "Change skill…" },
                { "还原", "Revert" },
                { "这个恢复默认", "Reset" },
                { "开始打乱", "Randomize" },
                { "取消", "Cancel" },

                // 状态
                { "游戏目录：", "Game folder:" },
                { "未找到", "Not found" },
                { "检查中…", "Checking…" },
                { "⚠ 没找到游戏目录", "⚠ Game folder not found" },
                { "✔ Mod 环境已安装", "✔ Mod environment installed" },
                { "未安装（请点上方『安装 / 修复』）", "Not installed (click \"Install / Repair\" above)" },
                { "安装会备份游戏原文件，可随时点『卸载恢复原版』还原。",
                  "Installation backs up the original files. Use \"Restore Vanilla\" anytime to undo." },
                { "运行日志", "Log" },

                // 技能树页
                { "技能树：", "Skill tree:" },
                { "光明转化：", "Light shift:" },
                { "黑暗转化：", "Dark shift:" },
                { "必杀技：", "Ultimates:" },
                { "点技能树上的图标", "Click an icon in the tree" },
                { "左边选怪物，再点技能树上的图标，就能看到并修改这个技能。",
                  "Pick a monster on the left, then click an icon in the tree to inspect and edit it." },
                { "请从左边选择技能或被动", "Select a skill or passive on the left" },
                { "这个技能没有可改的数值。", "This skill has no editable values." },
                { "（这个技能没有数据）", "(No data for this skill)" },
                { "显示表现类参数（延迟 / 音量等）", "Show cosmetic fields (delay / volume, etc.)" },
                { "倍率 2 = 变成两倍；固定值 500 = 直接改成 500；不想改就保持 倍率 × 1.0。\r\n选『所有怪物』可以一次改全部，单只怪物会叠加在全局之上。",
                  "×2 doubles it; a fixed 500 sets it to 500; leave it at ×1.0 to keep it unchanged.\r\n" +
                  "Pick \"All monsters\" to change everything at once; per-monster settings stack on top." },
                { "被动技能每个都是独立的类，所以这里是「按被动逐个改」，不会影响别的被动。\r\n",
                  "Each passive is its own class, so edits here only affect that passive.\r\n" },
                { "★ 所有怪物（全局）", "★ All monsters (global)" },
                { "生命", "Health" },
                { "攻击", "Attack" },
                { "魔力", "Magic" },
                { "防御", "Defense" },
                { "法力", "Mana" },
                { "全局", "Global" },

                // 随机打乱
                { "随机打乱", "Randomize" },
                { "把所有怪物重新洗一遍。原有的同类修改会被覆盖。",
                  "Reshuffles every monster. Existing edits of the same kind get overwritten." },
                { "技能树 —— 每棵树保留一条同名技能连成的完整攻击线",
                  "Skill trees — every tree keeps one complete attack line" },
                { "必杀技 —— 在全部必杀技里重新抽（每只怪 3 个）",
                  "Ultimates — redraw from all ultimates (3 per monster)" },
                { "基础数值 —— 攻/魔/防/血/蓝各乘一个 0.7~1.4 的随机系数",
                  "Base stats — multiply ATK/MAG/DEF/HP/MP by a random 0.7–1.4" },
                { "随机种子：", "Random seed:" },
                { "留空 = 每次都不一样；填同一个数字 = 每次结果相同",
                  "Blank = different every time; same number = same result" },

                // 选择器
                { "选一个技能", "Pick a skill" },
                { "搜索名字…", "Search name…" },
                { "主动技能", "Active" },
                { "被动技能", "Passive" },
                { "耗蓝", "Mana" },
                { "原：", "was: " },
                { "（这个技能没有文字说明，直接改下面的数值即可）",
                  "(No description for this skill — just edit the values below.)" },
                { "被动技能每个都是独立的类，所以这里是「按被动逐个改」，不会影响别的被动。\r\n技能效果（伤害 / 治疗）是多个技能共用的，改的是整类。",
                  "Each passive is its own class, so edits here only affect that passive.\r\n" +
                  "Skill effects (damage / healing) are shared by many skills — editing one changes them all." },
                { "就用这个", "Use this" },
            };

        private static readonly List<KeyValuePair<Control, string>> _items =
            new List<KeyValuePair<Control, string>>();

        private static string CfgPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SanctuaryVisual", "lang.txt");
            }
        }

        internal static string S(string zh)
        {
            if (!IsEn || string.IsNullOrEmpty(zh)) return zh;
            string en;
            return Map.TryGetValue(zh, out en) ? en : zh;
        }

        /// <summary>记下每个控件原本的中文（只在界面搭好之后调一次）</summary>
        internal static void Hook(Control root)
        {
            if (root == null) return;
            // 这些控件的 Text 是运行时内容，不能覆盖
            if (!(root is TextBox) && !(root is RichTextBox) && !(root is ListBox) &&
                !(root is ComboBox) && !(root is NumericUpDown))
            {
                _items.Add(new KeyValuePair<Control, string>(root, root.Text));
            }
            foreach (Control c in root.Controls) Hook(c);
        }

        /// <summary>按当前语言把界面刷一遍</summary>
        internal static void Apply()
        {
            foreach (var kv in _items)
            {
                try { if (kv.Key != null && !kv.Key.IsDisposed) kv.Key.Text = S(kv.Value); }
                catch { }
            }
        }

        internal static void Load()
        {
            if (Forced) return;
            try
            {
                if (File.Exists(CfgPath))
                    IsEn = File.ReadAllText(CfgPath, Encoding.UTF8).Trim() == "en";
            }
            catch { }
        }

        internal static void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(CfgPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(CfgPath, IsEn ? "en" : "zh", new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
