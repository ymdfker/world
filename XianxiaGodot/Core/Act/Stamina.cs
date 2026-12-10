// 体力：能量（做功从储备扣，与代谢同账）、疲劳（用力涨、歇着回落）、困倦（醒着涨、只有睡消）。
//   三样都是一阶过程，给定时长有解析解：细算、粗算用同一公式。修士以灵气顶疲劳留给修仙层。
using System;
using Xianxia.Body;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static class Stamina
    {
        public const float Eta = 0.25f;               // 肌肉效率：机械功 / 代谢能
        public const float JPerKg = 16e6f;            // 可消化物每 kg 的能（同 Comps.HeatMJ[Sugar]）
        // 能持续（数小时）的机械功率：最大摄氧量 × 能持续的份额 × 每 mL O₂ 的能 × 肌肉效率。
        //   最大摄氧量按体重异速：VO₂max = 1.92·M^0.809 mL O₂/s（Taylor 1981，22 种野生、家养哺乳，含人）→ 60 kg ≈ 53 mL/kg/min（与健康青年男子 45–55 相符，ACSM）；
        //   数小时能撑的份额 ≈ 70 %（超马 Davies & Thompson 1979：长距离 ~67–75 %）；1 mL O₂ ≈ 20.1 J（RQ 0.9）。
        //   → 60 kg 人 ≈ 185 W 机械（≈740 W 代谢），按跑 4.2 J/kg/m 代谢能持续 ≈2.9 m/s（马拉松业余 3 m/s、耐力追猎 Liebenberg 2006）。
        //   原 100 W/60 kg 机械只合 ~27 % VO₂max（≈ 快走），把持续跑压到 1.6 m/s
        public const float VO2A = 1.92f, VO2B = 0.809f, SustainFrac = 0.7f, JPerMlO2 = 20.1f;
        public const float Wake = 16 * 3600, Rest = 8 * 3600;   // 醒多久困满；睡多久困消（困以「醒 16 小时」为一份累积，可欠很多份；感官、准头按至多一份打折）
        public const float SleepDie = 21 * 24 * 3600f / Wake;   // 一直不睡到死：大鼠全剥夺睡眠 11–32 天死，取 3 周（Rechtschaffen & Bergmann 1995）
        public const float F0 = 600;                  // 60 kg 成人最大肌力 N
        public const float Stuck = 0.98f, Rested = 0.5f;   // 疲劳到此动不了；歇到此再干
        public const float VIso = 0.1f;               // 使劲不动（等长）时代谢折成的速度 m/s
        public const float IsoK = 2;                  // 满力撑住时累的速度 = 持续功率的几倍
        public const float GripK = 1.2f;              // 握力 / 肌力：握住只需抗住，比拉动多撑两成

        public static float Pcap(B b) => PcapOf(b.Mass);
        public static float PcapOf(float mass) => mass <= 0 ? 0 : Eta * SustainFrac * JPerMlO2 * VO2A * MathF.Pow(mass, VO2B);
        public static float Hurt(B b) { float s = 0; foreach (var h in b.XueHurt) s += h; return 1 / (1 + s / BodyRules.HurtK + BodyRules.BodyHurt(b)); }
        public static float Fmax(B b) => F0 * MathF.Pow(b.Mass / 60, 2f / 3) * BodyRules.Weak(b) * (1 - b.Fatigue) * Hurt(b) * (1 - 0.3f * b.Stunt);
        public static float Grip(B b, float skill) => GripK * Fmax(b) * (0.7f + 0.3f * skill);
        // 准头：力用到点上的比例
        public static float Aim(B b, float skill) => (0.5f + 0.5f * skill) * (1 - 0.6f * Math.Min(1, b.Sleepy));
        // 使劲 n 牛却不动：按占当下肌力的份额累（越累同样的力越吃力）
        public static float IsoPower(B b, float n) { float f = Fmax(b); return f <= 0 ? IsoK * Pcap(b) : IsoK * Pcap(b) * Math.Min(1, n / f); }

        // 机械功 J 记账：代谢能 J/η，从储备那本账走（Worked，月末 Metabolize 并入需要）；非机械部分是体热
        public static void Spend(B b, double joules, Clock c = null)
        {
            b.Worked += (float)(joules / Eta / JPerKg);
            if (c != null) { c.WorkDone += joules; c.BodyHeat += joules * (1 / Eta - 1); }
        }

        // 累 = 无氧储备 W′ 用掉的比例（临界功率模型，Monod & Scherrer 1965；W′bal，Skiba 2012）：
        //   P > Pcap：W′ 按 (P − Pcap) 线性耗；P < Pcap：按 τ = 546·e^{−0.01·(Pcap − P)} + 316 s 指数回（Skiba 2012）。
        //   W′ ≈ 250 J/kg（骑车 W′ 15–20 kJ / 70 kg；跑步 D′ ≈ 200 m × 4.2 J/kg/m × η ≈ 210 J/kg，Jones 2010）；兽无数据，同人（见边界）。
        //   原式两时间常数 30 分钟 → 冲刺 8 m/s 能撑 6 km；现 ≈ 50 s、400 m（400 m 跑即极限）
        public const float WPrimePerKg = 250, TauA = 546, TauB = 316, TauK = 0.01f;
        public static float WPrime(B b) => WPrimePerKg * Math.Max(1, b.Mass);
        static double Tau(B b, float P) => TauA * Math.Exp(-TauK * Math.Max(0, Pcap(b) - P)) + TauB;
        public static void Work(B b, float P, double dt)
        {
            float cp = Pcap(b);
            if (P > cp) b.Fatigue = (float)Math.Min(1, b.Fatigue + (P - cp) * dt / WPrime(b));
            else b.Fatigue = (float)(b.Fatigue * Math.Exp(-dt / Tau(b, P)));
            Awake(b, dt);
            BodyRules.Physio(b, P, dt);   // 体温、失水、出血随时间走
        }
        public static void Idle(B b, double dt) => Work(b, 0, dt);
        static void Awake(B b, double dt)
        {
            if (b.Asleep) b.Sleepy = (float)Math.Max(0, b.Sleepy - dt / Rest);
            else { b.Sleepy = (float)(b.Sleepy + dt / Wake); if (b.Sleepy >= SleepDie && b.Alive) b.Doom ??= "sleep"; }
        }
        // 疲劳到 F 之前还能以功率 P 干多久（秒；∞ 表示干不垮）
        public static double Until(B b, float P, float F)
        {
            if (b.Fatigue >= F) return 0;
            float cp = Pcap(b); if (P <= cp) return double.PositiveInfinity;
            return (F - b.Fatigue) * WPrime(b) / (P - cp);
        }
        // 从疲劳 F 歇回 Rested 要多久（歇着 P = 0）
        public static double RestFor(B b, float F) => F <= Rested ? 0 : Tau(b, 0) * Math.Log(F / Rested);
    }
}
