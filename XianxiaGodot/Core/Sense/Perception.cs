// 感知（阶段 2a）之规则：信号传到感官，过阈值就收到。
//   光：看见 = 眼力 × 目标处的光 × 目标大小 / 距离 × 树叶透光；地势或实心构件挡住就看不见。
//   声：收到的声级 = 1 m 处声级 − 20 lg 距离 − AirDb × 距离 − 墙（按材料 dB）− 地势绕射；清晰度 = 超出听阈的振幅比。睡着的人听到了就醒（惊醒）。
//   味：顺风成羽流——下风处浓度 = 源强 /（风速 × σ²）× 横向高斯，σ = 1 + 0.25 × 顺风距离；上风只剩几米内的扩散；墙按空气透过率 WallPerm。
//   灵气扰动：只有神识收得到；强度 = 扰动量 × 神识 / 100 ÷ 距离衰减（与神识探查同一衰减）；实心构件、地势按 WallPerm 挡（与灵气的形状一致）。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Sense
{
    using Body = Xianxia.Body.Body;

    public static class Perception
    {
        public const float TraceDepthSeen = 0.01f;   // 痕迹深过 1 cm 就和地面一样显眼；浅的按比例淡

        static float Mz(Scene sc, Body b) => sc.Ground(BodyRules.Mx(b), BodyRules.My(b)) + Organs.EyeHeight(b);

        // 看一个身体：返回清晰度（0 = 看不见）
        public static float SeeBody(Scene sc, Body me, Body b, out float level)
        {
            level = 0;
            if (me == b || !b.Alive || !me.Alive) return 0;
            float eye = Organs.Eye(me); if (eye <= 0) return 0;
            float mx = BodyRules.Mx(me), my = BodyRules.My(me), bx = BodyRules.Mx(b), by = BodyRules.My(b);
            float d = Math.Max(0.5f, Dist(mx, my, bx, by)), size = Organs.Size(b);
            level = sc.LightAt(bx, by);
            float c = eye * level * size / d; if (c < 1) return 0;
            var p = sc.Path(mx, my, Mz(sc, me), bx, by, sc.Ground(bx, by) + size / 2);
            if (p.Ground || p.Walls > 0) return 0;
            return c * MathF.Exp(-p.Leaf);
        }

        public static List<Percept> Of(Scene sc, Body me)
        {
            var into = new List<Percept>();
            if (me == null || !me.Alive) return into;
            var w = sc.W; float mx = BodyRules.Mx(me), my = BodyRules.My(me), mz = Mz(sc, me);
            float eye = Organs.Eye(me), floor = Organs.Ear(me), nose = Organs.Nose(me), shen = Organs.Shen(me);

            // ---------- 看：身体、火、地面痕迹 ----------
            if (eye > 0)
            {
                float range = eye * sc.MaxLight * sc.MaxBody;
                var near = new List<Body>(); sc.BodiesNear(mx, my, range, near);
                foreach (var b in near)
                {
                    float c = SeeBody(sc, me, b, out float lv); if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = BodyRules.Mx(b), Y = BodyRules.My(b), Level = lv, Clarity = c, Grade = g, Body = true,
                        Kind = g >= Grade.Kind ? b.Species : int.MinValue, Age = g >= Grade.Kind ? (int)b.Age : -1, Who = g >= Grade.Who ? b.Id : 0 });
                }
                foreach (var f in sc.Fires)
                {
                    float fx = f.Fx + 0.5f, fy = f.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, fx, fy));
                    float c = eye * sc.LightAt(fx, fy) * Matter.Size(f) / d; if (c < 1) continue;
                    var p = sc.Path(mx, my, mz, fx, fy, sc.Ground(fx, fy) + 0.3f); if (p.Ground || p.Walls > 0) continue;
                    c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = fx, Y = fy, Clarity = c, Grade = g, What = State(new Change { Of = Subject.Thing, Id = f.Id, Prop = "Burning", To = true }, g) });
                }
                if (sc.S != null) SeeTraces(sc, me, eye, mx, my, mz, into);
            }

            // ---------- 信号：声、看得见的变化、灵气扰动 ----------
            float reach = Math.Max(Math.Max(1200, eye * sc.MaxLight * 2), QiRules.ShenshiMaxRange);
            var sigs = new List<Signal>(); w.Signals.Near(mx, my, reach, sigs);
            foreach (var s in sigs)
            {
                if (s.Src == me.Id && s.Src != 0) continue;
                float d = Math.Max(1, Dist(mx, my, s.X, s.Y)), sz = sc.Ground(s.X, s.Y) + 1;
                PathInfo? path = null;
                PathInfo P() => path ??= sc.Path(mx, my, mz, s.X, s.Y, sz);
                if (s.Sound > 0)
                {
                    float r0 = s.Sound - 20 * MathF.Log10(d) - Scene.AirDb * d;
                    if (r0 >= floor)
                    {
                        var p = P(); float r = r0 - p.WallDb - (p.Ground ? Scene.GroundDb : 0);
                        float c = MathF.Pow(10, (r - floor) / 20);
                        if (c >= 1)
                        {
                            into.Add(FromSignal(s, Channel.Sound, r, c, w.Tick, true));
                            if (me.Asleep) me.Asleep = false;   // 惊醒：身体的反射，不是意志
                        }
                    }
                }
                if (s.Show > 0 && eye > 0)
                {
                    float c = eye * sc.LightAt(s.X, s.Y) * s.Show / d;
                    if (c >= 1) { var p = P(); if (!p.Ground && p.Walls == 0) { c *= MathF.Exp(-p.Leaf); if (c >= 1) into.Add(FromSignal(s, Channel.Light, c, c, w.Tick, false)); } }
                }
                if (s.Qi > 0 && shen > 0 && d <= QiRules.ShenshiMaxRange)
                {
                    float r0 = s.Qi * shen / 100f / QiRules.DistFactor(d), c = r0 / Organs.QiFloor;
                    if (c >= 1)
                    {
                        var p = P(); float perm = MathF.Pow(Shape.WallPerm, p.Walls + (p.Ground ? 1 : 0));
                        c *= perm; if (c >= 1) into.Add(FromSignal(s, Channel.Qi, r0 * perm, c, w.Tick, false));
                    }
                }
            }

            // ---------- 闻 ----------
            if (nose > 0 && sc.MaxSmell > 0)
            {
                float u = Scene.WindMs * Math.Max(0.1f, w.Climate != null && Shape.InFine((int)mx, (int)my) ? w.Climate.WindSpeed(Shape.BigOf((int)mx, (int)my), sc.Month) : 1);
                float sig = MathF.Sqrt(sc.MaxSmell * nose / (u * Organs.NoseFloor)), r = Math.Min(3000, (sig - 1) / 0.25f + 10);
                var sm = new List<Smell>(); sc.SmellsNear(mx, my, r, sm);
                foreach (var s in sm)
                {
                    if (s.Body == me) continue;
                    float conc = Plume(s.Q, s.X, s.Y, mx, my, sc.WindDir, u), c = conc * nose / Organs.NoseFloor;
                    if (c < 1) continue;
                    var p = sc.Path(mx, my, mz, s.X, s.Y, sc.Ground(s.X, s.Y) + 0.5f);
                    c *= MathF.Pow(Shape.WallPerm, p.Walls); if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    var pc = new Percept { Tick = w.Tick, By = Channel.Scent, X = s.X, Y = s.Y, Level = conc, Clarity = c, Grade = g };
                    if (s.Body != null) { pc.Body = true; if (g >= Grade.Kind) pc.Kind = s.Body.Species; if (g >= Grade.Who) pc.Who = s.Body.Id; }
                    else pc.What = State(new Change { Of = Subject.Thing, Id = s.Thing.Id, Prop = s.Prop }, g);
                    into.Add(pc);
                }
            }
            return into;
        }

        // 一群感知者在同一时刻各自感知（并行；每人只改自己的醒睡）
        public static List<Percept>[] All(Scene sc, IList<Body> who)
        {
            var r = new List<Percept>[who.Count];
            Par.For(0, who.Count, i => r[i] = Of(sc, who[i]));
            return r;
        }

        // 下风处的浓度（源强 kg/月；风向是风吹去的方向）
        public static float Plume(float q, float sx, float sy, float x, float y, (float dx, float dy) wind, float u)
        {
            float rx = x - sx, ry = y - sy, along = rx * wind.dx + ry * wind.dy, d = MathF.Sqrt(rx * rx + ry * ry);
            if (along > 0)
            {
                float cross2 = Math.Max(0, d * d - along * along), sg = 1 + 0.25f * along;
                return q / (u * sg * sg) * MathF.Exp(-cross2 / (2 * sg * sg));
            }
            return q / u * MathF.Exp(-d / 2);   // 上风：只有几米内的扩散
        }

        static Percept FromSignal(Signal s, Channel by, float level, float c, long tick, bool sound)
        {
            var g = Organs.GradeOf(c);
            var p = new Percept { Tick = tick, By = by, X = s.X, Y = s.Y, Level = level, Clarity = c, Grade = g, What = State(s.What, g) };
            if (s.Src != 0 && g >= Grade.Kind) p.Kind = s.SrcKind;
            if (s.Src != 0 && g >= Grade.Who) p.Who = s.Src;
            if (sound && g >= Grade.Kind) p.Said = s.Said;
            return p;
        }
        static Change State(Change ch, Grade g) => ch == null || g < Grade.Kind ? null : g >= Grade.Who ? ch : ch.Blur();

        static void SeeTraces(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
        {
            float r = eye * sc.MaxLight * Traces.MaxSize;
            if (sc.S.Traces.Count == 0) return;
            if (sc.S.Traces.Count < (2 * r / WorldField.CellMeters + 1) * (2 * r / WorldField.CellMeters + 1))
            {   // 痕迹稀：直接过一遍有痕迹的大格
                foreach (var kv in sc.S.Traces)
                {
                    float cx = (kv.Key % WorldField.GW + 0.5f) * WorldField.CellMeters, cy = (kv.Key / WorldField.GW + 0.5f) * WorldField.CellMeters;
                    if (Math.Abs(cx - mx) > r + 10 || Math.Abs(cy - my) > r + 10) continue;
                    SeeTraceList(sc, eye, mx, my, mz, kv.Value, into);
                }
                return;
            }
            int bx0 = Math.Max(0, (int)((mx - r) / WorldField.CellMeters)), bx1 = Math.Min(WorldField.GW - 1, (int)((mx + r) / WorldField.CellMeters));
            int by0 = Math.Max(0, (int)((my - r) / WorldField.CellMeters)), by1 = Math.Min(WorldField.GH - 1, (int)((my + r) / WorldField.CellMeters));
            for (int by = by0; by <= by1; by++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (sc.S.Traces.TryGetValue(WorldField.Idx(bx, by), out var l)) SeeTraceList(sc, eye, mx, my, mz, l, into);
                }
        }
        static void SeeTraceList(Scene sc, float eye, float mx, float my, float mz, List<Trace> l, List<Percept> into)
        {
                    foreach (var t in l)
                    {
                        float tx = t.Fx + 0.5f, ty = t.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, tx, ty));
                        float c = eye * sc.LightAt(tx, ty) * t.Size * Math.Min(1, t.Depth / TraceDepthSeen) / d; if (c < 1) continue;
                        var p = sc.Path(mx, my, mz, tx, ty, sc.Ground(tx, ty) + 0.05f); if (p.Ground || p.Walls > 0) continue;
                        c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
                        var g = Organs.GradeOf(c);
                        Trace seen = null;
                        if (g >= Grade.Kind) seen = new Trace { Fx = t.Fx, Fy = t.Fy, Is = t.Is, Depth = t.Depth, Size = t.Size, Dx = t.Dx, Dy = t.Dy, Tick = t.Tick, SrcKind = t.SrcKind, Src = g >= Grade.Who ? t.Src : 0 };
                        into.Add(new Percept { Tick = sc.W.Tick, By = Channel.Light, X = tx, Y = ty, Clarity = c, Grade = g, Trace = seen });
                    }
        }

        static float Dist(float ax, float ay, float bx, float by) { float dx = bx - ax, dy = by - ay; return MathF.Sqrt(dx * dx + dy * dy); }
    }
}
