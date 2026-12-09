// 四样天性权重（活命、血脉、寿元、变强）：随身体遗传，受孕时定，一生不变
using System;

namespace Xianxia.Body
{
    public static class Drive
    {
        public const float Sd = 0.1f;                       // 每代乘性随机（对数正态 σ）
        public static readonly float[] Human = { 1, 1, 0.3f, 0.2f }, Beast = { 1, 1, 0, 0 };
        static float Gauss(Func<double> rng) { double u = Math.Max(1e-12, rng()), v = rng(); return (float)(Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v)); }
        // 开天第一代：默认 × 随机
        public static float[] Roll(float[] basis, Func<double> rng) { var d = new float[4]; for (int i = 0; i < 4; i++) d[i] = basis[i] * MathF.Exp(Sd * Gauss(rng)); return d; }
        // 孩子：爹娘平均 × 随机（无父 = 照母）
        public static float[] Mix(float[] mom, float[] dad, Func<double> rng)
        {
            var d = new float[4];
            for (int i = 0; i < 4; i++) d[i] = (dad == null ? mom[i] : (mom[i] + dad[i]) / 2) * MathF.Exp(Sd * Gauss(rng));
            return d;
        }
    }
}
