// 性能基准：种子 7 跑 100 年，按阶段计时（反射调各阶段，顺序与 WorldSim.Step 相同），末尾打印确定性摘要
//   Tests/Sim/run.sh bench [种子] [年数]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Xianxia.Rules;
using Xianxia.Sim;

public static class Bench
{
    public static void Run(string[] args)
    {
        int seed = args.Length > 1 ? int.Parse(args[1]) : 7, years = args.Length > 2 ? int.Parse(args[2]) : 100;
        {
            var sw0 = Stopwatch.StartNew();
            var f0 = new WorldField { Seed = 7 }; f0.Init();
            Console.WriteLine($"开天（生成 + 空跑）{sw0.Elapsed.TotalSeconds:F1} 秒（{WorldField.GW}×{WorldField.GH}，目标 ≤ 60 秒）");
            sw0.Restart(); for (int m = 0; m < 12; m++) f0.Step();
            Console.WriteLine($"天地一年 {sw0.Elapsed.TotalSeconds:F2} 秒（目标 ≤ 3 秒）");
        }
        var total = Stopwatch.StartNew();
        var f = new WorldField { Seed = seed }; f.Init();
        var s = new WorldSim(f); s.Init();
        if (args.Contains("cult"))   // 压测修士路径（斗法、炼丹、炼器、功法）：开天时把每人一半的亲近窍穴打开、灌满，三分之一筑基
            foreach (var a in s.Agents.ToList())
            {
                for (int i = 0; i < WorldSim.Xue; i += 2) if (a.XueElem[i] >= 0) s.OpenXue(a, i);
                for (int e = 0; e < 5; e++) a.QiE[e] = a.CapOf(e);
                if (a.Id % 3 == 0 && a.Opened > 0) { a.Realm = 1; a.Life += 80; }
            }
        double initMs = total.Elapsed.TotalMilliseconds;
        var causes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        s.OnDeath += (d, k) => causes[d.Cause] = causes.GetValueOrDefault(d.Cause) + 1;
        string[] names = { "StepAgents", "StepItems", "StepSpirit", "StepFood", "StepGround" };
        var ms = names.Select(n => (Action)Delegate.CreateDelegate(typeof(Action), s, typeof(WorldSim).GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))).ToArray();
        var t = new double[names.Length + 1];
        var sw = new Stopwatch();
        var pop = new List<string>();
        int months = years * 12;
        var loop = Stopwatch.StartNew();
        for (int m = 0; m < months; m++)
        {
            sw.Restart(); f.Step(); t[0] += sw.Elapsed.TotalMilliseconds;
            f.Tick++;
            for (int i = 0; i < ms.Length; i++) { sw.Restart(); ms[i](); t[i + 1] += sw.Elapsed.TotalMilliseconds; }
            if ((m + 1) % 120 == 0) pop.Add($"{s.Agents.Count}");
        }
        double loopMs = loop.Elapsed.TotalMilliseconds;
        Console.WriteLine($"种子 {seed}，{years} 年：初始化 {initMs:F0} ms，主循环 {loopMs:F0} ms（{loopMs / months:F2} ms/月）");
        Console.WriteLine($"  Field.Step   {t[0],9:F0} ms  {t[0] / months,7:F3} ms/月");
        for (int i = 0; i < names.Length; i++) Console.WriteLine($"  {names[i],-12} {t[i + 1],9:F0} ms  {t[i + 1] / months,7:F3} ms/月");
        // 确定性摘要
        Console.WriteLine($"  人口（每 10 年）{string.Join(" ", pop)}");
        Console.WriteLine($"  死因 {string.Join(" ", causes.Select(kv => $"{kv.Key} {kv.Value}"))}");
        Console.WriteLine($"  {s.Summary()}");
        double h = 0; foreach (var a in s.Agents) h = h * 1.000001 + a.X * 3 + a.Y * 7 + a.Qi + a.Age + a.Opened * 11 + a.Bag.Count;
        double fh = 0; for (int e = 0; e < 5; e++) for (int i = 0; i < f.Field[e].Length; i++) fh += f.Field[e][i] * (i % 97 + 1);
        Console.WriteLine($"  指纹 agents {h:R}　field {fh:R}　herbs {s.Herbs.Count} ores {s.Ores.Count} ground {s.Ground.Count} 灵物 {s.ThingsQi():R}");
    }
}
