// 放进世界的身体（开局、测试）：一切物种同一 BodyRules.Born；这里只记「放进来的」干物与水（守恒账），并给动物的天性权重（决策参数，第二步再统一）。
//   统一身体（2026-12-11）后，动物的代谢、长大、生崽、死了变尸体都走 BodyRules（Month、Grow、Gestate、Corpse），与人同式；原按季节自动生崽、自动长大的剧本已删。
using System;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Life
{
    using Body = Xianxia.Body.Body;   // 命名空间 Xianxia.Body 与类同名

    public static class Beast
    {
        static readonly int[] NoXue = Make(-1);
        static int[] Make(int v) { var a = new int[Body.Xue]; Array.Fill(a, v); return a; }

        public static float MassAt(Species sp, float age) => BodyRules.MassAt(sp, age);

        // 放一只进世界（开局、测试）：干物记 Added、身体的水从海里来。elem 有亲近窍穴 = 妖兽
        public static Body Spawn(Biota L, int s, float x, float y, float age, Func<double> rng, int[] elem = null, float[] cap0 = null)
        {
            var b = BodyRules.Born(L.Beasts, x, y, age, L.F.Tick, rng, elem ?? NoXue, cap0 ?? new float[Body.Xue], s);
            b.Drive = Drive.Roll(Drive.Beast, rng);
            Placed(L, b);
            return b;
        }
        // 外面放进来的身体：有机干物记 Added，水从海里出（同尸体、枯枝的水）
        public static void Placed(Biota L, Body b)
        {
            L.Added += BodyRules.OrgDry(b);
            if (L.F.Water != null) L.F.Water.Sea -= BodyRules.BodyWater(b) / 1000;
        }
    }
}
