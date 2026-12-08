// 身体测试工具：共用一个世界、造人、算灵气总量（天地 + 东西 + 身体）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;

public static class BTH
{
    static WorldField _w;
    public static WorldField W { get { if (_w == null) { _w = new WorldField { Seed = 5 }; _w.Init(); } return _w; } }
    public static Func<double> Rng(int seed = 1) { var r = new Random(seed); return () => r.NextDouble(); }
    public static double FieldSum(WorldField w) { double t = 0; foreach (var a in w.Field) foreach (var v in a) t += v; foreach (var a in w.Under) foreach (var v in a) t += v; return t; }
    public static double Total(WorldField w, Bodies bs)
    {
        double t = FieldSum(w) + bs.Qi();
        if (w.Matter != null) foreach (var th in w.Matter.All) foreach (var v in th.Qi) t += v;
        return t;
    }
    public static int[] None() => Enumerable.Repeat(-1, 36).ToArray();
    public static Body Person(Bodies bs, float x, float y, float age, int[] elem, float cap, int seed = 1)
        => BodyRules.Born(bs, x, y, age, W.Tick, Rng(seed), elem, elem.Select(e => e >= 0 ? cap : 0f).ToArray());
    public static Body Cultivator(Bodies bs, float x, float y, int e = 1, float cap = 10, params int[] open)
    {
        var a = Person(bs, x, y, 25, Enumerable.Repeat(e, 36).ToArray(), cap);
        foreach (var i in open.Length > 0 ? open : new[] { 10, 11, 13 }) BodyRules.OpenXue(a, i);
        for (int k = 0; k < 5; k++) a.QiE[k] = a.CapOf(k);
        return a;
    }
    public static (float x, float y) VeinOf(WorldField w, Element e)
    {
        var f = w.Field[(int)e]; int best = -1;
        for (int i = 0; i < f.Length; i++) if (w.Terrain.Height[i] > 0 && (best < 0 || f[i] > f[best])) best = i;
        return (best % WorldField.GW + 0.5f, best / WorldField.GW + 0.5f);
    }
    public static Thing Grain(Bodies bs, Body holder, float kg)
    {
        var t = new Thing { At = Where.Body, Holder = holder.Id };
        t.C[(int)Comp.Sugar] = kg * 0.7f; t.C[(int)Comp.Fiber] = kg * 0.15f; t.C[(int)Comp.Water] = kg * 0.15f; t.Cook = 1;
        W.Matter?.Add(t);
        return t;
    }
}
