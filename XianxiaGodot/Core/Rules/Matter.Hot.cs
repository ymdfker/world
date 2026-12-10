// 物质四律之「热」与「变化」的快变部分：有东西烫到 60 °C 以上就开热区，按 1 分钟一步跑，全冷下来就停。
//   每步：烧着的东西耗掉可燃成分放热（少空气则成炭），热一部分留给自己、一部分给同格和四邻细格的东西（顺风多、逆风少）、其余散到空气；
//   超过 100 °C 的水吸热蒸发；东西向空气散热；到燃点、够干、有空气就着；含水过高就灭；
//   熟化（≥70 °C）、烧结（≥800 °C）、冶炼（矿石 + 同格的炭，≥1100 °C）、熔化的金属往低处流；木、草构件受热就变成东西参与燃烧。
//   热账：Released = 燃烧放出的热；ToAir = 散到空气、随蒸汽和烧掉的质量带走的热。东西热量之和的变化 = Released − ToAir。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public (int dx, int dy) Wind = (0, 0);     // 热区里的风向（细格方向）；RunHot 按季节设
        public float RainNow;                      // 热区里正在下的雨（mm/小时）；RunHot 按月雨量估
        public double Released, ToAir;             // 热账（kJ）
        public int HotMinutes;
        const float BurnFrac = 0.02f, BurnMin = 0.002f;   // 每分钟烧掉可燃成分的比例 + 最少量
        // 敞着烧完 kg 可燃物要多久（秒）：dm/dt = −(BurnFrac·m + BurnMin) 每分钟的解
        public static double BurnSec(float kg) => kg <= 0 ? 0 : 60 * Math.Log(1 + BurnFrac * kg / BurnMin) / BurnFrac;
        const float KeepSelf = 0.4f, ToNear = 0.4f;        // 放出的热：留自己 / 给邻近 / 其余散空气
        const float CoolK = 0.01f;                         // 每分钟向空气散掉温差的比例
        const float Latent = 2260;                         // 水的汽化热 kJ/kg

        public double HeatContent() { double s = 0; foreach (var t in All) s += t.HeatCap * t.Temp; return s; }
        public bool AnyHot() { foreach (var t in All) if (t.Burning || t.Temp >= Comps.HotT) return true; return false; }

        public void RunHot(int month, int maxMinutes = 7 * 24 * 60)
        {
            Wind = month >= 4 && month <= 9 ? (0, 1) : (0, -1);
            for (int s = 0; s < maxMinutes && AnyHot(); s++) HotStep(month);
            Wind = (0, 0);
        }

        static long Key(int fx, int fy) => ((long)fy << 32) | (uint)fx;

        // 改成分时保持温度不变，热容变化带走/带来的热记进 ToAir
        void Change(Thing t, int c, float delta) { ToAir -= delta * Comps.Cp[c] * t.Temp; t.C[c] += delta; }

        public void HotStep(int month)
        {
            HotMinutes++;
            var cells = new Dictionary<long, List<Thing>>();
            foreach (var t in All) if (t.At == Where.Ground) { long k = Key(t.Fx, t.Fy); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Thing>(); l.Add(t); }
            var hot = All.Where(t => t.Burning || t.Temp >= Comps.HotT).ToList();
            foreach (var t in hot)
            {
                if (!All.Contains(t)) continue;
                int big = Shape.BigOf(t.Fx, t.Fy);
                float air = t.Sealed ? 0.1f : 1f;
                // 下雨：露天的东西淋湿（雨水从海里来，水账守恒）、降温
                if (RainNow > 0 && !t.Sealed && !InRoom(t))
                {
                    float wkg = RainNow / 60f * 1f;   // 1 m² 每分钟接的雨（kg）
                    W.Sea -= wkg / 1000; Change(t, 0, wkg); Exchange(t, wkg * Comps.Cp[0] * (AirTemp(t, month) - t.Temp));
                }
                // 燃烧
                if (t.Burning)
                {
                    if (t.FuelMass < 1e-3f || t.Moisture > Comps.WetOut)
                    {
                        t.Burning = false;
                        if (t.At == Where.Ground && t.C[(int)Comp.Mineral] + t.C[(int)Comp.Char] > 0)   // 烧剩的灰、炭摊在地上
                            Xianxia.Sense.Traces.Leave(S, new Xianxia.Sense.Trace { Fx = t.Fx, Fy = t.Fy, Is = Xianxia.Sense.Stuff.Ash, Depth = Math.Min(0.05f, (t.C[(int)Comp.Mineral] + t.C[(int)Comp.Char]) / 300f + 0.005f), Size = Math.Max(0.3f, Size(t) * 2), Tick = _f.Tick });
                    }
                    else
                    {
                        float fuel = t.FuelMass, dm = Math.Min(fuel, (BurnFrac * fuel + BurnMin) * air), q = 0, gone = 0, dry0 = t.Dry;
                        foreach (int c in Comps.Burnable)
                        {
                            if (t.C[c] <= 0) continue;
                            float part = t.C[c] / fuel * dm;
                            Change(t, c, -part);
                            if (air < 0.5f && c != (int)Comp.Char) { Change(t, (int)Comp.Char, part * 0.3f); q += part * 0.7f * Comps.HeatMJ[c] * 100; gone += part * 0.7f; }
                            else { q += part * Comps.HeatMJ[c] * 1000; Change(t, (int)Comp.Mineral, part * 0.01f); gone += part * 0.99f; }
                        }
                        // 烧掉的质量带着按干料分到的灵气散回天地
                        if (dry0 > 0) Fade(t, 2 * gone / dry0);
                        if (dry0 > 0) for (int e = 0; e < 5; e++) { float qq = t.Qi[e] * (gone / dry0); t.Qi[e] -= qq; ReleaseQi(t.Fx, t.Fy, e, qq); }
                        Released += q;
                        Spread(t, q, cells);
                    }
                }
                // 沸腾：100 °C 以上的水吸热跑掉，归海
                if (t.Temp > 100 && t.C[0] > 0)
                {
                    float excess = (t.Temp - 100) * t.HeatCap, ev = Math.Min(t.C[0], excess / Latent);
                    float before = t.HeatCap * t.Temp;
                    t.C[0] -= ev; W.Sea += ev / 1000;
                    t.Temp = t.HeatCap > 0 ? (before - ev * Latent - ev * Comps.Cp[0] * 100) / t.HeatCap : t.Temp;
                    ToAir += ev * Latent + ev * Comps.Cp[0] * 100;
                }
                // 向空气散热
                float ta = AirTemp(t, month), dT = (t.Temp - ta) * CoolK * (t.Sealed ? 0.3f : 1);
                ToAir += dT * t.HeatCap; t.Temp -= dT;
                // 起燃
                if (!t.Burning && t.FuelMass > 1e-3f && t.Temp >= t.IgniteAt && t.Moisture < Comps.WetMax && air > 0) t.Burning = true;
                // 熟化
                if (t.Temp >= Comps.CookT && t.C[2] + t.C[3] + t.C[8] > 0) t.Cook = Math.Min(1, t.Cook + 0.01f * (t.Temp - Comps.CookT) / 30);
                // 烧结
                if (t.Temp >= Comps.SinterT && t.C[(int)Comp.Mineral] > 0.5f * t.Dry) t.Block = Math.Min(1, t.Block + 0.01f);
                // 冶炼
                if (t.Temp >= Comps.SmeltT && t.C[(int)Comp.Metal] > 0 && t.C[(int)Comp.Mineral] > t.C[(int)Comp.Metal]) Smelt(t, cells);
                // 熔化的金属往低处流
                if (t.Temp >= Comps.MeltMetal && t.C[(int)Comp.Metal] > 0.8f * t.Dry && t.At == Where.Ground) Flow(t);
            }
        }

        // 给东西加热（kJ）
        static void Exchange(Thing t, float kj) { float hc = t.HeatCap; if (hc > 0) t.Temp += kj / hc; }

        // 放出的热：留自己一部分，给同格其它东西和四邻细格（顺风 ×2、逆风 ×0.5），其余散空气。邻格的木、草构件受热就变成东西
        void Spread(Thing src, float q, Dictionary<long, List<Thing>> cells)
        {
            Exchange(src, q * KeepSelf);
            var recv = new List<(Thing t, float w)>();
            void AddCell(int x, int y, float w)
            {
                if (!Shape.InFine(x, y)) return;
                var part = S?.PartAt(x, y) ?? default;
                if (part.Kind != PartKind.None && (part.M == Mat.Wood || part.M == Mat.Thatch))
                {
                    S.TakePart(x, y);
                    var pt = FromMat(part.M, part.Vol); pt.At = Where.Ground; pt.Fx = x; pt.Fy = y; pt.Temp = 15; Add(pt);
                    ToAir -= pt.HeatCap * pt.Temp;   // 构件进入东西表，带进来的热记账
                    long k = Key(x, y); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Thing>(); l.Add(pt);
                }
                if (cells.TryGetValue(Key(x, y), out var list)) foreach (var o in list) if (o != src && All.Contains(o)) recv.Add((o, w));
            }
            AddCell(src.Fx, src.Fy, 2);
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                float w = 1; if (dx == Wind.dx && dy == Wind.dy && (dx != 0 || dy != 0)) w = 2; else if (dx == -Wind.dx && dy == -Wind.dy && (dx != 0 || dy != 0)) w = 0.5f;
                AddCell(src.Fx + dx, src.Fy + dy, w);
            }
            float give = q * ToNear;
            if (recv.Count == 0) { ToAir += give + q * (1 - KeepSelf - ToNear); return; }
            float sw = recv.Sum(r => r.w);
            foreach (var (t, w) in recv)
            {
                // 受热不超过火源温度（热只从热处流向冷处），多余的散空气
                float kj = give * w / sw, cap = Math.Max(0, (src.Temp - t.Temp) * t.HeatCap);
                if (kj > cap) { ToAir += kj - cap; kj = cap; }
                Exchange(t, kj);
            }
            ToAir += q * (1 - KeepSelf - ToNear);
        }

        // 冶炼：矿石里的金属每分钟分出 1%，耗同格的炭（每 kg 金属 0.3 kg 炭，炭的热给矿石）
        void Smelt(Thing ore, Dictionary<long, List<Thing>> cells)
        {
            if (!cells.TryGetValue(Key(ore.Fx, ore.Fy), out var list)) return;
            var coal = list.FirstOrDefault(o => o != ore && All.Contains(o) && o.C[(int)Comp.Char] > 0.01f);
            var src = coal ?? (ore.C[(int)Comp.Char] > 0.01f ? ore : null); if (src == null) return;
            float dm = Math.Min(ore.C[(int)Comp.Metal] * 0.01f + 1e-4f, Math.Min(ore.C[(int)Comp.Metal], src.C[(int)Comp.Char] / 0.3f));
            if (dm <= 0) return;
            float c = dm * 0.3f;
            Change(src, (int)Comp.Char, -c); float q = c * Comps.HeatMJ[(int)Comp.Char] * 1000; Released += q; Exchange(ore, q * 0.5f); ToAir += q * 0.5f;
            float dry0 = ore.Dry;
            var metal = list.FirstOrDefault(o => o != ore && All.Contains(o) && o.C[(int)Comp.Metal] > 0.8f * Math.Max(1e-6f, o.Dry));
            if (metal == null)
            {
                metal = ore.CopyState(); metal.Block = 1; Add(metal); list.Add(metal);
            }
            float h = dm * Comps.Cp[(int)Comp.Metal];
            ore.C[(int)Comp.Metal] -= dm; ToAir += h * ore.Temp;           // 离开矿石
            ToAir -= h * metal.Temp; metal.C[(int)Comp.Metal] += dm;       // 进入金属
            for (int e = 0; e < 5; e++) { float qq = ore.Qi[e] * (dm / dry0); ore.Qi[e] -= qq; metal.Qi[e] += qq; }
        }

        // 熔化的金属流到最低的相邻细格
        void Flow(Thing t)
        {
            if (S == null) return;
            float h = S.SurfaceAt(t.Fx, t.Fy); int bx = t.Fx, by = t.Fy;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int x = t.Fx + dx, y = t.Fy + dy; if (!Shape.InFine(x, y)) continue;
                float hn = S.SurfaceAt(x, y); if (hn < h - 0.1f) { h = hn; bx = x; by = y; }
            }
            t.Fx = bx; t.Fy = by;
            // 流到有金属的地方就汇成一块
            foreach (var o in All)
                if (o != t && o.At == Where.Ground && o.Fx == bx && o.Fy == by && o.C[(int)Comp.Metal] > 0.8f * Math.Max(1e-6f, o.Dry) && Merge(o, t)) return;
        }
    }
}
