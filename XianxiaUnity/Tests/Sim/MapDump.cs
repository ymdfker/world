// 生成结果可视化（给人看）：Tests/Sim/run.sh map big → /tmp/xx_map/*.ppm
using System; using System.IO; using Xianxia.Rules;
public static class MapDump
{
    public static void Run()
    {
        var f = new WorldField { Seed = 7 }; f.Init();
        Directory.CreateDirectory("/tmp/xx_map");
        Dump("height", i => f.Terrain.Height[i] < 0 ? (0, 40, 120) : Gray(f.Terrain.Height[i] / 2500f));
        Dump("rain", i => Gray(f.Climate.AnnualRain[i] / 2500f));
        Dump("water", i => f.Terrain.Height[i] < 0 ? (20, 60, 160) : f.Water.Surf[i] > 5 ? (40, 90, 220) : Gray(f.Terrain.Height[i] / 2500f));
        for (int e = 0; e < 5; e++) { int ee = e; float mx = 1e-9f; foreach (var v in f.Field[e]) mx = Math.Max(mx, v); Dump("qi_" + e, i => Gray(f.Field[ee][i] / mx)); }
        { float mf = 1; foreach (var v in f.Water.Flow) mf = Math.Max(mf, v); Dump("flow", i => f.Terrain.Height[i] < 0 ? (0, 40, 120) : Gray(MathF.Log(1 + f.Water.Flow[i]) / MathF.Log(1 + mf))); }
        // 统计：洼地比例、最大流量
        int n = WorldField.GW * WorldField.GH, land = 0, dep = 0;
        var idx = new int[n];
        for (int i = 0; i < n; i++) { idx[i] = i; if (f.Terrain.Height[i] >= 0) { land++; if (f.Water.Fill[i] > f.Terrain.Height[i] + 0.01f) dep++; } }
        int wet = 0; for (int i = 0; i < n; i++) if (f.Terrain.Height[i] >= 0 && f.Water.Surf[i] > 5) wet++;
        Console.WriteLine($"内陆积水 {wet} 格（{100.0 * wet / Math.Max(1, land):F2}%）");
        Console.WriteLine($"陆地 {land} 格，洼地 {dep} 格（{100.0 * dep / Math.Max(1, land):F2}%）");
        Array.Sort(idx, (a, b) => f.Water.Flow[b].CompareTo(f.Water.Flow[a]));
        // 入海河口：下游是海、流量 > 1e5 的格
        int mouths = 0; for (int i = 0; i < n; i++) { int d = f.Water.Down[i]; if (f.Terrain.Height[i] >= 0 && d >= 0 && f.Terrain.Height[d] < 0 && f.Water.Flow[i] > 2e4f) { if (f.Water.Flow[i] > 1e5f) mouths++; Console.WriteLine($"  河口 ({i % WorldField.GW},{i / WorldField.GW}) {f.Water.Flow[i]:F0}"); } }
        Console.WriteLine($"入海大河 {mouths} 条");
        for (int k = 0; k < 5; k++) { int i = idx[k]; Console.WriteLine($"  Flow #{k + 1} {f.Water.Flow[i]:F1} @ ({i % WorldField.GW},{i / WorldField.GW}) 高 {f.Terrain.Height[i]:F1}"); }
        Console.WriteLine("写到 /tmp/xx_map/");
    }
    static (int, int, int) Gray(float v) { int g = (int)(Math.Clamp(v, 0, 1) * 255); return (g, g, g); }
    static void Dump(string name, Func<int, (int r, int g, int b)> px)
    {
        int W = WorldField.GW, H = WorldField.GH;
        using var s = File.Create($"/tmp/xx_map/{name}.ppm");
        var head = System.Text.Encoding.ASCII.GetBytes($"P6 {W} {H} 255\n"); s.Write(head, 0, head.Length);
        for (int y = H - 1; y >= 0; y--) for (int x = 0; x < W; x++) { var (r, g, b) = px(y * W + x); s.WriteByte((byte)r); s.WriteByte((byte)g); s.WriteByte((byte)b); }
    }
}
