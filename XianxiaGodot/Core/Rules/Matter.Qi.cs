// 灵气的形状（阶段 1b-2b-2）之一：东西的五行亲近由成分按质量加权（参数表），火的亲近随温度升（与 1b-1 地气同一做法）。
//   容量 = 亲近 × 干料 × StoreK：亲近高、量大的东西存得多。ReleaseQi：灵气回到某细格的空气里（保持「大格灵气 = 细格之和」）。
using System;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        //                                         金    木    水    火    土
        public static readonly float[][] CompAff = {
            new[] { 0f,   0.1f, 0.9f, 0f,   0f   },   // 水
            new[] { 0f,   0.8f, 0.1f, 0.1f, 0f   },   // 纤维
            new[] { 0f,   0.5f, 0.1f, 0.1f, 0.1f },   // 糖
            new[] { 0f,   0.3f, 0.2f, 0.2f, 0f   },   // 脂肉
            new[] { 0f,   0.1f, 0f,   0.7f, 0.1f },   // 炭
            new[] { 0.1f, 0f,   0f,   0f,   0.7f },   // 矿物
            new[] { 0.9f, 0f,   0f,   0f,   0.1f },   // 金属
            new[] { 0f,   0.3f, 0.2f, 0f,   0.5f },   // 腐殖
            new[] { 0f,   0.3f, 0.2f, 0.2f, 0f   },   // 蛋白（同脂）
        };
        public const float StoreK = 0.2f;

        public static float Affinity(Thing t, int e)
        {
            float m = t.Mass; if (m <= 0) return 0;
            float s = 0; for (int k = 0; k < Comps.N; k++) s += t.C[k] * CompAff[k][e];
            s /= m;
            if (e == 3) s += Math.Max(0, t.Temp - 15) / 20f * 0.1f;
            return Math.Min(1.5f, s);
        }
        public static float Capacity(Thing t, int e) => Affinity(t, e) * Math.Max(0, t.Dry) * StoreK;

        // 灵气回到 (fx, fy) 所在处的天地灵气：有细格就进细格空气，并同步大格
        public void ReleaseQi(int fx, int fy, int e, float q)
        {
            if (q == 0) return;
            int big = Shape.BigOf(fx, fy);
            var p = S?.Get(big);
            if (p != null && p.Q != null) p.Q[e][Shape.LocalOf(fx, fy)] += q;
            _f.Field[e][big] += q;
        }
    }
}
