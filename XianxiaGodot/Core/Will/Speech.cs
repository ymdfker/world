// 说话：真话 / 假话 / 不说 / 提议 / 许诺，按「他信了会怎么做」打分。交易 = 提议 + 给，接不接、守不守约都由各自打分
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using A = Xianxia.Act.Act;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    // 一句提议：我给 Give 这几件，要你 Want（成分）那件；Oath 非空 = 带着许诺（可立誓）
    public sealed class Offer { public int From, To; public int[] Give = new int[0]; public string Want; public int WantId; public float Kg; public Clause[] Oath; }

    public static class Speech
    {
        public const double SaySec = 3, WaitReply = 60;
        public const string Mate = "同房";       // 提议同房：Offer.Want
        public const float TalkM = 10;             // 离这么近才开口（米），远了先走过去

        // 候选：应答听到的提议；兑现说过的；对近处认得的人说吃的在哪（真 / 假）
        public static List<Plan> Plans(Will w, long tick)
        {
            w.Prep(tick);
            var ps = new List<Plan>();
            foreach (var (who, o) in w.Heard) { var a = Answer(w, who, o, tick); if (a != null) ps.Add(a); }
            w.Owed(ps, tick);
            Court(w, tick, ps);
            var foods = Foods(w, tick);
            if (foods.Count > 0)
                foreach (var f in w.M.With("X,Y"))
                {
                    if (f.Of != Subject.Body || f.Id == w.B.Id || f.Tick < tick || w.KindOf(f.Id) >= 0 || !(f.Value is ValueTuple<float, float> q)) continue;
                    if (Will.Dist(w.Mx, w.My, q.Item1, q.Item2) > Mind.OthersM) continue;
                    foreach (var food in foods) Tell(w, f.Id, food, tick, ps);
                }
            return ps;
        }

        // 求偶（不靠语言：叫声、示意同样是「提议 + 应允」）：应答听到的同房提议、向近处同种异性提议。会不会说话都有
        public static List<Plan> Mating(Will w, long tick)
        {
            w.Prep(tick);
            var ps = new List<Plan>();
            foreach (var (who, o) in w.Heard) if (o.Want == Mate) { var a = Answer(w, who, o, tick); if (a != null) ps.Add(a); }
            Court(w, tick, ps);
            return ps;
        }

        // 对 lis 最好的那句（null = 不说）
        public static A Best(Will w, B lis, long tick)
        {
            w.Prep(tick);
            var ps = new List<Plan> { new Plan() };
            foreach (var food in Foods(w, tick)) Tell(w, lis.Id, food, tick, ps);
            var v = Vital.Of(w.B); var st = w.MyStock();
            foreach (var p in ps) p.Score = Predict.Score(w, p, v, st, tick);
            var pick = Predict.Pick(w, ps, false);
            return pick?.Acts.Find(a => a.Verb == Verb.Speak);
        }

        // 记得的地上能吃的（按 把握 × 量 取前几条）
        static List<Fact> Foods(Will w, long tick)
        {
            var l = new List<(Fact f, float s)>();
            foreach (var f in w.M.With("Looks"))
            {
                if (f.Of != Subject.Thing || !(f.Value is int c) || w.Edible((Comp)c) <= 0) continue;
                if (w.HoldsId(f.Id) || w.M.Get(Subject.Thing, f.Id, "Holder")?.Value is int h && h != 0) continue;
                l.Add((f, Math.Min(1, w.M.Cur(f, tick)) * w.M.Belief(f) * w.LotOf(f.Id, c).Kg));
            }
            l.Sort((a, b) => b.s.CompareTo(a.s));
            var r = new List<Fact>(); for (int i = 0; i < l.Count && i < 3; i++) r.Add(l[i].f);
            return r;
        }

        // 告诉 lis 某处有吃的：他信了（我不知他信我几分，取先验）、饿就去；他吃了 → 血亲则我得亲缘份，否则我（和我别的血亲）少了这份。
        //   不说时他也可能自己看见（按眼力和距离）；假话把他引开，但他去了扑空会对证，我在他那的信用掉（值多少 = 他平时给人东西的频率）
        static void Tell(Will w, int lis, Fact food, long tick, List<Plan> ps)
        {
            int looks = food.Value is int c ? c : 0;
            var lot = w.LotOf(food.Id, looks);
            var his = Others.Seen(w, lis); var hs = w.StockOf(lis); var hs2 = new List<Lot>(hs) { lot };
            float trust = Mind.TrustA / (Mind.TrustA + Mind.TrustB);
            float goP = trust * (Vital.Starve(his, w.P.Horizon) > 0 ? 1 : 0.3f);
            float r = w.Relate(lis);
            float hisGain = w.Gain(his, hs, hs2, lot.Keep);
            float G = w.P.Wt[1] * r * hisGain - w.KeepValue(lot, lis);
            var lp = w.PosOf(lis); float d = lp == null ? 30 : Math.Max(1, Will.Dist(lp.Value.x, lp.Value.y, food.X, food.Y));
            var t = w.Find(food.Id);
            float pF = Math.Min(1, Organs.Acuity * (t != null ? Matter.Size(t) : 0.1f) / (d * Organs.KindAt));
            float lieCost = w.P.LieCost * Others.Expect(w, lis, Effect.Out, true, false, tick);
            var o = w.Body(lis);

            var truth = new Plan { Other = 0, Note = Say(food, food.X, food.Y) };
            truth.Add(new A { Verb = Verb.Speak, Said = truth.Note, Sec = SaySec });
            truth.Gain = goP * (1 - pF) * G;
            ps.Add(truth);
            float lx = 2 * w.Mx - food.X, ly = 2 * w.My - food.Y;          // 说成我这边相反方向的空处
            if (Will.Dist(lx, ly, food.X, food.Y) < 2) lx += 30;
            var lie = new Plan { Note = Say(food, lx, ly) };
            lie.Add(new A { Verb = Verb.Speak, Said = lie.Note, Sec = SaySec });
            lie.Gain = -goP * pF * G - goP * lieCost;
            ps.Add(lie);
        }
        static Fact Say(Fact f, float x, float y) { var s = f.Copy(); s.X = x; s.Y = y; s.Weight = 0; s.Strength = 0; return s; }

        // 提议（倒推里的一条路）：挑我身上最先烂的若干件，换他身上我想要的那件；成交把握 = 替他算接不接
        public static Plan OfferPlan(Will w, Thing t, Fact f, int holder, float p, Lot lot)
        {
            var o = w.Body(holder); if (o == null) return null;
            w.Prep(w.Tick);
            var mine = new List<(Thing t, Lot l)>();
            foreach (var x in w.Held()) { var l = w.LotOf(x); if (l.Kg > 0 && x.Id != f.Id) mine.Add((x, l)); }
            if (mine.Count == 0) return null;
            mine.Sort((a, b) => a.l.Keep.CompareTo(b.l.Keep));
            var his = Others.Seen(w, holder); var hs = w.StockOf(holder);
            if (!hs.Exists(x => x.Id == lot.Id)) hs.Add(lot);
            float best = 0; int bk = 0;
            for (int k = 1; k <= mine.Count; k = k < mine.Count && k * 2 > mine.Count ? mine.Count : k * 2)
            {
                var give = new HashSet<int>(); float keep = lot.Keep; var gl = new List<Lot>();
                for (int i = 0; i < k; i++) { give.Add(mine[i].t.Id); gl.Add(mine[i].l); keep = Math.Max(keep, mine[i].l.Keep); }
                var myAfter = w.Stock.FindAll(x => !give.Contains(x.Id)); myAfter.Add(lot);
                float my = w.Gain(w.V0, w.Stock, myAfter, keep);
                var hisAfter = hs.FindAll(x => x.Id != lot.Id); hisAfter.AddRange(gl);
                float hg = w.Gain(his, hs, hisAfter, keep);
                float val = Others.Soft(w.P, hg, 0) * my;
                if (val > best) { best = val; bk = k; }
                if (k == mine.Count) break;
            }
            if (bk == 0) return null;
            var ids = new int[bk]; for (int i = 0; i < bk; i++) ids[i] = mine[i].t.Id;
            var offer = new Offer { From = w.B.Id, To = holder, Give = ids, Want = "持:" + (Comp)(f.Value is int c ? c : 0), WantId = f.Id, Kg = lot.Kg };
            var pl = new Plan { Other = holder, Thing = t, From = f, Note = offer, Gain = best };
            var (hx, hy) = w.PosOf(holder) ?? (f.X, f.Y);
            if (Will.Dist(w.Mx, w.My, hx, hy) > TalkM) pl.Add(Verbs.Walk(w.B, hx / WorldField.CellMeters, hy / WorldField.CellMeters));
            pl.Add(new A { Verb = Verb.Speak, Said = offer, Sec = SaySec });
            pl.Add(new A { Verb = Verb.Wait, Sec = WaitReply });
            return pl;
        }

        // 提议同房：近处记得的异性，按「跟他生个孩子」值多少取前两个；成不成看他应不应
        static void Court(Will w, long tick, List<Plan> ps)
        {
            if (w.B.Age < Xianxia.Life.Species.Of(w.B).FertileYr) return;
            var l = new List<Plan>();
            foreach (var f in w.M.With("X,Y"))
            {
                if (f.Of != Subject.Body || f.Id == w.B.Id || f.Tick < tick || w.KindOf(f.Id) != w.B.Species || !(f.Value is ValueTuple<float, float> q)) continue;   // 同种才求偶
                if (Will.Dist(w.Mx, w.My, q.Item1, q.Item2) > Mind.OthersM) continue;
                if (w.Asked.TryGetValue(f.Id, out var at) && at == tick) continue;   // 这回已问过，等他答
                var pl = new Plan { Other = f.Id };
                if (!w.Child(f.Id, tick, pl)) continue;
                var o = new Offer { From = w.B.Id, To = f.Id, Want = Mate }; pl.Note = o;
                if (Will.Dist(w.Mx, w.My, q.Item1, q.Item2) > TalkM) pl.Add(Verbs.Walk(w.B, q.Item1 / WorldField.CellMeters, q.Item2 / WorldField.CellMeters));
                pl.Add(new A { Verb = Verb.Speak, Said = o, Sec = SaySec });
                pl.Add(new A { Verb = Verb.Wait, Sec = WaitReply });
                l.Add(pl);
            }
            l.Sort((a, b) => (b.KinGain * w.P.Wt[1] + b.Gain * w.P.Wt[0]).CompareTo(a.KinGain * w.P.Wt[1] + a.Gain * w.P.Wt[0]));
            for (int i = 0; i < l.Count && i < 2; i++) ps.Add(l[i]);
        }

        // 许诺：同一提议再立心魔誓（天道记下，违背心魔 +1）。立不立同一打分：多花工夫；对方信不信由他自己算
        public static Plan Sworn(Will w, Plan offer)
        {
            var o0 = (Offer)offer.Note;
            var cl = new[] { new Clause { Kind = ClauseKind.Give, Who = o0.To, Thing = o0.Want } };
            var o = new Offer { From = o0.From, To = o0.To, Give = o0.Give, Want = o0.Want, WantId = o0.WantId, Kg = o0.Kg, Oath = cl };
            var pl = new Plan { Other = offer.Other, Thing = offer.Thing, From = offer.From, Note = o, Gain = offer.Gain, P = offer.P };
            foreach (var a in offer.Acts)
            {
                if (a.Verb == Verb.Speak) { pl.Add(new A { Verb = Verb.Speak, Said = o, Sec = a.Sec }); pl.Add(new A { Verb = Verb.Swear, Said = cl, Sec = Verbs.SwearSec }); }
                else pl.Add(a);
            }
            return pl;
        }

        // 应答听到的提议：给他要的那件、指望他兑现；他兑不兑现按印象 / 替他算（他给出去少多少 vs 不给怕我反手）
        static Plan Answer(Will w, int who, Offer o, long tick)
        {
            var ob = w.Body(who); if (ob == null) return null;
            if (o.Want == Mate)
            {   // 应允同房：同一式替自己算
                var pm = new Plan { Other = who };
                if (!w.Child(who, tick, pm)) return null;
                var (mx, my) = w.PosOf(who) ?? (w.Mx, w.My);
                if (Will.Dist(w.Mx, w.My, mx, my) > BodyRules.Reach * WorldField.CellMeters) pm.Add(Verbs.Walk(w.B, mx / WorldField.CellMeters, my / WorldField.CellMeters));
                pm.Add(new A { Verb = Verb.Mate, Other = ob, Sec = 600 });
                return pm;
            }
            Thing want = null;
            foreach (var x in w.Held()) if (x.Id == o.WantId) want = x;
            if (want == null) foreach (var x in w.Held()) if ("持:" + (Comp)Matter.Looks(x) == o.Want) { want = x; break; }
            if (want == null) return null;
            var wl = w.LotOf(want); var gl = new List<Lot>(); float keep = wl.Keep;
            foreach (var id in o.Give) { var t = w.Find(id); if (t == null) continue; var l = w.LotOf(t); gl.Add(l); keep = Math.Max(keep, l.Keep); }
            var lose = w.Stock.FindAll(x => x.Id != want.Id); var got = new List<Lot>(lose); got.AddRange(gl);
            float pf = Keeps(w, who, gl, tick, o.Oath != null);
            var pl = new Plan { Other = 0, Thing = want };
            pl.Gain = pf * w.Gain(w.V0, w.Stock, got, keep) + (1 - pf) * w.Gain(w.V0, w.Stock, lose, keep);
            var (hx, hy) = w.PosOf(who) ?? (w.Mx, w.My);
            if (Will.Dist(w.Mx, w.My, hx, hy) > BodyRules.Reach * WorldField.CellMeters) pl.Add(Verbs.Walk(w.B, hx / WorldField.CellMeters, hy / WorldField.CellMeters));
            pl.Add(new A { Verb = Verb.Give, Target = want, Other = ob, Sec = Verbs.HandSec });
            return pl;
        }
        // 他兑现的概率：熟人看他给出东西的频率；生人替他算（给出去他少的 vs 不给时我这生人可能反手——他看我也按先验）
        static float Keeps(Will w, int who, List<Lot> give, long tick, bool sworn = false)
        {
            var his = Others.Seen(w, who); var hs = w.StockOf(who);
            var ids = new HashSet<int>(); foreach (var l in give) { ids.Add(l.Id); if (!hs.Exists(x => x.Id == l.Id)) hs.Add(l); }
            float keep = 0; foreach (var l in give) keep = Math.Max(keep, l.Keep);
            float cost = w.Gain(his, hs.FindAll(x => !ids.Contains(x.Id)), hs, keep);
            float back = Mind.PriorP * (1 - Others.Win(his.F, Stamina.Fmax(w.B))) * w.P.HarmCost;
            if (sworn) back += w.P.Wt[3] * 0.5f * Others.Cultivated(w, who);   // 违誓心魔：冲关成数减半（按我知道的他的修为）
            float sim = Others.Soft(w.P, -cost, -back);
            return Others.Expect(w, who, Effect.Out, false, false, tick, 0, sim);
        }
    }
}
