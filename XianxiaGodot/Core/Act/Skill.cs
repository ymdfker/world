// 熟练：按「工具主成分 × 用力方式 × 对象主成分」记次数，不按技能名。熟练 = 1 − e^{−n/N0}（越练涨越慢）；
//   不练 n 按 e^{−Δt/Tforget} 退（读写时惰性折算）。效果：准头（Stamina.Aim）、省力（Save）。
using System;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static class Skill
    {
        public const float N0 = 200;                      // 练这么多次到 63%
        public const double Tforget = 365 * 86400.0;      // 一年不练退到 1/e
        public const float SaveMax = 0.4f;                // 最熟时少耗四成
        // 主成分：干料里最多的那种物理成分；空手 −1
        public static int Major(Thing t)
        {
            if (t == null) return -1;
            int k = -1; float m = 0; for (int c = 1; c < Comps.N; c++) if (t.C[c] > m) { m = t.C[c]; k = c; } return k;
        }
        public static int Key(Thing tool, Mode mode, Thing target) => (Major(tool) + 1) * 64 + (int)mode * 8 + Math.Max(0, Major(target));
        static float N(B b, int k, double now) => b.Skill.TryGetValue(k, out var s) ? s.n * (float)Math.Exp(-Math.Max(0, now - s.at) / Tforget) : 0;
        public static float Of(B b, Thing tool, Mode mode, Thing target, double now) => 1 - MathF.Exp(-N(b, Key(tool, mode, target), now) / N0);
        public static void Use(B b, Thing tool, Mode mode, Thing target, float times, double now) { int k = Key(tool, mode, target); b.Skill[k] = (N(b, k, now) + times, now); }
        // 能耗倍数
        public static float Save(B b, Thing tool, Mode mode, Thing target, double now) => 1 - SaveMax * Of(b, tool, mode, target, now);
    }
}
