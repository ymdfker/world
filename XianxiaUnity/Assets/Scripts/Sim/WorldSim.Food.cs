// 世界模拟 · 地力、四季、年景（任务 7）；野生谷果、采集、种植、腐坏（任务 8）
//   尺度：一格 10 m × 10 m = 100 m² ≈ 0.15 亩；一步 = 一个月。
//   种地：一格的地只有这么大，撒种到饱和（约 2 斤/格 ≈ 13 斤/亩）为止，再多撒也是白扔；
//         亩产按古代旱作 ≈ 170 斤/亩（满地力、年景平常、月月照料）→ 一格 25 斤。
//   野地：100 m² 野地一年只结几斤谷、几斤果（远少于熟地）；采集一个月能踏遍身边一大片（ForageR 格内）。
//         块根（野山药、葛根之类）是多年生，存量埋在土里不烂、四季能挖，挖走多少要慢慢长回（量都折成谷的斤数）。
//   资源随时间变：连年种地地力下降、撂荒慢慢恢复；每年年景（好坏年、成片）乘在野生和庄稼的生长上。
using System;
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public enum FoodKind { Grain, Fruit, Root }   // 谷：能吃也能当种子，耐放；野果：只能吃，不耐放；块根：多年生，埋在土里四季可挖，挖出来放不久
    public sealed class Food { public FoodKind Kind; public float Jin; public float[] Q = new float[5]; }   // Q：所含灵气
    public sealed class Crop
    {
        public int Id, X, Y;
        public float Seed, Grown, Tended, Yield;   // 种子斤数、长了几个月、其中有人照料的月数、成熟时的收成
        public bool Ripe;
        public long TendTick = -1;                 // 最近一次照料的月份；结算一次就作废（-1）
        public bool Gone;                          // 已收完或烂掉（不在地里了）
        public float[] Q = new float[5];
    }

    public sealed partial class WorldSim
    {
        public readonly float[] Fertility = new float[WorldField.GW * WorldField.GH];   // 地力（当前）0–1
        public readonly float[] FertBase = new float[WorldField.GW * WorldField.GH];    // 天然地力：撂荒后慢慢回到它
        public readonly float[] Weather = new float[WorldField.GW * WorldField.GH];     // 今年年景（生长倍数），每年正月重掷
        public int Month => (int)(Field.Tick % 12) + 1;                                 // 1–12
        public int Season => (Month - 1) / 3;                                            // 0 春 1 夏 2 秋 3 冬
        public static readonly string[] SeasonNames = { "春", "夏", "秋", "冬" };
        public bool Growing => Month <= 6;                                               // 春夏生长
        public float FertAt(int x, int y) => WorldField.InMap(x, y) ? Fertility[WorldField.Idx(x, y)] : 0;

        // 开天：地力看地——土厚、雨多则肥，陡坡瘦；海、湖上为 0
        public void InitFertility()
        {
            var t = Field.Terrain; var c = Field.Climate;
            for (int i = 0; i < Fertility.Length; i++)
            {
                if (t.Height[i] <= 0 || Field.Water.Surf[i] > 50) { FertBase[i] = Fertility[i] = 0; continue; }
                float soil = t.Soil[i] / 3f, wet = Math.Clamp(c.AnnualRain[i] / 1200f, 0, 1);
                FertBase[i] = Fertility[i] = Math.Clamp(0.2f + 0.5f * soil + 0.3f * wet - 0.3f * Math.Max(0, t.Slope[i] - 0.2f), 0, 1);
            }
            RollWeather();
            InitWild();
        }

        // ---------- 物理参数（起调值） ----------
        public const float Reach = 1.5f;                              // 一格之内（含斜角）：捡、给、拿、喂、传授、同房
        public const float WorkR = 8;                                 // 一个月里能在身边这么远的地里干活（撒种、照料、收割）：80 m，约 30 亩
        public const float ForageR = 10;                              // 一个月里采集能踏遍的范围：100 m 半径，约 3 公顷
        public const float WildGrainCap = 3, WildFruitCap = 2;        // 野生储量上限 = 地力 × 年景 × 它（斤/格，100 m² 野地）
        public const float WildRootCap = 2, RootGrow = 0.1f;          // 块根存量上限（折谷斤/格）；生长季（3–10 月）每月 logistic 长 10%
        public const float RootSpoil = 0.15f;                         // 挖出来的块根每月损耗
        public const float GrowR = 0.5f, SeedIn = 0.002f;             // 春夏 logistic 生长；周边飘来的种子
        public const int GrainRipe = 9, FruitRipe = 6;                // 野谷秋季、野果夏末成熟
        public const float GrainSpoil = 0.01f, FruitSpoil = 0.5f;     // 每月损耗
        public const float SeedSat = 2;                               // 一格撒种的饱和量（斤）：≈ 13 斤/亩
        public const float CropYield = 25;                            // 一格满种、地力 1、年景 1、月月照料的收成（斤）：≈ 170 斤/亩
        public const float FertDrain = 0.12f;                         // 一格满种收一季，地力掉当前的 12%
        public const float FertRecover = 0.2f;                        // 每年地力向天然地力回升差额的 20%（撂荒约五年基本养回）
        public const float WeatherMin = 0.6f, WeatherMax = 1.3f;      // 年景倍数范围
        public const float GatherAdult = 90, GatherChild = 45;        // 一个月最多采多少斤
        public const int TendAdult = 150, TendChild = 75;             // 一个月最多照料多少格庄稼（一个壮劳力 ≈ 20 亩）

        // 每格野生储量（[0] 谷 [1] 果）：植株量、当季成熟可采的、今年被采走的；成熟果实所含灵气按 [格×5+属性] 存
        public readonly float[][] WildS = new float[3][], WildRipe = new float[3][], WildTaken = new float[3][], WildQ = new float[3][];   // [Root] 只用 WildRipe：整份存量都能挖
        public readonly List<Crop> Crops = new List<Crop>();
        public readonly float[] CellSeed = new float[WorldField.GW * WorldField.GH];   // 每格地里还在的庄稼共撒了多少斤种
        int _cropNextId = 1;

        // 产量记账（看人口和资源的关系用；只读统计，不影响物理）：自然长出来的、人收进手里的
        public float ProdWild, ProdCrop, GotWild, GotCrop;

        void InitWild()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int k = 0; k < 3; k++)
            {
                WildS[k] = new float[n]; WildRipe[k] = new float[n]; WildTaken[k] = new float[n]; WildQ[k] = new float[n * 5];
                float cap = WildCap(k);
                for (int i = 0; i < n; i++) WildS[k][i] = Fertility[i] * cap * 0.8f;
            }
            for (int i = 0; i < n; i++) WildRipe[2][i] = WildS[2][i];
        }

        // 年景：读气候的逐年起伏（不另掷随机数），夹在 [WeatherMin, WeatherMax]
        void RollWeather()
        {
            for (int i = 0; i < Weather.Length; i++)
                Weather[i] = Math.Clamp(1 + 0.25f * Field.Climate.YearAnomaly(Year, i % WorldField.GW, i / WorldField.GW), WeatherMin, WeatherMax);
        }

        static float Spoil(FoodKind k) => k == FoodKind.Grain ? GrainSpoil : k == FoodKind.Fruit ? FruitSpoil : RootSpoil;
        static float WildCap(int k) => k == 0 ? WildGrainCap : k == 1 ? WildFruitCap : WildRootCap;

        // 一堆食物在 (x, y)：腐坏（烂掉的灵气散回）+ 沾染
        void AgeFood(int x, int y, Food f)
        {
            float r = Spoil(f.Kind);
            for (int e = 0; e < 5; e++) { float l = f.Q[e] * r; f.Q[e] -= l; Field.Deposit(x, y, (Element)e, l); }
            f.Jin *= 1 - r;
            Soak(x, y, f.Q, AllAff, f.Jin, FoodS, FoodK);
        }
        void DropEmpty(List<Food> l, int x, int y)
        {
            for (int i = l.Count - 1; i >= 0; i--)
                if (l[i].Jin < 0.01f) { for (int e = 0; e < 5; e++) Field.Deposit(x, y, (Element)e, l[i].Q[e]); l.RemoveAt(i); }
        }

        // 每月：年景、野生谷果、庄稼、地力、随身食物
        public void StepFood()
        {
            int m = Month, n = WorldField.GW * WorldField.GH;
            if (_wildAhead) _wildAhead = false; else StepWild(m);
            StepFoodRest(m, n);
        }

        // 3D 层把野食逐格这段提前放到后台线程、紧跟天地之后做（这时还没进下个月，月份由调用方给）
        bool _wildAhead;
        public void StepWildAhead(int m) { StepWild(m); _wildAhead = true; }

        void StepWild(int m)
        {
            if (m == 1) RollWeather();
            // 远处粗算：有人的区块每月算；没人的区块每 CoarseEvery 个月把攒下的几个月按同样规则依次补算（与天地同一节奏）
            int CW = WorldField.CW, C = WorldField.ChunkCells, GW = WorldField.GW, GH = WorldField.GH;
            ProdWild += (float)PFor(WorldField.CH, (r0, r1) => { double prod = 0;
                for (int cy = r0; cy < r1; cy++)
                    for (int cx = 0; cx < CW; cx++)
                    {
                        int st = Field.ChunkSteps(cy * CW + cx); if (st == 0) continue;
                        int y1 = Math.Min(GH, (cy + 1) * C), x1 = Math.Min(GW, (cx + 1) * C);
                        for (int y = cy * C; y < y1; y++)
                            for (int x = cx * C; x < x1; x++)
                            {
                                int i = y * GW + x;
                                for (int mm = m - st + 1; mm <= m; mm++) { int mo = mm < 1 ? mm + 12 : mm; prod += WildCell(0, i, mo) + WildCell(1, i, mo) + RootCell(i, mo); }
                            }
                    }
                return prod; }, 1);
        }

        void StepFoodRest(int m, int n)
        {
            StepCrops(m);
            if (m == 12)   // 年终：地力向天然地力回升（种过的地也回一点，撂荒的地年年回）
                for (int i = 0; i < n; i++) Fertility[i] += FertRecover * (FertBase[i] - Fertility[i]);
            foreach (var a in Agents)
            {
                if (!a.Alive) continue;
                int cx = (int)a.X, cy = (int)a.Y;
                foreach (var f in a.Foods) AgeFood(cx, cy, f);
                DropEmpty(a.Foods, cx, cy);
            }
        }

        // 一格野谷（k=0）或野果（k=1）过一个月：春夏长、到熟月结实、熟了慢慢烂（烂掉的灵气散回）、沾染所在格灵气、入冬落地成种
        float WildCell(int k, int i, int m)
        {
            float cap = WildCap(k), spoil = k == 0 ? GrainSpoil : FruitSpoil; int ripeM = k == 0 ? GrainRipe : FruitRipe;
            var S = WildS[k]; var R = WildRipe[k]; var Tk = WildTaken[k]; var Q = WildQ[k]; var F = Field.Field;
            float prod = 0, c = Fertility[i] * cap * Weather[i];
            if (m <= 6) S[i] = Math.Min(Math.Max(c, S[i]), S[i] + GrowR * S[i] * (1 - S[i] / Math.Max(1e-3f, c)) + SeedIn * c);
            if (m == ripeM) { R[i] = Math.Min(S[i], c); Tk[i] = 0; prod = R[i]; }
            else if (R[i] > 0)
            {
                for (int e = 0; e < 5; e++) { float l = Q[i * 5 + e] * spoil; Q[i * 5 + e] -= l; if (l > 0) F[e][i] += l; }
                R[i] *= 1 - spoil;
            }
            if (R[i] > 0) Soak(F, Q, i, R[i]);
            if (m == 12)   // 入冬：没采的烂在地里、落地成种；采走多少，来年就少多少
            {
                S[i] = Math.Max(SeedIn * c, S[i] - Tk[i]);
                for (int e = 0; e < 5; e++) { if (Q[i * 5 + e] > 0) F[e][i] += Q[i * 5 + e]; Q[i * 5 + e] = 0; }
                R[i] = 0; Tk[i] = 0;
            }
            return prod;
        }

        // 块根：存量就是能挖的量，埋在土里不烂；生长季按 logistic 长回（挖空了靠周边根蘖慢慢长回）；照样沾染所在格的灵气
        float RootCell(int i, int m)
        {
            var S = WildRipe[2]; float prod = 0;
            if (m >= 3 && m <= 10)
            {
                float c = Fertility[i] * WildRootCap * Weather[i];
                float g = RootGrow * S[i] * (1 - S[i] / Math.Max(1e-3f, c)) + SeedIn * c;
                if (g > 0) { S[i] += g; prod = g; }
            }
            if (S[i] > 0) Soak(Field.Field, WildQ[2], i, S[i]);
            return prod;
        }

        // 沾染：所含灵气向「所在格浓度 × 量」靠拢（守恒，在格与食物之间搬）
        static void Soak(float[][] F, float[] Q, int i, float amount)
        {
            for (int e = 0; e < 5; e++)
            {
                float d = (FoodS * F[e][i] * amount - Q[i * 5 + e]) * FoodK;
                if (d > 0) { float g = Math.Min(F[e][i], d); F[e][i] -= g; Q[i * 5 + e] += g; }
                else if (d < 0) { F[e][i] -= d; Q[i * 5 + e] += d; }
            }
        }

        // 逐格独立的循环分块并行；各块的累加按块序相加，结果与串行顺序无关、可重现
        static double PFor(int n, Func<int, int, double> body, int B = 16384)
        {
            int nb = (n + B - 1) / B; var part = new double[nb];
            Par.For(0, nb, b => part[b] = body(b * B, Math.Min(n, (b + 1) * B)));
            double sum = 0; for (int b = 0; b < nb; b++) sum += part[b]; return sum;
        }

        void RemoveCrop(Crop c)
        {
            for (int e = 0; e < 5; e++) { Field.Deposit(c.X, c.Y, (Element)e, c.Q[e]); c.Q[e] = 0; }
            c.Gone = true;                            // 从 Crops 里摘掉留到月底 StepCrops（列表很长，逐个 Remove 太慢）
            if (WorldField.InMap(c.X, c.Y) && !c.Ripe) CellSeed[WorldField.Idx(c.X, c.Y)] -= c.Seed;
        }

        // 一格里撒了 s 斤种（不论几家），满地力满年景时的收成：撒得越密越接近满种（分蘖补空），饱和后不再增加
        public static float AreaYield(float s) { float r = Math.Min(1, s / SeedSat); return CropYield * r * (2 - r); }

        void StepCrops(int m)
        {
            Crops.RemoveAll(c => c.Gone);
            // 每格还没熟的庄稼的种子量（地上被谁占着）
            Array.Clear(CellSeed, 0, CellSeed.Length);
            foreach (var c in Crops) if (!c.Ripe && WorldField.InMap(c.X, c.Y)) CellSeed[WorldField.Idx(c.X, c.Y)] += c.Seed;
            var ripening = new List<Crop>();
            for (int k = Crops.Count - 1; k >= 0; k--)
            {
                var c = Crops[k];
                if (!c.Ripe && m <= 8)
                {
                    // 本月或上月（结算前）照料过就算这个月有人伺候；算过即作废，不会一次照料记两个月
                    c.Grown++;
                    if (c.TendTick >= 0 && c.TendTick >= Field.Tick - 1) { c.Tended++; c.TendTick = -1; }
                }
                if (!c.Ripe && m == 9 && c.Grown >= 4) ripening.Add(c);
            }
            foreach (var c in ripening)
            {
                // 同一格里的几块庄稼按种子分这一格的收成；地力每收一季掉一截
                int i = WorldField.Idx(c.X, c.Y);
                float tot = Math.Max(c.Seed, CellSeed[i]), share = c.Seed / Math.Max(1e-6f, tot);
                c.Yield = AreaYield(tot) * share * Fertility[i] * Weather[i] * (0.3f + 0.7f * c.Tended / c.Grown);
                ProdCrop += c.Yield;
            }
            var drained = new HashSet<int>();   // 一格收一季掉一截（按这格撒满的程度），不论几家
            foreach (var c in ripening)
            {
                int i = WorldField.Idx(c.X, c.Y);
                if (drained.Add(i)) Fertility[i] -= FertDrain * Fertility[i] * Math.Min(1, CellSeed[i] / SeedSat);
            }
            foreach (var c in ripening) { c.Ripe = true; CellSeed[WorldField.Idx(c.X, c.Y)] -= c.Seed; }
            for (int k = Crops.Count - 1; k >= 0; k--)
            {
                var c = Crops[k];
                Soak(c.X, c.Y, c.Q, AllAff, c.Ripe ? c.Yield : c.Seed * (1 + c.Grown), FoodS, FoodK);
                if (m == 12 && c.Ripe)   // 成熟后入冬还没收：烂在地里
                {
                    for (int e = 0; e < 5; e++) Field.Deposit(c.X, c.Y, (Element)e, c.Q[e]);
                    c.Gone = true;
                    Crops.RemoveAt(k);
                }
            }
        }

        public float GatherCap(Agent a) => a.Age < 16 ? GatherChild : GatherAdult;
        public int TendCap(Agent a) => a.Age < 16 ? TendChild : TendAdult;

        // 身边 ForageR 格内成熟的野谷或野果合计（斤）
        public float ForageRipe(float ax, float ay, FoodKind kind)
        {
            var R = WildRipe[(int)kind]; float s = 0; int r = (int)ForageR;
            for (int y = (int)ay - r; y <= (int)ay + r; y++)
                for (int x = (int)ax - r; x <= (int)ax + r; x++)
                    if (WorldField.InMap(x, y) && Hypot(x + 0.5f - ax, y + 0.5f - ay) <= ForageR) s += R[WorldField.Idx(x, y)];
            return s;
        }

        // 采集（采不采、采多少由人决定）：在身边 ForageR 格内踏遍，按各格成熟量的比例采，受这个月的力气限制；采到的带在身上
        public Food Gather(Agent a, FoodKind kind, float jin)
        {
            if (!a.Alive || a.Age < 2) return null;
            int k = (int)kind;
            float total = ForageRipe(a.X, a.Y, kind);
            float take = Math.Min(Math.Min(jin, GatherCap(a) - a.Gathered), total);
            if (take <= 1e-4f) return null;
            float f = take / total;
            var food = new Food { Kind = kind, Jin = take };
            var R = WildRipe[k]; var Q = WildQ[k]; int r = (int)ForageR;
            for (int y = (int)a.Y - r; y <= (int)a.Y + r; y++)
                for (int x = (int)a.X - r; x <= (int)a.X + r; x++)
                {
                    if (!WorldField.InMap(x, y) || Hypot(x + 0.5f - a.X, y + 0.5f - a.Y) > ForageR) continue;
                    int i = WorldField.Idx(x, y);
                    if (R[i] <= 0) continue;
                    float t = R[i] * f;
                    for (int e = 0; e < 5; e++) { float q = Q[i * 5 + e] * f; food.Q[e] += q; Q[i * 5 + e] -= q; }
                    R[i] -= t; WildTaken[k][i] += t;
                }
            a.Gathered += take; GotWild += take;
            a.Foods.Add(food);
            return food;
        }

        // 撒种：把随身的谷撒在脚下这一格
        public Crop Sow(Agent a, Food seed, float jin) => Sow(a, seed, jin, (int)a.X, (int)a.Y);
        // 撒在身边 WorkR 格内的 (x, y)：这一格已撒的种子加上这次的超过饱和量，多出来的白扔（所含灵气散回这一格）
        public Crop Sow(Agent a, Food seed, float jin, int x, int y)
        {
            if (!a.Alive || seed == null || seed.Kind != FoodKind.Grain || !a.Foods.Contains(seed)) return null;
            if (!WorldField.InMap(x, y) || Hypot(a.X - (x + 0.5f), a.Y - (y + 0.5f)) > WorkR) return null;
            jin = Math.Min(jin, seed.Jin);
            if (jin <= 0) return null;
            int i = WorldField.Idx(x, y);
            float use = Math.Max(0, Math.Min(jin, SeedSat - CellSeed[i])), f = jin / seed.Jin, fu = use / jin;
            var c = use > 1e-4f ? new Crop { Id = _cropNextId++, X = x, Y = y, Seed = use } : null;
            for (int e = 0; e < 5; e++)
            {
                float q = seed.Q[e] * f; seed.Q[e] -= q;
                if (c != null) c.Q[e] = q * fu;
                Field.Deposit(x, y, (Element)e, c != null ? q * (1 - fu) : q);
            }
            seed.Jin -= jin;
            if (seed.Jin <= 1e-4f) { a.Foods.Remove(seed); Deposit(a, seed.Q); for (int e = 0; e < 5; e++) seed.Q[e] = 0; }
            if (c == null) return null;
            CellSeed[i] += use;
            Crops.Add(c);
            return c;
        }

        // 照料：这个月在身边 WorkR 格内的庄稼上伺候过；一个月照料的格数有限
        public bool Tend(Agent a, Crop c)
        {
            if (!a.Alive || c == null || c.Gone || Hypot(a.X - (c.X + 0.5f), a.Y - (c.Y + 0.5f)) > WorkR) return false;
            if (Month > 8) return true;               // 秋冬的照料不记到来年正月
            if (c.TendTick == Field.Tick) return true;
            if (a.TendedN >= TendCap(a)) return false;
            a.TendedN++;
            c.TendTick = Field.Tick;
            return true;
        }

        // 收割：身边 WorkR 格内成熟的庄稼，谁收就在谁手里（地和庄稼归谁不设规则）；受这个月的力气限制
        public Food Reap(Agent a, Crop c)
        {
            if (!a.Alive || c == null || !c.Ripe || c.Gone || Hypot(a.X - (c.X + 0.5f), a.Y - (c.Y + 0.5f)) > WorkR) return null;
            float take = Math.Min(c.Yield, GatherCap(a) * 4 - a.Gathered);   // 收割比野采快：一月可收四倍
            if (take <= 0) return null;
            float f = take / c.Yield;
            var food = new Food { Kind = FoodKind.Grain, Jin = take };
            for (int e = 0; e < 5; e++) { food.Q[e] = c.Q[e] * f; c.Q[e] -= food.Q[e]; }
            c.Yield -= take; a.Gathered += take; GotCrop += take;
            if (c.Yield <= 1e-3f) RemoveCrop(c);
            a.Foods.Add(food);
            return food;
        }
    }
}
