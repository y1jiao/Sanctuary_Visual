using System;
using System.Collections.Generic;
using System.Linq;

namespace MSModTool
{
    /// <summary>
    /// 随机打乱：把所有怪物的技能树、必杀技、基础数值重新洗一遍。
    ///
    /// 硬约束：每棵技能树必须保留一条「从第 1 层到第 5 层全是攻击技能」的完整链。
    /// 原因 —— 游戏里要靠攻击技能才能把技能树往下推层，
    /// 一条攻击链都没有的树，玩家进去就卡住，点不动。
    /// </summary>
    internal static class Randomizer
    {
        internal sealed class Options
        {
            public bool Trees = true;
            public bool Ultimates = true;
            public bool Stats = true;
            public double StatMin = 0.7;
            public double StatMax = 1.4;
        }

        internal sealed class Result
        {
            public int Monsters;
            public int TreeSlots;
            public int UltimateSlots;
            public int StatSlots;
        }

        private static readonly string[] StatNames = { "attack", "magic", "defense", "health", "mana" };

        internal static Result Run(SkillTreeData data, Options opt, Random rnd,
            Dictionary<string, Dictionary<string, StatEdit>> edits)
        {
            var res = new Result();
            if (data == null) return res;

            // 池子只取「真的出现在某棵技能树里」的技能。
            // 必杀技、大师技这类不进树的东西塞进去会出问题。
            var inTrees = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in data.Monsters)
                foreach (var td in m.Trees)
                    foreach (var tier in td.Tiers)
                        foreach (var k in tier)
                            if (!string.IsNullOrEmpty(k)) inTrees.Add(k);

            var all = inTrees.OrderBy(k => k, StringComparer.Ordinal).ToList();

            // 同名技能连成的完整攻击线：酸雨1→酸雨2→…→酸雨5 这种。
            // 游戏里一棵树的一列就是一条线，推层也是沿着线走的，
            // 所以打乱时必须整条线一起搬，不能每层各挑一个不相干的攻击技能。
            // 完整线 = 同名技能 1~5 级串下来的一条。
            // 树里允许有多条完整线，线可以是任意类型的主动技能（攻击/治疗/增益），
            // 但除了这些线，剩下的格子只能放被动 —— 不允许出现零散的攻击技能。
            var attackLines = BuildLines(data, inTrees, true);
            var activeLines = BuildLines(data, inTrees, false);
            var passives = all.Where(k =>
            {
                var n = data.Skill(k);
                return n != null && n.Kind == "p";
            }).ToList();
            if (opt.Trees && (passives.Count == 0 || attackLines.Count == 0)) opt.Trees = false;

            var ultPool = data.Monsters
                .SelectMany(m => m.Ultimates)
                .Where(k => !string.IsNullOrEmpty(k))
                .Distinct()
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
            if (opt.Ultimates && ultPool.Count < 2) opt.Ultimates = false;

            foreach (var m in data.Monsters)
            {
                res.Monsters++;

                if (opt.Trees)
                {
                    // 同一只怪的不同技能树之间，线不能重样：
                    // 五棵树长得一模一样，换流派的时候就没得选了
                    var monBases = new HashSet<string>(StringComparer.Ordinal);

                    foreach (var td in m.Trees)
                    {
                        // 有的树第 1 层是空的，只按有内容的层来排
                        var tierIdx = new List<int>();
                        for (int t = 0; t < td.Tiers.Count; t++)
                            if (td.Tiers[t].Count > 0) tierIdx.Add(t);
                        if (tierIdx.Count == 0) continue;

                        var usedSkills = new HashSet<string>(StringComparer.Ordinal);
                        var covered = new HashSet<long>();

                        // 第 0 列：必须是攻击线，保证这棵树推得动
                        var l0 = PickLine(attackLines, monBases, rnd);
                        if (l0 == null) continue;
                        PlaceColumn(edits, td, tierIdx, 0, 0, l0, usedSkills, covered, ref res.TreeSlots);

                        // 第 1 列：不一定有，一半一半。有的话类型不限（治疗/增益都行）
                        bool wantTwo = rnd.Next(2) == 0;
                        int start1 = td.Tiers[tierIdx[0]].Count >= 2 ? 0 : 1;
                        if (wantTwo && start1 < tierIdx.Count && ColumnFits(td, tierIdx, start1, 1))
                        {
                            var l1 = PickLine(activeLines, monBases, rnd);
                            if (l1 != null)
                                PlaceColumn(edits, td, tierIdx, start1, 1, l1,
                                            usedSkills, covered, ref res.TreeSlots);
                        }

                        // 其余格子：只放被动
                        for (int r = 0; r < tierIdx.Count; r++)
                        {
                            int t = tierIdx[r];
                            var slots = td.Tiers[t];
                            for (int i = 0; i < slots.Count; i++)
                            {
                                if (covered.Contains(r * 100L + i)) continue;
                                var pick = Pick(passives, usedSkills, rnd);
                                usedSkills.Add(pick);
                                PutSlot(edits, td, t, i, pick, ref res.TreeSlots);
                            }
                        }
                    }
                }

                if (opt.Ultimates && m.Ultimates.Count > 0)
                {
                    var usedU = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < m.Ultimates.Count; i++)
                    {
                        var pick = Pick(ultPool, usedU, rnd);
                        usedU.Add(pick);
                        var key = "B:" + m.Go + "|" + i;
                        if (!string.Equals(pick, m.Ultimates[i], StringComparison.Ordinal))
                        {
                            Put(edits, key, "to",
                                new StatEdit { Mode = "swap", Value = 0, Text = pick });
                            res.UltimateSlots++;
                        }
                        else Put(edits, key, "to", null);
                    }
                }

                if (opt.Stats)
                {
                    foreach (var st in StatNames)
                    {
                        double f = opt.StatMin + rnd.NextDouble() * (opt.StatMax - opt.StatMin);
                        f = Math.Round(f, 2);
                        if (f < 0.05) f = 0.05;
                        Put(edits, "M:" + m.En, st,
                            new StatEdit { Mode = "mul", Value = f });
                        res.StatSlots++;
                    }
                }
            }

            return res;
        }

        /// <summary>
        /// 把树里出现过的技能按「去掉末尾数字的名字」分组，
        /// 取出 1~5 级齐全、且全是主动技能的那些，就是完整的攻击线。
        /// </summary>
        private static List<string[]> BuildLines(SkillTreeData data, HashSet<string> inTrees, bool requireDamage)
        {
            var byBase = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
            foreach (var k in inTrees)
            {
                // 找出末尾那段数字，前面就是这条线的名字
                int cut = k.Length;
                for (int i = k.Length - 1; i >= 0; i--)
                {
                    if (char.IsDigit(k[i])) cut = i;
                    else break;
                }
                if (cut >= k.Length) continue;              // 没有等级后缀，不成线
                var baseName = k.Substring(0, cut);
                if (baseName.Length == 0) continue;

                Dictionary<int, string> lv;
                if (!byBase.TryGetValue(baseName, out lv))
                {
                    lv = new Dictionary<int, string>();
                    byBase[baseName] = lv;
                }
                int level;
                if (int.TryParse(k.Substring(cut), out level)) lv[level] = k;
            }

            var lines = new List<string[]>();
            foreach (var kv in byBase)
            {
                var lv = kv.Value;
                var arr = new string[5];
                bool ok = true;
                for (int i = 1; i <= 5 && ok; i++)
                {
                    string key;
                    if (!lv.TryGetValue(i, out key)) { ok = false; break; }
                    var n = data.Skill(key);
                    // 必须整条线都是主动技能；requireDamage 时还要求整条都能造成伤害
                    if (n == null || n.Kind != "a") { ok = false; break; }
                    if (requireDamage && !n.Dmg) { ok = false; break; }
                    arr[i - 1] = key;
                }
                if (ok) lines.Add(arr);
            }

            lines.Sort((a, b) => string.CompareOrdinal(a[0], b[0]));
            return lines;
        }

        /// <summary>这条线从 startRow 行、col 列开始铺下去，铺满为止</summary>
        private static void PlaceColumn(Dictionary<string, Dictionary<string, StatEdit>> edits,
                                        TreeDef td, List<int> tierIdx, int startRow, int col,
                                        string[] line, HashSet<string> usedSkills,
                                        HashSet<long> covered, ref int counter)
        {
            for (int r = startRow; r < tierIdx.Count; r++)
            {
                int t = tierIdx[r];
                if (td.Tiers[t].Count <= col) continue;
                int lv = Math.Min(r - startRow, line.Length - 1);
                var pick = line[lv];
                usedSkills.Add(pick);
                PutSlot(edits, td, t, col, pick, ref counter);
                covered.Add(r * 100L + col);
            }
        }

        /// <summary>从 startRow 往下，每一层都至少有 col+1 个格子，这条线才铺得下去</summary>
        private static bool ColumnFits(TreeDef td, List<int> tierIdx, int startRow, int col)
        {
            if (startRow >= tierIdx.Count) return false;
            for (int r = startRow; r < tierIdx.Count; r++)
                if (td.Tiers[tierIdx[r]].Count <= col) return false;
            return true;
        }

        /// <summary>挑一条还没在这棵树里用过的线（按线的名字去重）</summary>
        private static string[] PickLine(List<string[]> pool, HashSet<string> usedBases, Random rnd)
        {
            if (pool.Count == 0) return null;
            for (int tries = 0; tries < 40; tries++)
            {
                var line = pool[rnd.Next(pool.Count)];
                var b = BaseOf(line[0]);
                if (b != null && usedBases.Add(b)) return line;
            }
            // 池子太小，允许重复
            return pool[rnd.Next(pool.Count)];
        }

        private static string BaseOf(string k)
        {
            int cut = k.Length;
            for (int i = k.Length - 1; i >= 0; i--)
            {
                if (char.IsDigit(k[i])) cut = i;
                else break;
            }
            return cut >= k.Length ? null : k.Substring(0, cut);
        }

        private static void PutSlot(Dictionary<string, Dictionary<string, StatEdit>> edits,
                                    TreeDef td, int tier0, int index, string pick, ref int counter)
        {
            if (pick == null) return;
            var sub = (tier0 + 1) + "|" + index;
            if (!string.Equals(pick, td.Tiers[tier0][index], StringComparison.Ordinal))
            {
                Put(edits, "T:" + td.Id, sub,
                    new StatEdit { Mode = "swap", Value = 0, Text = pick });
                counter++;
            }
            else
            {
                Put(edits, "T:" + td.Id, sub, null);   // 正好摇回原样，清掉旧规则
            }
        }

        private static int PickIndex(int count, HashSet<int> used, Random rnd)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                int i = rnd.Next(count);
                if (!used.Contains(i)) return i;
            }
            return rnd.Next(count);
        }

        /// <summary>随机取一个没用过的；池子不够用时允许重复</summary>
        private static string Pick(List<string> pool, HashSet<string> used, Random rnd)
        {
            if (pool.Count == 0) return null;
            for (int tries = 0; tries < 30; tries++)
            {
                var k = pool[rnd.Next(pool.Count)];
                if (!used.Contains(k)) return k;
            }
            return pool[rnd.Next(pool.Count)];
        }

        private static void Put(Dictionary<string, Dictionary<string, StatEdit>> edits,
                                string key, string sub, StatEdit e)
        {
            Dictionary<string, StatEdit> d;
            if (!edits.TryGetValue(key, out d))
            {
                if (e == null) return;
                d = new Dictionary<string, StatEdit>();
                edits[key] = d;
            }
            if (e == null)
            {
                d.Remove(sub);
                if (d.Count == 0) edits.Remove(key);
            }
            else d[sub] = e;
        }
    }
}
