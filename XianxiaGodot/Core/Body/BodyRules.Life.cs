// 身体规则 · 生理：衰老寿终、饥饱（吃 / 喂 / 哺乳 / 饿死）、受孕（遗传定窍穴）、分娩。
// 食物就是 Matter 里的东西：饱腹看可消化物（糖 + 脂肉，熟了更好消化），所含灵气按服食物理吸（凡人全散回）。
using System;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public const float Reach = 1.5f;              // 一格之内：喂、同房
        public const float ReserveMonths = 1.5f, NewbornReserve = 0.1f;
        public const float NewbornMass = 3.5f, GrowUp = 16;   // 初生约 3.5 kg，十六岁长成
        public static float Grown(float age) => age >= GrowUp ? QiRules.BodyMass : NewbornMass + (QiRules.BodyMass - NewbornMass) * Math.Max(0, age) / GrowUp;
        public const float NeedAdult = 12, NeedChild = 6, NeedInfant = 4;   // 每月可消化物 kg
        public const float MilkMax = 4;
        // 肠胃物理：胃装得下的 ∝ 体重，一个月排空次数有限 → 每月最多吞下 GutK × 体重 kg 干食；吞不下的留在世界里，没有「不饿」的意志。
        //   人：极限约 4 kg 杂食/天（约 1/4 干）≈ 1 kg 干/天，60 kg 人 → 0.5 /kg/月
        public const float GutKHuman = 0.5f;
        // 一顿：胃一次装得下的（湿重）。成人胃常态容量约 1 L（Geliebter 1988，饱胀上限 ~1.5 L），按体重比例；密度按 1 kg/L
        public const float StomachLPer70 = 1.0f;
        public static float MealKg(Body b) => StomachLPer70 * b.Mass / 70;
        public static float GutRoom(Body b) => Math.Max(0, b.GutK * b.Mass - b.Gulped);
        public const float ConceiveP = 0.2f, BirthRisk = 0.01f, FertileFrom = 15, FertileEnd = 0.6f;
        public const int Gestation = 10;
        // 蛋白：0.8 g/kg/天（WHO/FAO 2007）× 60 kg ≈ 1.44 kg/月；怀孕 +25 g/天（IOM）；有伤 +0.5 g/kg/天。喂奶按实际出奶在 Nurse 里扣
        public const float ProtAdult = 1.44f, ProtPreg = 0.75f, ProtWound = 0.9f, ProtResMonths = 1;
        public const float ProtEnergyMax = 0.35f;   // 人用蛋白折能 ≤ 当月能量需的 35 %（肝合成尿素上限，Bilsborough & Mann 2006）
        public const float StuntK = 0.1f, MilkProt = 0.07f;   // 人奶约 7 % 能量来自蛋白
        public static float ProtNeedOf(float age) => ProtAdult * (age < 2 ? 0.19f : age < 16 ? 0.7f : 1);   // 婴儿约 9 g/天（IOM AI，奶里约 7 % 能量即够）；9–13 岁 34 g/天
        public static float ProtNeed(Body b)
        {
            if (b.Species >= 0 || b.Bigu) return 0;   // 动物本组不记蛋白
            float n = ProtNeedOf(b.Age) * (1 - SelfSustain(b));
            if (b.PregnantAt >= 0) n += ProtPreg;
            if (b.Wound + b.Bruise > 0) n += ProtWound;
            return n;
        }

        static float Dist(Body a, Body b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        // 辟谷不是境界给的：肉身灵气浓、丹田有积蓄，身体就靠灵气自养，越开发越不需要五谷。
        // 自养份额 = ρ/ρ₁ + 丹田/DanBase；淬到 ρ₁（筑基身体的常态）或丹田凝满即完全不用吃。玩家可用 Bigu 直接关掉饥饿
        public static float SelfSustain(Body b) => Math.Min(1f, b.Rho / Rho1 + b.Dantian / DanBase);
        public static float NeedBase(Body b) => b.Bigu ? 0 : (1 - SelfSustain(b)) * (b.NeedOverride >= 0 ? b.NeedOverride : b.Age < 2 ? NeedInfant : b.Age < 16 ? NeedChild : NeedAdult);
        // 饿瘦了：储备（脂）吃完后亏空由瘦体（肌肉等）烧出来。瘦体能量密度约 7.6 MJ/kg（Hall 2008, Int J Obes 32:573），
        //   瘦体约占体重 80 %（成人体脂 15–20 %，Gallagher 2000）。基础代谢 ∝ 瘦体（Keys 1950 明尼苏达饥饿实验：BMR 降 39 %），
        //   肌力 ∝ 肌量（同实验：体重 −24 % 时握力、背力降 20–30 %）。原式亏空一出现力气就减半、需要量不变 → 越饿越抖不动、越抖越亏
        public const float LeanJPerKg = 7.6e6f, LeanFrac = 0.8f;
        public static float LeanLeft(Body b)
        {
            if (b.Deficit <= 0) return 1;
            float wet = b.Species < 0 ? b.Mass : b.Mass / Xianxia.Life.Species.All[b.Species].DryFrac;
            return Math.Clamp(1 - b.Deficit * Xianxia.Act.Stamina.JPerKg / LeanJPerKg / (LeanFrac * Math.Max(1, wet)), 0, 1);
        }
        public static float Need(Body b) => NeedBase(b) * LeanLeft(b);
        // 失水：最大肌力随失水比例小幅下降——失水 3–4 % 体重时力量约 −2 %（Judelson 2007 综述，Sports Med 37:907）→ 每 1 % 失水约 −0.6 %。
        //   原式失水过 5 % 就力气减半，叠上伤 → 背不动自己穿的衣、走不到几十米外的水边
        public static float Weak(Body b) => LeanLeft(b) * Math.Max(0, 1 - 0.6f * b.WaterLack / Math.Max(1, b.Mass));

        // 自己吃（两岁以下自己吃不了）。kg：吃下多少（整样东西按比例）。返回吃下的 kg
        public static float Eat(Body b, Thing food, float kg, WorldField w) => b.Age < 2 ? 0 : Into(b, b, food, kg, w);
        // 喂：把自己身上的食物喂给一格之内的人
        public static float Feed(Body from, Body to, Thing food, float kg, WorldField w)
            => from == null || to == null || !from.Alive || Dist(from, to) > Reach ? 0 : Into(from, to, food, kg, w);

        static float Into(Body from, Body to, Thing f, float kg, WorldField w)
        {
            if (f == null || !to.Alive || f.At != Where.Body || f.Holder != from.Id) return 0;
            float m = f.Mass; kg = Math.Min(kg, m);
            float dryF = f.Dry / m; if (dryF > 0) kg = Math.Min(kg, GutRoom(to) / dryF);   // 胃满吞不下
            if (kg <= 0) return 0;
            to.Gulped += kg * dryF;
            float r = kg / m; var q = new float[5];
            for (int e = 0; e < 5; e++) { q[e] = f.Qi[e] * r; f.Qi[e] -= q[e]; }
            float ne = (f.Starch + f.FatE) * r, pro = f.Protein * r, water = f.C[0] * r;
            for (int k = 0; k < Comps.N; k++) { to.Ate[k] += f.C[k] * r; f.C[k] *= 1 - r; }   // 干物离开世界账（养分循环见 1b-3）；水进身体
            if (f.Mass <= 1e-5f) { for (int e = 0; e < 5; e++) { w.AddQi(e, from.Cell, f.Qi[e]); f.Qi[e] = 0; } w.Matter?.Remove(f); }
            Ingest(to, w, q);
            to.Eaten += ne; to.EatenPro += pro;
            Hydrate(to, water, w);
            return kg;
        }

        // 每月代谢：吃够先还亏空再补储备；不够先动储备，耗尽累计亏空；亏空满一个月需要量就饿死
        public static void Metabolize(Body b, WorldField w)
        {
            float need = Need(b) + b.Worked;                         // 动作层额外做功并入当月需要
            float net = b.Eaten + ProteinMonth(b, need) - need;      // 蛋白先满足需要，余下折能（人封顶）
            b.Eaten = 0; b.EatenPro = 0; b.Gulped = 0; b.Worked = 0; b.Milked = 0;
            if (need <= 0) { b.Deficit = 0; return; }
            if (net >= 0) { float pay = Math.Min(b.Deficit, net); b.Deficit -= pay; net -= pay; b.Reserve = Math.Min(ReserveMonths * need, b.Reserve + net); }
            else
            {
                float lack = -net, use = Math.Min(b.Reserve, lack);
                b.Reserve -= use; b.Deficit += lack - use;
                if (b.Deficit >= NeedBase(b)) Die(b, w, "starve");   // 亏空满一个月（未瘦时）的基础需要 ≈ 瘦体烧掉一半：身体蛋白耗去 1/3–1/2 即死（Cahill 2006, Annu Rev Nutr 26:1）
            }
        }

        // 蛋白账：最低需要是对吃进量的约束；吃进的蛋白（周转后）终归氧化供能，人封顶，超出排掉。
        //   质量账：EatenPro = Δ折能 + Δ排掉 + Δ储备 + Δ补回（还亏重建的组织）
        static float ProteinMonth(Body b, float need)
        {
            float pn = ProtNeed(b), avail = b.EatenPro, ox;
            if (pn <= 0) ox = avail;                               // 动物、辟谷：全折能
            else if (avail >= pn)
            {
                float rest = avail - pn;
                float pay = Math.Min(b.ProtDef, rest); b.ProtDef -= pay; rest -= pay; b.ProtRebuilt += pay;
                float store = Math.Clamp(ProtResMonths * pn - b.ProtRes, 0, rest); b.ProtRes += store;
                ox = avail - pay - store;
            }
            else
            {
                float lack = pn - avail, take = Math.Min(b.ProtRes, lack);
                b.ProtRes -= take; b.ProtDef += lack - take; ox = avail + take;   // 动用身体蛋白：也氧化
            }
            float burn = b.Species < 0 ? Math.Min(ox, ProtEnergyMax * need) : ox;
            b.ProtBurned += burn; b.ProtWaste += ox - burn;
            if (b.ProtDef > 0 && pn > 0)
            {
                if (b.Age < 16) b.Stunt = Math.Min(1, b.Stunt + StuntK * b.ProtDef / pn);
                if (b.PregnantAt >= 0) b.FetusLack += b.ProtDef / pn;
            }
            return burn;
        }

        // ---------- 生育、哺乳 ----------
        public static bool Lactating(Body w, long tick) => w.Female && w.Alive && w.LactUntil >= tick;
        public static bool Fertile(Body w, long tick) => w.Female && w.Alive && w.Age >= FertileFrom && w.Age <= w.Life * FertileEnd && w.PregnantAt < 0 && !Lactating(w, tick);

        // 喂奶：奶是母亲身体出的，母亲本月就得多吃这么多；母亲亏空时奶减半；一月合计不过 MilkMax；月月喂就一直有奶
        // 奶里的水：人奶约 0.67 kcal/g ≈ 2.8 MJ/kg（WHO 2002, Complementary feeding）、含水 87.5 %（Jenness 1979）；
        //   kg 按可消化物（16 MJ/kg）记 → 每 kg 约 5.7 kg 奶、5 kg 水。原先喂奶只给能量不给水，吃奶的孩子只能自己去喝
        public const float MilkJPerKg = 2.8e6f, MilkWater = 0.875f;
        public static float Nurse(Body w, Body b, float kg, long tick, WorldField wf = null)
        {
            if (w == null || b == null || w == b || !Lactating(w, tick) || !b.Alive || Dist(w, b) > Reach) return 0;
            kg = Math.Min(kg, MilkMax * (w.Deficit > 0 ? 0.5f : 1) - w.Milked);   // 一月出奶有限
            w.Milked += Math.Max(0, kg);
            if (kg <= 0) return 0;
            float p = MilkProt * kg;   // 奶里的蛋白（同样从母亲账上出）
            b.Eaten += kg - p; w.Eaten -= kg - p; b.EatenPro += p; w.EatenPro -= p;
            float water = kg * Xianxia.Act.Stamina.JPerKg / MilkJPerKg * MilkWater;   // 水从母亲身上出，进孩子身体（多的尿走归海）
            if (wf?.Water != null) { w.WaterLack += water; Hydrate(b, water, wf); }   // 没有水循环的世界（多代搭架）不记水，同 Physio 只在 Env.On 时失水
            w.LactUntil = tick + 1;
            return kg;
        }

        // 同房：一男一女、一格之内；女方能生育时以 ConceiveP 怀上，受孕时按父母遗传定下孩子窍穴（拓宽不遗传）
        public static bool Conceive(Body a, Body b, long tick, Func<double> rng)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive || a.Female == b.Female || Dist(a, b) > Reach) return false;
            var w = a.Female ? a : b; var m = a.Female ? b : a;
            if (!Fertile(w, tick) || m.Age < FertileFrom) return false;
            if (rng() >= ConceiveP) return false;
            w.PregnantAt = tick; w.PregFather = m.Id;
            Meridians.Inherit(w.XueElem, w.XueCap0, m.XueElem, m.XueCap0, w.FetusElem, w.FetusCap0, rng);
            w.FetusDrive = Drive.Mix(w.Drive ?? Drive.Human, m.Drive ?? Drive.Human, rng);
            return true;
        }

        // 怀胎十月在母亲所在处生下婴孩；母亲有 BirthRisk 的风险死于分娩。返回生下的孩子（没到日子为 null）
        public static Body Gestate(Body w, Bodies all, WorldField f, Func<double> rng)
        {
            if (w.PregnantAt < 0 || f.Tick - w.PregnantAt < Gestation) return null;
            w.PregnantAt = -1;
            var c = Born(all, w.X, w.Y, 0, f.Tick, rng, w.FetusElem, w.FetusCap0);
            c.MotherId = w.Id; c.FatherId = w.PregFather;
            if (w.FetusDrive != null) c.Drive = w.FetusDrive;
            c.Stunt = Math.Min(1, 0.1f * w.FetusLack); w.FetusLack = 0;
            // 2b：生产是看得见、听得见的物理变化——婴孩从母亲身上出来（「孩子的 MotherId 是她」这一状态出现）
            if (f.Signals != null) Emit(w, f, new Xianxia.Sense.Signal { Sound = 60, Show = Sense.Organs.Size(c), What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Body, Id = c.Id, Prop = "MotherId", To = w.Id } });
            w.LactUntil = f.Tick + 1;
            if (rng() < BirthRisk) Die(w, f, "childbirth");
            return c;
        }

        // 一个月的身体变化（不含任何选择）：被动吸纳、经脉养伤、衰老寿终、代谢、怀胎、到期誓约。focus 见 Absorb
        public static Body Month(Body b, WorldField f, Bodies all, Func<double> rng, float focus = 1)
        {
            if (!b.Alive) return null;
            Absorb(b, f, 1, focus, rng);
            Heal(b); HealBody(b);
            b.Age += 1f / 12;
            if (b.Species < 0 && b.Age - 1f / 12 < GrowUp) b.Mass = Grown(b.Age);   // 长身体
            if (b.Age >= b.Life) { Die(b, f, "old"); return null; }
            Metabolize(b, f);
            if (!b.Alive) return null;
            CheckOathsDue(b, f.Tick);
            return Gestate(b, all, f, rng);
        }
    }
}
