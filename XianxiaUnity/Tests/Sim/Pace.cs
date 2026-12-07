// 节奏对比：几个种子并行各跑若干年，看人口和资源（年产粮）的关系、死因、修士练气到筑基要多久
//   Tests/Sim/run.sh pace                     三个种子（7 11 23）× 100 年
//   Tests/Sim/run.sh pace years=60 seeds=7    只跑一个种子 60 年
//   Tests/Sim/run.sh pace shock [shockf=0.7]  地力冲击实验：第 60 年天然地力与当前地力乘 0.7，第 100 年天然地力恢复（当前地力按物理慢慢回升），跑到 160 年
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xianxia.Rules;
using Xianxia.Sim;

public static class Pace
{
    static int Step; static float ShockF = 0.7f;
    sealed class Result { public string Text; public List<long> Months = new List<long>(); public int Born, High; }

    public static void Run(string[] args)
    {
        int years = 100; int[] seeds = { 7, 11, 23 }; bool shock = false; Step = 0;
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("years=")) years = int.Parse(a.Substring(6));
            else if (a.StartsWith("seeds=")) seeds = a.Substring(6).Split(',').Select(int.Parse).ToArray();
            else if (a.StartsWith("step=")) Step = int.Parse(a.Substring(5));
            else if (a == "shock") shock = true;
            else if (a.StartsWith("shockf=")) ShockF = float.Parse(a.Substring(7));
        }
        if (shock && !args.Any(a => a.StartsWith("years="))) years = 160;
        // 预热懒加载的静态表（药种、矿料、亲和缓存），之后各线程只读
        foreach (var h in Herbs.All) WorldSim.HerbAff(h.Id);
        { var f0 = new WorldField { Seed = 1 }; f0.Init(); var s0 = new WorldSim(f0); s0.Init(); for (int m = 0; m < 13; m++) s0.Step(); }

        var res = new Result[seeds.Length];
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, seeds.Length, k => res[k] = RunSeed(seeds[k], years, shock));
        foreach (var r in res) Console.Write(r.Text);
        var months = res.SelectMany(r => r.Months).OrderBy(v => v).ToList();
        int born = res.Sum(r => r.Born), high = res.Sum(r => r.High);
        if (months.Count == 0) Console.WriteLine($"新生 {born} 人，无人筑基");
        else Console.WriteLine($"新生 {born} 人，其中筑基 {months.Count} 人；练气→筑基 中位 {months[months.Count / 2]} 月，平均 {months.Average():F0} 月；{years} 年后筑基及以上合计 {high} 人");
        Console.WriteLine($"用时 {sw.Elapsed.TotalSeconds:F1} 秒");
    }

    static Result RunSeed(int seed, int years, bool shock)
    {
        var r = new Result(); var sb = new System.Text.StringBuilder();
        var f = new WorldField { Seed = seed }; f.Init();
        var s = new WorldSim(f); s.Init();
        var seenBorn = new HashSet<int>(); var seenUp = new HashSet<int>();
        var causes = new Dictionary<string, int>(); s.OnDeath += (d, k) => causes[d.Cause] = causes.GetValueOrDefault(d.Cause) + 1;
        var popAt = new List<string> { $"0年 {s.Agents.Count}" };
        int step = Step > 0 ? Step : shock ? 5 : 10;
        sb.AppendLine($"种子 {seed}：每 {step} 年（年均）　人口 ｜ 庄稼产 / 收 ｜ 野生产 / 采 ｜ 平均地力（天然）｜ 年景");
        float wsum = 0; int deaths0 = 0, starve0 = 0, born0 = 0;
        for (int m = 0; m < years * 12; m++)
        {
            if (shock && m == 60 * 12) for (int i = 0; i < s.Fertility.Length; i++) { s.FertBase[i] *= ShockF; s.Fertility[i] *= ShockF; }
            if (shock && m == 100 * 12) for (int i = 0; i < s.Fertility.Length; i++) s.FertBase[i] /= ShockF;
            s.Step();
            if (s.Month == 1) wsum += s.Weather.Average();
            foreach (var a in s.Agents)
            {
                if (a.BornTick <= 0) continue;
                if (seenBorn.Add(a.Id)) r.Born++;
                if (a.Realm >= 1 && seenUp.Add(a.Id)) r.Months.Add(s.Tick - a.BornTick);
            }
            if ((m + 1) % 300 == 0) popAt.Add($"{(m + 1) / 12}年 {s.Agents.Count}（凡人 {s.Agents.Count(a => a.Opened == 0)}）");
            if ((m + 1) % (12 * step) == 0)
            {
                int d = causes.Values.Sum(), st = causes.GetValueOrDefault("starve");
                sb.AppendLine($"    {(m + 1) / 12,3}年  {s.Agents.Count,4} 人 ｜ {s.ProdCrop / step,6:F0} / {s.GotCrop / step,6:F0} ｜ {s.ProdWild / step,6:F0} / {s.GotWild / step,6:F0} ｜ {s.Fertility.Average():F3}（{s.FertBase.Average():F3}）｜ {wsum / step:F2}　（这 {step} 年：生 {r.Born - born0} 死 {d - deaths0}，饿死 {st - starve0}）");
                s.ProdWild = s.ProdCrop = s.GotWild = s.GotCrop = 0; wsum = 0; deaths0 = d; starve0 = st; born0 = r.Born;
            }
        }
        r.High = s.Agents.Count(a => a.Realm >= 1);
        sb.AppendLine($"    {s.Summary()}");
        sb.AppendLine($"    人口 {string.Join("　", popAt)}　｜　新生 {r.Born}　｜　死因 {string.Join(" ", causes.Select(kv => $"{kv.Key} {kv.Value}"))}");
        r.Text = sb.ToString();
        return r;
    }
}
