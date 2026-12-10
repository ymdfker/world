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
            for (int e = 0; e < 5; e++) { float q = t.Qi[e] * (kg / dry); t.Qi[e] -= q; chip.Qi[e] += q; }
            Add(chip);
        }

        // 按 kg 削：硬度规则同 Cut——工具更软则磨工具（磨掉一成），返回削下对象的 kg
        public float CutKg(Thing tool, Thing target, float kg)
        {
            if (kg <= 0) return 0;
            if (tool.Hardness <= target.Hardness) { if (All.Contains(tool)) Shave(tool, Math.Min(tool.Dry, 0.1f * kg)); return 0; }
            kg = Math.Min(target.Dry, kg);
            Shave(target, kg);
            return kg;
        }

        public const float NotchFrac = 0.3f;         // 缺口削去这么多干料就断
        // 断成两段：按质量对半分（成分、灵气都分，状态照抄），守恒；返回新的一段
        public Thing Split(Thing t)
        {
            var h = t.CopyState(); h.Burning = t.Burning;
            for (int k = 0; k < Comps.N; k++) { h.C[k] = t.C[k] / 2; t.C[k] -= h.C[k]; }
            for (int e = 0; e < 5; e++) { h.Qi[e] = t.Qi[e] / 2; t.Qi[e] -= h.Qi[e]; }
            t.Notch = 0; t.Dry0 = 0;
            return Add(h);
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
