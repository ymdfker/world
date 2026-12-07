// 感知：眼睛人人都有；神识 = 调度灵气探查，花灵气、压过护体才看得透、被探的人会察觉、探不到随身之物
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SenseTests
{
    public static void Register()
    {
        T.Case("眼睛：范围内看得见在做什么；太远看不见", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 20, TH.None(), 0); var b = TH.Person(s, 35, 30, 20, TH.None(), 0);
            s.Did(b, Act.Harvest, null, "采药");
            var v = s.Look(a, b);
            T.True(v != null && v.Doing == Act.Harvest && v.Note == "采药", "看见他在采药");
            var far = TH.Person(s, 30 + WorldSim.EyeRange + 1, 30, 20, TH.None(), 0);
            T.True(s.Look(a, far) == null, "太远");
        });
        T.Case("神识：凡人探不了；花灵气（散回天地）；力道压不过护体就探不透", () =>
        {
            var s = TH.Sim();
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30, 1, 10, 10);   // b：存量 10，护体 10
            T.True(s.Probe(m, b, 5) == null, "凡人没有神识");
            double t0 = TH.Total(s);
            var r = s.Probe(a, b, 5);
            T.Near(25, a.Qi, 1e-4, "花了 5");
            T.Near(t0, TH.Total(s), 1e-2, "花掉的散回天地");
            T.True(!r.Through, "力道 5×神识/100 ≈ 3.6 < 护体 10：探不透");
            r = s.Probe(a, b, 20);
            T.True(r.Through && r.Cultivator && Math.Abs(r.CapSum - 10) < 1e-3, "加大力道：看出他开了一窍、容量 10");
        });
        T.Case("神识：被探的人体内有灵气就察觉，知道是谁；凡人察觉不到；随身之物探不到", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30, 1, 10, 10);
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            s.Probe(a, b, 1); s.Probe(a, m, 1);
            T.True(b.Felt.Any(f => f.who == a.Id), "他察觉了");
            T.True(m.Felt.Count == 0, "凡人察觉不到");
            T.True(s.Probe(a, m, 1).Through && !s.Probe(a, m, 1).Cultivator, "看得出他是凡人");
            T.True(typeof(ProbeResult).GetFields().All(f => !f.FieldType.IsGenericType && !f.FieldType.IsArray), "探查结果里没有随身之物");
        });
    }
}
