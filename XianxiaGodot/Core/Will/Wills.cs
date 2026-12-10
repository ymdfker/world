// 全体的意 + 驱动：按片交替「感知 → 记 → 要不要重想 → 决定 → 钟推进」；有对抗时片长缩到 1 s
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public sealed class Wills
    {
        public readonly Minds Ms; readonly int _seed;
        readonly Dictionary<int, Will> _w = new Dictionary<int, Will>();
        public Wills(Minds ms, int seed = 1) { Ms = ms; _seed = seed; }
        public void Shift(double dt) { foreach (var w in _w.Values) w.Shift(dt); }
        public Will Of(B b) { if (!_w.TryGetValue(b.Id, out var w)) _w[b.Id] = w = new Will(b, Ms.Of(b), WillParams.For(b), _seed); return w; }

        // 一张东西表：编号 → 东西；持有者 → 身上的东西
        public static void IndexInto(Matter m, Dictionary<int, Thing> things, Dictionary<int, List<Thing>> held)
        {
            foreach (var t in m.All)
            {
                things[t.Id] = t;
                if (t.At == Where.Body && t.Holder != 0) { if (!held.TryGetValue(t.Holder, out var l)) held[t.Holder] = l = new List<Thing>(); l.Add(t); }
            }
        }

        // sense：给每个身体本片的感知（null = 不感知，只靠已有记忆，各人并行想）；fine：细算 / 粗算
        public double Spent;           // 想（建表、感知记下、决定）累计用的秒
        public void Run(Clock c, double until, double slice, bool fine, Func<B, List<Percept>> sense = null)
        {
            long tick = c.W?.Tick ?? 0;
            var ws = new List<Will>();
            while (c.Now < until - 1e-9)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var things = new Dictionary<int, Thing>(); var held = new Dictionary<int, List<Thing>>();
                if (c.W?.Matter != null) IndexInto(c.W.Matter, things, held);
                ws.Clear();
                foreach (var b in c.B.All)
                {
                    if (!b.Alive) continue;
                    var w = Of(b); w.World = c.W; w.All = c.B; w.Things = things; w.HeldBy = held; w.Given = true; ws.Add(w);
                }
                double now = c.Now;
                if (sense == null) Par.For(0, ws.Count, i => { var w = ws[i]; w.Feel(); if (w.Due(now)) w.Decide(now, tick); });
                else
                    foreach (var w in ws)
                    {
                        var ps = sense(w.B);
                        if (ps != null && ps.Count > 0) w.Look(ps, now, tick);
                        w.Feel();
                        if (w.Due(now)) w.Decide(now, tick);
                    }
                Spent += sw.Elapsed.TotalSeconds;
                bool fight = false; foreach (var w in ws) fight |= w.Fighting(now);
                double step = Math.Min(until, now + (fight ? Clock.FineDt : slice));
                if (fine || fight) c.RunFine(step); else c.RunCoarse(step);
            }
        }
    }
}
