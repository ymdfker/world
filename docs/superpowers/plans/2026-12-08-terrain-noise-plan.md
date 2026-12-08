# 地形重写：多噪声开天（实施计划）

日期：2026-12-08　　设计：`docs/2026-12-08-terrain-noise-design.md`
范围：只动地形（`Core/Rules/Land.cs`）及受牵连的开天边缘余量、存档版本、测试取格。气候、水、灵气规则不动。
节奏：每个任务只编译（`dotnet build XianxiaGodot.csproj`）并提交；全部做完后跑一次 `bash Tests/run.sh`。

## 思路（自写，不抄任何实现）
- 四张噪声图，全是「种子 + 坐标 + 世界尺寸」的纯函数：
  - 大陆度 C = 1.4·Fbm(低频) + 偏移 − 边缘压低（离图边 EdgeBand 内平滑压低 3）→ 外圈深海。
  - 侵蚀度 E = 1.4·Fbm(中频)；峰谷 PV = Ridged；细节 D = Fbm(高频)。
- 高度 = Spline_C(C)·kb + kr·Inland(C)·Spline_E(E)·Spline_PV(PV) + D·Inland(C+0.06)·clamp(Spline_E/400, 0.15, 1)。
  - 每条 Spline 为分段线性折线，控制点在参数表（`ContX/ContY`、`InlandX/Y`、`ErosX/Y`、`PvX/Y`）。
  - 海陆由基准定：Spline_C < 0 处恒为海（≤ −1 m），否则恒为陆（≥ 0.5 m），内陆不会冒出海水。
- 小世界（短边 < 500 格）：波长按短边比例压短（`Wave`），叠层数按波长减（最细一层 ≥ 16 格），
  起伏按峰谷波长压缩比 kr、基准按 短边/500 压低（都不低于 0.5），免得 2 km 的测试世界坡陡得离谱。
- 河流切口 Carve 不变（从所有海格出发的 priority-flood，入海口可在任意边）；新增：切口后重量湖的范围，输出 `Land.Lake`（1 = 湖）。

## 任务 1：参数表 + 折线 + 四张噪声 → HeightAt；删南海三面山
文件：`Core/Rules/Land.cs`（替换「物理参数」到 `CrackAt` 之前的整段）、`Core/Rules/WorldField.cs`、`Core/Rules/WorldCache.cs`。

```csharp
        // ---------- 物理参数（起调） ----------
        public const int FaultCount = 6;               // 断层条数（按 10 km 世界；小世界按面积缩）
        public const float LakeMinDepth = 15, LakeMinArea = 2e6f;  // 洼地够深（米）且够大（平方米）才留成湖，其余被河流切开

        // ---------- 多噪声开天：四张噪声图 → 分段线性折线 → 高度（参数表） ----------
        // 波长（格）：大世界取绝对值；小世界按短边比例缩，免得整张图只落在一个噪声值上
        public const float ContWave = 1500, ContWaveFrac = 0.6f;    // 大陆度 C：低频
        public const float ErosWave = 600, ErosWaveFrac = 0.35f, ErosGain = 1.4f;    // 侵蚀度 E：中频
        public const float PeakWave = 260, PeakWaveFrac = 0.52f;    // 峰谷 PV：脊状
        public const float DetailWave = 40, DetailAmp = 20;         // 细节 D：高频小起伏（米）；平缓处（起伏幅度小）按比例减到两成
        public const float ContBias = 0.12f;                        // 大陆度整体偏移：调陆地占比
        public const float EdgeBandFrac = 0.18f, EdgeBandMin = 8;   // 外圈海带宽度（短边比例，至少几格）
        public const float EdgeDrop = 3f;
        public const float PeakReliefMin = 0.5f;    // 起伏最多压到一半：小世界也得有够高的山（冷、挡风）
        public const float ReliefRefCells = 500, ReliefMin = 0.5f;  // 小世界（短边 < 500 格）波长被压短：起伏按峰谷波长的压缩比、基准按 短边/500 一并压低，坡度不因世界小而变陡
        // Spline_C：大陆度 → 基准高度（米）
        public static readonly float[] ContX = { -2.5f, -0.6f, -0.3f, -0.08f, 0f, 0.08f, 0.35f, 0.7f, 1.2f };
        public static readonly float[] ContY = { -3000, -2600, -1200, -200, -5, 8, 100, 350, 800 };
        // 内陆度：大陆度 → 起伏生效比例（海里和海岸边没有大山）
        public static readonly float[] InlandX = { 0f, 0.06f, 0.3f };
        public static readonly float[] InlandY = { 0f, 0.25f, 1f };
        // Spline_E：侵蚀度 → 起伏幅度（米）。小 = 崎岖，大 = 平缓
        public static readonly float[] ErosX = { -1f, -0.45f, -0.2f, 0f, 0.25f, 0.5f, 1f };
        public static readonly float[] ErosY = { 5000, 3600, 900, 200, 40, 8, 5 };
        // Spline_PV：脊状噪声 → 起伏系数（谷为负、脊为正）
        public static readonly float[] PvX = { 0f, 0.25f, 0.5f, 0.75f, 1f };
        public static readonly float[] PvY = { -0.4f, -0.05f, 0.3f, 0.75f, 1f };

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
            float c = 1.4f * Noise.Fbm(x / L, y / L, seed + 101, Oct(L, 4)) + ContBias;
            float d = Math.Min(Math.Min(x, W - 1 - x), Math.Min(y, H - 1 - y));
            return c - EdgeDrop * (1 - Smooth(d / EdgeBand));
        }

        // 侵蚀前的原始地势（纯函数：只看种子、坐标与世界尺寸）。Build 之后的 Height[] 还经过河流切口，见 Carve()。
        public static float HeightAt(int seed, int x, int y)
        {
            float C = Continentalness(seed, x, y);
            float Le = Wave(ErosWave, ErosWaveFrac), Lp = Wave(PeakWave, PeakWaveFrac);
            float E = ErosGain * Noise.Fbm(x / Le + 37.1f, y / Le - 11.3f, seed + 202, Oct(Le, 3));
            float PV = Noise.Ridged(x / Lp, y / Lp, seed + 303, Oct(Lp, 4));
            float relief = Spline(ErosX, ErosY, E);
            float D = DetailAmp * Math.Clamp(relief / 400, 0.15f, 1) * 1.4f * Noise.Fbm(x / DetailWave, y / DetailWave, seed + 404, Oct(DetailWave, 3));
            float b = Spline(ContX, ContY, C);
            float kb = Math.Clamp(Math.Min(WorldField.GW, WorldField.GH) / ReliefRefCells, ReliefMin, 1), kr = Math.Clamp(Lp / PeakWave, PeakReliefMin, 1);
            float h = (b > 0 ? b * kb : b) + kr * Spline(InlandX, InlandY, C) * relief * Spline(PvX, PvY, PV) + D * Spline(InlandX, InlandY, C + 0.06f);
            // 海陆由大陆度定：海岸线外是海、线内是陆（谷底不低于海面，免得内陆冒出海水）
            return b < 0 ? Math.Min(h, -1) : Math.Max(h, 0.5f);
        }

```

`WorldField.PlaceTowns`：`int rim = Math.Min((int)Land.EdgeBand, Math.Min(GW, GH) / 4);`，删 `RimCellsSafe`。
`WorldCache.Magic` 改 `0x58585744`（地形换代，旧档作废）。

## 任务 2：Carve 输出湖范围
`Land` 加字段 `float[] Lake`（float 便于随开天存档）；`Build` 里 `Lake = new float[n]; Carve(Height, W, H, Lake);`；
`Carve(float[] h, int W, int H, float[] lakeOut = null)`；第 1 步的填洼抽成 `FillDepressions`，切口循环之后：

```csharp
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
```

## 任务 3：规格测试 `Tests/TerrainNoiseTests.cs`
开天耗时上限：1000×1000 地形生成（含河流切口）< 15 000 ms（本机实测约 6 s）。

```csharp
// 多噪声开天：外圈是海、陆地占比、山原丘陵各有、水都有去处、纯函数、开天耗时
using System;
using System.Linq;
using Xianxia.Rules;

public static class TerrainNoiseTests
{
    // 统计：陆地占比、平原（起伏 < 50 m）/丘陵/高山（> 1000 m）占陆地之比、最高峰
    static (double land, double plain, double hill, double mount, float peak) Stats(Land t)
    {
        int W = WorldField.GW, H = WorldField.GH, land = 0, plain = 0, hill = 0, mount = 0; float peak = -1e9f;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x; float h = t.Height[i]; peak = Math.Max(peak, h);
                if (h <= 0) continue; land++;
                if (h > 1000) { mount++; continue; }
                float lo = h, hi = h;   // 方圆 5 格内高差
                for (int dy = -5; dy <= 5; dy += 5) for (int dx = -5; dx <= 5; dx += 5)
                    { int xx = x + dx, yy = y + dy; if (!WorldField.InMap(xx, yy)) continue; float v = t.Height[yy * W + xx]; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                if (hi - lo < 50) plain++; else hill++;
            }
        double L = Math.Max(1, land);
        return (land / (double)(W * H), plain / L, hill / L, mount / L, peak);
    }

    public static void Register()
    {
        T.Case("开天：四边全是海；陆地占 30–60%；不同种子差异明显", () =>
        {
            int W = WorldField.GW, H = WorldField.GH;
            float[] prev = null;
            foreach (int seed in new[] { 1, 2, 3, 11, 42 })
            {
                var t = new Land(seed); t.Build();
                for (int x = 0; x < W; x++) T.True(t.IsSea(x, 0) && t.IsSea(x, H - 1), $"种子 {seed}：南北边是海（x={x}）");
                for (int y = 0; y < H; y++) T.True(t.IsSea(0, y) && t.IsSea(W - 1, y), $"种子 {seed}：东西边是海（y={y}）");
                var s = Stats(t);
                Console.WriteLine($"  种子 {seed}：缓坡（<0.3）{Enumerable.Range(0, W * H).Count(i => t.Height[i] > 20 && t.Slope[i] < 0.3f) * 100 / Math.Max(1, Enumerable.Range(0, W * H).Count(i => t.Height[i] > 20))}%（>20 m 的陆地中），陆地 {s.land:P0}，平原 {s.plain:P0} 丘陵 {s.hill:P0} 高山 {s.mount:P0}，最高峰 {s.peak:F0} m");
                T.True(s.land >= 0.3 && s.land <= 0.6, $"种子 {seed}：陆地占 {s.land:P0}");
                if (prev != null)
                {
                    int diff = 0; for (int i = 0; i < W * H; i++) if ((prev[i] > 0) != (t.Height[i] > 0) || Math.Abs(prev[i] - t.Height[i]) > 100) diff++;
                    T.True(diff > W * H / 5, $"种子 {seed} 与上一种子差异 {diff * 100 / (W * H)}%");
                }
                prev = t.Height;
            }
        });
        T.Case("开天：平原、丘陵、高山各有占比；最高峰 > 2000 m（5 km 见方的世界）", () =>
        {
            int w0 = WorldField.GW, h0 = WorldField.GH;
            WorldField.Configure(500, 500);
            try
            {
            double p = 0, h = 0, m = 0; float peak = 0;
            foreach (int seed in new[] { 1, 2, 3, 11, 42 })
            {
                var t = new Land(seed); t.Build(); var s = Stats(t);
                Console.WriteLine($"  500×500 种子 {seed}：陆地 {s.land:P0}，平原 {s.plain:P0} 丘陵 {s.hill:P0} 高山 {s.mount:P0}，最高峰 {s.peak:F0} m");
                p += s.plain; h += s.hill; m += s.mount; peak = Math.Max(peak, s.peak);
                T.True(s.plain > 0.05 && s.hill > 0.05, $"种子 {seed}：平原 {s.plain:P0}、丘陵 {s.hill:P0}");
            }
            T.True(p / 5 > 0.1 && h / 5 > 0.1 && m / 5 > 0.02, $"平均：平原 {p / 5:P0} 丘陵 {h / 5:P0} 高山 {m / 5:P0}");
            T.True(peak > 2000, $"最高峰 {peak:F0} m");
            }
            finally { WorldField.Configure(w0, h0); }
        });
        T.Case("开天：每格陆地的水都能流到海或湖，没有死洼", () =>
        {
            foreach (int seed in new[] { 1, 11, 42 })
            {
                var t = new Land(seed); t.Build();
                int W = WorldField.GW, H = WorldField.GH, n = W * H;
                // 从海出发的普通填洼：填后高于地面（> 5 cm）的格就是洼；洼必须是留下的湖
                var fill = new float[n]; var done = new bool[n];
                var pq = new System.Collections.Generic.PriorityQueue<int, float>();
                for (int i = 0; i < n; i++) if (t.Height[i] < 0) { fill[i] = t.Height[i]; done[i] = true; pq.Enqueue(i, fill[i]); }
                while (pq.Count > 0)
                {
                    int c = pq.Dequeue();
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = c % W + dx, y = c / W + dy; if (!WorldField.InMap(x, y)) continue;
                        int j = y * W + x; if (done[j]) continue;
                        done[j] = true; fill[j] = Math.Max(t.Height[j], fill[c]); pq.Enqueue(j, fill[j]);
                    }
                }
                int dead = 0, lake = 0;
                for (int i = 0; i < n; i++) { if (t.Lake[i] > 0) lake++; else if (t.Height[i] >= 0 && fill[i] > t.Height[i] + 0.05f) dead++; }
                Console.WriteLine($"  种子 {seed}：湖 {lake} 格，死洼 {dead} 格");
                T.Eq(0, dead, $"种子 {seed}：死洼格数");
            }
        });
        T.Case("开天：同种子同坐标与生成顺序无关", () =>
        {
            int W = WorldField.GW, H = WorldField.GH;
            var t = new Land(7); t.Build();
            var rnd = new Random(1);
            for (int k = 0; k < 2000; k++)
            {
                int x = rnd.Next(W), y = rnd.Next(H);
                T.Eq(t.BaseHeight[y * W + x], Land.HeightAt(7, x, y), $"({x},{y}) 乱序现算 = 整图");
            }
            for (int y = H - 1; y >= 0; y -= 7) for (int x = W - 1; x >= 0; x -= 5) T.Eq(t.BaseHeight[y * W + x], Land.HeightAt(7, x, y), "倒序现算 = 整图");
            T.True(Land.HeightAt(7, W / 2, H / 2) != Land.HeightAt(8, W / 2, H / 2), "种子不同高度不同");
        });
        T.Case("开天：分段折线过控制点、两端取端点、单调段内单调", () =>
        {
            T.Eq(Land.ContY[0], Land.Spline(Land.ContX, Land.ContY, -99f), "左端");
            T.Eq(Land.ContY[^1], Land.Spline(Land.ContX, Land.ContY, 99f), "右端");
            for (int k = 0; k < Land.ContX.Length; k++) T.Near(Land.ContY[k], Land.Spline(Land.ContX, Land.ContY, Land.ContX[k]), 1e-3, $"过控制点 {k}");
            T.Near((Land.ErosY[0] + Land.ErosY[1]) / 2, Land.Spline(Land.ErosX, Land.ErosY, (Land.ErosX[0] + Land.ErosX[1]) / 2), 1e-3, "段中点线性");
        });
        T.Case("开天：1000×1000 地形生成（含河流切口）在时限内", () =>
        {
            int w0 = WorldField.GW, h0 = WorldField.GH;
            WorldField.Configure(1000, 1000);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var t = new Land(3); t.Build();
                long ms = sw.ElapsedMilliseconds;
                var s = Stats(t);
                Console.WriteLine($"  1000×1000：{ms} ms；陆地 {s.land:P0}，平原 {s.plain:P0} 丘陵 {s.hill:P0} 高山 {s.mount:P0}，最高峰 {s.peak:F0} m");
                for (int k = 0; k < 1000; k++) T.True(t.IsSea(k, 0) && t.IsSea(k, 999) && t.IsSea(0, k) && t.IsSea(999, k), "大图四边是海");
                T.True(ms < LandGenMsMax, $"耗时 {ms} ms < {LandGenMsMax}");
            }
            finally { WorldField.Configure(w0, h0); }
        });
    }
    public const long LandGenMsMax = 15000;
}
```

## 任务 4：已有测试随新地形改取格（不改规则、不放宽断言）

```diff
diff --git a/Core/Rules/WorldCache.cs b/Core/Rules/WorldCache.cs
index 6f33e37..7a75048 100644
--- a/Core/Rules/WorldCache.cs
+++ b/Core/Rules/WorldCache.cs
@@ -10,7 +10,7 @@ namespace Xianxia.Rules
 {
     public static class WorldCache
     {
-        const int Magic = 0x58585743;   // "XXWC"
+        const int Magic = 0x58585744;   // "XXWD"（地形改多噪声后换代，旧档作废）
         const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
 
         static IEnumerable<FieldInfo> Fields(object o) => o.GetType().GetFields(All)
diff --git a/Core/Rules/WorldField.cs b/Core/Rules/WorldField.cs
index 8edc368..13d4452 100644
--- a/Core/Rules/WorldField.cs
+++ b/Core/Rules/WorldField.cs
@@ -304,7 +304,7 @@ namespace Xianxia.Rules
             string[] names = { "青石镇", "柳河村", "落霞集", "北山堡", "南溪寨", "云水渡", "松风岭", "白石口" };
             Towns.Clear();
             int want = Math.Clamp(GW * GH / 40000, 4, names.Length);
-            int rim = Math.Min(RimCellsSafe, Math.Min(GW, GH) / 4);
+            int rim = Math.Min((int)Land.EdgeBand, Math.Min(GW, GH) / 4);   // 外圈是海，不必去那里找
             for (int k = 0; k < 4000 && Towns.Count < want; k++)
             {
                 int x = Rng.RangeInt(rim, GW - 1 - rim), y = Rng.RangeInt(rim, GH - 1 - rim);
@@ -314,7 +314,6 @@ namespace Xianxia.Rules
                 Towns.Add(new Town { X = x, Y = y, Name = names[Towns.Count] });
             }
         }
-        const int RimCellsSafe = Land.RimCellsMax + 5;
 
         public float At(int x, int y, Element e) => InMap(x, y) ? Field[(int)e][Idx(x, y)] : 0;
         public float Total(int x, int y) { float s = 0; for (int e = 0; e < 5; e++) s += At(x, y, (Element)e); return s; }
diff --git a/Tests/BiotaTests.cs b/Tests/BiotaTests.cs
index d08c864..e73d248 100644
--- a/Tests/BiotaTests.cs
+++ b/Tests/BiotaTests.cs
@@ -142,7 +142,8 @@ public static class BiotaTests
         });
         T.Case("生物·选择：同一种草放在冷暖两地，冷处平均耐寒值逐年升高", () =>
         {
-            var w = W; var L = Fresh();
+            // 取一个有高处缓坡（约 1500 m、冬冷）的世界：小世界里多数种子的缓坡都不够高
+            var w = new WorldField { Seed = 35 }; w.Init(); var L = w.Biota = new Biota(w);
             var ok = Enumerable.Range(0, N).Where(i => L.Land(i) && w.Terrain.Soil[i] > 0.5f && w.Terrain.Slope[i] < 0.4f).ToList();
             int cold = ok.OrderBy(i => w.Climate.Temp(i, 7)).First(), warm = ok.OrderBy(i => w.Climate.Temp(i, 7)).Last();
             L.Add(Species.Grass, cold, 30); L.Add(Species.Grass, warm, 30);
diff --git a/Tests/ShapeTests.cs b/Tests/ShapeTests.cs
index 26225e6..0e7fb12 100644
--- a/Tests/ShapeTests.cs
+++ b/Tests/ShapeTests.cs
@@ -54,7 +54,9 @@ public static class ShapeTests
         {
             var t = L(); var s = new Shape(t, null, null);
             int n = WorldField.GW * WorldField.GH;
-            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.05f && t.Crack[i] < 0.05f);
+            int GW = WorldField.GW;
+            float Flatness(int i) => new[] { 0, 1, -1, GW, -GW, GW + 1, GW - 1, -GW + 1, -GW - 1 }.Max(d => t.Slope[i + d]);   // 连同周围一圈的最大坡度
+            int big = Enumerable.Range(GW + 1, n - 2 * GW - 2).Where(i => t.Height[i] > 20 && t.Crack[i] < 0.05f).OrderBy(Flatness).First();   // 最平的一处陆地（细格插值不被邻格的坡带斜）
             int fx = big % WorldField.GW * 10 + 5, fy = big / WorldField.GW * 10 + 5;
             float baseSum() { float a = 0; for (int x = fx - 6; x <= fx + 6; x++) for (int y = fy - 6; y <= fy + 6; y++) a += s.SurfaceAt(x, y); return a; }
             float before = baseSum();
@@ -164,7 +166,7 @@ public static class ShapeTests
             T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");
 
             // 堤：干平地上，西半边灌 1 m 水，中间一道 2 m 高的土堤，东半边不进水
-            int flat = Enumerable.Range(0, n).First(i => t.Height[i] > 80 && t.Slope[i] < 0.03f && !s.Owned[i] && w.Surf[i] < 1 && w.Flow[i] < 50 && w.Fill[i] <= t.Height[i] + 0.01f && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
+            int flat = Enumerable.Range(W, n - 2 * W).Where(i => t.Height[i] > 20 && !s.Owned[i] && w.Surf[i] < 1 && w.Flow[i] < 50 && w.Fill[i] <= t.Height[i] + 0.01f && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W])).OrderBy(i => t.Slope[i]).First();   // 最平的干地
             int bx = flat % W * 10, by = flat / W * 10;
             for (int y = 0; y < 10; y++) s.Pile(bx + 5, by + y, Mat.Soil, 2);
             var pf = s.Get(flat);
@@ -177,7 +179,7 @@ public static class ShapeTests
             T.Near(total1, w.TotalVolume(), total1 * 1e-6, "守恒");
 
             // 地窖：平地挖 2×2、2 m 深的坑，下一年雨，坑里有水
-            int cel = Enumerable.Range(0, n).First(i => t.Height[i] > 80 && t.Slope[i] < 0.03f && !s.Owned[i] && c.AnnualRain[i] > 600 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
+            int cel = Enumerable.Range(W, n - 2 * W).Where(i => t.Height[i] > 20 && !s.Owned[i] && c.AnnualRain[i] > 600 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W])).OrderBy(i => t.Slope[i]).First();   // 最平的一处
             int cx = cel % W * 10 + 4, cy = cel / W * 10 + 4;
             for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) s.Dig(cx + x, cy + y, 2);
             for (int m = 0; m < 12; m++) Month(m);
diff --git a/Tests/WorldGenTests.cs b/Tests/WorldGenTests.cs
index a5dbb4d..bdb4ae4 100644
--- a/Tests/WorldGenTests.cs
+++ b/Tests/WorldGenTests.cs
@@ -31,14 +31,21 @@ public static class WorldGenTests
             int W = WorldField.GW, H = WorldField.GH;
             int hi = 0; for (int i = 0; i < W * H; i++) if (t.Height[i] > t.Height[hi]) hi = i;
             T.True(c.WindSummer[hi] > 1.2f, $"最高峰风大：{c.WindSummer[hi]:F2}");
-            // 冬季风从西北吹来：北缘大山的正南方（下风）是背风处
+            // 冬季风从西北吹来：紧挨高山东南面（下风）的陆地是背风处；上风 30 格内没有更高地的是开阔处
             double lee = 0, open = 0; int nl = 0, no = 0;
-            for (int x = W / 4; x < 3 * W / 4; x++)
-            {
-                int yl = H - 1 - Land.RimCells - 3; if (yl > 0 && t.Height[yl * W + x] > 0) { lee += c.WindWinter[yl * W + x]; nl++; }
-                int yo = H / 3; if (t.Height[yo * W + x] > 0) { open += c.WindWinter[yo * W + x]; no++; }
-            }
-            T.True(lee / nl < 0.8 * (open / no), $"北山脚下冬季背风：{lee / nl:F2} < 腹地 {open / no:F2}");
+            float Up(int x, int y, int s) { int xx = x - s * 707 / 1000, yy = y + s * 707 / 1000; return WorldField.InMap(xx, yy) ? t.Height[yy * W + xx] : -1e9f; }
+            for (int y = 0; y < H; y++)
+                for (int x = 0; x < W; x++)
+                {
+                    int i = y * W + x; float h = t.Height[i]; if (h <= 0) continue;
+                    float near = -1e9f, far = -1e9f;
+                    for (int s = 3; s <= 10; s++) near = Math.Max(near, Up(x, y, s));
+                    for (int s = 1; s <= 30; s++) far = Math.Max(far, Up(x, y, s));
+                    if (near > h + 150) { lee += c.WindWinter[i]; nl++; }
+                    else if (far < h + 30 && far > 0) { open += c.WindWinter[i]; no++; }
+                }
+            T.True(nl > 0 && no > 0, $"有背风格 {nl}、开阔格 {no}");
+            T.True(lee / nl < 0.8 * (open / no), $"高山脚下冬季背风：{lee / nl:F2} < 开阔处 {open / no:F2}");
         });
         T.Case("含水层亲近水：地表干、地下水满的格子比地下水空的更亲近水", () =>
         {
@@ -69,17 +76,15 @@ public static class WorldGenTests
             T.True(cov > 0, "旱涝连年");
             T.True(c.Sun.Length == W * H && c.Sun.All(s => s > 0 && s < 1.6f), "日照在合理范围");
         });
-        T.Case("地形：纯函数，分开生成的区块与整体一致；南边是海；东西北是高山", () =>
+        T.Case("地形：纯函数，分开生成的区块与整体一致；外圈是海；陆海参半", () =>
         {
             var t = new Land(11); t.Build();
             int W = WorldField.GW, H = WorldField.GH;
             // 与生成顺序无关：直接按坐标现算 = 缓存数组
             for (int k = 0; k < 500; k++) { int x = (k * 37) % W, y = (k * 53) % H; T.Near(Land.HeightAt(11, x, y), t.BaseHeight[y * W + x], 1e-4, "现算 = 原始地势缓存"); }
-            T.True(t.IsSea(W / 2, 0), "最南一行是海");
-            T.True(t.Height[(H - 1) * W + W / 2] > 600, "北缘是高山");
-            T.True(t.Height[(H / 2) * W + 0] > 600 && t.Height[(H / 2) * W + W - 1] > 600, "东西缘是高山");
+            T.True(t.IsSea(W / 2, 0) && t.IsSea(W / 2, H - 1) && t.IsSea(0, H / 2) && t.IsSea(W - 1, H / 2), "四边中点是海（外圈是海）");
             int land = 0; for (int i = 0; i < W * H; i++) if (t.Height[i] > 0) land++;
-            T.True(land > W * H * 0.6, $"陆地占多数：{land * 100 / (W * H)}%");
+            T.True(land > W * H * 0.3 && land < W * H * 0.6, $"陆地占 30–60%：{land * 100 / (W * H)}%");
         });
         T.Case("水：陆地 + 地下 + 海 总量守恒；河往低处流；有湖；改地势后改道", () =>
         {
```

## 任务 5：截图与同步
- `Godot --path . --write-movie /tmp/terrain.png --quit-after 3`，看地形层：外圈是海、陆地有起伏。
- rsync 到 `~/Documents/projects/xianxia-world/XianxiaGodot/`（排除 .git .godot bin obj），`/tmp/xx_world_sync.sh`，提交推送。
