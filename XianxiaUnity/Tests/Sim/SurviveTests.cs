// 临时求生剧本（WorldSim.Survive.cs，阶段 3 随之删除）：只靠物理函数活下去；不破坏守恒
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SurviveTests
{
    static (float x, float y) FertileSpot(WorldSim s)
    {
        int best = TH.FertileArea(s);   // 身边一片肥的地：单格最肥的可能孤零零贴着湖海
        return (best % WorldField.GW + 0.5f, best / WorldField.GW + 0.5f);
    }

    public static void Register()
    {
        T.Case("抱：一格之内的婴孩抱起来，走到哪带到哪；大孩子抱不动", () =>
        {
            var s = TH.Sim();
            var mom = TH.Person(s, 30.5f, 30.5f, 25, TH.None(), 0);
            var baby = TH.Person(s, 30.5f, 31f, 0.5f, TH.None(), 0);
            var kid = TH.Person(s, 30.5f, 31f, 6, TH.None(), 0);
            T.True(!s.Carry(mom, kid), "六岁的不抱");
            T.True(s.Carry(mom, baby), "抱起婴孩");
            T.True(WorldSim.RealmSpeed[0] >= 60, $"凡人一月走得到 50 格外：{WorldSim.RealmSpeed[0]} 格");
            mom.Tx = 80.5f; mom.Ty = 40.5f;
            typeof(WorldSim).GetMethod("Move", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(s, new object[] { mom });
            T.Near(80.5, mom.X, 1e-3, "一个月走到");
            T.Near(mom.X, baby.X, 1e-4, "婴孩跟着"); T.Near(mom.Y, baby.Y, 1e-4, "婴孩跟着");
        });
        T.Case("求生剧本：独自一人在肥地上带着一年口粮兼种子，靠撒种、照料、收割、采集活过三年", () =>
        {
            var s = TH.Sim();
            var (x, y) = FertileSpot(s);
            var a = TH.Person(s, x, y, 25, TH.None(), 0); a.Life = 80;
            a.Foods.Add(new Food { Kind = FoodKind.Grain, Jin = 360 });
            bool sowed = false;
            for (int m = 0; m < 36; m++) { s.Step(); sowed |= s.Crops.Count > 0; }
            T.True(a.Alive, $"三年后还活着（{a.Cause}）");
            T.True(sowed, "种过地");
            T.True(a.Foods.Sum(f => f.Jin) > 100, $"手里还有余粮 {a.Foods.Sum(f => f.Jin):F0} 斤");
        });
        T.Case("求生剧本：一家人（夫妻、婴孩）过两年，灵气总量守恒", () =>
        {
            var s = TH.Sim();
            var (x, y) = FertileSpot(s);
            var man = TH.Person(s, x, y, 25, TH.None(), 0); man.Female = false; man.Life = 80;
            var wife = TH.Person(s, x, y, 23, TH.None(), 0); wife.Female = true; wife.Life = 80;
            var baby = TH.Person(s, x, y, 0.5f, TH.None(), 0); baby.Life = 80;
            baby.MotherId = wife.Id; baby.FatherId = man.Id;
            foreach (var p in new[] { man, wife })
            {
                var g = new Food { Kind = FoodKind.Grain, Jin = 400 }; g.Q[1] = 20; g.Q[3] = 10;   // 带灵气的谷：吃下去、撒下去、烂掉都要守恒
                p.Foods.Add(g);
            }
            double worst = 0;
            for (int m = 0; m < 24; m++)
            {
                double t0 = TH.Total(s);
                s.Step();
                worst = Math.Max(worst, Math.Abs(TH.Total(s) - t0));
            }
            T.True(worst < 0.5, $"每月最大偏差 {worst}");
            T.True(man.Alive && wife.Alive && baby.Alive, $"一家都活着：{man.Cause}/{wife.Cause}/{baby.Cause}");
        });
    }
}
