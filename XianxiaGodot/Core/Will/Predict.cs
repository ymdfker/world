// 预测与打分：每个方案折成「死亡当量」的四样天性增量，按耗时折现、按把握打折；软取最大，小概率试别的做法
using System;
using System.Collections.Generic;
using Xianxia.Act;

namespace Xianxia.Volition
{
    public static class Predict
    {
        public static float Score(Will w, Plan p, Vital now, List<Lot> stock, long tick)
        {
            var P = w.P;
            float live = p.Gain;
            float food = p.Get.Kg > 0 ? p.P * w.KeepValue(p.Get, 0) : 0;   // 到手的：自己吃或给血亲，取大（已乘权重）
            live -= w.Effort(now, stock, p.Joules / Stamina.Eta / Stamina.JPerKg);
            live -= Drift(w, p, now);                                   // 这段时间里身体自己往坏走的（渴、困）
            float strong = p.Depth > 0 ? 0.001f * p.Depth * p.P : 0;   // 做法练手：熟练增量的粗估
            float danger = Others.Danger(w, p, now, tick);              // 苦主反手、旁人记下、苦主血亲找来
            float kinHurt = KinHurt(w, p);                              // 苦主若是我的血亲：他失去的按亲缘算我的
            float threat = w.ThreatRisk(p);                             // 方案做完时身边的威胁
            float disc = MathF.Pow(P.Disc, (float)(p.Sec / Clock.Month));
            p.Threat = P.Wt[0] * threat * disc;
            return (P.Wt[0] * (live - danger - threat) + food + P.Wt[1] * (p.KinGain - kinHurt) + P.Wt[3] * strong) * disc;
        }

        // 做这件事的工夫里，身体照常失水（基础失水，同 Physio）、醒着就攒困：做完时的状态比现在差多少（同 Drinks 的值：预测期内风险率之差）。
        //   渴、困这些几天就要命的量，不能只看「此刻」——睡一觉 9 小时、走一趟远路，回来就更渴
        public static float Drift(Will w, Plan p, Vital v)
        {
            if (p.Sec <= 0) return 0;
            // 做完后还得走回记得的最近的水边才喝得上：那段路上照样失水（走远了去摘、去打，回不来就渴死）
            var (ex, ey) = p.End(w.B); float cm = Xianxia.Rules.WorldField.CellMeters, dw = float.MaxValue;
            bool drinks = false; foreach (var a in p.Acts) if (a.Verb == Verb.Drink) { drinks = true; break; }
            if (!drinks) foreach (var f in w.M.With("Water")) if (f.Of == Xianxia.Sense.Subject.Cell && f.Value is bool on && on) dw = Math.Min(dw, Will.Dist(ex * cm, ey * cm, f.X, f.Y));
            double back = drinks || dw == float.MaxValue ? 0 : dw / Verbs.WalkV;
            // 做多久才算「一口气」：至多到下回回看（Review）——过了它就会重想，中间渴了困了自会插进去喝、睡
            double sec = Math.Min(p.Sec, w.P.Review);
            var e = v; e.Wl += (float)(Xianxia.Body.BodyRules.WaterLoss(w.B) / Math.Max(1e-3f, w.B.Mass) * (sec + back));
            bool sleeps = false; foreach (var a in p.Acts) if (a.Verb == Verb.Sleep) { sleeps = true; break; }
            if (!sleeps) e.Sl += (float)(sec / Stamina.Wake);
            return (Vital.Now(e) - Vital.Now(v)) * w.P.Horizon;
        }

        // 对人用力（拉、打）时苦主失去的 × 我与他的亲缘（同喂血亲那本账，方向相反）
        public static float KinHurt(Will w, Plan p)
        {
            if (p.Other == 0) return 0; float r = w.Relate(p.Other); if (r <= 0) return 0;
            bool force = false; foreach (var a in p.Acts) if (a.Other != null && (a.Verb == Verb.Force && (a.Push.Mode == Mode.Pull || a.Push.Mode == Mode.Strike) || a.Verb == Verb.Throw)) { force = true; break; }
            if (!force) return 0;
            return r * p.P * (p.Kill ? 1 : Others.LossOf(w, p.Other, p.Get));
        }

        // 分辨得出的差：相对差（韦伯比）+ 绝对下限
        public static float Temp(WillParams P, float scale) => P.Temp * Math.Abs(scale) + P.TempMin;

        // 软取最大；不紧急时以 Explore 概率试一个别的做法（发明来源）
        public static Plan Pick(Will w, List<Plan> ps, bool explore)
        {
            if (ps.Count == 0) return null;
            int best = 0; for (int i = 1; i < ps.Count; i++) if (ps[i].Score > ps[best].Score) best = i;
            if (explore && w.Rng.NextDouble() < w.P.Explore)
            {
                var alt = ps.FindAll(p => p.Depth > 0 && p != ps[best]);
                if (alt.Count > 0) return alt[w.Rng.Next(alt.Count)];
            }
            float T = Temp(w.P, ps[best].Score), top = ps[best].Score;
            double z = 0; foreach (var p in ps) z += Math.Exp((p.Score - top) / T);
            double r = w.Rng.NextDouble() * z;
            foreach (var p in ps) { r -= Math.Exp((p.Score - top) / T); if (r <= 0) return p; }
            return ps[best];
        }
    }
}
