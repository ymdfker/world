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
        public float Dose;                         // 猎：一下占他致死量多少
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
            foreach (var f in w.LooksFor(g))   // 要「持:某成分」时只看那一种样子的（同下面 Want 的筛法，先按样子分好）
            {
                if (!(f.Value is int c)) continue;
                float p = Math.Min(1, m.Cur(f, tick)) * m.Belief(f);
                if (p <= 0) continue;
                if (f.Of == Subject.Thing)
                {
                    if (!Want(w, g, (Comp)c)) continue;
                    var t = w.Find(f.Id);
                    int holder = w.HoldsId(f.Id) ? w.B.Id : m.Get(Subject.Thing, f.Id, "Holder")?.Value is int hv ? hv : 0;
                    if (holder == w.B.Id || t != null && t.Worn && t.Holder == w.B.Id) continue;   // 已在身上（穿着的衣也是）
                    var lot = w.LotOf(f.Id, c);
                    if (holder == 0) all.Add(Take(w, t, f, p, lot, g));
                    else if (w.Body(holder) != null) (held ??= new List<(Thing, Fact, int, float, Lot)>()).Add((t, f, holder, p, lot));

                }
                else if (f.Of == Subject.Cell && g.Food && w.B.Species < 0 && w.Edible((Comp)c) > 0)
                { var pk = Pick(w, f, p); if (pk != null) all.Add(pk); }
                else if (f.Of == Subject.Body && g.Food && f.Id != w.B.Id && (w.B.Species < 0 || Array.IndexOf(Xianxia.Life.Species.All[w.B.Species].Eats, w.KindOf(f.Id)) >= 0) && w.Edible((Comp)c) > 0)   // 兽只猎食谱里那几种（牙、肠胃认的）；鹿不吃鹿
                {   // 走近打 / 跑近打 / 隔着扔：同一个活物几种打法，各按物理算把握、耗时、做功，打分去挑
                    var h = Hunt(w, f, p, (Comp)c, 0); if (h != null) all.Add(h);
                    var hr = Hunt(w, f, p, (Comp)c, Verbs.VMax(w.B)); if (hr != null && hr.Acts.Exists(a => a.Verb == Verb.Walk)) all.Add(hr);
                    var ht = Hurl(w, f, p, (Comp)c); if (ht != null) all.Add(ht);
                }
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
            if (g.Food && w.B.Species >= 0 && w.World?.Biota != null) { Graze(w, all); Forage(w, all, tick); }
            if (g.Food && w.B.Species < 0) { Far(w, all, tick); Catches(w, all, tick); }
            if (depth > 0)
                foreach (var r in m.Recipes)
                {
                    if (r.Aimed) continue;   // 对着活物、草木用力的做法（打猎、采集）：由 Hunt / Hurl / Catches / Pick 照物理排，不是把手上那件变了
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
                    else mk.Gain = mk.P * w.StateGain(r.Outcome, mk.Thing);
                    all.Add(mk);
                }
            if (g.Food) all.Sort((a, b) => NearKg(b).CompareTo(NearKg(a)));   // 找吃的：先算「近 × 把握 × 到手多少」大的（一滴血不该挤掉一片能摘的地）
            else all.Sort((a, b) => Near(b).CompareTo(Near(a)));
            if (all.Count > cands)
            {   // 截到 cands：各类来源（地上拿、摘、打、夺/提议、做法、啃）轮流各取最好的，免得一类挤掉别类（算力分配，不是取舍）
                var by = new Dictionary<int, Queue<Plan>>(); var order = new List<int>();
                foreach (var p in all) { int k = Kind(p); if (!by.TryGetValue(k, out var q)) { by[k] = q = new Queue<Plan>(); order.Add(k); } q.Enqueue(p); }
                var pick = new List<Plan>(cands);
                while (pick.Count < cands) foreach (int k in order) if (pick.Count < cands && by[k].Count > 0) pick.Add(by[k].Dequeue());
                all.Clear(); all.AddRange(pick);
            }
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
                float kg = Math.Min(sp.Attack * Xianxia.Body.BodyRules.IntakeMass(w.B) * D / (1 + sp.Handle * D), Xianxia.Body.BodyRules.GutRoom(w.B));
                float dig = ps.Fiber * w.Edible(Comp.Fiber) + ps.Sugar * w.Edible(Comp.Sugar) + ps.Fat * w.Edible(Comp.Fat) + ps.Protein * w.Edible(Comp.Protein);
                if (kg * dig <= 0) continue;
                var pl = new Plan { Get = new Lot { Kg = kg * dig, Keep = 1 } };
                pl.Add(new A { Verb = Verb.Eat, Prey = prey, Sec = 600 }); all.Add(pl);
            }
        }
        // 兽：走到记得草木多的那片去啃（够得着的范围里记得的量合起来，按同一饱和式估到手）；只看最多的几片
        public const int ForageCands = 3;
        static void Forage(Will w, List<Plan> all, long tick)
        {
            var sp = Xianxia.Life.Species.All[w.B.Species]; float cm = WorldField.CellMeters;
            var fs = new List<(Fact f, float v)>();
            foreach (var f in w.M.With("Forage")) if (f.Of == Subject.Cell && f.Value is float v && v > 0) fs.Add((f, v * Math.Min(1, w.M.Cur(f, tick)) * w.M.Belief(f)));
            if (fs.Count == 0) return;
            // 各片「够得着范围里记得的量」：记得的格摊到一张小网格上做二维前缀和，每片 O(1)（原两两相加 O(n²)）
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (var (f, _) in fs) { int fx = f.Id % WorldField.GW, fy = f.Id / WorldField.GW; x0 = Math.Min(x0, fx); y0 = Math.Min(y0, fy); x1 = Math.Max(x1, fx); y1 = Math.Max(y1, fy); }
            int gw = x1 - x0 + 1, gh = y1 - y0 + 1; var S = new double[(gw + 1) * (gh + 1)];
            foreach (var (f, v) in fs) S[(f.Id / WorldField.GW - y0 + 1) * (gw + 1) + f.Id % WorldField.GW - x0 + 1] += v;
            for (int y = 1; y <= gh; y++) for (int x = 1; x <= gw; x++) S[y * (gw + 1) + x] += S[(y - 1) * (gw + 1) + x] + S[y * (gw + 1) + x - 1] - S[(y - 1) * (gw + 1) + x - 1];
            double Box(int ax, int ay, int bx, int by) { ax = Math.Max(ax, 0); ay = Math.Max(ay, 0); bx = Math.Min(bx, gw - 1); by = Math.Min(by, gh - 1); return S[(by + 1) * (gw + 1) + bx + 1] - S[ay * (gw + 1) + bx + 1] - S[(by + 1) * (gw + 1) + ax] + S[ay * (gw + 1) + ax]; }
            var best = new List<(Fact f, float D)>();
            foreach (var (f, _) in fs)
            {
                int fx = f.Id % WorldField.GW - x0, fy = f.Id / WorldField.GW - y0;
                best.Add((f, (float)Box(fx - sp.Range, fy - sp.Range, fx + sp.Range, fy + sp.Range)));
            }
            best.Sort((a, b) => b.D != a.D ? b.D.CompareTo(a.D) : a.f.Id.CompareTo(b.f.Id));
            float dig = 0, n = 0; foreach (int p in sp.Eats) { var ps = Xianxia.Life.Species.All[p]; if (!ps.Plant) continue; dig += ps.Fiber * w.Edible(Comp.Fiber) + ps.Sugar * w.Edible(Comp.Sugar) + ps.Fat * w.Edible(Comp.Fat) + ps.Protein * w.Edible(Comp.Protein); n++; }
            if (n == 0) return; dig /= n;
            for (int k = 0; k < best.Count && k < ForageCands; k++)
            {
                var (f, D) = best[k];
                float kg = Math.Min(sp.Attack * Xianxia.Body.BodyRules.IntakeMass(w.B) * D / (1 + sp.Handle * D), Xianxia.Body.BodyRules.GutRoom(w.B));
                if (kg * dig <= 0) continue;
                var pl = new Plan { From = f, P = 1, Get = new Lot { Kg = kg * dig, Keep = 1 } };
                WalkTo(w, pl, (f.Id % WorldField.GW + 0.5f) * cm, (f.Id / WorldField.GW + 0.5f) * cm);
                pl.Add(new A { Verb = Verb.Eat, Prey = -1, Sec = 600 }); all.Add(pl);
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
        static int Kind(Plan p)
        {
            if (p.From != null && p.From.Of == Subject.Patch) return 7;
            if (p.Recipe != null) return 4; if (p.Kill) return 2; if (p.Other != 0) return 3;
            foreach (var a in p.Acts) { if (a.Verb == Verb.Catch) return 8; if (a.Verb == Verb.Take) return 0; if (a.Verb == Verb.Force && a.Push.Mode == Mode.Pull) return 1; if (a.Verb == Verb.Eat) return 5; }
            return 6;
        }
        static float NearKg(Plan p) => Near(p) * Math.Max(p.Get.Kg, p.Recipe != null ? 0.5f : 0);
        static bool Want(Will w, Goal g, Comp c) => g.Food ? w.Edible(c) > 0 : g.Want == "持:" + c;

        // 走到 (mx, my) 米处（够得着就不走）
        static void WalkTo(Will w, Plan p, float mx, float my, float v = 0)
        {
            float d = Will.Dist(w.Mx, w.My, mx, my);
            if (d <= 1) return;
            float load = 0; foreach (var t in w.Held()) load += t.Mass;   // 背着身上的走
            float cap = Matter.CarryPerStrength * Stamina.Fmax(w.B) / Stamina.F0;
            if (load > cap)
            {   // 背不动：先放下（每 kg 能吃的最少的先放；穿着的不放），放到背得动为止；放下的还在地上、记得在哪
                var hs = new List<Thing>(); foreach (var t in w.Held()) if (!t.Worn) hs.Add(t);
                hs.Sort((a, b) => (a.Digestible / Math.Max(1e-4f, a.Mass)).CompareTo(b.Digestible / Math.Max(1e-4f, b.Mass)));
                foreach (var t in hs) { if (load <= cap) break; p.Add(new A { Verb = Verb.Put, Target = t, Sec = Verbs.HandSec }); load -= t.Mass; }
                // 穿着的也是身上的分量：还背不动就脱下放下（重的先）。原先穿着的从不放 → 孩子裹着 13.7 kg 的东西，22 m 外的水走不到，渴死
                if (load > cap)
                {
                    var worn = new List<Thing>(); foreach (var t in w.Held()) if (t.Worn) worn.Add(t);
                    worn.Sort((a, b) => b.Mass.CompareTo(a.Mass));
                    foreach (var t in worn) { if (load <= cap) break; p.Add(new A { Verb = Verb.Doff, Target = t, Sec = Verbs.HandSec }); p.Add(new A { Verb = Verb.Put, Target = t, Sec = Verbs.HandSec }); load -= t.Mass; }
                }
            }
            var wa = p.Add(new A { Verb = Verb.Walk, X = mx / WorldField.CellMeters, Y = my / WorldField.CellMeters, V = v, Sec = Verbs.WalkSecFor(w.B, load, mx / WorldField.CellMeters, my / WorldField.CellMeters, v) });
            p.Joules += Verbs.CostJ(w.B, wa.Sec > 0 ? (float)(d / wa.Sec) : 0) * w.B.Mass * d;
        }
        static double EatSec(Thing t, float room, float meal)
        {
            if (t == null || t.Mass <= 0) return 600; float d = t.Dry / t.Mass; float kg = Math.Min(meal, d > 0 ? Math.Min(t.Mass, room / d) : t.Mass);   // 一顿至多一胃
            return kg * (Verbs.SwallowSecPerKg * (1 - d) + Verbs.ChewSecPerKgDry * d);
        }
        static double EatSec(Thing t) { if (t == null || t.Mass <= 0) return 600; float d = t.Dry / t.Mass; return t.Mass * (Verbs.SwallowSecPerKg * (1 - d) + Verbs.ChewSecPerKgDry * d); }
        static void TakeEat(Will w, Plan p, Thing t, Goal g)
        {
            if (g.Food && w.B.Species < 0) p.Add(new A { Verb = Verb.Eat, Target = t, Sec = EatSec(t, Xianxia.Body.BodyRules.GutRoom(w.B), Xianxia.Body.BodyRules.MealKg(w.B)) });   // 吃一顿（一胃），余下的带着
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
            bool worn = t != null && t.Worn;   // 穿着的：要连着赢 StripSec 秒（Work.Pull）
            float sec = worn ? Work.StripSec : 1;
            pl.Add(new A { Verb = Verb.Force, Push = Push.Pull(mine, sec), Other = o, Target = t, Sec = sec });
            pl.Joules += mine * Stamina.VIso * sec;
            pl.P = p * MathF.Pow(Others.Win(mine, Stamina.GripK * his * 0.7f), sec);
            TakeEat(w, pl, t, g);
            return pl;
        }
        // 活物：走近、拿身上最趁手的家伙打到他死。要打几下按打的物理（Work.Dose：石片划口流血、钝石挫伤，占致死量多少）；
        //   他挨了一下会怎样：替他算「走开 / 让 / 还手」（Others.Flee），走开了就只剩已经打上的那几下（够致死的血流在路上，他照样死）。
        //   原先：不拿家伙（身上有石片也空手打）；把握 = 比力气（那是扭打，不是打死）；一下就算到手
        public const int HuntMaxBlows = 60;    // 一个方案至多排一分钟的挥击（每下一件 1 s；没打死做完会重想再接着打——算力上的切分，不是规则）
        static Plan Hunt(Will w, Fact f, float p, Comp c, float v)
        {
            var o = w.Body(f.Id); if (o == null) return null;
            var (hx, hy) = w.PosOf(f.Id) ?? (f.X, f.Y);
            float d = Will.Dist(w.Mx, w.My, hx, hy);
            var his = Others.Seen(w, f.Id); float mine = Stamina.Fmax(w.B), mass = Others.MassOf(w, f.Id);
            Thing tool = null; float dose = Work.Dose(mine, Stamina.Aim(w.B, 0), null, mass);
            foreach (var t in w.Held()) { if (t.Worn) continue; float dt = Work.Dose(mine, Stamina.Aim(w.B, 0), t, mass); if (dt > dose) { dose = dt; tool = t; } }
            int blows = (int)Math.Min(HuntMaxBlows, Math.Ceiling(1 / Math.Max(1e-6f, dose)));
            var pl = new Plan { Other = f.Id, From = f, Kill = true, Thing = tool, Dose = dose };
            WalkTo(w, pl, hx, hy, v);
            for (int k = 0; k < blows; k++) pl.Add(new A { Verb = Verb.Force, Push = Push.Strike(mine), Other = o, Tool = tool, Sec = 1 });
            pl.Joules += mine * Work.Swing * blows;
            float flee = Others.Flee(w, f.Id, 1, dose);   // 挨了第一下就走开的概率
            float stay = (1 - flee) * Others.Win(mine, his.F) * Math.Min(1, blows * dose);   // 不走：站着跟我斗，这一阵打得够
            pl.P = p * (flee * Math.Min(1, dose) + stay) * 10 / (10 + d);
            pl.Get = new Lot { Kg = mass * 0.5f * w.Edible(c), Keep = 1, Id = 0 };
            return pl;
        }
        // 隔着扔（4a）：手上挑一件扔中占他致死量最多的（Work.ThrowDose × 中的概率）；离得远就先走到「一半能中」的距离（Work.HitP = ½ 处，由散布与他的身量定），
        //   扔一下。把握 = 中 × 一下够不够要命（够不着致死量的那一下他带着伤走开）。扔出去的东西落在地上，过后看见了再捡
        static Plan Hurl(Will w, Fact f, float p, Comp c)
        {
            var o = w.Body(f.Id); if (o == null) return null;
            var (hx, hy) = w.PosOf(f.Id) ?? (f.X, f.Y);
            float d = Will.Dist(w.Mx, w.My, hx, hy), mass = Others.MassOf(w, f.Id), r = Work.BodyR(mass), aim = Stamina.Aim(w.B, 0);
            float d50 = r / MathF.Sqrt(2 * MathF.Log(2)) * aim / Work.AimRad;   // HitP(d50) = ½
            Thing best = null; float bv = 0, bd = 0, dt = 0;
            foreach (var t in w.Held())
            {
                if (t.Worn || t.Mass <= 0) continue;
                float at = Math.Min(d, Math.Min(d50, Work.Range(Work.ReleaseV(w.B, t.Mass))));
                float dose = Work.ThrowDose(w.B, t, mass), val = Work.HitP(at, r, aim) * Math.Min(1, dose);
                if (val > bv) { bv = val; best = t; bd = dose; dt = at; }
            }
            if (best == null) return null;
            var pl = new Plan { Other = f.Id, From = f, Kill = true, Thing = best };
            if (d > dt) WalkTo(w, pl, hx + (w.Mx - hx) * dt / d, hy + (w.My - hy) * dt / d);
            pl.Add(new A { Verb = Verb.Throw, Target = best, Other = o, Push = new Push { Mode = Mode.Throw, N = Stamina.Fmax(w.B), Sec = 1 }, Sec = Work.ThrowSec });
            pl.Joules += Work.ArmJ(w.B);
            pl.Dose = Work.HitP(dt, r, aim) * bd;
            pl.P = p * Math.Min(1, pl.Dose);
            pl.Get = new Lot { Kg = mass * 0.5f * w.Edible(c), Keep = 1, Id = 0 };
            return pl;
        }
        // 捉小生物（4a）：记得哪几格看见过兔、鱼（Prop "Rabbit"/"Fish" = 几只），走去那格找一阵（Work.Catch）；
        //   把握 = 记得多牢 × 一阵里至少捉到一只（泊松，速率 Work.CatchRate）；耗时按捉到即停的期望。只细算「到手 × 把握 / 耗时」最好的几格
        public const int CatchCands = 3;
        static readonly (string prop, int sp)[] Game = { ("Rabbit", Xianxia.Life.Species.Rabbit), ("Fish", Xianxia.Life.Species.Fish) };
        static void Catches(Will w, List<Plan> all, long tick)
        {
            var m = w.M; if (w.World == null) return;
            float aim = Stamina.Aim(w.B, 0);
            var best = new List<(Fact f, int sp, double sec, float pc, float v)>();
            foreach (var (prop, spi) in Game)
            {
                var sp = Xianxia.Life.Species.All[spi]; var missile = Work.Missile(w.B, w.World, spi);
                float dry = sp.Adult * sp.DryFrac, kg = dry * (sp.Fiber * w.Edible(Comp.Fiber) + sp.Sugar * w.Edible(Comp.Sugar) + sp.Fat * w.Edible(Comp.Fat) + sp.Protein * w.Edible(Comp.Protein));
                if (kg <= 0) continue;
                foreach (var f in m.With(prop))
                {
                    if (f.Of != Subject.Cell || !(f.Value is float n) || n <= 0) continue;
                    float rate = Work.CatchRate(w.B, spi, n, missile, aim); if (rate <= 0) continue;
                    float pc = 1 - MathF.Exp(-rate * (float)PickSec); double sec = pc / rate;   // 捉到即停：期望用时 E[min(T, PickSec)]
                    float p = Math.Min(1, m.Cur(f, tick)) * m.Belief(f), d = Will.Dist(w.Mx, w.My, f.X, f.Y);
                    float v = kg * p * pc / (1 + (float)((d / Verbs.WalkV + sec) / 3600));
                    if (best.Count < CatchCands || v > best[best.Count - 1].v)
                    {
                        best.Add((f, spi, sec, p * pc, v)); best.Sort((a, b) => b.v != a.v ? b.v.CompareTo(a.v) : a.f.Id.CompareTo(b.f.Id));
                        if (best.Count > CatchCands) best.RemoveAt(best.Count - 1);
                    }
                }
            }
            foreach (var (f, spi, sec, pc, _) in best)
            {
                var sp = Xianxia.Life.Species.All[spi]; float dry = sp.Adult * sp.DryFrac;
                var pl = new Plan { From = f, P = pc };
                WalkTo(w, pl, (f.Id % WorldField.GW + 0.5f) * WorldField.CellMeters, (f.Id / WorldField.GW + 0.5f) * WorldField.CellMeters);
                var a = pl.Add(new A { Verb = Verb.Catch, Prey = spi, Cell = f.Id, Push = new Push { Mode = Mode.Pull, Sec = 1 }, Sec = PickSec });
                pl.Sec += sec - a.Sec;
                pl.Joules += Verbs.CostJ(w.B, Verbs.WalkV) * w.B.Mass * Verbs.WalkV * (float)sec;
                pl.Get = new Lot { Kg = dry * (sp.Fiber * w.Edible(Comp.Fiber) + sp.Sugar * w.Edible(Comp.Sugar) + sp.Fat * w.Edible(Comp.Fat) + sp.Protein * w.Edible(Comp.Protein)), Keep = w.KeepOfComp(Comp.Protein), Pro = dry * sp.Protein };
                all.Add(pl);
            }
        }
        // 草木（4a）：走到记得有吃的那格、拉（摘）一阵；到手按记得的量与手摘的快慢（吃在月末，同搭架「吃身上的」）
        public const double PickSec = 1800; public const float PickN = 16;
        static Plan Pick(Will w, Fact f, float p)
        {
            float ripe = w.M.Get(Subject.Cell, f.Id, "Ripe")?.Value is float r ? r : 0; if (ripe < Perception.RipeSeen) return null;
            var pl = new Plan { From = f, P = p };
            WalkTo(w, pl, (f.Id % WorldField.GW + 0.5f) * WorldField.CellMeters, (f.Id / WorldField.GW + 0.5f) * WorldField.CellMeters);
            float kg = Math.Min(ripe, (float)(Work.PickDry * PickSec)); double sec = kg / Work.PickDry;   // 摘光了就停（Work.Pick 同）
            pl.Add(new A { Verb = Verb.Force, Push = Push.Pull(PickN), Sec = sec });
            pl.Joules += PickN * Stamina.VIso * (float)sec;
            pl.Get = new Lot { Kg = kg * w.Edible(Comp.Sugar), Keep = w.KeepOfComp(Comp.Sugar), Pro = 0.05f * kg };
            return pl;
        }
        // 远处的一片（4a 觅食）：走去那片、摘一阵。到手估 = 这片平均每格有多少（走进去看过的就用看到的；只远看过的按这种草木的经验），至多一阵摘得下的（摘只摘脚下一格）；
        //   把握 = 记得多牢 × 信不信（同别的记忆）。近处看得清一格一格的不在此列（那里有 Pick）。只细算「到手 × 把握 / 耗时」最好的几片
        public const int FarCands = 3;
        static void Far(Will w, List<Plan> all, long tick)
        {
            var m = w.M; float near = Perception.LandR * WorldField.CellMeters, cap = (float)(Work.PickDry * PickSec);
            var best = new List<(Fact f, float kg, float v)>();
            foreach (var f in m.With("Veg"))
            {
                if (f.Of != Subject.Patch || !(f.Value is int veg)) continue;
                float d = Will.Dist(w.Mx, w.My, f.X, f.Y); if (d <= near) continue;
                float y = m.Get(Subject.Patch, f.Id, "Yield")?.Value is float seen ? seen : m.ExpectYield(veg);
                if (!(y > 0)) continue;
                float kg = Math.Min(cap, y), p = Math.Min(1, m.Cur(f, tick)) * m.Belief(f);
                float v = kg * p / (1 + (d / Verbs.WalkV + kg / Work.PickDry) / 3600);
                if (best.Count < FarCands || v > best[best.Count - 1].v)
                {
                    best.Add((f, kg, v)); best.Sort((a, b) => b.v != a.v ? b.v.CompareTo(a.v) : a.f.Id.CompareTo(b.f.Id));
                    if (best.Count > FarCands) best.RemoveAt(best.Count - 1);
                }
            }
            foreach (var (f, kg, _) in best)
            {
                var pl = new Plan { From = f, P = Math.Min(1, m.Cur(f, tick)) * m.Belief(f) };
                WalkTo(w, pl, f.X, f.Y);
                double sec = kg / Work.PickDry;
                pl.Add(new A { Verb = Verb.Force, Push = Push.Pull(PickN), Sec = sec });
                pl.Joules += PickN * Stamina.VIso * (float)sec;
                pl.Get = new Lot { Kg = kg * w.Edible(Comp.Sugar), Keep = w.KeepOfComp(Comp.Sugar), Pro = 0.05f * kg };
                all.Add(pl);
            }
        }
        // 喝（4a）：渴了走到记得的水边（或脚下就是）喝够；值 = 喝前喝后的风险率之差（同 Vital.Now 的渴）
        public const int DrinkCands = 3;
        public static List<Plan> Drinks(Will w, Vital v, long tick)
        {
            var ps = new List<Plan>(); var b = w.B;
            float need = b.WaterLack + Xianxia.Body.BodyRules.DrinkSlack * b.Mass; if (b.WaterLack <= 0) return ps;
            var after = v; after.Wl = 0; float gain = Vital.Haz(v, w.P.Horizon) - Vital.Haz(after, w.P.Horizon);
            double sec = need * Verbs.SwallowSecPerKg;
            if (b.Env.Water) { var h = new Plan { Gain = gain }; h.Add(new A { Verb = Verb.Drink, Sec = sec }); ps.Add(h); return ps; }
            var near = new List<(Fact f, float d)>();
            foreach (var f in w.M.With("Water"))
            {
                if (f.Of != Subject.Cell || !(f.Value is bool on) || !on) continue;
                near.Add((f, Will.Dist(w.Mx, w.My, f.X, f.Y)));
            }
            near.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < near.Count && i < DrinkCands; i++)
            {
                var f = near[i].f; float p = Math.Min(1, w.M.Cur(f, tick)) * w.M.Belief(f);
                var pl = new Plan { From = f, P = p, Gain = p * gain };
                WalkTo(w, pl, f.X, f.Y);
                pl.Add(new A { Verb = Verb.Drink, Sec = sec }); ps.Add(pl);
            }
            return ps;
        }
        // 做法：子方案依次接上，再照做法用力；把握 = 子方案之积 × 成数 × 记得多牢
        static Plan Make(Will w, Recipe r, List<Plan> sub, int depth, long tick)
        {
            var pl = new Plan { Depth = depth };
            float p = 1; Thing tool = null;
            foreach (var s in sub) { foreach (var a in s.Acts) if (a.Verb != Verb.Eat) pl.Add(a); pl.Joules += s.Joules; p *= s.P; tool ??= s.Thing; }
            var push = Push.Parse(r.Act.StartsWith("Push=") ? r.Act.Substring(5) : r.Act);
            if (tool == null) foreach (var t in w.Held()) { tool = t; break; }
            // 做多久：按记得的动手到出结果的时长（Lag，亲历或祖传）；不知道按用力本身的时长。原先一律用力本身的 1 s：磨 1 秒的火永远生不起来（磨着火即停，见 Verbs.Apply）
            double sec = r.Lag > 0 ? r.Lag : Math.Max(1, push.Sec);
            pl.Add(new A { Verb = Verb.Force, Push = push, Target = tool, Sec = sec });
            pl.Joules += push.N * Math.Max(push.V, Stamina.VIso) * (float)sec;
            pl.P = p * (r.Hits + 1f) / (r.Tries + 2f) * Math.Min(1, r.Strength / 10);
            pl.Thing = tool; pl.Recipe = r;
            return pl;
        }
    }
}
