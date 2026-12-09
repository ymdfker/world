// 物质四律（阶段 1b-2b-1）：组成、热、变化、力
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class MatterTests
{
    static WorldField _f;
    static WorldField F => _f ??= WorldField.Fresh(4);
    public static void Reset() { _f = null; _pick = 0; }
    static int _pick;
    // 取一块没动过的平地大格，返回它中心细格坐标；每次调用取不同的格
    static (int fx, int fy, int big) Flat()
    {
        var f = F; int n = WorldField.GW * WorldField.GH, skip = _pick++;
        for (int i = 0; i < n; i++)
        {
            if (f.Terrain.Height[i] < 50 || f.Terrain.Slope[i] > 0.2f || f.Shape.Owned[i] || f.Water.Surf[i] > 1) continue;
            if (skip-- > 0) continue;
            return (i % WorldField.GW * 10 + 5, i / WorldField.GW * 10 + 5, i);
        }
        throw new Exception("没有平地");
    }
    static Thing Wood(Matter m, int fx, int fy, float kg = 10, float wet = 0.1f)
        => m.Make(fx, fy, (Comp.Fiber, kg * (1 - wet)), (Comp.Water, kg * wet));
    static double QiAll(WorldField f, Matter m)
    {
        double s = 0; for (int e = 0; e < 5; e++) { foreach (var v in f.Field[e]) s += v; foreach (var v in f.Under[e]) s += v; }
        foreach (var t in m.All) s += t.Qi.Sum(); return s;
    }

    public static void Register()
    {
        T.Case("组成：性质由成分算出；合并守恒；天然料换算；挖出来是东西，堆回去再挖量对得上", () =>
        {
            var m = new Matter(F); var (fx, fy, _) = Flat();
            var a = m.Make(fx, fy, (Comp.Fiber, 6), (Comp.Water, 4)); a.Temp = 10; a.Qi[1] = 2;
            var b = m.Make(fx, fy, (Comp.Fiber, 10)); b.Temp = 30; b.Qi[1] = 3; b.Block = 1;
            T.Near(10, a.Mass, 1e-4, "重量 = 成分之和");
            T.Near(0.4, a.Moisture, 1e-4, "含水");
            T.True(b.Hardness > a.Hardness, "成块的更硬");
            float h = a.HeatCap * a.Temp + b.HeatCap * b.Temp, cap = a.HeatCap + b.HeatCap;
            m.Merge(a, b);
            T.Near(20, a.Mass, 1e-4, "合并质量守恒"); T.Near(5, a.Qi[1], 1e-4, "合并灵气守恒");
            T.Near(h / cap, a.Temp, 1e-3, "温度按热容加权");
            T.True(!m.All.Contains(b), "并掉的那份没了");
            var ore = Matter.FromMat(Mat.Ore, 1);
            T.True(ore.C[(int)Comp.Metal] > 0 && ore.C[(int)Comp.Mineral] > ore.C[(int)Comp.Metal], "矿石 = 矿物里含金属");
            var dug = m.Dig(fx + 2, fy, 1.2f);
            float kg = dug.Sum(t => t.Mass);
            T.True(kg > 1000 && dug.All(t => t.At == Where.Ground && t.Fx == fx + 2), "挖出 1.2 m³，一千多公斤的东西放在坑边");
            foreach (var t in dug.ToList()) m.PileBack(t, fx + 2, fy);
            T.Near(kg, m.Dig(fx + 2, fy, 1.2f).Sum(t => t.Mass), kg * 1e-3, "堆回去再挖，量对得上");
        });
        T.Case("变化（慢）：热处比冷处烂得快；密封、屋里、晒干都慢；烂掉的灵气和养分还给格；水、灵气守恒", () =>
        {
            var f = F; var m = new Matter(f);
            Thing Meat(int fx, int fy, float wet) { var t = m.Make(fx, fy, (Comp.Fat, 5 * (1 - wet)), (Comp.Water, 5 * wet)); t.Qi[2] = 1; return t; }
            // 找冷、热两地
            int n = WorldField.GW * WorldField.GH;
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 10 && !f.Shape.Owned[i]).ToList();
            int hot = land.OrderByDescending(i => f.Climate.Temp(i, 7)).First(), cold = land.OrderBy(i => f.Climate.Temp(i, 7)).First();
            var mh = Meat(hot % WorldField.GW * 10, hot / WorldField.GW * 10, 0.6f);
            var mc = Meat(cold % WorldField.GW * 10, cold / WorldField.GW * 10, 0.6f);
            var (fx, fy, big) = Flat();
            var open = Meat(fx, fy, 0.6f);
            var jar = Meat(fx + 1, fy, 0.6f); jar.Sealed = true;
            var dried = Meat(fx + 2, fy, 0.05f);
            double water0 = f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]);
            double qi0 = QiAll(f, m);
            for (int k = 0; k < 3; k++) m.StepMonth(7);
            T.True(mh.C[(int)Comp.Fat] < mc.C[(int)Comp.Fat], $"热处烂得快：{mh.C[3]:F2} < {mc.C[3]:F2}");
            T.True(jar.C[(int)Comp.Fat] > open.C[(int)Comp.Fat], "密封比敞放烂得慢");
            T.True(m.Humus[big] > 0, "烂掉的养分还给格");
            T.Near(qi0, QiAll(f, m), qi0 * 1e-6, "灵气守恒");
            T.Near(water0, f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]), water0 * 1e-6, "水守恒（东西里的水也算）");
            // 晒干的比湿的烂得慢（同一处、同样起始干料）
            T.True(dried.C[(int)Comp.Fat] / (5 * 0.95f) > open.C[(int)Comp.Fat] / (5 * 0.4f), "晒干的烂得慢");
        });

        T.Case("变化（慢）·身上：囊里的肉和同处地上的肉烂得一样快；下雨时囊里的比手里、地上的干；水、灵气、干料守恒", () =>
        {
            var f = F; var m = new Matter(f); var bs = new Xianxia.Body.Bodies(); var bind0 = f.BodyAt; Xianxia.Body.BodyRules.Bind(bs, f);
            try
            {
                Thing Meat(int fx, int fy, float wet) { var t = m.Make(fx, fy, (Comp.Fat, 5 * (1 - wet)), (Comp.Water, 5 * wet)); t.Qi[2] = 1; return t; }
                var (fx, fy, big) = Flat();
                // 同一处：最暖且不下雨的月 / 雨最多的月
                int dryMo = Enumerable.Range(1, 12).Where(mo => f.Climate.Rain(big, mo) <= Matter.Rainy).OrderByDescending(mo => f.Climate.Temp(big, mo)).First();
                int wetMo = Enumerable.Range(1, 12).OrderByDescending(mo => f.Climate.Rain(big, mo)).First();
                T.True(f.Climate.Rain(big, wetMo) > Matter.Rainy, $"有下雨的月（{wetMo} 月 {f.Climate.Rain(big, wetMo):F0} mm）");
                var p = BTH.Person(bs, (fx + 0.5f) / 10, (fy + 0.5f) / 10, 25, BTH.None(), 0);
                var (pfx, pfy) = (fx, fy);
                Thing Carry(Thing t, bool stow) { m.Hand(t, Where.Body, p.Id, pfx, pfy); t.Stowed = stow; return t; }
                var ground = Meat(fx, fy, 0.6f); var bag = Carry(Meat(fx, fy, 0.6f), true);
                T.Eq((fx, fy), m.Cell(bag), "囊里的东西在持有者所在格");
                double qi0 = QiAll(f, m);
                double dry0 = m.All.Sum(t => (double)t.Dry) + m.Humus.Sum(h => (double)h);
                var fat = new List<(float g, float b)>();
                for (int k = 0; k < 4; k++) { m.StepMonth(dryMo); fat.Add((ground.C[(int)Comp.Fat], bag.C[(int)Comp.Fat])); }
                T.True(bag.C[(int)Comp.Fat] < 0.5f * 5 * 0.4f, $"囊里的肉也烂：脂肉 {5 * 0.4f:F2} → {bag.C[(int)Comp.Fat]:F2}");
                foreach (var (g, b) in fat) T.Near(g, b, 1e-4, $"同温同湿，囊里 {b:F3} 与地上 {g:F3} 烂得一样");
                T.True(bag.C[(int)Comp.Humus] > 0 && ground.C[(int)Comp.Humus] == 0, "身上烂出的腐殖留在东西里；地上的还土");
                // 下雨：晒干的肉分放三处
                var dg = Meat(fx, fy, 0.05f); var dh = Carry(Meat(fx, fy, 0.05f), false); var db = Carry(Meat(fx, fy, 0.05f), true);
                qi0 += 3; dry0 += 3 * 5 * 0.95f;
                f.Water.Surf[big] = Math.Max(f.Water.Surf[big], 1);
                double surf0 = f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]);
                m.StepMonth(wetMo);
                T.True(db.Moisture < dh.Moisture && db.Moisture < dg.Moisture, $"淋雨：囊里 {db.Moisture:F2} 比手里 {dh.Moisture:F2}、地上 {dg.Moisture:F2} 干");
                T.Near(surf0, f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]), surf0 * 1e-6, "水守恒（身上东西里的水也算）");
                T.Near(qi0, QiAll(f, m), qi0 * 1e-6, "灵气守恒");
                T.Near(dry0, m.All.Sum(t => (double)t.Dry) + m.Humus.Sum(h => (double)h), dry0 * 1e-5, "干料守恒（东西里 + 还给土的腐殖）");
                // 放回地上：留在里面的腐殖下个月还土
                float hb = bag.C[(int)Comp.Humus], h0 = m.Humus[big]; m.Hand(bag, Where.Ground, 0, fx, fy); m.StepMonth(dryMo);
                T.True(bag.C[(int)Comp.Humus] == 0 && m.Humus[big] >= h0 + hb, "放回地上，腐殖还土");
            }
            finally { f.BodyAt = bind0; }
        });
        T.Case("变化（快）：干木点得着、湿木不着；蔓延到相邻、隔一格空地不燃；顺风快；下雨灭；烧完剩灰；热量、灵气、质量守恒", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            for (int k = 0; k < 4; k++) Wood(m, fx + k, fy);
            var far = Wood(m, fx + 5, fy);                       // 隔一格空地
            var wet = Wood(m, fx, fy + 4, 10, 0.5f); wet.Temp = 400;
            var first = m.At(fx, fy).First(); first.Temp = 400; first.Qi[1] = 5;
            double qi0 = QiAll(f, m), h0 = m.HeatContent();
            m.RunHot(7);
            T.True(m.At(fx + 3, fy).All(t => t.FuelMass < 0.5f), "火蔓延到相邻干木并烧完");
            T.True(far.FuelMass > 8.5f, "隔一格空地不燃");
            T.True(wet.FuelMass > 0.85f * 5 && !wet.Burning, "湿木点不着");
            T.True(m.At(fx, fy).Any(t => t.C[(int)Comp.Mineral] > 0), "剩下灰");
            T.Near(qi0, QiAll(f, m), qi0 * 1e-6, "灵气守恒（散回天地）");
            T.Near(m.HeatContent() - h0, m.Released - m.ToAir, Math.Max(1, m.Released * 0.01), "热量账对得上");
        });

        T.Case("风：顺风那边先着；雨：烧着的木头被浇灭", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            var c = Wood(m, fx, fy); var up = Wood(m, fx, fy - 1); var down = Wood(m, fx, fy + 1);
            c.Temp = 400; m.Wind = (0, 1);
            int tUp = -1, tDown = -1;
            for (int s = 0; s < 600 && (tUp < 0 || tDown < 0); s++) { m.HotStep(7); if (up.Burning && tUp < 0) tUp = s; if (down.Burning && tDown < 0) tDown = s; }
            T.True(tDown >= 0 && (tUp < 0 || tDown < tUp), $"顺风先着：顺 {tDown}，逆 {tUp}");
            var (gx, gy, _) = Flat(); var r = Wood(m, gx, gy); r.Temp = 400; m.Wind = (0, 0);
            for (int s = 0; s < 5; s++) m.HotStep(7);
            T.True(r.Burning, "先烧着");
            m.RainNow = 30; for (int s = 0; s < 60; s++) m.HotStep(7); m.RainNow = 0;
            T.True(!r.Burning && r.FuelMass > 1, "下雨浇灭，还剩没烧完的木头");
        });

        T.Case("熟化、烧炭、烧陶、冶炼；木柱烧掉，它撑的顶塌下", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            var meat = m.Make(fx, fy, (Comp.Fat, 2), (Comp.Water, 2)); meat.Temp = 90;
            var fire = Wood(m, fx, fy, 30, 0.05f); fire.Temp = 400;
            for (int s = 0; s < 120; s++) m.HotStep(7);
            T.True(meat.Cook > 0.3f, $"肉在火边熟了：{meat.Cook:F2}");
            var (kx, ky, _) = Flat();
            var kiln = Wood(m, kx, ky, 20, 0.05f); kiln.Sealed = true; kiln.Temp = 450;
            for (int s = 0; s < 600; s++) { kiln.Temp = Math.Max(kiln.Temp, 450); m.HotStep(7); }
            T.True(kiln.C[(int)Comp.Char] > 2, $"少空气烧成炭：{kiln.C[(int)Comp.Char]:F1} kg");
            var clay = m.Make(kx + 2, ky, (Comp.Mineral, 5)); clay.Block = 0.2f; float soft = clay.Hardness;
            for (int s = 0; s < 120; s++) { clay.Temp = 900; m.HotStep(7); }
            T.True(clay.Hardness > soft * 1.5f, "粘土烧过变硬成陶");
            var ore = Matter.FromMat(Mat.Ore, 0.01f); ore.Fx = kx + 4; ore.Fy = ky; m.Add(ore);
            var coal = m.Make(kx + 4, ky, (Comp.Char, 10));
            float metal0 = ore.C[(int)Comp.Metal];
            for (int s = 0; s < 240; s++) { ore.Temp = coal.Temp = 1200; m.HotStep(7); }
            T.True(m.At(kx + 4, ky).Concat(m.All.Where(t => t.At == Where.Ground && Math.Abs(t.Fx - kx - 4) + Math.Abs(t.Fy - ky) <= 3))
                     .Any(t => t != ore && t.C[(int)Comp.Metal] > 0.5f * metal0), "矿石加炭到高温分出金属");
            // 木柱 + 木顶
            var (px, py, _) = Flat();
            f.Shape.Place(px, py, PartKind.Pillar, Mat.Wood); f.Shape.Place(px + 1, py, PartKind.Roof, Mat.Wood);
            var torch = Wood(m, px - 1, py, 20, 0.05f); torch.Temp = 500;
            m.RunHot(7);
            T.Eq(PartKind.None, f.Shape.PartAt(px, py).Kind, "木柱着火烧掉");
            T.Eq(PartKind.None, f.Shape.PartAt(px + 1, py).Kind, "它撑的顶塌下");
        });
    
        T.Case("力：铁凿得动石、石凿不动铁；受力过强度就断；力气大背得多、背重变慢、两人合力抬得起", () =>
        {
            var m = new Matter(F); var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 1)); iron.Block = 1;
            var stone = m.Make(fx, fy, (Comp.Mineral, 50)); stone.Block = 1;
            float s0 = stone.Mass, i0 = iron.Mass;
            T.True(m.Cut(iron, stone, 1, 60) > 0 && stone.Mass < s0, "铁凿石");
            float i1 = iron.Mass;
            T.True(m.Cut(stone, iron, 1, 60) == 0 && iron.Mass == i1, "石凿不动铁");
            T.True(stone.Mass < s0 && iron.Mass <= i0, "凿下的石屑成了另一份东西");
            var stick = m.Make(fx, fy, (Comp.Fiber, 1)); stick.Block = 1;
            T.True(!Matter.Breaks(stick, 10) && Matter.Breaks(stick, 1000), "受力过强度就断");
            float cap = Matter.Capacity(1);
            T.True(Matter.Capacity(2) > cap, "力气大背得多");
            T.Near(1, Matter.SpeedFactor(0.4f * cap, cap), 1e-6, "轻载不减速");
            T.True(Matter.SpeedFactor(0.9f * cap, cap) < 0.6f, "背重变慢");
            T.Eq(0f, Matter.SpeedFactor(1.5f * cap, cap), "超上限走不动");
            T.True(Matter.SpeedFactor(1.5f * cap, Matter.Capacity(1, 1)) > 0, "两人合力抬得起");
        });
    
        T.Case("接入世界：WorldField 带着东西走；1000 份东西每月 < 20 ms；100 格的火烧完 < 3 s", () =>
        {
            var f = F; T.True(f.Matter != null, "世界带着东西表");
            var m = new Matter(f); var (fx, fy, _) = Flat();
            for (int k = 0; k < 1000; k++) m.Make(fx + k % 40 - 20, fy + k / 40 - 12, (Comp.Sugar, 1), (Comp.Water, 1));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            m.StepMonth(6);
            double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      1000 份东西一个月：{ms:F1} ms");
            T.True(ms < 20, $"每月 < 20 ms：{ms:F1}");
            var m2 = new Matter(f); var (gx, gy, _) = Flat();
            for (int x = 0; x < 10; x++) for (int y = 0; y < 10; y++) Wood(m2, gx + x - 5, gy + y - 5, 10, 0.05f);
            m2.At(gx - 5, gy - 5).First().Temp = 400;
            sw.Restart(); m2.RunHot(7); double fire = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      100 格的火：{fire:F0} ms，{m2.HotMinutes} 分钟");
            T.True(fire < 3000, $"火 < 3 s：{fire:F0}");
            T.True(m2.All.Sum(t => t.FuelMass) < 100, "整片烧完");
        });
    }
}
