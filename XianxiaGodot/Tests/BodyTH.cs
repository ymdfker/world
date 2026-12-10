using System.Collections.Generic;
// 身体测试工具：共用一个世界、造人、算灵气总量（天地 + 东西 + 身体）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;

public static class BTH
{
    static WorldField _w;
    public static WorldField W => _w ??= WorldField.Fresh(5);
    public static void Reset() => _w = null;   // 每例前（T）：下回要时从开天快照读一份全新的
    // 动物吃一口：排一个「吃」动作照做（吃只有这条路）
    public static float Graze(Body b, Xianxia.Life.Biota L, int prey)
    {
        float e0 = b.Eaten; var a = new Xianxia.Act.Act { Verb = Xianxia.Act.Verb.Eat, Prey = prey, Sec = 600 };
        b.Queue = new Xianxia.Act.Queue(); b.Queue.Add(a); Xianxia.Act.Verbs.Do(new Xianxia.Act.Clock(L.F, L.Beasts), b, a, 1, 0, true);
        return b.Eaten - e0;
    }
    // 动物过一月（统一身体：同人的 BodyRules.Month）；死了变尸体。返回生下的（同窝都登记在 L.Beasts）
    public static List<Body> BeastMonth(Body b, Xianxia.Life.Biota L)
    {
        int n0 = L.Beasts.All.Count;
        Xianxia.Body.BodyRules.Month(b, L.F, L.Beasts, () => 0.5);
        if (!b.Alive && b.Mass > 0) Xianxia.Body.BodyRules.Corpse(b, L.F);
        var got = new List<Body>(); for (int k = n0; k < L.Beasts.All.Count; k++) got.Add(L.Beasts.All[k]);
        return got;
    }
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
    // 记下 (fx, fy) 周围大格的地形（细格、痕迹、地势），返回还原它的动作：挖、堆的测试不给共用世界留坑
    public static Action Keep(WorldField w, int fx, int fy)
    {
        var S = w.Shape; int bx = fx / Patch.N, by = fy / Patch.N; bool dirty = S.RerouteDirty;
        var saved = new System.Collections.Generic.List<Action>();
        for (int y = by - 1; y <= by + 1; y++) for (int x = bx - 1; x <= bx + 1; x++)
        {
            if (!WorldField.InMap(x, y)) continue;
            int big = WorldField.Idx(x, y); float h = w.Terrain.Height[big];
            var tr = S.Traces.TryGetValue(big, out var l) ? l.ToList() : null;
            if (S.Patches.TryGetValue(big, out var p))
            {
                var dug = (float[])p.Dug.Clone(); var dep = (float[])p.Depth.Clone(); var pile = p.Pile.Select(z => z.ToList()).ToArray();
                saved.Add(() => { dug.CopyTo(p.Dug, 0); dep.CopyTo(p.Depth, 0); for (int k = 0; k < Patch.NN; k++) { p.Pile[k].Clear(); p.Pile[k].AddRange(pile[k]); } });
            }
            else saved.Add(() => { S.Patches.Remove(big); S.Owned[big] = false; });
            saved.Add(() => { w.Terrain.Height[big] = h; if (tr == null) S.Traces.Remove(big); else S.Traces[big] = tr; });
        }
        return () => { foreach (var a in saved) a(); S.RerouteDirty = dirty; };
    }
}
