// 预测别人：熟人看印象里他在相似情境的频率；生人当他也趋利避害、用我看得到的他替他算一遍。
//   深 1：替他算时他不再替我算（我在他眼里是个生人，按先验），故不递归
using System;
using Xianxia.Act;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Sense;

namespace Xianxia.Volition
{
    public static class Others
    {
        public const float Known = 4;              // 机会数到此，印象与替算各半
        public static float Win(float a, float b) => a + b <= 0 ? 0.5f : a * a / (a * a + b * b);

        // who 对我做 e 的概率。熟人（印象机会多）看印象；生人先看物种印象，再替他算一遍（sim < 0 = 按害处替算）
        //   loss：他因我此举失去的（死亡当量；0 = 我不碰他）
        public static float Expect(Will me, int who, Effect e, bool others, bool meWeaker, long tick, float loss = 0, float sim = -1)
        {
            int key = who; var imp = me.M.Of(who);
            if (imp == null) { key = Mind.KindKey(me.KindOf(who)); imp = me.M.Of(key); }
            float n = 0; if (imp != null) foreach (var c in imp.Chances) n += c;
            float k = n / (n + Known);
            if (sim < 0) sim = e == Effect.Harm ? SimHarm(me, who, loss) : Mind.PriorP;
            return k * me.M.Predict(key, e, others, meWeaker) + (1 - k) * sim;
        }

        // 替他算：他的回应 {让, 反手打}；用我的权重、同一死亡当量；软取最大得「打」的概率
        public static float SimHarm(Will me, int who, float loss)
        {
            var his = Seen(me, who);
            float pw = Win(his.F, Stamina.Fmax(me.B)), cost = me.P.HarmCost;
            float yield = -loss, fight = -(1 - pw) * (loss + cost);
            return Soft(me.P, fight, yield);
        }
        // 要他命的（猎）：他挨了一下的回应 {让, 还手, 走开}。走开：已挨的那下够致死（dose ≥ 1）就照样死，不够就逃掉（走开的物理见 Threats.flee，
        //   人兽步速相同 Verbs.WalkV，追不上）。返回「走开」的概率（用我的权重替他算，同 SimHarm）
        public static float Flee(Will me, int who, float loss, float dose)
        {
            var his = Seen(me, who);
            float pw = Win(his.F, Stamina.Fmax(me.B)), cost = me.P.HarmCost;
            float stay = Math.Max(-loss, -(1 - pw) * (loss + cost)), go = -loss * Math.Min(1, dose);
            return Soft(me.P, go, stay);
        }
        // 两样里选前一样的概率
        public static float Soft(WillParams P, float a, float b)
        {
            float t = Predict.Temp(P, Math.Max(Math.Abs(a), Math.Abs(b)));
            return 1 / (1 + MathF.Exp(Math.Clamp((b - a) / t, -60, 60)));
        }

        // 他失去一件（按我看到的他、我记得他身上有的）值多少
        public static float LossOf(Will me, int who, Lot lot)
        {
            var his = Seen(me, who); var st = me.StockOf(who);
            var after = st.FindAll(x => x.Id != lot.Id || lot.Id == 0);
            if (after.Count == st.Count) st.Add(lot);
            return me.Gain(his, after, st, lot.Keep);
        }

        // 方案的外来伤害（死亡当量）：对人用力 → 他反手 × 我打不过的概率；旁人各一份名声损失（按我自己记人的式）
        public static float Danger(Will me, Plan p, Vital now, long tick)
        {
            if (p.Other == 0) return 0;
            bool force = false;
            foreach (var a in p.Acts) if (a.Other != null && (a.Verb == Verb.Force && (a.Push.Mode == Mode.Pull || a.Push.Mode == Mode.Strike) || a.Verb == Verb.Throw)) { force = true; break; }
            if (!force) return 0;
            var his = Seen(me, p.Other); float mine = now.F * p.Arm, win = Win(mine, his.F);
            int seen = me.Witnesses(p.Other, tick);
            float loss = p.Kill ? 1 : LossOf(me, p.Other, p.Get);
            float hit = SimHarm(me, p.Other, loss);
            if (p.Kill) hit *= 1 - Flee(me, p.Other, loss, p.Dose);   // 要他命的：他多半走开，不还手   // 他被我这样对待时怎么回应：替他算（印象是平常时候伤人的频率，不是挨打时还手的频率）
            return hit * (1 - win) * me.P.HarmCost + seen * me.P.HarmCost * me.P.Horizon / (Mind.PriorN + 2) + Avenge(me, p.Other, loss, mine, tick);
        }
        // 苦主的血亲（我记得的、还活着的）：他们失去的是 亲缘 × 苦主所失；各自替他算一遍「让 / 找我算账」（同 SimHarm，用他们的损失），
        //   找上来的 × 我打不过他的概率 × 挨打。不另设规则：就是把「别人也趋利避害、也看重血亲」用在苦主的亲人身上
        public static float Avenge(Will me, int victim, float loss, float mine, long tick)
        {
            float d = 0;
            foreach (var (id, r) in me.KinOf(victim))
            {
                var his = Seen(me, id); float pw = Win(his.F, mine), l = r * loss;
                float fight = Soft(me.P, -(1 - pw) * (l + me.P.HarmCost), -l);   // 同 SimHarm：让 = 再失一回，打 = 打输了照失还挨打
                d += fight * (1 - Win(mine, his.F)) * me.P.HarmCost;
            }
            // 不知道他爹娘是谁 ≠ 他没有爹娘：未长成的（GrowUp 岁前离不开养他的人）爹娘按在世算，身量按我所见的一般大人（同 Seen 的缺省）
            //   「未长成」「一般大人」按他那一种（鹿 2 岁长成、成年 80 kg）；原先一律按人的 GrowUp 16 岁 → 3 岁的成年鹿也当有爹娘来报仇
            int kind = me.KindOf(victim); var vsp = kind >= 0 && kind < Xianxia.Life.Species.All.Length ? Xianxia.Life.Species.All[kind] : null;
            float grow = vsp != null ? vsp.MatureYr : BodyRules.GrowUp, adult = vsp != null ? vsp.Adult : me.B.Mass;
            if (me.M.Get(Subject.Body, victim, "Age")?.Value is int age && age < grow)
                foreach (var prop in new[] { "MotherId", "FatherId" })
                {
                    if (me.M.Get(Subject.Body, victim, prop) != null) continue;
                    float hf = Stamina.F0 * MathF.Pow(adult / 60, 2f / 3), pw = Win(hf, mine), l = 0.5f * loss;
                    float fight = Soft(me.P, -(1 - pw) * (l + me.P.HarmCost), -l);
                    d += fight * (1 - Win(mine, hf)) * me.P.HarmCost;
                }
            return d;
        }

        // 记得他开过几窍（修为看不见；只有探查、听说才知道）→ 0..1
        public static float Cultivated(Will me, int who) => me.M.Get(Subject.Body, who, "Realm")?.Value is int r ? Math.Min(1, (r + 1) / 4f) : 0;

        // 看得出的身量：记得的 Mass；没记就当跟我一般大
        public static float MassOf(Will me, int who) => me.M.Get(Subject.Body, who, "Mass")?.Value is float m && m > 0 ? m : me.B.Mass;

        // 我看到的他：物种、身量、年纪 → 估他的 Vital。不知他饿不饿：当他刚够一月
        public static Vital Seen(Will me, int who) => me.SeenOf(who);
        internal static Vital See(Will me, int who)
        {
            int kind = me.KindOf(who); float mass = MassOf(me, who);
            var v = new Vital();
            int age = me.M.Get(Subject.Body, who, "Age")?.Value is int a ? a : (int)me.B.Age;
            if (kind >= 0 && kind < Xianxia.Life.Species.All.Length)
            {
                var sp = Xianxia.Life.Species.All[kind];
                v.N = sp.MaintK * MathF.Pow(mass, 0.75f); v.L = sp.LifeYr; v.A = Math.Min(age, sp.LifeYr * 0.5f);
                v.F = Stamina.F0 * MathF.Pow(mass / 60, 2f / 3);
            }
            else
            {
                v.N = age < 2 ? BodyRules.NeedInfant : age < 16 ? BodyRules.NeedChild : BodyRules.NeedAdult;
                v.L = me.B.Life > 0 ? me.B.Life : 70; v.A = age;
                v.F = Stamina.F0 * MathF.Pow(mass / 60, 2f / 3) * (age < 14 || age > 60 ? 0.5f : 1);
                v.Pn = BodyRules.ProtNeedOf(age); v.Pr = v.Pn;   // 当他蛋白也刚够一月
            }
            v.R = v.N; v.Tc = 37;
            if (me.M.Get(Subject.Body, who, "Cry")?.Tick >= me.Tick) v.R = 0;   // 这会儿在哭：当他已没了储备
            if (me.M.Get(Subject.Body, who, "Ate") is Fact af && af.Tick >= me.Tick && af.Value is float ate) v.R += ate;   // 本月见他吃了的
            return v;
        }
    }
}
