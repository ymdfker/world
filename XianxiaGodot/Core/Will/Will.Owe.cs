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
        // 换月：自本月月初计的时刻平移 −dt（同 Queue.Shift）。原先不平移：上月末记下的「对抗」「开始」在新月里成了未来，
        //   整月算作对抗中（全员 600 s 一片）、到时回看永不到
        public void Shift(double dt) { Started -= dt; Fight -= dt; _now -= dt; foreach (var e in _owe) e.At -= dt; }

        // 打分前的本体感：此刻的身体量与身上能吃的
        public void Prep(long tick) { if (_stock != null && _tick == tick && !_stale) return; if (tick != _tick) Inspect(tick); _tick = tick; _v = Vital.Of(B); _stock = MyStock(); _threats = null; _stale = false; _kinV = null; _near = null; _prep++; }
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
            if (_pulled != 0 && !Pulling())
            {   // 拉别人身上的一件：拉到了就记下归我；抓了个空（他手上已没有）就那条「他拿着」的记忆作废（同地上的没找着）
                var t = Find(_pulled);
                if (HoldsId(_pulled)) M.Note(new Fact { Of = Xianxia.Sense.Subject.Thing, Id = _pulled, Prop = "Holder", Value = B.Id, Tick = _tick, X = Mx, Y = My, Clarity = Xianxia.Sense.Organs.SelfClarity }, _tick);
                else if (t == null || t.At != Where.Body || t.Holder != _pullFrom) { M.Drop(new Key(Xianxia.Sense.Subject.Thing, _pulled, "Looks")); M.Drop(new Key(Xianxia.Sense.Subject.Thing, _pulled, "Holder")); }
                _pulled = 0;
            }
            if (_took == 0) return;
            foreach (var a in B.Queue.Items) if (a.Verb == Verb.Take && (a.Target?.Id ?? _tookT) == _took) return;
            if (HoldsId(_took)) M.Note(new Fact { Of = Xianxia.Sense.Subject.Thing, Id = _took, Prop = "Holder", Value = B.Id, Tick = _tick, X = Mx, Y = My, Clarity = Xianxia.Sense.Organs.SelfClarity }, _tick);
            else { M.Drop(new Key(Xianxia.Sense.Subject.Thing, _took, "Looks")); M.Drop(new Key(Xianxia.Sense.Subject.Thing, _took, "Holder")); }
            _took = 0;
        }
        int _tookT = -1, _pulled, _pullFrom;
        bool Pulling() { foreach (var a in B.Queue.Items) if (a.Verb == Verb.Force && a.Push.Mode == Mode.Pull && a.Other != null && a.Other.Id == _pullFrom) return true; return false; }

        // 自己试一回：照哪条做法、当时在场的条件、用的东西
        Recipe _try; HashSet<string> _tryAt; HashSet<int> _tryIds; int _tryTool; double _tryT0;
        public void Chosen(Plan p)
        {
            _try = p.Recipe; if (_try == null) return;
            _tryAt = new HashSet<string>(); _tryIds = new HashSet<int>();
            foreach (var t in Held()) { _tryAt.Add("持:" + (Comp)Matter.Looks(t)); _tryIds.Add(t.Id); }
            var ar = Around?.Invoke(); if (ar != null) foreach (var a in ar) _tryAt.Add(a);
            _tryTool = p.Thing?.Id ?? 0; _tryT0 = _tick * (double)Xianxia.Sense.Air.SecPerMonth + _now;
        }
        // 成败回写做法（成了加强、记到手多少；砸了减弱）
        //   got = 到手的那件（之后每月看它坏没坏）；store = 放处温度
        public void Result(bool worked, float kg, long tick, float pro = 0, Thing got = null, float store = float.NaN, float lag = 0)
        {
            if (_try == null) return;
            M.Tried(_try, _tryAt, worked, tick, 1, kg, pro, worked && got != null ? got.Moisture : -1, lag);
            if (worked && got != null) { if (!float.IsNaN(store)) _try.Store = store; _keep.RemoveAll(x => x.id == got.Id); _keep.Add((_try, got.Id, tick)); }
            _try = null;
        }
        // 做法得来、还在身上的东西：每月本体感看一眼（腐殖占干料一半算坏）
        readonly List<(Recipe r, int id, long at)> _keep = new List<(Recipe, int, long)>();
        public const float RotSeen = 0.5f;
        void Inspect(long tick)
        {
            for (int i = _keep.Count - 1; i >= 0; i--)
            {
                var (r, id, at) = _keep[i]; float m = tick - at; if (m <= 0) continue;
                var t = Find(id);
                if (t == null || t.Holder != B.Id || t.At != Where.Body || t.Mass <= 1e-4f) { _keep.RemoveAt(i); continue; }   // 吃了、给了：放到上回为止
                bool bad = t.Dry > 0 && t.C[(int)Comp.Humus] / t.Dry >= RotSeen;
                Mind.Kept(r, m, bad);
                if (bad) _keep.RemoveAt(i);
            }
        }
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
            Result(ok, kg, _tick, lag: (float)(_tick * (double)Xianxia.Sense.Air.SecPerMonth + _now - _tryT0));   // 动手到看结果的时长
        }

        // 定下一个方案（驱动或搭架调）：记下手上的试、拿、许的、问过的、哭着的
        public static Action<Will, Plan, double> OnChose;   // 诊断
        public void Chose(Plan p, double now)
        {
            OnChose?.Invoke(this, p, now);
            Chosen(p);
            _took = 0; _pulled = 0;
            foreach (var a in p.Acts) if (a.Verb == Verb.Force && a.Push.Mode == Mode.Pull && a.Other != null && p.From != null && p.From.Of == Xianxia.Sense.Subject.Thing) { _pulled = p.From.Id; _pullFrom = a.Other.Id; }
            foreach (var a in p.Acts) if (a.Verb == Verb.Take && p.From != null && p.From.Of == Xianxia.Sense.Subject.Thing) { _took = p.From.Id; _tookT = a.Target == null ? p.From.Id : -1; }
            if (p.Note is Offer om && om.Want == Speech.Mate) Asked[om.To] = _tick;
            foreach (var a in p.Acts) if (a.Verb == Verb.Speak && a.Said == null) Cried = _tick;
            if (p.Fed > 0 && p.Other != 0)
            {   // 喂了他多少：本月记着（看他饿不饿时算上）
                float had = M.Get(Xianxia.Sense.Subject.Body, p.Other, "Ate") is Fact af && af.Tick == _tick && af.Value is float x ? x : 0;
                M.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = p.Other, Prop = "Ate", Value = had + p.Fed, Tick = _tick, X = Mx, Y = My, Clarity = Xianxia.Sense.Organs.SelfClarity }, _tick);
            }
            if (p.Note is Offer o && o.Want != Speech.Mate) { var b = new HashSet<int>(); foreach (var t in Held()) b.Add(t.Id); _owe.Add(new Owe { O = o, Before = b, At = now }); }
            else if (p.Note is Owe e) _owe.Remove(e);
            else if (p.Note is Fact f && f.Hand == 0 && M.Get(f.Key) is Fact mine && mine.X == f.X && mine.Y == f.Y) M.Recall(f.Key, _tick);   // 说真话：回想一次
        }

        public readonly Dictionary<int, long> Asked = new Dictionary<int, long>();   // 向谁提过同房、何时（月）
        public long Cried = -1;                                                     // 上回哭是何时（月）

        // 一份吃的若留着，归我或我别的血亲（只一个人吃得上，取值最大的）
        public float KeepValue(Lot lot, int except)
        {
            float best = P.Wt[0] * GainAdd(_v, _stock, lot);
            if (_kinV == null)
            {
                _kinV = new List<(int, Vital, List<Lot>)>();
                foreach (var prop in new[] { "MotherId", "FatherId" })
                    foreach (var f in M.With(prop))
                    {
                        int k = f.Id == B.Id && f.Value is int par ? par : f.Value is int v && v == B.Id ? f.Id : 0;
                        if (k != 0 && k != B.Id) _kinV.Add((k, Others.Seen(this, k), StockOf(k)));
                    }
            }
            foreach (var (k, his, st) in _kinV)
                if (k != except) best = Math.Max(best, P.Wt[1] * Relate(k) * GainAdd(his, st, lot));
            return best;
        }
        List<(int id, Vital v, List<Lot> st)> _kinV;   // 本回想事时记得的爹娘子女（每次 Prep 重算）
    }
}
