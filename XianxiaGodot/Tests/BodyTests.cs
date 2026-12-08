// 身体开发：出生、吸纳、引气入体、冲穴、拓宽、淬体、凝丹、冲关、身死散灵；每一步灵气守恒
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;

public static class BodyTests
{
    public static void Register()
    {
        T.Case("身体·出生：窍穴全没开、效率 0、凡人寿数、没开窍没有神识；指定窍穴照抄", () =>
        {
            var bs = new Bodies(); var rng = BTH.Rng(3);
            for (int k = 0; k < 200; k++)
            {
                var a = BodyRules.Born(bs, 30, 30, 16, 0, rng);
                T.Eq(0, a.Opened, "开窍数"); T.Near(0, a.Qi, 1e-9, "灵气"); T.Near(0, a.Eff.Sum(), 1e-9, "效率");
                T.True(a.Life >= 55 && a.Life <= 85, $"凡人寿数 {a.Life}");
                for (int i = 0; i < 36; i++) T.True((a.XueElem[i] >= 0) == (a.XueCap0[i] > 0), "亲近才有天生容量");
                T.Near(0, a.Shenshi, 1e-9, "神识");
            }
            var b = BTH.Person(bs, 30, 30, 20, Enumerable.Repeat(2, 36).ToArray(), 7);
            T.True(b.XueElem.All(e => e == 2) && b.XueCap0.All(c => c == 7), "照抄");
        });
        T.Case("身体·吸纳：凡人吸不进；只吸已开窍穴的属性，存满就停；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var (vx, vy) = BTH.VeinOf(w, Element.Earth);
            var m = BTH.Person(bs, vx, vy, 20, BTH.None(), 0);
            T.Near(0, BodyRules.Absorb(m, w), 1e-9, "凡人");
            var a = BTH.Cultivator(bs, vx, vy, 4); for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            double worst = 0;
            for (int k = 0; k < 3000 && a.QiE[4] < a.CapOf(4) - 1e-3; k++)
            {
                w.Step();
                double t0 = BTH.Total(w, bs); BodyRules.Absorb(a, w);
                worst = Math.Max(worst, Math.Abs(BTH.Total(w, bs) - t0));
            }
            T.Near(a.CapOf(4), a.QiE[4], 1e-3, "土存满");
            T.True(a.QiE[0] + a.QiE[1] + a.QiE[2] + a.QiE[3] == 0, "别的属性一点不进");
            T.Near(0, BodyRules.Absorb(a, w), 1e-9, "存满后吸不进");
            T.True(worst < 1e-2, $"守恒（最大偏差 {worst}）");
        });
        T.Case("身体·引气入体：不需法门，灵气灌满未开亲近窍穴就开第一个；之后不再引气；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var (vx, vy) = BTH.VeinOf(w, Element.Earth);
            var el = BTH.None(); el[10] = 4; el[20] = 4; el[5] = 1;
            var a = BTH.Person(bs, vx, vy, 20, el, 5);
            double worst = 0;
            for (int k = 0; k < 3000 && a.Opened == 0; k++)
            {
                w.Step();
                double t1 = BTH.Total(w, bs); BodyRules.Absorb(a, w, 1, 1, BTH.Rng());
                worst = Math.Max(worst, Math.Abs(BTH.Total(w, bs) - t1));
            }
            T.Eq(1, a.Opened, "开了一个");
            int i = Enumerable.Range(0, 36).First(a.IsOpen);
            T.Eq(4, a.XueElem[i], "土气浓处开土窍");
            T.True(a.QiE[4] >= 5 - 1e-3, "灌进去的成了存量");
            T.True(a.Life >= 85, "寿元按练气");
            for (int k = 0; k < 50; k++) BodyRules.Absorb(a, w);
            T.Eq(1, a.Opened, "不再引气入体");
            T.True(worst < 1e-2, $"守恒（最大偏差 {worst}）");
        });
        T.Case("身体·冲穴：不亲近的冲不得；隔一个未开窍穴散 10%；灌满就开；五行转化损 10%；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var el = BTH.None(); el[10] = 1; el[13] = 1; el[14] = 3;
            var a = BTH.Person(bs, 30, 30, 20, el, 10);
            BodyRules.OpenXue(a, 10); a.QiE[1] = 10;
            T.True(!BodyRules.CanTarget(a, 11, w.Tick), "不亲近");
            double t0 = BTH.Total(w, bs);
            var r = BodyRules.Push(a, w, 13, 100);
            T.Near(10, r.Drawn, 1e-4, "全推出"); T.Near(9, r.Arrived, 1e-4, "到了 9"); T.True(!r.Opened, "还差 1");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
            a.QiE[1] = 5; t0 = BTH.Total(w, bs);
            r = BodyRules.Push(a, w, 13, 100);
            T.True(r.Opened && a.IsOpen(13), "灌满开穴");
            T.Near(1 / 0.9, r.Drawn, 1e-3, "只取够数");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
            var el2 = BTH.None(); el2[10] = 1; el2[11] = 3;
            var c = BTH.Person(bs, 30, 30, 20, el2, 10); BodyRules.OpenXue(c, 10); c.QiE[1] = 10;
            T.Near(3.6, BodyRules.Push(c, w, 11, 4).Arrived, 1e-4, "木推火，相生损 10%");
        });
        T.Case("身体·冲穴用力过猛：存量散三成、目标灌进的散一半、伤要养；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
            BodyRules.Push(a, w, 11, 3);
            double t0 = BTH.Total(w, bs); float q0 = a.Qi, f0 = a.XueFill[11];
            var r = BodyRules.Push(a, w, 11, 3, 0.99f);
            T.True(r.Hurt && BodyRules.Hurt(a, 11), "受损");
            T.Near(q0 * 0.7, a.Qi, 1e-3, "散三成"); T.Near(f0 * 0.5, a.XueFill[11], 1e-3, "灌进的散一半");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
        });
        T.Case("身体·拓宽：容量 + 投入×w，越撑越难；过红线伤经脉；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30, 1, 5, 10); a.QiE[1] = 5;
            double t0 = BTH.Total(w, bs); float eff0 = a.Eff[1];
            T.Near(2.5, BodyRules.Widen(a, w, 10, 5), 1e-4, "第一次 w = 0.5");
            T.Near(7.5, a.XueCap[10], 1e-4, "容量 5 → 7.5");
            T.True(a.Eff[1] > eff0, "效率变高");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
            a.QiE[1] = 5;
            T.Near(5 * 0.5 / 1.5, BodyRules.Widen(a, w, 10, 5), 1e-4, "撑大后 w 变小");
            T.Eq(0f, BodyRules.Widen(a, w, 11, 5), "没开的撑不了");
            var b = BTH.Cultivator(bs, 30, 30, 1, 10, 10, 11); float qb = b.Qi; t0 = BTH.Total(w, bs);
            T.Eq(0f, BodyRules.Widen(b, w, 10, 5, 0.99f), "过红线");
            T.True(BodyRules.Hurt(b, 10), "受损"); T.Near(qb * 0.7, b.Qi, 1e-3, "散三成");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
        });
        T.Case("身体·吸力只看身体量：随 ρ/丹田/金丹连续上升，境界名不影响；标定旧倍数", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30); float prev = BodyRules.Pull(a);
            T.Near(1, prev, 1e-5, "练气 ρ=0");
            for (int k = 1; k <= 20; k++) { a.Tempered = k * 0.3f * a.Mass; float p = BodyRules.Pull(a); T.True(p > prev && p - prev < 0.2f, "ρ 连续上升"); prev = p; }
            var b = BTH.Cultivator(bs, 30, 30); b.Tempered = BodyRules.Rho1 * b.Mass;
            T.Near(1.6, BodyRules.Pull(b), 1e-4, "筑基身");
            b.Dantian = BodyRules.DanBase * 0.5f; float p1 = BodyRules.Pull(b);
            b.Dantian = BodyRules.DanBase; T.True(BodyRules.Pull(b) > p1, "丹田越满越强"); T.Near(2.5, BodyRules.Pull(b), 1e-4, "结丹身");
            b.Tempered = BodyRules.Rho2 * b.Mass; b.Core = BodyRules.YingBase; T.Near(4, BodyRules.Pull(b), 1e-4, "元婴身");
            var c = BTH.Cultivator(bs, 30, 30); var d = BTH.Cultivator(bs, 30, 30);
            c.Tempered = d.Tempered = 3 * c.Mass; c.Dantian = d.Dantian = 500; c.Realm = 0; d.Realm = 3;
            c.QiE[1] = d.QiE[1] = 0;
            T.Eq(BodyRules.Pull(c), BodyRules.Pull(d), "同身体量不同境界名 → 同吸力");
            var w1 = new WorldField { Seed = 5 }; w1.Init(); var w2 = new WorldField { Seed = 5 }; w2.Init();
            T.Near(BodyRules.Absorb(c, w1), BodyRules.Absorb(d, w2), 1e-6, "同吸纳量");
        });
        T.Case("身体·经脉伤：伤势正比过红线多少，逐月自愈，养伤时间正比伤势；带伤冲损耗更大", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng();
            var a = BTH.Cultivator(bs, 30, 30, 1, 10, 10); var b = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
            float rl = BodyRules.Redline(a);
            BodyRules.Push(a, w, 11, 1, rl + 0.03f); BodyRules.Push(b, w, 11, 1, rl + 0.17f);
            T.Near(BodyRules.HurtK * 0.03f, a.XueHurt[11], 1e-4, "轻伤"); T.Near(BodyRules.HurtK * 0.17f, b.XueHurt[11], 1e-4, "重伤");
            int ma = 0, mb = 0;
            while (BodyRules.Hurt(a, 11)) { BodyRules.Heal(a); ma++; }
            while (BodyRules.Hurt(b, 11)) { float s0 = b.XueHurt[11]; BodyRules.Heal(b); T.True(b.XueHurt[11] < s0, "逐月变轻"); mb++; }
            T.Eq(1, ma, "轻伤一月好"); T.Eq(4, mb, "重伤四月好");
            var c = BTH.Cultivator(bs, 30, 30, 1, 10, 10); var d = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
            d.XueHurt[11] = 0.5f;
            T.True(BodyRules.RedlineAt(d, 11) < BodyRules.RedlineAt(c, 11), "带伤红线更低");
            float ac = BodyRules.Push(c, w, 11, 2).Arrived, ad = BodyRules.Push(d, w, 11, 2).Arrived;
            T.Near(ac / 1.5, ad, 1e-4, "伤势 0.5 → 到达 ÷1.5");
            d.XueHurt[11] = 1; BodyRules.Month(d, w, bs, rng); T.Near(0.5, d.XueHurt[11], 1e-5, "每月身体步里养伤");
        });
        T.Case("身体·淬体 1/(1+ρ)、凝丹九成；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30, 1, 100, 10, 11);
            double t0 = BTH.Total(w, bs);
            T.Near(60, BodyRules.Temper(a, w, 60), 1e-3, "ρ=0 全进");
            T.Near(30, BodyRules.Temper(a, w, 60), 1e-3, "ρ=1 进一半");
            T.Eq(0f, BodyRules.Condense(a, w, 10), "练气不能凝丹");
            a.Realm = 1; T.Near(18, BodyRules.Condense(a, w, 20), 1e-3, "筑基凝丹田");
            a.Realm = 2; BodyRules.Condense(a, w, 20); T.Near(18, a.Core, 1e-3, "结丹后长金丹");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
        });
        T.Case("身体·冲关：筑基 0.9、心魔减半、失败散一半；结丹按 ρ；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng(7);
            int[] ten = { 10, 11, 13, 12, 8, 6, 4, 2, 0, 1 };
            T.Eq(BodyRules.BreakResult.NotReady, BodyRules.Breakthrough(BTH.Cultivator(bs, 30, 30, 1, 10, ten.Take(9).ToArray()), w, rng), "容量 90 不够");
            int ok = 0, okX = 0, n = 2000;
            for (int k = 0; k < n; k++)
            {
                var a = BTH.Cultivator(bs, 30, 30, 1, 10, ten);
                if (BodyRules.Breakthrough(a, w, rng) == BodyRules.BreakResult.Success) { ok++; T.True(a.Realm == 1 && a.Life > 150, "筑基寿元"); }
                var b = BTH.Cultivator(bs, 30, 30, 1, 10, ten); b.Xinmo = 1;
                if (BodyRules.Breakthrough(b, w, rng) == BodyRules.BreakResult.Success) okX++;
            }
            T.True(ok > n * 0.87 && ok < n * 0.93, $"成功率 {ok / (float)n}");
            T.True(okX > n * 0.41 && okX < n * 0.49, $"一个心魔 {okX / (float)n}");
            var c = BTH.Cultivator(bs, 30, 30, 1, 10, ten); c.Xinmo = 40;
            double t0 = BTH.Total(w, bs); float q0 = c.Qi;
            T.Eq(BodyRules.BreakResult.Failed, BodyRules.Breakthrough(c, w, rng), "几乎必败");
            T.Near(q0 * 0.5, c.Qi, 1e-3, "散一半"); T.Near(t0, BTH.Total(w, bs), 1e-2, "回到天地");
            var d = BTH.Cultivator(bs, 30, 30); d.Realm = 1; d.Dantian = BodyRules.DanBase;
            T.Near(0.4, BodyRules.BreakChance(d), 1e-5, "ρ=0");
            d.Tempered = BodyRules.Rho1 * d.Mass;
            T.Near(1, BodyRules.BreakChance(d), 1e-5, "ρ 到 ρ₁");
            T.Eq(BodyRules.BreakResult.Success, BodyRules.Breakthrough(d, w, rng), "必成"); T.Eq(2, d.Realm, "金丹");
            var e2 = BTH.Cultivator(bs, 30, 30); e2.Realm = 2; e2.Core = BodyRules.YingBase;
            T.Near(0.3, BodyRules.BreakChance(e2), 1e-5, "结婴 ρ=0");
            for (int k = 0; k < 100; k++)
            {
                var f = BTH.Cultivator(bs, 30, 30); f.Realm = 2; f.Core = BodyRules.YingBase; f.Xinmo = 40; f.Tempered = 10;
                t0 = BTH.Total(w, bs);
                var r = BodyRules.Breakthrough(f, w, rng);
                T.Near(t0, BTH.Total(w, bs), 1e-1, $"结婴{r}守恒");
            }
        });
        T.Case("身体·身死：存量、半灌窍穴、肉身、丹田、金丹全散回天地", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30);
            a.Tempered = 30; a.Dantian = 20; a.Core = 5; a.XueFill[20] = 3;
            double f0 = BTH.FieldSum(w), q = a.AllQi;
            BodyRules.Die(a, w, "old");
            T.Near(0, a.AllQi, 1e-9, "体内不剩"); T.Near(f0 + q, BTH.FieldSum(w), 1e-2, "全回灵气场");
        });
        T.Case("身体·由窍穴算出：容量、神识、灵根、效率", () =>
        {
            var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30, 1, 10, 10, 11, 13);
            T.Eq(3, a.Counts[1], "木窍 3"); T.Near(30, a.CapSum, 1e-4, "容量");
            T.Near(40 + 6 * Math.Sqrt(30), a.Shenshi, 1e-3, "神识");
            a.Tempered = 120; T.Near(40 + 6 * Math.Sqrt(30) + 40, a.Shenshi, 1e-3, "ρ=2 加 40");
            T.Eq(Element.Wood, a.LG.Dominant, "主属性");
            T.Near(Math.Pow(30 / 150.0, 1.3), a.Eff[1], 1e-5, "效率");
        });
    }
}
