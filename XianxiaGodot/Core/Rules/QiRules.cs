// 灵力：基本规则与常数（与网页原型一致，已按 3D 公制换算：人高 1.7 米、60 公斤、重力 9.81）
//   施力：每 1 灵力/秒的流量产生 mg/30 的力（30 灵力/秒刚好托住 60 公斤的人身）；打在哪一点就在哪一点产生力与力矩
//   消耗：每秒 流量 × 0.02 × (1 + 作用点顺着力方向的速度 / 7.5 米每秒)
//   神识：同时施力的总流量有上限；超载则出力按比例打折、方向抖动
//   维持凝形：每点灵力占 0.3 神识负荷；受控时每秒逸散 1%，脱离操控每秒逸散 35%
//   收回：受控的凝形、护体里的灵力，没被抵消、没逸散的部分可收回体内
// 纯 C#，不依赖 Unity。
namespace Xianxia.Rules
{
    public static class QiRules
    {
        public const float BodyMass = 60f;
        public const float Gravity = 9.81f;
        public const float ForcePerFlow = BodyMass * Gravity / 30f;   // 牛顿 / (灵力/秒)
        public const float HoldCost = 0.02f;
        public const float RefSpeed = 7.5f;                            // 米/秒
        public const float ConstructHoldLoad = 0.3f;
        public const float ConstructDecayHeld = 0.01f;
        public const float ConstructDecayFree = 0.35f;
        public const float ShenshiDecayRange = 10f;                    // 米：每远 10 米，负荷 +100%、出力打对折
        public const float ShenshiMaxRange = 60f;                      // 米：神识最远可及
        public const float PoolTotal = 1000f;
        public const float Regen = 4f, RegenMeditate = 15f;            // 灵力/秒

        // 施力每秒消耗
        public static float CostRate(float flow, float alongSpeed, float distFactor = 1f)
            => flow * HoldCost * distFactor * (1f + System.Math.Max(0f, alongSpeed) / RefSpeed);

        // 操控外物：距离衰减系数
        public static float DistFactor(float dist) => 1f + dist / ShenshiDecayRange;

        // 神识超载时的出力比例
        public static float Precision(float load, float cap) => load > cap ? cap / load : 1f;

        // 凝形质量（公斤）：与原型同比例（人身 60 ↔ 凝形 1 + 0.4 × 灵力量）
        public static float ConstructMass(float amount) => 1f + amount * 0.4f;
    }
}
