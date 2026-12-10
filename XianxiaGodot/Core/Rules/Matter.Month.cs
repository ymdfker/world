// 物质四律之「变化」的慢变部分（每月一遍；地上的和身上的同一套，身上的以持有者所在处为环境）：东西的温度随所在处气温；淋雨、泡水吸水，通风处晾干；有机成分随温度、湿度腐坏成腐殖。
//   水账：吸的水从所在大格地表水里取，晾干的水归海（与 Water 的蒸发同一去处），总水量守恒。
//   灵气账：腐殖带着按质量分到的灵气还给所在大格的地下灵气；离开东西的水不带灵气（灵气按干料分）。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public const float Rainy = 30;          // mm/月：超过这个算淋湿
        public const float WadeDepth = 1.0f;    // m：身上的东西要水深过这个才泡得到
        public const float EvapBase = 0.15f;    // 15 °C、风速 1 时每月蒸发掉的含水比例

        public void StepMonth(int month)
        {
            var list = All.ToArray();
            foreach (var t in list)
            {
                if (t.At == Where.Inside) continue;   // 容器里的东西由容器那一侧处理（1b-4）
                // 身上的东西：所在处 = 持有者所在格（Cell），同一套定律；囊中的挡雨，手里的照淋；只有没过身子的深水才泡得到
                bool carried = t.At == Where.Body;
                var (fx, fy) = Cell(t);
                int big = Shape.BigOf(fx, fy);
                float ta = AirTemp(t, month);
                if (!t.Burning && t.Temp < Comps.HotT) t.Temp = ta;
                float an = _f.Anomaly != null ? _f.Anomaly[big] : 0;
                bool roofed = InRoom(t) || t.Sealed || (carried && t.Stowed);
                bool rained = !roofed && Cl.Rain(big, month, an) > Rainy;
                bool soaked = !t.Sealed && WaterDepth(t) > (carried ? WadeDepth : 0.05f);
                // 吸水
                if (rained) Fade(t, RainFade, writtenOnly: true);
                if (rained || soaked)
                {
                    float cap = 0; for (int k = 1; k < Comps.N; k++) cap += t.C[k] * Comps.Absorb[k] * (1 - 0.8f * t.Block);
                    float need = cap - t.C[0];
                    if (need > 0)
                    {
                        float avail = W.Surf[big] * 1000;
                        float take = Math.Min(need, avail);
                        float s0 = W.Surf[big]; W.Surf[big] = s0 - take / 1000; float c0 = t.C[0]; t.C[0] = c0 + take;
                        W.Sea += ((double)s0 - W.Surf[big]) - ((double)t.C[0] - c0) / 1000;   // float 舍入的差记海（守恒）
                    }
                }
                else if (!t.Sealed && t.C[0] > 0)
                {   // 晾干
                    float r = EvapBase * (float)Math.Pow(2, (ta - 15) / 10) * Cl.WindSpeed(big, month);
                    if (ta < 0) r *= 0.1f;
                    float ev = t.C[0] * Math.Clamp(r, 0, 0.95f);
                    t.C[0] -= ev; W.Sea += ev / 1000;
                }
                // 腐坏
                float dryBefore = t.Dry, rotted = 0;
                foreach (int c in Comps.Organic)
                {
                    float d = t.C[c] * RotFrac(t, c, ta, 30);
                    if (d <= 0) continue;
                    t.C[c] -= d; t.C[(int)Comp.Humus] += d; rotted += d;
                }
                if (dryBefore > 0) Fade(t, 2 * rotted / dryBefore);   // 烂掉的干料比例让痕迹变浅
                // 地上的腐殖还给土，带走按干料比例分到的灵气；身上的腐殖留在东西里（烂成一团），放回地上后再还土
                float h = t.C[(int)Comp.Humus], dry = t.Dry;
                if (!carried && h > 0 && dry > 0)
                {
                    float share = h / dry;
                    for (int e = 0; e < 5; e++) { float q = t.Qi[e] * share; t.Qi[e] -= q; _f.Under[e][big] += q; }
                    Humus[big] += h; t.C[(int)Comp.Humus] = 0;
                }
                if (t.Mass < 1e-4f) { for (int e = 0; e < 5; e++) _f.Under[e][big] += t.Qi[e]; W.Sea += t.C[0] / 1000; Remove(t); }
            }
            if (AnyHot()) RunHot(month);
        }
    }
}
