// 世界模拟 · 身体：灵气进出体内的工具函数、身死散灵
// （淬体、凝丹见任务 4；饥饱见任务 9；生育见任务 10，都加在本文件）
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float BodyMass = 60;   // 肉身浓度 ρ = Body / BodyMass

        // 按存量比例从五份灵气里取出 q；返回各属性取出多少
        public float[] DrawQi(Agent a, float q)
        {
            var d = new float[5];
            float tot = a.Qi;
            if (tot <= 0 || q <= 0) return d;
            float f = Math.Min(1, q / tot);
            for (int e = 0; e < 5; e++) { d[e] = a.QiE[e] * f; a.QiE[e] -= d[e]; }
            return d;
        }
        // 一份分属性的灵气散回此人脚下
        public void Deposit(Agent a, float[] q) { int cx = (int)a.X, cy = (int)a.Y; for (int e = 0; e < 5; e++) Field.Deposit(cx, cy, (Element)e, q[e]); }
        // 五份存量各散掉 frac，回到脚下
        public void LoseQi(Agent a, float frac) => Deposit(a, DrawQi(a, a.Qi * frac));
        // 存进某属性，最多存到该属性已开容量；返回存不下的
        public float AddQi(Agent a, int e, float q)
        {
            float put = Math.Min(Math.Max(0, a.CapOf(e) - a.QiE[e]), Math.Max(0, q));
            a.QiE[e] += put;
            return q - put;
        }
        // 服下所含灵气（设计稿 1.8）：每属性吸进 = 所含 × 吸纳效率（封顶 1）× mult，且不超过存量空位；吸不进的散回脚下。返回吸进的总量
        public float Ingest(Agent a, float[] q, float mult = 1)
        {
            int cx = (int)a.X, cy = (int)a.Y; float got = 0;
            for (int e = 0; e < 5; e++)
            {
                float want = q[e] * Math.Min(1f, a.Eff[e]) * mult;
                float take = Math.Max(0, Math.Min(want, a.CapOf(e) - a.QiE[e]));
                a.QiE[e] += take; got += take;
                Field.Deposit(cx, cy, (Element)e, q[e] - take);
            }
            return got;
        }
        // 体内所有灵气：存量 + 未开窍穴里灌进的 + 肉身 + 丹田 + 金丹
        public static float BodyQi(Agent a)
        {
            float s = a.Qi + a.Body + a.Dantian + a.Core;
            foreach (var v in a.XueFill) s += v;
            return s;
        }
        // 不分属性的灵气（肉身、丹田、金丹、法宝里的）散回脚下：按已开容量的属性比例分；没开过窍按天生容量；凡人五行均分
        public void DepositSpread(Agent a, float amount)
        {
            if (amount <= 0) return;
            int cx = (int)a.X, cy = (int)a.Y;
            var w = new float[5]; float ws = 0;
            for (int e = 0; e < 5; e++) { w[e] = a.CapOf(e); ws += w[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { w[e] = a.InnateCap(e); ws += w[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { w[e] = 1; ws += 1; }
            for (int e = 0; e < 5; e++) Field.Deposit(cx, cy, (Element)e, amount * w[e] / ws);
        }
        // 身死：一身灵气散回天地
        void ReleaseBody(Agent a)
        {
            int cx = (int)a.X, cy = (int)a.Y;
            for (int e = 0; e < 5; e++) { Field.Deposit(cx, cy, (Element)e, a.QiE[e]); a.QiE[e] = 0; }
            float stray = 0;
            for (int i = 0; i < Xue; i++) if (a.XueFill[i] > 0) { if (a.XueElem[i] >= 0) Field.Deposit(cx, cy, (Element)a.XueElem[i], a.XueFill[i]); else stray += a.XueFill[i]; a.XueFill[i] = 0; }
            DepositSpread(a, a.Body + a.Dantian + a.Core + stray);
            a.Body = a.Dantian = a.Core = 0;
        }

        // ---------- 淬体、凝丹 ----------
        public const float DanLoss = 0.10f;

        // 淬体：按存量比例取 q 灵气打进肉身；进得去的比例 = 1/(1+ρ)（越浓越难，不设硬上限），其余散回脚下。返回打进去的量
        public float Temper(Agent a, float q)
        {
            var d = DrawQi(a, q);
            float tot = 0; foreach (var v in d) tot += v;
            float f = 1 / (1 + a.Rho), inb = tot * f;
            a.Body += inb;
            for (int e = 0; e < 5; e++) d[e] *= 1 - f;
            Deposit(a, d);
            return inb;
        }

        // 凝丹（筑基以后）：按存量比例取 q 灵气注入丹田；筑基期凝在丹田（Dantian），结丹以后金丹变大（Core）。只进不出，一成散回脚下。返回凝住的量
        public float Condense(Agent a, float q)
        {
            if (a.Realm < 1) return 0;
            var d = DrawQi(a, q);
            float tot = 0; foreach (var v in d) tot += v;
            float keep = tot * (1 - DanLoss);
            if (a.Realm == 1) a.Dantian += keep; else a.Core += keep;
            for (int e = 0; e < 5; e++) d[e] *= DanLoss;
            Deposit(a, d);
            return keep;
        }

        // ---------- 冲关：什么时候冲由人自己决定（阶段 3），这里只管冲了会怎样 ----------
        public const float Z = 100;                 // 筑基所需的已开窍穴容量合计
        public const float Rho1 = 2, Rho2 = 6;      // 结丹、结婴成功率到顶时的肉身浓度
        public enum BreakResult { NotReady, Success, Failed, Died }

        public bool BreakReady(Agent a) => a.Realm switch
        {
            0 => a.Opened > 0 && a.CapSum >= Z && a.Qi >= a.CapSum - 1e-3f,
            1 => a.Dantian >= DanBase,
            2 => a.Core >= YingBase,
            _ => false,
        };

        // 成功率（条件不够为 0）；心魔每多一个减半，永不消退
        public float BreakChance(Agent a)
        {
            if (!BreakReady(a)) return 0;
            float x = (float)Math.Pow(0.5, a.Xinmo);
            return a.Realm switch
            {
                0 => 0.9f * x,
                1 => (0.4f + 0.6f * Math.Min(1, a.Rho / Rho1)) * x,
                _ => (0.3f + 0.6f * Math.Min(1, a.Rho / Rho2)) * x,
            };
        }

        public BreakResult TryBreakthrough(Agent a)
        {
            if (!a.Alive || !BreakReady(a)) return BreakResult.NotReady;
            if (Rand() < BreakChance(a)) { Breakthrough(a, a.Realm + 1); return BreakResult.Success; }
            switch (a.Realm)
            {
                case 0:
                    LoseQi(a, 0.5f);
                    Log($"{a.Name} 冲击筑基失败，体内灵气散去一半", a, a.IsPlayer);
                    return BreakResult.Failed;
                case 1:
                {
                    if (Rand() < 0.25) { Die(a, "breakthrough"); return BreakResult.Died; }
                    float lost = a.Dantian * 0.5f; a.Dantian -= lost; DepositSpread(a, lost); a.Life -= 5;
                    Log($"{a.Name} 结丹失败，丹田灵气溃散一半，折寿五年", a, a.IsPlayer);
                    return BreakResult.Failed;
                }
                default:
                {
                    if (Rand() < 0.4) { Die(a, "breakthrough"); return BreakResult.Died; }
                    float lost = a.Core * 0.4f; a.Core -= lost; DepositSpread(a, lost); a.Life -= 20;
                    Log($"{a.Name} 冲击元婴失败，金丹受损，折寿二十年", a, a.IsPlayer);
                    return BreakResult.Failed;
                }
            }
        }

        // ---------- 饥饱（什么时候吃、吃多少由人决定） ----------
        public const float ReserveMonths = 1.5f;
        // 每月需要的食物（斤）：成人 30、孩童 15、两岁以下 10；筑基以后辟谷
        // 玩家暂默认已辟谷（用户定 2026-12-07），饱食只作用于 NPC
        public static float Need(Agent a) => a.Bigu || a.Realm >= 1 ? 0 : a.Age < 2 ? 10 : a.Age < 16 ? 15 : 30;
        // 亏空期间身体衰弱：走得慢、吸纳慢
        public float Weak(Agent a) => a.Deficit > 0 ? 0.5f : 1;

        // 自己吃：两岁以下的婴孩自己吃不了
        public float Eat(Agent a, Food f, float jin) => a.Age < 2 ? 0 : Into(a, a, f, jin);
        // 喂：把自己带的食物喂给一格之内的人
        public float Feed(Agent a, Agent b, Food f, float jin) => a == null || b == null || !a.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach ? 0 : Into(a, b, f, jin);

        // 食物从 from 身上进 to 的肚子；所含灵气按服用物理吸（凡人全散回）
        float Into(Agent from, Agent to, Food f, float jin)
        {
            if (f == null || !to.Alive || !from.Foods.Contains(f)) return 0;
            jin = Math.Min(jin, f.Jin);
            if (jin <= 0) return 0;
            float r = jin / f.Jin; var q = new float[5];
            for (int e = 0; e < 5; e++) { q[e] = f.Q[e] * r; f.Q[e] -= q[e]; }
            f.Jin -= jin;
            if (f.Jin <= 1e-4f) { from.Foods.Remove(f); Deposit(from, f.Q); }
            Ingest(to, q);
            to.Eaten += jin;
            return jin;
        }

        // 每月代谢：吃够了先还亏空再补储备；吃不够先动储备，耗尽后累计亏空；亏空满一个月的需要量就饿死
        void Metabolize(Agent a)
        {
            float need = Need(a), net = a.Eaten - need;
            a.Eaten = 0;
            if (need <= 0) { a.Deficit = 0; return; }
            if (net >= 0)
            {
                float pay = Math.Min(a.Deficit, net); a.Deficit -= pay; net -= pay;
                a.Reserve = Math.Min(ReserveMonths * need, a.Reserve + net);
            }
            else
            {
                float lack = -net, use = Math.Min(a.Reserve, lack);
                a.Reserve -= use; a.Deficit += lack - use;
                if (a.Deficit >= need) Die(a, "starve");
            }
        }

        // ---------- 生育（同不同房由人决定） ----------
        public const float ConceiveP = 0.2f, BirthRisk = 0.01f, FertileFrom = 15, FertileEnd = 0.6f;
        public const int Gestation = 10;

        // 女子生育年龄：15 岁到寿元上限 × 0.6（修士寿元长，能生育的年头也长）；哺乳期不排卵（哺乳闭经）
        public bool Fertile(Agent w) => w.Female && w.Alive && w.Age >= FertileFrom && w.Age <= w.Life * FertileEnd && w.PregnantAt < 0 && !Lactating(w);

        // ---------- 哺乳（喂不喂由人决定） ----------
        public const float MilkMax = 10;   // 一个月最多出奶（折谷斤）：够一个婴孩吃
        public bool Lactating(Agent w) => w.Female && w.Alive && w.LactUntil >= Field.Tick;
        // 喂奶：有奶的女子喂一格之内的人；奶是母亲身体出的，母亲这个月就得多吃这么多；母亲亏空时奶水减半。月月喂就一直有奶
        public float Nurse(Agent w, Agent b, float jin)
        {
            if (w == null || b == null || w == b || !Lactating(w) || !b.Alive || Hypot(w.X - b.X, w.Y - b.Y) > Reach) return 0;
            jin = Math.Min(jin, MilkMax * (w.Deficit > 0 ? 0.5f : 1));
            if (jin <= 0) return 0;
            b.Eaten += jin; w.Eaten -= jin;
            w.LactUntil = Field.Tick + 1;
            return jin;
        }

        // 同房：一男一女在一格之内；女方能生育时以 20% 怀上，受孕时就按父母遗传定下孩子的窍穴。返回是否怀上
        public bool Lie(Agent a, Agent b)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive || a.Female == b.Female) return false;
            if (Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            var w = a.Female ? a : b; var m = a.Female ? b : a;
            if (!Fertile(w) || m.Age < FertileFrom) return false;
            if (Rand() >= ConceiveP) return false;
            w.PregnantAt = Field.Tick; w.PregFather = m.Id;
            Meridians.Inherit(w.XueElem, w.XueCap0, m.XueElem, m.XueCap0, w.FetusElem, w.FetusCap0, RngFunc);
            return true;
        }

        // 怀胎十月，在母亲所在的位置生下婴孩；分娩时母亲有 1% 的风险死亡
        void Gestate(Agent w)
        {
            if (w.PregnantAt < 0 || Field.Tick - w.PregnantAt < Gestation) return;
            w.PregnantAt = -1;
            var c = NewAgent(w.X, w.Y, 0, w.FetusElem, w.FetusCap0);
            c.MotherId = w.Id; c.FatherId = w.PregFather;
            w.LactUntil = Field.Tick + 1;   // 生下孩子就有奶
            if (w.IsPlayer) Log($"你生下了{(c.Female ? "女儿" : "儿子")} {c.Name}", w, true);
            if (Rand() < BirthRisk) Die(w, "childbirth");
        }
    }
}
