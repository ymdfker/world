// 诊断（只在 diag 参数下跑）：学习·7 为何荒处的活命权重不上升
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Body;

public static class DiagTests
{
    static double Corr(IList<double> x, IList<double> y)
    {
        int n = x.Count; if (n < 3) return double.NaN; double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < n; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); syy += (y[i] - my) * (y[i] - my); }
        return sxx * syy > 0 ? sxy / Math.Sqrt(sxx * syy) : double.NaN;
    }
    static double Slope(IList<double> x, IList<double> y)
    { double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0; for (int i = 0; i < x.Count; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); } return sxy / sxx; }

    public static void Register()
    {
        T.Case("诊断·学习7 荒处选择了什么", () =>
        {
            int NS = int.Parse(Environment.GetEnvironmentVariable("XNS") ?? "4");
            var rs = new Dictionary<string, List<double>>();
            void Acc(string k, double v) { if (!double.IsNaN(v)) { if (!rs.TryGetValue(k, out var l)) rs[k] = l = new List<double>(); l.Add(v); } }
            for (int s = 0; s < NS; s++)
                using (var p = new Pop(70 + s))
                {
                    const string farm = "Push=Press F128 v0", hone = "Push=Rub F64 v0";
                    p.Yield = (act, g, mo) => act != farm ? 1 : g == 1 && mo % 48 >= 44 ? 0 : 40;
                    for (int g = 0; g < 2; g++)
                        for (int i = 0; i < 30; i++)
                            p.Add(g, 20 + 100 * g + (i % 6) * 1.5f, 20 + (i / 6) * 1.5f, 16 + i % 20, i % 2 == 0, (farm, "持:Sugar", 10), (hone, "Sharp=True", 10));
                    // 行为：荒月（两群同月对照）按活命权重占比三分位记下各成人的选择
                    var beh = new Dictionary<(int g, bool fam, int tert, string what), int>();
                    var w0 = new Dictionary<int, float>();
                    for (int m = 0; m < 720; m++)
                    {
                        bool fam = m % 48 >= 44;
                        p.Step();
                        var adults = p.Alive.Where(b => b.Age >= 14).ToList();
                        foreach (var g in new[] { 0, 1 })
                        {
                            var l = adults.Where(b => p.Group[b.Id] == g).OrderBy(b => b.Drive[0] / b.Drive.Sum()).ToList();
                            for (int i = 0; i < l.Count; i++)
                            {
                                var b = l[i]; int tert = i * 3 / l.Count; string what;
                                bool fed = p.Fed.Any(f => f.from == b.Id), cr = p.Cried.Contains(b.Id);
                                if (p.Did.TryGetValue(b.Id, out var d)) what = d.r.Act == farm ? (d.ok ? "种成" : "种空") : "练手"; else what = "歇";
                                if (fed) what += "+喂";
                                var key = (g, fam, tert, what); beh[key] = beh.TryGetValue(key, out var c) ? c + 1 : 1;
                            }
                        }
                    }
                    foreach (var g in new[] { 0, 1 })
                    {
                        string G = g == 0 ? "平常" : "荒处";
                        var all = p.Bs.All.Where(b => p.Group.ContainsKey(b.Id) && p.Group[b.Id] == g).ToList();
                        var kids = all.ToLookup(b => b.MotherId);
                        var dads = all.ToLookup(b => b.FatherId);
                        long end = p.W.Tick;
                        float AgeAt(Body b) => b.Alive ? b.Age : (b.DeathTick - b.BornTick) / 12f + 0;
                        // 适合度样本：开局 30 人 + 前 30 年生的（结局大致可见）
                        var cohort = all.Where(b => b.BornTick <= p.W.Tick - 30 * 12 || b.MotherId == 0).ToList();
                        var x = new List<double>(); var surv = new List<double>(); var off = new List<double>(); var off5 = new List<double>(); var x1 = new List<double>();
                        foreach (var b in cohort)
                        {
                            var ch = kids[b.Id].Concat(dads[b.Id]).Distinct().ToList();
                            x.Add(b.Drive[0] / b.Drive.Sum()); x1.Add(b.Drive[1] / b.Drive.Sum());
                            bool born = b.MotherId != 0;
                            surv.Add(born ? (AgeAt(b) >= 15 ? 1 : 0) : (b.Cause == "" || b.Cause == null || !b.Cause.Contains("饿") ? 1 : 0));
                            off.Add(ch.Count); off5.Add(ch.Count(c => c.Alive ? c.Age >= 5 : (c.DeathTick - c.BornTick) >= 60));
                        }
                        Acc($"{G} r(活命占比,存活)", Corr(x, surv)); Acc($"{G} r(活命占比,活过5岁子女)", Corr(x, off5)); Acc($"{G} r(血脉占比,活过5岁子女)", Corr(x1, off5));
                        Acc($"{G} 斜率 活过5岁子女/活命占比", Slope(x, off5)); Acc($"{G} 均活过5岁子女", off5.Average()); Acc($"{G} 活命占比sd", Math.Sqrt(x.Select(v => (v - x.Average()) * (v - x.Average())).Average()));
                        var alive = all.Where(b => b.Alive).ToList();
                        for (int i = 0; i < 4; i++) Acc($"{G} 末 天性{i}占比", alive.Average(b => b.Drive[i] / b.Drive.Sum()));
                        Acc($"{G} 末人数", alive.Count); Acc($"{G} 出生", all.Count(b => b.MotherId != 0));
                        var cause = all.Where(b => !b.Alive).GroupBy(b => b.Cause).Select(q => $"{q.Key}:{q.Count()}");
                        Console.WriteLine($"      种子 {70 + s} {G}：死因 {string.Join(" ", cause)}；未成年死 {all.Count(b => !b.Alive && (b.DeathTick - b.BornTick) < 60)}");
                        var top = alive.Select(b => p.Top(b, "持:Sugar")).ToList();
                        Acc($"{G} 末 种法强度", top.Where(r => r != null).Select(r => (double)r.Strength).DefaultIfEmpty(0).Average());
                        Acc($"{G} 末 会种比例", top.Count(r => r != null) / (double)Math.Max(1, top.Count));
                        Acc($"{G} 末 储备kg", alive.Average(b => b.Reserve));
                        Acc($"{G} 末 练手占做法", p.Ms.All.Count() > 0 ? alive.Average(b => p.Ms.Of(b).Recipes.Where(r => r.Act == hone).Select(r => (double)r.Strength).DefaultIfEmpty(0).Max()) : 0);
                        foreach (bool fam in new[] { true, false })
                            for (int t = 0; t < 3; t++)
                            {
                                var row = beh.Where(kv => kv.Key.g == g && kv.Key.fam == fam && kv.Key.tert == t).ToList(); int tot = row.Sum(kv => kv.Value);
                                Console.WriteLine($"        {G} {(fam ? "荒月" : "常月")} 活命三分位{t}：" + string.Join(" ", row.OrderBy(kv => kv.Key.what).Select(kv => $"{kv.Key.what} {100.0 * kv.Value / tot:F0}%")));
                            }
                    }
                }
            foreach (var kv in rs.OrderBy(k => k.Key))
            {
                var l = kv.Value; double m = l.Average(), sd = l.Count > 1 ? Math.Sqrt(l.Sum(v => (v - m) * (v - m)) / (l.Count - 1)) : 0;
                Console.WriteLine($"      {kv.Key}：均 {m:F4} ± {1.96 * sd / Math.Sqrt(l.Count):F4}（各种子 {string.Join(" ", l.Select(v => v.ToString("F3")))}）");
            }
        });
    }
}
