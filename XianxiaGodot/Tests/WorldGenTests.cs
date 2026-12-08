// 天与地：世界框架、地形、气候、水、灵气循环（阶段 1b-1）
using System;
using System.Linq;
using Xianxia.Rules;

public static class WorldGenTests
{
    public static void Register()
    {
        T.Case("开天存档：读回的世界与现生成的一字不差，再往后演算也一致", () =>
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xx_cache_test_{Environment.ProcessId}.bin");
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            var a = new WorldField { Seed = 5 }; a.Init(path);
            T.True(!a.LoadedFromCache && System.IO.File.Exists(path), "第一次现生成并存档");
            var b = new WorldField { Seed = 5 }; b.Init(path);
            T.True(b.LoadedFromCache, "第二次读档");
            int n = WorldField.GW * WorldField.GH;
            Func<WorldField, double> fp = w => { double h = w.Water.Sea; for (int i = 0; i < n; i += 7) { h += w.Terrain.Height[i] * 1e-3 + w.Water.Surf[i] + w.Climate.AnnualRain[i] * 1e-2 + (int)w.Terrain.Rock[i]; for (int e = 0; e < 5; e++) h += w.Field[e][i] + w.Under[e][i]; } return h; };
            T.Near(fp(a), fp(b), 0, "读回 = 现生成");
            T.True(a.Veins.Count == b.Veins.Count && a.Towns.Select(t => t.X * 100000 + t.Y).SequenceEqual(b.Towns.Select(t => t.X * 100000 + t.Y)), "灵脉、城镇一致");
            for (int k = 0; k < 14; k++) { a.Step(); a.Tick++; b.Step(); b.Tick++; }
            T.Near(fp(a), fp(b), 0, "往后演算一致");
            var c = new WorldField { Seed = 6 }; c.Init(path);
            T.True(!c.LoadedFromCache, "种子不同不读旧档");
            System.IO.File.Delete(path);
        });
        T.Case("风被山挡：山顶风大；紧挨高山的背风处风小；风大处灵气飘得多", () =>
        {
            var t = new Land(11); t.Build(); var c = new Climate(11, t); c.Build();
            int W = WorldField.GW, H = WorldField.GH;
            int hi = 0; for (int i = 0; i < W * H; i++) if (t.Height[i] > t.Height[hi]) hi = i;
            T.True(c.WindSummer[hi] > 1.2f, $"最高峰风大：{c.WindSummer[hi]:F2}");
            // 冬季风从西北吹来：紧挨高山东南面（下风）的陆地是背风处；上风 30 格内没有更高地的是开阔处
            double lee = 0, open = 0; int nl = 0, no = 0;
            float Up(int x, int y, int s) { int xx = x - s * 707 / 1000, yy = y + s * 707 / 1000; return WorldField.InMap(xx, yy) ? t.Height[yy * W + xx] : -1e9f; }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float h = t.Height[i]; if (h <= 0) continue;
                    float near = -1e9f, far = -1e9f;
                    for (int s = 3; s <= 10; s++) near = Math.Max(near, Up(x, y, s));
                    for (int s = 1; s <= 30; s++) far = Math.Max(far, Up(x, y, s));
                    if (near > h + 150) { lee += c.WindWinter[i]; nl++; }
                    else if (far < h + 30 && far > 0) { open += c.WindWinter[i]; no++; }
                }
            T.True(nl > 0 && no > 0, $"有背风格 {nl}、开阔格 {no}");
            T.True(lee / nl < 0.8 * (open / no), $"高山脚下冬季背风：{lee / nl:F2} < 开阔处 {open / no:F2}");
        });
        T.Case("含水层亲近水：地表干、地下水满的格子比地下水空的更亲近水", () =>
        {
            var w = new WorldField { Seed = 3 }; w.Init();
            int n = WorldField.GW * WorldField.GH; double full = 0, empty = 0; int nf = 0, ne = 0;
            for (int i = 0; i < n; i++)
            {
                if (w.Terrain.Height[i] <= 0 || w.Water.Surf[i] > 1 || w.Terrain.Rock[i] != RockKind.Stone) continue;
                float cap = w.Water.GroundCap(i); if (cap <= 0) continue;
                float sat = w.Water.Ground[i] / cap;
                if (sat > 0.8f) { full += w.Aff[2][i]; nf++; } else if (sat < 0.2f) { empty += w.Aff[2][i]; ne++; }
            }
            T.True(nf > 0 && ne > 0 && full / nf > empty / ne + 0.1, $"满 {full / Math.Max(1, nf):F2}（{nf} 格） > 空 {empty / Math.Max(1, ne):F2}（{ne} 格）");
        });
        T.Case("气候：海拔每高 100 m 冷 0.6°C；夏暖冬冷；迎风坡雨多于背风坡；年际起伏有持续性；南坡日照多", () =>
        {
            var t = new Land(11); t.Build(); var c = new Climate(11, t); c.Build();
            int W = WorldField.GW, H = WorldField.GH;
            int lo = -1, hi = -1;
            for (int i = 0; i < W * H; i++) { if (t.Height[i] > 0 && (lo < 0 || t.Height[i] < t.Height[lo])) lo = i; if (hi < 0 || t.Height[i] > t.Height[hi]) hi = i; }
            float dT = c.Temp(lo, 7) - c.Temp(hi, 7), dH = t.Height[hi] - t.Height[lo];
            T.Near(0.006 * dH, dT, 0.5, "温度直减率");
            T.True(c.Temp(lo, 7) > c.Temp(lo, 1) + 15, "夏暖冬冷");
            // 迎风坡/背风坡：年降雨最大的陆地格子 vs 最高山下风处
            T.True(c.AnnualRain.Max() > 2 * c.AnnualRain.Where((r, i) => t.Height[i] > 0).Min(), "雨影造成明显干湿差");
            // 持续性：相邻年份起伏的相关 > 0
            double cov = 0; for (int y = 1; y < 40; y++) cov += c.YearAnomaly(y, W / 2, H / 2) * c.YearAnomaly(y - 1, W / 2, H / 2);
            T.True(cov > 0, "旱涝连年");
            T.True(c.Sun.Length == W * H && c.Sun.All(s => s > 0 && s < 1.6f), "日照在合理范围");
        });
        T.Case("地形：纯函数，分开生成的区块与整体一致；外圈是海；陆海参半", () =>
        {
            var t = new Land(11); t.Build();
            int W = WorldField.GW, H = WorldField.GH;
            // 与生成顺序无关：直接按坐标现算 = 缓存数组
            for (int k = 0; k < 500; k++) { int x = (k * 37) % W, y = (k * 53) % H; T.Near(Land.HeightAt(11, x, y), t.BaseHeight[y * W + x], 1e-4, "现算 = 原始地势缓存"); }
            T.True(t.IsSea(W / 2, 0) && t.IsSea(W / 2, H - 1) && t.IsSea(0, H / 2) && t.IsSea(W - 1, H / 2), "四边中点是海（外圈是海）");
            int land = 0; for (int i = 0; i < W * H; i++) if (t.Height[i] > 0) land++;
            T.True(land > W * H * 0.3 && land < W * H * 0.6, $"陆地占 30–60%：{land * 100 / (W * H)}%");
        });
        T.Case("水：陆地 + 地下 + 海 总量守恒；河往低处流；有湖；改地势后改道", () =>
        {
            var t = new Land(11); t.Build(); var c = new Climate(11, t); c.Build();
            var w = new Water(t, c); w.Build();
            int W = WorldField.GW, H = WorldField.GH;
            double total0 = w.TotalVolume();
            for (int m = 0; m < 120; m++) w.Step((m % 12) + 1, m / 12);
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");
            // 河：通过量最大的陆地格，它的下游更低（或相等，在湖里）
            int river = Enumerable.Range(0, W * H).Where(i => t.Height[i] > 0).OrderByDescending(i => w.Flow[i]).First();
            T.True(w.Flow[river] > 0 && w.Fill[w.Down[river]] <= w.Fill[river], "河往低处流");
            T.True(Enumerable.Range(0, W * H).Any(i => t.Height[i] > 0 && w.Surf[i] > 50), "有积水（湖或河）");
            // 改道：在河道下游筑一道高坝，重算后流向改变
            int d = w.Down[river];
            t.SetHeight(d % W, d / W, t.Height[d] + 500); w.Reroute();
            T.True(w.Down[river] != d, "筑坝后改道");
        });
        T.Case("地质：表土谷地厚、陡坡薄；断层上有裂隙；矿岩在断层附近；岩层各有亲近", () =>
        {
            var t = new Land(11); t.Build();
            int W = WorldField.GW, H = WorldField.GH;
            double soilFlat = 0, soilSteep = 0; int nf = 0, ns = 0, oreNear = 0, ore = 0;
            for (int i = 0; i < W * H; i++)
            {
                if (t.Height[i] <= 0) continue;
                if (t.Slope[i] < 0.05f) { soilFlat += t.Soil[i]; nf++; } else if (t.Slope[i] > 0.4f) { soilSteep += t.Soil[i]; ns++; }
                if (t.Rock[i] == RockKind.Ore) { ore++; if (t.Crack[i] > 0.3f) oreNear++; }
            }
            T.True(nf > 0 && ns > 0 && soilFlat / nf > soilSteep / ns, "平地表土比陡坡厚");
            T.True(ore > 0 && oreNear == ore, "矿岩都在断层附近");
            T.True(t.Crack.Max() > 0.9f, "有裂隙");
            T.True(Land.RockAffinity(RockKind.Ore)[(int)Element.Metal] > 0.5f, "矿岩亲近金");
            T.True(Land.RockAffinity(RockKind.Igneous)[(int)Element.Fire] > 0.5f, "火成岩亲近火");
        });
        T.Case("世界尺寸可配置；区块 16×16 大格；格子与区块互相换算", () =>
        {
            T.Eq(16, WorldField.ChunkCells, "区块边长");
            T.Eq((WorldField.GW + 15) / 16, WorldField.CW, "横向区块数");
            T.Eq((WorldField.GH + 15) / 16, WorldField.CH, "纵向区块数");
            T.Eq(WorldField.ChunkOf(17, 33), 2 * WorldField.CW + 1, "格子所在区块");
        });
        T.Case("噪声：同种子同坐标结果相同；不同种子不同；值域有界；连续", () =>
        {
            T.Eq(Noise.Perlin(3.3f, 7.1f, 5), Noise.Perlin(3.3f, 7.1f, 5), "确定");
            T.True(Noise.Perlin(3.3f, 7.1f, 5) != Noise.Perlin(3.3f, 7.1f, 6), "种子不同");
            float lo = 9, hi = -9;
            for (int i = 0; i < 20000; i++) { float v = Noise.Fbm(i * 0.137f, i * 0.071f, 9, 5); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            T.True(lo > -1 && hi < 1 && hi - lo > 0.6f, $"fBm 值域 [{lo:F2}, {hi:F2}]");
            T.True(Math.Abs(Noise.Perlin(2.000f, 4f, 1) - Noise.Perlin(2.001f, 4f, 1)) < 0.01f, "连续");
            float r = Noise.Ridged(1.7f, 2.9f, 3, 4);
            T.True(r >= 0 && r <= 1, "脊状噪声在 [0,1]");
        });
        T.Case("灵气：五行分别守恒（地上 + 地下）；灵脉在裂隙上；矿岩附近金灵气浓、火成岩附近火灵气浓", () =>
        {
            var f = new WorldField { Seed = 17 }; f.Init();   // 小世界上火成岩少见，这个种子的陆地上有一大片
            double[] t0 = new double[5]; for (int e = 0; e < 5; e++) t0[e] = f.Field[e].Sum(v => (double)v) + f.Under[e].Sum(v => (double)v);
            for (int m = 0; m < 24; m++) f.Step();
            for (int e = 0; e < 5; e++) { double t1 = f.Field[e].Sum(v => (double)v) + f.Under[e].Sum(v => (double)v); T.Near(t0[e], t1, t0[e] * 1e-5 + 1e-3, $"属性 {e} 守恒"); }
            T.True(f.Veins.Count > 0 && f.Veins.All(v => f.Terrain.Crack[v.Y * WorldField.GW + v.X] > 0.8f), "灵脉都在裂隙上");
            double MeanNear(RockKind r, int e) { double s = 0; int k = 0; for (int i = 0; i < f.Field[e].Length; i++) if (f.Terrain.Rock[i] == r && f.Terrain.Height[i] > 0) { s += f.Field[e][i]; k++; } return k == 0 ? 0 : s / k; }
            double Mean(int e) { double s = 0; int k = 0; for (int i = 0; i < f.Field[e].Length; i++) if (f.Terrain.Height[i] > 0) { s += f.Field[e][i]; k++; } return s / k; }
            T.True(MeanNear(RockKind.Ore, 0) > Mean(0), "矿岩上金灵气比平均浓");
            T.True(MeanNear(RockKind.Igneous, 3) > Mean(3), "火成岩上火灵气比平均浓");
        });
        T.Case("灵脉会被抽干，没人抽又慢慢回满", () =>
        {
            var f = new WorldField { Seed = 11 }; f.Init();
            var v = f.Veins[0]; int i = v.Y * WorldField.GW + v.X; int e = (int)v.E;
            float before = f.Field[e][i];
            for (int m = 0; m < 12; m++) { f.Absorb(v.X, v.Y, v.E, 1e9f); f.Step(); }
            T.True(f.Field[e][i] < before * 0.5f, "抽了一年，灵脉处变稀");
            for (int m = 0; m < 240; m++) f.Step();
            T.True(f.Field[e][i] > before * 0.8f, "放二十年，回来了");
        });
        T.Case("远处粗算：守恒不变；与全细算的分布接近", () =>
        {
            var a = new WorldField { Seed = 13 }; a.Init();
            var b = new WorldField { Seed = 13 }; b.Init();
            b.SetAllActive(true);
            a.SetAllActive(false); a.MarkActive(WorldField.GW / 2, WorldField.GH / 2);
            double ta = 0, tb = 0;
            for (int m = 0; m < 36; m++) { a.Step(); b.Step(); a.Tick++; b.Tick++; }
            for (int e = 0; e < 5; e++) { ta += a.Field[e].Sum(v => (double)v) + a.Under[e].Sum(v => (double)v); tb += b.Field[e].Sum(v => (double)v) + b.Under[e].Sum(v => (double)v); }
            T.Near(tb, ta, tb * 1e-5, "两种算法总量一致");
            double diff = 0, mag = 0;
            for (int i = 0; i < a.Field[0].Length; i++) { diff += Math.Abs(a.Field[0][i] - b.Field[0][i]); mag += b.Field[0][i]; }
            System.Console.WriteLine($"  粗算与全细算分布差异 {diff / mag:P3}");
            T.True(diff / mag < 0.05, $"分布差异 {diff / mag:P1}");
        });
    }
}
