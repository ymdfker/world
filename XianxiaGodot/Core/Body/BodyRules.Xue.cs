// 身体规则 · 窍穴：引气入体、冲穴（路途散失 + 五行转化，损耗回天地）、开穴、拓宽、用力过猛伤经脉
using System;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public const float WidenK = 0.5f;
        // 经脉伤势：过红线多少，伤多重（HurtK × 超出量）；每月自愈 HealK，所以养多久正比于伤多重，没有固定计时。
        // 带伤仍可冲穴/拓宽（经脉还在，只是破了）——物理上合理：破损的经脉漏得更多、更撑不住，
        // 所以伤势 S 让路途保留比例、拓宽效率都除以 (1+S)，红线也降到 Redline/(1+S)，硬冲只会越伤越重。
        public const float HurtK = 10, HealK = 0.5f;
        // 用力的红线：神识越强越稳（pressure 0–1 由调用方给；不传则在安全区）
        public static float Redline(Body b) => 0.7f + 0.25f * Math.Min(1f, b.Shenshi / 220f);
        public const float SafePressure = 0.45f;

        public static bool Hurt(Body b, int i) => i >= 0 && i < Body.Xue && b.XueHurt[i] > 0;
        static float Frail(Body b, int i) => 1 + b.XueHurt[i];
        public static float RedlineAt(Body b, int i) => Redline(b) / Frail(b, i);
        public static bool CanTarget(Body b, int i, long tick) => Meridians.Openable(b.XueElem, b.XueOpen, i);
        static void Injure(Body b, int i, float pressure) => b.XueHurt[i] += HurtK * (pressure - RedlineAt(b, i));
        // 每月养伤
        public static void Heal(Body b) { for (int i = 0; i < Body.Xue; i++) if (b.XueHurt[i] > 0) b.XueHurt[i] = Math.Max(0, b.XueHurt[i] - HealK); }

        // 开穴：容量 = 天生容量；灌进的灵气成为该属性存量；第一个窍开了寿元按练气
        public static void OpenXue(Body b, int i, Func<double> rng = null)
        {
            if (b.IsOpen(i) || b.XueElem[i] < 0) return;
            bool first = b.XueOpen == 0;
            b.XueOpen |= 1UL << i;
            b.XueCap[i] = b.XueCap0[i];
            b.QiE[b.XueElem[i]] += b.XueFill[i];
            b.XueFill[i] = 0;
            Recalc(b);
            if (first && b.Realm == 0) b.Life = Math.Max(b.Life, RealmLife[0] * (rng == null ? 1 : R(rng, 0.85f, 1.15f)));
        }

        // 引气入体：一窍未开时，脚下同属性灵气慢慢灌进未开亲近窍穴，灌满天生容量就开（只开第一个）
        public static void Induct(Body b, WorldField w, float scale, Func<double> rng = null)
        {
            if (b.XueOpen != 0) return;
            int c = b.Cell;
            for (int i = 0; i < Body.Xue; i++)
            {
                int e = b.XueElem[i]; if (e < 0) continue;
                var f = w.Field[e];
                float take = Math.Min(f[c], Math.Min(b.XueCap0[i] - b.XueFill[i], f[c] * InductK * scale));
                if (take > 0) { w.AddQi(e, c, -take); b.XueFill[i] += take; Stir(b, w, take); }
                if (b.XueFill[i] >= b.XueCap0[i] - 1e-4f) { OpenXue(b, i, rng); return; }
            }
        }

        // 冲开 t 还要推出多少（含损耗）；冲不得返回 0
        public static float PushNeed(Body b, int t, long tick)
        {
            if (!CanTarget(b, t, tick)) return 0;
            var r = Meridians.BestRoute(b.XueElem, b.XueOpen, t);
            return r.Keep > 0 ? Math.Max(0, b.XueCap0[t] - b.XueFill[t]) * Frail(b, t) / r.Keep : 0;
        }

        public struct PushResult { public float Drawn, Arrived; public bool Opened, Hurt; }

        // 冲穴：从起点窍穴那一属性存量推出至多 amount，沿最省路线灌进 t；损耗散回脚下；灌满就开。
        // pressure 过红线：经脉受损——存量散三成、t 里灌进的散一半，t 记伤势（见 Injure）；带伤冲，损耗更大、红线更低
        public static PushResult Push(Body b, WorldField w, int t, float amount, float pressure = SafePressure, Func<double> rng = null)
        {
            var res = new PushResult(); long tick = w.Tick;
            if (!CanTarget(b, t, tick) || amount <= 0) return res;
            if (pressure > RedlineAt(b, t))
            {
                Lose(b, w, 0.3f);
                float spill = b.XueFill[t] * 0.5f; b.XueFill[t] -= spill;
                w.AddQi(b.XueElem[t], b.Cell, spill);
                Injure(b, t, pressure);
                res.Hurt = true; return res;
            }
            var rt = Meridians.BestRoute(b.XueElem, b.XueOpen, t);
            if (rt.Src >= 0 && b.QiE[b.XueElem[rt.Src]] <= 1e-6f)
            {
                var alt = Meridians.BestRoute(b.XueElem, b.XueOpen, t, j => b.QiE[b.XueElem[j]] > 1e-6f);
                if (alt.Src >= 0) rt = alt;
            }
            if (rt.Src < 0 || rt.Keep <= 0) return res;
            int se = b.XueElem[rt.Src];
            float keep = rt.Keep / Frail(b, t);
            float need = Math.Max(0, b.XueCap0[t] - b.XueFill[t]) / keep;
            float drawn = Math.Min(Math.Min(amount, need), b.QiE[se]);
            if (drawn <= 0) return res;
            b.QiE[se] -= drawn;
            float arrive = drawn * keep;
            b.XueFill[t] += arrive;
            w.AddQi(se, b.Cell, drawn - arrive);
            res.Drawn = drawn; res.Arrived = arrive;
            if (b.XueFill[t] >= b.XueCap0[t] - 1e-4f) { OpenXue(b, t, rng); res.Opened = true; }
            return res;
        }

        // 拓宽效率：越撑越难
        public static float WidenW(Body b, int i) => b.XueCap0[i] > 0 && b.XueCap[i] > 0 ? WidenK / (b.XueCap[i] / b.XueCap0[i]) : 0;

        // 拓宽：取该属性存量 q 压进已开窍穴 i，容量 + q×w（这份留在撑出的空间里），其余散回。过红线伤经脉。返回容量增量
        public static float Widen(Body b, WorldField w, int i, float q, float pressure = SafePressure)
        {
            if (i < 0 || i >= Body.Xue || !b.IsOpen(i) || q <= 0) return 0;
            int e = b.XueElem[i];
            if (pressure > RedlineAt(b, i)) { Lose(b, w, 0.3f); Injure(b, i, pressure); return 0; }
            q = Math.Min(q, b.QiE[e]);
            if (q <= 0) return 0;
            float dc = q * WidenW(b, i) / Frail(b, i);
            b.QiE[e] -= q; b.XueCap[i] += dc; b.QiE[e] += dc;
            w.AddQi(e, b.Cell, q - dc);
            Recalc(b);
            return dc;
        }
    }
}
