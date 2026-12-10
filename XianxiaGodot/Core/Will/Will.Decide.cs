// 意之何时想、怎么定：队列空、被打断、长事回看、对抗中每小步重选
using System;
using System.Linq;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using A = Xianxia.Act.Act;

namespace Xianxia.Volition
{
    public static class Prof
    {   // 想事分段耗时（诊断）：0 备 1 吃的方案 2 别的做法 3 喝睡穿 4 威胁 5 说话 6 喂哭 7 打分
        public static readonly long[] T = new long[10];
        public static void Add(int k, ref long t0) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); System.Threading.Interlocked.Add(ref T[k], t - t0); t0 = t; }
        public static string Text() => string.Join(" ", System.Linq.Enumerable.Range(0, 10).Select(k => $"{k}:{T[k] / (double)System.Diagnostics.Stopwatch.Frequency:F1}"));
    }
    public sealed partial class Will
    {
        public double Started;                 // 当前方案开始的时刻（回看用）
        public double Fight = -1;              // 最近一次对抗的时刻（30 s 内算在对抗中）
        public bool Rethink;                   // 被打断待重想
        public float Current, CurThreat;       // 手上方案的分、其中的威胁项
        public readonly List<(int who, Offer o)> Heard = new List<(int, Offer)>();   // 听到对我说的提议
        public const double FightSec = 30;
        public Func<IEnumerable<string>> Around;   // 周围状态（"旁:干" 等），由驱动按所处给；记做法的在场条件用
        public bool Fighting(double now) => Fight >= 0 && now - Fight < FightSec;
        public bool Due(double now) => B.Queue.Count == 0 || Rethink || !B.Asleep && now - Started >= P.Review || Fighting(now);   // 睡着不回看（被弄醒才想）

        // 感知：记下；要紧的、冲我来的就重想
        public void Look(List<Percept> ps, double now, long tick)
        {
            M.Take(ps, Mx, My, (int)B.Age, tick, Around?.Invoke(), tick * (double)Air.SecPerMonth + now);
            if (M.Peak >= P.Interrupt) Rethink = true;
            foreach (var p in ps)
            {
                if (p.Said is Offer o && p.Who != 0 && p.Who != B.Id && (o.To == 0 || o.To == B.Id)) { Heard.Add((p.Who, o)); Rethink = true; }
                if (p.By == Channel.Self && p.What != null && p.What.Of == Subject.Body && p.What.Id == B.Id)
                {
                    if (p.What.Prop == "Tug" && p.What.To is int by && by != 0) { TugBy = by; Fight = now; Rethink = true; }
                    if (p.What.Prop == "XueHurt" && p.What.To is float h) { if (h > _hurt + 1e-4f) { Fight = now; Rethink = true; } _hurt = h; }
                }
                if (p.Body && p.Who != 0 && p.Who != B.Id && ThreatOf(p.Who, tick) > P.Stick) Rethink = true;
            }
        }
        float _hurt; public int TugBy;
        HashSet<int> _held;
        // 本体感：身上多了东西（有人给、拉到手）也是一次打断
        public void Feel()
        {
            var now = new HashSet<int>(); foreach (var t in Held()) now.Add(t.Id);
            if (_held != null) foreach (var id in now) if (!_held.Contains(id)) { Rethink = true; break; }
            _held = now;
        }

        // 决定：候选 = 倒推出的方案 + 歇 + 应对威胁 + 说话；新方案明显好过手上的才清队
        public void Decide(double now, long tick)
        {
            var pick = Choose(now, tick, out _);
            if (pick == null) return;
            if (B.Queue.Count > 0)
            {
                var keep = new Plan { Keep = true }; foreach (var a in B.Queue.Items) keep.Acts.Add(a);
                float ks = Current + CurThreat - P.Wt[0] * ThreatRisk(keep);
                if (pick.Score <= ks + P.Stick) { Started = now; Rethink = false; Heard.Clear(); return; }
            }
            if (SameAsQueue(pick)) { Current = pick.Score; CurThreat = pick.Threat; Started = now; Rethink = false; Heard.Clear(); return; }   // 想来想去还是手上这件：接着做，不从头再来
            B.Queue = new Queue(); foreach (var a in pick.Acts) B.Queue.Add(a); B.Asleep = false;   // 换了事做：不再睡
            Current = pick.Score; CurThreat = pick.Threat; Started = now; Rethink = false; Heard.Clear();
            Chose(pick, now);
        }
        bool SameAsQueue(Plan p)
        {
            if (p.Acts.Count != B.Queue.Count || p.Acts.Count == 0) return false;
            int i = 0; foreach (var a in B.Queue.Items) { var b = p.Acts[i++]; if (a.Verb != b.Verb || a.Target != b.Target || a.Other != b.Other || a.Prey != b.Prey || a.Fx != b.Fx || a.Fy != b.Fy || !a.Push.Same(b.Push) || (a.Verb == Verb.Walk && (a.X != b.X || a.Y != b.Y))) return false; }
            return true;
        }
        // 挑：候选 = 歇 + 倒推出的 + 闲时练记得的别的做法 + 应对威胁 + 说话 + 喂血亲、哭（drop：调用方不能做的）；打分取高（不排队）
        public Plan Choose(double now, long tick, out bool urgent, Predicate<Plan> drop = null)
        {
            if (!Given) Things = null;
            long _t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            _now = now; _stale = true; Prep(tick); Outcome();
            Prof.Add(0, ref _t0);
            var v = _v; var stock = _stock;
            var u = Usable(v, stock, P.MaxKeep); var ve = v; ve.R += u.E; ve.Pr += u.P; ve.Ext = StayThreat();
            urgent = Vital.Risk(ve, P.Horizon) > P.Urgent || Fighting(now);
            int depth = urgent ? Math.Min(1, P.Depth) : P.Depth;
            var ps = new List<Plan> { Rest() };
            if (Vital.Starve(ve, P.MaxKeep) + Vital.ProtLack(ve, P.MaxKeep) > 0 || KinShort(tick)) ps.AddRange(Chain.Plans(this, Goal.Eat, depth, P.Cands, tick));
            Prof.Add(B.Species < 0 ? 1 : 8, ref _t0);
            {   // 记得的别的做法（非吃的）：值按结果的物理好处（StateGain）；闲时也顺带练手
                HashSet<string> done = null;
                foreach (var r in M.Recipes)
                    if (!FoodOutcome(r.Outcome) && (done ??= new HashSet<string>()).Add(r.Outcome))
                        ps.AddRange(Chain.Plans(this, new Goal(r.Outcome), 1, 2, tick));
            }
            Prof.Add(2, ref _t0);
            ps.AddRange(Chain.Drinks(this, v, tick));   // 统一身体：一切身体都失水、都要喝
            var sl = SleepPlan(); if (sl != null) ps.Add(sl);
            if (B.Species < 0) ps.AddRange(Wears());
            Prof.Add(3, ref _t0);
            ps.AddRange(Threats(now, tick));
            Prof.Add(4, ref _t0);
            ps.AddRange(P.Speaks ? Speech.Plans(this, tick) : Speech.Mating(this, tick));
            Prof.Add(5, ref _t0);
            ps.AddRange(Feeds(tick)); { var cry = Cry(tick); if (cry != null) ps.Add(cry); }   // 喂奶、喂食、哭：读身体（有没有奶、身上有没有吃的），不分物种
            Prof.Add(6, ref _t0);
            if (drop != null) ps.RemoveAll(drop);
            foreach (var p in ps) p.Score = Predict.Score(this, p, v, stock, tick);
            Prof.Add(7, ref _t0);
            return Predict.Pick(this, ps, !urgent);
        }
        // 做法的结果是「手里有了能吃的」
        public bool FoodOutcome(string o) => o.StartsWith("持:") && Enum.TryParse<Comp>(o.Substring(2), out var c) && Edible(c) > 0;
        // 歇：不做事等一阵（缺啥都不缺时它就是最高分：耗时 0 体力 0）
        Plan Rest() { var p = new Plan(); p.Acts.Add(new A { Verb = Verb.Wait, Sec = P.Review }); return p; }
    }
}
