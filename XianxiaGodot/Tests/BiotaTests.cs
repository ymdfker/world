// 阶段 1b-3 生物与养分：守恒、遮光、季节、捕食、选择、灵草、风化、大动物、性能
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Life;
using Xianxia.Body;

public static class BiotaTests
{
    static WorldField _w;
    static WorldField W => _w ??= WorldField.Fresh(6);
    public static void Reset() => _w = null;
    static Biota Fresh() { W.Biota = new Biota(W); return W.Biota; }
    static int N => WorldField.GW * WorldField.GH;
    static long Live()   // 压实后真正活着的堆（GetTotalMemory 含没回收的垃圾和大对象堆碎片）
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, true, true); var g = GC.GetGCMemoryInfo(); return g.HeapSizeBytes - g.FragmentedBytes;
    }
    static bool Flat(WorldField w, int i) => w.Terrain.Height[i] > 20 && w.Terrain.Slope[i] < 0.3f && !w.Shape.Owned[i] && w.Water.Surf[i] < 1 && w.Terrain.Soil[i] > 0.3f;
    static void Months(WorldField w, int k, Action each = null) { for (int j = 0; j < k; j++) { w.Step(); each?.Invoke(); w.Tick++; } }
    static double QiAll(WorldField w, Biota L)
    {
        double s = L.QiTotal() + L.Beasts.Qi();
        for (int e = 0; e < 5; e++) { foreach (var v in w.Field[e]) s += v; foreach (var v in w.Under[e]) s += v; }
        foreach (var t in w.Matter.All) s += t.Qi.Sum();
        return s;
    }
    static double WaterAll(WorldField w) => w.Water.TotalVolume() * 1000 + w.Matter.All.Sum(t => (double)t.C[0]);
    static void Roof(WorldField w, int big)
    {
        int x0 = big % WorldField.GW * 10, y0 = big / WorldField.GW * 10; var s = w.Shape;
        var pil = new[] { (2, 2), (7, 2), (2, 7), (7, 7) };
        foreach (var (px, py) in pil) s.Place(x0 + px, y0 + py, PartKind.Pillar, Mat.Wood);
        var cells = from x in Enumerable.Range(0, 10) from y in Enumerable.Range(0, 10)
                    where !pil.Contains((x, y)) orderby pil.Min(p => Math.Abs(p.Item1 - x) + Math.Abs(p.Item2 - y)) select (x, y);
        foreach (var (x, y) in cells) s.Place(x0 + x, y0 + y, PartKind.Roof, Mat.Wood);
        T.Eq(96, Enumerable.Range(0, 100).Count(k => s.PartAt(x0 + k % 10, y0 + k / 10).Kind == PartKind.Roof), "顶都撑住");
    }
    // 一群狼由测试当「意志」：去附近兔最多的格、吃、过月、繁殖
    static void Wolves(Biota L, List<Body> pack, Func<double> rng)
    {
        foreach (var b in pack.ToList())
        {
            if (!b.Alive) continue;
            int cx = (int)b.X, cy = (int)b.Y, best = b.Cell;
            for (int y = cy - 6; y <= cy + 6; y++) for (int x = cx - 6; x <= cx + 6; x++)
                    if (WorldField.InMap(x, y) && L.Mass[Species.Rabbit][WorldField.Idx(x, y)] > L.Mass[Species.Rabbit][best]) best = WorldField.Idx(x, y);
            b.X = best % WorldField.GW + 0.5f; b.Y = best / WorldField.GW + 0.5f;
            BTH.Graze(b, L, Species.Rabbit);
            foreach (var o in pack) if (o != b && o.Alive) Xianxia.Body.BodyRules.Conceive(b, o, L.F.Tick, rng);   // 测试当意志：同群的都应允（统一身体：繁殖 = 同房 + 怀胎，不再按季节自动生）
            pack.AddRange(BTH.BeastMonth(b, L));
        }
    }

    public static void Register()
    {
        T.Case("生物·物种表：12 种；身体配比和为 1；主属性由成分算出；人兽需要量同一 Kleiber 式", () =>
        {
            T.Eq(12, Species.All.Length, "12 种");
            foreach (var sp in Species.All) { T.Near(1, sp.Fiber + sp.Sugar + sp.Fat + sp.Protein, 1e-4, sp.Name + " 配比"); T.True(sp.Aff > 0, sp.Name + " 有亲近"); }
            T.Eq(2, Species.All[Species.Fish].Elem, "鱼多水，亲近水");
            var bs = new Bodies(); var b = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            T.Near(BodyRules.NeedAdult, BodyRules.Need(b), 1e-5, "人照旧");
            var L0 = Fresh(); var wolf = Beast.Spawn(L0, Species.Wolf, 30, 30, 3, BTH.Rng(1));   // 原「动物按覆盖值」是补丁（兽另一套需要量）；统一后同式按体重（Kleiber 1961）
            T.Near(BodyRules.BasalMonth(Species.Of(wolf), wolf.Mass), BodyRules.Need(wolf), 1e-5, "狼按同一式");
        });
        T.Case("生物·扩散：春天种子发芽、一部分落到邻格；兔偏向草多的邻格；量守恒", () =>
        {
            var w = W; var L = Fresh(); int G = WorldField.GW;
            int i = Enumerable.Range(G + 1, N - 2 * G - 2).First(k => Flat(w, k) && Flat(w, k + 1) && Flat(w, k - 1) && Flat(w, k + G) && Flat(w, k - G));
            L.AddSeed(Species.Grass, i, 100); L.Add(Species.Rabbit, i, 10); L.Add(Species.Grass, i + 1, 50); w.Water.Surf[i] += 1;   // 统一身体：兔也失水，只吃干种子、近处没水一月就渴死——本格放一洼水（本例只验扩散）
            var b0 = L.Balance();   // 兔是整只走的：放够多只（约 30），看期望
            L.StepMonth(3);
            T.True(L.Mass[Species.Grass][i - 1] > 0, "种子落到邻格发芽");
            Console.WriteLine($"      兔 本格 {L.Mass[Species.Rabbit][i]:F3} 右 {L.Mass[Species.Rabbit][i + 1]:F3} 左 {L.Mass[Species.Rabbit][i - 1]:F3}");
            T.True(L.Mass[Species.Rabbit][i + 1] > L.Mass[Species.Rabbit][i - 1], "兔偏向草多的一边");
            var b1 = L.Balance();
            T.Near(b0.dry, b1.dry, 1e-2, "干物质账"); T.Near(b0.nut, b1.nut, 1e-2, "养分账");
            w.Water.Surf[i] -= 1;
        });
        T.Case("生物·守恒：干物质、养分、灵气、水在生长、被吃、死亡、腐坏、径流各步对得上", () =>
        {
            var w = W; var L = Fresh(); L.Populate(); var rng = BTH.Rng(3);
            int c = Enumerable.Range(0, N).First(i => Flat(w, i));
            var pack = Enumerable.Range(0, 4).Select(k => Beast.Spawn(L, Species.Wolf, c % WorldField.GW + 0.5f, c / WorldField.GW + 0.5f, 3, rng)).ToList();
            var hungry = Beast.Spawn(L, Species.Bear, 1.5f, 1.5f, 5, rng);
            var (d0, n0) = L.Balance(); double q0 = QiAll(w, L), h0 = WaterAll(w);
            Months(w, 36, () => { Wolves(L, pack, rng); BTH.BeastMonth(hungry, L); });
            var (d1, n1) = L.Balance();
            T.Near(d0, d1, L.Added * 1e-5, "干物质账");
            T.Near(n0, n1, n0 * 1e-5, "养分账");
            T.Near(q0, QiAll(w, L), q0 * 1e-4, "灵气账");
            T.Near(h0, WaterAll(w), h0 * 1e-6, "水账");
            T.True(L.Fixed > 0 && L.Respired > 0 && L.Weathered > 0 && L.SeaNut > 0, "光合、呼出、风化、入海都发生了");
            T.True(!hungry.Alive, "不吃的熊饿死成尸体");
        });
        T.Case("生物·遮光：同样的土和雨，林下的草长不过空地；屋顶下的格长不起来", () =>
        {
            var w = W; var L = Fresh();
            int a = Enumerable.Range(0, N - 6).First(i => i % WorldField.GW < WorldField.GW - 7 && Flat(w, i) && Flat(w, i + 3) && Flat(w, i + 6));
            int b = a + 3, c = a + 6;
            Roof(w, c);
            L.Add(Species.Broad, a, 3000);
            foreach (int i in new[] { a, b, c }) L.Add(Species.Grass, i, 20);
            Months(w, 24);
            float g = L.Mass[Species.Grass][b];
            T.True(L.Mass[Species.Grass][a] < 0.5f * g, $"林下 {L.Mass[Species.Grass][a]:F1} < 空地 {g:F1} 的一半");
            T.True(L.Mass[Species.Grass][c] < 0.2f * g, $"屋顶下 {L.Mass[Species.Grass][c]:F1} < 空地的两成");
        });
        T.Case("生物·季节：野谷春夏长、秋熟（种子在 10 月最多），11 月枯；冻着的月份不长", () =>
        {
            var w = W; var L = Fresh();
            int i = Enumerable.Range(0, N).First(k => Flat(w, k) && w.Climate.Temp(k, 1) <= 0 && w.Climate.Temp(k, 7) > 20);
            L.AddSeed(Species.Grain, i, 5);
            var ed = new float[13]; var ms = new float[13]; bool froze = false;
            for (int k = 0; k < 24; k++)
            {
                int m = w.Month; float t = w.Climate.Temp(i, m, w.Anomaly[i]);
                w.Step(); w.Tick++;
                if (t <= 0) { T.Near(0, L.Prod[i], 1e-9, $"{m} 月冻着不长"); froze = true; }
                if (k >= 12) { ed[m] = L.Ed[Species.Grain][i]; ms[m] = L.Mass[Species.Grain][i]; }
            }
            T.True(froze, "有冻着的月份");
            T.True(ms[7] > ms[4] && ms[4] > 0, "春夏长");
            T.True(Math.Max(ed[8], ed[10]) > 1.3f * ed[6], $"秋熟：8–10 月种子 {ed[8]:F2}/{ed[10]:F2} 明显多于 6 月 {ed[6]:F2}（没萌发的留在土里，6 月也有存量）");
            T.Near(0, ms[12], 1e-9, "11 月枯，冬天没有植株");
        });
        T.Case("生物·捕食：草和兔——兔涨到草撑不住后回落；加狼后狼起伏、草兔不灭", () =>
        {
            // 给足空间：新地形陆地约四成且分成多块，200×120 只有约 1 万陆格（旧地形 2.1 万连片），狼群太小、各块兔子被吃空就灭；
            //   400×240（约 4 万陆格）同种子同规则下狼群能在块间此消彼长
            int w0 = WorldField.GW, h0 = WorldField.GH; WorldField.Configure(400, 240);
            try {
            var w = new WorldField { Seed = 6 }; w.Init(); var L = w.Biota = new Biota(w); var rng = BTH.Rng(4);
            for (int i = 0; i < N; i++) if (L.Land(i)) { L.Add(Species.Grass, i, 30); L.Add(Species.Rabbit, i, 0.2f); }
            var r = new List<double>();
            Months(w, 12 * 15, () => r.Add(L.Sum(Species.Rabbit)));
            int pk = r.IndexOf(r.Max());
            T.True(r.Skip(pk).Min() < 0.7 * r[pk], $"兔峰 {r[pk]:F0} 后回落到 {r.Skip(pk).Min():F0}");
            T.True(L.Sum(Species.Rabbit) > 0 && L.Sum(Species.Grass) > 0, "草兔都还在");
            var pack = new List<Body>();
            for (int k = 0; k < 12; k++)
            {   // 沿中线均匀撒，各取离撒点最近的陆地格
                float px = WorldField.GW * (k + 1) / 13f, py = WorldField.GH / 2f;
                int c = Enumerable.Range(0, N).Where(L.Land).OrderBy(i => (i % WorldField.GW - px) * (i % WorldField.GW - px) + (i / WorldField.GW - py) * (i / WorldField.GW - py)).First();
                pack.Add(Beast.Spawn(L, Species.Wolf, c % WorldField.GW + 0.5f, c / WorldField.GW + 0.5f, 3, rng));
            }
            var n = new List<int>();
            Months(w, 12 * 20, () => { Wolves(L, pack, rng); n.Add(pack.Count(b => b.Alive)); if (n.Count % 12 == 0) Console.WriteLine($"      年{n.Count / 12} 狼{n.Last()} 兔{L.Sum(Species.Rabbit):F0} 草{L.Sum(Species.Grass):F0} 死因{string.Join(",", pack.Where(b => !b.Alive).GroupBy(b => b.Cause + (b.Age < 2 ? "幼" : "")).Select(g => g.Key + g.Count()))} 母{pack.Count(b => b.Alive && b.Female)} 储{(pack.Any(b => b.Alive) ? pack.Where(b => b.Alive).Average(b => b.Reserve) : 0):F1}"); });
            // 狼不要求留存：4×2.4 km（9.6 km²）里 12 狼，实测狼群领地 100–1000 km²（Mech 2003），只吃兔更撑不住；原来能留存靠 GrowEff 0.05 的补丁
            T.True(L.Sum(Species.Rabbit) > 0 && L.Sum(Species.Grass) > 0, $"草兔都在（狼 {n.Last()}）");
            T.True(n.Max() >= n.Min() + 3, $"狼数起伏 {n.Min()}–{n.Max()}");
            } finally { WorldField.Configure(w0, h0); }
        });
        T.Case("生物·选择：同一种草放在冷暖两地，冷处平均耐寒值逐年升高", () =>
        {
            // 取一个有高处缓坡（约 1500 m、冬冷）的世界：小世界里多数种子的缓坡都不够高
            var w = new WorldField { Seed = 33 }; w.Init(); var L = w.Biota = new Biota(w);
            var ok = Enumerable.Range(0, N).Where(i => L.Land(i) && w.Terrain.Soil[i] > 0.5f && w.Terrain.Slope[i] < 0.4f).ToList();
            int cold = ok.OrderBy(i => w.Climate.Temp(i, 7)).First(), warm = ok.OrderBy(i => w.Climate.Temp(i, 7)).Last();
            L.Add(Species.Grass, cold, 30); L.Add(Species.Grass, warm, 30);
            var cy = new List<float> { L.Cold[Species.Grass][cold] };
            for (int y = 0; y < 10; y++) { Months(w, 12); cy.Add(L.Cold[Species.Grass][cold]); }
            T.True(L.Mass[Species.Grass][cold] > 0, "冷处的草活着");
            T.True(cy[5] > cy[0] + 0.5f && cy[10] > cy[5], $"冷处耐寒逐年升高 {cy[0]:F2} → {cy[5]:F2} → {cy[10]:F2}");
            T.True(cy[10] > L.Cold[Species.Grass][warm] + 1, $"冷处 {cy[10]:F2} 高于暖处 {L.Cold[Species.Grass][warm]:F2}");
        });
        T.Case("生物·灵草：灵气浓处的草所含灵气（每 kg）明显高于远处", () =>
        {
            var w = W; var L = Fresh(); int e = Species.All[Species.Grass].Elem;
            for (int i = 0; i < N; i++) if (L.Land(i)) L.Add(Species.Grass, i, 30);
            Months(w, 24);
            var g = Enumerable.Range(0, N).Where(i => L.Mass[Species.Grass][i] > 1).OrderBy(i => w.Field[e][i]).ToList();
            float Per(int i) => L.Qi[Species.Grass][i] / (L.Mass[Species.Grass][i] + L.Ed[Species.Grass][i]);
            int rich = g.Last(), poor = g[g.Count / 2];
            T.True(Per(rich) > 1.5f * Per(poor), $"灵气浓处 {Per(rich):F4}/kg，寻常处 {Per(poor):F4}/kg");
        });
        T.Case("生物·风化：没有生物的荒地，土里养分逐年慢慢变多", () =>
        {
            var w = W; var L = Fresh();
            var flow = new double[N];
            Months(w, 12, () => { for (int k = 0; k < N; k++) flow[k] += w.Water.Flow[k]; });
            int i = Enumerable.Range(0, N).Where(k => Flat(w, k)).OrderBy(k => flow[k]).First();
            var y = new List<float> { L.Nut[i] };
            for (int k = 0; k < 5; k++) { Months(w, 12); y.Add(L.Nut[i]); }
            for (int k = 1; k <= 5; k++) T.True(y[k] > y[k - 1], $"第 {k} 年 {y[k - 1]:F3} → {y[k]:F3}");
            T.True(y[5] - y[0] < 0.2f * y[0], "慢慢");
        });
        T.Case("生物·大动物：狼吃兔群能维持体重；不吃饿死成尸体，尸体烂成腐殖还土", () =>
        {
            var w = W; var L = Fresh(); var rng = BTH.Rng(5);
            int c = Enumerable.Range(0, N).First(i => Flat(w, i) && i % WorldField.GW > 20 && i / WorldField.GW > 20);
            int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var wolf = Beast.Spawn(L, Species.Wolf, cx + 0.5f, cy + 0.5f, 3, rng); float m0 = wolf.Mass;
            for (int k = 0; k < 12; k++)
            {
                for (int y = cy - 3; y <= cy + 3; y++) for (int x = cx - 3; x <= cx + 3; x++) { int j = WorldField.Idx(x, y); L.Add(Species.Rabbit, j, Math.Max(0, 3 - L.Mass[Species.Rabbit][j])); }
                T.True(BTH.Graze(wolf, L, Species.Rabbit) > 0, "吃到");
                w.Step(); BTH.BeastMonth(wolf, L); w.Tick++;
            }
            T.True(wolf.Alive && wolf.Deficit == 0 && wolf.Mass >= 0.99f * m0, "吃兔维持体重");
            int hc = Enumerable.Range(0, N).First(i => Flat(w, i) && Math.Abs(i % WorldField.GW - cx) + Math.Abs(i / WorldField.GW - cy) > 15);
            var h = Beast.Spawn(L, Species.Wolf, hc % WorldField.GW + 0.5f, hc / WorldField.GW + 0.5f, 3, rng);
            int months = 0; while (h.Alive && months < 12) { w.Step(); BTH.BeastMonth(h, L); w.Tick++; months++; }
            T.True(!h.Alive && h.Cause == "starve", $"饿死（{months} 个月）");
            var body = w.Matter.All.Last(t => t.C[(int)Comp.Fat] > 0);
            float dry0 = body.Dry, nut0 = L.Nut[hc];
            Months(w, 12);
            T.True(!w.Matter.All.Contains(body) || body.Dry < 0.5f * dry0, "尸体烂掉");
            T.True(L.Nut[hc] > nut0, "腐殖还土成养分");
        });
        T.Case("生物·肠胃上限：狼一月最多吞 IntakeK × 体重；剩下的兔留在格里；干物守恒", () =>
        {
            var w = W; var L = Fresh(); var rng = BTH.Rng(7);
            int c = Enumerable.Range(0, N).First(i => Flat(w, i) && i % WorldField.GW > 20 && i / WorldField.GW > 20);
            int cx = c % WorldField.GW, cy = c / WorldField.GW;
            for (int y = cy - 5; y <= cy + 5; y++) for (int x = cx - 5; x <= cx + 5; x++) L.Add(Species.Rabbit, WorldField.Idx(x, y), 50);
            var wolf = Beast.Spawn(L, Species.Wolf, cx + 0.5f, cy + 0.5f, 3, rng);
            double cap = Species.All[Species.Wolf].IntakeK * wolf.Mass;
            wolf.Gulped = (float)cap - 5;   // 这月已吞了不少，胃只剩 5 kg 的空
            double r0 = L.Sum(Species.Rabbit), b0 = L.Balance().dry;
            BTH.Graze(wolf, L, Species.Rabbit);
            double took = r0 - L.Sum(Species.Rabbit), one = Species.All[Species.Rabbit].Adult * Biota.OrgFrac(Species.All[Species.Rabbit]);
            T.Near(5, wolf.Gulped - (cap - 5), 0.05, $"只吞下胃里剩的空 {wolf.Gulped - (cap - 5):F2} kg 干（上限 {cap:F1}）");
            T.True(took >= 5 - 1e-3 && took < 5 + one, $"兔整只地被抓：少了 {took:F2} kg（吃不下的最后一只成残骸）");
            T.True(L.Sum(Species.Rabbit) > 0.9 * r0, "兔大多还在");
            T.Near(0, BTH.Graze(wolf, L, Species.Rabbit), 1e-3, "胃满再吃不下");
            T.Near(b0, L.Balance().dry, 1e-3 * r0, "干物守恒");
        });
        T.Case("生物·性能：全物种每月耗时（200×120 < 30 ms；1000×1000 < 1500 ms）", () =>
        {
            var w = W; var L = Fresh(); L.Populate();
            for (int k = 0; k < 2; k++) { L.StepMonth(w.Month); w.Tick++; }
            var sw = Stopwatch.StartNew();
            for (int k = 0; k < 12; k++) { L.StepMonth(w.Month); w.Tick++; }
            double ms = sw.Elapsed.TotalMilliseconds / 12;
            Console.WriteLine($"  bench 生物 {WorldField.GW}×{WorldField.GH}、12 物种：每月 {ms:F1} ms（累计 群预算 {Biota.Prof[0]:F0} 各格 {Biota.Prof[1]:F0} 扩散 {Biota.Prof[2]:F0} ms），内存 {GC.GetTotalMemory(false) / 1e6:F0} MB（压实后存活 {Live() / 1e6:F0} MB）");
            { long nc = 0, cells = 0, tiny = 0; for (int s2 = 0; s2 < Biota.NS; s2++) for (int i = 0; i < WorldField.GW * WorldField.GH; i++) { var hl = L.HerdAt(s2, i); if (hl == null || hl.Count == 0) continue; cells++; nc += hl.Count; tiny += hl.Count(c => c.N < 1e-3f); }
              Console.WriteLine($"  群格 {cells} 群 {nc} 其中 N<0.001 的 {tiny}"); }
            T.True(ms < (WorldField.GW >= 1000 ? 1500 : 30), $"每月 {ms:F1} ms");
            Fresh();
        });
    }
}
