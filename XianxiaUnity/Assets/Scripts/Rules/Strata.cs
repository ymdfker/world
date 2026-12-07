// 地下分层（阶段 1b-2a）：「种子 + 坐标 + 深度」的确定函数，现算不存。
//   从上往下：表土（Land.Soil）→ 风化层（碎石夹土，坡缓处厚）→ 岩（火成岩或普通岩，取 Land.Rock）；
//   断层附近夹一层含金属矿岩：Land.Rock 是矿的格子（露头）紧贴风化层下面，其余裂隙大的格子埋得深些。
//   Land.Rock 仍是「最上面的岩层」，1b-1 的亲近、灵脉不变。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    // 料：挖出来、堆上去、做构件用的东西（1b-2b 统一成「东西」）。茅草、木头要到 1b-3 才长得出来，先在这里占位
    public enum Mat : byte { Soil, Gravel, Stone, Igneous, Ore, Thatch, Wood }

    public static class Strata
    {
        public static float GravelThick(Land t, int i) => Math.Clamp(2.5f * (1 - t.Slope[i] / 0.8f), 0.3f, 2.5f);

        // 矿层：(顶深, 厚度)；没有就是 (0, 0)
        public static (float top, float thick) OreBand(Land t, int i)
        {
            float rockTop = t.Soil[i] + GravelThick(t, i), c = t.Crack[i];
            if (t.Rock[i] == RockKind.Ore) return (rockTop, 3 + 4 * c);
            if (c > 0.3f) return (rockTop + 2 + 10 * (1 - c), 1 + 4 * c);
            return (0, 0);
        }

        public static Mat MatAt(Land t, int i, float depth)
        {
            float s = t.Soil[i]; if (depth < s) return Mat.Soil;
            float g = s + GravelThick(t, i); if (depth < g) return Mat.Gravel;
            var (ot, oh) = OreBand(t, i);
            if (oh > 0 && depth >= ot && depth < ot + oh) return Mat.Ore;
            return t.Rock[i] == RockKind.Igneous ? Mat.Igneous : Mat.Stone;
        }

        // 取出深度 [d0, d1) 这一段、面积 area 的料，按种类累加进 into（m³）
        public static void Take(Land t, int i, float d0, float d1, float area, Dictionary<Mat, float> into)
        {
            if (d1 <= d0) return;
            var (ot, oh) = OreBand(t, i);
            float s = t.Soil[i], g = s + GravelThick(t, i);
            var cuts = new List<float> { d0, d1, s, g };
            if (oh > 0) { cuts.Add(ot); cuts.Add(ot + oh); }
            cuts.RemoveAll(c => c < d0 || c > d1);
            cuts.Sort();
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                float a = cuts[k], b = cuts[k + 1]; if (b - a <= 0) continue;
                var m = MatAt(t, i, (a + b) / 2);
                into[m] = (into.TryGetValue(m, out var v) ? v : 0) + (b - a) * area;
            }
        }

        // 松散：土、碎石，以及一切堆起来的料。松散的料坡陡了会塌
        public static bool LooseNatural(Mat m) => m == Mat.Soil || m == Mat.Gravel;
    }
}
