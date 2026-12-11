using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace MSModTool
{
    internal sealed class MainForm : Form
    {
        private const string GlobalKey = "M:*";
        private const string GlobalLabel = "★ 所有怪物（全局）";
        private const string SearchHint = "搜索名字…";

        private static readonly Color Bg = Color.FromArgb(30, 31, 38);
        private static readonly Color Bg2 = Color.FromArgb(40, 42, 51);
        private static readonly Color Fg = Color.FromArgb(232, 232, 238);
        private static readonly Color Dim = Color.FromArgb(154, 160, 176);
        private static readonly Color Accent = Color.FromArgb(76, 154, 255);
        private static readonly Color OkColor = Color.FromArgb(62, 207, 142);
        private static readonly Color WarnColor = Color.FromArgb(255, 180, 84);

        // 字段名 -> 中文说明
        private static readonly Dictionary<string, string> FieldZh = new Dictionary<string, string>
        {
            // 效果类
            { "DamageMultiplicator", "伤害倍率" }, { "DamageBonus", "伤害加成" },
            { "DamageValue", "伤害值" }, { "DamageIncrease", "伤害提升" },
            { "HealAmount", "治疗量" }, { "HealValue", "治疗量" },
            { "ShieldAmount", "护盾量" }, { "ShieldConsume", "消耗护盾" },
            { "Multiplicator", "系数" }, { "Modifier", "系数" },
            { "ApplyChance", "触发几率" }, { "Chance", "触发几率" },
            { "ApplyDelay", "生效延迟" }, { "BuffMultiplier", "增益倍率" },
            { "DamageReduction", "伤害减免" }, { "CritDamageBonus", "暴击伤害加成" },
            { "LifestealAmount", "吸血" }, { "DefenseBypass", "无视防御" },
            { "GravityMultiplier", "重力系数" },
            { "ScaleMagic", "魔力系数" }, { "ScaleAttack", "攻击系数" },
            { "ScaleHealth", "生命系数" }, { "ScaleMana", "法力系数" },
            { "ScaleDefense", "防御系数" }, { "ScaleDamage", "伤害系数" },
            { "ScaleTargetHealth", "目标生命系数" }, { "StatScaling", "属性系数" },
            { "Value", "数值" }, { "Bonus", "加成" }, { "Cap", "上限" },
            { "Percent", "百分比" }, { "Count", "数量" }, { "StackCount", "层数" },
            { "TargetCount", "目标数量" }, { "Duration", "持续时间" },
            { "IncreaseValue", "增益值" }, { "IncreaseValue2", "增益值 2" },
            { "Strength", "力度" }, { "ChargeStacks", "蓄能层数" },
            { "SecondaryBuffCount", "附加增益数" }, { "RandomBuffCount", "随机增益数" },
            { "DurationIncrease", "持续时间增加" },
            { "ActionDurationIncrease", "动作时长增加" },
            { "stackCountIncrease", "层数增加" }, { "StackCountIncrease", "层数增加" },
            { "Mana", "耗蓝" }, { "Tier", "层级" }, { "MissChance", "闪避率" },
            { "NegativeStackRemove", "清除负面层数" }, { "Shield", "护盾" },
            { "ShieldBonus", "护盾加成" }, { "BypassAmount", "穿透量" },
            { "ShieldAttackScaling", "护盾攻击系数" }, { "Variable", "变量" },
            // 表现类（一般不用改）
            { "Delay", "延迟" }, { "duration", "时长" }, { "delay", "延迟" },
            { "Rotation", "旋转" }, { "FlashDuration", "闪光时长" },
            { "MultipleEnemiesDelay", "多目标间隔" }, { "AnimElementDelay", "动画延迟" },
            { "Volume", "音量" }, { "Pitch", "音调" }, { "PitchIncrease", "音调递增" },
            { "ShakeDuration", "震动时长" }, { "ShakeStrength", "震动强度" },
            { "StayDuration", "停留时长" }, { "PerEnemyDelay", "每敌延迟" },
            { "PerHitDelay", "每击延迟" }, { "TimeScale", "时间缩放" },
            { "PerEnemyBreakDelay", "破防间隔" },
            { "moveDelay", "移动延迟" }, { "moveDuration", "移动时长" },
            { "moveCurve", "移动曲线" }, { "FrameOffset", "帧偏移" },
            // —— 补全：伤害 / 暴击类 ——
            { "Damage", "伤害" }, { "Multiplier", "倍率" },
            { "AdditionalHitDamage", "额外一击伤害" },
            { "DamageConversion", "伤害转化" }, { "DamagePerAge", "每层岁月伤害" },
            { "DamageAdditionalGlory", "额外荣耀伤害" },
            { "DamageBonusGiant", "对巨人伤害加成" },
            { "MassDamageBonus", "群体伤害加成" },
            { "DamageTreshold", "伤害阈值" }, { "ChampionTreshold", "精英阈值" },
            { "ChampionPercent", "对精英加成" },
            { "CritBonus", "暴击加成" }, { "CritChanceBonus", "暴击率加成" },
            { "CritChanceIncrease", "暴击率提升" }, { "CritChanceReduction", "暴击率降低" },
            { "critChance", "暴击率" }, { "ReduceCritValue", "降低暴击值" },
            { "nonCritDamageIncrease", "非暴击伤害提升" },
            { "damageIncrease", "伤害提升" }, { "damageReduction", "伤害减免" },
            // —— 治疗 / 护盾 ——
            { "HealScale", "治疗系数" }, { "HealChance", "治疗几率" },
            { "HealAttackScale", "治疗·攻击系数" },
            { "HealDefenseScale", "治疗·防御系数" },
            { "HealMagicScale", "治疗·魔力系数" },
            { "HealManaeScale", "治疗·法力系数" },
            { "HealShieldAmount", "治疗护盾量" },
            { "HealShieldReductionValue", "治疗护盾削减值" },
            { "HealthHealPercent", "按生命比例治疗" },
            { "Shielding", "护盾值" }, { "ShieldPercent", "护盾百分比" },
            { "PermadeathShield", "死亡护盾" },
            { "ReductionPercent", "减免百分比" }, { "ReductionBonus", "减免加成" },
            { "ReductionBypass", "减免穿透" },
            // —— 增益 / 减益 ——
            { "BuffChance", "增益几率" }, { "BuffCount", "增益数量" },
            { "buffCount", "增益数量" }, { "BuffIncrease", "增益提升" },
            { "BuffReduce", "增益削减" }, { "BuffTreshold", "增益阈值" },
            { "DebuffCount", "减益数量" }, { "DebuffIncrease", "减益提升" },
            { "DebuffModifier", "减益系数" }, { "DebuffReduction", "减益削减" },
            { "DebuffResistance", "减益抗性" }, { "DebuffStacks", "减益层数" },
            { "chance", "几率" }, { "TriggerChance", "触发几率" },
            { "PassiveChance", "被动几率" }, { "OnHitChanceMultiplier", "命中几率倍率" },
            // —— 属性 / 系数 ——
            { "AttackBonus", "攻击加成" }, { "AttackScaling", "攻击系数" },
            { "MagicBonus", "魔力加成" }, { "MagicScaling", "魔力系数" },
            { "DefenseBonus", "防御加成" }, { "DefenseScale", "防御系数" },
            { "DefenseScaling", "防御系数" }, { "ScalingDefense", "防御系数" },
            { "ScalingMagic", "魔力系数" }, { "HealthPercent", "生命百分比" },
            { "HealthRating", "生命评级" }, { "HealthTreshhold", "生命阈值" },
            { "ManaAmount", "法力值" }, { "ManaIncrease", "法力提升" },
            { "ManaReduction", "法力削减" }, { "ManaRegeneration", "法力回复" },
            { "ManaRegenValue", "法力回复值" }, { "ManaScaling", "法力系数" },
            { "ManaThreshhold", "法力阈值" }, { "PerMaxMana", "每点最大法力" },
            { "PerMana", "每点法力" }, { "PerHealth", "每点生命" },
            { "EmpowerValue", "强化值" }, { "Improve", "提升" },
            { "Increase", "提升" }, { "IncreaseAmount", "提升量" },
            { "ModifyValue", "调整值" }, { "ReduceValue", "降低值" },
            { "Threshold", "阈值" }, { "Distance", "距离" },
            // —— 特殊机制 ——
            { "BurnChance", "灼烧几率" }, { "BurnStacks", "灼烧层数" },
            { "ChillChance", "冰冻几率" }, { "ChillStacks", "冰冻层数" },
            { "ShockChance", "感电几率" }, { "BleedDamage", "流血伤害" },
            { "BleedIncrease", "流血提升" }, { "DodgeChance", "闪避几率" },
            { "HitChance", "命中几率" }, { "HitCounter", "命中计数" },
            { "ReduceDodgeValue", "降低闪避值" },
            { "ReflectAmount", "反弹量" }, { "ReflectChance", "反弹几率" },
            { "ReflectKeeperBattles", "守护者战反弹" },
            { "ChargeCount", "蓄能数量" },
            { "ChargeStacksNeeded", "所需蓄能层数" },
            { "AgeStackCount", "岁月层数" }, { "AdditionalStacks", "附加层数" },
            { "StacksRemove", "清除层数" }, { "MassStacksRemove", "群体清除层数" },
            { "StacksRequired", "所需层数" }, { "TargetEnemies", "目标敌人数" },
            { "ConversionAmount", "转化量" }, { "ConversionRate", "转化率" },
            { "CopyAmount", "复制量" }, { "LifestealPercent", "吸血百分比" },
            { "GoldIncrease", "金币提升" }, { "AfterTargetRunOut", "目标耗尽后" },
            { "increaseValue", "增益值" },
            // —— 纯动画 / 时序（默认折叠）——
            { "SecondHitDelay", "第二击延迟" }, { "StartOffset", "起始偏移" },
            { "TimeToTarget", "抵达时间" },
        };

        // 纯表现类参数：默认折叠，避免干扰
        private static readonly HashSet<string> Cosmetic = new HashSet<string>
        {
            "Delay", "duration", "delay", "Rotation", "FlashDuration",
            "MultipleEnemiesDelay", "AnimElementDelay", "Volume", "Pitch",
            "PitchIncrease", "ShakeDuration", "ShakeStrength", "StayDuration",
            "PerEnemyDelay", "PerHitDelay", "TimeScale", "PerEnemyBreakDelay",
            "moveDelay", "moveDuration", "moveCurve", "FrameOffset",
            "SecondHitDelay", "StartOffset", "TimeToTarget", "Distance",
        };

        private string _game = "";
        private readonly Dictionary<string, Dictionary<string, StatEdit>> _edits =
            new Dictionary<string, Dictionary<string, StatEdit>>();
        private bool _loading;
        private bool _suppressPick;

        private List<MonsterInfo> _monsters = new List<MonsterInfo>();
        private List<CompInfo> _comps = new List<CompInfo>();
        private SkillTreeData _tree = new SkillTreeData();

        private string _currentMon = GlobalKey;
        private string _currentComp = "";
        private string _currentSkill = "";
        private readonly List<string> _visMon = new List<string>();
        private readonly List<string> _visComp = new List<string>();
        private readonly List<string> _visTree = new List<string>();
        // 与 _visTree 一一对应的图标下标，-1 = 没有
        private readonly List<int> _visTreeIcon = new List<int>();
        // 上面那个下标是立绘（true）还是技能图标（false）
        private readonly List<bool> _visTreeIsPic = new List<bool>();

        private Label _lblPath, _lblEnv, _lblMonTitle, _lblCompTitle;
        private TextBox _txtMonSearch, _txtCompSearch, _txtTreeSearch;
        private ListBox _lstMon, _lstComp, _lstTree;
        private readonly ComboBox[] _cmbMode = new ComboBox[5];
        private readonly TextBox[] _txtValue = new TextBox[5];
        private RichTextBox _log;
        private Button _tabMon, _tabComp, _tabTree;
        private Panel _panelMon, _panelComp, _panelTree;
        private TableLayoutPanel _compRows;
        private readonly List<Control> _compRowWidgets = new List<Control>();

        // 技能树页
        private TreeCanvas _canvas;
        private TreeMonster _treeMon;
        private int _currentTier = -1, _currentIndex = -1;
        private ComboBox _cmbTree;
        private Label _lblTreeCount;
        private Button _btnSwap, _btnUnswap;
        private Button _btnLight, _btnDark;
        private readonly Button[] _btnUlt = new Button[3];
        private PictureBox _picSkill;
        private Label _lblSkillTitle, _lblSkillMeta, _lblSkillDesc;
        private TableLayoutPanel _skillRows;
        private Panel _skillScroll;
        private readonly List<Control> _skillRowWidgets = new List<Control>();
        private CheckBox _chkCosmetic;
        private readonly Dictionary<int, Bitmap> _bigIcons = new Dictionary<int, Bitmap>();
        private int _tabIndex;

        public MainForm()
        {
            _monsters = Core.LoadMonsters();
            _comps = Core.LoadComponents();
            _tree = SkillTreeData.Load();
            Lang.Load();
            BuildUi();
            Lang.Hook(this);       // 记下每个控件的中文原文，供切换时替换
            Lang.Apply();
            _game = Core.DetectGame();
            if (!string.IsNullOrEmpty(_game))
                foreach (var kv in Core.LoadState(_game)) _edits[kv.Key] = kv.Value;

            UpdatePathLabel();
            RefreshEnv();
            RefreshMonList();
            RefreshCompList();
            RefreshTreeList();
            ShowMonster(GlobalKey);
            Say("欢迎使用。按顺序做：① 安装环境　② 改数值　③ 保存，然后启动游戏。");
            Say(string.IsNullOrEmpty(_game) ? "没找到游戏目录，请点【选择目录】手动指定。"
                                            : "已找到游戏目录。");
            Say("三个页签：怪物数值 / 技能·被动（按类改）/ 技能树（按怪改，带图标）。");
            if (_tree.Monsters.Count > 0)
                Say("已载入 " + _tree.Monsters.Count + " 只怪的技能树、共 " + _tree.Skills.Count + " 个技能。");
        }

        // ---------------- 界面 ----------------
        private void BuildUi()
        {
            Text = "圣所可视化　by y1jiao";
            ClientSize = new Size(1240, 900);
            MinimumSize = new Size(1100, 800);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            ForeColor = Fg;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Bg,
                Padding = new Padding(16, 12, 16, 12)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
            Controls.Add(root);

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildStep1(), 0, 1);
            root.Controls.Add(BuildTabs(), 0, 2);
            root.Controls.Add(BuildStep3(), 0, 3);
            root.Controls.Add(BuildLog(), 0, 4);
        }

        private Label Title(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                ForeColor = Accent
            };
        }

        private Button FlatBtn(string text, Color back, Color fore, int w = 0, int h = 34)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
                Height = h,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            if (w > 0) b.Width = w;
            return b;
        }

        private Panel BuildHeader()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            p.Controls.Add(new Label
            {
                Text = "圣所可视化",
                AutoSize = true,
                Location = new Point(0, 0),
                Font = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold),
                ForeColor = Fg
            });
            p.Controls.Add(new Label
            {
                Text = "Sanctuary Visual　·　Monster Sanctuary 可视化 Mod 编辑器　·　by y1jiao",
                AutoSize = true,
                Location = new Point(276, 14),
                Font = new Font("Microsoft YaHei UI", 9f),
                ForeColor = Color.FromArgb(120, 128, 150)
            });
            p.Controls.Add(new Label
            {
                Text = "游戏目录：", AutoSize = true, Location = new Point(2, 44), ForeColor = Dim
            });
            _lblPath = new Label
            {
                Text = "未找到", AutoSize = true, Location = new Point(74, 44),
                ForeColor = Dim, MaximumSize = new Size(760, 0)
            };
            p.Controls.Add(_lblPath);

            var lang = FlatBtn(Lang.IsEn ? "中文" : "English", Color.FromArgb(51, 54, 74), Fg, 78, 26);
            lang.Location = new Point(1060, 8);
            lang.Click += (s2, e2) =>
            {
                Lang.IsEn = !Lang.IsEn;
                Lang.Save();
                Lang.Apply();
                lang.Text = Lang.IsEn ? "中文" : "English";
                RefreshMonList();
                RefreshCompList();
                RefreshTreeList();
                // 右侧的数值行是建一次反复复用的，语言变了必须重建，
                // 否则只有静态控件会变，字段名和「倍率 ×」还是旧语言
                ShowMonster(_currentMon);
                if (!string.IsNullOrEmpty(_currentComp)) ShowComp(_currentComp);
                if (_treeMon != null)
                {
                    RefreshShiftBar();
                    RefreshUltBar();
                    if (_currentTier > 0) ShowSkillAt(_currentTier, _currentIndex);
                }
                _canvas.Invalidate();
                Say(Lang.IsEn ? "Language: English" : "界面语言：中文");
            };
            p.Controls.Add(lang);

            var browse = FlatBtn("选择目录", Color.FromArgb(51, 54, 74), Fg, 88, 30);
            browse.Location = new Point(2, 66);
            browse.Click += (s, e) => PickGame();
            p.Controls.Add(browse);

            _lblEnv = new Label
            {
                Text = "检查中…", AutoSize = true, Location = new Point(100, 72),
                ForeColor = WarnColor, Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold)
            };
            p.Controls.Add(_lblEnv);
            return p;
        }

        private Panel BuildStep1()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            p.Controls.Add(Title("第 1 步　安装 Mod 环境（只需一次）"));
            var b1 = FlatBtn("安装 / 修复", Accent, Color.FromArgb(11, 18, 32), 108);
            b1.Location = new Point(0, 32);
            b1.Click += (s, e) => DoInstall();
            p.Controls.Add(b1);

            var b2 = FlatBtn("卸载恢复原版", Color.FromArgb(51, 54, 74), Fg, 118);
            b2.Location = new Point(118, 32);
            b2.Click += (s, e) => DoUninstall();
            p.Controls.Add(b2);

            p.Controls.Add(new Label
            {
                Text = "安装会备份游戏原文件，可随时点『卸载恢复原版』还原。",
                AutoSize = true, Location = new Point(248, 40), ForeColor = Dim
            });
            return p;
        }

        private Control BuildTabs()
        {
            var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Bg };

            var bar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Bg };
            _tabMon = FlatBtn("① 怪物数值", Accent, Color.FromArgb(11, 18, 32), 132, 34);
            _tabMon.Location = new Point(0, 0);
            _tabMon.Click += (s, e) => SwitchTab(0);
            bar.Controls.Add(_tabMon);

            _tabComp = FlatBtn("② 技能 / 被动", Color.FromArgb(51, 54, 74), Fg, 132, 34);
            _tabComp.Location = new Point(138, 0);
            _tabComp.Click += (s, e) => SwitchTab(1);
            bar.Controls.Add(_tabComp);

            _tabTree = FlatBtn("③ 技能树（看图改）", Color.FromArgb(51, 54, 74), Fg, 156, 34);
            _tabTree.Location = new Point(276, 0);
            _tabTree.Click += (s, e) => SwitchTab(2);
            bar.Controls.Add(_tabTree);
            wrap.Controls.Add(bar);

            var host = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 6, 0, 0) };
            wrap.Controls.Add(host);
            host.BringToFront();

            _panelMon = BuildMonsterPanel();
            _panelComp = BuildCompPanel();
            _panelTree = BuildTreePanel();
            _panelMon.Dock = DockStyle.Fill;
            _panelComp.Dock = DockStyle.Fill;
            _panelTree.Dock = DockStyle.Fill;
            _panelComp.Visible = false;
            _panelTree.Visible = false;
            host.Controls.Add(_panelMon);
            host.Controls.Add(_panelComp);
            host.Controls.Add(_panelTree);
            return wrap;
        }

        // ---------------- ③ 技能树页 ----------------
        private Panel BuildTreePanel()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Bg
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 344));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            p.Controls.Add(body);

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _txtTreeSearch = MakeSearch();
            _txtTreeSearch.TextChanged += (s, e) => RefreshTreeList();
            left.Controls.Add(WrapSearch(_txtTreeSearch), 0, 0);

            _lstTree = MakeList();
            // 名字左边带一张图标，用自绘实现
            _lstTree.DrawMode = DrawMode.OwnerDrawFixed;
            _lstTree.ItemHeight = 26;
            _lstTree.DrawItem += DrawTreeItem;
            _lstTree.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressPick || _lstTree.SelectedIndex < 0 ||
                    _lstTree.SelectedIndex >= _visTree.Count) return;
                ShowTreeMonster(_visTree[_lstTree.SelectedIndex]);
            };
            left.Controls.Add(_lstTree, 0, 1);
            body.Controls.Add(left, 0, 0);

            _canvas = new TreeCanvas { Dock = DockStyle.Fill, Margin = new Padding(12, 0, 12, 0) };
            _canvas.SetData(_tree);
            _canvas.NodeClicked += ShowSkillAt;
            _canvas.SwapOf = (treeId, t, i) => GetSwap(treeId, t, i);
            _canvas.HasEdits = k => _edits.ContainsKey("S:" + k);

            var canvasWrap = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Bg,
                Margin = new Padding(12, 0, 12, 0)
            };
            canvasWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            canvasWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            canvasWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            canvasWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var treeBar = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            treeBar.Controls.Add(new Label
            {
                Text = "技能树：", AutoSize = true, Location = new Point(0, 5), ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            });
            _cmbTree = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(51, 54, 74),
                ForeColor = Fg,
                Location = new Point(60, 2),
                Width = 240,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            };
            _cmbTree.SelectedIndexChanged += (s, e) =>
            {
                if (_loading || _treeMon == null) return;
                _canvas.Show(_treeMon, _cmbTree.SelectedIndex);
                _currentTier = _currentIndex = -1;
                _currentSkill = "";
            };
            treeBar.Controls.Add(_cmbTree);
            _lblTreeCount = new Label
            {
                Text = "", AutoSize = true, Location = new Point(310, 5), ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            };
            treeBar.Controls.Add(_lblTreeCount);

            canvasWrap.Controls.Add(treeBar, 0, 0);
            canvasWrap.Controls.Add(BuildShiftBar(), 0, 1);
            canvasWrap.Controls.Add(BuildUltBar(), 0, 2);
            canvasWrap.Controls.Add(_canvas, 0, 3);
            body.Controls.Add(canvasWrap, 1, 0);

            body.Controls.Add(BuildSkillDetail(), 2, 0);
            return p;
        }

        /// <summary>必杀技那一行：每只怪 3 个，各一个按钮</summary>
        private Panel BuildUltBar()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            bar.Controls.Add(new Label
            {
                Text = "必杀技：", AutoSize = true, Location = new Point(0, 5), ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            });

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = FlatBtn("—", Color.FromArgb(51, 54, 74), Fg, 104, 24);
                b.Location = new Point(64 + i * 110, 2);
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Visible = false;
                b.Click += (s, e) => PickUlt(idx);
                bar.Controls.Add(b);
                _btnUlt[i] = b;
            }
            return bar;
        }

        /// <summary>光/暗转化那一行：显示当前转化被动，可点「换」替换</summary>
        private Panel BuildShiftBar()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = Bg };

            bar.Controls.Add(new Label
            {
                Text = "光明转化：", AutoSize = true, Location = new Point(0, 5), ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            });
            _btnLight = FlatBtn("—", Color.FromArgb(51, 54, 74), Fg, 130, 24);
            _btnLight.Location = new Point(64, 2);
            _btnLight.TextAlign = ContentAlignment.MiddleLeft;
            _btnLight.Click += (s, e) => PickShift("light");
            bar.Controls.Add(_btnLight);

            bar.Controls.Add(new Label
            {
                Text = "黑暗转化：", AutoSize = true, Location = new Point(206, 5), ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            });
            _btnDark = FlatBtn("—", Color.FromArgb(51, 54, 74), Fg, 130, 24);
            _btnDark.Location = new Point(270, 2);
            _btnDark.TextAlign = ContentAlignment.MiddleLeft;
            _btnDark.Click += (s, e) => PickShift("dark");
            bar.Controls.Add(_btnDark);

            return bar;
        }

        private Panel BuildSkillDetail()
        {
            var wrap = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Bg2,
                Padding = new Padding(12, 10, 10, 10)
            };

            _skillScroll = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Bg2, AutoScroll = true
            };
            wrap.Controls.Add(_skillScroll);

            _skillRows = new TableLayoutPanel
            {
                Dock = DockStyle.Top, ColumnCount = 3, BackColor = Bg2,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            _skillRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
            _skillRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            _skillRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            _skillScroll.Controls.Add(_skillRows);

            _chkCosmetic = new CheckBox
            {
                Text = "显示表现类参数（延迟 / 音量等）",
                Dock = DockStyle.Top, Height = 24,
                ForeColor = Dim, BackColor = Bg2,
                Font = new Font("Microsoft YaHei UI", 8.5f)
            };
            _chkCosmetic.CheckedChanged += (s, e) =>
            {
                if (_currentTier >= 1) ShowSkillAt(_currentTier, _currentIndex);
            };
            wrap.Controls.Add(_chkCosmetic);

            _lblSkillDesc = new Label
            {
                Text = "左边选怪物，再点技能树上的图标，就能看到并修改这个技能。",
                Dock = DockStyle.Top, Height = 96,
                ForeColor = Color.FromArgb(178, 185, 200),
                Font = new Font("Microsoft YaHei UI", 8.6f)
            };
            wrap.Controls.Add(_lblSkillDesc);

            var head = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Bg2 };
            _picSkill = new PictureBox
            {
                Location = new Point(0, 0), Size = new Size(52, 52),
                BackColor = Color.FromArgb(24, 25, 31), BorderStyle = BorderStyle.None
            };
            head.Controls.Add(_picSkill);

            _lblSkillTitle = new Label
            {
                Text = "点技能树上的图标",
                Location = new Point(60, 0), AutoSize = false, Width = 258, Height = 38,
                Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), ForeColor = Fg
            };
            head.Controls.Add(_lblSkillTitle);

            _lblSkillMeta = new Label
            {
                Text = "", Location = new Point(60, 38), AutoSize = true, ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.6f)
            };
            head.Controls.Add(_lblSkillMeta);

            _btnSwap = FlatBtn("换成别的技能…", Color.FromArgb(51, 54, 74), Fg, 150, 28);
            _btnSwap.Location = new Point(0, 60);
            _btnSwap.Enabled = false;
            _btnSwap.Click += (s, e) => PickReplacement();
            head.Controls.Add(_btnSwap);

            _btnUnswap = FlatBtn("还原", Color.FromArgb(51, 54, 74), Dim, 64, 28);
            _btnUnswap.Location = new Point(156, 60);
            _btnUnswap.Enabled = false;
            _btnUnswap.Click += (s, e) => ClearSwap();
            head.Controls.Add(_btnUnswap);
            wrap.Controls.Add(head);
            return wrap;
        }

        private void RefreshTreeList()
        {
            if (_lstTree == null) return;
            var kw = Keyword(_txtTreeSearch);
            _lstTree.BeginUpdate();
            _lstTree.Items.Clear();
            _visTree.Clear();
            _visTreeIcon.Clear();
            _visTreeIsPic.Clear();
            foreach (var m in _tree.Monsters)
            {
                if (kw.Length > 0
                    && (m.En ?? "").ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && (m.Zh ?? "").IndexOf(kw, StringComparison.Ordinal) < 0
                    && (m.Go ?? "").ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0)
                    continue;
                _lstTree.Items.Add(m.Display + (HasTreeEdits(m) ? "  ✎" : ""));
                _visTree.Add(m.Go);
                if (m.Pic >= 0) { _visTreeIcon.Add(m.Pic); _visTreeIsPic.Add(true); }
                else { _visTreeIcon.Add(MonsterIcon(m)); _visTreeIsPic.Add(false); }
            }
            _lstTree.EndUpdate();

            int i = _treeMon == null ? -1 : _visTree.IndexOf(_treeMon.Go);
            if (i >= 0) { _suppressPick = true; _lstTree.SelectedIndex = i; _suppressPick = false; }
        }

        /// <summary>
        /// 列表里每只怪左边那张图标。游戏里的怪物立绘不在技能图集里，
        /// 这里用它第一棵树的起手技能当标识 —— 至少每只怪都不一样，也看得出是什么流派。
        /// </summary>
        private int MonsterIcon(TreeMonster m)
        {
            foreach (var td in m.Trees)
            {
                for (int t = 0; t < td.Tiers.Count; t++)
                {
                    if (td.Tiers[t].Count == 0) continue;
                    var n = _tree.Skill(td.Tiers[t][0]);
                    if (n != null && n.Icon >= 0) return n.Icon;
                }
            }
            return -1;
        }

        private void DrawTreeItem(object sender, DrawItemEventArgs e)
        {
            if (_lstTree == null || e.Index < 0 || e.Index >= _lstTree.Items.Count) return;
            var g = e.Graphics;
            bool sel = (e.State & DrawItemState.Selected) != 0;

            using (var b = new SolidBrush(sel ? Color.FromArgb(51, 54, 74) : Bg2))
                g.FillRectangle(b, e.Bounds);

            int x = e.Bounds.X + 4;
            if (e.Index < _visTreeIcon.Count)
            {
                int idx = _visTreeIcon[e.Index];
                bool isPic = e.Index < _visTreeIsPic.Count && _visTreeIsPic[e.Index];
                var bmp = idx < 0 ? null : (isPic ? _tree.Portrait(idx) : _tree.Icon(idx));
                if (bmp != null)
                {
                    int side = 22;
                    var r = new Rectangle(x, e.Bounds.Y + (e.Bounds.Height - side) / 2, side, side);
                    var prevI = g.InterpolationMode;
                    var prevP = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(bmp, r);
                    g.InterpolationMode = prevI;
                    g.PixelOffsetMode = prevP;
                    x += side + 6;
                }
            }

            var txt = _lstTree.Items[e.Index] == null ? "" : _lstTree.Items[e.Index].ToString();
            var tr = new Rectangle(x, e.Bounds.Y, Math.Max(0, e.Bounds.Right - x - 4), e.Bounds.Height);
            TextRenderer.DrawText(g, txt, _lstTree.Font, tr, sel ? Accent : Fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private bool HasTreeEdits(TreeMonster m)
        {
            foreach (var tree in m.Trees)
                if (_edits.ContainsKey("T:" + tree.Id)) return true;
            if (_edits.ContainsKey(ShiftKey(m.Go, "light")) ||
                _edits.ContainsKey(ShiftKey(m.Go, "dark"))) return true;
            for (int i = 0; i < m.Ultimates.Count; i++)
                if (_edits.ContainsKey(UltKey(m.Go, i))) return true;
            foreach (var tree in m.Trees)
                foreach (var tier in tree.Tiers)
                    foreach (var k in tier)
                        if (_edits.ContainsKey("S:" + k)) return true;
            return false;
        }

        private void ShowTreeMonster(string go)
        {
            TreeMonster hit = null;
            foreach (var m in _tree.Monsters) if (m.Go == go) { hit = m; break; }
            _treeMon = hit;
            _currentSkill = "";
            _currentTier = _currentIndex = -1;

            _loading = true;
            _cmbTree.Items.Clear();
            if (hit != null)
            {
                for (int i = 0; i < hit.Trees.Count; i++)
                {
                    string head = Lang.IsEn ? "Tree " + (i + 1) : "树 " + (i + 1);
                    var td = hit.Trees[i];
                    // 有的树不是从第 1 层开始的，要取第一个非空层
                    int ft = -1;
                    for (int t = 0; t < td.Tiers.Count; t++)
                        if (td.Tiers[t].Count > 0) { ft = t; break; }
                    if (ft >= 0)
                    {
                        // 下拉框显示这棵树「原本」的起手技能，换过之后也还能认出是哪棵
                        var n = _tree.Skill(td.Tiers[ft][0]);
                        if (n != null) head += " · " + n.Display;
                    }
                    _cmbTree.Items.Add(head);
                }
                if (_cmbTree.Items.Count > 0) _cmbTree.SelectedIndex = 0;
            }
            _loading = false;

            _canvas.Show(hit, 0);
            _lblTreeCount.Text = hit == null ? ""
                : (Lang.IsEn ? hit.Trees.Count + " trees" : "共 " + hit.Trees.Count + " 棵");
            RefreshShiftBar();
            RefreshUltBar();

            _lblSkillTitle.Text = hit == null ? "点技能树上的图标" : hit.Display;
            _lblSkillMeta.Text = hit == null ? "" : "点图标可以改数值，也可以换成别的技能";
            _lblSkillDesc.Text = hit == null
                ? "左边选怪物，再点技能树上的图标，就能看到并修改这个技能。"
                : "一只怪通常有好几棵技能树（每条主技能线一棵），用上面的下拉框切换。\r\n" +
                  "点图标 → 改数值；点「换成别的技能…」→ 把这个位置的技能换掉。";
            _picSkill.Image = null;
            _btnSwap.Enabled = false;
            _btnUnswap.Enabled = false;
            ClearSkillRows();
        }

        // ---------- 光 / 暗转化 ----------
        private static string ShiftKey(string go, string kind) { return "L:" + go + "|" + kind; }

        private string GetShift(string go, string kind, string orig)
        {
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(ShiftKey(go, kind), out d) || d == null) return orig;
            StatEdit e;
            return d.TryGetValue("to", out e) && e != null && !string.IsNullOrEmpty(e.Text) ? e.Text : orig;
        }

        private void SetShift(string go, string kind, string to, string orig)
        {
            var key = ShiftKey(go, kind);
            if (string.IsNullOrEmpty(to) || to == orig)
            {
                _edits.Remove(key);          // 换回原样就不写规则
                return;
            }
            _edits[key] = new Dictionary<string, StatEdit>
            {
                { "to", new StatEdit { Mode = "swap", Value = 0, Text = to } }
            };
        }

        private void RefreshShiftBar()
        {
            if (_btnLight == null || _btnDark == null) return;
            if (_treeMon == null)
            {
                _btnLight.Text = "—"; _btnDark.Text = "—";
                _btnLight.Enabled = _btnDark.Enabled = false;
                return;
            }
            _btnLight.Enabled = _btnDark.Enabled = true;
            _btnLight.Text = ShiftLabel(_treeMon.Light, _treeMon.Go, "light");
            _btnDark.Text = ShiftLabel(_treeMon.Dark, _treeMon.Go, "dark");
            _btnLight.ForeColor = GetShift(_treeMon.Go, "light", _treeMon.Light) != _treeMon.Light
                ? Color.FromArgb(214, 132, 255) : Fg;
            _btnDark.ForeColor = GetShift(_treeMon.Go, "dark", _treeMon.Dark) != _treeMon.Dark
                ? Color.FromArgb(214, 132, 255) : Fg;
        }

        private string ShiftLabel(string orig, string go, string kind)
        {
            var key = GetShift(go, kind, orig);
            var n = _tree.Skill(key);
            return n == null ? (string.IsNullOrEmpty(key) ? "—" : key) : n.Display;
        }

        private void PickShift(string kind)
        {
            if (_treeMon == null) return;
            string orig = kind == "dark" ? _treeMon.Dark : _treeMon.Light;
            string cur = GetShift(_treeMon.Go, kind, orig);
            var node = _tree.Skill(cur);
            string title = node == null ? cur : node.Title;
            using (var dlg = new SkillPickerForm(_tree,
                "给「" + _treeMon.Display + "」的" + (kind == "dark" ? "黑暗" : "光明") +
                "转化换一个被动（现在是：" + title + "）："))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (string.IsNullOrEmpty(dlg.Picked)) return;
                SetShift(_treeMon.Go, kind, dlg.Picked, orig);
                RefreshShiftBar();
                MarkTreeItem();
                var nn = _tree.Skill(dlg.Picked);
                Say("已替换转化：" + _treeMon.Display + " " + (kind == "dark" ? "黑暗" : "光明") +
                    " → " + (nn == null ? dlg.Picked : nn.Display));
            }
        }

        // ---------- 必杀技 ----------
        private static string UltKey(string go, int i) { return "B:" + go + "|" + i; }

        private string GetUlt(string go, int i, string orig)
        {
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(UltKey(go, i), out d) || d == null) return orig;
            StatEdit e;
            return d.TryGetValue("to", out e) && e != null && !string.IsNullOrEmpty(e.Text) ? e.Text : orig;
        }

        private void SetUlt(string go, int i, string to, string orig)
        {
            var key = UltKey(go, i);
            if (string.IsNullOrEmpty(to) || to == orig) { _edits.Remove(key); return; }
            _edits[key] = new Dictionary<string, StatEdit>
            {
                { "to", new StatEdit { Mode = "swap", Value = 0, Text = to } }
            };
        }

        /// <summary>必杀技只能换成必杀技，否则游戏里放不出来</summary>
        private HashSet<string> UltPool()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in _tree.Monsters)
                foreach (var u in m.Ultimates)
                    if (!string.IsNullOrEmpty(u)) set.Add(u);
            return set;
        }

        private void RefreshUltBar()
        {
            for (int i = 0; i < _btnUlt.Length; i++)
            {
                var b = _btnUlt[i];
                if (b == null) continue;
                if (_treeMon == null || i >= _treeMon.Ultimates.Count)
                {
                    b.Visible = false;
                    continue;
                }
                b.Visible = true;
                var orig = _treeMon.Ultimates[i];
                var cur = GetUlt(_treeMon.Go, i, orig);
                var n = _tree.Skill(cur);
                b.Text = n == null ? cur : n.Display;
                b.ForeColor = cur != orig ? Color.FromArgb(214, 132, 255) : Fg;
            }
        }

        private void PickUlt(int i)
        {
            if (_treeMon == null || i >= _treeMon.Ultimates.Count) return;
            var orig = _treeMon.Ultimates[i];
            var cur = GetUlt(_treeMon.Go, i, orig);
            var node = _tree.Skill(cur);
            using (var dlg = new SkillPickerForm(_tree,
                "给「" + _treeMon.Display + "」的第 " + (i + 1) + " 个必杀技换一个（现在是：" +
                (node == null ? cur : node.Title) + "）：", UltPool()))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (string.IsNullOrEmpty(dlg.Picked)) return;
                SetUlt(_treeMon.Go, i, dlg.Picked, orig);
                RefreshUltBar();
                MarkTreeItem();
                var nn = _tree.Skill(dlg.Picked);
                Say("已替换必杀技：" + _treeMon.Display + " #" + (i + 1) + " → " +
                    (nn == null ? dlg.Picked : nn.Display));
            }
        }

        private string GetSwap(string treeId, int tier, int index)
        {            if (string.IsNullOrEmpty(treeId)) return null;
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue("T:" + treeId, out d) || d == null) return null;
            StatEdit e;
            if (!d.TryGetValue(tier + "|" + index, out e) || e == null) return null;
            return e.Mode == "swap" ? e.Text : null;
        }

        private void SetSwap(string treeId, int tier, int index, string to)
        {
            if (string.IsNullOrEmpty(treeId)) return;
            var key = "T:" + treeId;
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(key, out d))
            {
                d = new Dictionary<string, StatEdit>();
                _edits[key] = d;
            }
            var fk = tier + "|" + index;
            if (string.IsNullOrEmpty(to)) d.Remove(fk);
            else d[fk] = new StatEdit { Mode = "swap", Value = 0, Text = to };
            if (d.Count == 0) _edits.Remove(key);
        }

        private void PickReplacement()
        {
            if (_treeMon == null || _currentTier < 1) return;
            var orig = _canvas.KeyAt(_currentTier, _currentIndex);
            using (var dlg = new SkillPickerForm(_tree,
                "给「" + (_tree.Skill(orig) == null ? orig : _tree.Skill(orig).Title) + "」这个位置换一个技能："))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (string.IsNullOrEmpty(dlg.Picked) || dlg.Picked == orig) return;
                SetSwap(_canvas.CurrentTreeId, _currentTier, _currentIndex, dlg.Picked);
                var newName = _tree.Skill(dlg.Picked);
                Say("已替换：" + _treeMon.Display + " 第" + _currentTier + "层 #" +
                    (_currentIndex + 1) + " → " + (newName == null ? dlg.Picked : newName.Display));
                _canvas.Invalidate();
                MarkTreeItem();
                ShowSkillAt(_currentTier, _currentIndex);
            }
        }

        private void ClearSwap()
        {
            if (_treeMon == null || _currentTier < 1) return;
            SetSwap(_canvas.CurrentTreeId, _currentTier, _currentIndex, null);
            Say("已还原：" + _treeMon.Display + " 第" + _currentTier + "层 #" + (_currentIndex + 1));
            _canvas.Invalidate();
            MarkTreeItem();
            ShowSkillAt(_currentTier, _currentIndex);
        }

        private void ClearSkillRows()
        {
            foreach (var w in _skillRowWidgets) w.Dispose();
            _skillRowWidgets.Clear();
            _skillRows.Controls.Clear();
            _skillRows.RowStyles.Clear();
            _skillRows.RowCount = 0;
        }

        private Bitmap BigIcon(int idx)
        {
            if (idx < 0) return null;
            Bitmap b;
            if (_bigIcons.TryGetValue(idx, out b)) return b;
            var src = _tree.Icon(idx);
            if (src == null) return null;
            b = new Bitmap(52, 52);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, new Rectangle(0, 0, 52, 52));
            }
            _bigIcons[idx] = b;
            return b;
        }

        private void ShowSkillAt(int tier, int index)
        {
            _currentTier = tier;
            _currentIndex = index;
            var key = _canvas.KeyAt(tier, index);
            var origKey = _canvas.OrigKeyAt(tier, index);
            _currentSkill = key;

            bool swapped = key != null && key != origKey;
            _btnSwap.Enabled = _treeMon != null;
            _btnUnswap.Enabled = swapped;

            var node = _tree.Skill(key);
            if (node == null)
            {
                _lblSkillTitle.Text = "（这个技能没有数据）";
                _lblSkillMeta.Text = "";
                ClearSkillRows();
                return;
            }

            _lblSkillTitle.Text = node.Title;
            _lblSkillMeta.Text = (node.IsPassive ? Lang.S("被动技能") : Lang.S("主动技能")) +
                                 (node.Mana > 0 ? (Lang.IsEn ? "　Mana " + node.Mana
                                                             : "　耗蓝 " + node.Mana) : "");
            if (swapped)
            {
                var orig = _tree.Skill(origKey);
                _lblSkillMeta.Text += (Lang.IsEn ? "　|　was: " : "　｜　原：") +
                    (orig == null ? origKey : orig.Display);
            }
            var descText = Lang.IsEn && !string.IsNullOrEmpty(node.DescEn) ? node.DescEn : node.Desc;
            _lblSkillDesc.Text = string.IsNullOrEmpty(descText)
                ? Lang.S("（这个技能没有文字说明，直接改下面的数值即可）")
                : descText;
            _picSkill.Image = BigIcon(node.Icon);

            ClearSkillRows();

            // 可改字段：效果类在前，表现类垫底
            var list = new List<SkillField>(node.Fields);
            if (node.Mana > 0)
                list.Insert(0, new SkillField { Comp = "BaseAction", Name = "Mana", Type = "int", Value = node.Mana });
            if (!_chkCosmetic.Checked)
                list = list.Where(f => !Cosmetic.Contains(f.Name)).ToList();
            else
                list = list.OrderBy(f => Cosmetic.Contains(f.Name) ? 1 : 0).ToList();

            if (list.Count == 0)
            {
                var none = new Label
                {
                    Text = "这个技能没有可改的数值。",
                    Dock = DockStyle.Top, Height = 26, ForeColor = Dim,
                    Margin = new Padding(0, 4, 0, 0)
                };
                _skillRows.Controls.Add(none, 0, 0);
                _skillRows.RowCount = 1;
                _skillRowWidgets.Add(none);
                return;
            }

            var dkey = "S:" + key;
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(dkey, out d)) d = null;

            _loading = true;
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                string label;
                if (Lang.IsEn) label = SplitCamel(f.Name);
                else if (!FieldZh.TryGetValue(f.Name, out label)) label = SplitCamel(f.Name);
                if (Cosmetic.Contains(f.Name)) label += Lang.IsEn ? " (cosmetic)" : "（表现）";

                var lb = new Label
                {
                    Text = label, AutoSize = false, Width = 154, Height = 26,
                    ForeColor = Cosmetic.Contains(f.Name) ? Dim : Fg,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(0, 3, 0, 3)
                };
                var cb = MakeCombo(Point.Empty, 100);
                var tb = MakeValueBox(Point.Empty, 84);
                cb.Margin = new Padding(0, 3, 8, 3);
                tb.Margin = new Padding(0, 5, 0, 3);

                StatEdit e = null;
                if (d != null) d.TryGetValue(f.Key, out e);
                cb.SelectedIndex = e == null ? 0 : (e.Mode == "set" ? 1 : (e.Mode == "add" ? 2 : 0));
                tb.Text = Fmt(e == null ? 1.0 : e.Value);

                var fkey = f.Key;
                cb.SelectedIndexChanged += (s, ev) => OnSkillFieldChanged(fkey, cb, tb);
                tb.TextChanged += (s, ev) => OnSkillFieldChanged(fkey, cb, tb);

                _skillRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                _skillRows.Controls.Add(lb, 0, i);
                _skillRows.Controls.Add(cb, 1, i);
                _skillRows.Controls.Add(tb, 2, i);
                _skillRowWidgets.Add(lb);
                _skillRowWidgets.Add(cb);
                _skillRowWidgets.Add(tb);
            }
            _skillRows.RowCount = list.Count;
            _loading = false;
        }

        private void OnSkillFieldChanged(string fieldKey, ComboBox cb, TextBox tb)
        {
            if (_loading || string.IsNullOrEmpty(_currentSkill)) return;
            var mode = cb.SelectedIndex == 1 ? "set" : (cb.SelectedIndex == 2 ? "add" : "mul");
            double v;
            if (!double.TryParse(tb.Text.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v))
                return;
            Store("S:" + _currentSkill, fieldKey, mode, v);
            _canvas.Invalidate();
            MarkTreeItem();
        }

        private void MarkTreeItem()
        {
            if (_treeMon == null) return;
            int idx = _visTree.IndexOf(_treeMon.Go);
            if (idx < 0) return;
            _suppressPick = true;
            _lstTree.Items[idx] = _treeMon.Display + (HasTreeEdits(_treeMon) ? "  ✎" : "");
            _suppressPick = false;
        }

        private static string SplitCamel(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private Panel BuildMonsterPanel()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Bg
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 286));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            p.Controls.Add(body);

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _txtMonSearch = MakeSearch();
            _txtMonSearch.TextChanged += (s, e) => RefreshMonList();
            left.Controls.Add(WrapSearch(_txtMonSearch), 0, 0);

            _lstMon = MakeList();
            _lstMon.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressPick || _lstMon.SelectedIndex < 0 || _lstMon.SelectedIndex >= _visMon.Count) return;
                ShowMonster(_visMon[_lstMon.SelectedIndex]);
            };
            left.Controls.Add(_lstMon, 0, 1);
            body.Controls.Add(left, 0, 0);

            var right = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Bg2,
                Padding = new Padding(18, 14, 18, 14), Margin = new Padding(14, 0, 0, 0)
            };
            body.Controls.Add(right, 1, 0);

            _lblMonTitle = new Label
            {
                Text = GlobalLabel, AutoSize = true, Location = new Point(18, 14),
                Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold), ForeColor = Fg
            };
            right.Controls.Add(_lblMonTitle);

            for (int i = 0; i < 5; i++)
            {
                int y = 52 + i * 40;
                right.Controls.Add(new Label
                {
                    Text = Core.StatNames[i], AutoSize = false, Width = 64, Height = 26,
                    Location = new Point(18, y + 3), ForeColor = Fg
                });
                var cb = MakeCombo(new Point(90, y), 112);
                int idx = i;
                cb.SelectedIndexChanged += (s, e) => OnMonChanged(idx);
                right.Controls.Add(cb);
                _cmbMode[i] = cb;

                var tb = MakeValueBox(new Point(210, y + 2), 92);
                tb.TextChanged += (s, e) => OnMonChanged(idx);
                right.Controls.Add(tb);
                _txtValue[i] = tb;
            }

            right.Controls.Add(new Label
            {
                Text = "倍率 2 = 变成两倍；固定值 500 = 直接改成 500；不想改就保持 倍率 × 1.0。\r\n" +
                       "选『所有怪物』可以一次改全部，单只怪物会叠加在全局之上。",
                AutoSize = true, Location = new Point(18, 262), ForeColor = Dim,
                MaximumSize = new Size(600, 0)
            });

            var reset = FlatBtn("这个恢复默认", Color.FromArgb(51, 54, 74), Fg, 116, 30);
            reset.Location = new Point(18, 318);
            reset.Click += (s, e) => ResetMonster();
            right.Controls.Add(reset);
            return p;
        }

        private Panel BuildCompPanel()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Bg
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 286));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            p.Controls.Add(body);

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _txtCompSearch = MakeSearch();
            _txtCompSearch.TextChanged += (s, e) => RefreshCompList();
            left.Controls.Add(WrapSearch(_txtCompSearch), 0, 0);

            _lstComp = MakeList();
            _lstComp.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressPick || _lstComp.SelectedIndex < 0 || _lstComp.SelectedIndex >= _visComp.Count) return;
                ShowComp(_visComp[_lstComp.SelectedIndex]);
            };
            left.Controls.Add(_lstComp, 0, 1);
            body.Controls.Add(left, 0, 0);

            var right = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Bg2,
                Padding = new Padding(18, 14, 18, 14), Margin = new Padding(14, 0, 0, 0)
            };
            body.Controls.Add(right, 1, 0);

            // 添加顺序决定停靠优先级：先加的 Fill 最后占剩余空间
            var scroll = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Bg2, AutoScroll = true,
                Padding = new Padding(0, 6, 0, 0)
            };
            right.Controls.Add(scroll);

            var tip = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                Text = "被动技能每个都是独立的类，所以这里是「按被动逐个改」，不会影响别的被动。\r\n" +
                       "技能效果（伤害 / 治疗）是多个技能共用的，改的是整类。",
                ForeColor = Dim,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            };
            right.Controls.Add(tip);

            _lblCompTitle = new Label
            {
                Text = "请从左边选择技能或被动",
                Dock = DockStyle.Top,
                Height = 32,
                Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold),
                ForeColor = Fg
            };
            right.Controls.Add(_lblCompTitle);

            _compRows = new TableLayoutPanel
            {
                Dock = DockStyle.Top, ColumnCount = 3, BackColor = Bg2,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            _compRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            _compRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            _compRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            scroll.Controls.Add(_compRows);
            return p;
        }

        private Panel BuildStep3()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            p.Controls.Add(Title("第 3 步　保存，然后进游戏"));

            var save = FlatBtn("保存并生效", Accent, Color.FromArgb(11, 18, 32), 132, 36);
            save.Location = new Point(0, 30);
            save.Click += (s, e) => DoSave();
            p.Controls.Add(save);

            var check = FlatBtn("查看是否生效", Color.FromArgb(51, 54, 74), Fg, 122, 36);
            check.Location = new Point(142, 30);
            check.Click += (s, e) => DoCheck();
            p.Controls.Add(check);

            var clear = FlatBtn("清空所有修改", Color.FromArgb(51, 54, 74), Fg, 118, 36);
            clear.Location = new Point(274, 30);
            clear.Click += (s, e) => DoClear();
            p.Controls.Add(clear);

            var rnd = FlatBtn("🎲 随机打乱全部", Color.FromArgb(74, 60, 106), Fg, 150, 36);
            rnd.Location = new Point(404, 30);
            rnd.Click += (s, e) => DoRandomize();
            p.Controls.Add(rnd);
            return p;
        }

        private Control BuildLog()
        {
            var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 4, 0, 0) };
            wrap.Controls.Add(new Label
            {
                Text = "运行日志", Dock = DockStyle.Top, Height = 20,
                ForeColor = Dim, Font = new Font("Microsoft YaHei UI", 8.5f)
            });
            _log = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 16, 21),
                ForeColor = Color.FromArgb(201, 205, 216),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.5f),
                ReadOnly = true
            };
            wrap.Controls.Add(_log);
            return wrap;
        }

        // ---------------- 小控件工厂 ----------------
        private TextBox MakeSearch()
        {
            var t = new TextBox
            {
                Dock = DockStyle.Fill, BackColor = Bg2, ForeColor = Dim,
                Text = Lang.S(SearchHint), BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 9.5f)
            };
            t.GotFocus += (s, e) =>
            {
                if (t.Text == SearchHint) { t.Text = ""; t.ForeColor = Fg; }
            };
            t.LostFocus += (s, e) =>
            {
                if (t.Text.Trim().Length == 0) { t.Text = SearchHint; t.ForeColor = Dim; }
            };
            return t;
        }

        private static Panel WrapSearch(TextBox t)
        {
            var w = new Panel { Dock = DockStyle.Fill, BackColor = Bg2, Padding = new Padding(6, 7, 6, 0) };
            w.Controls.Add(t);
            return w;
        }

        private ListBox MakeList()
        {
            return new ListBox
            {
                Dock = DockStyle.Fill, BackColor = Bg2, ForeColor = Fg,
                BorderStyle = BorderStyle.None, IntegralHeight = false,
                Font = new Font("Microsoft YaHei UI", 9.5f)
            };
        }

        private ComboBox MakeCombo(Point loc, int w)
        {
            var cb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(51, 54, 74),
                ForeColor = Fg,
                Location = loc,
                Width = w,
                Font = new Font("Microsoft YaHei UI", 9.5f)
            };
            cb.Items.AddRange(Lang.IsEn
                ? new object[] { "× mult", "= fixed", "+ add" }
                : new object[] { "倍率 ×", "固定值 =", "增加 +" });
            cb.SelectedIndex = 0;
            return cb;
        }

        private TextBox MakeValueBox(Point loc, int w)
        {
            return new TextBox
            {
                Text = "1.0", Location = loc, Width = w,
                BackColor = Color.FromArgb(51, 54, 74), ForeColor = Fg,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9.5f)
            };
        }

        private void SwitchTab(int which)
        {
            _tabIndex = which;
            _panelMon.Visible = which == 0;
            _panelComp.Visible = which == 1;
            _panelTree.Visible = which == 2;

            var tabs = new[] { _tabMon, _tabComp, _tabTree };
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i == which;
                tabs[i].BackColor = on ? Accent : Color.FromArgb(51, 54, 74);
                tabs[i].ForeColor = on ? Color.FromArgb(11, 18, 32) : Fg;
            }
            if (which == 2 && _treeMon == null && _visTree.Count > 0)
            {
                _suppressPick = true;
                _lstTree.SelectedIndex = 0;
                _suppressPick = false;
                ShowTreeMonster(_visTree[0]);
            }
        }

        // ---------------- 日志 ----------------
        private void Say(string msg)
        {
            msg = Lang.S(msg);
            _log.AppendText(msg + "\n");
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        // ---------------- 环境 ----------------
        private void UpdatePathLabel()
        {
            _lblPath.Text = string.IsNullOrEmpty(_game)
                ? (Lang.IsEn ? "Not found — click Choose Folder" : "未找到，请点【选择目录】")
                : _game;
            _lblPath.ForeColor = string.IsNullOrEmpty(_game) ? WarnColor : Dim;
        }

        private void RefreshEnv()
        {
            if (string.IsNullOrEmpty(_game) || !Core.IsGameDir(_game))
            {
                _lblEnv.Text = Lang.S("⚠ 没找到游戏目录");
                _lblEnv.ForeColor = WarnColor;
                return;
            }
            if (Core.IsInstalled(_game))
            {
                _lblEnv.Text = Lang.S("✔ Mod 环境已安装");
                _lblEnv.ForeColor = OkColor;
            }
            else
            {
                _lblEnv.Text = Lang.S("未安装（请点上方『安装 / 修复』）");
                _lblEnv.ForeColor = WarnColor;
            }
        }

        private void PickGame()
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = "请选择 Monster Sanctuary 游戏目录（里面有 Monster Sanctuary.exe）";
                if (d.ShowDialog() != DialogResult.OK) return;
                if (!Core.IsGameDir(d.SelectedPath))
                {
                    MessageBox.Show(this, "这个目录里没有 Monster Sanctuary.exe 和游戏数据，请重新选择。",
                        "目录不对", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _game = d.SelectedPath;
                _edits.Clear();
                foreach (var kv in Core.LoadState(_game)) _edits[kv.Key] = kv.Value;
                UpdatePathLabel();
                RefreshEnv();
                RefreshMonList();
                RefreshCompList();
                RefreshTreeList();
                ShowMonster(GlobalKey);
                Say("已切换游戏目录：" + _game);
            }
        }

        // ---------------- 怪物列表 ----------------
        private void RefreshMonList()
        {
            if (_lstMon == null) return;
            var kw = Keyword(_txtMonSearch);
            _lstMon.BeginUpdate();
            _lstMon.Items.Clear();
            _visMon.Clear();

            if (kw.Length == 0 || "所有怪物".Contains(kw) || "全局".Contains(kw) || "all".Contains(kw))
            {
                _lstMon.Items.Add(Lang.S(GlobalLabel));
                _visMon.Add(GlobalKey);
            }
            foreach (var m in _monsters)
            {
                if (kw.Length > 0
                    && m.En.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && m.Id.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && (m.Zh ?? "").IndexOf(kw, StringComparison.Ordinal) < 0)
                    continue;
                _lstMon.Items.Add(m.Display + (_edits.ContainsKey("M:" + m.En) ? "  ✎" : ""));
                _visMon.Add("M:" + m.En);
            }
            _lstMon.EndUpdate();

            int i = _visMon.IndexOf(_currentMon);
            if (i >= 0) _lstMon.SelectedIndex = i;
        }

        private static string Keyword(TextBox t)
        {
            var raw = t == null ? "" : t.Text;
            // 占位提示（中英两种都算空）
            if (raw == SearchHint || raw == Lang.S(SearchHint)) raw = "";
            return raw.Trim().ToLowerInvariant();
        }

        private void ShowMonster(string key)
        {
            _currentMon = key;
            var name = key.Substring(2);
            _lblMonTitle.Text = key == GlobalKey ? Lang.S(GlobalLabel) : DisplayOfMonster(name);
            _loading = true;
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(key, out d)) d = null;
            for (int i = 0; i < 5; i++)
            {
                StatEdit e = null;
                if (d != null) d.TryGetValue(Core.StatKeys[i], out e);
                _cmbMode[i].SelectedIndex = e == null ? 0 : (e.Mode == "set" ? 1 : (e.Mode == "add" ? 2 : 0));
                _txtValue[i].Text = Fmt(e == null ? 1.0 : e.Value);
            }
            _loading = false;
        }

        private string DisplayOfMonster(string en)
        {
            foreach (var m in _monsters) if (m.En == en) return m.Display;
            return en;
        }

        private static string Fmt(double v)
        {
            return Math.Abs(v - Math.Round(v)) < 1e-9
                ? ((long)Math.Round(v)).ToString()
                : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void OnMonChanged(int i)
        {
            if (_loading) return;
            var mode = _cmbMode[i].SelectedIndex == 1 ? "set"
                     : (_cmbMode[i].SelectedIndex == 2 ? "add" : "mul");
            double v;
            if (!double.TryParse(_txtValue[i].Text.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v))
                return;
            Store(_currentMon, Core.StatKeys[i], mode, v);
            MarkMonItem();
        }

        private void Store(string key, string field, string mode, double v)
        {
            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(key, out d))
            {
                d = new Dictionary<string, StatEdit>();
                _edits[key] = d;
            }
            if (mode == "mul" && Math.Abs(v - 1.0) < 1e-9) d.Remove(field);
            else d[field] = new StatEdit { Mode = mode, Value = v };
            if (d.Count == 0) _edits.Remove(key);
        }

        private void MarkMonItem()
        {
            int idx = _visMon.IndexOf(_currentMon);
            if (idx < 0) return;
            _suppressPick = true;
            var label = _currentMon == GlobalKey ? GlobalLabel : DisplayOfMonster(_currentMon.Substring(2));
            _lstMon.Items[idx] = label + (_edits.ContainsKey(_currentMon) ? "  ✎" : "");
            _suppressPick = false;
        }

        private void ResetMonster()
        {
            _edits.Remove(_currentMon);
            ShowMonster(_currentMon);
            MarkMonItem();
            Say("已恢复默认：" + (_currentMon == GlobalKey ? "所有怪物" : DisplayOfMonster(_currentMon.Substring(2))));
        }

        // ---------------- 组件列表 ----------------
        private void RefreshCompList()
        {
            if (_lstComp == null) return;
            var kw = Keyword(_txtCompSearch);
            _lstComp.BeginUpdate();
            _lstComp.Items.Clear();
            _visComp.Clear();
            string lastGroup = null;
            foreach (var c in _comps)
            {
                if (kw.Length > 0
                    && c.Display.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && c.En.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && c.Type.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0)
                    continue;
                if (kw.Length == 0 && c.Group != lastGroup)
                {
                    lastGroup = c.Group;
                    _lstComp.Items.Add("— " + GroupName(c.Group) + " —");
                    _visComp.Add(null);
                }
                var cname = Lang.IsEn
                    ? (string.IsNullOrEmpty(c.En) ? SplitCamel(c.Type) : c.En)
                    : c.Display;
                _lstComp.Items.Add("  " + cname + (_edits.ContainsKey("C:" + c.Type) ? "  ✎" : ""));
                _visComp.Add("C:" + c.Type);
            }
            _lstComp.EndUpdate();
        }

        private static string GroupName(string g)
        {
            switch (g)
            {
                case "passive": return Lang.IsEn ? "Passives" : "被动技能";
                case "action": return Lang.IsEn ? "Effects" : "技能效果";
                default: return Lang.IsEn ? "General" : "技能通用";
            }
        }

        private void ShowComp(string key)
        {
            if (key == null) return;
            _currentComp = key;
            var type = key.Substring(2);
            CompInfo info = null;
            foreach (var c in _comps) if (c.Type == type) { info = c; break; }
            if (info == null) return;

            _lblCompTitle.Text = Lang.IsEn
                ? (string.IsNullOrEmpty(info.En) ? SplitCamel(info.Type) : info.En)
                : info.Display + (string.IsNullOrEmpty(info.Zh) ? "" : "　" + info.En);

            foreach (var w in _compRowWidgets) w.Dispose();
            _compRowWidgets.Clear();
            _compRows.Controls.Clear();
            _compRows.RowStyles.Clear();
            _compRows.RowCount = 0;

            Dictionary<string, StatEdit> d;
            if (!_edits.TryGetValue(key, out d)) d = null;

            _loading = true;
            for (int i = 0; i < info.Fields.Count; i++)
            {
                var fname = info.Fields[i];
                string label;
                if (Lang.IsEn) label = SplitCamel(fname);
                else if (!FieldZh.TryGetValue(fname, out label)) label = fname;

                var lb = new Label
                {
                    Text = label, AutoSize = false, Width = 166, Height = 26,
                    ForeColor = Fg, TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(0, 3, 0, 3)
                };
                var cb = MakeCombo(Point.Empty, 112);
                var tb = MakeValueBox(Point.Empty, 96);
                cb.Margin = new Padding(0, 3, 8, 3);
                tb.Margin = new Padding(0, 5, 0, 3);

                StatEdit e = null;
                if (d != null) d.TryGetValue(fname, out e);
                cb.SelectedIndex = e == null ? 0 : (e.Mode == "set" ? 1 : (e.Mode == "add" ? 2 : 0));
                tb.Text = Fmt(e == null ? 1.0 : e.Value);

                var field = fname;
                cb.SelectedIndexChanged += (s, ev) => OnCompChanged(field, cb, tb);
                tb.TextChanged += (s, ev) => OnCompChanged(field, cb, tb);

                _compRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                _compRows.Controls.Add(lb, 0, i);
                _compRows.Controls.Add(cb, 1, i);
                _compRows.Controls.Add(tb, 2, i);
                _compRowWidgets.Add(lb);
                _compRowWidgets.Add(cb);
                _compRowWidgets.Add(tb);
            }
            _compRows.RowCount = info.Fields.Count;
            _loading = false;
        }

        private void OnCompChanged(string field, ComboBox cb, TextBox tb)
        {
            if (_loading) return;
            var mode = cb.SelectedIndex == 1 ? "set" : (cb.SelectedIndex == 2 ? "add" : "mul");
            double v;
            if (!double.TryParse(tb.Text.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v))
                return;
            Store(_currentComp, field, mode, v);

            int idx = _visComp.IndexOf(_currentComp);
            if (idx >= 0 && _currentComp != null)
            {
                var type = _currentComp.Substring(2);
                string disp = type;
                foreach (var c in _comps) if (c.Type == type) { disp = c.Display; break; }
                _suppressPick = true;
                _lstComp.Items[idx] = "  " + disp + (_edits.ContainsKey(_currentComp) ? "  ✎" : "");
                _suppressPick = false;
            }
        }

        // ---------------- 开发期：截图用 ----------------
        public void DevShowCompTab()
        {
            SwitchTab(1);
            for (int i = 0; i < _visComp.Count; i++)
            {
                if (_visComp[i] != null)
                {
                    _lstComp.SelectedIndex = i;
                    break;
                }
            }
        }

        /// <summary>开发期截图用：切到技能树页并选中指定位置</summary>
        public void DevShowTreeTabByGo(string go, int treeIdx, int tier, int node)
        {
            SwitchTab(2);
            int mi = _visTree.IndexOf(go);
            DevShowTreeTab(mi < 0 ? 0 : mi, treeIdx, tier, node);
        }

        public void DevShowTreeTab(int monIndex, int treeIdx, int tier, int node)
        {
            SwitchTab(2);
            if (_visTree.Count == 0) return;
            int mi = Math.Max(0, Math.Min(_visTree.Count - 1, monIndex));
            _suppressPick = true;
            _lstTree.SelectedIndex = mi;
            _suppressPick = false;
            ShowTreeMonster(_visTree[mi]);
            if (_treeMon == null) return;

            int ti = Math.Max(0, Math.Min(_treeMon.Trees.Count - 1, treeIdx));
            _loading = true;
            _cmbTree.SelectedIndex = ti;
            _loading = false;
            _canvas.Show(_treeMon, ti);

            var tiers = _treeMon.Trees[ti].Tiers;
            int t = Math.Max(0, Math.Min(tiers.Count - 1, tier));
            var keys = tiers[t];
            if (keys.Count == 0) return;
            int k = Math.Max(0, Math.Min(keys.Count - 1, node));
            _canvas.Select(t + 1, k);
            ShowSkillAt(t + 1, k);
        }

        // ---------------- 操作 ----------------
        private void DoInstall()
        {
            if (string.IsNullOrEmpty(_game)) { Say("✘ 请先选择游戏目录"); return; }
            if (Core.GameRunning()) { Say("✘ 游戏正在运行，请先关闭游戏再安装"); return; }
            Say("正在安装…");
            var r = Core.Install(_game);
            Say(r);
            Say(r.StartsWith("错误") ? "✘ 安装失败" : "✔ 安装完成，可以开始改数值了");
            RefreshEnv();
        }

        private void DoUninstall()
        {
            if (string.IsNullOrEmpty(_game)) return;
            if (Core.GameRunning())
            {
                // 这条以前只写在下面的日志里，很容易被忽略，结果以为「点了没反应」
                MessageBox.Show(this, "游戏正在运行，卸载会失败。\n请先完全关闭游戏，再点一次。",
                    "请先关闭游戏", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Say("✘ 游戏正在运行，请先关闭游戏");
                return;
            }
            if (MessageBox.Show(this,
                    "确定要卸载并恢复游戏原版文件吗？\n\n这会把游戏文件还原，并同时清空你保存的所有修改规则。",
                    "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Say(Core.Uninstall(_game));
            Say(Core.ClearRules(_game));
            _edits.Clear();
            RefreshEnv();
            Say("✔ 已完全恢复原版：游戏文件、修改规则都清空了");
        }

        private void DoSave()
        {
            if (string.IsNullOrEmpty(_game)) { Say("✘ 请先选择游戏目录"); return; }
            if (!Core.IsInstalled(_game))
            {
                if (MessageBox.Show(this, "还没安装 Mod 环境，要现在安装吗？", "需要安装",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                DoInstall();
                if (!Core.IsInstalled(_game)) return;
            }
            var msg = Core.WriteMod(_game, _edits);
            Core.SaveState(_game, _edits);
            Say("✔ " + msg);
            if (_edits.Count > 0)
                Say("  现在启动游戏，进存档后点『查看是否生效』即可确认。");
        }

        private void DoCheck()
        {
            if (string.IsNullOrEmpty(_game)) return;
            var st = Core.ReadStatus(_game);
            if (!st.Found)
            {
                Say("还没看到运行记录。请先启动游戏并进入存档，再点这里。");
                return;
            }
            Say("—— 游戏内运行状态（" + st.Time + "）——");
            Say("载入的 mod 数：" + st.Mods + "　累计修改次数：" + st.Count);
            if (st.Monsters.Count > 0)
            {
                Say("已生效的对象：" + string.Join("、", st.Monsters.Take(12)));
                Say("✔ mod 已经在游戏里生效了");
            }
            else
            {
                Say("还没改到东西。可能原因：没进存档、或名称没匹配上。");
            }
            foreach (var e in st.Errors.Take(5)) Say("错误：" + e);
        }

        /// <summary>随机打乱：技能树 / 必杀技 / 基础数值</summary>
        private void DoRandomize()
        {
            if (_tree == null || _tree.Monsters.Count == 0) return;

            bool doTree = true, doUlt = true, doStat = true;
            int seed = 0;
            bool useSeed = false;

            using (var dlg = new Form
            {
                Text = "随机打乱",
                ClientSize = new Size(430, 286),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                BackColor = Bg, ForeColor = Fg,
                Font = new Font("Microsoft YaHei UI", 9.5f),
            })
            {
                var tip = new Label
                {
                    Text = "把所有怪物重新洗一遍。原有的同类修改会被覆盖。",
                    Location = new Point(18, 14), AutoSize = true, ForeColor = Dim
                };
                dlg.Controls.Add(tip);

                var cbTree = new CheckBox
                {
                    Text = "技能树 —— 每棵树保留 1~2 条同名技能连成的完整线",
                    Location = new Point(18, 46), Size = new Size(396, 24), Checked = true, ForeColor = Fg
                };
                var cbUlt = new CheckBox
                {
                    Text = "必杀技 —— 在全部必杀技里重新抽（每只怪 3 个）",
                    Location = new Point(18, 76), Size = new Size(396, 24), Checked = true, ForeColor = Fg
                };
                var cbStat = new CheckBox
                {
                    Text = "基础数值 —— 攻/魔/防/血/蓝各乘一个 0.7~1.4 的随机系数",
                    Location = new Point(18, 106), Size = new Size(396, 24), Checked = true, ForeColor = Fg
                };
                dlg.Controls.Add(cbTree);
                dlg.Controls.Add(cbUlt);
                dlg.Controls.Add(cbStat);

                var seedLbl = new Label
                {
                    Text = "随机种子：", Location = new Point(18, 146), AutoSize = true, ForeColor = Dim
                };
                var seedBox = new TextBox
                {
                    Location = new Point(94, 143), Width = 120, BackColor = Color.FromArgb(51, 54, 74),
                    ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle
                };
                var seedTip = new Label
                {
                    Text = "留空 = 每次都不一样；填同一个数字 = 每次结果相同",
                    Location = new Point(18, 172), AutoSize = true, ForeColor = Dim,
                    Font = new Font("Microsoft YaHei UI", 8.5f)
                };
                dlg.Controls.Add(seedLbl);
                dlg.Controls.Add(seedBox);
                dlg.Controls.Add(seedTip);

                var ok = FlatBtn("开始打乱", Accent, Color.FromArgb(11, 18, 32), 120, 34);
                ok.Location = new Point(18, 232);
                ok.DialogResult = DialogResult.OK;
                var cancel = FlatBtn("取消", Color.FromArgb(51, 54, 74), Fg, 90, 34);
                cancel.Location = new Point(150, 232);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                Lang.Hook(dlg);
                Lang.Apply();

                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                doTree = cbTree.Checked;
                doUlt = cbUlt.Checked;
                doStat = cbStat.Checked;
                if (!doTree && !doUlt && !doStat) { Say("✘ 至少选一项"); return; }
                useSeed = int.TryParse(seedBox.Text.Trim(), out seed);
            }

            if (!useSeed) seed = Environment.TickCount ^ Guid.NewGuid().GetHashCode();
            var opt = new Randomizer.Options
            {
                Trees = doTree, Ultimates = doUlt, Stats = doStat
            };
            var res = Randomizer.Run(_tree, opt, new Random(seed), _edits);

            ShowMonster(_currentMon);
            RefreshMonList();
            RefreshTreeList();
            RefreshShiftBar();
            RefreshUltBar();
            _canvas.Invalidate();

            Say("🎲 已打乱（种子 " + seed + "）：" +
                res.TreeSlots + " 处技能、"
                + res.UltimateSlots + " 个必杀技、"
                + res.StatSlots + " 项数值，覆盖 " + res.Monsters + " 只怪");
            if (res.TreeSlots == 0 && res.UltimateSlots == 0 && res.StatSlots == 0)
                Say("（这次摇出来的和原来一样，再点一次试试）");
            Say("看完记得点「保存并生效」，进游戏才会变。");
        }

        private void DoClear()
        {
            if (MessageBox.Show(this, "确定要清空所有修改吗？", "确认",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _edits.Clear();
            if (!string.IsNullOrEmpty(_game))
            {
                Core.WriteMod(_game, _edits);
                Core.SaveState(_game, _edits);
            }
            ShowMonster(_currentMon);
            RefreshMonList();
            RefreshCompList();
            RefreshTreeList();
            _canvas.Invalidate();
            Say("已清空所有修改");
        }
    }
}
