// 用力之磨：摩擦功率 P = μ·F·v·准头，两面接触区（接触面 × 深 Depth）各吃一半。接触区温度解析解：
//   T(t) = T∞ + (T0 − T∞)e^{−t/τ}，T∞ = Ta + q/k，k = KLoss·A，τ = C/k。到燃点则着（之后交给 Matter.HotStep）。
//   含水超 WetMax：接触区封顶 100 °C，余热蒸水（进海的水账），蒸到够干再升温。全程分段解析，不依步长。
//   接触区每件从气温起算（件与件之间区里的热散掉）。热账：区里的热不算东西的热；着火抬温、蒸走的水记 Matter.ToAir。
using System;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float Mu = 0.5f, Depth = 0.05f, KLoss = 200, Latent = 2.26e6f;   // 摩擦系数、接触区深 m、散热 W/(m²·K)、汽化热 J/kg

        public struct Zone { public double C, K, T; }   // 热容 J/K、散热 W/K、当前温度
        static Zone ZoneOf(Thing t, float A, double Ta)
        {
            double m = A * Depth * t.Mass / Math.Max(1e-9f, t.Volume);
            return new Zone { C = m * t.HeatCap / Math.Max(1e-6f, t.Mass) * 1000, K = KLoss * A, T = Ta };
        }

        // 一面以功率 q 走 dt 秒：返回到燃点的时刻（∞ 未着）；apply 时把蒸掉的水真从东西里拿走
        static double Side(ref Zone z, Thing t, double q, double Ta, double dt, WorldField w, bool apply)
        {
            double water = t.C[(int)Comp.Water], dry = t.Dry, ig = t.IgniteAt, tau = z.C / z.K, inf = Ta + q / z.K, used = 0, gone = 0, hitAt = double.PositiveInfinity;
            bool wet = water / Math.Max(1e-9, water + dry) > Comps.WetMax;
            while (used < dt)
            {
                double top = wet ? Math.Min(100, ig) : ig, left = dt - used;
                double hit = z.T >= top ? 0 : inf > top ? tau * Math.Log((inf - z.T) / (inf - top)) : double.PositiveInfinity;
                if (hit >= left) { z.T = inf + (z.T - inf) * Math.Exp(-left / tau); break; }
                used += hit; z.T = top;
                if (top >= ig) { hitAt = used; break; }
                double r = (q - z.K * (100 - Ta)) / Latent, excess = water - Comps.WetMax * dry / (1 - Comps.WetMax);
                left = dt - used;
                if (excess >= r * left) { gone += r * left; break; }
                gone += excess; water -= excess; used += excess / r; wet = false;
            }
            if (apply && gone > 0) Evap(t, (float)gone, w);
            return hitAt;
        }
        static void Evap(Thing t, float kg, WorldField w)
        {
            kg = Math.Min(kg, t.C[(int)Comp.Water]);
            w.Matter.ToAir += kg * Comps.Cp[(int)Comp.Water] * t.Temp;   // 水带走它原有的热
            t.C[(int)Comp.Water] -= kg; w.Water.Sea += kg / 1000.0;
        }
        static void Ignite(Thing t, WorldField w)
        {
            if (t.FuelMass < 1e-3f) return;
            float to = Math.Max(t.Temp, t.IgniteAt);
            w.Matter.ToAir -= t.HeatCap * (to - t.Temp);   // 这份热来自摩擦功，不是燃烧
            t.Temp = to; t.Burning = true;
            var (x, y) = w.Matter.Pos(t);
            w.Signals.Emit(new Signal { X = x, Y = y, Tick = w.Tick, Show = 0.3f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Burning", From = false, To = true } });
        }

        // 磨 sec 秒：返回用掉的秒（着火即停）
        public static double Rub(B b, Thing tool, Thing target, Push p, double sec, WorldField w, Clock c, int loud = 1)
        {
            double now = c?.Now ?? 0;
            Thing h = tool ?? Hand;
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Rub, target, now));
            double q = Mu * n * p.V * aim / 2, A = Math.Min(h.Contact, target.Contact), Ta = w.Matter.AirTemp(target, w.Month);
            Zone za = ZoneOf(h, (float)A, Ta), zb = ZoneOf(target, (float)A, Ta), ta = za, tb = zb;
            double hitA = tool != null ? Side(ref ta, h, q, Ta, sec, w, false) : double.PositiveInfinity, hitB = Side(ref tb, target, q, Ta, sec, w, false);
            double used = Math.Min(sec, Math.Min(hitA, hitB));
            if (tool != null) Side(ref za, h, q, Ta, used, w, true);   // 真走到 used：蒸水
            Side(ref zb, target, q, Ta, used, w, true);
            if (hitA <= used) Ignite(h, w);
            if (hitB <= used) Ignite(target, w);
            Stamina.Spend(b, n * p.V * used * Skill.Save(b, tool, Mode.Rub, target, now), c);
            Skill.Use(b, tool, Mode.Rub, target, 1, now);
            Emit(b, w, p, loud, 35);
            return used;
        }
    }
}
