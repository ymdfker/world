// 经脉规则测试：图、出生掷法、遗传、按容量的灵根串与效率、五行转化损耗、可冲、冲穴路线
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class MeridianTests
{
    static ulong M(params int[] idx) { ulong m = 0; foreach (var i in idx) m |= 1UL << i; return m; }
    static int[] None() => Enumerable.Repeat(-1, Meridians.N).ToArray();
    static Func<double> Rng(int seed) { var r = new Random(seed); return () => r.NextDouble(); }

    public static void Register()
    {
        T.Case("经脉图：36 穴 40 条边、无重复、邻接对称、全连通", () =>
        {
            T.Eq(36, Meridians.Names.Length, "穴名数");
            T.Eq(40, Meridians.Edges.Length, "边数");
            T.Eq(40, Meridians.Edges.Select(e => (Math.Min(e.a, e.b), Math.Max(e.a, e.b))).Distinct().Count(), "不重复的边");
            for (int i = 0; i < 36; i++) foreach (var j in Meridians.Adj[i]) T.True(Meridians.Adj[j].Contains(i), $"{i}-{j} 不对称");
            var seen = new bool[36]; var st = new Stack<int>(); st.Push(0); seen[0] = true; int n = 0;
            while (st.Count > 0) { int i = st.Pop(); n++; foreach (var j in Meridians.Adj[i]) if (!seen[j]) { seen[j] = true; st.Push(j); } }
            T.Eq(36, n, "从任一穴可达全部");
        });
        T.Case("第一代掷法：约八成多凡人；修士平均十一二个亲近窍穴；容量中位数约 8", () =>
        {
            var rng = Rng(1); int mortal = 0; var counts = new List<int>(); var caps = new List<float>();
            for (int k = 0; k < 10000; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.RollFirst(el, c0, rng);
                int n = Meridians.Affine(el);
                for (int i = 0; i < 36; i++) { T.True((el[i] >= 0) == (c0[i] > 0), "亲近才有容量"); if (el[i] >= 0) caps.Add(c0[i]); }
                if (n == 0) mortal++; else counts.Add(n);
            }
            T.True(mortal > 7800 && mortal < 8800, $"凡人 {mortal} / 10000");
            T.True(counts.Average() > 10 && counts.Average() < 14, $"修士平均亲近窍穴 {counts.Average():F1}");
            caps.Sort();
            T.True(caps[caps.Count / 2] > 7 && caps[caps.Count / 2] < 9, $"容量中位数 {caps[caps.Count / 2]:F1}");
        });
        T.Case("遗传：凡人父母生凡人；照搬父母为主，重掷的约占 μ×亲近比例", () =>
        {
            var rng = Rng(2);
            var none = None(); var zero = new float[36];
            for (int k = 0; k < 200; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.Inherit(none, zero, none, zero, el, c0, rng);
                T.Eq(0, Meridians.Affine(el), "凡人之子");
            }
            var wood = Enumerable.Repeat(1, 36).ToArray(); var ten = Enumerable.Repeat(10f, 36).ToArray();
            int rolled = 0, total = 0;
            for (int k = 0; k < 3000; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.Inherit(wood, ten, none, zero, el, c0, rng);
                for (int i = 0; i < 36; i++)
                {
                    total++;
                    T.True(el[i] == -1 || el[i] == 1, "属性只能来自父母");
                    if (el[i] == 1 && (c0[i] < 9 - 1e-3 || c0[i] > 11 + 1e-3)) rolled++;   // 不在父亲容量 ±10% 内 = 重掷来的
                }
            }
            double share = rolled / (double)total;   // 期望 ≈ μ × 0.5 × P(重掷容量落在 9–11 之外) ≈ 0.009
            T.True(share > 0.004 && share < 0.016, $"重掷比例 {share:F4}");
        });
        T.Case("灵根串按容量算：一串容量 150 效率为 1；拆成两串更低；不亲近的不算", () =>
        {
            var el = None(); var cap = new float[36];
            el[10] = 1; el[11] = 1; el[13] = 1; cap[10] = 50; cap[11] = 50; cap[13] = 50;
            var eff = new float[5];
            Meridians.Efficiency(el, M(10, 11, 13), cap, eff);
            T.Near(1, eff[1], 1e-5, "一串 150");
            Meridians.Efficiency(el, M(10, 13), cap, eff);   // 11 没开：10 和 13 不相连
            T.Near(2 * Math.Pow(50 / 150.0, 1.3), eff[1], 1e-5, "两串各 50");
            var ch = Meridians.Chains(el, M(10, 11, 13), null, cap);
            T.Eq(1, ch.Count, "一串"); T.Eq(3, ch[0].len, "长度"); T.Near(150, ch[0].cap, 1e-4, "容量合计");
            cap[10] = 100; Meridians.Efficiency(el, M(10, 11, 13), cap, eff);
            T.True(eff[1] > 1.3, "拓宽（容量变大）效率超线性变高");
        });
        T.Case("五行转化损耗：同 0、生 10%、被生 25%、克与被克 45%", () =>
        {
            T.Near(0, Meridians.ConvLoss(1, 1), 1e-6, "同");
            T.Near(0.10, Meridians.ConvLoss(1, 3), 1e-6, "木生火");
            T.Near(0.25, Meridians.ConvLoss(3, 1), 1e-6, "火被木生");
            T.Near(0.45, Meridians.ConvLoss(1, 4), 1e-6, "木克土");
            T.Near(0.45, Meridians.ConvLoss(4, 1), 1e-6, "土被木克");
        });
        T.Case("可冲：必须是未开的亲近窍穴，且身上已开过窍", () =>
        {
            var el = None(); el[10] = 1; el[11] = 2;
            T.True(!Meridians.Openable(el, 0, 11), "一窍未开：冲不得（只能引气入体）");
            T.True(Meridians.Openable(el, M(10), 11), "亲近、未开");
            T.True(!Meridians.Openable(el, M(10), 12), "不亲近");
            T.True(!Meridians.Openable(el, M(10, 11), 11), "已开");
        });
        T.Case("冲穴路线：路过未开的窍穴每个散 10%，再按五行转化", () =>
        {
            var el = None(); el[10] = 1; el[13] = 1;   // 10-11-13，11 不亲近
            var r = Meridians.BestRoute(el, M(10), 13);
            T.Eq(10, r.Src, "起点"); T.Eq(1, r.Hops, "路过一个"); T.Near(0.9, r.Keep, 1e-5, "同属性");
            el[13] = 3;   // 木生火
            T.Near(0.81, Meridians.BestRoute(el, M(10), 13).Keep, 1e-5, "路过一个再相生");
            el[11] = 1;
            T.Near(1, Meridians.BestRoute(el, M(10), 11).Keep, 1e-5, "相邻同属性：不损");
            T.Eq(-1, Meridians.BestRoute(el, 0, 11).Src, "没有已开的窍穴：无路");
        });
    }
}
