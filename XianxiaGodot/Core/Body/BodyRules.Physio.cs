// 身体规则 · 秒级生理：体温（产热、散热、衣、屋、火、汗、抖）、失水与喝、出血。
//   只在 Stamina.Work 里推进（一切时间都经它）；环境由 Clock 用 EnvOf 算好放 Body.Env。每小步发抖/出汗定住，其余线性 → 指数精确解
using System;
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public struct Env { public bool On, Water; public float Ta, Wind, Rclo, Fire, Fur; }   // On：有气候（算了环境）；气温 °C、风 m/s、衣热阻 m²K/W、毛热阻 m²K/W、受火 W；脚下能喝

    public static partial class BodyRules
    {
        public const float BodyCp = 3500, Rtissue = 0.08f, WindBase = 3;   // J/kg/K；W/kg（BMR≈1500 kcal/天）；m²K/W（收缩血管）；m/s（地面常年风）
        public const float Latent = 2.4e6f;   // 汗的汽化潜热 J/kg（发抖、出汗上限按物种：Species.ShiverMax、Evap）
        public const float WaterBasal60 = 2.0f / 86400;   // kg/s：60 kg 的人呼吸、尿、皮肤约 2 L/天（IOM）
        public const float LackWeak = 0.05f, LackDie = 0.12f, DrinkSlack = 0.01f, RiverM3 = 0.5f;   // 失水/体重：衰弱、渴死（10–15 %）；可多喝；所在格地表积水 ≥ 0.5 m³ 算水边（河湖泉）
        public const float Frostbite = 35;   // 失温 °C（致死温按物种：Species.ColdDeath、HeatDeath）
        public const float BloodK = 0.07f, BleedDie = 0.4f, ClotTau = 600;   // 血量/体重（70 mL/kg）；失血致死比（IV 级）；凝血 s
        public const float Sigma = 5.67e-8f, FlameK = 4, FaceArea = 0.5f;   // 火焰面积约柴的 4 倍；身体迎火面 m²
        const float Step = 300;

        public static float Area(float mass) => 0.11f * MathF.Pow(mass, 2f / 3);   // DuBois：60 kg ≈ 1.7 m²
        public static float BloodVol(Body b) => BloodK * b.Mass;

        // 衣：厚度 = 体积 ×（散料蓬松）/ 体表；导热率 = 实心部分（按质量配比的成分导热率）与夹着的静止空气串联
        //   （蓬松倍数 f：实心占 1/f、空气占 1 − 1/f）。兽皮（成块 0.1）≈0.03 W/mK（实测毛皮 0.03–0.05，Scholander 1950）；湿了水的导热率 0.6 进实心部分。
        //   原式一律 0.04（当它是毛皮）→ 石块、石片也算一层保暖、被「穿」上，穿着的不当家伙用，人就空手猎
        public static float Insul(Thing t, float area)
        {   // 厚度由干的骨架定（蓬松度 f = 总体积 / 骨架体积）；水不撑厚，挤掉孔里的空气。干的骨架+空气串联；水顺毛/纤维连成通路，与之并联
            //   （Wiener 并联界）。实测：12 种鸟兽皮毛湿透热阻约为干的一半，失去的主要是经水传走的热（"Effects of wetting of insulation
            //   of bird and mammal coats", J. Therm. Biol.）；海豹毛浸水热阻降 84–92%（"Thermal function of phocid seal fur"）
            float m = t.Mass; if (m <= 0) return 0;
            int iw = (int)Comp.Water; float vw = t.C[iw] / Comps.Density[iw], vs = t.Volume - vw, ms = m - t.C[iw];
            if (vs <= 0 || ms <= 0) return 0;
            float f = 1 + 9 * (1 - t.Block), ks = 0; for (int c = 0; c < Comps.N; c++) if (c != iw) ks += t.C[c] / ms * Comps.K[c];
            float vb = vs * f, pw = Math.Min(vw, vb - vs) / vb, pa = 1 - 1 / f - pw;
            float rd = (1 / f) / Math.Max(1e-3f, ks) + pa / Comps.KAir, kd = (1 - pw) / Math.Max(1e-6f, rd);   // 干相串联（占 1 − pw）
            return vb / area / (kd + pw * Comps.K[iw]);
        }
        // 火的辐射：σ·面积·(T⁴ − Ta⁴)，向四周均匀，按距离平方衰减
        public static float Radiant(Thing t, float d, float ta)
        {
            if (!t.Burning || d > 10) return 0;
            d = Math.Max(0.5f, d);
            float tk = t.Temp + 273, ak = ta + 273, P = Sigma * FlameK * MathF.Pow(Math.Max(1e-6f, t.Volume), 2f / 3) * (tk * tk * tk * tk - ak * ak * ak * ak);
            return Math.Max(0, P) / (4 * MathF.PI * d * d) * FaceArea;
        }

        // 一次推进里共用的东西索引：持有者 → 穿着的，烧着的（免得每个身体每次都扫全部东西）
        public sealed class EnvIndex
        {
            public readonly Dictionary<int, List<Thing>> Worn = new Dictionary<int, List<Thing>>(); public readonly List<Thing> Fires = new List<Thing>();
            public EnvIndex(WorldField w)
            {
                if (w?.Matter == null) return;
                foreach (var t in w.Matter.All)
                {
                    if (t.At == Where.Body && t.Holder != 0) { if (t.Worn) { if (!Worn.TryGetValue(t.Holder, out var l)) Worn[t.Holder] = l = new List<Thing>(); l.Add(t); } }
                    else if (t.Burning) Fires.Add(t);
                }
            }
        }
        // 所处环境（一切身体同式）：气温（屋里按屋温；水里按水温）、风、穿着的衣、长在身上的毛（冬夏毛按物种）、火的辐射、脚下能不能喝
        //   毛皮 = 脱不下的一层衣，热阻与衣串联相加。夏毛 5–9 月（白尾鹿 5–6 月换夏毛、9 月换冬毛）
        //   水温：液态水不低于 0 °C，结冰的水体底下约 4 °C（水的密度最大处）→ 水里取 max(气温, 4)
        public static Env EnvOf(Body b, WorldField w, EnvIndex ix = null)
        {
            var e = new Env { On = b.Alive && w?.Climate != null };
            if (!e.On) return e;
            var sp = Xianxia.Life.Species.Of(b);
            int big = b.Cell, mo = w.Month;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            int room = w.Shape != null ? w.Shape.RoomAt(fx, fy) : 0;
            float rt = room > 0 ? w.Shape.RoomTemp(room) : float.NaN;
            e.Ta = !float.IsNaN(rt) ? rt : w.Climate.Temp(big, mo, w.Anomaly != null ? w.Anomaly[big] : 0);
            if (w.Biota != null && w.Biota.Wet(big)) e.Ta = Math.Max(e.Ta, 4);
            e.Wind = room > 0 ? 0.1f : WindBase * w.Climate.WindSpeed(big, mo);   // 屋顶墙挡风
            e.Fur = mo >= 5 && mo <= 9 ? sp.FurS : sp.FurW;
            float A = Area(b.Mass), mx = Mx(b), my = My(b);
            if (ix != null)
            {
                if (ix.Worn.TryGetValue(b.Id, out var wl)) foreach (var t in wl) if (t.Worn && t.Holder == b.Id && t.At == Where.Body) e.Rclo += Insul(t, A);
                foreach (var t in ix.Fires) if (t.Burning) { var (x, y) = w.Matter.Pos(t); e.Fire += Radiant(t, MathF.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), e.Ta); }
            }
            else if (w.Matter != null) foreach (var t in w.Matter.All)
            {
                if (t.At == Where.Body && t.Holder == b.Id) { if (t.Worn) e.Rclo += Insul(t, A); }
                else if (t.Burning) { var (x, y) = w.Matter.Pos(t); e.Fire += Radiant(t, MathF.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), e.Ta); }
            }
            e.Water = w.Water != null && w.Water.Surf[big] >= RiverM3;
            return e;
        }

        // 一切身体同一体温式：基础产热（BasalW）+ 做功余热 + 发抖（≤ 物种上限 × 基础）+ 火 − 蒸发（出汗 / 喘，≤ 物种上限），
        //   经组织、衣 + 毛、表面换热散到气温。变温动物（基础小、不抖不汗）体温自然随环境
        static float Gs(Body b, Env e) => Area(b.Mass) / (Rtissue + e.Rclo + e.Fur + 1 / (7.7f + 8.3f * MathF.Sqrt(Math.Max(0, e.Wind))));   // W/K；表面换热 h = 辐射≈4.7 + 自然对流 3 + 强迫 8.3√v
        // 本体感的热平衡（意志预测用，与 Physio 同式）：此环境里撑得住的稳态体温、为撑住要发抖的功率 W
        public static (float tq, float shivW) Steady(Body b, Env e)
        {
            if (!e.On) return (37, 0);
            float basal = BasalW(b), G = Gs(b, e), smax = Xianxia.Life.Species.Of(b).ShiverMax;
            float t0 = e.Ta + (basal + e.Fire) / G; if (t0 >= 36.8f) return (Math.Min(t0, 37), 0);   // 不抖就够暖（热了出汗，这里不算）
            if (smax <= 0) return (t0, 0);
            float t1 = (G * e.Ta + basal * (1 + 3 * 36.8f) + e.Fire) / (G + 3 * basal);            // 抖得住：抖 = basal·3·(36.8 − Tc)
            if (3 * (36.8f - t1) <= smax) return (t1, basal * 3 * (36.8f - t1));
            return (e.Ta + (basal * (1 + smax) + e.Fire) / G, basal * smax);                       // 抖到顶也撑不住
        }
        // 失水 kg/s：呼吸、尿、皮肤。人约 2 L/天/60 kg（IOM 2004）；哺乳类水周转 ∝ M^0.82（Nagy & Peterson 1988）→ 按体重异速，以人定标；× 物种倍数（淡水鱼 0）
        public static float WaterLoss(Body b) => Xianxia.Life.Species.Of(b).WaterK * WaterBasal60 * MathF.Pow(Math.Max(1e-4f, b.Mass) / 60, 0.82f);

        // 推进 dt 秒；P = 机械功率 W（做功热 = P·(1/η − 1)，即 75 %）
        public static void Physio(Body b, float P, double dt)
        {
            if (!b.Alive || dt <= 0) return;
            var sp = Xianxia.Life.Species.Of(b);
            if (!b.Env.On)   // Env.On = 世界算了气候（EnvOf 对一切身体同式设）；不是人/兽标记
            {   // 无气候的世界（多代搭架、小测试）：只算出血
                for (double left = dt; left > 0 && b.Doom == null && b.Bleed > 0; left -= Step)
                { BleedFor(b, (float)Math.Min(Step, left)); if (b.Bled >= BleedDie * BloodVol(b)) b.Doom = "bleed"; }
                return;
            }
            var e = b.Env; float M = b.Mass, C = BodyCp * M, basal = BasalW(b), A = Area(M);
            float G = Gs(b, e), evapMax = sp.Evap * A / 3600, waterLoss = WaterLoss(b);
            float work = P * (1 / Xianxia.Act.Stamina.Eta - 1);
            for (double left = dt; left > 0 && b.Doom == null; left -= Step)
            {
                float h = (float)Math.Min(Step, left);
                float shiv = basal * Math.Clamp(3 * (36.8f - b.Tc), 0, sp.ShiverMax);
                float sweat = Math.Clamp((b.Tc - 37) / 3, 0, 1) * evapMax * (b.WaterLack > LackWeak * M ? 0.5f : 1);   // 每高 1 °C 开到上限的 1/3；缺水则减半
                float qin = basal + work + shiv + e.Fire - sweat * Latent;
                float teq = e.Ta + qin / G, t1 = teq + (b.Tc - teq) * MathF.Exp(-G * h / C);
                b.HeatMade += (double)(basal + work + shiv) * h; b.HeatFire += (double)e.Fire * h;
                b.HeatLost += (double)qin * h - (double)C * (t1 - b.Tc) + (double)sweat * Latent * h;   // 散失 = 收入 − 存下（含出汗蒸发）
                b.Tc = t1;
                b.Worked += shiv * h / Xianxia.Act.Stamina.JPerKg; b.Shivered += shiv * h / Xianxia.Act.Stamina.JPerKg;   // 发抖直接耗能（不经肌肉效率）
                float lost = (waterLoss + sweat) * h; b.WaterLack += lost; b.WaterOut += lost;
                BleedFor(b, h);
                if (b.WaterLack >= LackDie * M) b.Doom = "thirst";
                else if (b.Tc <= sp.ColdDeath) b.Doom = "cold";
                else if (b.Tc >= sp.HeatDeath) b.Doom = "heat";
                else if (b.Bled >= BleedDie * BloodVol(b)) b.Doom = "bleed";
            }
        }
        // 出血：流出的血 80 % 水、20 % 蛋白（干物）。身体按实重记：干物从身量扣（按身体的有机干物比折回湿重），水从身体的水扣（WaterLack 补差）——
        //   两本账都精确；失去的身量靠吃够长回（Grow），血量由 HealBody 回。原式：人只记缺水、蛋白从储备扣（身量不变），兽按干重扣、水从海来 → 一式
        static void BleedFor(Body b, float h)
        {
            if (b.Bleed <= 0) return;
            float k = MathF.Exp(-h / ClotTau), lost = b.Bleed * ClotTau * (1 - k);
            b.Bleed *= k; if (b.Bleed < 1e-7f) b.Bleed = 0;
            b.Bled += lost; b.BloodOut += lost;
            var sp = Xianxia.Life.Species.Of(b); float org = sp.DryFrac * (1 - sp.Mineral), dm = Math.Min(b.Mass, 0.2f * lost / org);
            b.Mass -= dm; b.WaterLack += 0.8f * lost - dm * (1 - sp.DryFrac);
        }

        // 结清：失水归海、血落地、判死
        public static void Flush(Body b, WorldField w)
        {
            if (b.WaterOut > 0 && w?.Water != null) { w.Water.Sea += b.WaterOut / 1000; b.WaterOut = 0; }
            FlushBlood(b, w);
            if (b.Doom != null && b.Alive) { var d = b.Doom; b.Doom = null; Die(b, w, d); }
        }
        static void FlushBlood(Body b, WorldField w)
        {
            if (b.BloodOut <= 1e-5f || w?.Matter == null) return;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            w.Matter.Make(fx, fy, (Comp.Water, 0.8f * b.BloodOut), (Comp.Protein, 0.2f * b.BloodOut));   // 流出的血落在地上
            b.BledOut += b.BloodOut; b.BloodOut = 0;
        }
        // 每月：切口、挫伤愈合，回血（血浆几天、红细胞四到六周）；蛋白缺则慢
        public static void HealBody(Body b)
        {
            float pn = ProtNeed(b), hf = pn > 0 ? Math.Clamp(1 - b.ProtDef / pn, 0.3f, 1) : 1;
            b.Wound *= 1 - 0.8f * hf; if (b.Wound < 1e-6f) b.Wound = 0;
            b.Bruise *= 1 - 0.6f * hf; if (b.Bruise < 1e-3f) b.Bruise = 0;
            b.Bled = Math.Max(0, b.Bled - 0.04f * b.Mass * hf);
        }
        // 身上的伤折成与经脉伤同一量纲
        // 各伤按「占致死量的份额」折：挫伤 / 致死挫伤（Work.BruiseDie，按体重）、失血 / 致死失血（BleedDie × 血量）。
        //   原式挫伤按份数直接加（致死 50 份）而失血到致死才 0.8 —— 量纲不一：挨几拳（3 份，致死量的 6 %）力气就剩四分之一
        public static float BodyHurt(Body b) => b.Bruise / (Xianxia.Act.Work.BruiseDie * Math.Max(1, b.Mass) / 60) + 100 * b.Wound + b.Bled / (BleedDie * Math.Max(1e-3f, BloodVol(b)));

        // 进身体的水：先补缺，多的尿走归海
        public static void Hydrate(Body b, float kg, WorldField w)
        {
            if (kg <= 0) return;
            float use = Math.Min(kg, b.WaterLack); b.WaterLack -= use;
            if (kg - use > 0 && w?.Water != null) w.Water.Sea += (kg - use) / 1000;
        }
        // 喝：手里盛水的东西，或水边（所在大格地表水够多）。返回喝下 kg
        public static float Drink(Body b, Thing src, float kg, WorldField w)
        {
            if (!b.Alive || kg <= 0) return 0;
            kg = Math.Min(kg, b.WaterLack + DrinkSlack * b.Mass);
            float take;
            if (src != null)
            {
                if (src.At != Where.Body || src.Holder != b.Id) return 0;
                take = Math.Min(kg, src.C[0]); src.C[0] -= take;
            }
            else
            {
                if (w?.Water == null || w.Water.Surf[b.Cell] < RiverM3) return 0;
                take = Math.Min(kg, w.Water.Surf[b.Cell] * 1000); float s0 = w.Water.Surf[b.Cell]; w.Water.Surf[b.Cell] = s0 - take / 1000; w.Water.Sea += ((double)s0 - w.Water.Surf[b.Cell]) - take / 1000.0;   // float 舍入的差记海
            }
            b.Drank += take; Hydrate(b, take, w);
            return take;
        }
    }
}
