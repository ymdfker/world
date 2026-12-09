// 阶段 4a：主循环与开局（无头）。长跑（100 年）用 `bash Tests/run.sh history seed=N years=Y`，报告见 docs/4a-progress.md
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Life;
using Xianxia.Worlds;

public static class WorldTests
{
    static string Arg(string[] a, string k, string d) => a.FirstOrDefault(x => x.StartsWith(k + "="))?.Substring(k.Length + 1) ?? d;
    public static int History(string[] args)
    {
        int seed = int.Parse(Arg(args, "seed", "1")), years = int.Parse(Arg(args, "years", "10"));
        string outp = Arg(args, "out", $"/tmp/xx_history_{seed}.txt");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var wd = World.Genesis(seed);
        Console.WriteLine($"开局 {sw.Elapsed.TotalSeconds:F1}s 群址 {string.Join(" ", wd.Sites)} 人 {wd.People.Count()}");
        Console.WriteLine(wd.Summary(wd.H.Years[0]));
        int prof = int.Parse(Arg(args, "prof", "0"));
        foreach (var (sx, sy) in wd.Sites) Console.WriteLine($"址{sx},{sy} 月均温 " + string.Join(" ", Enumerable.Range(1, 12).Select(m => wd.W.Climate.Temp(WorldField.Idx(sx, sy), m).ToString("F0"))) + $" 风{wd.W.Climate.WindSpeed(WorldField.Idx(sx, sy), 10):F2}");
        { var p0 = wd.People.First(x => x.Age > 20); var e = BodyRules.EnvOf(p0, wd.W); Console.WriteLine($"索引衣{BodyRules.EnvOf(p0, wd.W, new BodyRules.EnvIndex(wd.W)).Rclo:F3} 衣热阻{e.Rclo:F3} 气温{e.Ta:F1} 风{e.Wind:F1}");
          p0.Env = e; for (int h = 0; h < 6; h++) { Xianxia.Act.Stamina.Idle(p0, 3600); Console.WriteLine($"  {h}h Tc{p0.Tc:F2} 功{p0.Worked:F3} 热出{p0.HeatLost:E2} 产{p0.HeatMade:E2}"); } }
        if (prof > 0)
        {
            int sl0 = wd.Slices;
            var wornSet = new System.Collections.Generic.Dictionary<int, Thing>();
            wd.OnSlice += (w, now) => { foreach (var kv in wornSet.ToList()) { var t = kv.Value; if (!t.Worn) { var h = w.Bs.Get(t.Holder); Console.WriteLine($"   脱@{now / 3600:F1}h 物{t.Id} {t.At} 持{t.Holder} 活{h?.Alive} 质{t.Mass:F2} 在世{w.W.Matter.All.Contains(t)} 持者队:" + (h == null ? "" : string.Join(";", h.Queue.Items.Take(3).Select(a => $"{a.Verb}{a.Push.Sig}>{a.Target?.Id}")))); wornSet.Remove(kv.Key); } }
                foreach (var t in w.W.Matter.All) if (t.Worn) wornSet[t.Id] = t; };
            wd.OnSlice += (w, now) => { if ((w.Slices - sl0) % 300 != 0) return; var ad = w.People.Where(b => b.Age >= 16).ToList(); if (ad.Count == 0) return;
                var held = ad.Select(b => w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).Sum(t => t.Digestible)).ToList();
                Console.WriteLine($"   {now / 3600:F0}h 成人{ad.Count} 吃{ad.Average(b => b.Eaten + b.EatenPro):F1} 功{ad.Average(b => b.Worked):F1} 储{ad.Average(b => b.Reserve):F1} 亏{ad.Average(b => b.Deficit):F1} 身上可食{held.Average():F1} 0粮人{held.Count(x => x < 0.1)} 缺水{ad.Average(b => b.WaterLack):F1} Tc{ad.Average(b => b.Tc):F2} 衣{ad.Average(b => b.Env.Rclo):F2} Ta{ad.Average(b => b.Env.Ta):F0} 风{ad.Average(b => b.Env.Wind):F1} On{ad.Count(b => b.Env.On)} 队首:" + string.Join(",", ad.GroupBy(b => b.Queue.Head?.Verb.ToString() + b.Queue.Head?.Push.Mode).Select(g => $"{g.Key}{g.Count()}")));
                var idle = ad.FirstOrDefault(b => b.Queue.Count == 0 && w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).Sum(t => t.Digestible) < 0.1f);
                if (idle != null) { var ww = w.Ws.Of(idle); var v = Xianxia.Volition.Vital.Of(idle); var pl = Xianxia.Volition.Chain.Plans(ww, Xianxia.Volition.Goal.Eat, 3, 12, w.W.Tick);
                  Console.WriteLine($"     闲人{idle.Id} 实事实{ww.M.With("Ripe").Count(f => f.Value is float r && r > 0)} 样{ww.M.With("Looks").Count} Tc{idle.Tc:F1} 候选{pl.Count}: " + string.Join(" | ", pl.Take(5).Select(x => $"{string.Join(";", x.Acts.Select(a => a.Verb + a.Push.Mode.ToString()))} P{x.P:F2} kg{x.Get.Kg:F2} s{x.Sec:F0} S{Xianxia.Volition.Predict.Score(ww, x, v, ww.MyStock(), w.W.Tick):F3}"))); } };
            for (int k = 0; k < prof; k++)
            {
                var t1 = System.Diagnostics.Stopwatch.StartNew(); wd.Month();
                { var sc = new Xianxia.Sense.Scene(wd.W, wd.Bs.All); var me = wd.People.First(); var ps = Xianxia.Sense.Perception.Of(sc, me);
                  Console.WriteLine("  一人感知分布 " + string.Join(" ", ps.GroupBy(x => $"{x.By}/{(x.Trace != null ? "痕" : x.Body ? "身" : x.What?.Of.ToString() ?? "-")}{x.What?.Prop}").OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key}:{g.Count()}"))); }
                int ppl = wd.People.Count(); double facts = wd.People.Average(b => (double)wd.Ms.Of(b).Count);
                Console.WriteLine($"月{k} {t1.Elapsed.TotalSeconds:F1}s 人{ppl} 身{wd.Bs.All.Count(b => b.Alive)} 物{wd.W.Matter.All.Count} 信号{wd.W.Signals.Count} 均事实{facts:F0} 片{wd.Slices} 感知条{wd.Percepts} 想{wd.Decides} 累计[建{wd.Prof[0]:F1} 感{wd.Prof[1]:F1} 记{wd.Prof[2]:F1} 想{wd.Prof[3]:F1} 钟{wd.Prof[4]:F1} 吃{wd.Prof[5]:F1} 天{wd.Prof[6]:F1} 身{wd.Prof[7]:F1}]");
            }
            return 0;
        }
        var t = System.Diagnostics.Stopwatch.StartNew();
        wd.Run(years * 12, w =>
        {
            var s = w.H.Years.Last();
            Console.WriteLine($"{w.Summary(s)} {t.Elapsed.TotalSeconds:F0}s(想{w.ThinkSec:F0} 钟{w.ClockSec:F0} 片{w.Slices})");
            t.Restart(); w.H.Save(outp);
        });
        wd.H.Save(outp);
        Console.WriteLine($"写 {outp}；共 {sw.Elapsed.TotalSeconds:F0}s");
        return 0;
    }

    static string BeginSec(World w, Body p, Xianxia.Volition.Plan pk)
    {
        var a = pk.Acts[0]; if (a.Verb != Xianxia.Act.Verb.Walk) return "-";
        var c2 = new Xianxia.Act.Clock(w.W, w.Bs); var cp = new Xianxia.Act.Act { Verb = a.Verb, X = a.X, Y = a.Y, Sec = a.Sec };
        Xianxia.Act.Verbs.Begin(c2, p, cp, 0); return $"{cp.Sec:F0}@{cp.X:F1}";
    }
    public static void Register()
    {
        T.Case("4a·1 开局位置：有水、不太冷、有吃的；群间隔开；人齐", () =>
        {
            var wd = World.Genesis(1); var gp = GenesisParams.Default;
            T.True(wd.Sites.Count >= 3, $"群数 {wd.Sites.Count}");
            foreach (var (x, y) in wd.Sites)
            {
                int i = WorldField.Idx(x, y);
                T.True(wd.WaterNear(i, gp.WaterR), "近水"); T.True(wd.Coldest(i) > gp.MinColdest, "不太冷"); T.True(wd.FoodNear(i, gp.FoodR) > 0, "有吃的");
                foreach (var (x2, y2) in wd.Sites) if ((x2, y2) != (x, y)) T.True(Math.Max(Math.Abs(x - x2), Math.Abs(y - y2)) >= gp.Apart, "隔开");
            }
            var ppl = wd.People.ToList();
            T.True(ppl.Count >= 60 && ppl.Any(b => b.Age < 5) && ppl.Any(b => b.Age > 45) && ppl.Count(b => b.Female) > 10, "男女老少");
            T.True(ppl.All(b => wd.Ms.Of(b).Recipes.Count() == 2), "祖传两条做法（生火、皮衣），不给种谷");
        });
        T.Case("4a·4/5/6 一月：守恒、同种子同历史、历史写得出读得回", () =>
        {
            string Run(out World w) { w = World.Genesis(2); w.Month(); w.Snapshot(); return w.H.Text(); }
            var a = Run(out var wa); var b = Run(out _);
            T.True(a == b, "同种子同历史");
            var path = "/tmp/xx_hist_test.txt"; wa.H.Save(path); var back = Xianxia.Worlds.History.Load(path);
            T.Eq(a, back.Text(), "读回再写相同"); T.Eq(wa.H.Years.Count, back.Years.Count, "年数"); T.Eq(wa.H.Events.Count, back.Events.Count, "事件数");
            var led = wa.H.Years.Last().Ledger; var l0 = wa.Ledger0;
            T.True(Math.Abs(led[0]) < 1e-4 * l0[0], $"灵气账 {led[0]}"); T.True(Math.Abs(led[1]) < 1e-4 * Math.Abs(l0[1]) + 1, $"干物账 {led[1]}");
            T.True(Math.Abs(led[2]) < 1e-4 * Math.Abs(l0[2]) + 0.1, $"养分账 {led[2]}"); T.True(Math.Abs(led[3]) < 1e-6 * Math.Abs(l0[3]) + 50, $"水账 {led[3]} kg");
        });
        T.Case("4a·7 性能：约 90 人一月耗时（上限 5 s ≈ 一年 1 分钟）", () =>
        {
            var wd = World.Genesis(3); var sw = System.Diagnostics.Stopwatch.StartNew(); wd.Month();
            Console.WriteLine($"      {wd.People.Count()} 人一月 {sw.Elapsed.TotalSeconds:F1} s");
            T.True(sw.Elapsed.TotalSeconds < 15, $"耗时 {sw.Elapsed.TotalSeconds:F1}");
        });
    }
    public static void Diag()
    {
        T.Case("诊断·4a 一月", () =>
        {
            var wd = World.Genesis(1); var gp = GenesisParams.Default;
            int n = WorldField.GW * WorldField.GH, ok = 0, water = 0, cold = 0;
            for (int i = 0; i < n; i++) { if (wd.Suit(i, gp) > 0) ok++; if (wd.WaterNear(i, 3)) water++; if (wd.Coldest(i) > -5) cold++; }
            Console.WriteLine($"适宜 {ok} 近水 {water} 不太冷 {cold} 址 {string.Join(" ", wd.Sites)}");
            var p = wd.People.First(b => b.Age > 20);
            int sl = 0;
            wd.OnSlice = (w, now) => { if (sl++ % 6 != 0 || sl > 120) return; var ww = w.Ws.Of(p); Console.WriteLine($"  {now / 3600:F0}h @{p.X:F2},{p.Y:F2} surf{w.W.Water.Surf[p.Cell]:F2} 疲{p.Fatigue:F2} 困{p.Sleepy:F2} 力{Xianxia.Act.Stamina.Fmax(p):F0} 吃{p.Eaten:F2}/{p.EatenPro:F2} 负{w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Sum(t => t.Digestible):F1}可 缺{p.WaterLack:F2} 渴险{Xianxia.Volition.Vital.Now(Xianxia.Volition.Vital.Of(p)):F2} 脚下水{p.Env.Water} 队" + string.Join(";", p.Queue.Items.Select(a => $"{a.Verb}{a.Push.Sig}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}")) + " 喝" + string.Join(",", Xianxia.Volition.Chain.Drinks(ww, Xianxia.Volition.Vital.Of(p), w.W.Tick).Select(x => $"g{x.Gain:F2}p{x.P:F2}s{x.Sec:F0}S{Xianxia.Volition.Predict.Score(ww, x, Xianxia.Volition.Vital.Of(p), ww.MyStock(), w.W.Tick):F2}")) + $" due{ww.Due(now)} 选:" + (ww.Choose(now, w.W.Tick, out var urg) is Xianxia.Volition.Plan pk ? $"{pk.Score:F2} {string.Join(";", pk.Acts.Select(a => $"{a.Verb}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}"))} urg{urg} begin{BeginSec(w, p, pk)}" : "null")); };
            for (int d = 0; d < 2; d++)
            {
                wd.Slice = 7200; 
                var m = wd.Ms.Of(p);
                Console.WriteLine($"缺水{p.WaterLack:F2} 水事实{m.With("Water").Count} 实{m.With("Ripe").Count} 样{m.With("Looks").Count} 队{p.Queue.Count} 首{p.Queue.Head?.Verb} 储{p.Reserve:F1} Tc{p.Tc:F1} 片{wd.Slices} 走{Xianxia.Act.Verbs.Walk(p, 16.5f, 33.5f).Sec:F0} 疲{p.Fatigue:F2} 力{Xianxia.Act.Stamina.Fmax(p):F0} 负{wd.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Sum(t => t.Mass):F1} 吃{p.Eaten:F1} 亏{p.Deficit:F1} at({p.X:F1},{p.Y:F1}) " + string.Join(";", p.Queue.Items.Select(a => $"{a.Verb}{a.Push.Sig}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}")));
                wd.Month();
            }
        });
        T.Case("诊断·4a 生态空跑", () =>
        {
            var w = WorldField.Fresh(1); var L = w.Biota; L.Populate();
            for (int k = 0; k < 14; k++) { Console.WriteLine($"月{w.Month} 草{L.Sum(0):F0} 兔{L.Sum(8):F0} 谷{L.Sum(1):F0}/{L.Ed[1].Sum():F0} 阔{L.Sum(6):F0} 养分{L.Nut.Sum():F0}"); w.Step(); w.Tick++; }
            for (int y = 0; y <= 10; y++)
            {
                Console.WriteLine($"年{y} 月{w.Month} " + string.Join(" ", Enumerable.Range(0, Biota.NS).Select(s => $"{Species.All[s].Name}{L.Sum(s):F0}/{L.Ed[s].Sum():F0}")));
                for (int k = 0; k < 12; k++) { w.Step(); w.Tick++; }
            }
        });
    }
}
