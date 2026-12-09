// 认知（阶段 2b）之印象：对每个见过的人，统计他造成的别人身体、东西的变化（东西从别人到他、从他到别人、别人身体变坏），
//   按情境粗分（对方是否比他弱、有无旁人）。印象 = 用这些频率预测「他会怎样对我」；亲见权重 1，听说按信度打折。
//   不存「贼」「好人」：只存变化的次数和机会的次数。
using System;
using System.Collections.Generic;

namespace Xianxia.Cognition
{
    public enum Effect : byte { In, Out, Harm }   // 东西从别人到他 / 从他到别人 / 别人身体变坏（在他发出的变化里）

    public sealed class Impression
    {
        public const int Sit = 4;                 // 情境：(有旁人 ? 2 : 0) + (对方比他弱 ? 1 : 0)
        public readonly float[] Chances = new float[Sit];
        public readonly float[][] Did = { new float[Sit], new float[Sit], new float[Sit] };
        public static int SitOf(bool others, bool weaker) => (others ? 2 : 0) + (weaker ? 1 : 0);
    }

    public sealed partial class Mind
    {
        public const float ImpKeep = 0.98f;       // 印象每月淡一点（经历久了权重降）
        public const float PriorN = 2, PriorP = 0.05f;
        readonly Dictionary<int, Impression> _imp = new Dictionary<int, Impression>();
        public Impression Of(int who) => _imp.TryGetValue(who, out var i) ? i : null;
        Impression Imp(int who) { if (!_imp.TryGetValue(who, out var i)) _imp[who] = i = new Impression(); return i; }

        public void Chance(int who, int sit, float w) { if (who != 0 && who != Me) Imp(who).Chances[sit] += w; }
        public void Saw(int who, Effect e, int sit, float w) { if (who != 0 && who != Me) Imp(who).Did[(int)e][sit] += w; }

        // 生来的印象（先验）：当作已见过 n 回机会、其中 p 成做了 e；之后照常被经历改写、淡去
        public void Innate(int who, Effect e, float p, float n)
        //   只记在「我比他弱」的情境（婴孩对大人）
        { var i = Imp(who); foreach (var s in new[] { Impression.SitOf(false, true), Impression.SitOf(true, true) }) { i.Chances[s] += n / 2; i.Did[(int)e][s] += p * n / 2; } }
        public const float InnateHelp = 0.5f, InnateN = 2;   // 婴孩生来：同类大人听见哭，约一半肯给

        // 预测 who 在此情境下对一个人做出 e 的概率（先按情境算，样本少时向总体、再向先验收缩）
        public float Predict(int who, Effect e, bool others, bool meWeaker)
        {
            var i = Of(who); if (i == null) return PriorP;
            int s = Impression.SitOf(others, meWeaker);
            float k = 0, n = 0; for (int j = 0; j < Impression.Sit; j++) { k += i.Did[(int)e][j]; n += i.Chances[j]; }
            float pool = (k + PriorN * PriorP) / (n + PriorN);
            return Math.Clamp((i.Did[(int)e][s] + PriorN * pool) / (i.Chances[s] + PriorN), 0, 1);
        }

        // 听说的「东西从 A 到 B」也算一次（按信度打折）；情境不知，记在「有旁人、不弱」
        void HeardMove(Fact f)
        {
            if (!(f.From is int a) || !(f.Value is int b) || a == 0 || b == 0) return;
            float w = Belief(f); int s = Impression.SitOf(true, false);
            Chance(b, s, w); Saw(b, Effect.In, s, w); Chance(a, s, w); Saw(a, Effect.Out, s, w);
        }

        void FadeImpressions()
        {
            foreach (var i in _imp.Values)
                for (int s = 0; s < Impression.Sit; s++) { i.Chances[s] *= ImpKeep; foreach (var d in i.Did) d[s] *= ImpKeep; }
        }
    }
}
