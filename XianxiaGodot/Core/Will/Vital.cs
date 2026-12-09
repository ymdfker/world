// 本体感量与死亡风险：只读身体已有量（储备、月需、伤、力、年纪、寿元）。渴、冷待身体有量再接
//   打分用累计风险率（死亡当量，线性可加）；Risk = 1 − e^(−风险率) 只用来判紧急
using System;
using Xianxia.Act;
using Xianxia.Body;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public struct Vital
    {
        public float R, N, H, F, A, L;            // 储备 kg、月需 kg、伤、力 N、岁、寿元
        public float Ext;                         // 预测到的外来伤害（每预测期）
        public const float Hs = 0.5f, Hh = 0.3f, Ha = 5e-4f;
        public static float NeedOf(B b)
        {
            if (b.Species < 0 || b.NeedOverride >= 0) return BodyRules.Need(b);
            return Xianxia.Life.Beast.NeedOf(Xianxia.Life.Species.All[b.Species], b, 20);
        }
        public static Vital Of(B b)
        {
            float h = 0; foreach (var x in b.XueHurt) h += x;
            return new Vital { R = b.Reserve, N = NeedOf(b), H = h / BodyRules.HurtK, F = Stamina.Fmax(b), A = b.Age, L = b.Life };
        }
        // 饿：储备吃完后每月 Hs
        public static float Starve(Vital v, float m) => v.N <= 0 ? 0 : Hs * Math.Max(0, m - v.R / v.N);
        // 预测期 m 月内的累计风险率
        public static float Haz(Vital v, float m)
        {
            float age = v.L > 0 && v.A >= v.L ? 10 : Ha * MathF.Exp((v.A - 30) / 10) * m;
            return Starve(v, m) + Hh * v.H * m + age + v.Ext;
        }
        public static float Risk(Vital v, float m) => 1 - MathF.Exp(-Haz(v, m));
        public static float Relate(int gens) => gens == 1 ? 0.5f : gens == 2 ? 0.25f : 0;
    }
}
