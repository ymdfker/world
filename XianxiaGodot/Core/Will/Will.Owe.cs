// 说过的提议：对方给了我要的，兑不兑现由打分定（兑现少了给出去的；不兑现怕他反手、旁人记下）
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using A = Xianxia.Act.Act;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        sealed class Owe { public Offer O; public HashSet<int> Before; public double At; }
        readonly List<Owe> _owe = new List<Owe>();
        public const double OweSec = 86400;     // 一天后不再记着
        public long Tick => _tick;
        public Vital V0 => _v;
        public List<Lot> Stock => _stock;
        double _now;

        // 打分前的本体感：此刻的身体量与身上能吃的
        public void Prep(long tick) { if (_stock != null && _tick == tick && !_stale) return; _tick = tick; _v = Vital.Of(B); _stock = MyStock(); _threats = null; _stale = false; }
        bool _stale = true;

        // 对方已给了我要的：兑现方案
        internal void Owed(List<Plan> ps, long tick)
        {
            _owe.RemoveAll(x => _now - x.At > OweSec);
            foreach (var e in _owe)
            {
                bool got = false;
                foreach (var t in Held()) if (!e.Before.Contains(t.Id) && "持:" + (Comp)Matter.Looks(t) == e.O.Want) { got = true; break; }
                if (!got) continue;
                var to = Body(e.O.To); if (to == null) continue;
                var give = new HashSet<int>(); float keep = 0;
                var p = new Plan { Note = e };
                foreach (var t in Held()) if (Array.IndexOf(e.O.Give, t.Id) >= 0) { give.Add(t.Id); p.Add(new A { Verb = Verb.Give, Target = t, Other = to, Sec = Verbs.HandSec }); p.Joules += t.Mass * Verbs.G * Verbs.Lift; keep = Math.Max(keep, KeepOf(t)); }
                if (give.Count == 0) continue;
                float lose = Gain(_v, _stock.FindAll(x => !give.Contains(x.Id)), _stock, keep);
                // 不兑现：他少了说好的那份，会不会反手；旁人记下
                var his = Others.Seen(this, e.O.To); float hisLoss = 0;
                foreach (var id in e.O.Give) { var t = Find(id); if (t != null) hisLoss += Others.LossOf(this, e.O.To, LotOf(t)); }
                int seen = Witnesses(e.O.To, tick); float win = Others.Win(Stamina.Fmax(B), his.F);
                float back = Others.Expect(this, e.O.To, Effect.Harm, seen > 0, win < 0.5f, tick, hisLoss) * (1 - win) * P.HarmCost
                    + seen * P.HarmCost * P.Horizon / (Mind.PriorN + 2);
                p.Gain = back - lose;
                ps.Add(p);
            }
        }

        // 自己拿东西的结果（本体感）：做完了，拿在手里就记下归我；没在手里（吃了、没找着）就那条地上的记忆作废
        int _took;
        void Outcome()
        {
            Judge();
            if (_took == 0) return;
            foreach (var a in B.Queue.Items) if (a.Verb == Verb.Take && (a.Target?.Id ?? _tookT) == _took) return;
            if (HoldsId(_took)) M.Note(new Fact { Of = Xianxia.Sense.Subject.Thing, Id = _took, Prop = "Holder", Value = B.Id, Tick = _tick, X = Mx, Y = My, Clarity = Xianxia.Sense.Organs.SelfClarity }, _tick);
            else { M.Drop(new Key(Xianxia.Sense.Subject.Thing, _took, "Looks")); M.Drop(new Key(Xianxia.Sense.Subject.Thing, _took, "Holder")); }
            _took = 0;
        }
        int _tookT = -1;

        // 自己试一回：照哪条做法、当时在场的条件、用的东西
        Recipe _try; HashSet<string> _tryAt; HashSet<int> _tryIds; int _tryTool;
        public void Chosen(Plan p)
        {
            _try = p.Recipe; if (_try == null) return;
            _tryAt = new HashSet<string>(); _tryIds = new HashSet<int>();
            foreach (var t in Held()) { _tryAt.Add("持:" + (Comp)Matter.Looks(t)); _tryIds.Add(t.Id); }
            _tryTool = p.Thing?.Id ?? 0;
        }
        // 成败回写做法（成了加强、记到手多少；砸了减弱）
        public void Result(bool worked, float kg, long tick, float pro = 0) { if (_try == null) return; M.Tried(_try, _tryAt, worked, tick, 1, kg, pro); _try = null; }
        // 做完了：本体感 / 记忆里看结果出没出来
        void Judge()
        {
            if (_try == null || B.Queue.Count > 0) return;
            var o = _try.Outcome; bool ok; float kg = 0;
            if (o.StartsWith("持:"))
            {
                ok = false;
                foreach (var t in Held()) if ("持:" + (Comp)Matter.Looks(t) == o && !_tryIds.Contains(t.Id)) { ok = true; kg += DigOf(t); }
            }
            else
            {
                int eq = o.IndexOf('='); var f = eq > 0 && _tryTool != 0 ? M.Get(Xianxia.Sense.Subject.Thing, _tryTool, o.Substring(0, eq)) : null;
                ok = f?.Value != null && f.Value.ToString() == o.Substring(eq + 1);
            }
            Result(ok, kg, _tick);
        }

        void Chose(Plan p, double now)
        {
            Chosen(p);
            _took = 0;
            foreach (var a in p.Acts) if (a.Verb == Verb.Take && p.From != null && p.From.Of == Xianxia.Sense.Subject.Thing) { _took = p.From.Id; _tookT = a.Target == null ? p.From.Id : -1; }
            if (p.Note is Offer o) { var b = new HashSet<int>(); foreach (var t in Held()) b.Add(t.Id); _owe.Add(new Owe { O = o, Before = b, At = now }); }
            else if (p.Note is Owe e) _owe.Remove(e);
            else if (p.Note is Fact f && f.Hand == 0 && M.Get(f.Key) is Fact mine && mine.X == f.X && mine.Y == f.Y) M.Recall(f.Key, _tick);   // 说真话：回想一次
        }

        // 一份吃的若留着，归我或我别的血亲（只一个人吃得上，取值最大的）
        public float KeepValue(Lot lot, int except)
        {
            float best = P.Wt[0] * GainAdd(_v, _stock, lot);
            foreach (var prop in new[] { "MotherId", "FatherId" })
                foreach (var f in M.With(prop))
                {
                    int k = f.Id == B.Id && f.Value is int par ? par : f.Value is int v && v == B.Id ? f.Id : 0;
                    if (k == 0 || k == except || k == B.Id) continue;
                    var st = StockOf(k);
                    best = Math.Max(best, P.Wt[1] * Relate(k) * GainAdd(Others.Seen(this, k), st, lot));
                }
            return best;
        }
    }
}
