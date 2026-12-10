// 身体规则 · 灵气进出：出生、被动吸纳、服食、淬体、凝丹、冲关、身死散灵。
// 全部只描述「做了会怎样」；做不做、做多少由决策层定。每个函数都保持灵气守恒（天地 + 东西 + 身体）。
using System;
using Xianxia.Rules;
using Xianxia.Sense;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public static readonly string[] RealmNames = { "练气", "筑基", "金丹", "元婴" };
        public static readonly float[] RealmLife = { 100, 180, 400, 900 };
        public const float AbsorbK = 0.22f;          // 被动吸纳：每月吸 = 浓度 × AbsorbK × 效率 × 专注倍数
        public const float InductK = 0.05f;          // 引气入体：每月灌进未开亲近窍穴 = 浓度 × InductK
        
        public const float DanLoss = 0.10f;
        public const float Z = 100;                  // 筑基所需已开容量合计
        public const float DanBase = 1600, YingBase = 9000;
        public const float Rho1 = 2, Rho2 = 6;

        // 吸力：身体把天地灵气拉进来的本事，只由身体量决定（境界只是名字）。
        // 物理：肉身灵气越浓，与外界的浓度梯度越陡、同气相求越强（对数，越浓增益越缓）；
        // 丹田、金丹是凝实的灵气核，像重物聚引一样把周围灵气往里拉，按其大小线性加。
        // 标定：练气 ρ=0 → 1；淬到 ρ₁ 的筑基身 → 1.6；ρ₁ + 丹田满 DanBase 的初结丹身 → 2.5；
        // ρ₂ + 丹田满 + 金丹满 YingBase 的初元婴身 → 4（与旧的按境界倍数一致）。
        public static float Pull(Body b) => 1 + 0.6f * (float)Math.Log(1 + b.Rho / Rho1, 2)
            + 0.9f * b.Dantian / DanBase + 0.9f * b.Core / YingBase;
        public enum BreakResult { NotReady, Success, Failed, Died }

        static float R(Func<double> rng, float a, float b) => a + (b - a) * (float)rng();

        // ---------- 出生 ----------
        // elem / cap0 为空时按第一代掷法（开天初始条件），否则照抄（遗传在受孕时定，见 Conceive）
        // 生（或放）一个身体：物种数据定身量、寿元、感官、肠胃（一切物种同式）
        public static Body Born(Bodies all, float x, float y, float age, long tick, Func<double> rng, int[] elem = null, float[] cap0 = null, int species = -1)
        {
            var sp = Xianxia.Life.Species.Of(species);
            var b = new Body { X = x, Y = y, Age = age, BornTick = tick, Species = species };
            if (elem == null) Meridians.RollFirst(b.XueElem, b.XueCap0, rng);
            else { Array.Copy(elem, b.XueElem, Body.Xue); Array.Copy(cap0, b.XueCap0, Body.Xue); }
            Recalc(b);
            b.Female = rng() < 0.5;
            b.Drive = Drive.Roll(Drive.Human, rng);
            b.Life = sp.LifeYr * R(rng, 0.8f, 1.2f);   // 寿元：物种平均 ×（0.8–1.2）
            b.Mass = Xianxia.Body.BodyRules.MassAt(sp, age);
            // 体温：会发抖产热的（恒温）37 °C；不会的（变温）体温随所处，鱼游到自己的适温处（Beitinger & Fitzpatrick 1979，鱼的行为调温）
            b.Tc = sp.ShiverMax > 0 ? 37 : sp.TOpt;
            b.EyeK = sp.EyeK; b.EarK = sp.EarK; b.NoseK = sp.NoseK; b.GutK = sp.IntakeK;
            b.Reserve = (age <= 0 ? NewbornReserve : ReserveMonths) * Need(b);   // 初生只有几天的底子
            b.ProtRes = ProtResMonths * ProtNeed(b);
            return all != null ? all.Add(b) : b;
        }

        public static void Recalc(Body b) => Meridians.Efficiency(b.XueElem, b.XueOpen, b.XueCap, b.Eff);

        // ---------- 灵气进出的工具 ----------
        // 按存量比例取出 q；返回各属性取出多少
        public static float[] Draw(Body b, float q)
        {
            var d = new float[5]; float tot = b.Qi;
            if (tot <= 0 || q <= 0) return d;
            float f = Math.Min(1, q / tot);
            for (int e = 0; e < 5; e++) { d[e] = b.QiE[e] * f; b.QiE[e] -= d[e]; }
            return d;
        }
        public static void Deposit(Body b, WorldField w, float[] q) { int c = b.Cell; float s = 0; for (int e = 0; e < 5; e++) if (q[e] > 0) { w.AddQi(e, c, q[e]); s += q[e]; } Stir(b, w, s); }
        public static void Lose(Body b, WorldField w, float frac) => Deposit(b, w, Draw(b, b.Qi * frac));
        // 不分属性的灵气（肉身、丹田、金丹）散回：按已开容量的属性比例；没开过按天生容量；凡人均分
        public static void DepositSpread(Body b, WorldField w, float amount)
        {
            if (amount <= 0) return;
            var wt = new float[5]; float ws = 0;
            for (int e = 0; e < 5; e++) { wt[e] = b.CapOf(e); ws += wt[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { wt[e] = b.InnateCap(e); ws += wt[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { wt[e] = 1; ws += 1; }
            int c = b.Cell;
            for (int e = 0; e < 5; e++) w.AddQi(e, c, amount * wt[e] / ws);
        }

        // 服下所含灵气：每属性吸进 = 所含 × min(1, 效率)，且不超过空位；吸不进的散回脚下。返回吸进总量
        public static float Ingest(Body b, WorldField w, float[] q)
        {
            float got = 0; int c = b.Cell;
            for (int e = 0; e < 5; e++)
            {
                float take = Math.Max(0, Math.Min(q[e] * Math.Min(1f, b.Eff[e]), b.CapOf(e) - b.QiE[e]));
                b.QiE[e] += take; got += take;
                w.AddQi(e, c, q[e] - take);
            }
            return got;
        }

        // ---------- 被动吸纳（有亲近窍穴就会，不需要任何法门） ----------
        // months：时长（月）；focus：专注倍数（打坐入定的人可 > 1，由调用方给）。一窍未开时走引气入体。返回吸进量
        public static float Absorb(Body b, WorldField w, float months = 1, float focus = 1, Func<double> rng = null)
        {
            if (!b.Alive) return 0;
            int c = b.Cell; float k = AbsorbK * Pull(b) * Weak(b) * months * focus, got = 0;
            for (int e = 0; e < 5; e++)
            {
                if (b.Eff[e] <= 0) continue;
                float room = b.CapOf(e) - b.QiE[e];
                if (room <= 0) continue;
                var f = w.Field[e];
                float take = Math.Min(f[c], Math.Min(room, f[c] * k * b.Eff[e]));
                w.AddQi(e, c, -take); b.QiE[e] += take; got += take;
            }
            Stir(b, w, got);
            Induct(b, w, months * focus, rng);
            b.LastGain = got;
            return got;
        }

        // ---------- 淬体、凝丹 ----------
        // 淬体：取 q 打进肉身，进得去的比例 = 1/(1+ρ)，其余散回。返回打进去的量
        public static float Temper(Body b, WorldField w, float q)
        {
            var d = Draw(b, q); float tot = 0; foreach (var v in d) tot += v;
            float f = 1 / (1 + b.Rho), inb = tot * f;
            b.Tempered += inb;
            for (int e = 0; e < 5; e++) d[e] *= 1 - f;
            Deposit(b, w, d);
            return inb;
        }

        // 凝丹（筑基以后）：取 q 注入丹田（筑基）或金丹（结丹后），一成散回。返回凝住的量
        public static float Condense(Body b, WorldField w, float q)
        {
            if (b.Realm < 1) return 0;
            var d = Draw(b, q); float tot = 0; foreach (var v in d) tot += v;
            float keep = tot * (1 - DanLoss);
            if (b.Realm == 1) b.Dantian += keep; else b.Core += keep;
            for (int e = 0; e < 5; e++) d[e] *= DanLoss;
            Deposit(b, w, d);
            return keep;
        }

        // ---------- 冲关 ----------
        public static bool BreakReady(Body b) => b.Realm switch
        {
            0 => b.Opened > 0 && b.CapSum >= Z && b.Qi >= b.CapSum - 1e-3f,
            1 => b.Dantian >= DanBase,
            2 => b.Core >= YingBase,
            _ => false,
        };
        // 成功率；心魔每多一个减半，永不消退
        public static float BreakChance(Body b)
        {
            if (!BreakReady(b)) return 0;
            float x = (float)Math.Pow(0.5, b.Xinmo);
            return b.Realm switch
            {
                0 => 0.9f * x,
                1 => (0.4f + 0.6f * Math.Min(1, b.Rho / Rho1)) * x,
                _ => (0.3f + 0.6f * Math.Min(1, b.Rho / Rho2)) * x,
            };
        }
        public static BreakResult Breakthrough(Body b, WorldField w, Func<double> rng)
        {
            if (!b.Alive || !BreakReady(b)) return BreakResult.NotReady;
            if (rng() < BreakChance(b)) { SetRealm(b, b.Realm + 1); return BreakResult.Success; }
            switch (b.Realm)
            {
                case 0: Lose(b, w, 0.5f); return BreakResult.Failed;
                case 1:
                {
                    if (rng() < 0.25) { Die(b, w, "breakthrough"); return BreakResult.Died; }
                    float lost = b.Dantian * 0.5f; b.Dantian -= lost; DepositSpread(b, w, lost); b.Life -= 5;
                    return BreakResult.Failed;
                }
                default:
                {
                    if (rng() < 0.4) { Die(b, w, "breakthrough"); return BreakResult.Died; }
                    float lost = b.Core * 0.4f; b.Core -= lost; DepositSpread(b, w, lost); b.Life -= 20;
                    return BreakResult.Failed;
                }
            }
        }
        static void SetRealm(Body b, int realm) { b.Life += RealmLife[realm] - RealmLife[b.Realm]; b.Realm = realm; }

        // ---------- 身死：一身灵气散回天地，谁也拿不走 ----------
        public static void Die(Body b, WorldField w, string cause, long tick = -1)
        {
            if (!b.Alive) return;
            b.Alive = false; b.Cause = cause; b.DeathTick = tick >= 0 ? tick : w.Tick;
            Emit(b, w, new Signal { Sound = 50, Show = Sense.Organs.Size(b), What = new Change { Of = Subject.Body, Id = b.Id, Prop = "Alive", From = true, To = false } });
            int c = b.Cell;
            for (int e = 0; e < 5; e++) { w.AddQi(e, c, b.QiE[e]); b.QiE[e] = 0; }
            float stray = 0;
            for (int i = 0; i < Body.Xue; i++) if (b.XueFill[i] > 0) { if (b.XueElem[i] >= 0) w.AddQi(b.XueElem[i], c, b.XueFill[i]); else stray += b.XueFill[i]; b.XueFill[i] = 0; }
            DepositSpread(b, w, b.Tempered + b.Dantian + b.Core + stray);
            b.Tempered = b.Dantian = b.Core = 0;
        }
    }
}
