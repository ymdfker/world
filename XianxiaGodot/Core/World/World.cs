// 阶段 4a：主循环。外层按月；月内按片（一时辰，对抗时 1 s）：钟走到哪、天光到哪 → 全体真感知、记、想（并行）→ 行动时钟粗算。
//   月末：人吃身上的（同搭架那一式）→ 天地一月（气候、水、草木与成群小动物、腐烂、灵气，清本月信号）→ 身体一月（人、大兽、生、死）→ 淡忘。
//   不加行为规则：这里只把已有规则按时间串起来。同种子同历史。
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Life;
using Xianxia.Rules;
using Xianxia.Sense;
using Xianxia.Volition;
using B = Xianxia.Body.Body;

namespace Xianxia.Worlds
{
    public sealed partial class World
    {
        public readonly int Seed;
        public WorldField W; public Biota L; public Bodies Bs => L.Beasts;
        public readonly Minds Ms = new Minds(); public Wills Ws;
        public readonly Random R; double U() => R.NextDouble();
        public readonly Dictionary<int, int> Group = new Dictionary<int, int>();   // 人 → 开局哪一群（孩子随母）
        public readonly List<(int x, int y)> Sites = new List<(int, int)>();
        public readonly History H = new History();
        public double Slice = Clock.Shichen;
        public long T0;                                  // 放人的那一月
        public double ThinkSec, ClockSec, MonthSec;      // 耗时账（秒）
        public readonly double[] Prof = new double[8]; public long Percepts, Decides;   // 耗时：0 建表 1 感知 2 记 3 想 4 钟 5 吃/死 6 月末天地 7 月末身体
        public int Slices, FightSlices; public Action<World, double> OnSlice;   // 每片之后（诊断用）
        readonly Dictionary<int, long> _seen = new Dictionary<int, long>();   // 各身体感知到的信号编号
        readonly Dictionary<int, (int blk, long day)> _fseen = new Dictionary<int, (int, long)>();
        readonly Dictionary<int, (int cell, long seq)> _tseen = new Dictionary<int, (int, long)>(); long _day = -1;
        double _lastCoarse = -1e9; public float FightNear = 50; public double FightSlice = 600;
        bool _coarseDue(double now) => now - _lastCoarse >= Slice;            // 对抗再久，其余人也每一时辰照常感知、想一回
        readonly HashSet<int> _dead = new HashSet<int>();
        readonly Dictionary<int, HashSet<int>> _met = new Dictionary<int, HashSet<int>>();   // 群 → 已见过的别群
        readonly HashSet<string> _known = new HashSet<string>();                            // 世上已出现过的做法

        public World(int seed) { Seed = seed; R = new Random(seed); Ws = new Wills(Ms, seed); }

        public IEnumerable<B> People { get { foreach (var b in Bs.All) if (b.Alive && b.Species < 0) yield return b; } }

        // ---------- 一个月 ----------
        public void Month()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long tick = W.Tick; var c = new Clock(W, Bs); _lastCoarse = -1e9;
            var alive = new List<B>(); var wills = new List<Will>();
            while (c.Now < Clock.Month - 1e-9)
            {
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                W.Hour = (float)(c.Now / 3600 % 24);
                alive.Clear(); wills.Clear();
                foreach (var b in Bs.All) if (b.Alive) alive.Add(b);
                // 对抗中（1 s 一片）：只有斗的人和近旁 FightNear 米内的人逐秒感知、想；其余照粗片（信号各记各的看到哪，过后一并收到）
                var fighters = new List<B>();
                foreach (var b in alive) if (Ws.Of(b).Fighting(c.Now)) fighters.Add(b);
                if (fighters.Count > 0 && !_coarseDue(c.Now))
                    alive.RemoveAll(b => { foreach (var f in fighters) { float dx = BodyRules.Mx(b) - BodyRules.Mx(f), dy = BodyRules.My(b) - BodyRules.My(f); if (dx * dx + dy * dy <= FightNear * FightNear) return false; } return true; });
                var things = new Dictionary<int, Thing>(); var held = new Dictionary<int, List<Thing>>();
                Wills.IndexInto(W.Matter, things, held);
                foreach (var b in alive)
                {
                    var w = Ws.Of(b); w.World = W; w.All = Bs; w.Things = things; w.HeldBy = held; w.Given = true;
                    if (b.Species < 0 && w.Around == null) { var bb = b; w.Around = () => Around(bb); }
                    wills.Add(w);
                }
                Prof[0] += t0.Elapsed.TotalSeconds; t0.Restart();
                long last = W.Signals.Last;
                long lastT = Traces.LastSeq; bool day = (long)(c.Now / 86400) != _day; _day = (long)(c.Now / 86400);
                var sc = new Scene(W, Bs.All) { SinceOf = b => _seen.TryGetValue(b.Id, out var v) ? v : 0,
                    TraceSince = b => !day && _tseen.TryGetValue(b.Id, out var v) && v.cell == b.Cell ? v.seq : 0,   // 挪了窝、或新的一天（光变了），痕迹重看一遍
                    FarDue = b => !(_fseen.TryGetValue(b.Id, out var v) && v.blk == FarSight.BlockOf(b.Cell) && v.day == _day) };   // 远看：换了一片地、或新的一天
                var ps = Perception.All(sc, alive);
                foreach (var b in alive) { _seen[b.Id] = last; _tseen[b.Id] = (b.Cell, lastT); if (b.Species < 0 && b.Alive && Organs.Eye(b) > 0) _fseen[b.Id] = (FarSight.BlockOf(b.Cell), _day); }
                if (alive.Count == Bs.All.Count || fighters.Count == 0) _lastCoarse = c.Now;
                Prof[1] += t0.Elapsed.TotalSeconds; t0.Restart();
                foreach (var l in ps) Percepts += l.Count;
                double now = c.Now;
                Par.For(0, wills.Count, i => { var w = wills[i]; w.Look(ps[i], now, tick); w.Feel(); });
                Prof[2] += t0.Elapsed.TotalSeconds; t0.Restart();
                int dec = 0;
                Par.For(0, wills.Count, i => { var w = wills[i]; if (w.Due(now)) { w.Decide(now, tick); System.Threading.Interlocked.Increment(ref dec); } });
                Decides += dec; Prof[3] += t0.Elapsed.TotalSeconds; t0.Restart();
                bool fight = false; foreach (var w in wills) fight |= w.Fighting(now);
                ThinkSec += t0.Elapsed.TotalSeconds; t0.Restart();
                double step = Math.Min(Clock.Month, now + (fight ? FightSlice : Slice)); if (fight) FightSlices++;
                c.RunCoarse(step);   // 4a 全粗算（设计 §2）；对抗时片缩到 FightSlice，逐秒细算留给 4b 观测者附近
                ClockSec += t0.Elapsed.TotalSeconds; Prof[4] += t0.Elapsed.TotalSeconds; t0.Restart(); Slices++;
                // 吃：两岁起把身上的吃到本月至此该吃的量（同搭架的「吃身上的」，按时辰分摊）
                double frac = c.Now / Clock.Month;
                foreach (var b in alive) if (b.Alive && b.Species < 0 && b.Age >= 2) EatHeld(b, (float)frac);
                AfterSlice(tick);
                Prof[5] += t0.Elapsed.TotalSeconds;
                OnSlice?.Invoke(this, c.Now);
            }
            Deeds(tick);
            // 换月：时刻记的是「自本月月初的秒」，新月的钟从 0 起 → 队列、意志、被拉的时刻一并平移 −一月
            foreach (var b in Bs.All) { b.Queue.Shift(Clock.Month); b.Tug.at -= Clock.Month; b.TugFelt -= Clock.Month; }
            Ws.Shift(Clock.Month);
            var t1 = System.Diagnostics.Stopwatch.StartNew();
            W.Step(); Prof[6] += t1.Elapsed.TotalSeconds; t1.Restart();
            BodiesMonth(tick); Prof[7] += t1.Elapsed.TotalSeconds;
            ShowDeadwood();
            Ms.Month(tick);
            W.Tick++;
            MonthSec += sw.Elapsed.TotalSeconds;
            if (People_Any && (W.Tick - T0) % 12 == 0) Snapshot();
        }
        bool People_Any => Group.Count > 0;

        public void Run(int months, Action<World> yearly = null)
        {
            for (int k = 0; k < months; k++) { Month(); if (yearly != null && (W.Tick - T0) % 12 == 0) yearly(this); }
        }

        // 每片之后：死了的兽变尸体（同 Beast.Month 里那一条），死了的人身上东西落地；记死；两群初遇
        void AfterSlice(long tick)
        {
            foreach (var b in Bs.All)
            {
                if (b.Alive || _dead.Contains(b.Id)) continue;
                _dead.Add(b.Id);
                if (b.Species >= 0) { if (b.Mass > 0) Beast.Corpse(b, L); continue; }
                Drop(b); Remains(b);
                H.Add(new Event { Tick = W.Tick, Kind = "死", A = b.Id, B = GroupOf(b.Id), Text = b.Cause });
            }
        }
        // 死了的人也是一具身体变成的东西（同 Beast.Corpse：干物按人体配比，水从海来）
        public double CorpseDry;
        void Remains(B b)
        {
            float m = b.Mass; if (m <= 0) return;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            var t = W.Matter.Make(fx, fy, (Comp.Protein, 0.18f * m), (Comp.Fat, 0.12f * m), (Comp.Mineral, 0.05f * m), (Comp.Water, 0.65f * m));
            W.Water.Sea -= 0.65f * m / 1000; CorpseDry += 0.30 * m;
        }
        void Drop(B b)
        {
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            foreach (var t in W.Matter.All) if (t.At == Where.Body && t.Holder == b.Id) { t.At = Where.Ground; t.Holder = 0; t.Fx = fx; t.Fy = fy; t.Worn = false; }
        }
        public int GroupOf(int id) => Group.TryGetValue(id, out var g) ? g : -1;

        // 本月的「给」与「夺」：信号里东西换手（给 = 从发出者自己手里出去；夺 = 从别人手里到发出者手里）；两群初遇（某人第一次记下别群的人）
        void Deeds(long tick)
        {
            foreach (var s in W.Signals.All())
            {
                var ch = s.What; if (ch == null || ch.Of != Subject.Thing || ch.Prop != "Holder" || s.Src == 0) continue;
                if (!(ch.From is int from) || !(ch.To is int to) || from == 0 || to == 0 || from == to) continue;
                var a = Bs.Get(from); var b = Bs.Get(to); if (a == null || b == null || a.Species >= 0 || b.Species >= 0) continue;
                var t = W.Matter.All.Find(x => x.Id == ch.Id);
                string what = t != null ? ((Comp)Matter.Looks(t)).ToString() : "?";
                bool kin = Ws.Of(a).Relate(b.Id) > 0;
                if (s.Src == from) H.Add(new Event { Tick = tick, Kind = kin ? "给亲" : "给", A = from, B = to, Text = what });
                else if (s.Src == to) H.Add(new Event { Tick = tick, Kind = "夺", A = to, B = from, Text = what });
            }
            foreach (var b in People)
            {
                int g = GroupOf(b.Id); if (g < 0) continue;
                foreach (var f in Ms.Of(b).With("X,Y"))
                {
                    if (f.Of != Subject.Body) continue;
                    int og = GroupOf(f.Id); if (og < 0 || og == g) continue;
                    if (!_met.TryGetValue(g, out var m)) _met[g] = m = new HashSet<int>();
                    if (m.Add(og)) H.Add(new Event { Tick = tick, Kind = "初遇", A = b.Id, B = f.Id, Text = $"{g}见{og}" });
                }
            }
            foreach (var b in People)
                foreach (var r in Ms.Of(b).Recipes)
                    if (_known.Add(r.Key)) H.Add(new Event { Tick = tick, Kind = "新做法", A = b.Id, B = GroupOf(b.Id), Text = r.Key });
        }

        void EatHeld(B b, float frac)
        {
            // 干了活的也要吃回来（Metabolize 把 Worked 并进当月需要）；饿瘦了的、储备没满的也照样吃回来（饿后复食，明尼苏达实验复食期每天吃到 4000–5000 kcal，Keys 1950），
            //   按时辰分摊、胃装得下为止（Into 按 GutRoom 截）。原式只吃到当月需要 → 亏空、储备永远补不回，一个冬天抖掉的就是一路亏到死
            float room = Math.Max(0, BodyRules.ReserveMonths * BodyRules.Need(b) - b.Reserve);
            float need = (BodyRules.Need(b) + b.Deficit + room) * frac + b.Worked;
            var mine = new List<Thing>(); foreach (var t in W.Matter.All) if (t.At == Where.Body && t.Holder == b.Id && !t.Worn && t.Digestible > 0) mine.Add(t);   // 穿着的不当饭吃
            foreach (var t in mine)
            {
                float lack = need - (b.Eaten + b.EatenPro); if (lack <= 1e-4f) break;
                float kg = lack / Math.Max(1e-3f, t.Digestible / t.Mass);
                BodyRules.Eat(b, t, kg, W);
            }
        }

        void BodiesMonth(long tick)
        {
            var list = new List<B>(Bs.All);
            foreach (var b in list)
            {
                if (!b.Alive) continue;
                if (b.Species >= 0)
                {
                    Beast.Month(b, L);
                    if (b.Alive) foreach (var pup in Beast.Breed(b, L, U)) { }
                    if (!b.Alive) _dead.Add(b.Id);   // 老死饿死的兽 Beast.Month 已成尸体
                    continue;
                }
                var kid = BodyRules.Month(b, W, Bs, U);
                if (kid != null)
                {
                    Group[kid.Id] = GroupOf(b.Id);
                    H.Add(new Event { Tick = tick, Kind = "生", A = kid.Id, B = b.Id, Text = GroupOf(b.Id).ToString() });
                }
            }
            AfterSlice(tick);
        }

        // 人近处（看得见地的范围）的格：枯物里的木质显成一抱枯枝（一格一抱；见 Biota.Deadwood）
        void ShowDeadwood()
        {
            var cells = new SortedSet<int>(); int r = Xianxia.Sense.Perception.LandR;
            foreach (var b in People) { int cx = (int)b.X, cy = (int)b.Y; for (int y = cy - r; y <= cy + r; y++) for (int x = cx - r; x <= cx + r; x++) if (WorldField.InMap(x, y)) cells.Add(WorldField.Idx(x, y)); }
            if (cells.Count == 0) return;
            var has = new HashSet<int>();
            foreach (var t in W.Matter.All) if (t.At == Where.Ground && t.C[(int)Comp.Fiber] > 0.5f * t.Dry && t.Dry > 0) has.Add(Shape.BigOf(t.Fx, t.Fy));
            foreach (int i in cells)
            {
                if (has.Contains(i) || !L.Land(i)) continue;
                int fx = (i % WorldField.GW) * Shape.N + (int)(U() * Shape.N), fy = (i / WorldField.GW) * Shape.N + (int)(U() * Shape.N);
                L.Deadwood(i, Math.Clamp(fx, 0, Shape.FW - 1), Math.Clamp(fy, 0, Shape.FH - 1));
            }
        }

        // 周围状态（"旁:…"）：季节、冷热、干湿、水边、有实——身体所在大格此刻的物理量
        public IEnumerable<string> Around(B b)
        {
            int i = b.Cell, m = W.Month; float an = W.Anomaly != null ? W.Anomaly[i] : 0;
            var l = new List<string>(6);
            l.Add(m >= 3 && m <= 5 ? "旁:春" : m >= 6 && m <= 8 ? "旁:夏" : m >= 9 && m <= 11 ? "旁:秋" : "旁:冬");
            float T = W.Climate.Temp(i, m, an), rain = W.Climate.Rain(i, m, an);
            if (T < 10) l.Add("旁:冷"); else if (T > 28) l.Add("旁:热");
            l.Add(rain < 30 ? "旁:干" : "旁:湿");
            float cap = W.Water.GroundCap(i); if (cap > 0 && W.Water.Ground[i] > 0.5f * cap) l.Add("旁:土湿");
            if (W.Water.Surf[i] >= BodyRules.RiverM3) l.Add("旁:水边");
            if (L.Ripe(i) >= Perception.RipeSeen) l.Add("旁:有实");
            return l;
        }
    }
}
