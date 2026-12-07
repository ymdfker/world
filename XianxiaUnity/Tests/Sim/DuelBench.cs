// 斗法核心基准：随机生成各色斗法者（含轮转、法宝、阵、帮手）跑 N 场，计时并打印结果指纹（改 Duel.cs 前后应一致）
//   Tests/Sim/run.sh duelbench [场数]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Xianxia.Rules;

public static class DuelBench
{
    static Fighter Rand(Mulberry32 r, string id)
    {
        var f = new Fighter { Id = id, S = (float)r.Range(0, 300), HpMax = (float)r.Range(60, 400), Aggr = (float)r.Next(), Caution = (float)r.Next(), KillIntent = (float)r.Next(), BodyPow = (float)r.Range(0.3, 3) };
        for (int e = 0; e < 5; e++) { f.Counts[e] = r.Next() < 0.5 ? r.RangeInt(0, 12) : 0; f.Pools[e] = f.Counts[e] > 0 ? (float)r.Range(0, 800) : 0; }
        if (r.Next() < 0.6) { f.AtkEff = (float)r.Next(); f.AtkElem = r.RangeInt(-1, 4); f.Combo = r.Next() < 0.3; }
        if (r.Next() < 0.5) f.BodyEff = (float)r.Next();
        if (r.Next() < 0.3) f.Arts.Add(new DuelArt { Emit = true, Amount = (float)r.Range(1, 20), E = (Element)r.RangeInt(0, 4), Stored = (float)r.Range(0, 400), Cost = (float)r.Range(2, 30) });
        if (r.Next() < 0.3) f.Arts.Add(new DuelArt { Emit = false, Accel = (float)r.Range(100, 3000), Stored = (float)r.Range(0, 400), Cost = (float)r.Range(1, 10) });
        if (r.Next() < 0.2) { f.Formation = new DuelFormation { Amount = (float)r.Range(1, 20), E = (Element)r.RangeInt(0, 4), Stored = (float)r.Range(0, 400), Cost = (float)r.Range(2, 30), Period = (float)r.Range(0.5, 2) }; f.Home = r.Next() < 0.7; }
        if (r.Next() < 0.3) { f.S = 0; for (int e = 0; e < 5; e++) { f.Counts[e] = 0; f.Pools[e] = 0; } f.Arts.Clear(); f.Formation = null; }   // 凡人
        return f;
    }

    public static void Run(string[] args)
    {
        int n = args.Length > 1 ? int.Parse(args[1]) : 3000;
        var gen = new Mulberry32(12345); var rng = new Mulberry32(999);
        double h = 0; var sw = Stopwatch.StartNew();
        for (int k = 0; k < n; k++)
        {
            var A = new List<Fighter> { Rand(gen, "a0") }; var B = new List<Fighter> { Rand(gen, "b0") };
            if (gen.Next() < 0.25) A.Add(Rand(gen, "a1"));
            if (gen.Next() < 0.25) B.Add(Rand(gen, "b1"));
            var res = Duel.Run(A, B, rng.Next);
            h = h * 1.0000001 + res.Winner * 7 + res.Time + (res.LoserDied ? 3 : 0) + (res.LoserDown ? 5 : 0);
            foreach (var s in res.States) { h += s.Hp * 0.37 + s.Spent * 0.11 + s.Dealt * 0.13 + s.Taken * 0.17; foreach (var a in s.Arts) h += a.Stored * 0.01; if (s.Formation != null) h += s.Formation.Stored * 0.03; }
        }
        Console.WriteLine($"斗法 {n} 场：{sw.Elapsed.TotalMilliseconds:F0} ms（{sw.Elapsed.TotalMilliseconds / n:F3} ms/场）　指纹 {h:R}　rng {rng.Next():R}");
    }
}
