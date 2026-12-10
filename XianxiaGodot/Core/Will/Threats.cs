// 威胁：身边记得的身体会不会伤我（熟人看印象，生人、野兽看物种印象再替算）；被拉东西时攥紧 / 松手 / 反手打。
//   不写「见狼就跑」：逃、拿家伙、照做都进同一打分，威胁按方案做完时我离它多远折算
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using A = Xianxia.Act.Act;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        public const float FleeM = 50, Gap = 10;   // 一次躲开多远（米）；拉开距离的尺度（米）
        List<(int who, float h, float f, float x, float y)> _threats;
        long _tick; Vital _v; List<Lot> _stock;

        // 记得近处的身体：他伤我的概率、他的力、他在哪
        List<(int who, float h, float f, float x, float y)> ThreatList()
        {
            if (_threats != null) return _threats;
            _threats = new List<(int, float, float, float, float)>();
            float mine = Stamina.Fmax(B);
            foreach (var f in M.With("X,Y"))
            {
                if (f.Of != Subject.Body || f.Id == B.Id || f.Tick < _tick || !(f.Value is ValueTuple<float, float> q)) continue;
                if (Dist(Mx, My, q.Item1, q.Item2) > P.Near) continue;
                var his = Others.Seen(this, f.Id);
                float h = Others.Expect(this, f.Id, Effect.Harm, false, Others.Win(mine, his.F) < 0.5f, _tick);
                if (h * P.HarmCost > P.TempMin) _threats.Add((f.Id, h, his.F, q.Item1, q.Item2));
            }
            return _threats;
        }
        // 某人站着不动对我的威胁（看见时判要不要重想）
        public float ThreatOf(int who, long tick)
        {
            if (!(PosOf(who) is ValueTuple<float, float> q) || Dist(Mx, My, q.Item1, q.Item2) > P.Near) return 0;
            var his = Others.Seen(this, who); float mine = Stamina.Fmax(B), win = Others.Win(mine, his.F);
            return Others.Expect(this, who, Effect.Harm, false, win < 0.5f, tick) * (1 - win) * P.HarmCost;
        }
        float StayThreat() => ThreatRisk(new Plan());
        // 方案做完时的威胁：拉开的距离越多越少；拿了家伙打得过的多
        public float ThreatRisk(Plan p)
        {
            var ts = ThreatList(); if (ts.Count == 0) return 0;
            var (ex, ey) = p.End(B); ex *= WorldField.CellMeters; ey *= WorldField.CellMeters;
            float mine = Stamina.Fmax(B) * p.Arm, s = 0;
            foreach (var t in ts)
            {
                float gain = Math.Max(0, Dist(ex, ey, t.x, t.y) - Dist(Mx, My, t.x, t.y));
                s += t.h * (1 - Others.Win(mine, t.f)) * P.HarmCost * Gap / (Gap + gain);
            }
            return s;
        }

        List<Plan> Threats(double now, long tick)
        {
            var ps = new List<Plan>();
            float mine = Stamina.Fmax(B);
            // 被拉：攥紧（握力是拉里的物理，只需不撒手）/ 松手给他 / 反手打
            var puller = TugBy != 0 && Fighting(now) ? Body(TugBy) : null;
            if (puller != null)
            {
                Thing t = null;
                foreach (var x in Held()) if (x.Id == B.Tug.thing) t = x;
                if (t == null && B.Tug.by != TugBy) foreach (var x in Held()) { t = x; break; }
                if (t != null)
                {
                    var lot = LotOf(t); var after = _stock.FindAll(x => x.Id != t.Id);
                    float lose = Gain(_v, after, _stock, lot.Keep);   // 没了它少的
                    var his = Others.Seen(this, TugBy);
                    float hisLoss = Others.LossOf(this, TugBy, lot);
                    float back = Others.SimHarm(this, TugBy, hisLoss);   // 我攥着不放时他还手不：替他算（同 Danger）
                    var hold = new Plan { Thing = t }; hold.Add(new A { Verb = Verb.Wait, Sec = 1 });
                    hold.Gain = -(1 - Others.Win(Stamina.GripK * mine * 0.7f, his.F)) * lose - back * (1 - Others.Win(mine, his.F)) * P.HarmCost;
                    ps.Add(hold);
                    var let = new Plan { Thing = t }; let.Add(new A { Verb = Verb.Give, Target = t, Other = puller, Sec = Verbs.HandSec });
                    let.Gain = -lose; ps.Add(let);
                    var hit = new Plan { Thing = t }; hit.Add(new A { Verb = Verb.Force, Push = Push.Strike(mine), Other = puller, Sec = 1 });
                    float win = Others.Win(mine, his.F);
                    hit.Gain = -(1 - win) * (lose + P.HarmCost); hit.Joules = mine * Work.Swing;
                    ps.Add(hit);
                }
            }
            // 身边有会伤我的：背着它们走开；记得近处有硬东西就拿上
            var ts = ThreatList();
            if (ts.Count > 0)
            {
                float dx = 0, dy = 0; int main = 0; float top = 0;
                foreach (var t in ts)
                {
                    float d = Math.Max(0.1f, Dist(Mx, My, t.x, t.y)), k = t.h * (1 - Others.Win(mine, t.f));
                    dx += (Mx - t.x) / d * k; dy += (My - t.y) / d * k;
                    if (k > top) { top = k; main = t.who; }
                }
                float n = MathF.Sqrt(dx * dx + dy * dy);
                if (n > 0)
                {
                    float fx = Mx + dx / n * FleeM, fy = My + dy / n * FleeM;
                    foreach (float v in new[] { 0, Verbs.VMax(B) })   // 走开 / 跑开：同一段路，快的费力（跑的耗能 Verbs.CostJ）
                    {
                        var flee = new Plan(); var a = flee.Add(Verbs.Walk(B, fx / WorldField.CellMeters, fy / WorldField.CellMeters, v));
                        flee.Joules = Verbs.CostJ(B, a.Sec > 0 ? (float)(FleeM / a.Sec) : 0) * B.Mass * FleeM; ps.Add(flee);
                        if (Verbs.VMax(B) <= Verbs.WalkV) break;
                    }
                }
                var mb = Body(main);
                if (mb != null)
                    foreach (var f in M.With("Looks"))
                    {
                        if (f.Of != Subject.Thing || !(f.Value is int c) || Comps.Hard[c] < 2) continue;
                        if (M.Get(Subject.Thing, f.Id, "Holder")?.Value is int h && h != 0) continue;
                        float d = Dist(Mx, My, f.X, f.Y); if (d > Mind.OthersM) continue;
                        var t = Find(f.Id);
                        var arm = new Plan { Arm = 1.5f, Thing = t, From = f };
                        if (d > 1) arm.Add(Verbs.Walk(B, f.X / WorldField.CellMeters, f.Y / WorldField.CellMeters));
                        arm.Add(new A { Verb = Verb.Take, Target = t, Sec = Verbs.HandSec });
                        arm.Add(new A { Verb = Verb.Force, Push = Push.Strike(mine), Tool = t, Other = mb, Sec = 1 });
                        arm.Joules = Verbs.WalkJ * B.Mass * d + mine * Work.Swing;
                        ps.Add(arm); break;
                    }
            }
            return ps;
        }
    }
}
