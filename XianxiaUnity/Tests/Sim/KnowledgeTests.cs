// 知识：口授要在一格之内；玉简耗一份灵玉，谁拿到谁能读
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class KnowledgeTests
{
    public static void Register()
    {
        T.Case("口授：一格之内能教；学的人从两成熟练起步", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30); var far = TH.Cultivator(s, 40, 30);
            a.Techs.Add(new KnownTech { Id = 1, Mastery = 0.9f });
            T.True(!s.Teach(a, far, KnowKind.Tech, 0), "太远");
            T.True(s.Teach(a, b, KnowKind.Tech, 0), "教了");
            var k = b.Techs.FirstOrDefault(t => t.Id == 1);
            T.True(k != null && Math.Abs(k.Mastery - WorldSim.LearnStart) < 1e-4, "两成熟练");
            T.Eq(1, a.Techs.Count, "教的人没少");
        });
        T.Case("玉简：耗一份灵玉；读的人学会；玉简是身外之物，能落地、能被捡走", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30);
            a.Techs.Add(new KnownTech { Id = 2, Mastery = 0.8f });
            T.True(s.Write(a, KnowKind.Tech, 0) == null, "没有灵玉写不了");
            a.Ores.Add(new OreStack { Id = "lingyu", N = 1 });
            double t0 = TH.Total(s);
            var slip = s.Write(a, KnowKind.Tech, 0);
            T.True(slip != null && a.Slips.Contains(slip) && a.Ores.Sum(o => o.N) == 0, "刻成、灵玉耗掉");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            T.True(s.Give(a, b, slip) && s.Read(b, slip), "给了、读了");
            T.True(b.Techs.Any(t => t.Id == 2), "学会");
            s.Die(b, "old");
            T.True(s.Ground.Any(g => g.Thing == slip), "死后玉简落在地上");
        });
    }
}
