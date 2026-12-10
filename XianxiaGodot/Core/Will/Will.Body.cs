// 意 · 身体的冷暖与睡：穿上身上的东西、睡一觉、生出的火——值都按本体感推出的死亡当量之差（同 Vital.Haz），不另设权重
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Body;
using Xianxia.Rules;
using A = Xianxia.Act.Act;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        // 睡一觉：至多一整觉（Rest 秒还一份；欠得多就一觉一觉地还）；值 = 睡前睡后欠睡风险之差
        Plan SleepPlan()
        {
            if (_v.Sl <= 0.05f) return null;
            float pay = Math.Min(_v.Sl, 1);
            double sec = Math.Max(600, pay * Stamina.Rest);
            var after = _v; after.Sl -= pay;
            var p = new Plan { Gain = Vital.Haz(_v, P.Horizon) - Vital.Haz(after, P.Horizon) };
            p.Add(new A { Verb = Verb.Sleep, Sec = sec });
            return p;
        }
        // 穿：身上拿着、没穿的东西，穿上多一层热阻（同 BodyRules.Insul）；值 = 在此处待下去的冷险与发抖多耗之差
        IEnumerable<Plan> Wears()
        {
            if (!B.Env.On) yield break;   // Env.On = 这个世界算了气候（测试搭架无气候时为 false）；不是人/兽标记，一切物种同
            float A = BodyRules.Area(B.Mass);
            foreach (var t in Held())
            {
                if (t.Worn || t.Dry <= 0) continue;
                float r = BodyRules.Insul(t, A); if (r <= 1e-4f) continue;
                var e = B.Env; e.Rclo += r;
                float g = WarmGain(e, P.Horizon);
                // 穿上的就不再当口粮（本体感身上能吃的不算穿着的，MyStock；吃也只吃没穿的）：能吃的那件穿上，丢掉它当饭的值。
                //   原先不扣 → 摘来的块根一块块「穿」在身上（每块一点热阻），一身二三十公斤吃的，人饿死
                if (DigOf(t) > 0) { var rest = new List<Lot>(_stock); rest.RemoveAll(x => x.Id == t.Id); g -= P.Wt[0] * GainAdd(_v, rest, LotOf(t)); }
                if (g <= 0) continue;
                var p = new Plan { Gain = g, Thing = t };
                p.Add(new A { Verb = Verb.Wear, Target = t, Sec = Verbs.HandSec });
                yield return p;
            }
        }
        // 做法结果是某种物理状态时，它对身体的好处（本体感推得出的那部分）：
        //   Burning=True —— 拿来烧的那件烧着、人坐在 1 m 旁受辐射（BodyRules.Radiant 同式；焰温取 800 °C：木柴明火 600–1000 °C，Drysdale 2011），
        //   烧得了多久按 Matter 的燃烧速率；值 = 受火那段时间里冷险之差（按占预测期的比例）
        public const float FlameC = 800, FireSitM = 1;
        public float StateGain(string outcome, Thing fuel)
        {
            // Env.On：世界有无气候（搭架用），不分物种
            if (outcome != "Burning=True" || fuel == null || !B.Env.On || fuel.FuelMass <= 1e-3f) return 0;
            var probe = new Thing(); Array.Copy(fuel.C, probe.C, probe.C.Length); probe.Temp = FlameC; probe.Burning = true;
            var e = B.Env; e.Fire += BodyRules.Radiant(probe, FireSitM, e.Ta);
            float f = (float)Math.Min(1, Matter.BurnSec(fuel.FuelMass) / (P.Horizon * Clock.Month));
            return WarmGain(e, f * P.Horizon);
        }
        // 在环境 e 里待 months 个月比现在好多少（冷险之差，按占预测期的比例；同原式）。
        //   试过把少抖省下的能按 Effort（MaxKeep 看储备）记进来：测试「决策·4」里人被拉时去「穿」手上那包糖（松散料按 Insul 算得出大热阻）→ 松散料当衣的热阻另查，先不加
        float WarmGain(Env e, float months)
        {
            var w2 = Vital.Warmth(_v, B, e);
            return (Vital.Haz(_v, P.Horizon) - Vital.Haz(w2, P.Horizon)) * months / P.Horizon;
        }
    }
}
