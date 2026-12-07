// 灵物：万物沾染所在格的灵气，趋向平衡、守恒；草木随地力生长；服用、丹炉、炼器、采矿都守恒
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SpiritTests
{
    static readonly float[] One = { 1, 1, 1, 1, 1 };
    public static void Register()
    {
        T.Case("四季与地力：1–3 月春 … 10–12 月冬；地力在 0–1 之间、有肥有瘦", () =>
        {
            var s = TH.Sim();
            T.Eq(1, s.Month, "开天是正月"); T.Eq(0, s.Season, "春");
            s.Field.Tick = 8; T.Eq(9, s.Month, "九月"); T.Eq(2, s.Season, "秋");
            T.True(s.Fertility.All(v => v >= 0 && v <= 1), "范围");
            T.True(s.Fertility.Max() - s.Fertility.Min() > 0.4f, "有肥有瘦");
        });
        T.Case("沾染：东西在灵气浓处吸、到稀处散；趋向 S×亲和×浓度×质量；每一步守恒", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Metal);   // 金气最浓处（矿岩上金气浓、别处稀；木气 1b-3 才有，处处都稀）
            int x = (int)vx, y = (int)vy; var q = new float[5];
            var ef = s.Field.Field[0]; int poor = Enumerable.Range(0, ef.Length).Where(i => s.Field.Terrain.Height[i] > 0).OrderBy(i => ef[i]).First();   // 金气最稀的陆地格
            double worst = 0;
            for (int k = 0; k < 400; k++)
            {
                double t0 = TH.FieldSum(s) + q.Sum();
                s.Soak(x, y, q, One, 1, 3, 0.04f);
                worst = Math.Max(worst, Math.Abs(TH.FieldSum(s) + q.Sum() - t0));
            }
            T.True(worst < 1e-2, $"守恒（最大偏差 {worst}）");
            T.Near(3 * s.Field.At(x, y, Element.Metal), q[0], 3 * s.Field.At(x, y, Element.Metal) * 0.05, "趋向平衡含量");
            float rich = q[0];
            for (int k = 0; k < 400; k++) { s.Soak(poor % WorldField.GW, poor / WorldField.GW, q, One, 1, 3, 0.04f); s.Field.Step(); }   // 天地照常流转，散出的灵气扩散开
            T.True(q[0] < rich * 0.2f, $"离开灵气浓处，慢慢散掉（{q[0]:F2} / {rich:F2}）");
        });
        T.Case("草木按药种亲和沾染：青灵草只吸木气", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Fire);
            var h = new HerbItem { Sp = "qingling", M = 2 };
            for (int k = 0; k < 200; k++) s.Soak((int)vx, (int)vy, h.Q, WorldSim.HerbAff(h.Sp), h.M, WorldSim.HerbS, WorldSim.HerbK);
            T.Near(0, h.Q[3], 1e-6, "火脉旁也不吸火气");
            T.True(h.Q[1] >= 0, "只可能吸木气");
        });
        T.Case("开天：草木随地力长，一格最多一株；矿点在灵脉附近；每月沾染守恒", () =>
        {
            var s = TH.Sim(); s.Init();
            T.True(s.Herbs.Count > 300, $"草木 {s.Herbs.Count} 株");
            T.Eq(s.Herbs.Count, s.Herbs.Select(h => h.Y * WorldField.GW + h.X).Distinct().Count(), "一格一株");
            float herbFert = s.Herbs.Average(h => s.FertAt(h.X, h.Y));
            T.True(herbFert > s.Fertility.Average(), $"长在肥处（{herbFert:F2} > {s.Fertility.Average():F2}）");
            T.True(s.Ores.Count > 0, "有矿点");
            double t0 = TH.Total(s);
            s.StepSpirit();
            T.Near(t0, TH.Total(s), 1e-1, "沾染一个月：守恒");
        });
        T.Case("服用：修士只吸进自己有已开窍穴的属性、按吸纳效率；凡人全吸不进；吸不进的散回", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11); for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = 50; h.Q[3] = 50;
            a.Bag.Add(h); double t0 = TH.Total(s); a.Bag.Remove(h);
            float got = s.Consume(a, h);
            T.Near(50 * Math.Min(1, a.Eff[1]), got, 1e-3, "只吸木、按效率");
            T.Near(0, a.QiE[3], 1e-9, "火的一点不进");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            var h2 = new HerbItem { Sp = "qingling", M = 1 }; h2.Q[1] = 50;
            T.Near(0, s.Consume(m, h2), 1e-9, "凡人吸不进");
        });
        T.Case("丹炉守恒：丹药所含 + 散回的 = 药材所含", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); a.Realm = 1;
            for (int k = 0; k < 3; k++) { var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = 30; a.Bag.Add(h); }
            var r = new Recipe { Fire1 = 260, T1 = 30, Fire2 = 120, Tc = 20 }; r.Herbs.Add(("qingling", 3));
            double t0 = TH.Total(s);
            var used = WorldSim.TakeHerbs(a, r.Herbs);
            T.Eq(3, used.Count, "取出三株");
            var p = WorldSim.Brew(a.Shenshi, r, out bool exploded);
            s.SettleBrew(a, used, WorldSim.TableQi(r.Herbs), exploded ? null : p);
            if (p != null && !exploded) for (int i = 0; i < p.Count; i++) a.Pills.Add(p);
            T.Near(t0, TH.Total(s), 1e-2, $"守恒（成丹 {p != null && !exploded}）");
        });
        T.Case("采矿带走矿点所含的灵气；炼器耗掉的矿料，所含灵气散回当地", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            var o = new OreSpot { Id = 1, X = 30, Y = 30, MatId = "lingyu", N = 2 }; o.Q[4] = 40; s.Ores.Add(o);
            double t0 = TH.Total(s);
            T.Eq(2, s.PickOre(a, o), "采到两份");
            T.Near(40, a.Ores[0].Q[4], 1e-4, "灵气跟着走");
            s.UseOres(a, new[] { ("lingyu", 1) });
            T.Near(20, a.Ores[0].Q[4], 1e-4, "用掉一份，剩一半");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
    }
}
