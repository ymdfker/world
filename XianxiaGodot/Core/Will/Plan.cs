// 方案与倒推：目标是一个状态（与做法前提同写法："持:Sugar"、"Burning=True"）；从记忆找能带来它的地点、做法、持有人
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using A = Xianxia.Act.Act;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public readonly struct Goal
    {
        public readonly string Want;
        public Goal(string want) { Want = want; }
        public static readonly Goal Eat = new Goal("吃");      // 任一可消化成分进肚
        public bool Food => Want == "吃";
    }

    public sealed class Plan
    {
        public readonly List<A> Acts = new List<A>();
        public double Sec; public float Joules;     // 预测耗时、做功
        public float P = 1;                        // 成功把握
        public Lot Get;                            // 成了到手的（可消化 kg、能放多久）
        public float Gain;                         // 已算好的得失（换、守、说……；死亡当量）
        public float KinGain;                      // 血亲得的（已乘亲缘）
        public float Arm = 1;                      // 我出手的力倍数（拿了家伙）
        public Thing Thing; public int Other;      // 牵涉的东西、人
        public bool Kill;                          // 对他出手要命（猎）
        public int Depth; public float Score, Threat;
        public Fact From;                          // 依据的记忆（亲见 / 听说）
        public object Note;                        // 说出的话（提议等）
        public bool Keep;                          // 接着做手上的
        public Recipe Recipe;                      // 照哪条做法做（做完回看成没成）
        public float Fed;                          // 喂给 Other 的可消化 kg
        public A Add(A a) { Acts.Add(a); Sec += a.Sec; return a; }
        // 方案做完我在哪（大格）
        public (float x, float y) End(B b) { for (int i = Acts.Count - 1; i >= 0; i--) if (Acts[i].Verb == Verb.Walk) return (Acts[i].X, Acts[i].Y); return (b.X, b.Y); }
    }

    public static class Chain
    {
        // 列方案：先地上的、再持有人、再做法；按「近 × 把握」截到 cands
        public static List<Plan> Plans(Will w, Goal g, int depth, int cands, long tick)
        {
            var all = new List<Plan>(); List<(Thing t, Fact f, int holder, float p, Lot lot)> held = null;
            var m = w.M;
            foreach (var f in m.With("Looks"))
            {
                if (!(f.Value is int c)) continue;
                float p = Math.Min(1, m.Cur(f, tick)) * m.Belief(f);
                if (p <= 0) continue;
                if (f.Of == Subject.Thing)
                {
                    if (!Want(w, g, (Comp)c)) continue;
                    var t = w.Find(f.Id);
                    int holder = w.HoldsId(f.Id) ? w.B.Id : m.Get(Subject.Thing, f.Id, "Holder")?.Value is int hv ? hv : 0;
                    if (holder == w.B.Id) continue;                                    // 已在身上
                    var lot = w.LotOf(f.Id, c);
                    if (holder == 0) all.Add(Take(w, t, f, p, lot, g));
                    else if (w.Body(holder) != null) (held ??= new List<(Thing, Fact, int, float, Lot)>()).Add((t, f, holder, p, lot));

                }
                else if (f.Of == Subject.Body && g.Food && f.Id != w.B.Id && w.Edible((Comp)c) > 0)
                { var h = Hunt(w, f, p, (Comp)c); if (h != null) all.Add(h); }
            }
            if (held != null)
            {   // 别人身上的：先按「把握 × 量」挑前 HeldCands 件再细算（拉、提议、许诺）
                held.Sort((a, b) => (b.p * b.lot.Kg).CompareTo(a.p * a.lot.Kg));
                for (int i = 0; i < held.Count && i < HeldCands; i++)
                {
                    var (t, f, holder, p, lot) = held[i];
                    var pl = Pull(w, t, f, holder, p, lot, g); if (pl != null) all.Add(pl);
                    if (w.P.Speaks) { var o = Speech.OfferPlan(w, t, f, holder, p, lot); if (o != null) { all.Add(o); all.Add(Speech.Sworn(w, o)); } }
                }
            }
            if (g.Food && w.B.Species >= 0 && w.World?.Biota != null) Graze(w, all);
            if (depth > 0)
                foreach (var r in m.Recipes)
                {
                    bool food = g.Food && w.FoodOutcome(r.Outcome);
                    if (r.Outcome != g.Want && !food) continue;
                    var sub = new List<Plan>();
                    foreach (var kv in r.Conds)
                        if (kv.Key.StartsWith("持:") && !w.Holds(kv.Key)) { var s = Plans(w, new Goal(kv.Key), depth - 1, 2, tick); if (s.Count > 0) sub.Add(s[0]); }
                    var mk = Make(w, r, sub, depth, tick);
                    if (food)
                    {
                        var c = Enum.Parse<Comp>(r.Outcome.Substring(2)); float keep = w.KeepOfRecipe(r, c);
                        if (r.Reuse) { if (!Redo(w, mk, c, keep)) continue; }   // 把手上一件变成另一态
                        else mk.Get = new Lot { Kg = (r.Got > 0 ? r.Got : 1) * w.Edible(c), Keep = keep, Pro = w.B.Species < 0 ? (r.Got > 0 ? r.GotPro : c == Comp.Protein ? 1 : 0) : 0 };   // 记得的到手里蛋白多少
                    }
                    all.Add(mk);
                }
            all.Sort((a, b) => Near(b).CompareTo(Near(a)));
            if (all.Count > cands) all.RemoveRange(cands, all.Count - cands);
            return all;
        }
        // 动物：够得着范围里自己吃的小生物（闻得见、看得见，同本体感的范围），原地吃；到手量按同一饱和式估
        static void Graze(Will w, List<Plan> all)
        {
            var sp = Xianxia.Life.Species.All[w.B.Species]; var L = w.World.Biota; int cx = (int)w.B.X, cy = (int)w.B.Y;
            foreach (int prey in sp.Eats)
            {
                float D = 0;
                for (int y = cy - sp.Range; y <= cy + sp.Range; y++)
                    for (int x = cx - sp.Range; x <= cx + sp.Range; x++)
                        if (WorldField.InMap(x, y)) D += L.Avail(prey, WorldField.Idx(x, y));
                if (D <= 0) continue;
                var ps = Xianxia.Life.Species.All[prey];
                float kg = Math.Min(sp.Attack * w.B.Mass * D / (1 + sp.Handle * D), Xianxia.Body.BodyRules.GutRoom(w.B));
                float dig = ps.Fiber * w.Edible(Comp.Fiber) + ps.Sugar * w.Edible(Comp.Sugar) + ps.Fat * w.Edible(Comp.Fat) + ps.Protein * w.Edible(Comp.Protein);
                if (kg * dig <= 0) continue;
                var pl = new Plan { Get = new Lot { Kg = kg * dig, Keep = 1 } };
                pl.Add(new A { Verb = Verb.Eat, Prey = prey, Sec = 600 }); all.Add(pl);
            }
        }
        public const int HeldCands = 3;   // 别人身上的，细算前几件（拉、提议各要替他算一遍）
        // 变态的做法：手上放得最短的一件同成分东西换成能放 keep 的同量一件；值 = 换前换后之差
        static bool Redo(Will w, Plan mk, Comp c, float keep)
        {
            Thing best = null; float bk = float.MaxValue;
            foreach (var t in w.Held()) if (Matter.Looks(t) == (int)c && t.Mass > 1e-4f) { float k = w.KeepOf(t); if (k < bk) { bk = k; best = t; } }
            if (best == null || bk >= keep) return false;
            var l = w.LotOf(best); var after = w.Stock.FindAll(x => x.Id != best.Id); after.Add(new Lot { Kg = l.Kg, Keep = keep, Pro = l.Pro });
            mk.Gain = mk.P * w.Gain(w.V0, w.Stock, after, keep); mk.Thing = best;
            return true;
        }
        static float Near(Plan p) => p.P / (1 + (float)p.Sec / 3600);
        static bool Want(Will w, Goal g, Comp c) => g.Food ? w.Edible(c) > 0 : g.Want == "持:" + c;

        // 走到 (mx, my) 米处（够得着就不走）
        static void WalkTo(Will w, Plan p, float mx, float my)
        {
            float d = Will.Dist(w.Mx, w.My, mx, my);
            if (d <= 1) return;
            p.Add(Verbs.Walk(w.B, mx / WorldField.CellMeters, my / WorldField.CellMeters));
            p.Joules += Verbs.WalkJ * w.B.Mass * d;
        }
        static double EatSec(Thing t) { if (t == null || t.Mass <= 0) return 600; float d = t.Dry / t.Mass; return t.Mass * (Verbs.SwallowSecPerKg * (1 - d) + Verbs.ChewSecPerKgDry * d); }
        static void TakeEat(Will w, Plan p, Thing t, Goal g)
        {
            if (g.Food && w.B.Species < 0) p.Add(new A { Verb = Verb.Eat, Target = t, Sec = EatSec(t) });
        }

        // 地上的：走去、拿、（食物）吃
        static Plan Take(Will w, Thing t, Fact f, float p, Lot lot, Goal g)
        {
            var pl = new Plan { Thing = t, P = p, From = f, Get = lot };
            WalkTo(w, pl, f.X, f.Y);
            pl.Add(new A { Verb = Verb.Take, Target = t, Sec = Verbs.HandSec });
            pl.Joules += (t?.Mass ?? 1) * Verbs.G * Verbs.Lift;
            TakeEat(w, pl, t, g);
            return pl;
        }
        // 别人身上的：走近、拉；把握 = 拉力对握力的胜率
        static Plan Pull(Will w, Thing t, Fact f, int holder, float p, Lot lot, Goal g)
        {
            var o = w.Body(holder); if (o == null) return null;
            var (hx, hy) = w.PosOf(holder) ?? (f.X, f.Y);
            var pl = new Plan { Thing = t, Other = holder, From = f, Get = lot };
            WalkTo(w, pl, hx, hy);
            float mine = Stamina.Fmax(w.B), his = Others.Seen(w, holder).F;
            pl.Add(new A { Verb = Verb.Force, Push = Push.Pull(mine), Other = o, Target = t, Sec = 1 });
            pl.Joules += mine * Stamina.VIso;
            pl.P = p * Others.Win(mine, Stamina.GripK * his * 0.7f);
            TakeEat(w, pl, t, g);
            return pl;
        }
        // 活物：走近、打；把握 = 胜率 × 追得上（离得越远越难）
        static Plan Hunt(Will w, Fact f, float p, Comp c)
        {
            var o = w.Body(f.Id); if (o == null) return null;
            var (hx, hy) = w.PosOf(f.Id) ?? (f.X, f.Y);
            float d = Will.Dist(w.Mx, w.My, hx, hy);
            var his = Others.Seen(w, f.Id); float mine = Stamina.Fmax(w.B);
            var pl = new Plan { Other = f.Id, From = f, Kill = true };
            WalkTo(w, pl, hx, hy);
            pl.Add(new A { Verb = Verb.Force, Push = Push.Strike(mine), Other = o, Sec = 1 });
            pl.Joules += mine * Work.Swing;
            pl.P = p * Others.Win(mine, his.F) * 10 / (10 + d);
            pl.Get = new Lot { Kg = Others.MassOf(w, f.Id) * 0.5f * w.Edible(c), Keep = 1, Id = 0 };
            return pl;
        }
        // 做法：子方案依次接上，再照做法用力；把握 = 子方案之积 × 成数 × 记得多牢
        static Plan Make(Will w, Recipe r, List<Plan> sub, int depth, long tick)
        {
            var pl = new Plan { Depth = depth };
            float p = 1; Thing tool = null;
            foreach (var s in sub) { foreach (var a in s.Acts) if (a.Verb != Verb.Eat) pl.Add(a); pl.Joules += s.Joules; p *= s.P; tool ??= s.Thing; }
            var push = Push.Parse(r.Act.StartsWith("Push=") ? r.Act.Substring(5) : r.Act);
            if (tool == null) foreach (var t in w.Held()) { tool = t; break; }
            pl.Add(new A { Verb = Verb.Force, Push = push, Target = tool, Sec = Math.Max(1, push.Sec) });
            pl.Joules += push.N * Math.Max(push.V, Stamina.VIso) * push.Sec;
            pl.P = p * (r.Hits + 1f) / (r.Tries + 2f) * Math.Min(1, r.Strength / 10);
            pl.Thing = tool; pl.Recipe = r;
            return pl;
        }
    }
}
