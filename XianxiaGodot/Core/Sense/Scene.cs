// 感知（阶段 2a）之场景：一次感知（某一时刻）要读的世界状态——身体按 160 m 分桶；火、气味源；光照（火光受墙、地势遮挡，多处火叠加）、树冠、视线、声路。
//   东西的位置一律取 Matter.Pos：在身上的随持有者走；拿在手里的看得见，收在囊中的看不见（仍有气味）。
//   只读世界；建一次，给许多感知者并行用。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Sense
{
    using Body = Xianxia.Body.Body;

    public struct Smell { public float X, Y, Q; public Body Body; public Thing Thing; public string Prop; }   // 气味源：Q kg/月
    public struct Fire { public Thing T; public float X, Y, K; }   // K = FireK × 可燃料 kg^(2/3)

    // 两点之间的路上有什么
    public struct PathInfo { public bool Ground; public int Walls; public float WallDb; public float Leaf; public bool Built; }   // Built：路上经过动过的大格（构件、挖过的地势会变）

    public sealed class Scene
    {
        // ---------- 物理参数（起调） ----------
        public const float RoofK = 0.1f;        // 屋顶下的天光比例
        public const float FireK = 1.5f;        // 火光：FireK × 可燃料 kg^(2/3) / (距离² + 1)
        public const float ScentBody = 0.002f;  // 活物每 kg 体重的气味源强（每月）
        public const float SmokeK = 0.5f;       // 烟：每 kg^(2/3) 燃料的源强
        public const float AirDb = 0.01f;       // 声音在空气、地面上每米额外衰减 dB
        public const float GroundDb = 15;       // 地势挡住：绕射损失 dB
        public const float WindMs = 3;          // 风速倍数 1 = 3 m/s
        public const float TallPlant = 1.5f;    // 比这高的植物挡视线

        public readonly WorldField W; public readonly Shape S;
        public Func<Body, long> SinceOf;
        public Func<Body, long> TraceSince;     // 各人上次看过的痕迹编号（没挪窝时只看新留的）；null = 全看        // 各人各自上次感知到哪（有则代替 SinceId）
        public long SinceId;                    // 只收编号大于此的信号（主循环按片：上一片感知时的 Signals.Last）；0 = 全收
        public readonly float SkyLight; public readonly int Month;
        public readonly (float dx, float dy) WindDir;
        public readonly List<Fire> Fires = new List<Fire>();
        public readonly List<Smell> Sources = new List<Smell>();
        public readonly Dictionary<int, List<Thing>> InHand = new Dictionary<int, List<Thing>>();   // 持有者 id → 拿在手里（看得见）的东西
        public readonly Dictionary<int, List<Thing>> Carried = new Dictionary<int, List<Thing>>();  // 持有者 id → 身上所有东西（含囊中；只给持有者自己的本体感）
        readonly Dictionary<long, List<Body>> _bodies = new Dictionary<long, List<Body>>();
        readonly Dictionary<long, List<Fire>> _fires = new Dictionary<long, List<Fire>>();
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, float> _fireLit = new System.Collections.Concurrent.ConcurrentDictionary<long, float>();
        readonly float[] _leaf;

        public Scene(WorldField w, IEnumerable<Body> bodies = null)
        {
            W = w; S = w.Shape; Month = w.Month; SkyLight = Sky(w.Hour); WindDir = Climate.WindDir(Month);
            _leaf = new float[WorldField.GW * WorldField.GH]; Array.Fill(_leaf, float.NaN);
            if (bodies != null)
                foreach (var b in bodies)
                {
                    if (!b.Alive) continue;
                    float x = BodyRules.Mx(b), y = BodyRules.My(b);
                    Put(_bodies, x, y, b); MaxBody = Math.Max(MaxBody, Organs.Size(b));
                    Sources.Add(new Smell { X = x, Y = y, Q = ScentBody * b.Mass, Body = b });
                }
            if (w.Matter != null)
                foreach (var t in w.Matter.All)
                {
                    if (t.At == Where.Body) { if (!Carried.TryGetValue(t.Holder, out var cl)) Carried[t.Holder] = cl = new List<Thing>(); cl.Add(t); }
                    if (t.At == Where.Inside || t.Sealed) continue;
                    var (x, y) = w.Matter.Pos(t);
                    bool shown = t.At == Where.Ground || !t.Stowed;
                    if (t.At == Where.Body && shown) { if (!InHand.TryGetValue(t.Holder, out var l)) InHand[t.Holder] = l = new List<Thing>(); l.Add(t); }
                    if (t.Burning)
                    {
                        if (shown) { var f = new Fire { T = t, X = x, Y = y, K = FireK * MathF.Pow(t.FuelMass, 2 / 3f) }; Fires.Add(f); Put(_fires, x, y, f); }
                        Sources.Add(new Smell { X = x, Y = y, Q = SmokeK * MathF.Pow(t.FuelMass, 2 / 3f), Thing = t, Prop = "Burning" });
                    }
                    float rot = Matter.RotRate(t, w.Matter.AirTemp(t, Month));
                    if (rot > 1e-4f) Sources.Add(new Smell { X = x, Y = y, Q = rot, Thing = t, Prop = "C" });
                }
            // 找候选用的最亮处估计：天光 + 每处火 1 m 外、加上附近别的火照到那里的光，取最大
            float m = 0;
            foreach (var f in Fires)
            {
                float l = f.K / 2; var nb = new List<Fire>(); Near(_fires, f.X, f.Y, FireReach(f.K), nb);
                foreach (var o in nb) if (o.T != f.T) { float dx = o.X - f.X, dy = o.Y - f.Y; l += o.K / (dx * dx + dy * dy + 1); }
                m = Math.Max(m, l);
            }
            MaxLight = SkyLight + m;
        }

        internal static void Put<TV>(Dictionary<long, List<TV>> d, float x, float y, TV v)
        {
            long k = Signals.Key((int)MathF.Floor(x / Signals.Bucket), (int)MathF.Floor(y / Signals.Bucket));
            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<TV>(); l.Add(v);
        }
        internal static void Near<TV>(Dictionary<long, List<TV>> d, float x, float y, float r, List<TV> into)
        {
            int x0 = (int)MathF.Floor((x - r) / Signals.Bucket), x1 = (int)MathF.Floor((x + r) / Signals.Bucket);
            int y0 = (int)MathF.Floor((y - r) / Signals.Bucket), y1 = (int)MathF.Floor((y + r) / Signals.Bucket);
            for (int by = y0; by <= y1; by++) for (int bx = x0; bx <= x1; bx++) if (d.TryGetValue(Signals.Key(bx, by), out var l)) into.AddRange(l);
        }
        public void BodiesNear(float x, float y, float r, List<Body> into) => Near(_bodies, x, y, r, into);
        // 当地风速（m/s）
        public float Wind(float x, float y) => WindMs * Math.Max(0.1f, W.Climate != null && Shape.InFine((int)x, (int)y) ? W.Climate.WindSpeed(Shape.BigOf((int)x, (int)y), Month) : 1);

        // ---------- 光 ----------
        // 天光：太阳在地平线上按高度角，下去了剩星月光
        public static float Sky(float hour)
        {
            float s = MathF.Sin(MathF.PI * (hour - 6) / 12);
            return s > 0 ? Math.Min(1, 0.02f + 3 * s) : 0.01f;
        }
        // 火光照得到多远：亮度降到星月光的 1/100 以下就不计（比任何眼睛能借的光都弱）
        static float FireReach(float k) => MathF.Sqrt(k / (Sky(0) * 0.01f));
        // (x, y) 米处的光：天光 × 树冠透光 × 屋顶 + 各处火光之和（每处火到这里的路上被地势、实心构件挡住就照不到，穿树叶按叶量减弱——与看同一条视线）
        public float LightAt(float x, float y)
        {
            int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
            float l = SkyLight;
            if (Shape.InFine(fx, fy))
            {
                l *= MathF.Exp(-Canopy(Shape.BigOf(fx, fy)));
                if (S != null && S.RoomAt(fx, fy) > 0) l *= RoofK;
            }
            if (Fires.Count > 0) l += FireLight(fx, fy);
            return l;
        }
        // 光至少要 need 才有用（看得见的门槛）：先用不算遮挡的上界（天光 + 各火 K/(d²+1)）判，过不了门槛就不去逐火算视线（结果与 LightAt 判门槛相同，只为省算）
        public float LightAt(float x, float y, float need)
        {
            if (Fires.Count == 0) return LightAt(x, y);
            int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
            float l = SkyLight;
            if (Shape.InFine(fx, fy))
            {
                l *= MathF.Exp(-Canopy(Shape.BigOf(fx, fy)));
                if (S != null && S.RoomAt(fx, fy) > 0) l *= RoofK;
            }
            if (l + (MaxLight - SkyLight) < need) return l + (MaxLight - SkyLight);
            long key = ((long)fy << 32) | (uint)fx;
            if (_fireLit.TryGetValue(key, out float v)) return l + v;
            float cx = fx + 0.5f, cy = fy + 0.5f, up = 0;
            foreach (var f in Fires) { float dx = f.X - cx, dy = f.Y - cy, d2 = dx * dx + dy * dy; if (d2 <= FireReach(f.K) * FireReach(f.K)) up += f.K / (d2 + 1); }
            if (l + up < need) return l + up;
            return l + FireLight(fx, fy);
        }
        // 某细格（中心、离地 1 m）收到的火光，按细格缓存（同一场景里许多感知者共用）
        float FireLight(int fx, int fy)
        {
            long key = ((long)fy << 32) | (uint)fx;
            if (_fireLit.TryGetValue(key, out float v)) return v;
            float x = fx + 0.5f, y = fy + 0.5f, z = Ground(x, y) + 1, l = 0;
            var nb = new List<Fire>(); Near(_fires, x, y, _fireReachMax, nb);
            foreach (var f in nb)
            {
                float dx = f.X - x, dy = f.Y - y, d2 = dx * dx + dy * dy, e = f.K / (d2 + 1);
                if (d2 > FireReach(f.K) * FireReach(f.K)) continue;
                if ((int)MathF.Floor(f.X) != fx || (int)MathF.Floor(f.Y) != fy) e *= Through(f, fx, fy, x, y, z);
                l += e;
            }
            _fireLit[key] = l; return l;
        }
        // 火到这格的透光（0 = 挡住，否则 exp(−叶)）：只随地势、树叶（按月）、构件变，与火多旺无关 → 跨片缓存（一片一个 Scene，原先每片每格对每处火重算视线）；
        //   路上经过动过的大格（会盖墙、挖地）不缓存
        sealed class SightCache { public long Tick = long.MinValue; public readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int, int, int, int), float> M = new System.Collections.Concurrent.ConcurrentDictionary<(int, int, int, int, int), float>(); }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldField, SightCache> _sight = new System.Runtime.CompilerServices.ConditionalWeakTable<WorldField, SightCache>();
        SightCache _sc;
        float Through(Fire f, int fx, int fy, float x, float y, float z)
        {
            if (_sc == null) { var c = _sight.GetValue(W, _ => new SightCache()); lock (c) if (c.Tick != W.Tick) { c.M.Clear(); c.Tick = W.Tick; } _sc = c; }
            var key = (f.T.Id, BitConverter.SingleToInt32Bits(f.X), BitConverter.SingleToInt32Bits(f.Y), fx, fy);   // 火的确切位置（拿在手里的火会动）
            if (_sc.M.TryGetValue(key, out float k)) return k;
            var p = Path(f.X, f.Y, Ground(f.X, f.Y) + 0.5f, x, y, z);
            k = p.Ground || p.Walls > 0 ? 0 : MathF.Exp(-p.Leaf);
            if (!p.Built) _sc.M[key] = k;
            return k;
        }
        float _fireReachMax => _frm ??= ComputeReach(); float? _frm;
        float ComputeReach() { float r = 0; foreach (var f in Fires) r = Math.Max(r, FireReach(f.K)); return r; }
        // 站在 (mx, my) 的人、眼力 × 对象大小 = k：多远之外一定看不见。离我 d 的一点，光至多 天光 + Σ 火 K/((火距我 − d)⁺² + 1)（每处火离那点至少这么远）；
        //   看得见要 d ≤ k × 光(d)。从全图最亮的估计 k × MaxLight 往下迭代到最大的不动点（光随 d 增，单调收敛，仍是上界）。
        //   原先一律用全图最亮处（一处火旁）的光定范围：夜里点了火，全图每个人都把全图的身体、痕迹当候选逐个算视线（性能·4a·7 有火后 7→17 s）
        public float SeeRange(float mx, float my, float k)
        {
            float r = k * MaxLight; if (Fires.Count == 0) return r;
            for (int it = 0; it < 12; it++)
            {
                float l = SkyLight;
                foreach (var f in Fires) { float D = MathF.Sqrt((f.X - mx) * (f.X - mx) + (f.Y - my) * (f.Y - my)), g = Math.Max(0, D - r); l += f.K / (g * g + 1); }
                float r2 = Math.Min(r, k * l); if (r - r2 < 0.01f * r) { r = r2; break; }
                r = r2;
            }
            return r;
        }
        public Func<Body, bool> FarDue;   // 远看该不该再看一遍（驱动给；空 = 不远看）
        public float MaxLight;   // 找候选用的最亮处估计（含多处火叠加）
        public float MaxBody = 0.1f;   // 场景里最大的身体（米），定找候选的范围

        // 高过人眼的植物的叶量（Biota 遮光同一算法 LeafK × 干重 / 面积）
        float Leaf(int big)
        {
            float v = _leaf[big]; if (!float.IsNaN(v)) return v;
            float k = 0; var L = W.Biota;
            if (L != null) for (int s = 0; s < Xianxia.Life.Biota.NS; s++) { var sp = Xianxia.Life.Biota.Sp[s]; if (sp.Plant && sp.Height > TallPlant) k += sp.LeafK * L.Mass[s][big] / Xianxia.Life.Biota.Area; }
            _leaf[big] = k; return k;
        }
        public float Canopy(int big) => Leaf(big);

        public float Ground(float x, float y) => S != null ? S.SurfaceAt(Math.Clamp((int)MathF.Floor(x), 0, Shape.FW - 1), Math.Clamp((int)MathF.Floor(y), 0, Shape.FH - 1)) : 0;

        // 从 (ax, ay, az) 到 (bx, by, bz)（米，z 为绝对高度）：地势挡没挡、穿过几格实心构件、累计多少 dB、穿过多少树叶（叶量 × 格数）
        public PathInfo Path(float ax, float ay, float az, float bx, float by, float bz)
        {
            var r = new PathInfo();
            float dx = bx - ax, dy = by - ay, d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < 1e-3f) return r;
            // 走一遍：动过的大格里 0.5 m 一步（查构件），别处 5 m 一步（地势、树叶都按大格变）；地势至多查约 64 处
            int sx = (int)MathF.Floor(ax), sy = (int)MathF.Floor(ay), ex = (int)MathF.Floor(bx), ey = (int)MathF.Floor(by);
            int lx = sx, ly = sy; float gStep = Math.Max(1, d / 64), nextG = gStep, t = 0;
            while (true)
            {
                float x0 = ax + dx * t / d, y0 = ay + dy * t / d;
                int cx = (int)MathF.Floor(x0), cy = (int)MathF.Floor(y0);
                bool owned = S != null && Shape.InFine(cx, cy) && S.Owned[Shape.BigOf(cx, cy)]; if (owned) r.Built = true;
                float step = owned ? 0.5f : 5f;
                t += step; if (t >= d) break;
                float f = t / d, x = ax + dx * f, y = ay + dy * f;
                int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
                if (!Shape.InFine(fx, fy)) continue;
                int big = Shape.BigOf(fx, fy);
                r.Leaf += Leaf(big) * step / WorldField.CellMeters;
                bool newCell = fx != lx || fy != ly; lx = fx; ly = fy;
                bool end = (fx == sx && fy == sy) || (fx == ex && fy == ey);
                if (newCell && !end && S != null && S.Owned[big])
                {
                    var p = S.PartAt(fx, fy);
                    if (Shape.Solid(p)) { r.Walls++; r.WallDb += Shape.WallDb(p); }
                }
                if (!r.Ground && t >= nextG && !end) { nextG += gStep; if (Ground(x, y) > az + (bz - az) * f) r.Ground = true; }
            }
            return r;
        }
    }
}
