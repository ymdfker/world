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
        public const float PcapPerKg = 100f / 60;     // 能持续的机械功率 W / kg 体重
        public const float Tf = 1800, Tr = 1800;      // 疲劳涨、落的时间常数（秒）；相等使 P = Pcap 恰是撑得住的上限
        public const float Wake = 16 * 3600, Rest = 8 * 3600;   // 醒多久困满；睡多久困消（困以「醒 16 小时」为一份累积，可欠很多份；感官、准头按至多一份打折）
        public const float SleepDie = 21 * 24 * 3600f / Wake;   // 一直不睡到死：大鼠全剥夺睡眠 11–32 天死，取 3 周（Rechtschaffen & Bergmann 1995）
        public const float F0 = 600;                  // 60 kg 成人最大肌力 N
        public const float Stuck = 0.98f, Rested = 0.5f;   // 疲劳到此动不了；歇到此再干
        public const float VIso = 0.1f;               // 使劲不动（等长）时代谢折成的速度 m/s
        public const float IsoK = 2;                  // 满力撑住时累的速度 = 持续功率的几倍
        public const float GripK = 1.2f;              // 握力 / 肌力：握住只需抗住，比拉动多撑两成

        public static float Pcap(B b) => PcapPerKg * b.Mass;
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

        // 以功率 P（W，累的驱动）干 dt 秒：F' = P/(Pcap·Tf) − F/Tr ⇒ F(t) = F∞ + (F0 − F∞)e^{−t/Tr}
        public static void Work(B b, float P, double dt)
        {
            double fInf = FInf(b, P);
            b.Fatigue = (float)Math.Clamp(fInf + (b.Fatigue - fInf) * Math.Exp(-dt / Tr), 0, 1);
            Awake(b, dt);
            BodyRules.Physio(b, P, dt);   // 体温、失水、出血随时间走
        }
        public static void Idle(B b, double dt) => Work(b, 0, dt);
        static double FInf(B b, float P) => P / (Pcap(b) * Tf) * Tr;
        static void Awake(B b, double dt)
        {
            if (b.Asleep) b.Sleepy = (float)Math.Max(0, b.Sleepy - dt / Rest);
            else { b.Sleepy = (float)(b.Sleepy + dt / Wake); if (b.Sleepy >= SleepDie && b.Alive) b.Doom ??= "sleep"; }
        }
        // 疲劳到 F 之前还能以功率 P 干多久（秒；∞ 表示干不垮）
        public static double Until(B b, float P, float F)
        {
            if (b.Fatigue >= F) return 0;
            double fInf = FInf(b, P); if (fInf <= F) return double.PositiveInfinity;
            return -Tr * Math.Log((fInf - F) / (fInf - b.Fatigue));
        }
        // 从疲劳 F 歇回 Rested 要多久
        public static double RestFor(float F) => F <= Rested ? 0 : Tr * Math.Log(F / Rested);
    }
}
