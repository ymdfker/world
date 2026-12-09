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
            float strong = p.Depth > 0 ? 0.001f * p.Depth * p.P : 0;   // 做法练手：熟练增量的粗估
            float danger = Others.Danger(w, p, now, tick);              // 苦主反手、旁人记下
            float threat = w.ThreatRisk(p);                             // 方案做完时身边的威胁
            float disc = MathF.Pow(P.Disc, (float)(p.Sec / Clock.Month));
            p.Threat = P.Wt[0] * threat * disc;
            return (P.Wt[0] * (live - danger - threat) + food + P.Wt[1] * p.KinGain + P.Wt[3] * strong) * disc;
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
