// 身体·生理：饥饱、吃、喂、辟谷；受孕遗传、分娩、哺乳；心魔誓；神识
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;

public static class LifeTests
{
    public static void Register()
    {
        T.Case("生理·饥饱：储备一个半月；先动储备再亏空（衰弱）；亏空满一个月饿死", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng();
            var a = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            T.Near(1.5 * BodyRules.NeedAdult, a.Reserve, 1e-4, "储备");
            BodyRules.Month(a, w, bs, rng); T.True(a.Alive && a.Deficit == 0, "第一月吃储备");
            BodyRules.Month(a, w, bs, rng); T.True(a.Alive && a.Deficit > 0 && BodyRules.Weak(a) < 1, "亏空衰弱");
            BodyRules.Month(a, w, bs, rng); T.True(!a.Alive && a.Cause == "starve", "饿死");
        });
        T.Case("生理·吃饱不饿；筑基辟谷；婴孩要人喂、隔远喂不了", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng();
            var a = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            var b = BTH.Cultivator(bs, 31, 30); b.Tempered = BodyRules.Rho1 * b.Mass;
            for (int m = 0; m < 12; m++) { var g = BTH.Grain(bs, a, 20); T.Near(20, BodyRules.Eat(a, g, 20, w), 1e-4, "吃下"); BodyRules.Month(a, w, bs, rng); BodyRules.Month(b, w, bs, rng); }
            T.True(a.Alive && a.Deficit == 0, "一年不饿"); T.True(b.Alive, "淬到 ρ₁ 不吃也没事");
            var baby = BTH.Person(bs, 30, 30, 0.3f, BTH.None(), 0);   // 能吃干食的年龄按物种数据：人 6 个月起添辅食（WHO 2003）；原「两岁内吃不了」无出处，此例改用 0.3 岁
            var g2 = BTH.Grain(bs, baby, 50);
            T.Near(0, BodyRules.Eat(baby, g2, 5, w), 1e-9, "婴孩自己吃不了");
            g2.Holder = a.Id;
            var far = BTH.Person(bs, 40, 30, 30, BTH.None(), 0); g2.Holder = far.Id;
            T.Near(0, BodyRules.Feed(far, baby, g2, 5, w), 1e-9, "隔得远");
            g2.Holder = a.Id;
            a.Female = true; a.LactUntil = w.Tick + 1;
            for (int m = 0; m < 6; m++)
            {
                T.Near(1, BodyRules.Feed(a, baby, g2, 1, w), 1e-4, "喂（半岁约 6 kg，胃只装得下两三 kg 干食）");
                a.Milked = 0; T.True(BodyRules.Nurse(a, baby, 4, w.Tick) > 0, "喂奶"); BodyRules.Month(baby, w, bs, rng);   // 母亲一月出奶另记
            }
            T.True(baby.Alive, "喂着就活");
        });
        T.Case("生理·肠胃上限：一月最多吞 GutK × 体重 kg 干食，吞不下的留在世界里；多吃只补储备到上限", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng();
            var a = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            float cap = a.GutK * a.Mass;
            var g = BTH.Grain(bs, a, 200); float m0 = g.Mass, dryF = g.Dry / g.Mass;
            float got = BodyRules.Eat(a, g, 200, w);
            T.Near(cap / dryF, got, 1e-3, $"只吞下 {got:F1} kg（胃 {cap:F0} kg 干）");
            T.Near(m0 - got, g.Mass, 1e-3, "剩下的还在手里"); T.True(w.Matter.All.Contains(g), "东西还在世界里");
            T.Near(0, BodyRules.Eat(a, g, 10, w), 1e-5, "胃满了再吞不下");   // float32 精度（eps 1.2e-7 × 体量），胃容量经 M^0.75 后余 1e-8 级
            BodyRules.Month(a, w, bs, rng);
            T.Near(BodyRules.ReserveMonths * BodyRules.Need(a), a.Reserve, 1e-3, "多吃只补满储备");
            T.True(BodyRules.Eat(a, g, 10, w) > 0, "过了一月又能吃");
        });
        T.Case("生理·饭量随身体开发下降：ρ、丹田越高越少，到筑基身体为 0；Bigu 强制为 0", () =>
        {
            var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30); a.Age = 30; float prev = BodyRules.Need(a);
            T.Near(BodyRules.NeedAdult, prev, 1e-4, "未开发照常吃");
            for (int k = 1; k <= 10; k++) { a.Tempered = BodyRules.Rho1 * a.Mass * k / 10f; float n = BodyRules.Need(a); T.True(n < prev, "ρ 越高吃越少"); prev = n; }
            T.Near(0, prev, 1e-4, "ρ₁ 不用吃");
            var b = BTH.Cultivator(bs, 30, 30); b.Age = 30; b.Dantian = BodyRules.DanBase * 0.5f;
            T.Near(BodyRules.NeedAdult * 0.5, BodyRules.Need(b), 1e-3, "丹田半满吃一半");
            b.Dantian = BodyRules.DanBase; T.Near(0, BodyRules.Need(b), 1e-5, "丹田满不用吃");
            var c = BTH.Cultivator(bs, 30, 30); c.Age = 30; c.Realm = 2; T.Near(BodyRules.NeedAdult, BodyRules.Need(c), 1e-4, "只改境界名不辟谷");
            c.Bigu = true; T.Eq(0f, BodyRules.Need(c), "玩家强制辟谷");
        });
        T.Case("生理·吃灵谷：凡人只得饱腹，灵气散回；修士吸进自己属性的；守恒", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var m = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            var c = BTH.Cultivator(bs, 30, 30, 1, 100, 10, 11); for (int e = 0; e < 5; e++) c.QiE[e] = 0;
            var g1 = BTH.Grain(bs, m, 20); g1.Qi[1] = 12; var g2 = BTH.Grain(bs, c, 20); g2.Qi[1] = 12;
            double t0 = BTH.Total(w, bs);
            BodyRules.Eat(m, g1, 20, w); BodyRules.Eat(c, g2, 20, w);
            T.Near(14, m.Eaten, 1e-3, "凡人饱腹"); T.Near(0, m.Qi, 1e-9, "凡人没灵气");
            T.True(c.QiE[1] > 0 && c.QiE[1] <= 12, $"修士吸进 {c.QiE[1]}");
            T.True(!w.Matter.All.Contains(g1), "吃完的东西没了");
            T.Near(t0, BTH.Total(w, bs), 1e-2, "守恒");
        });
        T.Case("生理·受孕：一男一女一格之内、女方能生育，约 20%；同性 / 远 / 未成年 / 过六成寿 / 已怀不行", () =>
        {
            var bs = new Bodies(); var rng = BTH.Rng(9);
            var wo = BTH.Person(bs, 30, 30, 25, BTH.None(), 0); wo.Female = true;
            var m = BTH.Person(bs, 30, 30, 25, BTH.None(), 0); m.Female = false;
            int hit = 0, n = 3000;
            for (int k = 0; k < n; k++) { wo.PregnantAt = -1; if (BodyRules.Conceive(wo, m, 0, rng)) hit++; }
            T.True(hit > n * 0.17 && hit < n * 0.23, $"受孕率 {hit / (float)n}");
            wo.PregnantAt = -1;
            var w2 = BTH.Person(bs, 30, 30, 25, BTH.None(), 0); w2.Female = true;
            T.True(!BodyRules.Conceive(wo, w2, 0, rng), "同性");
            var far = BTH.Person(bs, 40, 30, 25, BTH.None(), 0); far.Female = false;
            T.True(!Enumerable.Range(0, 200).Any(_ => BodyRules.Conceive(wo, far, 0, rng)), "远");
            var girl = BTH.Person(bs, 30, 30, 14, BTH.None(), 0); girl.Female = true;
            T.True(!Enumerable.Range(0, 200).Any(_ => BodyRules.Conceive(girl, m, 0, rng)), "十四岁");
            var old = BTH.Person(bs, 30, 30, 25, BTH.None(), 0); old.Female = true; old.Age = old.Life * 0.61f;
            T.True(!Enumerable.Range(0, 200).Any(_ => BodyRules.Conceive(old, m, 0, rng)), "过六成寿");
            wo.PregnantAt = 0;
            T.True(!Enumerable.Range(0, 200).Any(_ => BodyRules.Conceive(wo, m, 0, rng)), "已怀");
        });
        T.Case("生理·怀胎十月生在母亲身边，窍穴来自父母；有奶、哺乳期不受孕、不喂回奶", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng(11); long t0 = w.Tick;
            var wo = BTH.Cultivator(bs, 30, 30); wo.Female = true; wo.Tempered = BodyRules.Rho1 * wo.Mass;
            var m = BTH.Cultivator(bs, 30, 30); m.Female = false; m.Tempered = BodyRules.Rho1 * m.Mass;
            int guard = 0; while (!BodyRules.Conceive(wo, m, w.Tick, rng) && guard++ < 500) { }
            T.True(wo.PregnantAt >= 0, "怀上");
            Body baby = null;
            for (int k = 0; k < 8; k++) { w.Tick++; baby = BodyRules.Gestate(wo, bs, w, rng); T.True(baby == null, "八个月没生"); }   // 孕期按物种数据：人 280 天 ≈ 9 月（Naegele；原「十月」是阴历月）
            w.Tick++; baby = BodyRules.Gestate(wo, bs, w, rng);
            T.True(baby != null && baby.MotherId == wo.Id && baby.FatherId == m.Id, "第九个月生");
            T.True(Math.Abs(baby.X - wo.X) < 1e-3, "生在身边");
            T.True(baby.XueElem.Count(e => e == 1) >= 30, "父母全身木窍");
            T.True(baby.Opened == 0 && baby.XueCap.All(c => c == 0), "未开、拓宽不遗传");
            if (wo.Alive)
            {
                T.True(BodyRules.Lactating(wo, w.Tick) && !BodyRules.Fertile(wo, w.Tick), "有奶、不受孕");
                T.Near(BodyRules.MilkMax(wo), BodyRules.Nurse(wo, baby, 50, w.Tick), 1e-4, "一月最多");
                T.True(BodyRules.Nurse(m, baby, 5, w.Tick) == 0, "男子没奶");
                w.Tick += 3;
                T.True(!BodyRules.Lactating(wo, w.Tick) && BodyRules.Fertile(wo, w.Tick), "回奶");
            }
            w.Tick = t0;
        });
        T.Case("心魔誓：攻击誓不攻击的人心魔 +1、作废不再罚；攻击别人不违；给对东西才算履行；到期没给 +1", () =>
        {
            var bs = new Bodies();
            var a = BTH.Cultivator(bs, 30, 30); var b = BTH.Cultivator(bs, 31, 30); var c = BTH.Cultivator(bs, 32, 30);
            var o = BodyRules.Swear(bs, a, 0, new Clause { Kind = ClauseKind.NoAttack, Who = b.Id });
            BodyRules.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = c.Id }); T.Eq(0, a.Xinmo, "攻击别人");
            BodyRules.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id }); T.True(a.Xinmo == 1 && o.Broken, "违誓");
            BodyRules.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id }); T.Eq(1, a.Xinmo, "作废不再罚");
            var g = BodyRules.Swear(bs, a, 0, new Clause { Kind = ClauseKind.Give, Who = b.Id, Due = 3, Thing = "grain" });
            BodyRules.CheckOath(a, new Deed { Kind = DeedKind.Give, Target = b.Id, Thing = "fruit" }); T.True(!g.Clauses[0].Done, "给错");
            BodyRules.CheckOath(a, new Deed { Kind = DeedKind.Give, Target = b.Id, Thing = "grain" }); T.True(g.Clauses[0].Done, "给对");
            BodyRules.Swear(bs, a, 0, new Clause { Kind = ClauseKind.Give, Who = c.Id, Due = 3 });
            BodyRules.CheckOathsDue(a, 3); T.Eq(1, a.Xinmo, "未到期");
            BodyRules.CheckOathsDue(a, 4); T.Eq(2, a.Xinmo, "到期没给");
        });
        T.Case("感知：眼睛有范围；神识凡人没有、花灵气散回、压不过护体探不透、对方察觉、凡人察觉不到", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            var m = BTH.Person(bs, 30, 30, 20, BTH.None(), 0);
            var lm = BTH.Person(bs, 65, 57, 20, BTH.None(), 0);   // 2a：眼睛并入感知，在整平的平地上看（视线不被地势挡）
            T.True(BodyRules.Look(lm, BTH.Person(bs, 68, 57, 20, BTH.None(), 0), SenseTests.W) != null, "看得见");
            T.True(BodyRules.Look(lm, BTH.Person(bs, 65 + 13, 57, 20, BTH.None(), 0), SenseTests.W) == null, "太远");
            var a = BTH.Cultivator(bs, 30, 30); var b = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
            T.True(BodyRules.Probe(m, b, 5, w) == null, "凡人没神识");
            double t0 = BTH.Total(w, bs);
            var r = BodyRules.Probe(a, b, 5, w);
            T.Near(25, a.Qi, 1e-4, "花了 5"); T.Near(t0, BTH.Total(w, bs), 1e-2, "散回天地");
            T.True(!r.Through, "探不透");
            r = BodyRules.Probe(a, b, 20, w);
            T.True(r.Through && r.Cultivator && Math.Abs(r.CapSum - 10) < 1e-3, "加大力道看透");
            T.True(b.Felt.Any(f => f.who == a.Id), "察觉");
            BodyRules.Probe(a, m, 1, w); T.True(m.Felt.Count == 0, "凡人察觉不到");
            T.True(typeof(ProbeResult).GetFields().All(f => !f.FieldType.IsGenericType && !f.FieldType.IsArray), "探不到随身之物");
        });
    }
}
