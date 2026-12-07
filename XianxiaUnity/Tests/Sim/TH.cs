// 测试工具：造世界、造人、算灵气总量
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class TH
{
    public static WorldSim Sim(int seed = 5) { var f = new WorldField { Seed = seed }; f.Init(); var s = new WorldSim(f); s.InitFertility(); return s; }
    // 身边一片（ForageR 内）地力合计最高的格子：大地图上单格最肥的地可能孤零零在边上
    public static int FertileArea(WorldSim s)
    {
        int gw = WorldField.GW, gh = WorldField.GH, r = (int)WorldSim.ForageR, best = 0; double bestSum = -1;
        for (int y = r; y < gh - r; y += 2) for (int x = r; x < gw - r; x += 2)
        {
            double t = 0;
            for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++) if (dx * dx + dy * dy <= r * r) t += s.Fertility[(y + dy) * gw + x + dx];
            if (t > bestSum) { bestSum = t; best = y * gw + x; }
        }
        return best;
    }
    public static double FieldSum(WorldSim s) { double t = 0; foreach (var arr in s.Field.Field) foreach (var v in arr) t += v; foreach (var arr in s.Field.Under) foreach (var v in arr) t += v; return t; }
    // 天地 + 所有人体内 + 万物所含（草木、矿、丹药、法宝、食物、地上的东西）的灵气总量
    public static double Total(WorldSim s) { double t = FieldSum(s) + s.ThingsQi(); foreach (var a in s.Agents) t += WorldSim.BodyQi(a); return t; }
    public static int[] None() => Enumerable.Repeat(-1, 36).ToArray();
    // 造一个指定窍穴亲近的人：elem[i] = -1 表示不亲近；亲近的容量统一为 cap
    public static Agent Person(WorldSim s, float x, float y, float age, int[] elem, float cap)
        => s.NewAgent(x, y, age, elem, elem.Select(e => e >= 0 ? cap : 0f).ToArray());
    // 全身窍穴都亲近属性 e、每穴容量 cap；开了 open 里的窍穴（默认 10、11、13 连成一串），存量灌满
    public static Agent Cultivator(WorldSim s, float x, float y, int e = 1, float cap = 10, params int[] open)
    {
        var a = Person(s, x, y, 25, Enumerable.Repeat(e, 36).ToArray(), cap);
        foreach (var i in open.Length > 0 ? open : new[] { 10, 11, 13 }) s.OpenXue(a, i);
        for (int k = 0; k < 5; k++) a.QiE[k] = a.CapOf(k);
        return a;
    }
    // 某属性地上灵气最浓的陆地格（不一定是灵脉）
    public static (float x, float y) VeinOf(WorldSim s, Element e)
    {
        var f = s.Field.Field[(int)e]; int best = -1;
        for (int i = 0; i < f.Length; i++) if (s.Field.Terrain.Height[i] > 0 && (best < 0 || f[i] > f[best])) best = i;
        return (best % WorldField.GW + 0.5f, best / WorldField.GW + 0.5f);
    }
}
