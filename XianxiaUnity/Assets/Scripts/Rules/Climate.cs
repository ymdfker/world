// 气候与天气（阶段 1b-1）：气温（季节 + 海拔直减）、盛行风（夏东南、冬西北）、降雨（迎风坡多、背风坡雨影）、
// 年际起伏（成片、有持续性，用种子可重现）、日照（季节 + 坡向）。取代随机「年景」。
using System;

namespace Xianxia.Rules
{
    public sealed class Climate
    {
        public readonly int Seed; readonly Land _t;
        public float[] AnnualRainSummer, AnnualRainWinter, AnnualRain, Sun;
        public float[] WindSummer, WindWinter;   // 风速倍数（平地开阔处 = 1）：山脊、迎风坡大，背风处小   // mm/年（两季的风各算一份）、日照倍数
        public Climate(int seed, Land t) { Seed = seed; _t = t; }

        // ---------- 物理参数（起调） ----------
        public const float MeanTemp = 12, SeasonAmp = 14, Lapse = 0.006f;   // °C、°C、°C/m
        public const float BaseRain = 800;                                  // mm/年（平原常年）
        public const float AnomRain = 0.3f, AnomTemp = 1.5f, Persist = 0.6f;
        static readonly float[] RainShare = { .03f, .04f, .06f, .09f, .12f, .15f, .16f, .13f, .09f, .06f, .04f, .03f };   // 各月占全年

        public static (float dx, float dy) WindDir(int month) => month >= 4 && month <= 9 ? (-0.707f, 0.707f) : (0.707f, -0.707f);   // 夏：从东南吹向西北；冬：从西北吹向东南

        public void Build()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            AnnualRainSummer = RainFor(-0.707f, 0.707f);
            AnnualRainWinter = RainFor(0.707f, -0.707f);
            WindSummer = WindFor(-0.707f, 0.707f);
            WindWinter = WindFor(0.707f, -0.707f);
            AnnualRain = new float[n]; Sun = new float[n];
            for (int i = 0; i < n; i++) AnnualRain[i] = 0.7f * AnnualRainSummer[i] + 0.3f * AnnualRainWinter[i];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float hs = _t.Height[Math.Max(0, y - 1) * W + x] - _t.Height[Math.Min(H - 1, y + 1) * W + x];   // 南低北高 = 朝南
                    Sun[i] = Math.Clamp(1 + 0.6f * hs / (2 * WorldField.CellMeters), 0.4f, 1.5f);
                }
        }

        // 沿风向（dx, dy 是风吹去的方向）逆风回溯：迎风抬升处多雨；上风处的山越高、越近，雨影越深。
        // 回溯用双线性取样、每步 1 格；走出地图时坐标夹在边上（南边外是海 = 0 m，东西北外延续边缘山脉）。
        public const int UpwindCells = 240;       // 回溯距离上限（格）
        public const float ShadowScale = 450, ShadowReach = 0.25f;   // 米；雨影随距离恢复的尺度（占地图短边）
        float Sample(float fx, float fy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            fx = Math.Clamp(fx, 0, W - 1.001f); fy = Math.Clamp(fy, 0, H - 1.001f);
            int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
            float a = Math.Max(0, _t.Height[y0 * W + x0]), b = Math.Max(0, _t.Height[y0 * W + x0 + 1]);
            float c = Math.Max(0, _t.Height[(y0 + 1) * W + x0]), d = Math.Max(0, _t.Height[(y0 + 1) * W + x0 + 1]);
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }

        float[] RainFor(float dx, float dy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            int L = Math.Min(UpwindCells, Math.Max(W, H)); float reach = ShadowReach * Math.Min(W, H);
            var r = new float[W * H];
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float h = Sample(x, y), sum = 0;
                    // 风向不是一条线：主风向 ±25° 三股各算一次再平均，雨影边缘才不是一刀切的直线
                    for (int a = -1; a <= 1; a++)
                    {
                        float ca = MathF.Cos(a * 0.44f), sa = MathF.Sin(a * 0.44f);
                        float ex = dx * ca - dy * sa, ey = dx * sa + dy * ca;
                        float shadow = 0, up = h;
                        for (int s = 2; s <= L; s += 2)
                        {
                            float uh = Sample(x - ex * s, y - ey * s);
                            if (s == 24) up = uh;
                            float sh = (uh - h) * MathF.Exp(-s / reach);
                            if (sh > shadow) shadow = sh;
                        }
                        float lift = Math.Min(1.3f, Math.Max(0, h - up) / 300f + h / 4000f);
                        sum += BaseRain * (1 + lift) * MathF.Exp(-shadow / ShadowScale);
                    }
                    r[i] = sum / 3;
                }
            });
            // 平滑：气团是连续的，三遍 5×5 均值
            var tmp = new float[W * H];
            for (int pass = 0; pass < 3; pass++)
            {
                Par.For(0, H, y =>
                {
                    for (int x = 0; x < W; x++)
                    {
                        float s = 0; int k = 0;
                        for (int yy = Math.Max(0, y - 2); yy <= Math.Min(H - 1, y + 2); yy++)
                            for (int xx = Math.Max(0, x - 2); xx <= Math.Min(W - 1, x + 2); xx++) { s += r[yy * W + xx]; k++; }
                        tmp[y * W + x] = s / k;
                    }
                });
                (r, tmp) = (tmp, r);
            }
            return r;
        }

        // 年际起伏：AR(1)，每年一片成片的噪声；同种子可重现
        public float YearAnomaly(int year, int x, int y)
        {
            float a = 0;
            for (int k = Math.Max(0, year - 12); k <= year; k++) a = Persist * a + 0.8f * Noise.Fbm(x / 1500f + k * 3.7f, y / 1500f, Seed + 400, 2) / 0.71f;
            return Math.Clamp(a, -1.5f, 1.5f);
        }

        public float Temp(int i, int month, float anomaly = 0)
            => MeanTemp - SeasonAmp * MathF.Cos(2 * MathF.PI * (month - 1) / 12f) - Lapse * Math.Max(0, _t.Height[i]) + AnomTemp * anomaly;

        // 本月降雨（mm）
        public float Rain(int i, int month, float anomaly = 0)
        {
            float year = month >= 4 && month <= 9 ? AnnualRainSummer[i] : AnnualRainWinter[i];
            return year * RainShare[month - 1] * Math.Clamp(1 + AnomRain * anomaly, 0.3f, 2f);
        }

        // 风速倍数：山挡风（下风面小、迎风面大）
        public float WindSpeed(int i, int month) => (month >= 4 && month <= 9 ? WindSummer : WindWinter)[i];

        // 风被山挡：顺风往回看，上风处比这里高出越多、离得越近，这里越背风；山顶、迎风坡（比上风近处高）风大
        public const float LeeScale = 250, LeeReachCells = 60;   // 米；背风随距离恢复的尺度（格）
        float[] WindFor(float dx, float dy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            int L = Math.Min(UpwindCells, Math.Max(W, H)); float reach = Math.Min(LeeReachCells, 0.25f * Math.Min(W, H));
            var r = new float[W * H];
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    float h = Sample(x, y), lee = 0, up = Sample(x - dx * 6, y - dy * 6);
                    for (int s = 2; s <= L; s += 2)
                    {
                        float sh = (Sample(x - dx * s, y - dy * s) - h) * MathF.Exp(-s / reach);
                        if (sh > lee) lee = sh;
                    }
                    float expose = 1 + Math.Max(0, h - up) / 150f + h / 3000f;
                    r[y * W + x] = Math.Clamp(expose * MathF.Exp(-lee / LeeScale), 0.2f, 2f);
                }
            });
            return r;
        }
    }
}
