// 心魔誓：条款由人定；违背（做了不许做的、到期没做该做的）心魔加深
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class OathTests
{
    public static void Register()
    {
        T.Case("发誓不攻击某人，却攻击了：心魔 +1，誓言作废", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30);
            var o = s.Swear(a, new Clause { Kind = ClauseKind.NoAttack, Who = b.Id });
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id });
            T.Eq(1, a.Xinmo, "心魔");
            T.True(o.Broken, "作废");
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id });
            T.Eq(1, a.Xinmo, "作废的誓言不再罚");
        });
        T.Case("攻击别人不违誓", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30); var c = TH.Cultivator(s, 32, 30);
            s.Swear(a, new Clause { Kind = ClauseKind.NoAttack, Who = b.Id });
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = c.Id });
            T.Eq(0, a.Xinmo, "没违誓");
        });
        T.Case("发誓三个月内给某人东西：给了就履行；到期没给心魔 +1", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            a.IsPlayer = b.IsPlayer = true;
            var o1 = s.Swear(a, new Clause { Kind = ClauseKind.Give, Who = b.Id, Due = s.Field.Tick + 3 });
            var g = new Food { Kind = FoodKind.Grain, Jin = 5 }; a.Foods.Add(g);
            s.Give(a, b, g);
            T.True(o1.Clauses[0].Done, "履行");
            var c = TH.Person(s, 32, 30, 30, TH.None(), 0); c.IsPlayer = true;
            s.Swear(a, new Clause { Kind = ClauseKind.Give, Who = c.Id, Due = s.Field.Tick + 3 });
            for (int k = 0; k < 4; k++) { foreach (var x in new[] { a, b, c }) x.Eaten = 30; s.Step(); }
            T.Eq(1, a.Xinmo, "到期没给");
        });
            T.Case("誓言写明给什么：给错东西不算履行，给对了才算", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            var o = s.Swear(a, new Clause { Kind = ClauseKind.Give, Who = b.Id, Due = s.Field.Tick + 3, Thing = "food:Grain" });
            var fruit = new Food { Kind = FoodKind.Fruit, Jin = 5 }; a.Foods.Add(fruit);
            s.Give(a, b, fruit);
            T.True(!o.Clauses[0].Done, "给的是果子");
            var grain = new Food { Kind = FoodKind.Grain, Jin = 5 }; a.Foods.Add(grain);
            s.Give(a, b, grain);
            T.True(o.Clauses[0].Done, "给了谷");
        });
}
}
