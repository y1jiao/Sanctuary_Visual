using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace MSModTool
{
    // ================= 数据模型 =================
    internal sealed class SkillField
    {
        public string Comp, Name, Type;
        public double Value;
        public string Key { get { return Comp + "." + Name; } }
    }

    internal sealed class SkillNode
    {
        public string Key, Zh, En, Kind, Desc;
        /// <summary>英文版「构成」说明（主动技能没有官方说明，是拼出来的）</summary>
        public string DescEn;
        /// <summary>挂了 ActionDamage 组件 = 真的能造成伤害（治疗/增益不算）</summary>
        public bool Dmg;
        public int Icon = -1;
        public int Mana;
        public readonly List<SkillField> Fields = new List<SkillField>();

        public bool IsPassive { get { return Kind == "p"; } }

        /// <summary>界面上显示的名字：英文模式用游戏的英文名，没有就退回中文</summary>
        public string Display
        {
            get
            {
                if (Lang.IsEn && !string.IsNullOrEmpty(En)) return En;
                return string.IsNullOrEmpty(Zh) ? En : Zh;
            }
        }

        public string Title
        {
            get
            {
                if (Lang.IsEn && !string.IsNullOrEmpty(En)) return En;
                if (string.IsNullOrEmpty(Zh)) return En;
                if (string.IsNullOrEmpty(En) || Zh == En) return Zh;
                return Zh + "（" + En + "）";
            }
        }
    }

    internal sealed class TreeDef
    {
        /// <summary>
        /// 树的身份证 = 怪物名/第一个非空层的第一个技能#内容指纹。
        /// 只用技能名不行：好几只怪共用同一个起手技能，但后面几层并不一样
        /// （波球的 AcidRain1 和格绿米的 AcidRain1 是两棵不同的树）。
        /// 指纹由整棵树 5 层的技能名算出，空层也算进去，
        /// 所以「不从第一行开始」的树同样能唯一认出来。
        /// </summary>
        public string Id;
        public string Sig;
        public readonly List<List<string>> Tiers = new List<List<string>>();

        /// <summary>必须和运行时 Runtime.TreeSigOf 算法完全一致</summary>
        public static string SigOf(List<List<string>> tiers)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 5; i++)
            {
                var t = i < tiers.Count ? tiers[i] : null;
                if (t != null)
                {
                    for (int j = 0; j < t.Count; j++)
                    {
                        if (j > 0) sb.Append('|');
                        sb.Append(t[j]);
                    }
                }
                sb.Append('\n');
            }
            uint h = 2166136261;
            var s = sb.ToString();
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    internal sealed class TreeMonster
    {
        public string En, Zh, Go;
        /// <summary>光明转化 / 黑暗转化 的被动技能（SkillManager.LightSkill / DarkSkill）</summary>
        public string Light, Dark;
        /// <summary>立绘图集里的下标，-1 表示没有</summary>
        public int Pic = -1;
        /// <summary>每只怪有多棵技能树（每条主技能线一棵），每棵树 5 层</summary>
        public readonly List<TreeDef> Trees = new List<TreeDef>();
        /// <summary>必杀技（SkillManager.Ultimates），一般 3 个</summary>
        public readonly List<string> Ultimates = new List<string>();
        public string Display
        {
            get
            {
                if (Lang.IsEn && !string.IsNullOrEmpty(En)) return En;
                return string.IsNullOrEmpty(Zh) ? En : Zh + "（" + En + "）";
            }
        }
    }

    internal sealed class SkillTreeData
    {
        public int AtlasCols = 32, Cell = 16, IconCount;
        public Bitmap Atlas;
        // 怪物立绘图集
        public int PicCols = 16, PicCell = 32, PicCount;
        public Bitmap PicAtlas;
        public readonly Dictionary<string, SkillNode> Skills =
            new Dictionary<string, SkillNode>(StringComparer.Ordinal);
        public readonly List<TreeMonster> Monsters = new List<TreeMonster>();
        private readonly Dictionary<int, Bitmap> _iconCache = new Dictionary<int, Bitmap>();


        public SkillNode Skill(string key)
        {
            SkillNode n;
            return key != null && Skills.TryGetValue(key, out n) ? n : null;
        }

        private readonly Dictionary<int, Bitmap> _picCache = new Dictionary<int, Bitmap>();

        /// <summary>怪物立绘（32×32 一格）</summary>
        public Bitmap Portrait(int idx)
        {
            if (PicAtlas == null || idx < 0 || idx >= PicCount) return null;
            Bitmap b;
            if (_picCache.TryGetValue(idx, out b)) return b;
            try
            {
                int cx = (idx % PicCols) * PicCell;
                int cy = (idx / PicCols) * PicCell;
                b = PicAtlas.Clone(new Rectangle(cx, cy, PicCell, PicCell),
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            catch { b = null; }
            _picCache[idx] = b;
            return b;
        }

        public Bitmap Icon(int idx)
        {
            if (Atlas == null || idx < 0 || idx >= IconCount) return null;
            Bitmap b;
            if (_iconCache.TryGetValue(idx, out b)) return b;
            try
            {
                int cx = (idx % AtlasCols) * Cell;
                int cy = (idx / AtlasCols) * Cell;
                b = Atlas.Clone(new Rectangle(cx, cy, Cell, Cell),
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            catch { b = null; }
            _iconCache[idx] = b;
            return b;
        }

        // ---------------- 载入 ----------------
        public static SkillTreeData Load()
        {
            var d = new SkillTreeData();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("skilltree.tsv"))
                {
                    if (s == null) return d;
                    using (var r = new StreamReader(s, Encoding.UTF8))
                    {
                        string line;
                        SkillNode cur = null;
                        TreeMonster _lastMon = null;
                        while ((line = r.ReadLine()) != null)
                        {
                            if (line.Length == 0) continue;
                            var p = line.Split('\t');
                            switch (p[0])
                            {
                                case "#ATLAS":
                                    if (p.Length >= 4)
                                    {
                                        int.TryParse(p[1], out d.AtlasCols);
                                        int.TryParse(p[2], out d.Cell);
                                        int.TryParse(p[3], out d.IconCount);
                                    }
                                    break;
                                case "#PORTRAIT":
                                    if (p.Length >= 4)
                                    {
                                        int.TryParse(p[1], out d.PicCols);
                                        int.TryParse(p[2], out d.PicCell);
                                        int.TryParse(p[3], out d.PicCount);
                                    }
                                    break;
                                case "S":
                                    if (p.Length < 8) break;
                                    cur = new SkillNode
                                    {
                                        Key = p[1], Zh = p[2], En = p[3], Kind = p[4],
                                        Dmg = p.Length > 8 && p[8] == "1",
                                        DescEn = p.Length > 9 ? p[9] : "",
                                        Desc = p[7],
                                    };
                                    int iv, mv;
                                    if (int.TryParse(p[5], out iv)) cur.Icon = iv;
                                    if (int.TryParse(p[6], out mv)) cur.Mana = mv;
                                    d.Skills[cur.Key] = cur;
                                    break;
                                case "F":
                                    if (p.Length < 6 || cur == null || cur.Key != p[1]) break;
                                    double v;
                                    double.TryParse(p[5], System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out v);
                                    cur.Fields.Add(new SkillField { Comp = p[2], Name = p[3], Type = p[4], Value = v });
                                    break;
                                case "M":
                                    if (p.Length < 4) break;
                                    int pic = -1;
                                    if (p.Length > 7) int.TryParse(p[7], out pic);
                                    var m = new TreeMonster
                                    {
                                        En = p[1], Zh = p[2], Go = p[3],
                                        Light = p.Length > 5 ? p[5] : "",
                                        Dark = p.Length > 6 ? p[6] : "",
                                        Pic = pic,
                                    };
                                    d.Monsters.Add(m);
                                    _lastMon = m;
                                    break;
                                case "U":
                                    if (p.Length < 4 || _lastMon == null || _lastMon.Go != p[1]) break;
                                    _lastMon.Ultimates.Add(p[3]);
                                    break;
                                case "T":
                                    if (p.Length < 4 || _lastMon == null || _lastMon.Go != p[1]) break;
                                    var td = new TreeDef();
                                    // 空层必须保留，否则层号会整体前移，和游戏里的行对不上
                                    foreach (var t in p[3].Split(';'))
                                        td.Tiers.Add(t.Length == 0
                                            ? new List<string>()
                                            : t.Split('|').Where(x => x.Length > 0).ToList());
                                    td.Sig = TreeDef.SigOf(td.Tiers);
                                    // 身份带上怪物名 + 内容指纹，否则同名的树会串到别的怪身上
                                    td.Id = p[1] + "/" + p[2] + "#" + td.Sig;
                                    if (td.Tiers.Any(t => t.Count > 0)) _lastMon.Trees.Add(td);
                                    break;
                            }
                        }
                    }
                }
            }
            catch { }

            // 图标图集
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icons_atlas.png"))
                {
                    if (s != null) d.Atlas = new Bitmap(s);
                }
            }
            catch { }
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("portrait_atlas.png"))
                {
                    if (s != null) d.PicAtlas = new Bitmap(s);
                }
            }
            catch { }

            d.Monsters.Sort((a, b) =>
            {
                int c = string.Compare(a.Zh ?? a.En, b.Zh ?? b.En, StringComparison.CurrentCulture);
                return c != 0 ? c : string.Compare(a.En, b.En, StringComparison.Ordinal);
            });
            return d;
        }
    }

    // ================= 技能树画布 =================
    /// <summary>纯手绘的技能树：每层一行，节点是游戏里的技能图标，节点之间画连线</summary>
    internal sealed class TreeCanvas : Control
    {
        // 英文名比中文长，字号小一点才塞得进格子
        private static readonly Font EnFont = new Font("Microsoft YaHei UI", 7.4f);

        private static readonly Color BgColor = Color.FromArgb(24, 25, 31);
        private static readonly Color GridColor = Color.FromArgb(58, 62, 78);
        private static readonly Color NodeColor = Color.FromArgb(44, 47, 59);
        private static readonly Color TextColor = Color.FromArgb(214, 218, 230);
        private static readonly Color DimColor = Color.FromArgb(130, 137, 156);
        private static readonly Color AccentColor = Color.FromArgb(76, 154, 255);
        private static readonly Color PassiveColor = Color.FromArgb(62, 207, 142);

        private SkillTreeData _data;
        private TreeMonster _mon;
        private int _treeIdx;
        private int _selTier = -1, _selIndex = -1;
        private string _hover;

        private readonly List<Rectangle> _hitRects = new List<Rectangle>();
        private readonly List<string> _hitKeys = new List<string>();
        private readonly List<int> _hitTiers = new List<int>();
        private readonly List<int> _hitIdx = new List<int>();

        public event Action<int, int> NodeClicked;

        /// <summary>由外部注入：某个节点被换成了什么技能（返回技能 key，没换返回 null）</summary>
        public Func<string, int, int, string> SwapOf;   // (树身份证, 层, 序号) -> 换成的技能

        public TreeCanvas()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = BgColor;
            Font = new Font("Microsoft YaHei UI", 8f);
        }

        public void SetData(SkillTreeData d) { _data = d; Invalidate(); }

        public TreeMonster Monster { get { return _mon; } }
        public int TreeIndex { get { return _treeIdx; } }

        public void Show(TreeMonster m, int treeIdx)
        {
            _mon = m;
            _treeIdx = m == null ? 0 : Math.Max(0, Math.Min(m.Trees.Count - 1, treeIdx));
            _selTier = -1;
            _selIndex = -1;
            _hover = null;
            Invalidate();
        }

        private List<List<string>> Tiers
        {
            get
            {
                if (_mon == null || _treeIdx < 0 || _treeIdx >= _mon.Trees.Count) return null;
                return _mon.Trees[_treeIdx].Tiers;
            }
        }

        /// <summary>当前这棵树的身份证</summary>
        public string CurrentTreeId
        {
            get
            {
                if (_mon == null || _treeIdx < 0 || _treeIdx >= _mon.Trees.Count) return null;
                return _mon.Trees[_treeIdx].Id;
            }
        }

        /// <summary>这个位置上实际显示哪个技能（可能被替换过）</summary>
        public string KeyAt(int tier, int index)
        {
            var orig = OrigKeyAt(tier, index);
            if (orig == null) return null;
            var sw = SwapOf == null || _mon == null ? null : SwapOf(CurrentTreeId, tier, index);
            return string.IsNullOrEmpty(sw) ? orig : sw;
        }

        /// <summary>这个位置原本是哪个技能（tier 用 1 基，和第N层、规则里的 tier 一致）</summary>
        public string OrigKeyAt(int tier, int index)
        {
            var tiers = Tiers;
            if (tiers == null || tier < 1 || tier > tiers.Count) return null;
            var keys = tiers[tier - 1];
            if (index < 0 || index >= keys.Count) return null;
            return keys[index];
        }

        public void Select(int tier, int index)
        {
            _selTier = tier;
            _selIndex = index;
            Invalidate();
        }

        public int SelTier { get { return _selTier; } }
        public int SelIndex { get { return _selIndex; } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string hit = Hit(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit == null ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != null) { _hover = null; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < _hitRects.Count; i++)
            {
                if (!_hitRects[i].Contains(e.Location)) continue;
                _selTier = _hitTiers[i];
                _selIndex = _hitIdx[i];
                Invalidate();
                if (NodeClicked != null) NodeClicked(_hitTiers[i], _hitIdx[i]);
                break;
            }
            base.OnMouseClick(e);
        }

        private string Hit(Point p)
        {
            for (int i = 0; i < _hitRects.Count; i++)
                if (_hitRects[i].Contains(p)) return _hitKeys[i];
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BgColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            _hitRects.Clear();
            _hitKeys.Clear();
            _hitTiers.Clear();
            _hitIdx.Clear();

            if (_data == null || Tiers == null || Tiers.Count == 0)
            {
                TextRenderer.DrawText(g, Lang.IsEn ? "Pick a monster on the left to see its skill trees"
                                                  : "从左边选一只怪物，这里会显示它的技能树",
                    Font, new Rectangle(0, 0, Width, Height), DimColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            var tiers = Tiers;
            int rows = tiers.Count;
            const int labelW = 46, padT = 8, padB = 8, padR = 10;
            int rowH = Math.Max(64, (Height - padT - padB) / Math.Max(1, rows));
            int avail = Width - labelW - padR;

            // 1) 先算位置
            var pos = new List<List<Point>>();
            var size = new List<List<Size>>();
            for (int t = 0; t < rows; t++)
            {
                var keys = tiers[t];
                int n = keys.Count;
                int icon = Math.Min(46, Math.Max(28, rowH - 32));
                int labelH = Lang.IsEn ? 36 : 30;
                int nodeW = icon + (Lang.IsEn ? 30 : 22);
                int gap = n <= 1 ? 0 : Math.Max(8, Math.Min(34, (avail - n * nodeW) / (n + 1)));
                int total = n * nodeW + Math.Max(0, n - 1) * gap;
                int startX = labelW + Math.Max(0, (avail - total) / 2);
                int y = padT + t * rowH + (rowH - (icon + labelH)) / 2;
                var pl = new List<Point>();
                var sl = new List<Size>();
                for (int i = 0; i < n; i++)
                {
                    pl.Add(new Point(startX + i * (nodeW + gap), y));
                    sl.Add(new Size(nodeW, icon + labelH));
                }
                pos.Add(pl);
                size.Add(sl);
            }

            // 2) 连线
            using (var pen = new Pen(GridColor, 2f))
            {
                for (int t = 1; t < rows; t++)
                {
                    int nprev = pos[t - 1].Count, ncur = pos[t].Count;
                    if (nprev == 0 || ncur == 0) continue;   // 空层不画连线
                    for (int i = 0; i < ncur; i++)
                    {
                        int j = ncur <= 1 ? 0 : (int)Math.Round((double)i * (nprev - 1) / (ncur - 1));
                        j = Math.Max(0, Math.Min(nprev - 1, j));
                        var a = pos[t - 1][j];
                        var b = pos[t][i];
                        var pa = new Point(a.X + size[t - 1][j].Width / 2, a.Y + size[t - 1][j].Height - 6);
                        var pb = new Point(b.X + size[t][i].Width / 2, b.Y + 2);
                        int midY = (pa.Y + pb.Y) / 2;
                        g.DrawLine(pen, pa.X, pa.Y, pa.X, midY);
                        g.DrawLine(pen, pa.X, midY, pb.X, midY);
                        g.DrawLine(pen, pb.X, midY, pb.X, pb.Y);
                    }
                }
            }

            // 3) 节点
            for (int t = 0; t < rows; t++)
            {
                // 层号（这一层可能是空的，不能拿节点坐标算，否则越界）
                int labY = pos[t].Count > 0 ? pos[t][0].Y + 8 : padT + t * rowH + 8;
                var labRect = new Rectangle(6, labY, labelW - 10, 20);
                TextRenderer.DrawText(g, Lang.IsEn ? "Tier " + (t + 1) : "第" + (t + 1) + "层", Font, labRect, DimColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                for (int i = 0; i < pos[t].Count; i++)
                {
                    var pt = pos[t][i];
                    var sz = size[t][i];
                    // 层号对外统一用 1 基（和第N层、规则里的 tier 一致），画布内部行号是 0 基
                    var shownKey = KeyAt(t + 1, i);
                    var node = _data.Skill(shownKey);
                    bool swapped = shownKey != null && shownKey != tiers[t][i];
                    int icon = sz.Height - 30;
                    var iconRect = new Rectangle(pt.X + (sz.Width - icon) / 2, pt.Y, icon, icon);
                    var hit = new Rectangle(pt.X, pt.Y, sz.Width, sz.Height);
                    _hitRects.Add(hit);
                    _hitKeys.Add(shownKey);
                    _hitTiers.Add(t + 1);
                    _hitIdx.Add(i);

                    bool sel = (t + 1) == _selTier && i == _selIndex;
                    bool hov = shownKey == _hover;

                    // 底板
                    using (var b = new SolidBrush(NodeColor))
                        g.FillRectangle(b, iconRect);
                    var bmp = node == null ? null : _data.Icon(node.Icon);
                    if (bmp != null)
                    {
                        var prev = g.InterpolationMode;
                        var prevP = g.PixelOffsetMode;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(bmp, iconRect);
                        g.InterpolationMode = prev;
                        g.PixelOffsetMode = prevP;
                    }
                    else
                    {
                        TextRenderer.DrawText(g, "?", new Font("Microsoft YaHei UI", 13f, FontStyle.Bold),
                            iconRect, DimColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }

                    // 边框：被动绿、主动蓝，选中高亮
                    Color bc = sel ? AccentColor
                        : (hov ? Color.FromArgb(120, 128, 150)
                               : (node != null && node.IsPassive ? PassiveColor : Color.FromArgb(72, 110, 160)));
                    using (var pen = new Pen(bc, sel ? 2.4f : 1.2f))
                        g.DrawRectangle(pen, iconRect.X, iconRect.Y, iconRect.Width - 1, iconRect.Height - 1);

                    // 名字
                    var nameRect = new Rectangle(pt.X - 6, pt.Y + icon + 2, sz.Width + 12,
                                                 Lang.IsEn ? 34 : 28);
                    var label = node == null ? shownKey : node.Display;
                    TextRenderer.DrawText(g, label, Lang.IsEn ? EnFont : Font, nameRect,
                        sel ? AccentColor : TextColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                        TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                    // 被替换过的节点打个标记
                    if (swapped)
                    {
                        using (var b = new SolidBrush(Color.FromArgb(214, 132, 255)))
                        using (var f2 = new Font("Microsoft YaHei UI", 6.5f, FontStyle.Bold))
                        {
                            g.FillRectangle(b, iconRect.X - 1, iconRect.Y - 1, 15, 13);
                            TextRenderer.DrawText(g, "换", f2,
                                new Rectangle(iconRect.X - 1, iconRect.Y - 1, 15, 13),
                                Color.FromArgb(28, 24, 34),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }
                    }

                    // 已修改标记
                    if (node != null && HasEdits != null && HasEdits(shownKey))
                    {
                        using (var b = new SolidBrush(AccentColor))
                            g.FillEllipse(b, iconRect.Right - 7, iconRect.Y - 3, 9, 9);
                    }
                }
            }
        }

        /// <summary>由外部注入：判断某个技能是否已被改过（画小红点用）</summary>
        public Func<string, bool> HasEdits;
    }

    // ================= 技能选择器 =================
    /// <summary>从全部技能里挑一个，用来替换技能树上的节点</summary>
    internal sealed class SkillPickerForm : Form
    {
        private static readonly Color Bg = Color.FromArgb(30, 31, 38);
        private static readonly Color Bg2 = Color.FromArgb(40, 42, 51);
        private static readonly Color Fg = Color.FromArgb(232, 232, 238);
        private static readonly Color Dim = Color.FromArgb(154, 160, 176);
        private static readonly Color Accent = Color.FromArgb(76, 154, 255);

        private readonly SkillTreeData _data;
        private readonly List<string> _vis = new List<string>();
        private readonly Dictionary<int, Bitmap> _small = new Dictionary<int, Bitmap>();
        private TextBox _txt;
        private ListBox _lst;

        public string Picked { get; private set; }

        private HashSet<string> _allow;

        public SkillPickerForm(SkillTreeData data, string hint) : this(data, hint, null) { }

        public SkillPickerForm(SkillTreeData data, string hint, HashSet<string> allow)
        {
            _allow = allow;
            _data = data;
            Text = Lang.S("选一个技能");
            ClientSize = new Size(520, 560);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Bg;
            ForeColor = Fg;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            var head = new Label
            {
                Text = hint, Dock = DockStyle.Top, Height = 34,
                ForeColor = Dim, Padding = new Padding(12, 8, 12, 0)
            };
            Controls.Add(head);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Bg };
            var ok = new Button
            {
                Text = "就用这个", FlatStyle = FlatStyle.Flat, BackColor = Accent,
                ForeColor = Color.FromArgb(11, 18, 32), Width = 110, Height = 32,
                Location = new Point(12, 10), Cursor = Cursors.Hand
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += (s, e) => Accept();
            bottom.Controls.Add(ok);
            var cancel = new Button
            {
                Text = "取消", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(51, 54, 74),
                ForeColor = Fg, Width = 90, Height = 32, Location = new Point(132, 10),
                Cursor = Cursors.Hand, DialogResult = DialogResult.Cancel
            };
            cancel.FlatAppearance.BorderSize = 0;
            bottom.Controls.Add(cancel);
            Controls.Add(bottom);

            var searchWrap = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Bg2, Padding = new Padding(8, 8, 8, 0) };
            _txt = new TextBox
            {
                Dock = DockStyle.Fill, BackColor = Bg2, ForeColor = Fg,
                BorderStyle = BorderStyle.None, Text = ""
            };
            _txt.TextChanged += (s, e) => Refresh2();
            searchWrap.Controls.Add(_txt);
            Controls.Add(searchWrap);

            _lst = new ListBox
            {
                Dock = DockStyle.Fill, BackColor = Bg2, ForeColor = Fg,
                BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 26, IntegralHeight = false
            };
            _lst.DrawItem += Draw;
            _lst.DoubleClick += (s, e) => Accept();
            Controls.Add(_lst);

            Refresh2();
            ActiveControl = _txt;
        }

        private void Refresh2()
        {
            var kw = (_txt.Text ?? "").Trim().ToLowerInvariant();
            _lst.BeginUpdate();
            _lst.Items.Clear();
            _vis.Clear();
            foreach (var kv in _data.Skills)
            {
                var n = kv.Value;
                if (_allow != null && !_allow.Contains(kv.Key)) continue;
                if (kw.Length > 0
                    && n.Display.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && (n.En ?? "").ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0
                    && n.Key.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) < 0)
                    continue;
                _vis.Add(kv.Key);
                _lst.Items.Add(n.Title);
            }
            _lst.EndUpdate();
            if (_lst.Items.Count > 0) _lst.SelectedIndex = 0;
        }

        private void Draw(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _vis.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Color.FromArgb(58, 62, 78) : Bg2))
                e.Graphics.FillRectangle(b, e.Bounds);

            var node = _data.Skill(_vis[e.Index]);
            var src = node == null ? null : _data.Icon(node.Icon);
            var iconRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 3, 20, 20);
            if (src != null)
            {
                Bitmap bmp;
                if (!_small.TryGetValue(node.Icon, out bmp))
                {
                    bmp = new Bitmap(20, 20);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(src, new Rectangle(0, 0, 20, 20));
                    }
                    _small[node.Icon] = bmp;
                }
                e.Graphics.DrawImage(bmp, iconRect);
            }

            var textRect = new Rectangle(e.Bounds.X + 30, e.Bounds.Y, e.Bounds.Width - 34, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, _lst.Items[e.Index].ToString(),
                Font, textRect, Fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (node != null)
            {
                var tag = node.IsPassive ? "被动" : "主动";
                TextRenderer.DrawText(e.Graphics, tag, Font,
                    new Rectangle(e.Bounds.Right - 50, e.Bounds.Y, 44, e.Bounds.Height),
                    node.IsPassive ? Color.FromArgb(62, 207, 142) : Dim,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        private void Accept()
        {
            if (_lst.SelectedIndex < 0 || _lst.SelectedIndex >= _vis.Count) return;
            Picked = _vis[_lst.SelectedIndex];
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
