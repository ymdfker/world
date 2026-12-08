// 地形与地质：多噪声开天（大陆度/侵蚀度/峰谷/细节 → 分段折线 → 地势，外圈是海）、表土厚度、坡度、岩层、断层裂隙。
// 原始地势 BaseHeight、岩层、裂隙都是「种子 + 坐标」的纯函数（与区块生成顺序无关）；
// Height 是原始地势再经河流切口（Carve，非局部）之后的地形：小而浅的洼地被切开排向海（任意一边），只留又深又大的洼地成湖。
using System;

namespace Xianxia.Rules
{
    public enum RockKind : byte { Stone, Igneous, Ore }

    public sealed class Land
    {
        public readonly int Seed;
        public float[] BaseHeight, Height, Soil, Slope, Crack, Lake;     // 米、米、坡度（高差/水平距离）、裂隙 0–1、留成湖的洼地格（1）
        public RockKind[] Rock;
        public Land(int seed) { Seed = seed; }

        // ---------- 物理参数（起调） ----------
        public const int FaultCount = 6;               // 断层条数（按 10 km 世界；小世界按面积缩）
        public const float LakeMinDepth = 15, LakeMinArea = 2e6f;  // 洼地够深（米）且够大（平方米）才留成湖，其余被河流切开

        // ---------- 多噪声开天：四张噪声图 → 分段线性折线 → 高度（参数表） ----------
        // 波长（格）：大世界取绝对值；小世界按短边比例缩，免得整张图只落在一个噪声值上
        public const float ContWave = 300, ContWaveFrac = 0.4f;     // 大陆度 C：低频（10 km 世界里约三个波长：几块大陆/大岛隔着真海）（小世界里一张图要横跨约三个波长，海陆才有形）
        public const float ContWarp = 0.35f;                         // 域扭曲：海岸弯曲
        public static readonly float[] ContAmps = { 1, 1, 1.5f, 1.5f, 1, 1, 1 };   // 大陆度各八度振幅（首项为最低频 = ContWave）
        public static readonly float[] ErosAmps = { 1, 1, 0.5f };
        public const float ErosWave = 800, ErosWaveFrac = 0.35f, ErosGain = 1.4f;    // 侵蚀度 E：中频
        public const float PeakWave = 260, PeakWaveFrac = 0.52f;    // 峰谷 PV：脊状
        public const float DetailWave = 40, DetailAmp = 20;         // 细节 D：高频小起伏（米）；平缓处（起伏幅度小）按比例减到两成
        public const float ContBias = 0.12f;                        // 大陆度整体偏移：调陆地占比
        public const float CoastWave = 48, CoastMinCells = 3, CoastJag = 0.6f;   // 海岸细节层：波长（格）、最细一层（格）、振幅
        public const float EdgeBandFrac = 0.2f, EdgeBandMin = 8;   // 近边压低区宽度（短边比例，至少几格）：从这里起缓缓往海压
        public const float EdgeDrop = 2.5f;                          // 贴边处压低量（够把任何大陆度压成海）
        public const float EdgeWarp = 0.9f, EdgeWarpWaveFrac = 0.1f; // 离边距离被噪声扭曲（±比例、波长）：海带内沿参差，海岸形状交给大陆度自己
        public const float PlateauHeight = 1400, PlateauWaveK = 1.3f, PlateauAt = 0.12f, PlateauErosMax = 0.15f;   // 高原：抬升（米）、波长（×峰谷波长）、噪声阈值、侵蚀度上限
        public const float PeakReliefMin = 0.5f;    // 起伏最多压到一半：小世界也得有够高的山（冷、挡风）
        public const float ReliefRefCells = 500, ReliefMin = 0.5f;  // 小世界（短边 < 500 格）波长被压短：起伏按峰谷波长的压缩比、基准按 短边/500 一并压低，坡度不因世界小而变陡
        // Spline_C：大陆度 → 基准高度（米）
        public static readonly float[] ContX = { -2.5f, -0.6f, -0.3f, -0.08f, 0f, 0.08f, 0.35f, 0.7f, 1.2f };
        public static readonly float[] ContY = { -3000, -2600, -1200, -200, -5, 8, 40, 120, 300 };   // 内陆缓升：大陆度在内陆起伏大，基准高度却不该跟着陡；山靠侵蚀度×峰谷
        // 内陆度：大陆度 → 起伏生效比例（海里和海岸边没有大山）
        public static readonly float[] InlandX = { 0f, 0.06f, 0.3f };
        public static readonly float[] InlandY = { 0f, 0.25f, 1f };
        // Spline_E：侵蚀度 → 起伏幅度（米）。小 = 崎岖，大 = 平缓
        public static readonly float[] ErosX = { -1f, -0.4f, -0.1f, 0.1f, 0.3f, 0.5f, 1f };
        public static readonly float[] ErosY = { 4000, 3400, 2200, 500, 80, 10, 5 };
        // Spline_PV：脊状噪声 → 起伏系数（谷为负、脊为正）
        public static readonly float[] PvX = { 0f, 0.15f, 0.4f, 0.7f, 1f };
        public static readonly float[] PvY = { -0.25f, -0.02f, 0.25f, 0.65f, 1f };

        // 山脊：先把坐标按低频噪声扭一扭（脊线拉长、弯曲成带），再取 1-|n| 折出脊；
        // 高八度的脊乘以低八度的脊值（只在大脊上长小脊：支脉、山嘴），不在平地上冒孤峰。[0, 1]
        public const float RidgeWarp = 0.6f, RidgeWidth = 0.25f;   // 脊宽：|n| 小于它的带才算山（Perlin 标准差约 0.2）
        public static float Ridge(int seed, float u, float v, int octaves)
        {
            float wu = u + RidgeWarp * Noise.Fbm(u * 0.5f + 13.7f, v * 0.5f - 4.1f, seed + 17, 2);
            float wv = v + RidgeWarp * Noise.Fbm(u * 0.5f - 8.3f, v * 0.5f + 21.9f, seed + 19, 2);
            float s = 0, amp = 1, f = 1, norm = 0, w = 1;
            for (int i = 0; i < octaves; i++)
            {
                float r = 1 - Math.Min(1, MathF.Abs(Noise.Perlin(wu * f, wv * f, seed + i * 7919)) / RidgeWidth);
                r = r * r * w; w = Math.Clamp(r * 2f + 0.25f, 0, 1);
                s += amp * r; norm += amp; amp *= 0.45f; f *= 2.1f;
            }
            return Math.Clamp(s / norm * 1.3f, 0, 1);
        }

        // 分段线性折线：xs 递增；两端外取端点值
        public static float Spline(float[] xs, float[] ys, float t)
        {
            if (t <= xs[0]) return ys[0];
            for (int k = 1; k < xs.Length; k++)
                if (t < xs[k]) return ys[k - 1] + (ys[k] - ys[k - 1]) * (t - xs[k - 1]) / (xs[k] - xs[k - 1]);
            return ys[ys.Length - 1];
        }
        // 叠几层：最细一层波长不短于 MinOctaveCells 格（小世界少叠几层，免得脊线细碎成锯齿）
        public const float MinOctaveCells = 16;
        static int Oct(float wave, int max) => Math.Clamp(1 + (int)MathF.Floor(MathF.Log2(wave / MinOctaveCells)), 1, max);
        static float Wave(float abs, float frac) => Math.Max(8, Math.Min(abs, frac * Math.Min(WorldField.GW, WorldField.GH)));
        static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        public static float EdgeBand => Math.Max(EdgeBandMin, EdgeBandFrac * Math.Min(WorldField.GW, WorldField.GH));

        // 大陆度：低频 fBm 减去离地图边越近越大的压低项 → 外圈是海
        public static float Continentalness(int seed, int x, int y)
        {
            int W = WorldField.GW, H = WorldField.GH;
            float L = Wave(ContWave, ContWaveFrac);
            float u = x / L, v = y / L;   // 域扭曲：坐标先被另两张噪声推一推
            float wu = u + ContWarp * Noise.Fbm(u + 3.1f, v + 9.2f, seed + 131, 1), wv = v + ContWarp * Noise.Fbm(u - 6.4f, v + 1.7f, seed + 137, 1);
            float c = Noise.Octaves2(wu, wv, seed + 101, ContAmps, Oct(L, ContAmps.Length)) + ContBias;   // 最细一层不短于 MinOctaveCells：免得基准高度跟着细碎起伏、平原没了
            // 海岸细节：一层波长几格到几十格的小噪声，只在大陆度贴近海岸阈值处起作用（内陆基准高度不受影响），画出岬角、小湾、小岛
            float Lc = Math.Min(CoastWave, L / 4);
            c += CoastJag * Noise.Fbm(x / Lc + 71.3f, y / Lc - 29.1f, seed + 121, Math.Clamp(1 + (int)MathF.Floor(MathF.Log2(Lc / CoastMinCells)), 1, 4));
            float d = Math.Min(Math.Min(x, W - 1 - x), Math.Min(y, H - 1 - y));
            float Lw = Math.Max(8, EdgeWarpWaveFrac * Math.Min(W, H));
            d *= 1 + EdgeWarp * Noise.Fbm(x / Lw + 5.3f, y / Lw - 7.7f, seed + 111, Oct(Lw, 3));   // 乘性扭曲：贴边 d=0 处仍为 0
            float f = 1 - Smooth(d / EdgeBand);
            return c - EdgeDrop * f * f;     // 平方：压低项只在近边处才强，中段让大陆度自己决定海陆
        }

        // 侵蚀前的原始地势（纯函数：只看种子、坐标与世界尺寸）。Build 之后的 Height[] 还经过河流切口，见 Carve()。
        public static float HeightAt(int seed, int x, int y)
        {
            float C = Continentalness(seed, x, y);
            float Le = Wave(ErosWave, ErosWaveFrac), Lp = Wave(PeakWave, PeakWaveFrac);
            float E = ErosGain * Noise.Octaves2(x / Le + 37.1f, y / Le - 11.3f, seed + 202, ErosAmps, Oct(Le, ErosAmps.Length));
            float PV = Ridge(seed, x / Lp, y / Lp, Oct(Lp, 4));
            float relief = Spline(ErosX, ErosY, E);
            float D = DetailAmp * Math.Clamp(relief / 400, 0.15f, 1) * 1.4f * Noise.Fbm(x / DetailWave, y / DetailWave, seed + 404, Oct(DetailWave, 3));
            float b = Spline(ContX, ContY, C);
            float kb = Math.Clamp(Math.Min(WorldField.GW, WorldField.GH) / ReliefRefCells, ReliefMin, 1), kr = Math.Clamp(Lp / PeakWave, PeakReliefMin, 1);
            // 高原：崎岖区（侵蚀度低）里另一张低频噪声越过阈值的地方整块抬起，台面平、边缘陡
            float P = Noise.Fbm(x / (Lp * PlateauWaveK) - 19.7f, y / (Lp * PlateauWaveK) + 3.3f, seed + 505, 2);
            float pm = Smooth((P - PlateauAt) / 0.06f) * Smooth((PlateauErosMax - E) / 0.3f), plateau = PlateauHeight * pm;
            relief *= 1 - 0.9f * pm;   // 台面上不再起大山：平
            float h = (b > 0 ? b * kb : b) + Spline(InlandX, InlandY, C) * (kr * relief * Spline(PvX, PvY, PV) + plateau)   /* 台面平，不随小世界压缩 */ + D * Spline(InlandX, InlandY, C + 0.06f);
            // 海陆由大陆度定：海岸线外是海、线内是陆（谷底不低于海面，免得内陆冒出海水）
            return b < 0 ? Math.Min(h, -1) : Math.Max(h, 0.5f);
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
            Lake = new float[n];
            Carve(Height, W, H, Lake);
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
        public static void Carve(float[] h, int W, int H, float[] lakeOut = null)
        {
            int n = W * H;
            // 1. 普通填洼，量出每片洼地的面积与深度
            var fill = new float[n]; var done = new bool[n]; var heap = new MinHeap(n);
            FillDepressions(h, W, H, fill, done, heap);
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
            // 3. 湖的范围按切口之后的地形重量：与留下的湖连在一起、填后仍积水的洼格都算湖
            if (lakeOut == null) return;
            FillDepressions(h, W, H, fill, done, heap);
            var q = new System.Collections.Generic.Queue<int>();
            for (int i = 0; i < n; i++) { lakeOut[i] = lake[i] ? 1 : 0; if (lake[i]) q.Enqueue(i); }
            while (q.Count > 0)
            {
                int c = q.Dequeue(), cx = c % W, cy = c / W;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + OX[k], y = cy + OY[k];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x;
                    if (lakeOut[j] > 0 || h[j] < 0 || fill[j] <= h[j] + 0.01f) continue;
                    lakeOut[j] = 1; q.Enqueue(j);
                }
            }
        }

        // 普通填洼（从海出发的 priority-flood）：fill = 水漫到的高度
        static void FillDepressions(float[] h, int W, int H, float[] fill, bool[] done, MinHeap heap)
        {
            int n = W * H; Array.Clear(done, 0, n);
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
