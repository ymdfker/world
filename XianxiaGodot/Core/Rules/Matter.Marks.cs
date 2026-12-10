// 痕迹（阶段 1b-2b-2）：力作用在东西表面留下的记号。世界只记「哪样东西上有什么、多深」，内容是什么意思由看的人认（阶段 2/3）。
//   刻：工具比表面硬才刻得上，深浅 ∝ 硬度差 × 用力 × 时间；削下的料照切削规则成碎屑。
//   写：一份「墨」留在能吸的表面上（成分 Absorb > 0）；墨的质量并进被写的东西。
//   消退：东西被削、烂、烧掉干料的比例 p，痕迹减 2p；写的痕迹淋雨每月再减 0.3。到 0 删除。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed class Mark { public object Content; public float Depth; public bool Written; }

    public sealed partial class Matter
    {
        public const float CarveRate = 0.002f;     // 深浅 / (硬度差 · 用力 · 分钟)
        public const float RainFade = 0.3f;

        // 刻：返回这条刻痕（继续刻同一条传 into）；刻不上返回 null
        public Mark Carve(Thing tool, Thing target, object content, float force, float minutes, Mark into = null)
        {
            float d = tool.Hardness - target.Hardness;
            if (d <= 0) { Cut(tool, target, force, minutes); return null; }   // 工具更软：只是磨了工具
            Cut(tool, target, force * 0.1f, minutes);                           // 刻痕也削下一点料
            var mk = into ?? new Mark { Content = content };
            mk.Depth = Math.Min(1, mk.Depth + CarveRate * d * force * minutes);
            target.Marks ??= new List<Mark>(); if (!target.Marks.Contains(mk)) target.Marks.Add(mk);
            return mk;
        }

        // 写：从 ink 里取 kg 的墨写到 target 上；表面吸不住返回 null
        public Mark Write(Thing ink, Thing target, object content, float kg)
        {
            float dry = target.Dry; if (dry <= 0 || ink.Dry < kg) return null;
            float absorb = 0; for (int k = 1; k < Comps.N; k++) absorb += target.C[k] * Comps.Absorb[k];
            if (absorb / dry < 0.05f) return null;
            float idry = ink.Dry;
            for (int k = 1; k < Comps.N; k++) { float v = ink.C[k] * kg / idry; ink.C[k] -= v; target.C[k] += v; }
            for (int e = 0; e < 5; e++) { float q = ink.Qi[e] * (kg / idry); ink.Qi[e] -= q; target.Qi[e] += q; }
            var mk = new Mark { Content = content, Depth = 1, Written = true };
            target.Marks ??= new List<Mark>(); target.Marks.Add(mk);
            return mk;
        }

        // 东西失去干料比例 p（削、烂、烧）：痕迹变浅
        public static void Fade(Thing t, float p, bool writtenOnly = false)
        {
            if (t.Marks == null || p <= 0) return;
            for (int i = t.Marks.Count - 1; i >= 0; i--)
            {
                var mk = t.Marks[i]; if (writtenOnly && !mk.Written) continue;
                mk.Depth -= p; if (mk.Depth <= 1e-4f) t.Marks.RemoveAt(i);
            }
        }
    }
}
