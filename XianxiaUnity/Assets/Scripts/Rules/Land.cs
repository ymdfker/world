// 地形与地质（阶段 1b-1）：地势（米）、南边的海、东西北三面高山、表土厚度、坡度、岩层、断层裂隙。
// 原始地势 BaseHeight、岩层、裂隙都是「种子 + 坐标」的纯函数（与区块生成顺序无关）；
// Height 是原始地势再经河流切口（Carve，非局部）之后的地形：小而浅的洼地被切开排向南海，只留又深又大的洼地成湖。
using System;

namespace Xianxia.Rules
{
    public enum RockKind : byte { Stone, Igneous, Ore }

    public sealed class Land
    {
        public readonly int Seed;
        public float[] BaseHeight, Height, Soil, Slope, Crack;     // 米、米、坡度（高差/水平距离）、裂隙 0–1
        public RockKind[] Rock;
        public Land(int seed) { Seed = seed; }

        // ---------- 物理参数（起调） ----------
        public const float SeaBand = 0.12f;            // 南边海带占地图高度的比例
        public const float RimFrac = 0.08f;            // 东西北三面山脉宽度占地图短边的比例（6–10%）
        public const int RimCellsMax = 100;            // 山脉宽度上限（格）
        public static int RimCells => Math.Clamp((int)(Math.Min(WorldField.GW, WorldField.GH) * RimFrac), 6, RimCellsMax);
        public const int CoastRampMax = 30;            // 海岸到内陆的过渡带上限（格）
        public static int CoastRamp => Math.Clamp(WorldField.GH / 10, 5, CoastRampMax);
        public const float RimPeakMin = 1200, RimPeakMax = 2500;   // 边缘山脉峰高（米）
        public const float InlandRise = 250;           // 区域抬升：越靠近三面山越高，整片大陆向南海倾斜
        public const int FaultCount = 6;               // 断层条数（按 10 km 世界；小世界按面积缩）
        public const float LakeMinDepth = 15, LakeMinArea = 2e6f;  // 洼地够深（米）且够大（平方米）才留成湖，其余被河流切开

        static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

        // 侵蚀前的原始地势（纯函数）。Build 之后的 Height[] 还经过河流切口，见 Carve()。
        public static float HeightAt(int seed, int x, int y)
        {
            int W = WorldField.GW, H = WorldField.GH, S = Math.Min(W, H);
            float hills = 60 + 110 * Noise.Fbm(x / 400f, y / 400f, seed, 5) + 70 * Noise.Fbm(x / 140f, y / 140f, seed + 29, 4);
            float mask = Math.Max(0, Noise.Fbm(x / 700f, y / 700f, seed + 3, 3) + 0.1f) * 2.2f;
            float ridge = Noise.Ridged(x / 260f, y / 260f, seed + 7, 4);
            float mountain = 900 * Math.Max(0, ridge - 0.5f) / 0.5f * Math.Min(1, mask);
            // 区域坡度：离三面山越近越高，离海越远越高
            int d = Math.Min(Math.Min(x, W - 1 - x), H - 1 - y);
            float ks = 0.06f * S;   // 软最小：到三边的距离平滑合成，免得山麓在角上折出 45° 棱线
            float ds = -ks * MathF.Log(MathF.Exp(-x / ks) + MathF.Exp(-(W - 1 - x) / ks) + MathF.Exp(-(H - 1 - y) / ks));
            float coast = H * SeaBand + Math.Min(32f, H * 0.05f) * Noise.Fbm(x / 90f, 0.5f, seed + 11, 3);
            float inland = Math.Clamp((y - coast) / (H - coast), 0, 1);
            int R = RimCells;
            float dw = Math.Max(0, ds) + 1.2f * R * Noise.Fbm(x / 300f, y / 300f, seed + 31, 3);   // 弯曲的山麓线
            float q = Math.Clamp(1 - dw / (0.3f * S), 0, 1);
            float regional = 15 + 380 * inland + InlandRise * q * q;
            // 东西北三面山脉：宽、脊状、内缘参差
            float dn = d + 0.35f * R * Noise.Fbm(x / 160f, y / 160f, seed + 19, 3);
            float env = Smooth(1.15f - dn / R);
            float peak = RimPeakMin + (RimPeakMax - RimPeakMin) * Math.Clamp(0.5f + 1.2f * Noise.Fbm(x / 500f, y / 500f, seed + 23, 2), 0, 1);
            float rim = peak * env * (0.35f + 0.65f * Noise.Ridged(x / 90f, y / 90f, seed + 21, 5));
            float h = regional + hills + Math.Max(mountain, rim);
            // 南边：海岸带往下沉到海平面以下
            if (y < coast) h = Math.Min(h, -10 - (coast - y) * 2);
            else if (y < coast + CoastRamp) h = Math.Min(h, (y - coast) / CoastRamp * h);
            return h;
        }

        public static float CrackAt(int seed, int x, int y)
        {
            int W = WorldField.GW, H = WorldField.GH;
            int n = Math.Max(2, (int)Math.Round(FaultCount * (W * (double)H) / 1e6));
            float best = 0;
            for (int k = 0; k < n; k++)
            {
                float ax = Noise.Rand01(k, 1, seed + 77) * W, ay = Noise.Rand01(k, 2, seed + 77) * H;
                float ang = Noise.Rand01(k, 3, seed + 77) * MathF.PI;
                float dx = MathF.Cos(ang), dy = MathF.Sin(ang);
                float dist = MathF.Abs((x - ax) * dy - (y - ay) * dx);   // 点到直线距离（格）
                best = Math.Max(best, MathF.Exp(-dist * dist / 18f));
            }
            return best;
        }

        public static RockKind RockAt(int seed, int x, int y, float crack)
        {
            if (crack > 0.3f && Noise.Rand01(x / 8, y / 8, seed + 91) < 0.35f) return RockKind.Ore;
            if (Noise.Fbm(x / 300f, y / 300f, seed + 5, 3) > 0.3f) return RockKind.Igneous;
            return RockKind.Stone;
        }

        // 岩层的五行亲近（金木水火土），0–1
        public static float[] RockAffinity(RockKind r) => r switch
        {
            RockKind.Ore => new[] { 0.8f, 0, 0, 0, 0.2f },
            RockKind.Igneous => new[] { 0.05f, 0, 0, 0.7f, 0.2f },
            _ => new[] { 0.05f, 0, 0.05f, 0, 0.3f },
        };

        public void Build()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            BaseHeight = new float[n]; Height = new float[n]; Soil = new float[n]; Slope = new float[n]; Crack = new float[n]; Rock = new RockKind[n];
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++) { int i = y * W + x; BaseHeight[i] = Height[i] = HeightAt(Seed, x, y); Crack[i] = CrackAt(Seed, x, y); Rock[i] = RockAt(Seed, x, y, Crack[i]); }
            });
            Carve(Height, W, H);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float hx = Height[y * W + Math.Min(W - 1, x + 1)] - Height[y * W + Math.Max(0, x - 1)];
                    float hy = Height[Math.Min(H - 1, y + 1) * W + x] - Height[Math.Max(0, y - 1) * W + x];
                    Slope[i] = MathF.Sqrt(hx * hx + hy * hy) / (2 * WorldField.CellMeters);
                    Soil[i] = Height[i] <= 0 ? 0 : Math.Clamp(3f * (1 - Slope[i] / 0.6f), 0.2f, 3f);
                }
        }

        // 河流切口（priority-flood + carving，Barnes 2014 的思路）：从海往内陆按高度扩展；
        // 遇到比出口还低的洼底，就把从它到海的路径往下切成单调下坡（河谷）。只有又深又大的洼地不切，留成湖。
        static readonly int[] OX = { 1, -1, 0, 0, 1, 1, -1, -1 }, OY = { 0, 0, 1, -1, 1, -1, 1, -1 };
        public static void Carve(float[] h, int W, int H)
        {
            int n = W * H;
            // 1. 普通填洼，量出每片洼地的面积与深度
            var fill = new float[n]; var done = new bool[n]; var heap = new MinHeap(n);
            for (int i = 0; i < n; i++) if (h[i] < 0) { fill[i] = h[i]; done[i] = true; heap.Push(i, h[i]); }
            while (heap.Count > 0)
            {
                int c = heap.Pop(), cx = c % W, cy = c / W;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + OX[k], y = cy + OY[k];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (done[j]) continue;
                    done[j] = true; fill[j] = Math.Max(h[j], fill[c]); heap.Push(j, fill[j]);
                }
            }
            var lake = new bool[n]; var comp = new int[n]; var stack = new System.Collections.Generic.List<int>();
            float minCells = Math.Min(LakeMinArea / (WorldField.CellMeters * WorldField.CellMeters), n * 0.01f);
            for (int s = 0; s < n; s++)
            {
                if (comp[s] != 0 || h[s] < 0 || fill[s] <= h[s] + 0.01f) continue;
                stack.Clear(); stack.Add(s); comp[s] = 1; float depth = 0; int area = 0;
                for (int p = 0; p < stack.Count; p++)
                {
                    int c = stack[p], cx = c % W, cy = c / W; area++; depth = Math.Max(depth, fill[c] - h[c]);
                    for (int k = 0; k < 8; k++)
                    {
                        int x = cx + OX[k], y = cy + OY[k];
                        if (x < 0 || y < 0 || x >= W || y >= H) continue;
                        int j = y * W + x;
                        if (comp[j] != 0 || h[j] < 0 || fill[j] <= h[j] + 0.01f || Math.Abs(fill[j] - fill[c]) > 0.01f) continue;
                        comp[j] = 1; stack.Add(j);
                    }
                }
                if (depth > LakeMinDepth && area > minCells) foreach (int c in stack) lake[c] = true;
            }
            // 2. 切口 + 河流下切（stream power，Braun & Willett 2013 的隐式解）：汇水面积越大的河下切越深，
            //    于是干流成谷、支流汇入，坡面上的平行细流被吸进谷里。
            var down = new int[n]; var order = new int[n]; var rank = new int[n]; var acc = new float[n];
            for (int it = 0; it <= ErodeIters; it++)
            {
                int no = CarveFlood(h, W, H, lake, down, order, rank, done, heap);
                if (it == ErodeIters) break;
                for (int k = 0; k < no; k++) acc[order[k]] = WorldField.CellMeters * WorldField.CellMeters;
                for (int k = no - 1; k >= 0; k--) { int i = order[k], d = down[i]; if (d >= 0) acc[d] += acc[i]; }
                for (int k = 0; k < no; k++)
                {
                    int i = order[k], d = down[i];
                    if (d < 0 || lake[i] || h[i] <= h[d]) continue;
                    float dist = (i % W != d % W && i / W != d / W ? 1.4142f : 1) * WorldField.CellMeters;
                    float F = ErodeK * MathF.Sqrt(acc[i]) / dist;
                    h[i] = (h[i] + F * Math.Max(0, h[d])) / (1 + F);
                }
            }
        }
        public const int ErodeIters = 8;
        public const float ErodeK = 0.05f;

        // 从海出发的 priority-flood；遇到洼底（非湖）就沿下游路径切出单调下坡。返回处理顺序（下游在前）。
        static int CarveFlood(float[] h, int W, int H, bool[] lake, int[] down, int[] order, int[] rank, bool[] done, MinHeap heap)
        {
            const float Eps = 0.02f;
            int n = W * H, no = 0; Array.Clear(done, 0, n);
            for (int i = 0; i < n; i++) { down[i] = 0; if (h[i] < 0) { down[i] = -1; done[i] = true; heap.Push(i, h[i]); } }
            while (heap.Count > 0)
            {
                int c = heap.Pop(), cx = c % W, cy = c / W;
                if (down[c] >= 0) { rank[c] = no; order[no++] = c; } else rank[c] = -1;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + OX[k], y = cy + OY[k];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (done[j]) continue;
                    done[j] = true; down[j] = c;
                    if (h[j] <= h[c] && !lake[j])
                    {
                        float lvl = h[j];
                        for (int p = c; p >= 0 && h[p] >= 0 && h[p] >= lvl - Eps * 0.5f && !lake[p]; p = down[p]) { lvl -= Eps; h[p] = Math.Max(0.01f, lvl); if (lvl <= 0.01f) break; }
                    }
                    heap.Push(j, lake[j] ? Math.Max(h[j], h[c]) : h[j]);
                }
            }
            // 下游改取最陡的下坡邻格（只在已处理过的格里挑，保证顺序仍是下游在前）：平坡上不再出平行斜线
            for (int k = 0; k < no; k++)
            {
                int i = order[k], cx = i % W, cy = i / W; float best = -1;
                for (int q = 0; q < 8; q++)
                {
                    int x = cx + OX[q], y = cy + OY[q];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (rank[j] >= k) continue;
                    float sl = (h[i] - h[j]) / (q < 4 ? 1 : 1.4142f);
                    if (sl > best) { best = sl; down[i] = j; }
                }
            }
            return no;
        }

        sealed class MinHeap
        {
            int[] _id; float[] _k; public int Count;
            public MinHeap(int cap) { _id = new int[Math.Max(1, cap)]; _k = new float[Math.Max(1, cap)]; }
            public void Push(int id, float key)
            {
                int i = Count++;
                while (i > 0) { int p = (i - 1) >> 1; if (_k[p] <= key) break; _id[i] = _id[p]; _k[i] = _k[p]; i = p; }
                _id[i] = id; _k[i] = key;
            }
            public int Pop()
            {
                int top = _id[0]; int last = --Count; if (last == 0) return top;
                int id = _id[last]; float key = _k[last]; int i = 0;
                while (true)
                {
                    int l = 2 * i + 1; if (l >= last) break;
                    int r = l + 1; int m = r < last && _k[r] < _k[l] ? r : l;
                    if (_k[m] >= key) break;
                    _id[i] = _id[m]; _k[i] = _k[m]; i = m;
                }
                _id[i] = id; _k[i] = key; return top;
            }
        }

        public bool IsSea(int x, int y) => Height[y * WorldField.GW + x] < 0;

        // 改地势（为 1b-2 挖、堆预备）
        public void SetHeight(int x, int y, float h) { Height[y * WorldField.GW + x] = h; }
    }
}
