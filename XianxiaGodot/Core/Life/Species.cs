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
        public float Repro, Disperse; public int SeasonFrom = 1, SeasonTo = 12;   // 植物：结籽月；动物：发情（可受孕）月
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

        // ---------- 统一身体的物种数据（2026-12-11）：代码不分人兽，物种之差只在这里 ----------
        public float Mineral;                           // 身体干物里的矿物（骨）：人 5 % 湿重（Snyder 1975 参考人）
        public bool Hands;                              // 有手：能拿、扔、穿（没有手的身体手里本就拿不到东西）
        public bool Lactates = true;                    // 哺乳类泌乳；鱼不
        public float Birth = 0.05f;                     // 出生重 kg（湿）
        public float FertileYr = 1, ReproEnd = 1;       // 能生育的年龄；到寿元的几成停（人 0.6：绝经约 50 岁）
        public float Gestation = 1, Litter = 1;         // 孕期（月）、一胎平均几只（小数按概率取整）
        public float ConceiveP = 0.9f;                  // 一个发情期（人：一个月经周期）同房后怀上的概率
        public float SolidYr, WeanYr;                   // 能吃干食的年龄（此前只吃奶）；断奶年龄（此前还吃奶）
        public float MilkK, MilkProt;                   // 泌乳高峰每月出奶能量 ÷ 基础代谢；奶的能量里蛋白占比
        // 奶的能量密度 MJ/kg、含水：按奶的脂、蛋白、乳糖（39 / 24 / 17 MJ/kg）——人 2.8、87.5 %（WHO 2002；Jenness 1979）；兔 脂 15 蛋白 13 糖 1.5 % → 9.2、70 %（Lebas 1997）；
        //   鹿 10 / 7.5 / 4.5 → 6.5、76 %；狼（犬）9.5 / 7.5 / 3.5 → 6.1、77 %；熊 22 / 10 / 0.5 → 11、66 %（Oftedal 1993）
        public float MilkMJ = 2.8f, MilkWater = 0.875f;
        public float BasalK = 3.39f;                    // 基础代谢 W·kg^-0.75：恒温 3.39（Kleiber 1961，70 kcal/天）；变温（20 °C）0.14（Hemmingsen 1960）
        public float ShiverMax = 4;                     // 发抖产热上限 ×基础（Haman 2004）；变温的 0
        public float ColdDeath = 28, HeatDeath = 42;    // 核心温致死 °C：哺乳类按人（重度失温、中暑）；鱼按耐受极限
        public float WaterK = 1;                        // 失水倍数（陆生 1）；淡水鱼经鳃渗进水、不渴（0）
        public float GaitV = 1e9f, RunJ = 0.5f;         // 走→跑转换速度、跑每米机械功 J/kg/m（四足兽各步态同耗，Hoyt & Taylor 1981 → 同走 0.5、无转换）
        // 成群小动物在多远内能被身体一只只看出来（m）：兔 50 m（同看地的 5 格，Perception.LandR）；鱼在水里只看得见几米（自然淡水透明度 Secchi 深 1–5 m，Wetzel 2001）→ 取 5
        public float SeenM = 50;
        public float ReachWater = -1;                   // 啃得着那部分（嫩叶）每 kg 干带的水（−1 = 同整株 WaterRatio）：鲜牧草干物 20 %（NRC 2001）→ 4
        public float ProtBurnMax = 0.35f;               // 蛋白折能 ≤ 当月能量需的份额（肝合成尿素上限）：人 0.35（Bilsborough & Mann 2006）
                public float DryFrac => 1 / (1 + WaterRatio);
        public bool Plant => Feed == Feed.Photo;
        public bool InSeason(int m) => m >= SeasonFrom && m <= SeasonTo;

        // 吃一 kg 干的 prey（seed：吃的是种子/果/块根）折多少 kg 能量
        public float EnergyOf(Species prey, bool seed)
        {
            float fi = seed ? prey.EdFiber : prey.Fiber, su = seed ? 1 - prey.EdFiber : prey.Sugar, fa = seed ? 0 : prey.Fat, pr = seed ? 0 : prey.Protein;
            return fi * DigFiber + su * DigSugar + fa * DigFat + pr * DigProtein;
        }

        // 繁殖、出生、奶（统一身体）：兔 出生 40–60 g、3.5–4 月性成熟、孕 30 天、窝 5、2–8 月繁殖、18–20 天起吃草、4 周断奶，奶蛋白 13 % 脂 15 %（Lebas 1997 FAO），
        //   高峰出奶约 250 g/天 × 2 kcal/g ≈ 500 kcal/天——这是 4–5 kg 家兔母兔的量，按它自己的基础（Kleiber 4.5 kg 219 kcal/天）≈ 2.3×（原误除以 2 kg 野兔的基础得 4×）；毛：冬 ~15 mm、夏 ~8 mm（÷0.04 W/mK，Scholander 1950），几乎不出汗、靠耳散热（取 0.05）。
        //   鹿 出生 2–4 kg、孕 200 天、发情 10–11 月、窝均 1.6（Verme 1969）、1.5 岁可孕、2–3 周起啃、10–12 周断奶，奶蛋白 7.5 % 脂 10 %，高峰约 1.5× 基础（Robbins 1983）。
        //   狼 出生 ~450 g、孕 63 天、2 月发情、窝均 5（Fuller 1989）、8–10 周断奶，奶蛋白 7.5 % 脂 9.5 %；野狼食谱 54 % 能量来自蛋白（Bosch 2015）→ 折能上限取 0.6（熊同属食肉目）。
        //   熊 出生 ~400 g、6 月交配、延迟着床至 1 月产（约 7 月）、窝 2、5 月龄起吃食、吃奶到 1.5 岁，奶蛋白 10 % 脂 22 %（Oftedal 1993）。
        //   鱼 变温：基础 0.14 W·kg^-0.75（Hemmingsen 1960，20 °C）、无发抖、体温随水；淡水鱼不渴（WaterK 0）；1 kg 雌鱼产卵约 2 万（鲤科常见 1–10 万/kg），
        //   卵 ~1 mg、春 4–5 月产、约 1 月孵出；致死温 0 / 34 °C（Beitinger 2000 温带淡水鱼 CTmax 30–40）；以氨基酸为主要燃料，折能上限 0.6（Wilson 2002）。
        //   各哺乳类孕率：成年雌性每发情期 ≥ 0.9（鹿、狼野外妊娠率 90 % 上下）
        // 植物的蛋白（统一身体：吃草的也记蛋白，原表植物不含蛋白 → 食草兽全缺蛋白）：整株干物粗蛋白——禾草 ~10 %（NRC 2001 禾草干草 8–12 %）、
        //   谷秆 ~5 %、灌木枝叶 5–8 %、木本整株（多是木质）~2 %（木材含氮 0.1–0.3 % × 6.25）；可吃部分：谷粒 12 %、块茎 ~10 %、果 ~5 %（USDA 食物成分）
        public static readonly Species[] All =
        {
            new Species { Name = "草",     Feed = Feed.Photo, Fiber = 0.63f, Sugar = 0.24f, Fat = 0.03f, Protein = 0.10f, WaterRatio = 2.3f, ReachWater = 4, Height = 0.5f, LeafK = 6f,   MaintK = 0.06f, Adult = 0.05f, LifeYr = 3,   Repro = 0.1f,  Disperse = 0.3f,  SeasonFrom = 6, SeasonTo = 9,  TOpt = 18, TWidth = 10, WetOpt = 0.4f,  EdibleFrac = 0.3f },
            new Species { Name = "野谷",   Feed = Feed.Photo, Fiber = 0.70f, Sugar = 0.22f, Fat = 0.03f, Protein = 0.05f, EdProtein = 0.12f, WaterRatio = 1.5f, Height = 1f,   LeafK = 8f,   MaintK = 0.06f, Adult = 0.1f,  LifeYr = 1, Annual = true, Repro = 0.4f, Disperse = 0.2f, SeasonFrom = 7, SeasonTo = 10, TOpt = 20, TWidth = 12, EdibleFrac = 0.3f, EdFiber = 0.15f },
            new Species { Name = "块根",   Feed = Feed.Photo, Fiber = 0.45f,  Sugar = 0.47f, Fat = 0.03f, Protein = 0.05f, EdProtein = 0.1f, WaterRatio = 2.3f, Height = 0.6f, Lmf = 0.25f, LeafK = 5f,   MaintK = 0.06f, Adult = 0.5f,  LifeYr = 2,   Repro = 0.3f,  Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 17, TWidth = 9, WetOpt = 0.6f, EdibleFrac = 0.2f, EdFiber = 0.1f },
            new Species { Name = "灌木",   Feed = Feed.Photo, Fiber = 0.84f,  Sugar = 0.08f, Fat = 0.02f, Protein = 0.06f, WaterRatio = 1f,   Height = 2f,   Lmf = 0.1f, LeafK = 1f, CrownLAI = 2.6f, MaintK = 0.06f, Adult = 20,    LifeYr = 20,  Repro = 0.1f,  Disperse = 0.1f,  SeasonFrom = 8, SeasonTo = 9,  TOpt = 15, TWidth = 12, EdibleFrac = 0.1f },
            new Species { Name = "果树",   Feed = Feed.Photo, Fiber = 0.90f, Sugar = 0.07f, Fat = 0.01f, Protein = 0.02f, EdProtein = 0.05f, WaterRatio = 0.8f, Height = 6f,   Lmf = 0.03f, LeafK = 0.4f, CrownLAI = 4, MaintK = 0.06f, Adult = 300,   LifeYr = 60,  Repro = 0.15f, Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 18, TWidth = 10, EdibleFrac = 0.02f },
            new Species { Name = "松",     Feed = Feed.Photo, Fiber = 0.93f, Sugar = 0.03f, Fat = 0.02f, Protein = 0.02f, WaterRatio = 0.7f, Height = 15f,  Lmf = 0.05f, LeafK = 0.25f, CrownLAI = 5.5f, MaintK = 0.06f, Adult = 800,   LifeYr = 200, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 8,  TWidth = 14, WetOpt = 0.35f, EdibleFrac = 0.01f },
            new Species { Name = "阔叶树", Feed = Feed.Photo, Fiber = 0.94f, Sugar = 0.03f, Fat = 0.01f, Protein = 0.02f, WaterRatio = 0.8f, Height = 20f,  Lmf = 0.03f, LeafK = 0.4f, CrownLAI = 5, MaintK = 0.06f, Adult = 1000,  LifeYr = 150, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 16, TWidth = 10, WetOpt = 0.55f, EdibleFrac = 0.01f },
            new Species { Name = "鱼", VMax = 4, SeenM = 5, Lactates = false, Birth = 1e-3f, FertileYr = 2, Gestation = 1, Litter = 2e4f, ConceiveP = 1, BasalK = 0.14f, ShiverMax = 0, ColdDeath = 0, HeatDeath = 34, WaterK = 0, ProtBurnMax = 0.6f, Fid = 2,     Feed = Feed.Plankton, Fiber = 0.1f, Sugar = 0.1f, Fat = 0.2f, Protein = 0.6f, WaterRatio = 3f,  MaintK = 0.5f, Adult = 1,  LifeYr = 4, MatureYr = 2, SeasonFrom = 4, SeasonTo = 5, Disperse = 0.1f, TOpt = 15, TWidth = 10, Aquatic = true },
            new Species { Name = "兔", VMax = 11, FurW = 0.4f, FurS = 0.2f, Evap = 0.05f, Birth = 0.05f, FertileYr = 0.33f, Gestation = 1, Litter = 5, SolidYr = 0.05f, WeanYr = 0.08f, MilkK = 2.3f, MilkMJ = 9.2f, MilkWater = 0.70f, MilkProt = 0.28f, Fid = 10, IntakeK = 2.0f, EarK = 3, NoseK = 10,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.06f, Protein = 0.65f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 2,  LifeYr = 3, MatureYr = 0.33f, SeasonFrom = 2, SeasonTo = 8, Disperse = 0.1f, TOpt = 12, TWidth = 15, DigFiber = 0.4f, Eats = new[] { Grass, Grain, Tuber, Shrub }, Attack = 0.25f, Handle = 0.05f },
            new Species { Name = "鹿", VMax = 13, Birth = 3, FertileYr = 1.5f, Gestation = 7, Litter = 1.6f, SolidYr = 0.1f, WeanYr = 0.25f, MilkK = 1.5f, MilkMJ = 6.5f, MilkWater = 0.76f, MilkProt = 0.26f, FurW = 0.6f, FurS = 0.2f, Evap = 0.25f, IntakeK = 0.9f, EarK = 3, NoseK = 20,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.15f, Protein = 0.56f, WaterRatio = 2.3f, MaintK = 0.5f, Adult = 80, LifeYr = 15, MatureYr = 2, SeasonFrom = 10, SeasonTo = 11, TOpt = 10, TWidth = 18, DigFiber = 0.5f, Big = true, Eats = new[] { Grass, Shrub, Fruit, Broad }, Attack = 0.05f, Handle = 0.02f },
            new Species { Name = "狼", VMax = 15, Birth = 0.45f, FertileYr = 2, Gestation = 2, SolidYr = 0.15f, WeanYr = 0.17f, MilkK = 2, MilkMJ = 6.1f, MilkWater = 0.77f, MilkProt = 0.27f, ProtBurnMax = 0.6f, FurW = 1.0f, FurS = 0.3f, Evap = 0.3f, IntakeK = 1.4f, EarK = 2, NoseK = 40,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.2f, Protein = 0.51f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 40, LifeYr = 12, MatureYr = 2, SeasonFrom = 2, SeasonTo = 2, Litter = 5, TOpt = 5, TWidth = 25, Big = true, Eats = new[] { Rabbit }, Attack = 0.1f, Handle = 0.1f },
            new Species { Name = "熊", VMax = 13, Birth = 0.4f, FertileYr = 4, Gestation = 7, SolidYr = 0.4f, WeanYr = 1.5f, MilkK = 1, MilkMJ = 11, MilkWater = 0.66f, MilkProt = 0.17f, ProtBurnMax = 0.6f, FurW = 1.5f, FurS = 0.5f, Evap = 0.1f, IntakeK = 1.2f, EyeK = 0.5f, NoseK = 60,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.35f, Protein = 0.36f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 250, LifeYr = 25, MatureYr = 4, SeasonFrom = 6, SeasonTo = 6, Litter = 2, TOpt = 5, TWidth = 25, DigFiber = 0.2f, Big = true, Eats = new[] { Fruit, Tuber, Fish, Rabbit }, Attack = 0.05f, Handle = 0.05f, Range = 6 },
        };

        // 人：同一张表的一行（不进 All：All 是世界里按格 / 按只铺的那些）。身体成分按 Snyder 1975 参考人（水 65 %、蛋白 18 %、脂 12 %、矿物 5 %）；
        //   消化：生淀粉化一半、生肉蛋白与脂 90 %（熟了全化，Matter.Cook）、纤维不化；肠胃 0.5 kg 干/kg/月（极限约 1 kg 干/天）；
        //   出汗上限 1.5 L/h ÷ 1.8 m² ≈ 0.83 kg/m²/h；奶：泌乳期多耗约 500 kcal/天（Butte & King 2005）÷ 基础 1500 ≈ 0.33，奶能量 7 % 来自蛋白；
        //   孕 280 天 ≈ 9 月（Naegele）；喂奶到 2 岁（WHO 2003）；生育 15 岁起、到寿元 6 成止；一个周期怀上 0.2（Wilcox 1995）；6 月起添辅食（WHO 2003）；
        //   走跑转换 2 m/s（Thorstensson & Roberthson 1987）、跑 ≈ 1 kcal/kg/km × 效率 0.25 = 1.05 J/kg/m（Margaria 1963）；极速 8 m/s
        //   寿元 70 × (0.8–1.2)（原 55–85）
        public static readonly Species Human = new Species
        {
            Id = -1, Name = "人", Feed = Feed.Hunt, Hands = true, Big = true, Fiber = 0, Sugar = 0, Fat = 0.12f / 0.35f, Protein = 0.18f / 0.35f, Mineral = 0.05f / 0.35f, WaterRatio = 0.65f / 0.35f,
            DigFiber = 0, DigSugar = 0.5f, DigFat = 0.9f, DigProtein = 0.9f, IntakeK = 0.5f, Evap = 0.83f, VMax = 8, GaitV = 2, RunJ = 1.05f,
            Adult = 60, Birth = 3.5f, MatureYr = 16, FertileYr = 15, ReproEnd = 0.6f, LifeYr = 70, Gestation = 9, Litter = 1, ConceiveP = 0.2f, SolidYr = 0.5f, WeanYr = 2,
            MilkK = 0.33f, MilkProt = 0.07f, SeasonFrom = 1, SeasonTo = 12, TOpt = 20, TWidth = 15,
        };
        static readonly Species[] _of;
        // 身体的物种行（Body.Species：−1 人，其余 All 的下标）——查表，不分支
        public static Species Of(int species) => _of[species + 1];
        public static Species Of(Xianxia.Body.Body b) => _of[b.Species + 1];

        static Species()
        {
            _of = new Species[All.Length + 1]; _of[0] = Human; Array.Copy(All, 0, _of, 1, All.Length);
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
