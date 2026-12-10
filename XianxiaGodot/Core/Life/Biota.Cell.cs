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
            // 2. 植物：光从高往低分，最高的先拿（记下落到地面的光比例：种子发芽看它）
            float L = Cl.Sun[i] * SeasonLight(m) * (1 - Roofed(i)), L0 = L;
            float cap = W.GroundCap(i), gfill = cap > 0 ? W.Ground[i] / cap : 0;
            foreach (int s in _byHeight)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M <= 0) continue;
                float c = Cold[s][i];
                float tf = wet ? 0 : TempFit(sp, T, c), wf = Math.Clamp(gfill / sp.WetOpt, 0, 1);
                if (tf * wf > 0) { Regrow(s, i, a); M = Mass[s][i]; }
                float fs = Intercept(sp, M * LeafLeft(s, i));
                float P = PhotoK * Grow[s][i] * L * fs * tf * wf;
                L *= 1 - fs;
                float R = Maint(sp, s, i, M, T) * (tf * wf > 0 ? 1 : Dormant);
                a.Fixed += P; Prod[i] += P;
                float g0 = W.Ground[i], tw = Math.Min(g0, P * Transp / 1000f); W.Ground[i] = g0 - tw; a.Sea += (double)g0 - W.Ground[i];   // 按实际写回值记海（float 舍入也守恒，同 Water.Step）
                Budget(s, i, P, R, m, a);
                if (T > 0) Cold[s][i] += SelK * (TempFit(sp, T, c + 1) - TempFit(sp, T, c - 1));
            }
            Ground[i] = L0 > 0 ? L / L0 : 1;
            // 3. 成群小动物（兔、鱼）：按群走统一身体式（Herd.cs）
            for (int s = 0; s < NS; s++) if (Herds(s)) HerdMonth(s, i, m, T, wet, L0, a);
            // 4. 灵气、衰老死亡、种子烂
            for (int s = 0; s < NS; s++)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M > 0 && !Herds(s)) Kill(s, i, sp.Annual && m == 11 ? M : Deaths(s, i, M));
                if (Ed[s][i] > 0) { float d = Ed[s][i] * EdRot; Ed[s][i] -= d; Lit[i] += d; }
                QiStep(s, i);
            }
            // 5. 枯物照物质四律腐坏：温度、湿度定快慢；分解掉的养分留土里，灵气归地下
            if (Lit[i] > 0)
            {
                float tfac = T <= 0 ? 0.02f : MathF.Pow(2, (T - 20) / 10), wfac = Math.Clamp(rain / 60f, 0.2f, 1);
                float sh = Math.Min(1, LitRot * tfac * wfac), dl = Lit[i] * sh;
                for (int e = 0; e < 5; e++) { float q = LitQi[e][i] * sh; LitQi[e][i] -= q; _f.Under[e][i] += q; }
                WoodLit[i] -= WoodLit[i] * sh;
                Lit[i] -= dl; Nut[i] += NutK * dl; a.Resp += dl;
            }
        }
        [ThreadStatic] static float[] _q5;

        // 截光：叶面积指数 LAI = LeafK × 干重 / 面积；叶子长在树冠里，冠内叶面积指数约 CrownLAI，
        //   冠盖住的比例 = min(1, LAI / CrownLAI)，冠下按 Beer 定律截光、冠间空隙透光（稀树、林窗）。草本 LAI 早过冠值 → 与原式同。
        // 被啃掉的叶在生长季靠根里存的糖（非结构性碳水，多年生草根干重的 10–30 %，取 0.2；White 1973）重新长出：
        //   一月至多动用根里存的那份；合成新叶同样按 PlantGrowEff 耗掉一部分（呼出）。啃得太狠、月月动用，根就被耗空（过牧）
        public const float RootStore = 0.2f;
        void Regrow(int s, int i, Acc a)
        {
            var sp = Sp[s]; float M = Mass[s][i], r = Reach[s][i], lack = sp.EdibleFrac * M - r;
            if (lack <= 0) return;
            float x = Math.Min(lack, RootStore * (M - r)), cost = x * (1 - PlantGrowEff) / PlantGrowEff;
            cost = Math.Min(cost, M - r - x); if (cost < 0) return;
            Reach[s][i] = r + x; Mass[s][i] = M - cost; Nut[i] += NutK * cost; a.Resp += cost;
        }
        // 叶剩下的比例：被啃掉的叶不截光（啃得着的部分近似就是叶）
        //   树：啃得着的只是低处那部分叶（EdibleFrac 小于叶占比），啃光了高处的叶照样截光
        float LeafLeft(int s, int i) { var sp = Sp[s]; float M = Mass[s][i], lost = sp.EdibleFrac * M - Reach[s][i], leaf = Math.Max(sp.EdibleFrac, sp.Lmf) * M; return leaf > 0 ? Math.Clamp(1 - lost / leaf, 0, 1) : 1; }
        public static float Intercept(Species sp, float M)
        {
            float lai = sp.LeafK * M / Area; if (lai <= 0) return 0;
            float cover = Math.Min(1, lai / sp.CrownLAI);
            return cover * (1 - MathF.Exp(-lai / cover));
        }
        // 一个月死多少：每个个体每月死的概率 1 /（寿命月数）；个体是一棵一棵的（每棵 Adult × 体量倍数），
        //   少于几棵时按整棵死（同种子同历史的确定噪声抽），所以大树死是一下倒掉一棵、留下林窗；多的（草）就是平滑的平均。期望与原平均式相同。
        float Deaths(int s, int i, float M)
        {
            var sp = Sp[s]; float ind = sp.Adult * Size[s][i], n = Math.Max(1, M / ind), d = n / (sp.LifeYr * 12 * Size[s][i]);
            float k = MathF.Floor(d); if (Noise(i, _f.Tick, 97 + s) * 0.5f + 0.5f < d - k) k++;
            return Math.Min(M, k * M / n);
        }

        // 维持耗能 ∝ 个体体重^0.75 × 冷热系数；一群 = 总湿重 × 个体体重^-0.25
        float Maint(Species sp, int s, int i, float dry, float T)
            => sp.MaintK * dry * (1 + sp.WaterRatio) * MathF.Pow(sp.Adult * Size[s][i], -0.25f) * ColdF(sp, T, Cold[s][i]);

        // 花能量：E 先付维持；有余按养分长身体（繁殖季一部分长成种子/果/块根，动物长成新个体就是群量变多）；不够烧自身
        void Budget(int s, int i, float E, float R, int m, Acc a)
        {
            var sp = Sp[s]; float net = E - R;
            if (net >= 0)
            {
                float g = Math.Max(0, Math.Min(net * (sp.Plant ? PlantGrowEff : GrowEff), Nut[i] / NutK));   // 养分扣到 0 时 float 舍入可成 −1e-9：不许负长（原式让种子量成负、灵气按负总量分成 −1，第 9 年 NaN）
                a.Resp += E - g; Nut[i] -= NutK * g;
                if (sp.Repro > 0 && sp.InSeason(m)) { Ed[s][i] += g * sp.Repro; Mass[s][i] += g * (1 - sp.Repro); Grew(s, i, g * (1 - sp.Repro)); } else { Mass[s][i] += g; Grew(s, i, g); }
                Mutate(s, i, g);
            }
            else
            {
                float burn = Math.Min(-net, Mass[s][i]), tot = Mass[s][i] + Ed[s][i];
                float q = tot > 0 ? Qi[s][i] * (burn / tot) : 0; Qi[s][i] -= q; _f.AddQi(sp.Elem, i, q);
                Shrink(s, i, burn); Mass[s][i] -= burn; Nut[i] += NutK * burn; a.Resp += E + burn;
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
            float q = Qi[s][i] * (d / tot); Qi[s][i] -= q; LitQi[Sp[s].Elem][i] += q;
            Shrink(s, i, d); Mass[s][i] -= d; Lit[i] += d; if (Sp[s].Plant && Sp[s].Height >= 2) WoodLit[i] += d;
            if (Mass[s][i] < 1e-4f && Ed[s][i] <= 0) { Lit[i] += Mass[s][i]; LitQi[Sp[s].Elem][i] += Qi[s][i]; Mass[s][i] = 0; Qi[s][i] = 0; Reach[s][i] = 0; }
        }

        // 灵气：按未满程度从本格吸，按存量慢慢散回；容量 = 亲近 × 干重 × Matter.StoreK（与东西同一公式）
        void QiStep(int s, int i)
        {
            var sp = Sp[s]; int e = sp.Elem; float tot = Mass[s][i] + Ed[s][i], q = Qi[s][i];
            float cap = sp.Aff * tot * Matter.StoreK, F = Math.Max(0, _f.Field[e][i]);
            if (tot <= 0 || cap <= 0) { if (q > 0) { LitQi[e][i] += q; Qi[s][i] = 0; } return; }   // 量小到存不住（下溢）当没有
            float dq = AbsorbK * F * (1 - q / cap) - LeakK * q;
            dq = Math.Clamp(dq, -q, F);
            if (dq != 0) { _f.AddQi(e, i, -dq); Qi[s][i] = q + dq; }
        }

        // 能被吃的量：植物 = 种子/果/块根 + 植株能啃的部分；动物 = 全身
        public float Avail(int p, int i) => Sp[p].Plant ? Ed[p][i] + Math.Min(Reach[p][i], Mass[p][i]) : Mass[p][i];

        // 吃掉 p 在格 i 的 kg 干料（先吃种子/果，再吃植株）：折成能量返回；消化不了的成粪（进枯物），消化掉部分的养分排回土里；
        //   被吃部分的灵气加进 qi（由吃的一方处理：存得住就存，存不住散回）
        public float Consume(int p, int i, float kg, Species eater, float[] qi) => Consume(p, i, kg, eater, qi, out _, out _, out _);
        // 吃下：返回化掉的干物 kg（其余随粪成枯物）；energy = 糖当量能（不含蛋白，脂 × FatK）、pro = 可消化蛋白、water = 带的水（活体的水不另记账，从海来）。
        //   成分化掉的比例按吃者物种消化率（BodyRules.DigK，同人吃东西一式）
        [ThreadStatic] public static float Left;   // 上一次 Consume 抓多了、成残骸的干物（整只的猎物吃不完的部分）
        public float Consume(int p, int i, float kg, Species eater, float[] qi, out float energy, out float pro, out float water)
        {
            energy = pro = water = 0; Left = 0;
            var sp = Sp[p]; float tot = Mass[p][i] + Ed[p][i];
            float fe = Math.Min(kg, Ed[p][i]), fm = Math.Min(Math.Max(0, kg - fe), sp.Plant ? Math.Min(Reach[p][i], Mass[p][i]) : Mass[p][i]);
            if (Herds(p) && fm > 0)
            {   // 成群小动物被吃：整只地抓到够吃；抓多的（最后一只吃不下的部分）成残骸，灵气随量散回枯物
                float m0 = Mass[p][i], got = Math.Min(m0, EatHerd(p, i, fm)), left = got - Math.Min(fm, got); fm = Math.Min(fm, got);
                Left = left;
                if (left > 0 && m0 > 0) { float ql = Qi[p][i] * (left / m0); Qi[p][i] -= ql; LitQi[sp.Elem][i] += ql; Lit[i] += left; tot -= left; }
                Mass[p][i] = m0 - left;   // 下面照常减吃下的 fm；最后按群重算
            }
            float took = fe + fm; if (took <= 0 || tot <= 0) return 0;
            float q = Qi[p][i] * (took / tot); Qi[p][i] -= q; qi[sp.Elem] += q;
            Ed[p][i] -= fe; Mass[p][i] -= fm; if (sp.Plant) Reach[p][i] = Math.Max(0, Reach[p][i] - fm);
            if (Herds(p)) SyncMass(p, i);
            float fi = fe * sp.EdFiber + fm * sp.Fiber, pr = fe * sp.EdProtein + fm * sp.Protein, fa = fm * sp.Fat, su = fe * (1 - sp.EdFiber - sp.EdProtein) + fm * sp.Sugar;
            float dfi = fi * Xianxia.Body.BodyRules.DigK(eater, (int)Comp.Fiber, 0), dsu = su * Xianxia.Body.BodyRules.DigK(eater, (int)Comp.Sugar, 0), dfa = fa * Xianxia.Body.BodyRules.DigK(eater, (int)Comp.Fat, 0), dpr = pr * Xianxia.Body.BodyRules.DigK(eater, (int)Comp.Protein, 0);
            float d = Math.Min(took, dfi + dsu + dfa + dpr);
            energy = dfi + dsu + Comps.FatK * dfa; pro = dpr; water = fm * (sp.ReachWater >= 0 ? sp.ReachWater : sp.WaterRatio);
            Lit[i] += took - d; Nut[i] += NutK * d;
            return d;
        }

        // ---------- 枯枝（4a）：枯物里木质的那部分，人走近时一抱一抱地显成地上的东西（量从枯物里挪出，干物、灵气随走，水从海来） ----------
        //   一抱约 ArmKg（一捆枯枝 10 kg 上下，人一手抱得起）；一格地上同时只显一抱（其余仍在枯物里照常烂），拿走了下回再显
        public const float ArmKg = 10, DeadWater = 0.2f;   // 倒伏枯枝含水约 15–25 %（干基；风干木平衡含水率，USDA Wood Handbook）
        public Thing Deadwood(int i, int fx, int fy)
        {
            float kg = Math.Min(ArmKg, Math.Min(WoodLit[i], Lit[i]));
            if (kg < 1 || _f.Matter == null) return null;
            float f = kg / Lit[i]; var q = new float[5];
            for (int e = 0; e < 5; e++) { q[e] = LitQi[e][i] * f; LitQi[e][i] -= q[e]; }
            Lit[i] -= kg; WoodLit[i] -= kg;
            float wa = kg * DeadWater;
            var t = _f.Matter.Make(fx, fy, (Comp.Fiber, kg * 0.95f), (Comp.Sugar, kg * 0.03f), (Comp.Fat, kg * 0.02f), (Comp.Water, wa));   // 木：纤维 95 %（同松、阔叶的配比）
            W.Sea -= wa / 1000; t.Block = 0.3f;   // 一捆枝子松散
            for (int e = 0; e < 5; e++) t.Qi[e] += q[e];
            return t;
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
                float qq = all > 0 ? Qi[p][i] * (take / all) : 0; Qi[p][i] -= qq; q[sp.Elem] += qq;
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
