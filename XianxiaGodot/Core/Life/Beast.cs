// 大而少的动物（鹿、狼、熊、妖兽）：每只是一个 Body，复用身体物理（代谢、衰老、窍穴被动吸气、灵气散回）；物种参数定体量、寿命、食谱、繁殖。
//   本块只给物理函数：Spawn、Forage（饱和捕食吃某物种）、Month（代谢、长身体、死了变尸体）、Breed。往哪走、吃什么由调用方（阶段 3 意志层；现在是测试）定。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Life
{
    using Body = Xianxia.Body.Body;   // 命名空间 Xianxia.Body 与类同名

    public static class Beast
    {
        static readonly int[] NoXue = Make(-1);
        static int[] Make(int v) { var a = new int[Body.Xue]; Array.Fill(a, v); return a; }

        public static float MassAt(Species sp, float age) => sp.Adult * Math.Min(1, 0.05f + 0.95f * age / sp.MatureYr);
        public static float NeedOf(Species sp, Body b, float T) => sp.MaintK * MathF.Pow(b.Mass, 0.75f) * Biota.ColdF(sp, T, 0);

        static Body New(Biota L, int s, float x, float y, float age, Func<double> rng, float mass, int[] elem, float[] cap0)
        {
            var sp = Species.All[s];
            var b = BodyRules.Born(L.Beasts, x, y, age, L.F.Tick, rng, elem ?? NoXue, cap0 ?? new float[Body.Xue]);
            b.Species = s; b.EyeK = sp.EyeK; b.EarK = sp.EarK; b.NoseK = sp.NoseK; b.Life = sp.LifeYr * (0.8f + 0.4f * (float)rng()); b.Mass = mass; b.GutK = sp.IntakeK;
            b.NeedOverride = NeedOf(sp, b, Climate.MeanTemp);
            b.Reserve = BodyRules.ReserveMonths * BodyRules.Need(b);
            return b;
        }
        // 放一只进世界（开局、测试）：记 Added。elem 有亲近窍穴 = 妖兽
        public static Body Spawn(Biota L, int s, float x, float y, float age, Func<double> rng, int[] elem = null, float[] cap0 = null)
        {
            var sp = Species.All[s]; float m = MassAt(sp, age);
            L.Added += m * sp.DryFrac;
            return New(L, s, x, y, age, rng, m, elem, cap0);
        }

        // 在够得着的范围里吃 prey：想吃 = Attack × 体重 × D /（1 + Handle × D），D = 范围里能吃的量；各格按量分摊。返回能量
        public static float Forage(Body b, Biota L, int prey)
        {
            if (!b.Alive || b.Species < 0) return 0;
            var sp = Species.All[b.Species]; int cx = (int)b.X, cy = (int)b.Y, r = sp.Range;
            var cells = new List<(int i, float a)>(); float D = 0;
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (!WorldField.InMap(x, y)) continue;
                    int i = WorldField.Idx(x, y); float a = L.Avail(prey, i);
                    if (a > 0) { cells.Add((i, a)); D += a; }
                }
            if (D <= 0) return 0;
            float want = Math.Min(sp.Attack * b.Mass * D / (1 + sp.Handle * D), BodyRules.GutRoom(b)), E = 0;   // 胃满即止，剩下的留在格里
            var q = new float[5];
            foreach (var (i, a) in cells) { float a0 = L.Avail(prey, i); E += L.Consume(prey, i, want * a / D, sp, q); b.Gulped += a0 - L.Avail(prey, i); }
            L.Respired += E; b.Eaten += E;
            BodyRules.Ingest(b, L.F, q);             // 凡兽存不住，散回所在格
            return E;
        }

        // 一个月：维持需要随体重、冷热；吃够有余又没长成，余下的一半长成身体（这部分不呼出：从呼出账扣回，养分从所在格扣回）；
        //   然后走身体物理（被动吸气、衰老、代谢、饿死）；死了变尸体
        public static void Month(Body b, Biota L)
        {
            if (!b.Alive || b.Species < 0) return;
            var sp = Species.All[b.Species]; var w = L.F; int c = b.Cell;
            float T = w.Climate.Temp(c, w.Month, w.Anomaly != null ? w.Anomaly[c] : 0);
            b.NeedOverride = NeedOf(sp, b, T);
            float surplus = b.Eaten - BodyRules.Need(b) - b.Deficit, target = MassAt(sp, b.Age);
            if (surplus > 0 && b.Mass < target)
            {
                float g = Math.Min(Math.Min(surplus * Biota.GrowEff, (target - b.Mass) * sp.DryFrac), L.Nut[c] / Biota.NutK);
                b.Mass += g / sp.DryFrac; b.Eaten -= g; L.Respired -= g; L.Nut[c] -= Biota.NutK * g;
            }
            BodyRules.Month(b, w, L.Beasts, () => 0.5);
            if (!b.Alive) Corpse(b, L);
        }

        // 死了：身体变成一样东西（尸体），放在所在处；身上的水从海里来（身体的水不单独记账）
        public static Thing Corpse(Body b, Biota L)
        {
            if (b.Mass <= 0 || b.Species < 0 || L.F.Matter == null) return null;
            var sp = Species.All[b.Species]; float dry = b.Mass * sp.DryFrac, water = b.Mass - dry;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            var t = L.F.Matter.Make(fx, fy, (Comp.Fiber, dry * sp.Fiber), (Comp.Sugar, dry * sp.Sugar), (Comp.Fat, dry * sp.Fat), (Comp.Water, water));
            L.F.Water.Sea -= water / 1000; b.Mass = 0;
            return t;
        }

        // 繁殖：成年母兽在繁殖月、吃饱（不亏空、储备满）时生 Litter 只；幼崽的体重从母亲身上来，性状照抄（窍穴走身体遗传）
        public static List<Body> Breed(Body mother, Biota L, Func<double> rng)
        {
            var got = new List<Body>();
            if (!mother.Alive || !mother.Female || mother.Species < 0) return got;
            var sp = Species.All[mother.Species];
            if (mother.Age < sp.MatureYr || L.F.Month != sp.SeasonFrom || mother.Deficit > 0 || mother.Reserve < 0.9f * BodyRules.ReserveMonths * BodyRules.Need(mother)) return got;
            float pup = MassAt(sp, 0);
            if (mother.Mass < 2 * sp.Litter * pup) return got;
            for (int k = 0; k < sp.Litter; k++)
            {
                mother.Mass -= pup;
                var c = New(L, mother.Species, mother.X, mother.Y, 0, rng, pup, mother.XueElem, mother.XueCap0);
                c.MotherId = mother.Id; got.Add(c);
            }
            return got;
        }
    }
}
