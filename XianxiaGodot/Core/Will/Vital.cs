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
        public float R, N, H, F, A, L;            // 储备 kg（亏空记成负：饿瘦了的离饿死更近）、月需 kg、伤、力 N、岁、寿元
        public float Ext;                         // 预测到的外来伤害（每预测期）
        public float Pr, Pn, Wl, Tc, Bl, Bd;      // 蛋白储备−亏 kg、蛋白月需 kg、缺水/体重、体温、失血比、出血率（血量/s）
        public float Drop, Sh, Sl;                // 此处稳态体温比当下低多少 °C（本体感的冷暖往下推）、为撑体温发抖每月多耗的 kg（已并进 N）、困（欠睡份数）
        public const float Hp = 0.2f;            // 缺蛋白：储备吃完后每月（营养不良致死率量级）
        public const float Hnow = 30;             // 当下危象到致死边缘：每月（几天内）
        public const float Hs = 0.5f, Hh = 0.3f, Ha = 5e-4f;
        public float Cd, Hd, Pb;                  // 物种的冷、热致死核心温 °C；蛋白折能上限（份额）——读物种数据
        public static float NeedOf(B b) => BodyRules.Need(b);
        public static Vital Kind(Vital v, Xianxia.Life.Species sp) { v.Cd = sp.ColdDeath; v.Hd = sp.HeatDeath; v.Pb = sp.ProtBurnMax; return v; }
        public static Vital Of(B b)
        {
            float h = 0; foreach (var x in b.XueHurt) h += x;
            float bv = Math.Max(1e-3f, BodyRules.BloodVol(b));
            var v = new Vital { R = b.Reserve - b.Deficit, N = NeedOf(b), H = h / BodyRules.HurtK + BodyRules.BodyHurt(b), F = Stamina.Fmax(b), A = b.Age, L = b.Life,
                Pr = b.ProtRes - b.ProtDef, Pn = BodyRules.ProtNeed(b), Wl = b.WaterLack / Math.Max(1, b.Mass), Tc = b.Tc, Bl = b.Bled / bv, Bd = b.Bleed / bv, Sl = b.Sleepy };
            return Warmth(Kind(v, Xianxia.Life.Species.Of(b)), b, b.Env);
        }
        // 冷暖：在环境 e 里待下去，稳态体温与发抖多耗（发抖的能直接从储备走，见 Physio）
        public static Vital Warmth(Vital v, B b, Env e)
        {
            v.N -= v.Sh; var (tq, sh) = BodyRules.Steady(b, e);
            v.Drop = Math.Max(0, b.Tc - tq); v.Sh = (float)(sh * Clock.Month / Stamina.JPerKg); v.N += v.Sh;
            return v;
        }
        // 饿：储备吃完后每月 Hs
        public static float Starve(Vital v, float m) => v.N <= 0 ? 0 : Hs * Math.Max(0, m - v.R / v.N);
        // 缺蛋白：同饿，按「不再吃」外推
        public static float ProtLack(Vital v, float m) => v.Pn <= 0 ? 0 : Hp * Math.Max(0, m - v.Pr / v.Pn);
        // 当下的危象（不外推：喝水、取暖、睡的打算另列）：渴、冷、热、失血、欠睡，每月率
        public static float Now(Vital v) => NowAt(v, v.Tc);
        static float NowAt(Vital v, float Tc)
        {
            float thirst = Math.Max(0, (v.Wl - BodyRules.LackWeak) / (BodyRules.LackDie - BodyRules.LackWeak));
            // 冷、热：从失温起点（人 35.5 = 致死 28 + 7.5）、中暑起点（人 39 = 致死 42 − 3）到致死线；起点按物种致死温同距平移
            float cold = Tc <= 0 && v.Cd > 0 ? 0 : Math.Max(0, (v.Cd + 7.5f - Tc) / 7.5f);
            float heat = Math.Max(0, (Tc - (v.Hd - 3)) / 3);
            float bleed = (v.Bl + v.Bd * BodyRules.ClotTau) / BodyRules.BleedDie;
            float sleep = Math.Max(0, (v.Sl - 1) / (Stamina.SleepDie - 1));   // 欠睡：同渴的式——过了一整天没睡（衰弱线）起，到不睡致死线
            return Hnow * (thirst + cold + heat + bleed * bleed + sleep);
        }
        // 预测期 m 月内的累计风险率
        public static float Haz(Vital v, float m)
        {
            float age = v.L > 0 && v.A >= v.L ? 10 : Ha * MathF.Exp((v.A - 30) / 10) * m;
            // 体温几小时就走到稳态（时间常数 C/G 约 6 h），预测期里按稳态与当下取冷者
            return Starve(v, m) + ProtLack(v, m) + Hh * v.H * m + age + v.Ext + NowAt(v, v.Tc > 0 ? v.Tc - v.Drop : v.Tc) * m;
        }
        public static float Risk(Vital v, float m) => 1 - MathF.Exp(-Haz(v, m));
        public static float Relate(int gens) => gens == 1 ? 0.5f : gens == 2 ? 0.25f : 0;
    }
}
