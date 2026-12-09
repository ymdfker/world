// 物质四律之「力」：硬度、强度由组成与成块程度算出（Thing.Hardness/Strength）。
//   切、凿、磨：工具比对象硬才削得下对象的料，速率 ∝ 硬度差 × 用力 × 时间；否则磨损的是工具。
//   受力超过强度就断。搬运：背得动的上限 ∝ 力气，几个人力气相加；超过一半开始变慢，满载 0.3，超上限走不动。
using System;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public const float CutRate = 0.01f;          // kg / (硬度差 · 用力 · 分钟)
        public const float CarryPerStrength = 30;     // 力气 1（凡人成年）背得动 30 kg

        // 返回削下来的 kg；削下的料成为同格的一份新东西
        public float Cut(Thing tool, Thing target, float force, float minutes)
        {
            float d = tool.Hardness - target.Hardness;
            if (d <= 0)
            {   // 工具更软：磨掉工具自己
                float wear = Math.Min(tool.Dry, CutRate * 0.1f * (0.1f - d) * force * minutes);
                Shave(tool, wear);
                return 0;
            }
            float kg = Math.Min(target.Dry, CutRate * d * force * minutes);
            CutSound(target, force);
            Shave(target, kg);
            return kg;
        }

        // 从 t 的干料里按比例削掉 kg，成为同处的一份散料（成块程度 0）
        void Shave(Thing t, float kg)
        {
            float dry = t.Dry; if (kg <= 0 || dry <= 0) return;
            Fade(t, 2 * kg / dry);
            var chip = t.CopyState(); chip.Block = 0; chip.Burning = false;
            for (int k = 1; k < Comps.N; k++) { float d = t.C[k] * kg / dry; t.C[k] -= d; chip.C[k] += d; }
            for (int e = 0; e < 5; e++) { float q = t.Qi[e] * kg / dry; t.Qi[e] -= q; chip.Qi[e] += q; }
            Add(chip);
        }

        public static bool Breaks(Thing t, float force) => force > t.Strength * Math.Max(1e-3f, t.Dry);
        public static float Capacity(params float[] strengths) => CarryPerStrength * strengths.Sum();
        public static float SpeedFactor(float load, float cap)
        {
            if (load <= 0.5f * cap) return 1;
            if (load > cap) return 0;
            return 1 - 0.7f * (load - 0.5f * cap) / (0.5f * cap);
        }
    }
}
