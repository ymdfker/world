// 物种参数表（阶段 1b-3）：生物规则只有一条（取能量 → 花能量 → 繁殖），物种之间只差这些参数。起调值，调参只改表。
//   身体按「干重」记（纤维 + 糖 + 脂肉 = 1），水按 WaterRatio 随身体走；五行亲近由成分按 Matter.CompAff 算（与东西同一张表）
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public enum Feed : byte { Photo, Plankton, Graze, Hunt }   // Plankton：鱼——水里浮游生物不单列，并进鱼的取能量

    public sealed class Species
    {
        public const int Grass = 0, Grain = 1, Tuber = 2, Shrub = 3, Fruit = 4, Pine = 5, Broad = 6, Fish = 7, Rabbit = 8, Deer = 9, Wolf = 10, Bear = 11;
        public const int Grouped = 9;                   // 前 9 种按格记量；其后是一只一只的 Body

        public int Id; public string Name; public Feed Feed;
        public float Fiber, Sugar, Fat, Protein, WaterRatio, EdProtein;     // 干身体配比；每 kg 干身体带多少 kg 水
        public float DigFiber, DigSugar = 0.8f, DigFat = 0.9f, DigProtein = 0.9f;   // 吃的一方：每 kg 干料的各成分折多少 kg 能量
        // 高度（遮光层次）；叶量系数 LeafK = 叶占整株（含根）干重比 LMF × 比叶面积 SLA（m²/kg）（Poorter 2012 LMF；Wright 2004 SLA）：
        //   草 0.3×20=6、野谷 0.3×25≈8、块根 0.25×20=5（块根占重多）、灌木 0.1×10=1、果树 0.03×13≈0.4、松 0.05×5=0.25、阔叶 0.03×13≈0.4；维持耗能系数
        // MaintK：维持呼吸 = MaintK × 湿重 × 个体重^-0.25 /月。植物 0.06：草约 1.4 %/天（20 °C 时叶、细根维持呼吸 0.01–0.03 g/g/天，Amthor 2000；Ryan 1991），
        //   大树因多是死心材按个体重^-0.25 折到约 0.06 %/天；动物 0.5：Kleiber 基础代谢 70 kcal·W^0.75/天 ≈ 0.5 kg 可消化干物·kg^0.75/月（只算基础，大兽活动另由动作做功记）
        public float Height, LeafK, MaintK, Lmf = 0.3f;   // …；Lmf：叶占整株干重比（被啃掉的叶按它折成少了几成叶）
        public float CrownLAI = 2.5f;                   // 冠内（盖住处）叶面积指数：草地 ≈2.5、灌丛 ≈2.6、温带阔叶林 ≈5、针叶林 ≈5.5、果园 ≈4（Asner 2003 全球 LAI 汇编）
        public float Adult, LifeYr, MatureYr = 1; public bool Annual;
        public float Repro, Disperse; public int SeasonFrom = 1, SeasonTo = 12, Litter = 1;
        public float TOpt, TWidth, WetOpt = 0.5f;
        public float EdibleFrac, EdFiber = 0.2f;        // 植株能被啃的比例（平衡时；草：温带草地根冠比 2–4，地上约 1/4–1/3，取 0.3（Mokany 2006））；种子/果/块根干料里纤维占比（其余是糖）
        public bool Big, Aquatic;
        public float EyeK = 1, EarK = 1, NoseK = 1;    // 2a：感官灵敏度（人 = 1）
        public int[] Eats = Array.Empty<int>(); public float Attack, Handle; public int Range = 5;   // 饱和捕食；大动物够得着的半径（格）
        public float IntakeK = 1;                       // 肠胃：每 kg 活体重每月最多吞多少 kg 干食（胃容量 × 每月排空次数）
        // 跑：冲刺极速 m/s；惊走距离 m（人走近到多远就跑，按格计量的小生物捉时用）
        //   兔 ≈11 m/s（穴兔 40 km/h 上下）、惊走 ≈10 m（Stankowich & Blumstein 2005 汇编，小型哺乳 5–20 m）；
        //   鱼 1 kg 体长约 0.4 m，爆发 ≈10 体长/s ≈ 4 m/s（Videler 1993）、对走近的人惊走 ≈2 m（Gotanda 2009，1–4 m）；
        //   鹿 ≈13 m/s（白尾鹿 48–58 km/h）；狼 ≈15 m/s（Mech 1970，56–64 km/h）；熊 ≈13 m/s（棕熊 48 km/h 上下）
        public float VMax, Fid;
        // 体温（大兽）：毛皮热阻 m²K/W（冬毛、夏毛；毛皮热阻约与毛长成正比、≈0.04 W/mK，Scholander 1950）；蒸发散热上限 kg 水/m²/h（出汗 + 喘）。
        //   鹿：冬毛 ~25 mm、夏毛 ~8 mm；有蹄类出汗 0.1–0.25 kg/m²/h（Robertshaw & Taylor 1969），人可达 ~0.8（1.5 L/h ÷ 1.8 m²）。
        //   狼：冬毛 ~40 mm、夏 ~12 mm；犬科以喘为主，取 0.3（估）。熊：冬 ~60 mm、夏 ~20 mm；几乎不出汗，取 0.1（估）
        public float FurW, FurS, Evap;
        public int Elem; public float Aff;              // 主属性与亲近（静态构造里算）
        public float DryFrac => 1 / (1 + WaterRatio);
        public bool Plant => Feed == Feed.Photo;
        public bool InSeason(int m) => m >= SeasonFrom && m <= SeasonTo;

        // 吃一 kg 干的 prey（seed：吃的是种子/果/块根）折多少 kg 能量
        public float EnergyOf(Species prey, bool seed)
        {
            float fi = seed ? prey.EdFiber : prey.Fiber, su = seed ? 1 - prey.EdFiber : prey.Sugar, fa = seed ? 0 : prey.Fat, pr = seed ? 0 : prey.Protein;
            return fi * DigFiber + su * DigSugar + fa * DigFat + pr * DigProtein;
        }

        public static readonly Species[] All =
        {
            new Species { Name = "草",     Feed = Feed.Photo, Fiber = 0.73f, Sugar = 0.24f, Fat = 0.03f, WaterRatio = 2.3f, Height = 0.5f, LeafK = 6f,   MaintK = 0.06f, Adult = 0.05f, LifeYr = 3,   Repro = 0.1f,  Disperse = 0.3f,  SeasonFrom = 6, SeasonTo = 9,  TOpt = 18, TWidth = 10, WetOpt = 0.4f,  EdibleFrac = 0.3f },
            new Species { Name = "野谷",   Feed = Feed.Photo, Fiber = 0.75f, Sugar = 0.22f, Fat = 0.03f, EdProtein = 0.12f, WaterRatio = 1.5f, Height = 1f,   LeafK = 8f,   MaintK = 0.06f, Adult = 0.1f,  LifeYr = 1, Annual = true, Repro = 0.4f, Disperse = 0.2f, SeasonFrom = 7, SeasonTo = 10, TOpt = 20, TWidth = 12, EdibleFrac = 0.3f, EdFiber = 0.15f },
            new Species { Name = "块根",   Feed = Feed.Photo, Fiber = 0.5f,  Sugar = 0.47f, Fat = 0.03f, WaterRatio = 2.3f, Height = 0.6f, Lmf = 0.25f, LeafK = 5f,   MaintK = 0.06f, Adult = 0.5f,  LifeYr = 2,   Repro = 0.3f,  Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 17, TWidth = 9, WetOpt = 0.6f, EdibleFrac = 0.2f, EdFiber = 0.1f },
            new Species { Name = "灌木",   Feed = Feed.Photo, Fiber = 0.9f,  Sugar = 0.08f, Fat = 0.02f, WaterRatio = 1f,   Height = 2f,   Lmf = 0.1f, LeafK = 1f, CrownLAI = 2.6f, MaintK = 0.06f, Adult = 20,    LifeYr = 20,  Repro = 0.1f,  Disperse = 0.1f,  SeasonFrom = 8, SeasonTo = 9,  TOpt = 15, TWidth = 12, EdibleFrac = 0.1f },
            new Species { Name = "果树",   Feed = Feed.Photo, Fiber = 0.92f, Sugar = 0.07f, Fat = 0.01f, WaterRatio = 0.8f, Height = 6f,   Lmf = 0.03f, LeafK = 0.4f, CrownLAI = 4, MaintK = 0.06f, Adult = 300,   LifeYr = 60,  Repro = 0.15f, Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 18, TWidth = 10, EdibleFrac = 0.02f },
            new Species { Name = "松",     Feed = Feed.Photo, Fiber = 0.95f, Sugar = 0.03f, Fat = 0.02f, WaterRatio = 0.7f, Height = 15f,  Lmf = 0.05f, LeafK = 0.25f, CrownLAI = 5.5f, MaintK = 0.06f, Adult = 800,   LifeYr = 200, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 8,  TWidth = 14, WetOpt = 0.35f, EdibleFrac = 0.01f },
            new Species { Name = "阔叶树", Feed = Feed.Photo, Fiber = 0.96f, Sugar = 0.03f, Fat = 0.01f, WaterRatio = 0.8f, Height = 20f,  Lmf = 0.03f, LeafK = 0.4f, CrownLAI = 5, MaintK = 0.06f, Adult = 1000,  LifeYr = 150, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 16, TWidth = 10, WetOpt = 0.55f, EdibleFrac = 0.01f },
            new Species { Name = "鱼", VMax = 4, Fid = 2,     Feed = Feed.Plankton, Fiber = 0.1f, Sugar = 0.1f, Fat = 0.2f, Protein = 0.6f, WaterRatio = 3f,  MaintK = 0.5f, Adult = 1,  LifeYr = 4,  Disperse = 0.1f, TOpt = 15, TWidth = 10, Aquatic = true },
            new Species { Name = "兔", VMax = 11, Fid = 10, IntakeK = 2.0f, EarK = 3, NoseK = 10,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.06f, Protein = 0.65f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 2,  LifeYr = 3,  Disperse = 0.1f, TOpt = 12, TWidth = 15, DigFiber = 0.4f, Eats = new[] { Grass, Grain, Tuber, Shrub }, Attack = 0.25f, Handle = 0.05f },
            new Species { Name = "鹿", VMax = 13, FurW = 0.6f, FurS = 0.2f, Evap = 0.25f, IntakeK = 0.9f, EarK = 3, NoseK = 20,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.15f, Protein = 0.56f, WaterRatio = 2.3f, MaintK = 0.5f, Adult = 80, LifeYr = 15, MatureYr = 2, SeasonFrom = 5, SeasonTo = 5, TOpt = 10, TWidth = 18, DigFiber = 0.5f, Big = true, Eats = new[] { Grass, Shrub, Fruit, Broad }, Attack = 0.05f, Handle = 0.02f },
            new Species { Name = "狼", VMax = 15, FurW = 1.0f, FurS = 0.3f, Evap = 0.3f, IntakeK = 1.4f, EarK = 2, NoseK = 40,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.2f, Protein = 0.51f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 40, LifeYr = 12, MatureYr = 2, SeasonFrom = 4, SeasonTo = 4, Litter = 4, TOpt = 5, TWidth = 25, Big = true, Eats = new[] { Rabbit }, Attack = 0.1f, Handle = 0.1f },
            new Species { Name = "熊", VMax = 13, FurW = 1.5f, FurS = 0.5f, Evap = 0.1f, IntakeK = 1.2f, EyeK = 0.5f, NoseK = 60,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.35f, Protein = 0.36f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 250, LifeYr = 25, MatureYr = 4, SeasonFrom = 2, SeasonTo = 2, Litter = 2, TOpt = 5, TWidth = 25, DigFiber = 0.2f, Big = true, Eats = new[] { Fruit, Tuber, Fish, Rabbit }, Attack = 0.05f, Handle = 0.05f, Range = 6 },
        };

        static Species()
        {
            for (int s = 0; s < All.Length; s++)
            {
                var sp = All[s]; sp.Id = s; sp.Aff = -1;
                for (int e = 0; e < 5; e++)
                {
                    var A = Matter.CompAff;
                    float a = (sp.WaterRatio * A[0][e] + sp.Fiber * A[1][e] + sp.Sugar * A[2][e] + sp.Fat * A[3][e] + sp.Protein * A[8][e]) / (1 + sp.WaterRatio);
                    if (a > sp.Aff) { sp.Aff = a; sp.Elem = e; }
                }
            }
        }
    }
}
