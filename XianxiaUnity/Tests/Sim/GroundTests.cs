// 地上的东西：死者随身之物落在原地；捡、给、拿只看距离和对方能不能抵抗
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class GroundTests
{
    static HerbItem Herb(float p) { var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = p; return h; }

    public static void Register()
    {
        T.Case("死者随身之物全落在原地；凶手什么也不自动得到", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var k = TH.Cultivator(s, 31, 30);
            a.Bag.Add(Herb(5)); a.Foods.Add(new Food { Kind = FoodKind.Grain, Jin = 10 });
            double t0 = TH.Total(s);
            s.Die(a, "killed", k);
            T.Eq(0, a.Bag.Count + a.Foods.Count, "身上空了");
            T.Eq(0, k.Bag.Count, "凶手没自动得到");
            T.True(s.Ground.Count >= 2 && s.Ground.All(g => g.X == 30 && g.Y == 30), "落在原地");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("捡：一格之内的地上东西谁都能捡", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30.5f, 30.5f, 30, TH.None(), 0);
            var g = s.Drop(30, 30, Herb(3));
            var far = TH.Person(s, 40, 30, 30, TH.None(), 0);
            T.True(!s.PickUp(far, g), "太远");
            T.True(s.PickUp(a, g) && a.Bag.Count == 1 && !s.Ground.Contains(g), "捡到");
        });
        T.Case("给：一格之内，自己的东西给别人", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            var h = Herb(2); a.Bag.Add(h);
            T.True(s.Give(a, b, h) && b.Bag.Contains(h) && !a.Bag.Contains(h), "给了");
            T.True(!s.Give(a, b, h), "已经不在手上");
        });
        T.Case("拿：对方能抵抗就拿不到；倒地或不抵抗就拿得到", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            var h = Herb(2); b.Bag.Add(h);
            T.True(!s.Take(a, b, h), "能抵抗");
            b.Yielding = true; T.True(s.Take(a, b, h) && a.Bag.Contains(h), "不抵抗");
            b.Yielding = false; var h2 = Herb(1); b.Bag.Add(h2);
            s.KnockDown(b);
            T.True(!s.CanAct(b), "倒地这个月动不了");
            T.True(s.Take(a, b, h2), "倒地");
            s.Field.Tick += 1;
            T.True(s.CanAct(b), "过了这个月爬起来");
        });
    }
}
