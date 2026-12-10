// 身体规则 · 生理：衰老寿终、饥饱（吃 / 喂 / 哺乳 / 饿死）、长身体、受孕（遗传定窍穴）、分娩。
//   统一身体（2026-12-11）：所有物种（含人）同一套式子，物种之差只在 Xianxia.Life.Species 的数据里（Species.Of(b) 查表）。
//   质量账：身体的有机干物 = Mass × 干比 ×（1 − 矿物）记进 Biota.DryTotal；身体的水 = Mass ×（1 − 干比）− WaterLack 记进水账。
//   吃：化掉的干物当月即呼出（Respired、养分回土），化不了的随粪落地成枯物；长身体从呼出账扣回（同植物、同原 Beast.Month）。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Sp = Xianxia.Life.Species;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public const float Reach = 1.5f;              // 一格之内：喂、同房
        public const float ReserveMonths = 1.5f, NewbornReserve = 0.1f;
        static Sp S(Body b) => Sp.Of(b);
        // 生长曲线（一切物种同式）：出生重 → 成体重，到长成年龄线性长足（原人、兽两式本就同形，只差参数）
        public static float MassAt(Sp sp, float age) => sp.Birth + (sp.Adult - sp.Birth) * Math.Clamp(age / sp.MatureYr, 0, 1);
        public static float Grown(float age) => MassAt(Sp.Human, age);
        public static float DryFrac(Body b) => S(b).DryFrac;
        public static float OrgDry(Body b) => b.Mass * S(b).DryFrac * (1 - S(b).Mineral);   // 身体里的有机干物 kg（矿物不进干物账）
        public static float BodyWater(Body b) => b.Mass * (1 - S(b).DryFrac) - b.WaterLack;            // 身体里的水 kg
        // 基础代谢（一切物种同式）：BasalK × M^0.75 W（恒温 Kleiber 1961；变温 Hemmingsen 1960），折成每月可消化物 kg（16 MJ/kg）。
        //   60 kg 人 = 3.39 × 21.6 = 73 W ≈ 12 kg/月（即原 NeedAdult）；原人按年龄三档表、兽按 MaintK × M^0.75 × 冷热倍数 两套 → 一式；冷由 Physio 的发抖另记
        public static float BasalW(Body b) => S(b).BasalK * MathF.Pow(Math.Max(1e-4f, b.Mass), 0.75f);
        public static float BasalMonth(Sp sp, float mass) => sp.BasalK * MathF.Pow(Math.Max(1e-4f, mass), 0.75f) * (float)Xianxia.Act.Clock.Month / Xianxia.Act.Stamina.JPerKg;
        public static float NeedAdult => BasalMonth(Sp.Human, Sp.Human.Adult);
        // 一顿：胃一次装得下的（湿重）。成人胃常态容量约 1 L（Geliebter 1988，饱胀上限 ~1.5 L），按体重比例；密度按 1 kg/L
        public const float StomachLPer70 = 1.0f;
        public static float MealKg(Body b) => StomachLPer70 * b.Mass / 70;
        // 采食的体量：自由采食量 ∝ 代谢体重 M^0.75（NRC；Illius & Gordon 1991 食草兽），以成体定标 → 成体同原「× 体重」，幼小的按 M^0.75 吃得多些
        public static float IntakeMass(Body b) => IntakeMass(S(b), b.Mass);
        public static float IntakeMass(Sp sp, float m) => MathF.Pow(sp.Adult, 0.25f) * MathF.Pow(Math.Max(1e-4f, m), 0.75f);
        public static float GutRoom(Body b) => Math.Max(0, b.GutK * IntakeMass(b) - b.Gulped);
        public static float FertileFrom => Sp.Human.FertileYr;
        // 蛋白最低量：成人 0.8 g/kg/天（WHO/FAO 2007）× 60 kg ≈ 1.44 kg/月；内源氮损失 ∝ 基础代谢（Smuts 1935，约 2 mg N / 基础 kcal）→ 一切物种按 M^0.75 同式
        //   （60 kg 定标：1.44 / 60^0.75 = 0.0668 kg·kg^-0.75/月；5 kg 婴儿 → 0.22 kg/月 ≈ IOM 9 g/天；31 kg 孩子 → 0.88 ≈ 原 0.7 成人）。
        //   怀孕：人 +25 g/天 ≈ 0.75 kg/月（IOM 2005，含胎儿、胎盘、母体组织沉积，利用率 0.43）；按「每 kg 初生重、每孕月」折到各物种：0.75 × 9 / 3.5 = 1.93；
        //   有伤：+0.5 g/kg/天 = 0.015 kg/kg/月
        public const float ProtK = 0.0668f, PregProtPerKg = 0.75f * 9 / 3.5f, ProtWoundK = 0.015f, ProtResMonths = 1;
        public const float StuntK = 0.1f;
        public static float ProtNeedOf(Sp sp, float mass) => ProtK * MathF.Pow(Math.Max(1e-4f, mass), 0.75f);
        public static float ProtNeedOf(float age) => ProtNeedOf(Sp.Human, Grown(age));
        public static float ProtNeed(Body b)
        {
            if (b.Bigu) return 0;
            var sp = S(b);
            float n = ProtK * MathF.Pow(Math.Max(1e-4f, b.Mass), 0.75f) * (1 - SelfSustain(b));
            if (b.PregnantAt >= 0) n += sp.Litter * sp.Birth * PregProtPerKg / Math.Max(1, sp.Gestation);
            if (b.Wound + b.Bruise > 0) n += ProtWoundK * b.Mass;
            return n;
        }

        static float Dist(Body a, Body b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        // 辟谷不是境界给的：肉身灵气浓、丹田有积蓄，身体就靠灵气自养，越开发越不需要五谷。
        // 自养份额 = ρ/ρ₁ + 丹田/DanBase；淬到 ρ₁（筑基身体的常态）或丹田凝满即完全不用吃。玩家可用 Bigu 直接关掉饥饿
        public static float SelfSustain(Body b) => Math.Min(1f, b.Rho / Rho1 + b.Dantian / DanBase);
        // 代谢水：每烧 1 kg 糖当量生水约 0.55 kg（糖 0.56、脂 1.07 g/g ≈ 每糖当量 0.48、蛋白 0.41；Schmidt-Nielsen 1964 Desert Animals）
        public const float MetWater = 0.55f;
        public static float NeedBase(Body b) => b.Bigu ? 0 : (1 - SelfSustain(b)) * BasalMonth(S(b), b.Mass);
        // 饿瘦了：储备（脂）吃完后亏空由瘦体（肌肉等）烧出来。瘦体能量密度约 7.6 MJ/kg（Hall 2008, Int J Obes 32:573），
        //   瘦体约占体重 80 %（成人体脂 15–20 %，Gallagher 2000）。基础代谢 ∝ 瘦体（Keys 1950 明尼苏达饥饿实验：BMR 降 39 %），
        //   肌力 ∝ 肌量（同实验：体重 −24 % 时握力、背力降 20–30 %）。原式亏空一出现力气就减半、需要量不变 → 越饿越抖不动、越抖越亏
        public const float LeanJPerKg = 7.6e6f, LeanFrac = 0.8f;
        public static float LeanLeft(Body b)
        {
            if (b.Deficit <= 0) return 1;
            return Math.Clamp(1 - b.Deficit * Xianxia.Act.Stamina.JPerKg / LeanJPerKg / (LeanFrac * Math.Max(1e-3f, b.Mass)), 0, 1);
        }
        public static float Need(Body b) => NeedBase(b) * LeanLeft(b);
        // 失水：最大肌力随失水比例小幅下降——失水 3–4 % 体重时力量约 −2 %（Judelson 2007 综述，Sports Med 37:907）→ 每 1 % 失水约 −0.6 %。
        public static float Weak(Body b) => LeanLeft(b) * Math.Max(0, 1 - 0.6f * b.WaterLack / Math.Max(1e-3f, b.Mass));

        // ---------- 消化（一切物种同式）：每成分化掉的比例 = 物种消化率，熟了补足余下的（生淀粉人化一半、熟了全化：Matter.Cook） ----------
        public static float DigK(Sp sp, int c, float cook)
        {
            float d = c == (int)Comp.Fiber ? sp.DigFiber : c == (int)Comp.Sugar ? sp.DigSugar : c == (int)Comp.Fat ? sp.DigFat : c == (int)Comp.Protein ? sp.DigProtein : 0;
            return d <= 0 ? 0 : d + (1 - d) * cook;
        }
        public static bool CanEatSolid(Body b) => b.Age >= S(b).SolidYr;
        // 一件东西对这身体：可得能量（糖当量 kg，不含蛋白）、可消化蛋白 kg、化掉的干物 kg（每 kg 东西）
        public static (float e, float pro, float dry) Digest(Sp sp, Thing f)
        {
            float e = 0, pro = 0, dry = 0; float ck = f.Cook;
            for (int c = 1; c < Comps.N; c++)
            {
                float k = DigK(sp, c, ck); if (k <= 0 || f.C[c] <= 0) continue;
                float d = f.C[c] * k; dry += d;
                if (c == (int)Comp.Protein) pro += d; else e += c == (int)Comp.Fat ? Comps.FatK * d : d;
            }
            return (e, pro, dry);
        }

        // 自己吃（还不能吃干食的吃不了）。kg：吃下多少（整样东西按比例）。返回吃下的 kg
        public static float Eat(Body b, Thing food, float kg, WorldField w) => !CanEatSolid(b) ? 0 : Into(b, b, food, kg, w);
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
            var (ne, pro, dig) = Digest(S(to), f); ne *= r; pro *= r; dig *= r;
            float water = f.C[0] * r, organic = 0;
            foreach (int k in Comps.Organic) organic += f.C[k] * r;
            organic += f.C[(int)Comp.Humus] * r;   // 吞下的腐殖（干物账里有）化不了，随粪成枯物；原式漏记 → 干物账亏
            for (int k = 0; k < Comps.N; k++) { to.Ate[k] += f.C[k] * r; f.C[k] *= 1 - r; }
            if (f.Mass <= 1e-5f) { for (int e = 0; e < 5; e++) { w.AddQi(e, from.Cell, f.Qi[e]); f.Qi[e] = 0; } w.Matter?.Remove(f); }
            Ingest(to, w, q);
            Excrete(to, w, dig, organic - dig);
            to.Eaten += ne; to.EatenPro += pro;
            Hydrate(to, water, w);
            return kg;
        }
        // 吃下的干物去向：化掉的当月呼出（养分回所在格土里），化不了的随粪落成所在格的枯物
        public static void Excrete(Body b, WorldField w, float digested, float undigested)
        {
            var L = w?.Biota; if (L == null) return;
            int c = b.Cell;
            L.Respired += digested; L.Nut[c] += Xianxia.Life.Biota.NutK * digested;
            if (undigested > 0) L.Lit[c] += undigested;
        }

        // 每月代谢：吃够先还亏空，再长身体（没长到该有的身量），余下补储备；不够先动储备，耗尽累计亏空；亏空满一个月需要量就饿死
        public static void Metabolize(Body b, WorldField w)
        {
            var L = w?.Biota; int c = b.Cell;
            var (g, starve) = MetabolizeCore(b, L != null ? Math.Max(0, L.Nut[c] / Xianxia.Life.Biota.NutK) : float.MaxValue);
            if (w?.Water != null) { w.Water.Sea += b.MetOut / 1000; w.Water.MetMade += b.MetMade / 1000; }   // 代谢水：多的尿归海；生出的总量记账
            if (L != null && g > 0) { L.Respired -= g; L.Nut[c] -= Xianxia.Life.Biota.NutK * g; }   // 新组织的有机干物从呼出账扣回、养分从所在格扣回
            if (starve) Die(b, w, "starve");   // 亏空满一个月（未瘦时）的基础需要 ≈ 瘦体烧掉一半：身体蛋白耗去 1/3–1/2 即死（Cahill 2006, Annu Rev Nutr 26:1）
        }
        // 代谢的身体部分（不碰世界）：返回长成的有机干物 kg（由调用方记账）、是否饿死。nutMax：所在格养分够长多少干物
        public static (float grown, bool starve) MetabolizeCore(Body b, float nutMax)
        {
            float need = Need(b) + b.Worked;                         // 动作层额外做功并入当月需要
            float net = b.Eaten + ProteinMonth(b, need) - need;      // 蛋白先满足需要，余下折能（按物种封顶）
            b.MetMade = MetWater * need; float mu = Math.Min(b.MetMade, b.WaterLack); b.WaterLack -= mu; b.MetOut = b.MetMade - mu;   // 代谢水：烧掉的养分氧化生水（多的随尿走，同 Hydrate；归海由 Metabolize 记账）
            b.Eaten = 0; b.EatenPro = 0; b.Gulped = 0; b.Worked = 0; b.Milked = 0;
            if (need <= 0) { b.Deficit = 0; return (0, false); }
            float g = 0;
            if (net >= 0)
            {
                float pay = Math.Min(b.Deficit, net); b.Deficit -= pay; net -= pay;
                g = Grow(b, net, nutMax); net -= g / Xianxia.Life.Biota.GrowEff;
                b.Reserve = Math.Min(ReserveMonths * need, b.Reserve + net);
                return (g, false);
            }
            float lack = -net, use = Math.Min(b.Reserve, lack);
            b.Reserve -= use; b.Deficit += lack - use;
            return (0, b.Deficit >= NeedBase(b));
        }
        // 长身体：余下的能（糖当量 kg）按合成效率 GrowEff（ARC 1980，0.5）长成新组织，长到生长曲线为止（缺蛋白的发育差 Stunt 只减力气，见 Stamina.Fmax）。
        //   新组织的水要喝来（WaterLack 增）。返回长成的有机干物 kg
        public static float Grow(Body b, float energy, float nutMax = float.MaxValue)
        {
            var sp = S(b); float target = MassAt(sp, b.Age);
            if (energy <= 0 || b.Mass >= target) return 0;
            float k = sp.DryFrac * (1 - sp.Mineral);   // 每 kg 湿组织的有机干物
            float g = Math.Min(Math.Min(energy * Xianxia.Life.Biota.GrowEff, (target - b.Mass) * k), nutMax);
            if (g <= 0) return 0;
            float wet = g / k; b.Mass += wet; b.WaterLack += wet * (1 - sp.DryFrac);
            return g;
        }

        // 长到下个月该有的身量还要多少能（糖当量 kg）：没长成的身体的胃口里有这一份
        public static float GrowWant(Body b)
        {
            var sp = S(b); float dm = MassAt(sp, b.Age + 1f / 12) - b.Mass;
            return dm <= 0 ? 0 : dm * sp.DryFrac * (1 - sp.Mineral) / Xianxia.Life.Biota.GrowEff;
        }

        // 蛋白账：最低需要是对吃进量的约束；吃进的蛋白（周转后）终归氧化供能，按物种封顶（肝合成尿素上限），超出排掉。
        public static float ProteinMonth(Body b, float need)
        {
            float pn = ProtNeed(b), avail = b.EatenPro, ox;
            if (pn <= 0) ox = avail;                               // 辟谷：全折能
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
            float burn = Math.Min(ox, S(b).ProtBurnMax * need);
            b.ProtBurned += burn; b.ProtWaste += ox - burn;
            if (b.ProtDef > 0 && pn > 0)
            {
                if (b.Age < S(b).MatureYr) b.Stunt = Math.Min(1, b.Stunt + StuntK * b.ProtDef / pn);
                if (b.PregnantAt >= 0) b.FetusLack += b.ProtDef / pn;
            }
            return burn;
        }

        // ---------- 生育、哺乳 ----------
        public static bool Lactating(Body w, long tick) => w.Female && w.Alive && w.LactUntil >= tick;
        static int MonthOf(long tick) => (int)(((tick % 12) + 12) % 12) + 1;
        public static bool Fertile(Body w, long tick)
        {
            var sp = S(w); int mo = MonthOf(tick);
            return w.Female && w.Alive && w.Age >= sp.FertileYr && w.Age <= w.Life * sp.ReproEnd && w.PregnantAt < 0 && !Lactating(w, tick) && mo >= sp.SeasonFrom && mo <= sp.SeasonTo;
        }

        // 一月最多出奶（糖当量 kg）：泌乳高峰 MilkK × 基础代谢（人 0.33 × 12 ≈ 4 kg，即原 MilkMax）
        public static float MilkMax(Body w) => S(w).MilkK * BasalMonth(S(w), w.Mass);
        // 喂奶：奶是母亲身体出的，母亲本月就得多吃这么多；母亲亏空时奶减半；月月喂就一直有奶
        // 奶里的水：每 kg（糖当量）奶能 = 16 MJ ÷ 物种奶的能量密度 kg 奶，× 含水（Species.MilkMJ、MilkWater）
        public static float MilkWaterPer(Sp sp) => Xianxia.Act.Stamina.JPerKg / (sp.MilkMJ * 1e6f) * sp.MilkWater;
        public static float Nurse(Body w, Body b, float kg, long tick, WorldField wf = null)
        {
            if (w == null || b == null || w == b || !Lactating(w, tick) || !b.Alive || Dist(w, b) > Reach) return 0;
            kg = Math.Min(kg, MilkMax(w) * (w.Deficit > 0 ? 0.5f : 1) - w.Milked);   // 一月出奶有限
            w.Milked += Math.Max(0, kg);
            if (kg <= 0) return 0;
            float p = S(w).MilkProt * kg;   // 奶里的蛋白（同样从母亲账上出）
            b.Eaten += kg - p; w.Eaten -= kg - p; b.EatenPro += p; w.EatenPro -= p;
            float water = kg * MilkWaterPer(S(w));   // 水从母亲身上出，进孩子身体（多的尿走归海）
            w.WaterLack += water; Hydrate(b, water, wf);
            w.LactUntil = tick + 1;
            return kg;
        }

        // 同房：同种、一雄一雌、一格之内；雌方在发情期、能生育时按物种的怀上概率受孕，受孕时按父母遗传定下孩子窍穴（拓宽不遗传）
        public static bool Conceive(Body a, Body b, long tick, Func<double> rng)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive || a.Species != b.Species || a.Female == b.Female || Dist(a, b) > Reach) return false;
            var w = a.Female ? a : b; var m = a.Female ? b : a;
            if (!Fertile(w, tick) || m.Age < S(m).FertileYr) return false;
            if (rng() >= S(w).ConceiveP) return false;
            w.PregnantAt = tick; w.PregFather = m.Id;
            Meridians.Inherit(w.XueElem, w.XueCap0, m.XueElem, m.XueCap0, w.FetusElem, w.FetusCap0, rng);
            w.FetusDrive = w.Drive != null ? Drive.Mix(w.Drive, m.Drive ?? w.Drive, rng) : null;
            return true;
        }

        // 孕期满在母亲所在处生下一窝（窝数按物种平均，小数按概率取整）；初生的身量从母亲身上出（干物、水随走：质量守恒）。
        //   母亲有 BirthRisk 的风险死于分娩（人：前工业时代产妇死亡率约 1 %，Loudon 1992）。返回生下的第一个（没到日子为 null；同窝的都已登记进 all）
        public const float BirthRisk = 0.01f;
        public static Body Gestate(Body w, Bodies all, WorldField f, Func<double> rng)
        {
            var sp = S(w);
            if (w.PregnantAt < 0 || f.Tick - w.PregnantAt < Math.Max(1, (int)MathF.Round(sp.Gestation))) return null;
            w.PregnantAt = -1;
            int n = (int)sp.Litter + (rng() < sp.Litter - (int)sp.Litter ? 1 : 0);
            Body first = null;
            for (int k = 0; k < n && w.Mass > 2 * sp.Birth; k++)   // 质量守恒：崽的身量从母亲身上出，出不了超过她自身的
            {
                var c = Born(all, w.X, w.Y, 0, f.Tick, rng, w.FetusElem, w.FetusCap0, w.Species);
                w.Mass -= c.Mass;
                c.MotherId = w.Id; c.FatherId = w.PregFather;
                c.Drive = w.FetusDrive != null ? (float[])w.FetusDrive.Clone() : w.Drive != null ? (float[])w.Drive.Clone() : null;
                c.Stunt = Math.Min(1, 0.1f * w.FetusLack);
                // 2b：生产是看得见、听得见的物理变化——婴孩从母亲身上出来（「孩子的 MotherId 是她」这一状态出现）
                if (f.Signals != null) Emit(w, f, new Xianxia.Sense.Signal { Sound = 60, Show = Sense.Organs.Size(c), What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Body, Id = c.Id, Prop = "MotherId", To = w.Id } });
                first ??= c;
            }
            w.FetusLack = 0;
            if (sp.Lactates) w.LactUntil = f.Tick + 1;
            if (rng() < BirthRisk) Die(w, f, "childbirth");
            return first;
        }

        // 一个月的身体变化（不含任何选择）：被动吸纳、经脉养伤、衰老寿终、代谢（含长身体）、怀胎、到期誓约。focus 见 Absorb
        public static Body Month(Body b, WorldField f, Bodies all, Func<double> rng, float focus = 1)
        {
            if (!b.Alive) return null;
            Absorb(b, f, 1, focus, rng);
            Heal(b); HealBody(b);
            b.Age += 1f / 12;
            if (b.Age >= b.Life) { Die(b, f, "old"); return null; }
            Metabolize(b, f);
            if (!b.Alive) return null;
            CheckOathsDue(b, f.Tick);
            return Gestate(b, all, f, rng);
        }

        // 死了：身体变成一样东西（尸体），放在所在处：有机干物按物种身体配比、矿物、水（身体里实有的水）随走
        public static Thing Corpse(Body b, WorldField w)
        {
            if (b.Mass <= 0 || w?.Matter == null) return null;
            var sp = S(b); float dry = b.Mass * sp.DryFrac, org = dry * (1 - sp.Mineral), water = Math.Max(0, BodyWater(b));
            float tot = sp.Fiber + sp.Sugar + sp.Fat + sp.Protein; if (tot <= 0) tot = 1;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            var t = w.Matter.Make(fx, fy, (Comp.Fiber, org * sp.Fiber / tot), (Comp.Sugar, org * sp.Sugar / tot), (Comp.Fat, org * sp.Fat / tot), (Comp.Protein, org * sp.Protein / tot), (Comp.Mineral, dry * sp.Mineral), (Comp.Water, water));
            b.Mass = 0; b.WaterLack = 0;
            return t;
        }
    }
}
