// 统一身体（2026-12-11）：同一组身体测试对每个物种；兔按群与按个体对比；抽样并回守恒；同种子同结果
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Body;
using Xianxia.Act;
using Xianxia.Life;
using Xianxia.Rules;
using Body = Xianxia.Body.Body;

public static class UnifiedBodyTests
{
    static WorldField _w; static WorldField W => _w ??= WorldField.Fresh(6);
    static int N => WorldField.GW * WorldField.GH;
    static void Months(WorldField w, int k, Action each = null) { for (int j = 0; j < k; j++) { w.Step(); each?.Invoke(); w.Tick++; } }
    static string HerdLine(Biota L, int s)
    {
        float n = 0, nm = 0, r = 0, sd = 0, preg = 0, lact = 0, young = 0;
        for (int i = 0; i < N; i++) { var l = L.HerdAt(s, i); if (l == null) continue; foreach (var c in l) { n += c.N; nm += c.N * c.M; r += c.N * c.R; sd += c.N * c.Sd; preg += c.PregN; lact += c.LactN; if ((L.F.Tick - c.Born) < 12 * Species.All[s].FertileYr) young += c.N; } }
        return n <= 0 ? "0" : $"{n:F0} 只 均重 {nm / n:F2} 储 {r / n:F2}±{sd / n:F2} 孕 {preg:F0} 哺 {lact:F0} 幼 {young:F0}";
    }

    // 测试的物种：人（-1）与各动物（同一套身体式，只差物种表里的数）
    static IEnumerable<int> Kinds() { yield return -1; for (int s = 0; s < Species.All.Length; s++) if (!Species.All[s].Plant) yield return s; }
    static string Nm(int s) => s < 0 ? "人" : Species.All[s].Name;
    static Body Mk(Bodies bs, int s, float age, bool female = false, int seed = 1)
    {
        var sp = s < 0 ? Species.Human : Species.All[s];
        var w = BTH.W; int c = Enumerable.Range(0, N).Where(i => w.Terrain.Height[i] > 0).OrderByDescending(i => w.Biota?.Nut[i] ?? 0).First();   // 陆上养分最多的格：长身体的养分从所在格出（本测试直接记「吃了」，食物的养分没先进格）
        var b = BodyRules.Born(bs, c % WorldField.GW + 0.5f, c / WorldField.GW + 0.5f, age, BTH.W.Tick, BTH.Rng(seed), BTH.None(), new float[Body.Xue], s);
        b.Female = female; b.Life = Math.Max(b.Life, age + 5); return b;
    }
    static void Feed(Body b) { b.Eaten = 2 * (BodyRules.Need(b) + BodyRules.GrowWant(b)); b.EatenPro = 2 * BodyRules.ProtNeed(b); b.WaterLack = 0; }
    static Env Air(Body b, float ta) { var sp = Species.Of(b); return new Env { On = true, Ta = ta, Wind = 1, Fur = sp.FurS }; }
    static string Run(Body b, double sec) { BodyRules.Physio(b, 0, sec); BodyRules.Flush(b, BTH.W); return b.Alive ? "活" : b.Cause; }

    public static void Register()
    {
        T.Case("统一·同一组身体测试（每个物种）：饿、渴、冷、热、失血、长大、怀孕、哺乳", () =>
        {
            var w = BTH.W; long tk0 = w.Tick; var bad = new List<string>(); void Ck(bool ok, string m) { Console.WriteLine($"      {(ok ? "  " : "✗ ")}{m}"); if (!ok) bad.Add(m); }
            foreach (int s in Kinds())
            {
                var sp = s < 0 ? Species.Human : Species.All[s]; var bs = new Bodies(); BodyRules.Bind(bs, w); string n = Nm(s);
                float adult = Math.Max(sp.MatureYr, sp.FertileYr) + 0.5f;
                // 饿：不吃，储备耗完再欠满一月基础即死
                var a = Mk(bs, s, adult); a.Reserve = 0; int mo = 0;
                while (a.Alive && mo < 24) { BodyRules.Month(a, w, bs, BTH.Rng(2)); mo++; }
                Ck(!a.Alive && a.Cause == "starve", $"{n} 不吃饿死（{mo} 月，{a.Cause}）");
                // 渴：20 °C 一月不喝（淡水鱼 WaterK 0 不渴）
                var d = Mk(bs, s, adult); d.Env = Air(d, 20); string c = Run(d, 30 * 86400.0);
                Ck(sp.WaterK > 0 ? c == "thirst" : c == "活", $"{n} 一月不喝：{c}");
                // 冷：−40 °C 风 5 m/s、剃光毛（恒温的抖到顶也撑不住；变温的体温随环境）
                var k = Mk(bs, s, adult); k.Env = new Env { On = true, Ta = -40, Wind = 5, Fur = 0 }; c = Run(k, 3 * 86400.0);
                Ck(c == "cold", $"{n} −40 °C 光身三天：{c}");
                // 热：气温高过致死体温 5 °C 三天（出汗能顶一阵，顶不住或先渴死）
                var h = Mk(bs, s, adult); h.Env = Air(h, sp.HeatDeath + 5); c = Run(h, 3 * 86400.0);
                Ck(c == "heat" || c == "thirst", $"{n} 气温 {sp.HeatDeath + 5:F0} °C 三天：{c}");
                // 失血：每秒流体重 0.5 %（大动脉）
                var e = Mk(bs, s, adult); e.Bleed = 0.005f * e.Mass; c = Run(e, 3600);
                Ck(c == "bleed", $"{n} 大出血一小时：{c}");
                // 长大：初生吃够，到成年体重的九成以上（同一生长曲线 MassAt）
                var y = Mk(bs, s, 0); int months = (int)MathF.Ceiling(sp.MatureYr * 12) + 1;
                for (int j = 0; j < months && y.Alive; j++) { Feed(y); BodyRules.Month(y, w, bs, BTH.Rng(3)); }
                Ck(y.Alive && y.Mass >= 0.9f * sp.Adult, $"{n} 吃够 {months} 月长到 {y.Mass:F2}/{sp.Adult} kg");
                // 怀孕：孕期满生下一窝，崽的身量从母亲身上出
                var m = Mk(bs, s, adult, true); m.PregnantAt = w.Tick; int g = 0; Body kid = null; int n0 = bs.All.Count;
                float m0 = m.Mass;
                while (kid == null && g < 24 && m.Alive) { Feed(m); m.Reserve = 0; var mb = m.Mass; kid = BodyRules.Month(m, w, bs, BTH.Rng(4)); w.Tick++; g++; if (kid != null) m0 = mb; }
                int born = bs.All.Count - n0; float kidsKg = 0; for (int j = n0; j < bs.All.Count; j++) kidsKg += bs.All[j].Mass;
                Ck(kid != null && g - 1 == Math.Max(1, (int)MathF.Round(sp.Gestation)), $"{n} 孕 {g - 1} 月生（物种孕期 {sp.Gestation}）、一窝 {born}");
                // 哺乳：会泌乳的生后有奶，喂得出
                if (kid != null)
                {
                    float milk = BodyRules.Nurse(m, kid, 1e3f, w.Tick, w);
                    Ck(sp.Lactates ? milk > 0 && Math.Abs(milk - BodyRules.MilkMax(m)) < 1e-3f + 0.5f * BodyRules.MilkMax(m) : milk == 0, $"{n} 喂奶 {milk:F3} kg（上限 {BodyRules.MilkMax(m):F3}）");
                }
                Console.WriteLine($"      {n}：饿死 {mo} 月；初生 {sp.Birth} kg → {y.Mass:F2}；孕 {g - 1} 月 一窝 {born}（{kidsKg:F3} kg）");
                w.Tick = tk0;
            }
            T.True(bad.Count == 0, string.Join("；", bad));
        });
        T.Case("统一·兔按群与按个体：同样不吃、同样储备，饿死的月份一致", () =>
        {
            var w = WorldField.Fresh(6); w.Tick = 5;   // 六月：不冷
            var L = w.Biota = new Biota(w);
            int c = Enumerable.Range(0, N).First(i => L.Land(i) && w.Climate.Temp(i, 6, 0) > 15);
            w.Water.Surf[c] += 1;   // 有水喝（只比饿）
            L.Add(Species.Rabbit, c, 10);   // 约 30 只：整只扩散，走到没水邻格的先渴死，留下的比饿
            float n0 = 0; for (int i = 0; i < N; i++) n0 += L.HerdCount(Species.Rabbit, i);
            var bs = new Bodies(); var one = Mk(bs, Species.Rabbit, Species.All[Species.Rabbit].FertileYr + 0.5f);
            one.Reserve = BodyRules.ReserveMonths * BodyRules.BasalMonth(Species.All[Species.Rabbit], one.Mass);   // 同 AddHerd 的储备
            int mh = -1, mi = -1;
            for (int k = 1; k <= 12 && (mh < 0 || mi < 0); k++)
            {
                L.StepMonth(w.Month); if (one.Alive) BodyRules.Month(one, w, bs, BTH.Rng(1)); w.Tick++;
                float n = 0; for (int i = 0; i < N; i++) n += L.HerdCount(Species.Rabbit, i);
                if (mh < 0 && n < 0.01f * n0) mh = k; if (mi < 0 && !one.Alive) mi = k;
            }
            w.Water.Surf[c] -= 1;
            Console.WriteLine($"      群 {n0:F0} 只饿光：第 {mh} 月；一只：第 {mi} 月（{one.Cause}）");
            T.True(mh > 0 && mi > 0 && Math.Abs(mh - mi) <= 1, "饿死月份相差不过一月");
        });
        T.Case("统一·群抽成个体再并回：只数、干物、水守恒", () =>
        {
            var w = WorldField.Fresh(6); var L = w.Biota = new Biota(w); L.Populate();
            for (int k = 0; k < 3; k++) { L.StepMonth(w.Month); w.Tick++; }
            int c = Enumerable.Range(0, N).OrderByDescending(i => L.HerdCount(Species.Rabbit, i)).First();
            double dry0 = L.Balance().dry, sea0 = w.Water.Sea; float n0 = L.HerdCount(Species.Rabbit, c);
            var got = L.Materialize(Species.Rabbit, c, new Random(1));
            double water = 0; foreach (var b in got) water += BodyRules.BodyWater(b) / 1000;
            T.Near(dry0, L.Balance().dry, 1e-4 * Math.Max(1, Math.Abs(dry0)), "抽出后干物账平");
            T.Near(sea0, w.Water.Sea + water, 1e-6 * Math.Abs(sea0), "抽出后水账平（海 + 身体的水）");
            foreach (var b in got) L.Merge(b);
            T.Near(n0, L.HerdCount(Species.Rabbit, c), 1e-3, $"并回只数（抽出 {got.Count}）");
            T.Near(dry0, L.Balance().dry, 1e-4 * Math.Max(1, Math.Abs(dry0)), "并回后干物账平");
            T.Near(sea0, w.Water.Sea, 1e-6 * Math.Abs(sea0), "并回后水账平");
        });
        T.Case("统一·同种子同结果（群并行）", () =>
        {
            double[] Run()
            {
                var w = WorldField.Fresh(6); var L = w.Biota = new Biota(w); L.Populate();
                for (int k = 0; k < 6; k++) { L.StepMonth(w.Month); w.Tick++; }
                return new[] { L.Sum(Species.Rabbit), L.Sum(Species.Fish), L.Sum(Species.Grass) };
            }
            var a = Run(); var b = Run();
            Console.WriteLine($"      兔 {a[0]:F4}/{b[0]:F4} 鱼 {a[1]:F4}/{b[1]:F4}");
            T.True(a.SequenceEqual(b), "两次一模一样");
        });
    }
}
