// 规则层：灵根由已开窍穴构造；服丹只吸得进自己吸纳效率那一份
using System;
using Xianxia.Rules;

public static class RulesTests
{
    public static void Register()
    {
        T.Case("灵根：已开窍穴数 + 吸纳效率；效率封顶 1；主属性看效率", () =>
        {
            var lg = new LingGen(new[] { 0, 4, 0, 2, 0 }, new[] { 0f, 0.4f, 0f, 1.7f, 0f });
            T.Eq(2, lg.KindCount, "两种");
            T.Eq(Element.Fire, lg.Dominant, "主属性按效率");
            T.Near(1, lg.Efficiency(Element.Fire), 1e-6, "封顶 1");
            T.Near(0.4, lg.Efficiency(Element.Wood), 1e-6, "木");
            T.Near(0, lg.Efficiency(Element.Metal), 1e-6, "没有的属性");
            T.True(lg.Label().Contains("双灵根"), lg.Label());
        });
        T.Case("服丹：每属性吸进 = 所含 × 吸纳效率；凡人吸不进", () =>
        {
            var p = new Pill { Count = 1, Imp = 0, Temp = 0 }; p.Q[1] = 40; p.Q[3] = 10;
            var lg = new LingGen(new[] { 0, 4, 0, 0, 0 }, new[] { 0f, 0.5f, 0f, 0f, 0f });
            T.Near(20, Furnace.Take(p, lg).Gained, 1e-4, "只吸木的一半");
            var mortal = new LingGen(new int[5], new float[5]);
            T.Near(0, Furnace.Take(p, mortal).Gained, 1e-6, "凡人");
        });
    }
}
