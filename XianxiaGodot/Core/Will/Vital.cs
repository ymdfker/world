// 本体感量与死亡风险：只读身体已有量（储备、月需、蛋白、伤、力、年纪、寿元、缺水、体温、失血）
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
        public float Pr, Pn, Wl, Tc, Bl, Bd;      // 蛋白储备−亏 kg、蛋白月需 kg、缺水/体重、体温、失血比、出血率（血量/s）
        public const float Hp = 0.2f;            // 缺蛋白：储备吃完后每月（营养不良致死率量级）
        public const float Hnow = 30;             // 当下危象到致死边缘：每月（几天内）
        public const float Hs = 0.5f, Hh = 0.3f, Ha = 5e-4f;
        public static float NeedOf(B b)
        {
            if (b.Species < 0 || b.NeedOverride >= 0) return BodyRules.Need(b);
            return Xianxia.Life.Beast.NeedOf(Xianxia.Life.Species.All[b.Species], b, 20);
        }
        public static Vital Of(B b)
        {
            float h = 0; foreach (var x in b.XueHurt) h += x;
            float bv = Math.Max(1e-3f, BodyRules.BloodVol(b));
            return new Vital { R = b.Reserve, N = NeedOf(b), H = h / BodyRules.HurtK + BodyRules.BodyHurt(b), F = Stamina.Fmax(b), A = b.Age, L = b.Life,
                Pr = b.ProtRes - b.ProtDef, Pn = BodyRules.ProtNeed(b), Wl = b.WaterLack / Math.Max(1, b.Mass), Tc = b.Tc, Bl = b.Bled / bv, Bd = b.Bleed / bv };
        }
        // 饿：储备吃完后每月 Hs
        public static float Starve(Vital v, float m) => v.N <= 0 ? 0 : Hs * Math.Max(0, m - v.R / v.N);
        // 缺蛋白：同饿，按「不再吃」外推
        public static float ProtLack(Vital v, float m) => v.Pn <= 0 ? 0 : Hp * Math.Max(0, m - v.Pr / v.Pn);
        // 当下的危象（不外推：喝水、取暖的打算在第 3 组）：渴、冷、热、失血，每月率
        public static float Now(Vital v)
        {
            float thirst = Math.Max(0, (v.Wl - BodyRules.LackWeak) / (BodyRules.LackDie - BodyRules.LackWeak));
            float cold = v.Tc <= 0 ? 0 : Math.Max(0, (35.5f - v.Tc) / (35.5f - BodyRules.ColdDeath));
            float heat = Math.Max(0, (v.Tc - 39) / (BodyRules.HeatDeath - 39));
            float bleed = (v.Bl + v.Bd * BodyRules.ClotTau) / BodyRules.BleedDie;
            return Hnow * (thirst + cold + heat + bleed * bleed);
        }
        // 预测期 m 月内的累计风险率
        public static float Haz(Vital v, float m)
        {
            float age = v.L > 0 && v.A >= v.L ? 10 : Ha * MathF.Exp((v.A - 30) / 10) * m;
            return Starve(v, m) + ProtLack(v, m) + Hh * v.H * m + age + v.Ext + Now(v) * m;
        }
        public static float Risk(Vital v, float m) => 1 - MathF.Exp(-Haz(v, m));
        public static float Relate(int gens) => gens == 1 ? 0.5f : gens == 2 ? 0.25f : 0;
    }
}
