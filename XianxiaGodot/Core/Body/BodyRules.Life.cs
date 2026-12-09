// 身体规则 · 生理：衰老寿终、饥饱（吃 / 喂 / 哺乳 / 饿死）、受孕（遗传定窍穴）、分娩。
// 食物就是 Matter 里的东西：饱腹看可消化物（糖 + 脂肉，熟了更好消化），所含灵气按服食物理吸（凡人全散回）。
using System;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public const float Reach = 1.5f;              // 一格之内：喂、同房
        public const float ReserveMonths = 1.5f;
        public const float NeedAdult = 12, NeedChild = 6, NeedInfant = 4;   // 每月可消化物 kg
        public const float MilkMax = 4;
        // 肠胃物理：胃装得下的 ∝ 体重，一个月排空次数有限 → 每月最多吞下 GutK × 体重 kg 干食；吞不下的留在世界里，没有「不饿」的意志。
        //   人：极限约 4 kg 杂食/天（约 1/4 干）≈ 1 kg 干/天，60 kg 人 → 0.5 /kg/月
        public const float GutKHuman = 0.5f;
        public static float GutRoom(Body b) => Math.Max(0, b.GutK * b.Mass - b.Gulped);
        public const float ConceiveP = 0.2f, BirthRisk = 0.01f, FertileFrom = 15, FertileEnd = 0.6f;
        public const int Gestation = 10;

        static float Dist(Body a, Body b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        // 辟谷不是境界给的：肉身灵气浓、丹田有积蓄，身体就靠灵气自养，越开发越不需要五谷。
        // 自养份额 = ρ/ρ₁ + 丹田/DanBase；淬到 ρ₁（筑基身体的常态）或丹田凝满即完全不用吃。玩家可用 Bigu 直接关掉饥饿
        public static float SelfSustain(Body b) => Math.Min(1f, b.Rho / Rho1 + b.Dantian / DanBase);
        public static float Need(Body b) => b.Bigu ? 0 : (1 - SelfSustain(b)) * (b.NeedOverride >= 0 ? b.NeedOverride : b.Age < 2 ? NeedInfant : b.Age < 16 ? NeedChild : NeedAdult);
        public static float Weak(Body b) => b.Deficit > 0 ? 0.5f : 1;   // 亏空期间衰弱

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
            float r = kg / m, dig = f.Digestible * r; var q = new float[5];
            for (int e = 0; e < 5; e++) { q[e] = f.Qi[e] * r; f.Qi[e] -= q[e]; }
            for (int k = 0; k < Comps.N; k++) f.C[k] *= 1 - r;   // 吃下去的物质离开世界账（养分循环见 1b-3）
            if (f.Mass <= 1e-5f) { for (int e = 0; e < 5; e++) { w.AddQi(e, from.Cell, f.Qi[e]); f.Qi[e] = 0; } w.Matter?.Remove(f); }
            Ingest(to, w, q);
            to.Eaten += dig;
            return kg;
        }

        // 每月代谢：吃够先还亏空再补储备；不够先动储备，耗尽累计亏空；亏空满一个月需要量就饿死
        public static void Metabolize(Body b, WorldField w)
        {
            float need = Need(b) + b.Worked, net = b.Eaten - need;   // 动作层额外做功并入当月需要
            b.Eaten = 0; b.Gulped = 0; b.Worked = 0;
            if (need <= 0) { b.Deficit = 0; return; }
            if (net >= 0) { float pay = Math.Min(b.Deficit, net); b.Deficit -= pay; net -= pay; b.Reserve = Math.Min(ReserveMonths * need, b.Reserve + net); }
            else
            {
                float lack = -net, use = Math.Min(b.Reserve, lack);
                b.Reserve -= use; b.Deficit += lack - use;
                if (b.Deficit >= need) Die(b, w, "starve");
            }
        }

        // ---------- 生育、哺乳 ----------
        public static bool Lactating(Body w, long tick) => w.Female && w.Alive && w.LactUntil >= tick;
        public static bool Fertile(Body w, long tick) => w.Female && w.Alive && w.Age >= FertileFrom && w.Age <= w.Life * FertileEnd && w.PregnantAt < 0 && !Lactating(w, tick);

        // 喂奶：奶是母亲身体出的，母亲本月就得多吃这么多；母亲亏空时奶减半；月月喂就一直有奶
        public static float Nurse(Body w, Body b, float kg, long tick)
        {
            if (w == null || b == null || w == b || !Lactating(w, tick) || !b.Alive || Dist(w, b) > Reach) return 0;
            kg = Math.Min(kg, MilkMax * (w.Deficit > 0 ? 0.5f : 1));
            if (kg <= 0) return 0;
            b.Eaten += kg; w.Eaten -= kg;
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
            Heal(b);
            b.Age += 1f / 12;
            if (b.Age >= b.Life) { Die(b, f, "old"); return null; }
            Metabolize(b, f);
            if (!b.Alive) return null;
            CheckOathsDue(b, f.Tick);
            return Gestate(b, all, f, rng);
        }
    }
}
