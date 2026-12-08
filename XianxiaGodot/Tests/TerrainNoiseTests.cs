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

    // 高于 hmin 的 8 连通片：最大片格数、主轴全长 / 平均宽、片数（≥ 20 格）
    static (int size, double ratio, int count) Ranges(Land t, float hmin)
    {
        int W = WorldField.GW, H = WorldField.GH, n = W * H, best = 0, count = 0; double bestR = 0;
        var seen = new bool[n]; var st = new System.Collections.Generic.List<int>();
        for (int s = 0; s < n; s++)
        {
            if (seen[s] || t.Height[s] <= hmin) continue;
            st.Clear(); st.Add(s); seen[s] = true;
            for (int p = 0; p < st.Count; p++)
            {
                int c = st[p];
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int x = c % W + dx, y = c / W + dy; if (!WorldField.InMap(x, y)) continue;
                    int j = y * W + x; if (seen[j] || t.Height[j] <= hmin) continue;
                    seen[j] = true; st.Add(j);
                }
            }
            if (st.Count >= 20) count++;
            if (st.Count <= best) continue;
            double mx = st.Average(i => i % W), my = st.Average(i => i / W), sxx = 0, syy = 0, sxy = 0;
            foreach (int i in st) { double dx = i % W - mx, dy = i / W - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
            double ang = 0.5 * Math.Atan2(2 * sxy, sxx - syy), ux = Math.Cos(ang), uy = Math.Sin(ang), lo = 1e9, hi = -1e9;
            foreach (int i in st) { double p = (i % W - mx) * ux + (i / W - my) * uy; lo = Math.Min(lo, p); hi = Math.Max(hi, p); }
            double len = hi - lo + 1;   // 主轴方向的全长；平均宽 = 面积 / 全长（分叉的山系也按「细长」算）
            best = st.Count; bestR = len / (st.Count / len);
        }
        return (best, bestR, count);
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
        T.Case("开天：海岸由大陆度自己画出——海岸线曲折、陆地不贴着四边排成方框", () =>
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            foreach (int seed in new[] { 1, 2, 3, 11, 42 })
            {
                var t = new Land(seed); t.Build();
                int coast = 0; double lm = 0, dm = 0;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        bool l = t.Height[y * W + x] > 0;
                        if (x > 0 && l != t.Height[y * W + x - 1] > 0) coast++;
                        if (y > 0 && l != t.Height[(y - 1) * W + x] > 0) coast++;
                        lm += l ? 1 : 0; dm += Math.Min(Math.Min(x, W - 1 - x), Math.Min(y, H - 1 - y));
                    }
                lm /= n; dm /= n; double cov = 0, vl = 0, vd = 0;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        double l = t.Height[y * W + x] > 0 ? 1 : 0, d = Math.Min(Math.Min(x, W - 1 - x), Math.Min(y, H - 1 - y));
                        cov += (l - lm) * (d - dm); vl += (l - lm) * (l - lm); vd += (d - dm) * (d - dm);
                    }
                double ratio = coast / (2.0 * (W + H)), corr = cov / Math.Sqrt(vl * vd);
                Console.WriteLine($"  种子 {seed}：海岸线长 / 地图周长 = {ratio:F2}，陆地与离边距离相关 {corr:F2}");
                T.True(ratio > 1.5, $"种子 {seed}：海岸线够曲折（{ratio:F2}）");          // 贴边方框陆地约 0.6–1
                T.True(corr < 0.65, $"种子 {seed}：陆地不只是「离边远就是陆」（{corr:F2}）");   // 旧版边缘项主导时约 0.73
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
        T.Case("开天：高山连成山脉——>1500 m 的最大连片狭长（主轴全长/平均宽 > 3，圆片约 1.3）", () =>
        {
            int w0 = WorldField.GW, h0 = WorldField.GH;
            WorldField.Configure(1000, 1000);
            try
            {
                foreach (int seed in new[] { 1, 3 })
                {
                    var t = new Land(seed); t.Build();
                    var (size, ratio, count) = Ranges(t, 1500);
                    Console.WriteLine($"  1000×1000 种子 {seed}：>1500 m 连片 {count} 片，最大 {size} 格，长/宽 {ratio:F2}");
                    T.True(size > 2000, $"种子 {seed}：最大山脉 {size} 格");
                    T.True(ratio > 3, $"种子 {seed}：最大山脉长/宽 {ratio:F2}");
                }
            }
            finally { WorldField.Configure(w0, h0); }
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
