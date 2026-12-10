// 感知（阶段 2a）之规则：信号传到感官，过阈值就收到。
//   光：看见 = 眼力 × 目标处的光 × 目标大小 / 距离 × 树叶透光；地势或实心构件挡住就看不见。
//   声：收到的声级 = 1 m 处声级 − 20 lg 距离 − AirDb × 距离 − 墙（按材料 dB）− 地势绕射；清晰度 = 超出听阈的振幅比。睡着的人听到了就醒（惊醒）。
//   味：读空气里飘着的烟团（Air）——每个源的烟团浓度相加；烟团与鼻子之间隔墙按 WallPerm。源没了，余味还在，飘散后才没。
//   东西：拿在手里的随持有者看得见（看清了知道谁拿着什么），收在囊中的看不见。
//   本体感（Self）：自己身体的状态（伤、饥饱、身上的东西含囊中、能察觉灵气者自己的灵气）与发生在自己身上 / 由自己身体发出的变化，清晰度恒为 SelfClarity，与眼耳睡醒无关。
//     睡着时痛（伤势之和 ≥ PainFloor）或身体被别人的变化碰到，就醒（与惊醒同一反射）。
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
            level = sc.LightAt(bx, by, d / (eye * size));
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
            Feel(sc, me, mx, my, into);

            // ---------- 看：身体、火、地面痕迹 ----------
            if (eye > 0)
            {
                float range = sc.SeeRange(mx, my, eye * sc.MaxBody);
                var near = new List<Body>(); sc.BodiesNear(mx, my, range, near);
                foreach (var b in near)
                {
                    float c = SeeBody(sc, me, b, out float lv); if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = BodyRules.Mx(b), Y = BodyRules.My(b), Level = lv, Clarity = c, Grade = g, Body = true,
                        Kind = g >= Grade.Kind ? b.Species : int.MinValue, Age = g >= Grade.Kind ? b.Age : -1, Mass = g >= Grade.Kind ? b.Mass : 0, Who = g >= Grade.Who ? b.Id : 0,
                        Looks = g >= Grade.Kind ? FleshLooks : -1 });   // 看得出是哪类，也就看得出是一身皮肉（同类也是；吃不吃由意志算代价）
                    // 手里拿着的东西：与身体同一条视线，清晰度按大小比
                    if (sc.InHand.TryGetValue(b.Id, out var held))
                        foreach (var t in held)
                        {
                            float ct = c * Matter.Size(t) / Organs.Size(b); if (ct < 1) continue;
                            var gt = Organs.GradeOf(ct);
                            into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = BodyRules.Mx(b), Y = BodyRules.My(b), Level = lv, Clarity = ct, Grade = gt,
                                What = State(new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", To = b.Id }, gt), Looks = gt >= Grade.Kind ? Matter.Looks(t) : -1 });
                        }
                }
                foreach (var f in sc.Fires)
                {
                    float fx = f.X, fy = f.Y, d = Math.Max(0.5f, Dist(mx, my, fx, fy));
                    float c = eye * sc.LightAt(fx, fy) * Matter.Size(f.T) / d; if (c < 1) continue;
                    var p = sc.Path(mx, my, mz, fx, fy, sc.Ground(fx, fy) + 0.3f); if (p.Ground || p.Walls > 0) continue;
                    c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = fx, Y = fy, Clarity = c, Grade = g, What = State(new Change { Of = Subject.Thing, Id = f.T.Id, Prop = "Burning", To = true }, g), Looks = g >= Grade.Kind ? Matter.Looks(f.T) : -1 });
                }
                if (sc.S != null) SeeTraces(sc, me, eye, mx, my, mz, into);
                SeeLand(sc, me, eye, mx, my, into);
                if (me.Species < 0 && sc.FarDue != null && sc.FarDue(me)) FarSight.Look(sc, me, eye, mx, my, mz, into);   // 远看：换了一片地、或新的一天（光变了）才再看
            }

            // ---------- 信号：声、看得见的变化、灵气扰动 ----------
            float reach = Math.Max(Math.Max(1200, sc.SeeRange(mx, my, eye * 2)), QiRules.ShenshiMaxRange);
            var sigs = new List<Signal>(); w.Signals.Near(mx, my, reach, sigs, sc.SinceOf != null ? sc.SinceOf(me) : sc.SinceId);   // 信号是瞬时的：只收上次感知之后发出的
            foreach (var s in sigs)
            {
                if (Mine(s, me))
                {   // 本体感：发生在我身上、或由我身体发出的变化
                    into.Add(Self(w.Tick, mx, my, me, s.What, s.Src == me.Id ? me.Id : 0));
                    if (me.Asleep && s.Src != me.Id && s.What != null && s.What.Of == Subject.Body) me.Asleep = false;   // 身体被碰到：惊醒
                }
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
            if (nose > 0 && w.Air.Count > 0)
            {
                var puffs = new List<Puff>(); w.Air.Near(mx, my, puffs);
                var by = new Dictionary<object, (float conc, Puff top, float best)>();
                foreach (var pf in puffs)
                {
                    if (pf.Body == me) continue;
                    float conc = pf.At(mx, my); if (conc * nose < Organs.NoseFloor * 1e-3f) continue;
                    object k = pf.Body != null ? pf.Body : (object)(pf.Thing, pf.Prop);
                    by.TryGetValue(k, out var e);
                    if (conc > e.best) { e.top = pf; e.best = conc; }
                    e.conc += conc; by[k] = e;
                }
                foreach (var (conc0, s, _) in by.Values)
                {
                    float c = conc0 * nose / Organs.NoseFloor; if (c < 1) continue;
                    var p = sc.Path(mx, my, mz, s.X, s.Y, sc.Ground(s.X, s.Y) + 0.5f);   // 鼻子与最浓那团之间隔着墙
                    float perm = MathF.Pow(Shape.WallPerm, p.Walls), conc = conc0 * perm; c *= perm; if (c < 1) continue;
                    var g = Organs.GradeOf(c);
                    var pc = new Percept { Tick = w.Tick, By = Channel.Scent, X = s.Ox, Y = s.Oy, Level = conc, Clarity = c, Grade = g };
                    if (s.Body != null) { pc.Body = true; if (g >= Grade.Kind) { pc.Kind = s.Body.Species; pc.Mass = s.Body.Mass; } if (g >= Grade.Who) pc.Who = s.Body.Id; }
                    else pc.What = State(new Change { Of = Subject.Thing, Id = s.Thing.Id, Prop = s.Prop }, g);
                    into.Add(pc);
                }
            }
            return into;
        }

        // 自己身体此刻的状态
        static void Feel(Scene sc, Body me, float mx, float my, List<Percept> into)
        {
            long t = sc.W.Tick; float hurt = BodyRules.BodyHurt(me); foreach (var h in me.XueHurt) hurt += h;   // 痛：经脉伤 + 皮肉伤（切口、挫伤、失血；原先只算经脉 → 挨刀的人兽不觉得，照旧吃草）
            void St(string prop, object v) => into.Add(Self(t, mx, my, me, new Change { Of = Subject.Body, Id = me.Id, Prop = prop, To = v }, me.Id));
            St("XueHurt", hurt); St("Reserve", me.Reserve); St("Deficit", me.Deficit);
            if (me.Shenshi > 0) St("Qi", me.Qi);
            if (me.Tug.by != 0 && me.Tug.at > me.TugFelt) { St("Tug", me.Tug.by); me.TugFelt = me.Tug.at; }   // 手里的东西被人拉
            if (sc.Carried.TryGetValue(me.Id, out var carried))
                foreach (var th in carried)
                        into.Add(Self(t, mx, my, me, new Change { Of = Subject.Thing, Id = th.Id, Prop = "Holder", To = me.Id }, me.Id, Matter.Looks(th)));
            if (me.Asleep && hurt >= Organs.PainFloor) me.Asleep = false;   // 痛醒
        }
        // ---------- 看地（4a）：近处大格的可吃草木（摘得下的种子 / 果 / 块根）与地表水 ----------
        public const int LandR = 5;              // 看几格内的地（大格）
        public const float RipeSeen = 0.2f;      // 一格摘得下这么多干重 kg 才看得出「有吃的」
        public const float PatchSize = 2;        // 一丛草木 / 一片水看起来的大小（m）
        public static readonly int FleshLooks = (int)Comp.Protein;   // 皮肉主成分
        static readonly int[] Game = { Xianxia.Life.Species.Rabbit, Xianxia.Life.Species.Fish };
        static void SeeLand(Scene sc, Body me, float eye, float mx, float my, List<Percept> into)
        {
            var w = sc.W; var L = w.Biota; int cx = (int)me.X, cy = (int)me.Y; float cm = WorldField.CellMeters;
            for (int y = cy - LandR; y <= cy + LandR; y++)
                for (int x = cx - LandR; x <= cx + LandR; x++)
                {
                    if (!WorldField.InMap(x, y)) continue;
                    int i = WorldField.Idx(x, y); bool here = x == cx && y == cy;
                    float px = (x + 0.5f) * cm, py = (y + 0.5f) * cm, d = Math.Max(cm / 2, Dist(mx, my, px, py));
                    float c = eye * sc.LightAt(px, py, here ? 0 : d / (eye * PatchSize)) * PatchSize / d; if (c < 1 && !here) continue;
                    c = Math.Max(c, 1); var g = Organs.GradeOf(c);
                    if (w.Water != null && (w.Water.Surf[i] >= BodyRules.RiverM3 || here))   // 统一身体：一切身体都要喝，都看得见水（原兽在下面 continue 掉，看不见水）。脚下这格有没有水总看得出（记得的水干了，走到跟前就知道）
                        into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = px, Y = py, Clarity = c, Grade = g, What = new Change { Of = Subject.Cell, Id = i, Prop = "Water", To = w.Water.Surf[i] >= BodyRules.RiverM3 } });
                    if (me.Species >= 0)
                    {   // 兽看地：自己认得的草木（食谱里的）在这格有多少啃得着的（一眼看得出一片青草、灌丛；同 Ripe 的看法）
                        if (L == null) continue; float fo = 0; foreach (int p in Xianxia.Life.Species.All[me.Species].Eats) if (Xianxia.Life.Species.All[p].Plant) fo += L.Avail(p, i);
                        if (fo >= RipeSeen || here) into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = px, Y = py, Clarity = c, Grade = g, What = new Change { Of = Subject.Cell, Id = i, Prop = "Forage", To = fo } });
                        continue;
                    }
                    float ripe = L != null ? L.Ripe(i) : 0;
                    if (ripe >= RipeSeen || here)
                        into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = px, Y = py, Clarity = c, Grade = g, What = new Change { Of = Subject.Cell, Id = i, Prop = "Ripe", To = ripe >= RipeSeen ? ripe : 0f }, Looks = ripe >= RipeSeen ? (int)Comp.Sugar : -1 });
                    if (L != null)   // 兔、鱼（按格记量的小生物）：看得出这格有几只（至少一只成体才看得出；脚下的总知道）
                        foreach (int gs in Game)
                        {
                            bool can = Xianxia.Life.Species.All[gs].Aquatic ? L.Wet(i) : L.Land(i); if (!can) continue;
                            float n = Xianxia.Act.Work.Count(L, gs, i);
                            if (n >= 1 || here) into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = px, Y = py, Clarity = c, Grade = g, What = new Change { Of = Subject.Cell, Id = i, Prop = gs == Xianxia.Life.Species.Fish ? "Fish" : "Rabbit", To = n >= 1 ? n : 0f } });
                        }
                }
        }
        static bool Mine(Signal s, Body me)
        {
            if (me.Id == 0) return false;
            if (s.Src == me.Id) return s.What != null || s.Qi > 0 && me.Shenshi > 0;
            var c = s.What; if (c == null) return false;
            if (c.Of == Subject.Body) return c.Id == me.Id;
            return c.Of == Subject.Thing && c.Prop == "Holder" && (c.From is int a && a == me.Id || c.To is int b && b == me.Id);
        }
        static Percept Self(long tick, float mx, float my, Body me, Change c, int who, int looks = -1)
            => new Percept { Tick = tick, By = Channel.Self, X = mx, Y = my, Level = Organs.SelfClarity, Clarity = Organs.SelfClarity, Grade = Grade.Who, Who = who, What = c, Looks = looks };

        // 一群感知者在同一时刻各自感知（并行；每人只改自己的醒睡）
        public static List<Percept>[] All(Scene sc, IList<Body> who)
        {
            var r = new List<Percept>[who.Count];
            Par.For(0, who.Count, i => r[i] = Of(sc, who[i]));
            return r;
        }

        static Percept FromSignal(Signal s, Channel by, float level, float c, long tick, bool sound)
        {
            var g = Organs.GradeOf(c);
            var p = new Percept { Tick = tick, By = by, X = s.X, Y = s.Y, Level = level, Clarity = c, Grade = g, What = State(s.What, g) };
            if (s.Src != 0 && g >= Grade.Kind) p.Kind = s.SrcKind;
            if (s.Src != 0 && g >= Grade.Who) p.Who = s.Src;
            if (sound && g >= Grade.Kind) { p.Said = s.Said; p.SaidId = s.Id; p.SaidTick = s.Tick; }
            return p;
        }
        static Change State(Change ch, Grade g) => ch == null || g < Grade.Kind ? null : g >= Grade.Who ? ch : ch.Blur();

        static void SeeTraces(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
        {
            long since = sc.TraceSince != null ? sc.TraceSince(me) : 0;
            if (sc.S.Traces.Count == 0) return;
            float r = sc.SeeRange(mx, my, eye * Traces.MaxSize);
            var paths = new Dictionary<int, PathInfo>();
            float cmM = WorldField.CellMeters, lightMax = r / Traces.MaxSize;   // 眼力 × 我这里够得着的最亮（同 r 的界）
            bool Hidden(int big)
            {   // 这格最显眼的痕迹在格里离我最近的一点也看不见：整格跳过（与逐条看结果相同，只为省算）
                if (!sc.S.TraceMax.TryGetValue(big, out var sz)) return true;
                float x0 = big % WorldField.GW * cmM, y0 = big / WorldField.GW * cmM;
                float dx = Math.Max(0, Math.Max(x0 - mx, mx - x0 - cmM)), dy = Math.Max(0, Math.Max(y0 - my, my - y0 - cmM));
                return lightMax * sz / Math.Max(0.5f, MathF.Sqrt(dx * dx + dy * dy)) < 1;
            }
            if (sc.S.Traces.Count < (2 * r / WorldField.CellMeters + 1) * (2 * r / WorldField.CellMeters + 1))
            {   // 痕迹稀：直接过一遍有痕迹的大格
                foreach (var kv in sc.S.Traces)
                {
                    float cx = (kv.Key % WorldField.GW + 0.5f) * WorldField.CellMeters, cy = (kv.Key / WorldField.GW + 0.5f) * WorldField.CellMeters;
                    if (Math.Abs(cx - mx) > r + 10 || Math.Abs(cy - my) > r + 10 || Hidden(kv.Key)) continue;
                    SeeTraceList(sc, eye, mx, my, mz, kv.Value, into, since, paths);
                }
                return;
            }
            int bx0 = Math.Max(0, (int)((mx - r) / WorldField.CellMeters)), bx1 = Math.Min(WorldField.GW - 1, (int)((mx + r) / WorldField.CellMeters));
            int by0 = Math.Max(0, (int)((my - r) / WorldField.CellMeters)), by1 = Math.Min(WorldField.GH - 1, (int)((my + r) / WorldField.CellMeters));
            for (int by = by0; by <= by1; by++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    int bi = WorldField.Idx(bx, by); if (Hidden(bi)) continue;
                    if (sc.S.Traces.TryGetValue(bi, out var l)) SeeTraceList(sc, eye, mx, my, mz, l, into, since, paths);
                }
        }
        static void SeeTraceList(Scene sc, float eye, float mx, float my, float mz, List<Trace> l, List<Percept> into, long since, Dictionary<int, PathInfo> paths)
        {
                    foreach (var t in l)
                    {
                        if (t.Seq <= since) continue;   // 上回已看过（主循环按人给）
                        float tx = t.Fx + 0.5f, ty = t.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, tx, ty));
                        float vis = t.Size * Math.Min(1, t.Depth / TraceDepthSeen);
                        float c = eye * sc.LightAt(tx, ty, d / Math.Max(1e-9f, eye * vis)) * vis / d; if (c < 1) continue;
                        int key = t.Fy * Shape.FW + t.Fx;   // 同一细格的痕迹视线相同：一次看只算一回
                        if (!paths.TryGetValue(key, out var p)) paths[key] = p = sc.Path(mx, my, mz, tx, ty, sc.Ground(tx, ty) + 0.05f);
                        if (p.Ground || p.Walls > 0) continue;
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
