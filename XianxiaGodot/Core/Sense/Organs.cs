// 感知（阶段 2a）之感官：眼、耳、鼻、神识各有灵敏度。人是基准；动物按物种倍数；修士五感随肉身开发（ρ）变强；睡着时感官几乎关闭。
//   清晰度 = 收到的信号 / 刚好能察觉的量。清晰度定辨认层次：≥ 1 有东西，≥ 3 认出是哪类（一个人），≥ 10 认出是谁。
using System;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Sense
{
    using Body = Xianxia.Body.Body;
    public enum Grade : byte { None, Something, Kind, Who }

    public static class Organs
    {
        // ---------- 物理参数（起调） ----------
        public const float Acuity = 200;      // 眼：满光下看 1 m 大的东西，200 m 处刚好察觉（1.7 m 的人 34 m 认得出是谁）
        public const float EarFloor = 20;     // 耳：野外底噪下刚能听见的声级 dB
        public const float SleepEar = 30;     // 睡着耳朵再钝这么多 dB
        public const float SleepNose = 0.1f;  // 睡着鼻子的倍数
        public const float NoseFloor = 1.8e-10f;  // 鼻：刚能闻到的气味浓度（kg/m³）
        public const float QiFloor = 0.01f;   // 神识：刚能察觉的灵气扰动（量 × 神识 / 100 ÷ 距离衰减）
        public const float KindAt = 3, WhoAt = 10;
        public const float SelfClarity = 100; // 本体感：自己身体的状态与变化，清清楚楚（不论睁眼闭眼、睡着醒着）
        public const float PainFloor = 1;     // 痛：经脉伤势之和到此即痛得察觉；睡着时痛到此就醒（与听到声音惊醒同一反射）

        public static Grade GradeOf(float c) => c >= WhoAt ? Grade.Who : c >= KindAt ? Grade.Kind : c >= 1 ? Grade.Something : Grade.None;

        // 修士五感随肉身灵气浓度变强（对数，与吸力同形）
        public static float Gain(Body b) => (1 + 0.5f * MathF.Log2(1 + b.Rho / BodyRules.Rho1)) * (1 - 0.5f * Math.Min(1, b.Sleepy));   // 困则迟钝
        public static float Eye(Body b) => b.Asleep ? 0 : Acuity * b.EyeK * Gain(b);
        public static float Ear(Body b) => EarFloor - 20 * MathF.Log10(Math.Max(1e-3f, b.EarK * Gain(b))) + (b.Asleep ? SleepEar : 0);
        public static float Nose(Body b) => b.NoseK * Gain(b) * (b.Asleep ? SleepNose : 1);
        public static float Shen(Body b) => b.Shenshi * (b.Asleep ? 0.1f : 1);

        // 身体看上去多大（米）：按体重的立方根，60 kg 的人 1.7 m
        public static float Size(Body b) => 1.7f * MathF.Pow(Math.Max(0.01f, b.Mass) / QiRules.BodyMass, 1 / 3f);
        public static float EyeHeight(Body b) => 0.9f * Size(b);
    }
}
