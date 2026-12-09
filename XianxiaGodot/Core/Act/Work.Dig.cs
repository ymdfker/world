// 用力之挖：每秒出土 m³ = DigK·P·准头·Soft(含水) / 硬度；Soft 在含水 0.25 处最好挖、干硬泥泞都慢（连续）。产出走 Matter.Dig。
using System;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        // DigK：每焦出土 m³（折硬度、准头、湿度前）。按实测定：生手（准头 0.5）300 N 挖最好挖的湿土（硬度 1.75、Soft 2），
        //   P = 300·0.3 = 90 W → 4e-6·90·0.5·2/1.75 ≈ 2.1e-4 m³/s ≈ 0.74 m³/h；熟手约 1.1 m³/h，干土约一半。人力带工具 0.5–1 m³/h。
        //   折出挖土比功约 0.12–0.25 MJ/m³（单位体积要做的机械功）。DigV：挖时用力的速度 m/s
        public const float DigK = 4e-6f, DigV = 0.3f;
        public static float Soft(float m) => Math.Max(0.2f, 1 + 8 * m - 16 * m * m);
        public static float DigRate(B b, float hard, float moist, float P, float skill = 0) => DigK * P * Stamina.Aim(b, skill) * Soft(moist) / Math.Max(0.1f, hard);

        // 以 n 牛挖 (fx, fy) sec 秒：返回挖出的 m³
        public static float Dig(B b, Thing tool, int fx, int fy, float n, double sec, WorldField w, Clock c, int loud = 1)
        {
            double now = c?.Now ?? 0;
            var (mat, moist) = w.Shape.Top(fx, fy);
            var soil = Matter.FromMat(mat, 1);   // 这种料 1 m³，只读硬度、主成分
            float hard = soil.Hardness, P = Math.Min(n, Stamina.Fmax(b)) * DigV;
            float vol = DigRate(b, hard, moist, P, Skill.Of(b, tool, Mode.Press, soil, now)) * (float)sec;
            Stamina.Spend(b, P * sec * Skill.Save(b, tool, Mode.Press, soil, now), c);
            Skill.Use(b, tool, Mode.Press, soil, 1, now);
            Emit(b, w, Push.Press(n, (float)sec), loud, 40);
            if (vol > 0) w.Matter.Dig(fx, fy, vol);
            return vol;
        }
    }
}
