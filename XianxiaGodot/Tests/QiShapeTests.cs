// 痕迹与灵气的形状（阶段 1b-2b-2）
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class QiShapeTests
{
    static WorldField _f;
    static WorldField F => _f ??= WorldField.Fresh(4);
    public static void Reset() { _f = null; _pick = 0; }
    static int _pick;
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
    static double QiE(WorldField f, int e) { double s = 0; foreach (var v in f.Field[e]) s += v; foreach (var v in f.Under[e]) s += v; foreach (var t in f.Matter.All) s += t.Qi[e]; return s; }

    public static void Register()
    {
        T.Case("痕迹：铁刻得动石、石刻不动铁；炭写得上木板、写不上铁；淋雨字消、屋里不消；削掉一半痕迹变浅；烧完没了；带痕迹的不合并", () =>
        {
            var m = F.Matter; var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 2)); iron.Block = 1;
            var slab = m.Make(fx, fy, (Comp.Mineral, 40)); slab.Block = 1;
            var mk = m.Carve(iron, slab, "界", 1, 30);
            T.True(mk != null && mk.Depth > 0, "铁刻石");
            T.True(m.Carve(slab, iron, "界", 1, 30) == null, "石刻不动铁");
            float d1 = mk.Depth; m.Carve(iron, slab, "界", 1, 30, mk); T.True(mk.Depth > d1, "刻得越久越深");
            var board = m.Make(fx + 1, fy, (Comp.Fiber, 5)); board.Block = 1;
            var ink = m.Make(fx + 1, fy, (Comp.Char, 0.2f));
            float b0 = board.Mass;
            var w = m.Write(ink, board, "账", 0.01f);
            T.True(w != null && board.Mass > b0, "炭写木板，墨的质量到木板上");
            T.True(m.Write(ink, iron, "账", 0.01f) == null, "写不上铁");
            // 淋雨：露天一年；对照：屋里（用密封模拟不淋雨）
            var dry = m.Make(fx + 2, fy, (Comp.Fiber, 5)); dry.Block = 1; dry.Sealed = true;
            var wd = m.Write(ink, dry, "账", 0.01f);
            for (int k = 0; k < 12; k++) m.StepMonth(k + 1);
            T.True(!board.Marks.Contains(w), "淋一年雨字没了");
            T.True(dry.Marks.Contains(wd), "不淋雨的还在");
            float before = mk.Depth; m.Cut(iron, slab, 1, 100);   // 削掉约 5% 的料（50×100 会把整块石板削光）
            T.True(mk.Depth < before, "削掉一部分，刻痕变浅");
            var other = m.Make(fx, fy, (Comp.Mineral, 40)); other.Block = 1;
            T.True(!m.Merge(slab, other), "带痕迹的不合并");
            var plank = m.Make(fx + 5, fy, (Comp.Fiber, 5), (Comp.Water, 0.2f)); plank.Block = 1;
            var pw = m.Write(ink, plank, "契", 0.01f); plank.Temp = 400; m.RunHot(7);
            T.True(!plank.Marks.Contains(pw), "烧完痕迹没了");
        });
        T.Case("亲近：铁亲近金、木头亲近木、炭越热火越亲近；容量随亲近和质量", () =>
        {
            var m = F.Matter; var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 1)); var wood = m.Make(fx, fy, (Comp.Fiber, 1));
            var coal = m.Make(fx, fy, (Comp.Char, 1));
            T.True(Matter.Affinity(iron, 0) > 0.8f && Matter.Affinity(iron, 1) < 0.1f, "铁亲近金");
            T.True(Matter.Affinity(wood, 1) > 0.7f, "木头亲近木");
            float cold = Matter.Affinity(coal, 3); coal.Temp = 500;
            T.True(Matter.Affinity(coal, 3) > cold, "热炭火亲近更高");
            var big = m.Make(fx, fy, (Comp.Metal, 10));
            T.True(Matter.Capacity(big, 0) > Matter.Capacity(iron, 0) * 5, "量大存得多");
            T.True(F.Shape.Owned[Shape.BigOf(fx, fy)], "摆了东西的大格有细格");
        });
        T.Case("灵气的形状：金属通道把灵脉的灵气引到 5 m 外；一圈土墙挡住外面变浓；五行各自守恒；100 个大格每月 < 60 ms", () =>
        {
            var f = F; var m = f.Matter; var s = f.Shape;
            int W = WorldField.GW, n = W * WorldField.GH;
            // 通道：两处灵脉格 a、b，各在格心有一眼「泉」（每月从地下往这一细格冒灵气，守恒）；A 从泉边铺一条金属条到格外 5 m，B 不铺。
            //   世界里灵脉格只比邻格浓约 7%，细格上的梯度只有百分之一二，看不出通道；所以这里用一眼泉造出明显的源。
            //   比较终点（格外第 6 m，放一小块金属当探针）与同样远、偏开 4 m 处空气的浓度比：有通道的高出几个百分点，没通道的≈1。
            var veins = Enumerable.Range(W, n - 2 * W).Where(i => i % W > 3 && i % W < W - 3 && f.Terrain.Height[i] > 0 && f.Terrain.Slope[i] < 0.3f && !s.Owned[i] && !s.Owned[i + 1]).OrderByDescending(i => f.Terrain.Crack[i]).Take(2).ToList();
            int a = veins[0], b = veins[1];
            int ax = a % W * 10 + 9, ay = a / W * 10 + 5, bx = b % W * 10 + 9, by = b / W * 10 + 5;
            s.Touch(a); s.Touch(a + 1); s.Touch(b); s.Touch(b + 1);
            for (int k = -4; k <= 5; k++) { var r = m.Make(ax + k, ay, (Comp.Metal, 20)); r.Block = 1; }
            var endA = m.Make(ax + 6, ay, (Comp.Metal, 0.01f)); var endB = m.Make(bx + 6, by, (Comp.Metal, 0.01f));
            int donor = Enumerable.Range(0, n).Where(i => !s.Owned[i]).OrderByDescending(i => f.Under[0][i]).First();   // 泉水从远处一格的地下引来，总量不变
            void Spring(int big, int fx, int fy) { float q = Math.Min(f.Under[0][donor] * 0.02f, f.Field[0][big] * 0.5f); f.Under[0][donor] -= q; f.Field[0][big] += q; s.Get(big).Q[0][Shape.LocalOf(fx, fy)] += q; }
            double q0 = QiE(f, 0);
            for (int k = 0; k < 12; k++) { s.EnsureQi(); Spring(a, ax - 5, ay); Spring(b, bx - 5, by); f.Step(); f.Tick++; }
            float pa = endA.Qi[0] / Matter.Capacity(endA, 0) / s.QiPotential(ax + 6, ay + 4, 0);
            float pb = endB.Qi[0] / Matter.Capacity(endB, 0) / s.QiPotential(bx + 6, by + 4, 0);
            T.True(pa > 1.02f && pa > pb + 0.02f, $"有通道的终点相对浓度更高：{pa:F3} vs {pb:F3}");   // 细格空气一个月就把泉混开大半（D≈3 m²/月），通道只能多带来几个百分点
            T.Near(q0, QiE(f, 0), q0 * 1e-5, "金行守恒");
            // 屏障：两块平地，一块围 5×5 土墙（内 3×3），一块不围；把两块周围的大格灵气都加一倍，看中心一个月涨多少
            var (wx, wy, wb) = Flat(); var (ux, uy, ub) = Flat();
            s.Touch(wb); s.Touch(ub);
            for (int i = -2; i <= 2; i++) { s.Place(wx + i, wy - 2, PartKind.Wall, Mat.Soil); s.Place(wx + i, wy + 2, PartKind.Wall, Mat.Soil); s.Place(wx - 2, wy + i, PartKind.Wall, Mat.Soil); s.Place(wx + 2, wy + i, PartKind.Wall, Mat.Soil); }
            float w0 = s.QiPotential(wx, wy, 4), u0 = s.QiPotential(ux, uy, 4);
            foreach (var c in new[] { wb, ub }) foreach (var d in new[] { 1, -1, W, -W }) { float add = f.Field[4][c + d]; f.Field[4][c + d] += add; f.Under[4][c + d] -= add; }   // 从地下挪上来，总量不变
            f.Step(); f.Tick++;
            float wr = s.QiPotential(wx, wy, 4) - w0, ur = s.QiPotential(ux, uy, 4) - u0;
            T.True(wr < ur * 0.5f, $"围墙里涨得慢：{wr:F4} vs {ur:F4}");
            for (int e = 0; e < 5; e++) { double t0 = QiE(f, e); f.Step(); f.Tick++; T.Near(t0, QiE(f, e), Math.Abs(t0) * 1e-5, $"第 {e} 行守恒"); }
            // 性能
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 30 && !s.Owned[i]).Take(100).ToList();
            foreach (int i in land) s.Touch(i);
            var sw = System.Diagnostics.Stopwatch.StartNew(); s.QiStepAll(); double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      细格灵气：{s.Patches.Count} 个大格一次松弛 {ms:F1} ms");
            T.True(ms < 60, $"< 60 ms：{ms:F1}");
        });
    }
}
