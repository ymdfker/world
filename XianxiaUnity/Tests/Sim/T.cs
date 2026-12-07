// 模拟层无头测试：极简断言 + 用例登记。各测试类提供 public static void Register()，这里用反射自动收集
// 运行：Tests/Sim/run.sh　　节奏对比：Tests/Sim/run.sh pace　　性能：Tests/Sim/run.sh bench [种子] [年数] [cult] [serial]、duelbench [场数]
using System;
using System.Collections.Generic;
using System.Reflection;

public static class T
{
    static readonly List<(string name, Action fn)> _cases = new List<(string, Action)>();
    public static void Case(string name, Action fn) => _cases.Add((name, fn));
    public static void True(bool c, string msg) { if (!c) throw new Exception(msg); }
    public static void Eq<TV>(TV want, TV got, string msg) { if (!EqualityComparer<TV>.Default.Equals(want, got)) throw new Exception($"{msg}：期望 {want}，实际 {got}"); }
    public static void Near(double want, double got, double eps, string msg) { if (Math.Abs(want - got) > eps) throw new Exception($"{msg}：期望 {want:F5}，实际 {got:F5}"); }

    public static int Main(string[] args)
    {
        if (System.Array.IndexOf(args, "big") >= 0) Xianxia.Rules.WorldField.Configure(1000, 1000); else Xianxia.Rules.WorldField.Configure(200, 120);
        args = System.Array.FindAll(args, a => a != "big");
        if (args.Length > 0 && args[0] == "map") { MapDump.Run(); return 0; }
        if (args.Length > 0 && args[0] == "pace") { Pace.Run(args); return 0; }
        if (args.Length > 0 && args[0] == "bench") { Bench.Run(args); return 0; }
        if (args.Length > 0 && args[0] == "duelbench") { DuelBench.Run(args); return 0; }
        foreach (var t in typeof(T).Assembly.GetTypes())
        {
            var m = t.GetMethod("Register", BindingFlags.Public | BindingFlags.Static);
            if (m != null && m.GetParameters().Length == 0) m.Invoke(null, null);
        }
        string only = System.Array.Find(args, a => a.StartsWith("only="))?.Substring(5);
        if (only != null) _cases.RemoveAll(c => !c.name.Contains(only));
        int fail = 0;
        foreach (var (name, fn) in _cases)
        {
            try { fn(); Console.WriteLine($"  ok  {name}"); }
            catch (Exception e) { fail++; Console.WriteLine($"FAIL  {name}：{e.Message}"); if (System.Environment.GetEnvironmentVariable("XXST") != null) Console.WriteLine(e); }
        }
        Console.WriteLine(fail == 0 ? $"全部通过（{_cases.Count}）" : $"{fail} / {_cases.Count} 失败");
        return fail == 0 ? 0 : 1;
    }
}
