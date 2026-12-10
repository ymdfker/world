// 动作之时间：世界一张事件表（按时刻排），每个身体做完一件进表一次。
//   细算：逐个事件推进，快过程（磨的升温、火）在有人处按小步长算。粗算：一串相同动作合成一笔，代同一解析解。
//   流速不进规则：玩家附近细算、快进或没人看粗算，由调用方选。
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Rules;

namespace Xianxia.Act
{
    public sealed partial class Clock
    {
        public const double Month = Xianxia.Sense.Air.SecPerMonth, Shichen = 7200;
        public const double FineDt = 1;     // 快过程小步长（秒）
        public readonly WorldField W; public readonly Bodies B;
        public double Now;                  // 自本月月初的秒；推进中指着正在做的事的时刻
        public double BodyHeat, WorkDone;   // 账：体热（J）、机械功（J）
        readonly Dictionary<int, double> _synced = new Dictionary<int, double>();   // 各身体体力已推到的时刻
        public Clock(WorldField w, Bodies b) { W = w; B = b; }

        public void RunFine(double until) => Run(until, false);
        public void RunCoarse(double until) => Run(until, true);

        // 身体 b 的体力从上次推到的时刻空着歇到 t
        public void Sync(Xianxia.Body.Body b, double t)
        {
            double s = _synced.TryGetValue(b.Id, out var v) ? v : Now;
            if (t > s) { Stamina.Idle(b, t - s); BodyRules.Flush(b, W); }
            _synced[b.Id] = Math.Max(s, t);
        }
        public void Synced(Xianxia.Body.Body b, double t) => _synced[b.Id] = t;

        internal System.Collections.Generic.Dictionary<int, float> Carry;   // 本次推进的负重表（Verbs.Load）
        internal readonly HashSet<int> Dirty = new HashSet<int>();         // 东西换过手、负重要重数的身体
        void Run(double until, bool coarse)
        {
            Carry = null; Dirty.Clear();
            var pq = new PriorityQueue<Xianxia.Body.Body, double>();
            // 粗算一笔不跨过 until：跨界的那几件留到下次，与细算停在同一处
            void Next(Xianxia.Body.Body b)
            {
                if (!b.Alive || b.Queue.Count == 0) return;
                var q = b.Queue;
                if (!q.Begun) { q.Start = Math.Max(Now, q.Done); Verbs.Begin(this, b, q.Head, q.Start); }   // 队首此刻开工
                q.Batch = coarse ? Math.Max(1, Math.Min(q.Run(), q.Head.Sec > 0 ? (int)Math.Min(int.MaxValue, Math.Floor((until - q.Start) / q.Head.Sec)) : int.MaxValue)) : 1;   // 排进表时定下这一笔几件
                pq.Enqueue(b, q.Start + q.Head.Sec * q.Batch);
            }
            var ix = new BodyRules.EnvIndex(W);
            foreach (var b in B.All) b.Env = BodyRules.EnvOf(b, W, ix);
            // 队首还没开工的（上回想事换了方案、手上那件半途作罢）：作罢那件到此刻之间身体照样过日子（失水、耗能），先歇到 Now。
            //   原先只在一件做完时才补这段空档 → 每片都换方案的人（对抗近旁每片都想）身体时间冻住，过后一次补几百小时
            foreach (var b in B.All) { if (!_synced.ContainsKey(b.Id)) _synced[b.Id] = Now; else if (b.Alive && !b.Queue.Begun) Sync(b, Now); Next(b); }
            while (pq.TryPeek(out var b, out double t) && t <= until)
            {
                pq.Dequeue();
                double t0 = b.Queue.Start;
                int n = b.Queue.Batch;
                Sync(b, t0);   // 上一件做完到这件开始之间的空档：歇着
                Now = t0;      // 做事时钟指着这件开工的时刻（熟练的折算等读它）
                // 做 n 件相同的队首（细算 n = 1）；Do 自己出队，中止时可能往队首插「歇」
                var vb = b.Queue.Head.Verb;
                double used = Verbs.Do(this, b, b.Queue.Head, n, t0, coarse);
                if (vb != Verb.Walk && vb != Verb.Wait && vb != Verb.Sleep && vb != Verb.Eat && vb != Verb.Drink && vb != Verb.Speak) ix = new BodyRules.EnvIndex(W);   // 东西可能换了手、穿脱、着了：重建
                b.Env = BodyRules.EnvOf(b, W, ix); BodyRules.Flush(b, W);   // 做完：环境可能变了（走、穿、靠火）
                b.Queue.Done = t0 + used; b.Queue.Start = Queue.NotYet; Synced(b, b.Queue.Done);
                Next(b);
            }
            Now = until;
            foreach (var b in B.All) if (b.Alive && b.Queue.Count == 0) Sync(b, until);
            // 睡、歇、走这类可分的长事跨过 until：把做到 until 的那段先算上（睡着的就是真睡了这么久），余下的留在队首接着做；
            //   这样中途被叫醒、或想事换了方案，已睡的照样算数（原先一件长觉要整件做完才记，被换掉就白等、困照涨）
            foreach (var b in B.All)
            {
                if (!b.Alive || b.Queue.Count == 0) continue;
                var q = b.Queue; var a = q.Head;
                if (!q.Begun || q.Start >= until || a.Verb != Verb.Sleep && a.Verb != Verb.Walk) continue;
                Sync(b, q.Start);
                if (a.Verb == Verb.Walk)
                {   // 走在半路：挪到此刻该在的那一点，余下的路留在队首接着走（别人这会儿看见、够得着的是路上的他）
                    Now = until; Verbs.WalkPart(this, b, a, until - q.Start); BodyRules.Flush(b, W); Synced(b, until);
                    continue;
                }
                if (a.Verb == Verb.Sleep && !b.Asleep) { q.Drop(1); q.Done = q.Start; q.Start = Queue.NotYet; Synced(b, q.Done); Sync(b, until); continue; }   // 已被弄醒：这觉到此为止
                double dt = Math.Min(until - q.Start, a.Sec);
                Stamina.Idle(b, dt); BodyRules.Flush(b, W);
                a.Sec -= dt; q.Start += dt; Synced(b, q.Start);
                if (a.Sec <= 1e-9) { if (a.Verb == Verb.Sleep) b.Asleep = false; q.Drop(1); q.Done = q.Start; q.Start = Queue.NotYet; }
            }
        }
    }
}
