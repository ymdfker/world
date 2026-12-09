// 一格一个月（只动本格，按行并行）：养分来源（腐殖、风化）→ 光从高往低分 → 取能量（光合 / 浮游 / 进食）→ 花能量（维持、长身体、繁殖）
//   → 自然选择与变异 → 灵气吸放 → 衰老死亡变枯物 → 枯物腐坏还土。海与账按行累计。
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        void Cell(int i, int m, Acc a)
        {
            Prod[i] = 0;
            if (_f.Terrain.Height[i] < 0) return;
            float an = _f.Anomaly != null ? _f.Anomaly[i] : 0;
            float T = Cl.Temp(i, m, an), rain = Cl.Rain(i, m, an);
            // 1. 养分来源：东西烂成的腐殖并进土里（腐殖分解，养分留下）；岩石风化
            var hum = _f.Matter?.Humus;
            if (hum != null && hum[i] > 0) { Nut[i] += NutK * hum[i]; a.Resp += hum[i]; hum[i] = 0; }
            float wz = WeatherK * RockWeather(_f.Terrain.Rock[i]) * Math.Clamp(T / 15f, 0, 2) * Math.Clamp(rain / 60f, 0, 1);
            Nut[i] += wz; a.Weather += wz;
            bool wet = Wet(i);
            // 2. 植物：光从高往低分，最高的先拿
            float L = Cl.Sun[i] * SeasonLight(m) * (1 - Roofed(i)), L0 = L;
            float cap = W.GroundCap(i), gfill = cap > 0 ? W.Ground[i] / cap : 0;
            foreach (int s in _byHeight)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M <= 0) continue;
                float c = Cold[s][i];
                float tf = wet ? 0 : TempFit(sp, T, c), wf = Math.Clamp(gfill / sp.WetOpt, 0, 1);
                float fs = 1 - MathF.Exp(-sp.LeafK * M / Area);
                float P = PhotoK * Grow[s][i] * L * fs * tf * wf;
                L *= 1 - fs;
                float R = Maint(sp, s, i, M, T) * (tf * wf > 0 ? 1 : Dormant);
                a.Fixed += P; Prod[i] += P;
                float tw = Math.Min(W.Ground[i], P * Transp / 1000f); W.Ground[i] -= tw; a.Sea += tw;
                Budget(s, i, P, R, m, a);
                if (T > 0) Cold[s][i] += SelK * (TempFit(sp, T, c + 1) - TempFit(sp, T, c - 1));
            }
            // 3. 动物群：鱼吃水里的浮游（只在水里）；兔按饱和捕食吃本格的草谷根灌
            for (int s = Species.Fish; s < NS; s++)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M <= 0) continue;
                if (sp.Aquatic != wet) { Kill(s, i, M); continue; }   // 鱼离水、兔落水
                float c = Cold[s][i], E;
                if (sp.Feed == Feed.Plankton) { E = PhotoK * 0.3f * Grow[s][i] * L0 * TempFit(sp, T, c); a.Fixed += E; Prod[i] += E; }
                else
                {
                    float D = 0; foreach (int p in sp.Eats) D += Avail(p, i);
                    E = 0;
                    if (D > 0)
                    {
                        float want = Math.Min(sp.Attack * Grow[s][i] * M * (1 + sp.WaterRatio) * D / (1 + sp.Handle * D), sp.IntakeK * M * (1 + sp.WaterRatio));   // 肠胃上限 ∝ 群体活重
                        var q = _q5 ??= new float[5];
                        foreach (int p in sp.Eats) E += Consume(p, i, want * Avail(p, i) / D, sp, q);
                        for (int e = 0; e < 5; e++) { if (q[e] <= 0) continue; if (e == sp.Elem) Qi[s][i] += q[e]; else _f.AddQi(e, i, q[e]); q[e] = 0; }
                    }
                }
                Budget(s, i, E, Maint(sp, s, i, M, T), m, a);
                Cold[s][i] += SelK * (ColdF(sp, T, c - 1) - ColdF(sp, T, c + 1));
            }
            // 4. 灵气、衰老死亡、种子烂
            for (int s = 0; s < NS; s++)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M > 0) Kill(s, i, sp.Annual && m == 11 ? M : M / (sp.LifeYr * 12 * Size[s][i]));
                if (Ed[s][i] > 0) { float d = Ed[s][i] * EdRot; Ed[s][i] -= d; Lit[i] += d; }
                QiStep(s, i);
            }
            // 5. 枯物照物质四律腐坏：温度、湿度定快慢；分解掉的养分留土里，灵气归地下
            if (Lit[i] > 0)
            {
                float tfac = T <= 0 ? 0.02f : MathF.Pow(2, (T - 20) / 10), wfac = Math.Clamp(rain / 60f, 0.2f, 1);
                float sh = Math.Min(1, LitRot * tfac * wfac), dl = Lit[i] * sh;
                for (int e = 0; e < 5; e++) { float q = LitQi[e][i] * sh; LitQi[e][i] -= q; _f.Under[e][i] += q; }
                Lit[i] -= dl; Nut[i] += NutK * dl; a.Resp += dl;
            }
        }
        [ThreadStatic] static float[] _q5;

        // 维持耗能 ∝ 个体体重^0.75 × 冷热系数；一群 = 总湿重 × 个体体重^-0.25
        float Maint(Species sp, int s, int i, float dry, float T)
            => sp.MaintK * dry * (1 + sp.WaterRatio) * MathF.Pow(sp.Adult * Size[s][i], -0.25f) * ColdF(sp, T, Cold[s][i]);

        // 花能量：E 先付维持；有余按养分长身体（繁殖季一部分长成种子/果/块根，动物长成新个体就是群量变多）；不够烧自身
        void Budget(int s, int i, float E, float R, int m, Acc a)
        {
            var sp = Sp[s]; float net = E - R;
            if (net >= 0)
            {
                float g = Math.Min(net * (sp.Plant ? 1 : GrowEff), Nut[i] / NutK);
                a.Resp += E - g; Nut[i] -= NutK * g;
                if (sp.Repro > 0 && sp.InSeason(m)) { Ed[s][i] += g * sp.Repro; Mass[s][i] += g * (1 - sp.Repro); } else Mass[s][i] += g;
                Mutate(s, i, g);
            }
            else
            {
                float burn = Math.Min(-net, Mass[s][i]), tot = Mass[s][i] + Ed[s][i];
                float q = tot > 0 ? Qi[s][i] * burn / tot : 0; Qi[s][i] -= q; _f.AddQi(sp.Elem, i, q);
                Mass[s][i] -= burn; Nut[i] += NutK * burn; a.Resp += E + burn;
            }
        }

        void Mutate(int s, int i, float g)
        {
            float tot = Mass[s][i] + Ed[s][i]; if (g <= 0 || tot <= 0) return;
            float r = Math.Min(1, g / tot) * MutK; long t = _f.Tick;
            Cold[s][i] += r * Sp[s].TWidth * Noise(i, t, s * 3);
            Grow[s][i] *= 1 + r * Noise(i, t, s * 3 + 1);
            Size[s][i] *= 1 + r * Noise(i, t, s * 3 + 2);
        }

        // 死：干重变枯物，带走按量分到的灵气
        void Kill(int s, int i, float d)
        {
            float tot = Mass[s][i] + Ed[s][i]; d = Math.Min(d, Mass[s][i]); if (d <= 0) return;
            float q = Qi[s][i] * d / tot; Qi[s][i] -= q; LitQi[Sp[s].Elem][i] += q;
            Mass[s][i] -= d; Lit[i] += d;
            if (Mass[s][i] < 1e-4f && Ed[s][i] <= 0) { Lit[i] += Mass[s][i]; LitQi[Sp[s].Elem][i] += Qi[s][i]; Mass[s][i] = 0; Qi[s][i] = 0; }
        }

        // 灵气：按未满程度从本格吸，按存量慢慢散回；容量 = 亲近 × 干重 × Matter.StoreK（与东西同一公式）
        void QiStep(int s, int i)
        {
            var sp = Sp[s]; int e = sp.Elem; float tot = Mass[s][i] + Ed[s][i], q = Qi[s][i];
            if (tot <= 0) { if (q > 0) { LitQi[e][i] += q; Qi[s][i] = 0; } return; }
            float cap = sp.Aff * tot * Matter.StoreK, F = Math.Max(0, _f.Field[e][i]);
            float dq = AbsorbK * F * (1 - q / cap) - LeakK * q;
            dq = Math.Clamp(dq, -q, F);
            if (dq != 0) { _f.AddQi(e, i, -dq); Qi[s][i] = q + dq; }
        }

        // 能被吃的量：植物 = 种子/果/块根 + 植株能啃的部分；动物 = 全身
        public float Avail(int p, int i) => Sp[p].Plant ? Ed[p][i] + Sp[p].EdibleFrac * Mass[p][i] : Mass[p][i];

        // 吃掉 p 在格 i 的 kg 干料（先吃种子/果，再吃植株）：折成能量返回；消化不了的成粪（进枯物），消化掉部分的养分排回土里；
        //   被吃部分的灵气加进 qi（由吃的一方处理：存得住就存，存不住散回）
        public float Consume(int p, int i, float kg, Species eater, float[] qi)
        {
            var sp = Sp[p]; float tot = Mass[p][i] + Ed[p][i];
            float fe = Math.Min(kg, Ed[p][i]), fm = Math.Min(Math.Max(0, kg - fe), sp.Plant ? sp.EdibleFrac * Mass[p][i] : Mass[p][i]);
            float took = fe + fm; if (took <= 0 || tot <= 0) return 0;
            float q = Qi[p][i] * took / tot; Qi[p][i] -= q; qi[sp.Elem] += q;
            Ed[p][i] -= fe; Mass[p][i] -= fm;
            float E = Math.Min(took, fe * eater.EnergyOf(sp, true) + fm * eater.EnergyOf(sp, false));
            Lit[i] += took - E; Nut[i] += NutK * E;
            return E;
        }

        // ---------- 摘（4a）：人用手把草木的种子 / 果 / 块根拉下来 ----------
        public static readonly int[] Picked = { Species.Grain, Species.Tuber, Species.Fruit };
        public const float GrainWater = 0.14f;   // 熟谷粒含水（kg 水 / kg 干）；果、块根按物种 WaterRatio
        // 格 i 里摘得下的干重 kg
        public float Ripe(int i) { float s = 0; foreach (int p in Picked) s += Ed[p][i]; return s; }
        // 摘下 kg 干重（各种按量分摊）成一件东西放在 (fx, fy)：干物从草木转进东西，水从海来（同 Beast.Corpse），灵气随物走
        public Thing Pick(int i, float kg, int fx, int fy)
        {
            float tot = Ripe(i); kg = Math.Min(kg, tot);
            if (kg <= 1e-6f || _f.Matter == null) return null;
            float fi = 0, su = 0, pr = 0, wa = 0; var q = new float[5];
            foreach (int p in Picked)
            {
                float e = Ed[p][i]; if (e <= 0) continue;
                var sp = Sp[p]; float take = e * kg / tot, all = Mass[p][i] + e;
                float qq = all > 0 ? Qi[p][i] * take / all : 0; Qi[p][i] -= qq; q[sp.Elem] += qq;
                Ed[p][i] -= take;
                fi += take * sp.EdFiber; pr += take * sp.EdProtein; su += take * (1 - sp.EdFiber - sp.EdProtein);
                wa += take * (p == Species.Grain ? GrainWater : sp.WaterRatio);
            }
            var t = _f.Matter.Make(fx, fy, (Comp.Fiber, fi), (Comp.Sugar, su), (Comp.Protein, pr), (Comp.Water, wa));
            W.Sea -= wa / 1000;
            for (int e = 0; e < 5; e++) t.Qi[e] += q[e];
            return t;
        }
    }
}
