// 形（阶段 1b-2a）：地下分层、细格挖堆、塌落、构件支撑、封闭空间、细格水
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class ShapeTests
{
    static Land L(int seed = 11) { var t = new Land(seed); t.Build(); return t; }

    public static void Register()
    {
        T.Case("地下分层：同一处同一深度永远同一种料；从上到下土、碎石、岩；断层上能挖到矿；取料体积守恒", () =>
        {
            var t = L(); int n = WorldField.GW * WorldField.GH;
            int land = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Crack[i] < 0.05f);
            T.Eq(Mat.Soil, Strata.MatAt(t, land, 0.01f), "最上面是表土");
            T.Eq(Mat.Gravel, Strata.MatAt(t, land, t.Soil[land] + 0.01f), "表土下是风化层");
            var deep = Strata.MatAt(t, land, 40);
            T.True(deep == Mat.Stone || deep == Mat.Igneous, "深处是岩");
            T.Eq(Strata.MatAt(t, land, 3.3f), Strata.MatAt(t, land, 3.3f), "确定");
            for (float d = 0; d < 60; d += 0.5f) T.True(Strata.MatAt(t, land, d) != Mat.Ore, "离断层远的地方挖不到矿");
            int ore = Enumerable.Range(0, n).First(i => t.Height[i] > 0 && t.Rock[i] == RockKind.Ore);
            float top = t.Soil[ore] + Strata.GravelThick(t, ore);
            T.Eq(Mat.Ore, Strata.MatAt(t, ore, top + 0.1f), "矿岩露头格：风化层下就是矿");
            var got = new Dictionary<Mat, float>();
            Strata.Take(t, ore, 0, 30, 1f, got);
            T.Near(30, got.Values.Sum(), 1e-3, "取 30 m 深、1 m² 的柱子，共 30 m³");
            T.True(got[Mat.Soil] > 0 && got[Mat.Gravel] > 0 && got[Mat.Ore] > 0, "土、碎石、矿都有");
        });
            T.Case("细格：只在动过的大格存；挖到什么得到什么；料守恒；挖深堆高改大格地势并要求重算流向", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.1f);
            int bx = big % WorldField.GW, by = big / WorldField.GW, fx = bx * 10 + 4, fy = by * 10 + 4;
            T.True(s.Patches.Count == 0, "开局一个细格都不存");
            float h0 = t.Height[big], surf0 = s.SurfaceAt(fx, fy);
            var got = s.Dig(fx, fy, 1.5f);
            T.Eq(1, s.Patches.Count, "动了一个大格，只存它");
            T.Near(1.5, got.Values.Sum(), 1e-4, "挖 1.5 m 深、1 m²，得 1.5 m³");
            T.True(got.ContainsKey(Mat.Soil), "先挖到表土");
            T.Near(surf0 - 1.5, s.SurfaceAt(fx, fy), 1e-4, "地面低了 1.5 m");
            T.Near(h0 - 1.5 / 100, t.Height[big], 1e-4, "大格平均地势跟着变");
            T.True(s.RerouteDirty, "地势变了，要重算流向");
            // 堆回去：先挖出的料原样堆回，地面复原
            foreach (var kv in got) s.Pile(fx, fy, kv.Key, kv.Value);
            T.Near(surf0, s.SurfaceAt(fx, fy), 1e-4, "堆回去地面复原");
            var again = s.Dig(fx, fy, 1.5f);
            T.Near(1.5, again.Values.Sum(), 1e-4, "再挖：先取堆上去的");
            T.Near(got[Mat.Soil], again.TryGetValue(Mat.Soil, out var v) ? v : 0, 1e-4, "取回来的还是原来那些料");
        });
        T.Case("塌落：土堆塌成安息角，料不增不减；凿进岩里的直壁不塌；天然坡不因被动而塌", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int GW = WorldField.GW;
            float Flatness(int i) => new[] { 0, 1, -1, GW, -GW, GW + 1, GW - 1, -GW + 1, -GW - 1 }.Max(d => t.Slope[i + d]);   // 连同周围一圈的最大坡度
            int big = Enumerable.Range(GW + 1, n - 2 * GW - 2).Where(i => t.Height[i] > 20 && t.Crack[i] < 0.05f).OrderBy(Flatness).First();   // 最平的一处陆地（细格插值不被邻格的坡带斜）
            int fx = big % WorldField.GW * 10 + 5, fy = big / WorldField.GW * 10 + 5;
            float baseSum() { float a = 0; for (int x = fx - 6; x <= fx + 6; x++) for (int y = fy - 6; y <= fy + 6; y++) a += s.SurfaceAt(x, y); return a; }
            float before = baseSum();
            s.Pile(fx, fy, Mat.Soil, 6);   // 一格上堆 6 m³（6 m 高的土柱）
            float maxStep = 0;
            for (int x = fx - 6; x <= fx + 6; x++)
                for (int y = fy - 6; y <= fy + 6; y++)
                    foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                        maxStep = Math.Max(maxStep, Math.Abs(s.SurfaceAt(x, y) - s.SurfaceAt(x + dx, y + dy)) - Math.Abs(s.NatAt(x, y) - s.NatAt(x + dx, y + dy)));
            T.True(maxStep <= Shape.Repose + 1e-3f, $"相邻高差不超过安息角：{maxStep:F3}");
            T.Near(before + 6, baseSum(), 1e-2, "料不增不减（地面总抬高 6 m³）");
            T.True(s.SurfaceAt(fx, fy) - s.NatAt(fx, fy) < 3, "土柱塌矮了");
            // 岩：先把土和碎石挖掉，再往岩里凿 3 m 的直坑，坑壁不塌
            int g = big; float loose = t.Soil[g] + Strata.GravelThick(t, g);
            int rx = fx + 3, ry = fy - 3;
            for (int x = rx - 3; x <= rx + 3; x++) for (int y = ry - 3; y <= ry + 3; y++) s.Dig(x, y, loose + 0.01f);
            float wall = s.SurfaceAt(rx + 1, ry);
            s.Dig(rx, ry, 3);
            T.Near(wall, s.SurfaceAt(rx + 1, ry), 1e-4, "岩壁不塌");
            T.True(s.SurfaceAt(rx + 1, ry) - s.SurfaceAt(rx, ry) > 2.9f, "坑是直壁");
        });
        T.Case("构件：顶要靠墙柱撑着，跨度看材料；拆柱，它撑的顶塌成一堆料；拆下收回八成；打得坏；会损耗", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).Where(i => t.Height[i] > 50).OrderBy(i => t.Slope[i]).First();   // 最平的一处陆地
            int x0 = big % WorldField.GW * 10 + 1, y0 = big / WorldField.GW * 10 + 1;
            T.True(s.Place(x0, y0, PartKind.Pillar, Mat.Stone), "立一根石柱");
            // 木梁顶：从柱子往东一路铺 6 格，跨度 4，第 5、6 格撑不住
            for (int k = 1; k <= 6; k++) s.Place(x0 + k, y0, PartKind.Roof, Mat.Wood);
            for (int k = 1; k <= 4; k++) T.Eq(PartKind.Roof, s.PartAt(x0 + k, y0).Kind, $"第 {k} 格顶撑得住");
            T.Eq(PartKind.None, s.PartAt(x0 + 5, y0).Kind, "第 5 格塌了");
            T.True(s.SurfaceAt(x0 + 5, y0) > s.NatAt(x0 + 5, y0), "塌下来成了地上的一堆料");
            // 拆柱：它撑着的顶全塌
            float surf = s.SurfaceAt(x0, y0);
            var back = s.Remove(x0, y0);
            T.Near(0.8 * Shape.VolumeOf(PartKind.Pillar), back.Values.Sum(), 1e-4, "拆下收回八成");
            T.True(s.SurfaceAt(x0, y0) > surf, "剩下两成落在原地");
            for (int k = 1; k <= 4; k++) T.Eq(PartKind.None, s.PartAt(x0 + k, y0).Kind, "没了支撑，顶全塌");
            // 打坏
            s.Place(x0, y0 + 3, PartKind.Wall, Mat.Soil);
            T.True(!s.Damage(x0, y0 + 3, 1), "轻打不坏");
            T.True(s.Damage(x0, y0 + 3, 1000), "重打就坏");
            T.Eq(PartKind.None, s.PartAt(x0, y0 + 3).Kind, "坏了就没了");
            // 损耗：茅草顶几年就烂，石墙几百年
            s.Place(x0 + 2, y0 + 5, PartKind.Wall, Mat.Stone); s.Place(x0 + 3, y0 + 5, PartKind.Roof, Mat.Thatch);
            for (int m = 0; m < 12 * 10; m++) s.Step((m % 12) + 1);
            T.Eq(PartKind.Wall, s.PartAt(x0 + 2, y0 + 5).Kind, "石墙十年还在");
            T.Eq(PartKind.None, s.PartAt(x0 + 3, y0 + 5).Kind, "茅草顶十年烂了");
        });
        T.Case("封闭空间：墙围住、顶盖满才算屋子；开门就不算；屋里温差比外面小；墙挡视线", () =>
        {
            var t = L(); var c = new Climate(11, t); c.Build();
            var s = new Shape(t, c, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).Where(i => t.Height[i] > 50).OrderBy(i => t.Slope[i]).First();   // 最平的一处陆地
            int x0 = big % WorldField.GW * 10 + 2, y0 = big / WorldField.GW * 10 + 2;
            // 5×5 的土墙圈，南墙中间一扇门；里面 3×3 铺木顶
            for (int i = 0; i < 5; i++) { s.Place(x0 + i, y0, i == 2 ? PartKind.Door : PartKind.Wall, i == 2 ? Mat.Wood : Mat.Soil); s.Place(x0 + i, y0 + 4, PartKind.Wall, Mat.Soil); }
            for (int j = 1; j < 4; j++) { s.Place(x0, y0 + j, PartKind.Wall, Mat.Soil); s.Place(x0 + 4, y0 + j, PartKind.Wall, Mat.Soil); }
            T.Eq(0, s.RoomAt(x0 + 2, y0 + 2), "没顶不算屋子");
            for (int i = 1; i < 4; i++) for (int j = 1; j < 4; j++) s.Place(x0 + i, y0 + j, PartKind.Roof, Mat.Wood);
            int room = s.RoomAt(x0 + 2, y0 + 2);
            T.True(room > 0 && s.Sheltered(x0 + 1, y0 + 3), "围上、盖满就是屋子，挡风雨");
            T.Eq(0, s.RoomAt(x0 + 6, y0 + 2), "墙外不算");
            s.SetDoor(x0 + 2, y0, true);
            T.Eq(0, s.RoomAt(x0 + 2, y0 + 2), "开门就不封闭");
            s.SetDoor(x0 + 2, y0, false);
            room = s.RoomAt(x0 + 2, y0 + 2); T.True(room > 0, "关门又封闭");
            // 屋里温差：跑两年，记第二年的冷暖幅度
            float inMin = 99, inMax = -99, outMin = 99, outMax = -99;
            for (int m = 0; m < 24; m++)
            {
                int mo = (m % 12) + 1; s.Step(mo);
                if (m < 12) continue;
                float ti = s.RoomTemp(s.RoomAt(x0 + 2, y0 + 2)), to = c.Temp(big, mo);
                inMin = Math.Min(inMin, ti); inMax = Math.Max(inMax, ti); outMin = Math.Min(outMin, to); outMax = Math.Max(outMax, to);
            }
            T.True(inMax - inMin < 0.8f * (outMax - outMin), $"屋里温差 {inMax - inMin:F1} 小于外面 {outMax - outMin:F1}");
            T.True(s.LineBlocked(x0 - 2, y0 + 2, x0 + 2, y0 + 2), "墙挡视线");
            T.True(!s.LineBlocked(x0 - 2, y0 + 6, x0 + 6, y0 + 6), "空地不挡");
        });
        T.Case("细格水：总量守恒；渠把河水引过来；堤挡水；下雨地窖进水；挖到水位出水", () =>
        {
            var t = L(); var c = new Climate(11, t); c.Build(); var w = new Water(t, c); w.Build();
            for (int m = 0; m < 120; m++) w.Step((m % 12) + 1, m / 12);
            var s = new Shape(t, c, w); w.Fine = s;
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            void Month(int m) { if (s.RerouteDirty) { w.Reroute(); s.RerouteDirty = false; } w.Step((m % 12) + 1, m / 12); s.Step((m % 12) + 1); }
            double total0 = w.TotalVolume();

            // 渠：河边一个比河面高的干格，挖一条从河那边进来的深沟，沟里会有水
            int river = Enumerable.Range(0, n).Where(i => t.Height[i] > 30).OrderByDescending(i => w.Flow[i]).First();
            int rx = river % W, ry = river / W; float level = t.Height[river] + w.Surf[river] / 100;
            var side = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d => { int j = (ry + d.Item2) * W + rx + d.Item1; return t.Height[j] > level + 0.5f && w.Down[river] != j; });
            int dry = (ry + side.Item2) * W + rx + side.Item1;
            float dig = t.Height[dry] - level + 1.5f;
            for (int k = 0; k < 10; k++)
            {
                // 沟沿着朝河的方向、横穿这个大格（10 格长、1 格宽），挖到河面以下
                int fx = (rx + side.Item1) * 10 + (side.Item1 != 0 ? (side.Item1 > 0 ? k : 9 - k) : 5);
                int fy = (ry + side.Item2) * 10 + (side.Item2 != 0 ? (side.Item2 > 0 ? k : 9 - k) : 5);
                for (float d = 0; d < dig; d += 1) s.Dig(fx, fy, Math.Min(1, dig - d));
            }
            for (int m = 0; m < 6; m++) Month(m);
            T.True(s.Get(dry).Depth.Sum() > 0.5f, $"沟里有水：{s.Get(dry).Depth.Sum():F2} m³");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");

            // 堤：干平地上，西半边灌 1 m 水，中间一道 2 m 高的土堤，东半边不进水
            int flat = Enumerable.Range(W, n - 2 * W).Where(i => t.Height[i] > 20 && !s.Owned[i] && w.Surf[i] < 1 && w.Flow[i] < 50 && w.Fill[i] <= t.Height[i] + 0.01f && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W])).OrderBy(i => t.Slope[i]).First();   // 最平的干地
            int bx = flat % W * 10, by = flat / W * 10;
            for (int y = 0; y < 10; y++) s.Pile(bx + 5, by + y, Mat.Soil, 2);
            var pf = s.Get(flat);
            for (int y = 0; y < 10; y++) for (int x = 0; x < 4; x++) s.AddWater(bx + x, by + y, 1);   // 水从海里挪来，总量不变
            double total1 = w.TotalVolume();
            w.Step(6, 20);
            float east = 0; for (int y = 0; y < 10; y++) for (int x = 6; x < 10; x++) east += pf.Depth[y * 10 + x];
            float rainE = c.Rain(flat, 6, 0) / 1000f * 16;   // 东半边 16 格本身接的雨
            T.True(east < rainE + 0.05f, $"堤东边没进水：{east:F3}（本月雨 {rainE:F3}）");
            T.Near(total1, w.TotalVolume(), total1 * 1e-6, "守恒");

            // 地窖：平地挖 2×2、2 m 深的坑，下一年雨，坑里有水
            int cel = Enumerable.Range(W, n - 2 * W).Where(i => t.Height[i] > 20 && !s.Owned[i] && c.AnnualRain[i] > 600 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W])).OrderBy(i => t.Slope[i]).First();   // 最平的一处
            int cx = cel % W * 10 + 4, cy = cel / W * 10 + 4;
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) s.Dig(cx + x, cy + y, 2);
            for (int m = 0; m < 12; m++) Month(m);
            T.True(s.Get(cel).Depth[4 * 10 + 4] > 0.01f, "地窖进水");

            // 井：挖到地下水位以下，坑底渗出水，地下水变少
            int well = Enumerable.Range(0, n).First(i => t.Height[i] > 30 && !s.Owned[i] && w.Ground[i] > 0.6f * w.GroundCap(i) && t.Soil[i] > 1 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
            int wx = well % W * 10 + 5, wy = well / W * 10 + 5;
            float g0 = w.Ground[well];
            s.Dig(wx, wy, t.Soil[well] + 1);
            Month(0);
            T.True(s.Get(well).Depth[5 * 10 + 5] > 0.1f, "井里出水");
            T.True(w.Ground[well] < g0, "地下水变少");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "全程守恒");
        });
        T.Case("细格水斜向：四邻都高、只有斜邻低的坑，水从角上斜着流走；斜上游来的水落在角上；守恒", () =>
        {
            var t = L(); int W = WorldField.GW, n = W * WorldField.GH;
            int b = Enumerable.Range(0, n).First(i => i % W > 3 && i / W > 3 && Enumerable.Range(-2, 5).All(dy => Enumerable.Range(-2, 5).All(dx => t.Height[i + dy * W + dx] > 80)));
            float h = t.Height[b];
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) t.Height[b + dy * W + dx] = h + 2;
            t.Height[b] = h; t.Height[b + W + 1] = h - 30;
            var c = new Climate(11, t); c.Build(); var w = new Water(t, c); w.Build();
            var s = new Shape(t, c, w); w.Fine = s;
            void Month(int m) { if (s.RerouteDirty) { w.Reroute(); s.RerouteDirty = false; } w.Step((m % 12) + 1, m / 12); }
            int bx = b % W * 10, by = b / W * 10;
            for (int y = 0; y < 10; y++) for (int x = 0; x < 10; x++) s.AddWater(bx + x, by + y, 1);
            var p = s.Get(b);
            double total0 = w.TotalVolume();
            float before = p.Depth.Sum();
            for (int m = 0; m < 12; m++) Month(m);
            float after = p.Depth.Sum();
            T.True(after < before * 0.3f, $"坑里的水斜着流走了：{before:F1} → {after:F1} m³（角 {p.Surface(99) - h:F2}、中 {p.Surface(55) - h:F2}）");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");
            // 斜上游来水落在角上
            var s2 = new Shape(t, c, w); w.Fine = s2; var p2 = s2.Touch(b);
            float d0 = p2.Depth[0], d1 = p2.Depth[1];
            s2.Inflow(b, b - W - 1, 10);
            T.Near(d1, p2.Depth[1], 1e-6, "旁边的边格不分");
            T.Near(10, p2.Depth[0] - d0, 1e-3, "西北斜上游来的 10 m³ 全落在西北角");
        });
        T.Case("细格水环堤：一个大格里一圈 2 m 土堤，堤外灌水，堤内只有自己的雨", () =>
        {
            var t = L(); int W = WorldField.GW, n = W * WorldField.GH;
            int flat = Enumerable.Range(0, n).First(i => i % W > 3 && i / W > 3 && Enumerable.Range(-2, 5).All(dy => Enumerable.Range(-2, 5).All(dx => t.Height[i + dy * W + dx] > 80)));
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) t.Height[flat + dy * W + dx] = t.Height[flat];   // 一片平地
            var c = new Climate(11, t); c.Build(); var w = new Water(t, c); w.Build();
            var s = new Shape(t, c, w); w.Fine = s;
            int bx = flat % W * 10, by = flat / W * 10;
            for (int x = 2; x <= 7; x++) for (int y = 2; y <= 7; y++) if (x == 2 || x == 7 || y == 2 || y == 7) s.Pile(bx + x, by + y, Mat.Soil, 2);
            var p = s.Get(flat);
            for (int x = 0; x < 10; x++) for (int y = 0; y < 10; y++) if (x < 2 || x > 7 || y < 2 || y > 7) s.AddWater(bx + x, by + y, 1);
            double total0 = w.TotalVolume(); float rain = 0;
            for (int m = 5; m < 8; m++) { w.Step(m, 20); rain += c.Rain(flat, m, 0) / 1000f * 16; }
            float inside = 0; for (int x = 3; x <= 6; x++) for (int y = 3; y <= 6; y++) inside += p.Depth[y * 10 + x];
            T.True(inside < rain + 0.05f, $"环内没进水：{inside:F3}（雨 {rain:F3}）");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");
        });
            T.Case("接入世界：WorldField 带着细格走；改地势后下个月自动重算流向；100 个动过的大格每月多花的时间有上限", () =>
        {
            var f = new WorldField { Seed = 4 }; f.Init();
            T.True(f.Shape != null && f.Water.Fine == f.Shape, "世界带着细格");
            int W = WorldField.GW, n = W * WorldField.GH;
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 30).Take(100).ToList();
            double total0 = f.Water.TotalVolume();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int m = 0; m < 12; m++) { f.Step(); f.Tick++; }
            double baseMs = sw.Elapsed.TotalMilliseconds / 12;
            foreach (int i in land) f.Shape.Dig(i % W * 10 + 3, i / W * 10 + 3, 1.2f);
            T.True(f.Shape.RerouteDirty, "挖了要重算");
            sw.Restart();
            for (int m = 0; m < 12; m++) { f.Step(); f.Tick++; }
            double withMs = sw.Elapsed.TotalMilliseconds / 12;
            T.True(!f.Shape.RerouteDirty, "下个月已重算");
            T.Near(total0, f.Water.TotalVolume(), total0 * 1e-5, "水守恒");
            Console.WriteLine($"      细格开销：每月 {withMs - baseMs:F1} ms（100 个动过的大格；基线 {baseMs:F1} ms）");
            T.True(withMs - baseMs < 60, $"100 个动过的大格每月多花 < 60 ms：{withMs - baseMs:F1}");
        });
    }
}
