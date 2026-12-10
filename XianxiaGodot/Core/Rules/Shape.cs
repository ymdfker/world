// 形（阶段 1b-2a）：1 m 细格。一个 10 m 大格第一次被动（挖、堆、放构件）才建出它的 10×10 细格（Patch），之后一直存着。
//   细格地面 = 天然地面 − 挖深 + 堆积厚度。天然地面由大格地势双线性插值得到（与 3D 取高同一做法）。
//   大格地势 = 被动时的地势 + 细格地面相对天然的平均变化；一变就标记要重算流向。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public enum PartKind : byte { None, Wall, Door, Roof, Pillar, Fence, Floor }

    public struct Part
    {
        public PartKind Kind; public Mat M; public float Vol, Wear; public bool Open;
    }

    public sealed class Patch
    {
        public const int N = 10, NN = 100;
        public readonly int Big;
        public float H0;                                            // 被动时的大格地势
        public readonly float[] Nat = new float[NN];                // 天然地面（米）
        public readonly float[] Dug = new float[NN];                // 天然分层被挖掉多深
        public readonly List<(Mat m, float t)>[] Pile = new List<(Mat, float)>[NN];   // 堆上去的料，末尾是最上层
        public readonly Part[] Parts = new Part[NN];
        public readonly float[] Depth = new float[NN];              // 水深（米）
        public readonly int[] Room = new int[NN];
        public float[][] Q;                                         // 细格空气灵气 [五行][细格]                   // 所在屋子编号，0 = 不在屋里
        public Patch(int big) { Big = big; for (int k = 0; k < NN; k++) Pile[k] = new List<(Mat, float)>(); }
        public float PileThick(int k) { float s = 0; foreach (var p in Pile[k]) s += p.t; return s; }
        public float Surface(int k) => Nat[k] - Dug[k] + PileThick(k);
    }

    public sealed partial class Shape
    {
        public const int N = Patch.N;
        public const float A = 1f;                    // 细格面积 m²
        public const float Repose = 0.70f;            // 松散料安息角 35° 的正切：相邻 1 m 的高差上限
        readonly Land _t; readonly Climate _c; readonly Water _w;
        public readonly Dictionary<int, Patch> Patches = new Dictionary<int, Patch>();
        public bool[] Owned;                          // 大格是否有细格（水用，按下标查得快）
        public bool RerouteDirty;
        public float[][] QiField;                     // 大格天地灵气（WorldField.Field），细格之和 = 它
        public Matter Matter;
        public Xianxia.Sense.Signals Signals;         // 2a：改世界时发信号（可空）
        public Climate Climate => _c; public Land Land => _t;
        public readonly Dictionary<int, float> TraceMax = new Dictionary<int, float>();   // 各大格里最显眼的痕迹（大小 × 深浅比，米）：看痕迹时先按它跳过看不见的格（只为省算）
        public readonly Dictionary<int, List<Xianxia.Sense.Trace>> Traces = new Dictionary<int, List<Xianxia.Sense.Trace>>();   // 2a：地面痕迹，按大格存（不为留痕建细格）

        public Shape(Land t, Climate c, Water w) { _t = t; _c = c; _w = w; Owned = new bool[WorldField.GW * WorldField.GH]; }

        public static int FW => WorldField.GW * N;
        public static int FH => WorldField.GH * N;
        public static bool InFine(int fx, int fy) => fx >= 0 && fy >= 0 && fx < FW && fy < FH;
        public static int BigOf(int fx, int fy) => (fy / N) * WorldField.GW + fx / N;
        public static int LocalOf(int fx, int fy) => (fy % N) * N + fx % N;
        public Patch Get(int big) => Patches.TryGetValue(big, out var p) ? p : null;

        // 天然地势：动过的大格用被动时的地势 H0（挖堆只改地面，不改旁边没动的细格的天然地面）
        float NatH(int i) => Owned[i] && Patches.TryGetValue(i, out var p) ? p.H0 : _t.Height[i];

        // 天然地面：大格中心之间双线性插值
        public float NatSample(int fx, int fy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            float gx = (fx + 0.5f) / N - 0.5f, gy = (fy + 0.5f) / N - 0.5f;
            gx = Math.Clamp(gx, 0, W - 1.001f); gy = Math.Clamp(gy, 0, H - 1.001f);
            int x0 = (int)gx, y0 = (int)gy; float tx = gx - x0, ty = gy - y0;
            float a = NatH(y0 * W + x0), b = NatH(y0 * W + x0 + 1), c = NatH((y0 + 1) * W + x0), d = NatH((y0 + 1) * W + x0 + 1);
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }

        public Patch Touch(int big)
        {
            if (Patches.TryGetValue(big, out var p)) return p;
            p = new Patch(big) { H0 = _t.Height[big] };
            int bx = big % WorldField.GW, by = big / WorldField.GW;
            for (int k = 0; k < Patch.NN; k++) p.Nat[k] = NatSample(bx * N + k % N, by * N + k / N);
            // 原有的地表水均匀铺进细格
            if (_w != null && _w.Surf != null && _w.Surf[big] > 0) { float d = _w.Surf[big] / (Patch.NN * A); for (int k = 0; k < Patch.NN; k++) p.Depth[k] = d; }
            InitQ(p);
            Patches[big] = p; Owned[big] = true;
            return p;
        }

        public float SurfaceAt(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy));
            return p != null ? p.Surface(LocalOf(fx, fy)) : NatSample(fx, fy);
        }
        public float NatAt(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy));
            return p != null ? p.Nat[LocalOf(fx, fy)] : NatSample(fx, fy);
        }

        void SyncBig(Patch p)
        {
            float s = 0; for (int k = 0; k < Patch.NN; k++) s += p.Surface(k) - p.Nat[k];
            float h = p.H0 + s / Patch.NN; int b = p.Big;
            if (Math.Abs(_t.Height[b] - h) > 1e-5f) { _t.SetHeight(b % WorldField.GW, b / WorldField.GW, h); RerouteDirty = true; }
        }

        static void Add(Dictionary<Mat, float> d, Mat m, float v) => d[m] = (d.TryGetValue(m, out var o) ? o : 0) + v;

        // 从顶上往下取 depth 深：先取堆上去的，再取天然分层。不塌、不同步（内部用）
        Dictionary<Mat, float> DigRaw(Patch p, int k, float depth, Dictionary<Mat, float> got)
        {
            float left = depth; var pile = p.Pile[k];
            while (left > 1e-6f && pile.Count > 0)
            {
                var (m, th) = pile[pile.Count - 1]; float d = Math.Min(th, left);
                Add(got, m, d * A); left -= d;
                if (th - d <= 1e-6f) pile.RemoveAt(pile.Count - 1); else pile[pile.Count - 1] = (m, th - d);
            }
            if (left > 1e-6f) { Strata.Take(_t, p.Big, p.Dug[k], p.Dug[k] + left, A, got); p.Dug[k] += left; }
            return got;
        }

        void PileRaw(Patch p, int k, Mat m, float vol)
        {
            float th = vol / A; if (th <= 0) return;
            var pile = p.Pile[k];
            if (pile.Count > 0 && pile[pile.Count - 1].m == m) pile[pile.Count - 1] = (m, pile[pile.Count - 1].t + th);
            else pile.Add((m, th));
        }

        // 表层：最上面是什么料、含水（体积比 = 孔隙 × 地下水饱和度；岩为 0）。只读
        public (Mat m, float moist) Top(int fx, int fy)
        {
            int big = BigOf(fx, fy), k = LocalOf(fx, fy); var p = Get(big);
            Mat m = p != null && p.Pile[k].Count > 0 ? p.Pile[k][p.Pile[k].Count - 1].m : Strata.MatAt(_t, big, p?.Dug[k] ?? 0);
            if (!Strata.LooseNatural(m) || _w?.Ground == null) return (m, 0);
            float cap = _w.GroundCap(big);
            return (m, cap > 0 ? Water.Porosity * Math.Clamp(_w.Ground[big] / cap, 0, 1) : 0);
        }

        // 一根细格柱的质量（kg）：从当下地面到天然地面下 bottom 米（堆上去的 + 没挖走的天然分层）。只读，验守恒用
        public double SoilMass(int fx, int fy, float bottom)
        {
            int big = BigOf(fx, fy), k = LocalOf(fx, fy); var p = Get(big); double s = 0;
            if (p != null) foreach (var (m, th) in p.Pile[k]) s += th * A * Matter.BulkDensity(m);
            var got = new Dictionary<Mat, float>(); Strata.Take(_t, big, p?.Dug[k] ?? 0, bottom, A, got);
            foreach (var kv in got) s += kv.Value * Matter.BulkDensity(kv.Key);
            return s;
        }

        // 挖：有构件的格要先拆。返回挖到的料（m³）
        public Dictionary<Mat, float> Dig(int fx, int fy, float depth)
        {
            var got = new Dictionary<Mat, float>();
            if (depth <= 0 || !InFine(fx, fy)) return got;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return got;
            DigRaw(p, k, depth, got);
            Settle(fx, fy);
            return got;
        }

        // 堆：把 vol m³ 的料放到顶上。有构件的格不能堆
        public bool Pile(int fx, int fy, Mat m, float vol)
        {
            if (vol <= 0 || !InFine(fx, fy)) return false;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return false;
            PileRaw(p, k, m, vol);
            Settle(fx, fy);
            return true;
        }

        // 顶上能塌的松散料有多厚：堆上去的全算，再加上还没挖穿的天然土、碎石
        float LooseTop(Patch p, int k) => p.PileThick(k) + Math.Max(0, _t.Soil[p.Big] + Strata.GravelThick(_t, p.Big) - p.Dug[k]);

        // 塌落：相邻细格高差超过「安息角」与「天然坡」中较大的那个，高处顶上的松散料滑一部分到低处，直到稳住。
        //   天然坡本来就稳，不因被动而塌；有构件的格不塌、也不接塌下来的料。
        void Settle(int fx, int fy)
        {
            var q = new Queue<(int, int)>(); q.Enqueue((fx, fy));
            var changed = new HashSet<Patch> { Touch(BigOf(fx, fy)) };
            int guard = 0;
            while (q.Count > 0 && guard++ < 200000)
            {
                var (x, y) = q.Dequeue();
                var p = Get(BigOf(x, y)); if (p == null) continue;
                int k = LocalOf(x, y); if (p.Parts[k].Kind != PartKind.None) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!InFine(nx, ny)) continue;
                    float h = p.Surface(k), hn = SurfaceAt(nx, ny);
                    float limit = Math.Max(Repose, NatAt(x, y) - NatAt(nx, ny));
                    if (h - hn <= limit + 1e-4f) continue;
                    var pn = Touch(BigOf(nx, ny)); int kn = LocalOf(nx, ny);
                    if (pn.Parts[kn].Kind != PartKind.None) continue;
                    float mv = Math.Min(LooseTop(p, k), (h - hn - limit) / 2);
                    if (mv < 1e-4f) continue;
                    var took = DigRaw(p, k, mv, new Dictionary<Mat, float>());
                    foreach (var kv in took) PileRaw(pn, kn, kv.Key, kv.Value);
                    changed.Add(pn);
                    q.Enqueue((nx, ny)); q.Enqueue((x, y));
                }
            }
            foreach (var p in changed) SyncBig(p);
        }
    }
}
