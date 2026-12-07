// 身体开发：拓宽、淬体、凝丹；冲关（任务 5）；饥饱（任务 9）；生育（任务 10）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class BodyTests
{
    public static void Register()
    {
        T.Case("拓宽：容量 + 投入×w，w = 0.5/(现容量/天生容量)；越撑越难；天生大的占便宜；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 5, 10); a.QiE[1] = 5;
            var b = TH.Cultivator(s, 31, 30, 1, 20, 10); b.QiE[1] = 20;
            double t0 = TH.Total(s); float eff0 = a.Eff[1];
            T.Near(2.5, s.Widen(a, 10, 5), 1e-4, "第一次 w = 0.5");
            T.Near(7.5, a.XueCap[10], 1e-4, "容量 5 → 7.5");
            T.Near(2.5, a.QiE[1], 1e-4, "撑出来的空间里留着 2.5，其余散回");
            T.True(a.Eff[1] > eff0, "效率跟着变高");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            a.QiE[1] = 5;
            T.Near(5 * 0.5 / 1.5, s.Widen(a, 10, 5), 1e-4, "撑大后 w 变小");
            T.Near(2.5, s.Widen(b, 10, 5), 1e-4, "天生 20 的人第一次同样 +2.5");
            b.QiE[1] = 20;
            T.True(s.Widen(b, 10, 5) > 5 * 0.5f / 1.5f, "但他的 w 降得慢");
            T.Eq(0f, s.Widen(a, 11, 5), "没开的窍穴撑不了");
        });
        T.Case("拓宽压过红线：经脉受损，存量散三成，这个窍穴半年动不得", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 10, 10, 11);
            float q0 = a.Qi; double t0 = TH.Total(s);
            T.Eq(0f, s.Widen(a, 10, 5, 0.99f), "没撑开");
            T.True(s.Hurt(a, 10), "受损");
            T.Near(q0 * 0.7, a.Qi, 1e-3, "散三成");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            T.Eq(0f, s.Widen(a, 10, 5), "受损期间撑不了");
        });
        T.Case("淬体：打进肉身的比例 = 1/(1+ρ)，越浓越难；其余散回；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11);
            double t0 = TH.Total(s);
            T.Near(60, s.Temper(a, 60), 1e-3, "ρ=0 时全进");
            T.Near(1, a.Rho, 1e-4, "ρ = 60/60");
            T.Near(30, s.Temper(a, 60), 1e-3, "ρ=1 时进一半");
            T.Near(200 - 120, a.Qi, 1e-3, "存量少了 120");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("凝丹：筑基前不行；筑基凝在丹田、结丹后长金丹；一成散回；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11);
            T.Eq(0f, s.Condense(a, 50), "练气不能凝丹");
            a.Realm = 1; double t0 = TH.Total(s);
            T.Near(45, s.Condense(a, 50), 1e-3, "九成凝住");
            T.Near(45, a.Dantian, 1e-3, "在丹田");
            a.Realm = 2; s.Condense(a, 50);
            T.Near(45, a.Core, 1e-3, "结丹以后长金丹");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("筑基：已开容量合计 ≥ 100 且存满才能冲；成功率 0.9；心魔每多一个减半；失败散一半回天地", () =>
        {
            var s = TH.Sim();
            int[] ten = { 10, 11, 13, 12, 8, 6, 4, 2, 0, 1 };
            var nine = TH.Cultivator(s, 30, 30, 1, 10, ten.Take(9).ToArray());
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(nine), "容量 90 不够");
            var notFull = TH.Cultivator(s, 30, 30, 1, 10, ten); notFull.QiE[1] -= 1;
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(notFull), "没存满");
            int ok = 0, okX = 0, n = 2000;
            for (int k = 0; k < n; k++)
            {
                var a = TH.Cultivator(s, 30, 30, 1, 10, ten);
                if (s.TryBreakthrough(a) == WorldSim.BreakResult.Success) { ok++; T.Eq(1, a.Realm, "筑基"); T.True(a.Life > 150, "寿元按筑基"); }
                var b = TH.Cultivator(s, 30, 30, 1, 10, ten); b.Xinmo = 1;
                if (s.TryBreakthrough(b) == WorldSim.BreakResult.Success) okX++;
            }
            T.True(ok > n * 0.87 && ok < n * 0.93, $"成功率 {ok / (float)n}");
            T.True(okX > n * 0.41 && okX < n * 0.49, $"一个心魔 {okX / (float)n}");
            for (int k = 0; k < 200; k++)
            {
                var c = TH.Cultivator(s, 30, 30, 1, 10, ten); c.Xinmo = 30;   // 几乎必败
                double t0 = TH.Total(s); float q0 = c.Qi;
                if (s.TryBreakthrough(c) != WorldSim.BreakResult.Failed) continue;
                T.Near(q0 * 0.5, c.Qi, 1e-3, "失败散一半"); T.Eq(0, c.Realm, "还是练气");
                T.Near(t0, TH.Total(s), 1e-2, "散去的回到天地");
                break;
            }
        });
        T.Case("结丹：丹田 ≥ DanBase 才能冲；成功率 (0.4+0.6×min(1,ρ/ρ₁))", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); a.Realm = 1; a.Dantian = WorldSim.DanBase - 1;
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(a), "丹田不够");
            a.Dantian = WorldSim.DanBase;
            T.Near(0.4, s.BreakChance(a), 1e-5, "ρ = 0");
            a.Body = WorldSim.Rho1 * WorldSim.BodyMass;
            T.Near(1, s.BreakChance(a), 1e-5, "ρ 到 ρ₁ 就到顶");
            T.Eq(WorldSim.BreakResult.Success, s.TryBreakthrough(a), "必成");
            T.Eq(2, a.Realm, "金丹");
            var b = TH.Cultivator(s, 30, 30); b.Realm = 2; b.Core = WorldSim.YingBase;
            T.Near(0.3, s.BreakChance(b), 1e-5, "结婴 ρ = 0");
        });
    }
}
