// 模拟层无头测试：极简断言 + 用例登记。各测试类提供 public static void Register()，这里用反射自动收集
// 运行：Tests/Sim/run.sh　　节奏对比：Tests/Sim/run.sh pace　　性能：Tests/Sim/run.sh bench [种子] [年数] [cult] [serial]、duelbench [场数]
using System;
using System.Collections.Generic;
using System.Reflection;

public static class T
{
    static readonly List<(string name, Action fn, int grp)> _cases = new List<(string, Action, int)>();
    static int _grp;   // 登记时所在的测试类序号：同类用例可能依赖先后，分片按类分
    public static void Case(string name, Action fn) => _cases.Add((name, fn, _grp));
    // 计时用例：并行时互抢 CPU 会超时，单独串行跑
    static bool Timed(string n) => n.Contains("性能") || n.Contains("时限") || n.Contains("ms") || n.Contains("上限") || n.Contains("耗时");
    public static void True(bool c, string msg) { if (!c) throw new Exception(msg); }
    public static void Eq<TV>(TV want, TV got, string msg) { if (!EqualityComparer<TV>.Default.Equals(want, got)) throw new Exception($"{msg}：期望 {want}，实际 {got}"); }
    public static void Near(double want, double got, double eps, string msg) { if (Math.Abs(want - got) > eps) throw new Exception($"{msg}：期望 {want:F5}，实际 {got:F5}"); }

    public static int Main(string[] args)
    {
        if (System.Array.IndexOf(args, "big") >= 0) Xianxia.Rules.WorldField.Configure(1000, 1000); else Xianxia.Rules.WorldField.Configure(200, 120);
        // map=宽x高（格）：history/eco 默认大图 1000×600（10×6 km：同一生成器、同一种子，比 200×120 放大 5 倍）；map=200x120 跑旧小图
        string map = System.Array.Find(args, a => a.StartsWith("map="))?.Substring(4) ?? (args.Length > 0 && (args[0] == "history" || args[0] == "eco") ? "1000x600" : null);
        if (map != null) { var wh = map.Split('x'); Xianxia.Rules.WorldField.Configure(int.Parse(wh[0]), int.Parse(wh[1])); }
        args = System.Array.FindAll(args, a => a != "big" && !a.StartsWith("map="));
        if (args.Length > 0 && args[0] == "history") return WorldTests.History(args);
        if (args.Length > 0 && args[0] == "eco") return WorldTests.Eco(args);   // 生态空跑（无人，含大兽）：eco seed=N years=Y   // 无头跑历史：history seed=N years=Y [out=路径]
        foreach (var t in typeof(T).Assembly.GetTypes())
        {
            var m = t.GetMethod("Register", BindingFlags.Public | BindingFlags.Static);
            if (m != null && m.GetParameters().Length == 0) { m.Invoke(null, null); _grp++; }
        }
        // 诊断用例（名字以「诊断」开头）只在带 diag 参数时跑
        if (System.Array.IndexOf(args, "diag") < 0) _cases.RemoveAll(c => c.name.StartsWith("诊断"));
        string only = System.Array.Find(args, a => a.StartsWith("only="))?.Substring(5);
        if (only != null) _cases.RemoveAll(c => !c.name.Contains(only));
        // shard=k/n：只跑第 k 片的非计时用例（按类分）；timed：只跑计时用例（串行）
        string shard = System.Array.Find(args, a => a.StartsWith("shard="))?.Substring(6);
        if (shard != null)
        {
            var kn = shard.Split('/'); int k = int.Parse(kn[0]), n = int.Parse(kn[1]);
            _cases.RemoveAll(c => Timed(c.name) || c.grp % n != k);
        }
        if (System.Array.IndexOf(args, "timed") >= 0) _cases.RemoveAll(c => !Timed(c.name));
        // reverse：倒序跑；shuffle=种子：打乱（查用例之间是否互相依赖）
        if (System.Array.IndexOf(args, "reverse") >= 0) _cases.Reverse();
        string sh = System.Array.Find(args, a => a.StartsWith("shuffle="))?.Substring(8);
        if (sh != null) { var r = new Random(int.Parse(sh)); for (int i = _cases.Count - 1; i > 0; i--) { int j = r.Next(i + 1); (_cases[i], _cases[j]) = (_cases[j], _cases[i]); } }
        // 每例前清掉所有共享状态：各测试类/搭架的 public static void Reset()（丢掉缓存的世界、身体、心），再加核心里的进程级缓存
        var resets = new List<Action>();
        foreach (var t in typeof(T).Assembly.GetTypes())
        {
            var m = t.GetMethod("Reset", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (m != null && t.Namespace == null) resets.Add((Action)Delegate.CreateDelegate(typeof(Action), m));
        }
        int fail = 0;
        foreach (var (name, fn, _) in _cases)
        {
            foreach (var r in resets) r();
            Xianxia.Sense.Traces.MaxSize = 1;
            try { fn(); Console.WriteLine($"  ok  {name}"); }
            catch (Exception e) { fail++; Console.WriteLine($"FAIL  {name}：{e.Message}"); if (System.Environment.GetEnvironmentVariable("XXST") != null) Console.WriteLine(e); }
        }
        Console.WriteLine(fail == 0 ? $"全部通过（{_cases.Count}）" : $"{fail} / {_cases.Count} 失败");
        return fail == 0 ? 0 : 1;
    }
}
