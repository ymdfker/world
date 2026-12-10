using System.Linq;
// 成群小动物（兔、鱼；物种数据 Big = false 的动物）：远处按群，近处按个体（统一身体设计 §2）。
//   群：每格按「出生月 × 性别」记一群：只数、平均体重、储备（储备 − 亏空，带符号）均值与离散、蛋白（储备 − 亏）、缺水、怀孕 / 哺乳只数。
//   每月对群的平均走与个体同一套身体式（BodyRules：需要量、发抖、蛋白、长身体、怀孕、分娩、哺乳、断奶、老死、渴、冻），吃按同一饱和捕食式、同一消化率。
//   【唯一近似】储备按「平均 + 离散度」的正态分布算：平均按同一式算出变化，整体平移；饿死的是分布里落到致死线（亏空 ≥ 一月基础需要）下的那一截，
//     存满的那一截截在上限（删失正态的矩）。离散度来自个体间采食量的差（变异系数 IntakeCV，估）与并回、混群。
//   （同出生月同性别的体重、缺水按群平均；群里怀孕 / 哺乳 / 都不是的三种各按同式算、再按矩并成一群。老死按寿元在 0.8–1.2 倍物种寿命间均匀（同 BodyRules.Born）的精确风险。）
//   个体化：有身体能感知到该格时（World.HerdSync）按群抽样成个体（Materialize），离开感知并回（Merge）：只数、干物、水、灵气守恒；同种子同结果。
//   账：群的有机干物 = Mass 层（干物账里）；活体的水同草木不另记账（成个体时水从海里来、并回时回海）；灵气在 Qi 层。
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Rules;

namespace Xianxia.Life
{
    using Body = Xianxia.Body.Body;

    public sealed class Cohort
    {
        public long Born; public bool F;
        public float N, M, R, Sd, Pr, WL;          // 只数；平均湿重 kg；储备−亏空 均值、标准差（糖当量 kg）；蛋白储备−亏 kg；缺水 kg
        public float[] Preg, Lact;                  // 怀孕第 k 月的只数；哺乳第 k 月的只数
        public Cohort(int g, int l) { Preg = new float[Math.Max(1, g)]; Lact = new float[Math.Max(1, l)]; }
        public float PregN { get { float s = 0; foreach (var v in Preg) s += v; return s; } }
        public float LactN { get { float s = 0; foreach (var v in Lact) s += v; return s; } }
        // 把 o（n 只）并进来：只数相加，均值按只数加权，离散按矩（含两群均值之差）
        public void Add(Cohort o, float n)
        {
            if (n <= 0) return;
            float t = N + n, a = N / t, b = n / t;
            float r = a * R + b * o.R, v = a * (Sd * Sd + R * R) + b * (o.Sd * o.Sd + o.R * o.R) - r * r;
            M = a * M + b * o.M; Pr = a * Pr + b * o.Pr; WL = a * WL + b * o.WL; R = r; Sd = MathF.Sqrt(Math.Max(0, v)); N = t;
            float f = o.N > 0 ? n / o.N : 0;
            for (int k = 0; k < Preg.Length && k < o.Preg.Length; k++) Preg[k] += o.Preg[k] * f;
            for (int k = 0; k < Lact.Length && k < o.Lact.Length; k++) Lact[k] += o.Lact[k] * f;
        }
        // 快照（扩散时别格读的）：并进来按快照
        public float SN, SM, SR, SSd, SPr, SWL; public float[] SPreg, SLact;
        public void Snap() { SN = N; SM = M; SR = R; SSd = Sd; SPr = Pr; SWL = WL; SPreg ??= new float[Preg.Length]; SLact ??= new float[Lact.Length]; Array.Copy(Preg, SPreg, Preg.Length); Array.Copy(Lact, SLact, Lact.Length); }
        public void AddSnap(Cohort o, float n)
        {
            if (n <= 0) return;
            float t = N + n, a = N / t, b = n / t;
            float r = a * R + b * o.SR, v = a * (Sd * Sd + R * R) + b * (o.SSd * o.SSd + o.SR * o.SR) - r * r;
            M = a * M + b * o.SM; Pr = a * Pr + b * o.SPr; WL = a * WL + b * o.SWL; R = r; Sd = MathF.Sqrt(Math.Max(0, v)); N = t;
            float f = o.SN > 0 ? n / o.SN : 0;
            for (int k = 0; k < Preg.Length && k < o.SPreg.Length; k++) Preg[k] += o.SPreg[k] * f;
            for (int k = 0; k < Lact.Length && k < o.SLact.Length; k++) Lact[k] += o.SLact[k] * f;
        }
        public void Scale(float f) { N *= f; for (int k = 0; k < Preg.Length; k++) Preg[k] *= f; for (int k = 0; k < Lact.Length; k++) Lact[k] *= f; }
        public Cohort Empty() => new Cohort(Preg.Length, Lact.Length) { Born = Born, F = F, M = M, R = R, Sd = Sd, Pr = Pr, WL = WL };
        // 从群里取出 k 只整只（怀孕第几月、哺乳第几月、都不是的各几只按只数比例、整只地抽）；into 非空则放进 into（均值照抄）
        public void Take(int k, ref ulong h, Cohort into)
        {
            if (k <= 0) return;
            float T = MathF.Round(N), none = MathF.Round(N - PregN - LactN); int r = k; int G = Preg.Length, L = Lact.Length;
            for (int j = 0; j <= G + L && r > 0; j++)
            {
                float bv = j < G ? Preg[j] : j < G + L ? Lact[j - G] : none;
                bv = MathF.Round(Math.Max(0, bv)); if (bv <= 0) continue;
                int x = j == G + L ? r : Rnd.Round(r * bv / Math.Max(bv, T), ref h);
                x = Math.Clamp(x, Math.Max(0, r - (int)(T - bv)), Math.Min((int)bv, r));
                T -= bv; r -= x;
                if (j < G) { Preg[j] -= x; if (into != null) into.Preg[j] += x; }
                else if (j < G + L) { Lact[j - G] -= x; if (into != null) into.Lact[j - G] += x; }
            }
            N -= k; if (into != null) into.N += k;
        }
    }

    // 整只的随机取整：期望 = x，结果只依赖种子（世界种子、月、格、群……），与线程先后无关
    public static class Rnd
    {
        public static ulong Mix(ulong z) { z += 0x9E3779B97F4A7C15UL; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
        public static ulong Hash(long a, long b, long c, long d, long e) => Mix(Mix(Mix(Mix(Mix((ulong)a) ^ (ulong)b) ^ (ulong)c) ^ (ulong)d) ^ (ulong)e);
        public static double U(ref ulong h) { h = Mix(h); return (h >> 11) * (1.0 / (1UL << 53)); }
        public static int Round(double x, ref ulong h) { if (x <= 0) return 0; double f = Math.Floor(x); return (int)f + (U(ref h) < x - f ? 1 : 0); }
    }

    public sealed partial class Biota
    {
        // 个体间采食量的变异系数（估：放牧兽个体日采食量变异常见 0.1–0.3，取中 0.2）——储备离散度的来源
        public const float IntakeCV = 0.2f;
        // 浮游（鱼食）的成分：浮游动植物干物蛋白约 50 %（藻类 30–60 %、浮游动物 50–70 %，Brett & Müller-Navarra 1997），其余按糖
        public const float PlanktonPro = 0.5f;
        public static bool Herds(int s) => s >= 0 && s < Sp.Length && !Sp[s].Plant && !Sp[s].Big;
        public List<Cohort>[][] Herd;                                  // [物种][格] → 各群（只有成群的物种有）
        public static float OrgFrac(Species sp) => sp.DryFrac * (1 - sp.Mineral);   // 每 kg 湿重的有机干物
        static int Gest(Species sp) => Math.Max(1, (int)MathF.Round(sp.Gestation));
        static int Wean(Species sp) => Math.Max(1, (int)MathF.Ceiling(sp.WeanYr * 12));
        // 本月里的年龄（同个体：BodyRules.Gestate 在 t 月末生下、t+1 月里 Age = 0，月末才长到 1/12）
        static float AgeOf(Cohort c, long tick) => (tick - c.Born - 1) / 12f;

        // 每月先算：各格「活动范围（物种 Range 格见方）里」的成年雄性只数、水边格数（盒形求和，前缀和）
        float[][] _malesR, _waterR;
        void HerdPre()
        {
            int GW = WorldField.GW, GH = WorldField.GH, n = GW * GH; long tick = _f.Tick;
            _malesR ??= new float[NS][]; _waterR ??= new float[NS][];
            var pre = new double[(GW + 1) * (GH + 1)];
            for (int s = 0; s < NS; s++)
            {
                if (!Herds(s)) continue; var sp = Sp[s]; int r = sp.Range;
                var mr = _malesR[s] ??= new float[n]; var wr = _waterR[s] ??= new float[n];
                for (int pass = 0; pass < 2; pass++)
                {
                    Array.Clear(pre, 0, pre.Length);
                    for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++)
                    {
                        int i = y * GW + x; double v = 0;
                        if (pass == 0) { var l = Herd[s][i]; if (l != null) foreach (var c in l) if (!c.F && AgeOf(c, tick) >= sp.FertileYr) v += c.N; }
                        else v = Wet(i) || W.Surf[i] >= BodyRules.RiverM3 ? 1 : 0;
                        pre[(y + 1) * (GW + 1) + x + 1] = v + pre[y * (GW + 1) + x + 1] + pre[(y + 1) * (GW + 1) + x] - pre[y * (GW + 1) + x];
                    }
                    var dst = pass == 0 ? mr : wr;
                    for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++)
                    {
                        int x0 = Math.Max(0, x - r), x1 = Math.Min(GW, x + r + 1), y0 = Math.Max(0, y - r), y1 = Math.Min(GH, y + r + 1);
                        dst[y * GW + x] = (float)(pre[y1 * (GW + 1) + x1] - pre[y0 * (GW + 1) + x1] - pre[y1 * (GW + 1) + x0] + pre[y0 * (GW + 1) + x0]);
                    }
                }
            }
        }

        void InitHerds()
        {
            int n = WorldField.GW * WorldField.GH; Herd = new List<Cohort>[NS][];
            for (int s = 0; s < NS; s++) if (Herds(s)) Herd[s] = new List<Cohort>[n];
        }
        public List<Cohort> HerdAt(int s, int i) => Herd[s]?[i];
        List<Cohort> HerdOf(int s, int i) => Herd[s][i] ??= new List<Cohort>();
        public void SyncMass(int s, int i)
        {
            var l = Herd[s][i]; float m = 0, k = OrgFrac(Sp[s]);
            if (l != null) { l.RemoveAll(c => c.N <= 1e-6f); foreach (var c in l) m += c.N * c.M * k; if (l.Count == 0) Herd[s][i] = null; }
            Mass[s][i] = m;
        }
        public float HerdCount(int s, int i) { var l = Herd[s]?[i]; float n = 0; if (l != null) foreach (var c in l) n += c.N; return n; }
        // 群里按比例少了 f（被啃食、被捉、落水）
        public void ScaleHerd(int s, int i, float keep)
        {
            var l = Herd[s][i]; if (l == null) return;
            foreach (var c in l) c.Scale(Math.Clamp(keep, 0, 1));
            SyncMass(s, i);
        }
        ulong H(int i, Cohort c, int salt) => Rnd.Hash(_f.Seed, _f.Tick, i, c.Born * 2 + (c.F ? 1 : 0), salt);
        // 被吃：要 kg 干物——一只一只地抓（抓哪群按只数比例，由种子定），抓到够吃为止；返回抓走的整只干物（可多于 kg，多的由吃者留成残骸）
        public float EatHerd(int s, int i, float kg)
        {
            var l = Herd[s][i]; if (l == null || kg <= 0) return 0;
            float k0 = OrgFrac(Sp[s]), got = 0; ulong h = Rnd.Hash(_f.Seed, _f.Tick, i, BitConverter.SingleToInt32Bits(kg), 11);
            while (got < kg)
            {
                float tot = 0; foreach (var c in l) tot += MathF.Floor(c.N + 1e-4f); if (tot < 1) break;
                double u = Rnd.U(ref h) * tot; Cohort pick = null;
                foreach (var c in l) { float w = MathF.Floor(c.N + 1e-4f); if (w <= 0) continue; pick = c; if (u < w) break; u -= w; }
                pick.Take(1, ref h, null); got += pick.M * k0;
            }
            SyncMass(s, i); return got;
        }
        Cohort Find(List<Cohort> l, long born, bool f) { foreach (var c in l) if (c.Born == born && c.F == f) return c; return null; }
        Cohort Into(int s, int i, long born, bool f)
        {
            var l = HerdOf(s, i); var c = Find(l, born, f); if (c != null) return c;
            var sp = Sp[s]; c = new Cohort(Gest(sp), Wean(sp)) { Born = born, F = f }; l.Add(c); return c;
        }

        // 外面放进来的成体（开局、测试）：干物折成只数，雌雄各半，年龄 = 能生育的年龄（储备满）
        float AddHerd(int s, int i, float dry)
        {
            var sp = Sp[s]; float age = Math.Max(sp.MatureYr, sp.FertileYr), M = sp.Adult, n = dry / (M * OrgFrac(sp));
            long born = _f.Tick - 1 - (long)MathF.Round(age * 12);
            float R = BodyRules.ReserveMonths * BodyRules.BasalMonth(sp, M), Pr = BodyRules.ProtResMonths * BodyRules.ProtNeedOf(sp, M);
            float put = 0;
            foreach (bool f in new[] { true, false })
            {
                ulong h = Rnd.Hash(_f.Seed, _f.Tick, i, born * 2 + (f ? 1 : 0), 7); int k = Rnd.Round(n / 2, ref h); if (k <= 0) continue;   // 整只
                var c = Into(s, i, born, f); var o = new Cohort(1, 1) { N = k, M = M, R = R, Pr = Pr };
                c.Add(o, k); put += k * M * OrgFrac(sp);
            }
            SyncMass(s, i); return put;
        }

        // ---------- 每月（Cell 里调，只动本格） ----------
        [ThreadStatic] static Body _sb; [ThreadStatic] static float[] _want, _milkIn; [ThreadStatic] static List<(float n, float m)> _born;
        static float Phi(float z) => 0.5f * (1 + Erf(z / MathF.Sqrt(2)));
        static float Pdf(float z) => MathF.Exp(-0.5f * z * z) / MathF.Sqrt(2 * MathF.PI);
        static float Erf(float x) { float t = 1 / (1 + 0.3275911f * Math.Abs(x)), y = 1 - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * MathF.Exp(-x * x); return x >= 0 ? y : -y; }   // Abramowitz & Stegun 7.1.26

        void HerdMonth(int s, int i, int m, float T, bool wet, float L0, Acc a)
        {
            var list = Herd[s][i]; var sp = Sp[s];
            if (list == null || list.Count == 0) { Mass[s][i] = 0; return; }
            if (sp.Aquatic != wet) { KillHerd(s, i, 1, a); return; }   // 鱼离水、兔落水
            long tick = _f.Tick; float mon = (float)Xianxia.Act.Clock.Month, J = Xianxia.Act.Stamina.JPerKg;
            var b = _sb ??= new Body(); b.Species = s; b.X = i % WorldField.GW + 0.5f; b.Y = i / WorldField.GW + 0.5f; b.Alive = true; b.Bigu = false; b.Tempered = 0; b.Dantian = 0;
            var env = new Env { On = true, Ta = wet ? Math.Max(T, 4) : T, Wind = BodyRules.WindBase * Cl.WindSpeed(i, m), Fur = m >= 5 && m <= 9 ? sp.FurS : sp.FurW };
            bool drink = _waterR[s][i] > 0;   // 活动范围（物种 Range 格）里有水边就去喝（同个体走去喝）
            int n = list.Count;
            // 2. 吃：能吃干食的按同一饱和捕食式、肠胃上限（同 Verbs.Graze）；浮游按本格浮游产量
            if (_want == null || _want.Length < n) { _want = new float[n * 2]; _milkIn = new float[n * 2]; } var want = _want; Array.Clear(want, 0, n); float Wt = 0, D = 0;
            if (sp.Feed != Feed.Plankton) foreach (int p in sp.Eats) D += Avail(p, i);
            for (int k = 0; k < n; k++)
            {
                var c = list[k]; float solid = Math.Clamp((AgeOf(c, tick) + 1f / 12 - sp.SolidYr) * 12, 0, 1);   // 这一月里能吃干食的那几成（月中才到能吃的年龄）
                if (c.N <= 0 || solid <= 0) continue;
                float im = BodyRules.IntakeMass(sp, c.M) * solid, per = sp.IntakeK * im; if (sp.Feed != Feed.Plankton) per = Math.Min(per, sp.Attack * im * D / (1 + sp.Handle * D));   // 同 Verbs.Graze
                want[k] = c.N * per; Wt += want[k];
            }
            float E = 0, P = 0, Wa = 0;
            if (Wt > 0)
            {
                if (sp.Feed == Feed.Plankton)
                {   // 浮游：光合产量（同原式：满光每格 PhotoK × 0.3）当月被吃掉的部分才算固定；固定要用养分，化掉的养分回土
                    float X = Math.Min(Math.Min(PhotoK * 0.3f * L0 * TempFit(sp, T, 0), Wt), Math.Max(0, Nut[i] / NutK));
                    float dsu = X * (1 - PlanktonPro) * BodyRules.DigK(sp, (int)Comp.Sugar, 0), dpr = X * PlanktonPro * BodyRules.DigK(sp, (int)Comp.Protein, 0);
                    a.Fixed += X; Prod[i] += X; Nut[i] -= NutK * X; Nut[i] += NutK * (dsu + dpr); a.Resp += dsu + dpr; Lit[i] += X - dsu - dpr;
                    E = dsu; P = dpr;
                }
                else if (D > 0)
                {
                    var q = _q5 ??= new float[5]; float dig = 0;
                    foreach (int p in sp.Eats) { float av = Avail(p, i); if (av <= 0) continue; dig += Consume(p, i, Wt * av / D, sp, q, out var e, out var pr, out var wa); E += e; P += pr; Wa += wa; }
                    a.Resp += dig;
                    for (int e = 0; e < 5; e++) { if (q[e] <= 0) continue; if (e == sp.Elem) Qi[s][i] += q[e]; else _f.AddQi(e, i, q[e]); q[e] = 0; }
                }
            }
            // 3. 奶：哺乳的母亲出奶（同 BodyRules.Nurse：一月至多 MilkMax，亏空时减半），按吃奶的崽要的分（基础 + 长身体 + 补储备，减去自己吃到的）
            var milkIn = _milkIn; Array.Clear(milkIn, 0, n); float supply = 0, demand = 0;
            for (int k = 0; k < n; k++)
            {
                var c = list[k]; if (c.N <= 0) continue;
                if (c.F && c.LactN > 0) { Setup(b, c, tick, -1); supply += c.LactN * BodyRules.MilkMax(b) * (c.R < 0 ? 0.5f : 1); }
                float suck = Math.Clamp((sp.WeanYr - AgeOf(c, tick)) * 12, 0, 1);   // 这一月里还吃奶的那几成
                if (suck > 0)
                {
                    Setup(b, c, tick, -1);
                    float d = BodyRules.Need(b) + BodyRules.GrowWant(b) + Math.Max(0, BodyRules.ReserveMonths * BodyRules.Need(b) - c.R) - (Wt > 0 ? E * want[k] / Wt / c.N : 0);
                    milkIn[k] = Math.Max(0, d) * suck * c.N; demand += milkIn[k];
                }
            }
            float given = Math.Min(supply, demand), mr = demand > 0 ? given / demand : 0, outR = supply > 0 ? given / supply : 0;
            // 4. 每群按身体式过一月（雌的分怀孕 / 哺乳 / 都不是三种各算）；分布：平移、截掉饿死的下尾、删失到储备上限
            var dead = 0f; float nutCap = Math.Max(0, Nut[i] / NutK);
            float meet = Math.Min(1, _malesR[s][i]);   // 活动范围里有到年龄的雄性：碰上的把握（不足一只按比例）
            var born = _born ??= new List<(float n, float m)>(); born.Clear();
            for (int k = 0; k < n; k++)
            {
                var c = list[k]; if (c.N <= 0) continue;
                float age1 = AgeOf(c, tick) + 1f / 12;
                // 老死：寿元在 [0.8, 1.2] × 物种寿命 间均匀（同 BodyRules.Born）→ 活到 age 的这一月里死的份额
                float lo = 0.8f * sp.LifeYr, hi = 1.2f * sp.LifeYr, a0 = Math.Max(age1 - 1f / 12, lo), old = age1 <= lo ? 0 : a0 >= hi ? 1 : Math.Min(1, (Math.Min(age1, hi) - a0) / (hi - a0));
                float pe = Wt > 0 ? E * want[k] / Wt / c.N : 0, pp = Wt > 0 ? P * want[k] / Wt / c.N : 0, pw = Wt > 0 ? Wa * want[k] / Wt / c.N : 0;
                float mi = milkIn[k] * mr / c.N;
                float preg = c.PregN, lact = c.LactN, none = Math.Max(0, c.N - preg - lact);
                var acc = new Cohort(Gest(sp), Wean(sp)) { Born = c.Born, F = c.F }; ulong h = H(i, c, 3);
                int G = Gest(sp), Wn = Wean(sp);
                for (int st = 0; st < 3; st++)
                {
                    float cnt = MathF.Round(st == 0 ? none : st == 1 ? preg : lact); if (cnt <= 0) continue;
                    Setup(b, c, tick, st == 1 ? tick - 1 : -1); b.Age = age1;
                    float mo = st == 2 ? BodyRules.MilkMax(b) * (c.R < 0 ? 0.5f : 1) * outR : 0;
                    float milkP = sp.MilkProt;
                    b.Eaten = pe + mi * (1 - milkP) - mo * (1 - milkP); b.EatenPro = pp + mi * milkP - mo * milkP;
                    var (tq, sh) = BodyRules.Steady(b, env); b.Worked = sh * mon / J;
                    b.WaterLack = c.WL + BodyRules.WaterLoss(b) * mon + (mo - mi) * BodyRules.MilkWaterPer(sp);   // 一月的失水、出奶带走的（吃奶的得到的）
                    float need = BodyRules.Need(b) + b.Worked, cap = BodyRules.ReserveMonths * need;
                    var (g, _) = BodyRules.MetabolizeCore(b, nutCap / cnt);   // 一只的；长成的有机干物 × 只数记账
                    nutCap -= g * cnt; a.Resp -= g * cnt; Nut[i] -= NutK * g * cnt;
                    b.WaterLack = drink ? 0 : Math.Max(0, b.WaterLack - pw);   // 一月里吃进的水抵失水与长身体的水（含代谢水），多的尿走；活动范围有水边则喝足
                    float mu = b.Reserve - b.Deficit, sd = MathF.Sqrt(c.Sd * c.Sd + IntakeCV * IntakeCV * pe * pe), line = -BodyRules.NeedBase(b);
                    float surv = 1, mS = mu, sS = sd;
                    if (sd < 1e-6f) { if (mu <= line) surv = 0; }
                    else
                    {
                        float z = (line - mu) / sd, Fz = Phi(z); surv = 1 - Fz;
                        if (surv > 1e-6f) { float lam = Pdf(z) / surv; mS = mu + sd * lam; sS = sd * MathF.Sqrt(Math.Max(0, 1 + z * lam - lam * lam)); }
                        if (sS > 1e-6f && cap > line)
                        {   // 删失在上限：E[min(X, cap)]、E[min(X, cap)²]
                            float bz = (cap - mS) / sS, Fb = Phi(bz), fb = Pdf(bz);
                            float e1 = mS * Fb - sS * fb + cap * (1 - Fb), e2 = (mS * mS + sS * sS) * Fb - sS * fb * (mS + cap) + cap * cap * (1 - Fb);
                            mS = e1; sS = MathF.Sqrt(Math.Max(0, e2 - e1 * e1));
                        }
                    }
                    if (sd < 1e-6f) mS = Math.Min(mS, cap);
                    if (b.WaterLack >= BodyRules.LackDie * b.Mass) surv = 0;   // 渴、冻：按群平均（同一群同处一格、同喝同冷）
                    else if (tq <= sp.ColdDeath) surv = 0;
                    surv *= 1 - old;
                    float Mb = b.Mass, alive = Rnd.Round(cnt * surv, ref h); dead += (cnt - alive) * Mb * OrgFrac(sp);
                    if (alive <= 0) continue;
                    // 活下来的是哪几只（怀孕 / 哺乳第几月）：整只地从各月里去掉死的
                    var sv = new Cohort(G, Wn) { N = cnt };
                    if (st == 1) Array.Copy(c.Preg, sv.Preg, G); else if (st == 2) Array.Copy(c.Lact, sv.Lact, Wn);
                    sv.Take((int)(cnt - alive), ref h, null);
                    if (st == 1)
                    {   // 怀孕：同 Gestate——满孕期的生下一窝，崽的身量从母亲身上出；分娩风险
                        float due = sv.Preg[G - 1], still = alive - due;
                        float litterKg = sp.Litter * sp.Birth;
                        if (due > 0) { born.Add((Rnd.Round(due * sp.Litter, ref h), sp.Birth)); }
                        float dueLive = due - Rnd.Round(due * BodyRules.BirthRisk, ref h); dead += (due - dueLive) * (Mb - litterKg) * OrgFrac(sp);
                        // 还没到日子的：怀孕月数 +1
                        for (int kk = G - 2; kk >= 0; kk--) acc.Preg[kk + 1] += sv.Preg[kk];
                        if (still > 0) acc.Add(new Cohort(1, 1) { N = still, M = Mb, R = mS, Sd = sS, Pr = b.ProtRes - b.ProtDef, WL = b.WaterLack }, still);
                        if (dueLive > 0)
                        {
                            var moms = new Cohort(G, Wn) { N = dueLive, M = Math.Max(sp.Birth, Mb - litterKg), R = mS, Sd = sS, Pr = b.ProtRes - b.ProtDef, WL = b.WaterLack };
                            if (sp.Lactates) moms.Lact[0] = dueLive;
                            acc.Add(moms, dueLive);
                        }
                        continue;
                    }
                    var part = new Cohort(G, Wn) { N = alive, M = Mb, R = mS, Sd = sS, Pr = b.ProtRes - b.ProtDef, WL = b.WaterLack };
                    if (st == 2) for (int kk = 0; kk < Wn - 1; kk++) part.Lact[kk + 1] = sv.Lact[kk];   // 哺乳月数 +1，满断奶的不再哺乳
                    acc.Add(part, alive);
                }
                // 发情受孕（同 Fertile + Conceive）：在发情季、到生育年龄、没怀没奶的雌性，格里有到年龄的雄性时按物种怀上概率
                if (acc.F && acc.N > 0 && meet > 0 && m >= sp.SeasonFrom && m <= sp.SeasonTo && age1 >= sp.FertileYr && age1 <= hi * sp.ReproEnd)
                {
                    float free = Math.Max(0, acc.N - acc.PregN - acc.LactN); acc.Preg[0] += Math.Min(MathF.Round(free), Rnd.Round(free * sp.ConceiveP * meet, ref h));
                }
                c.N = acc.N; c.M = acc.M; c.R = acc.R; c.Sd = acc.Sd; c.Pr = acc.Pr; c.WL = acc.WL; c.Preg = acc.Preg; c.Lact = acc.Lact;
            }
            // 生下的：雌雄各半，一群（本月出生）；初生储备同 BodyRules.Born
            float nb = 0; foreach (var (bn, _) in born) nb += bn;
            if (nb > 0)
            {
                float R0 = BodyRules.NewbornReserve * BodyRules.BasalMonth(sp, sp.Birth), P0 = BodyRules.ProtResMonths * BodyRules.ProtNeedOf(sp, sp.Birth);
                ulong hb = Rnd.Hash(_f.Seed, tick, i, tick * 2, 5); int nf = Rnd.Round(nb / 2, ref hb);   // 雌雄各半：整只
                foreach (bool f in new[] { true, false }) { int k = f ? nf : (int)nb - nf; if (k > 0) Into(s, i, tick, f).Add(new Cohort(1, 1) { N = k, M = sp.Birth, R = R0, Pr = P0 }, k); }
            }
            // 死的：有机干物成枯物，灵气按量随走
            float tot = Mass[s][i];
            if (dead > 0 && tot > 0) { float q = Qi[s][i] * Math.Min(1, dead / tot); Qi[s][i] -= q; LitQi[sp.Elem][i] += q; }
            SyncMass(s, i);
            Lit[i] += Math.Max(0, dead);   // 干物账：长的另记（呼出扣回）；崽从母出守恒；死的落成枯物
        }
        // b 设成群 c 的平均身体（只读身体式用）
        static void Setup(Body b, Cohort c, long tick, long pregAt)
        {
            b.Mass = c.M; b.Age = AgeOf(c, tick); b.Female = c.F; b.Life = float.MaxValue;
            b.Reserve = Math.Max(0, c.R); b.Deficit = Math.Max(0, -c.R); b.ProtRes = Math.Max(0, c.Pr); b.ProtDef = Math.Max(0, -c.Pr);
            b.WaterLack = c.WL; b.PregnantAt = pregAt; b.Wound = b.Bruise = 0; b.Stunt = 0; b.Eaten = b.EatenPro = b.Worked = b.Gulped = b.Milked = 0;
        }
        void KillHerd(int s, int i, float frac, Acc a)
        {
            float d = Mass[s][i] * frac; if (d <= 0) { Herd[s][i] = null; Mass[s][i] = 0; return; }
            float q = Qi[s][i] * frac; Qi[s][i] -= q; LitQi[Sp[s].Elem][i] += q; Lit[i] += d;
            ScaleHerd(s, i, 1 - frac);
        }

        // ---------- 扩散：每群每月往四邻走，期望 Disperse 份，按邻格吃的多少分（同原 MoveAnimals 的权重）；走的是整只（期望 n·p，取整随机、由种子定）；灵气随干物走 ----------
        //   两步并行：先按出发格算好往四邻各走哪几只（从本格群里取出，放进 Out），再按到达格把四邻的 Out 并进来
        float[] _hw, _hq; float[][] _hqo; List<Cohort>[][] _ho;
        void MoveHerd(int s)
        {
            var sp = Sp[s]; int GW = WorldField.GW, GH = WorldField.GH, N = GW * GH; float k0 = OrgFrac(sp);
            var wg = _hw ??= new float[N]; var qo = _hqo ??= new float[4][]; var ho = _ho ??= new List<Cohort>[4][];
            for (int k = 0; k < 4; k++) { qo[k] ??= new float[N]; ho[k] ??= new List<Cohort>[N]; }
            Par.For(0, GH, y =>
            {
                for (int i = y * GW, e = i + GW; i < e; i++)
                    if (_f.Terrain.Height[i] < 0 || Wet(i) != sp.Aquatic) { wg[i] = 0; } else { float food = 0; foreach (int p in sp.Eats) food += Avail(p, i); wg[i] = food + 0.01f; }
            });
            float d = sp.Disperse;
            int Nb(int i, int k) { int x = i % GW, y = i / GW; return k == 0 ? (x > 0 ? i - 1 : -1) : k == 1 ? (x < GW - 1 ? i + 1 : -1) : k == 2 ? (y > 0 ? i - GW : -1) : (y < GH - 1 ? i + GW : -1); }
            Par.For(0, GH, y =>
            {
                var f = new float[4];
                for (int i = y * GW, e = i + GW; i < e; i++)
                {
                    for (int k = 0; k < 4; k++) { ho[k][i] = null; qo[k][i] = 0; }
                    var l = Herd[s][i]; if (l == null) continue;
                    float sw = 0; for (int k = 0; k < 4; k++) { int j = Nb(i, k); f[k] = j >= 0 ? wg[j] : 0; sw += f[k]; }
                    if (sw <= 0) continue;
                    float tot = Mass[s][i], q = Qi[s][i], moved = 0;
                    foreach (var c in l)
                    {
                        float n0 = MathF.Round(c.N); if (n0 < 1) continue; ulong h = H(i, c, 1);
                        for (int k = 0; k < 4; k++)
                        {
                            if (f[k] <= 0) continue;
                            int x = Math.Min((int)MathF.Round(c.N), Rnd.Round(n0 * d * f[k] / sw, ref h)); if (x <= 0) continue;
                            var o = c.Empty(); c.Take(x, ref h, o);
                            (ho[k][i] ??= new List<Cohort>()).Add(o);
                            float dm = x * c.M * k0; moved += dm; qo[k][i] += tot > 0 ? q * Math.Min(1, dm / tot) : 0;
                        }
                    }
                    if (moved > 0) { float qs = 0; for (int k = 0; k < 4; k++) qs += qo[k][i]; Qi[s][i] = Math.Max(0, q - qs); SyncMass(s, i); }
                }
            });
            Par.For(0, GH, y =>
            {
                for (int j = y * GW, e = j + GW; j < e; j++)
                {
                    bool any = false;
                    for (int k = 0; k < 4; k++)
                    {
                        int i = Nb(j, k); if (i < 0) continue; int back = k ^ 1;   // 从 i 往 j 走的方向与 j 往 i 相反
                        var l = ho[back][i]; if (l == null) continue; any = true;
                        Qi[s][j] += qo[back][i];
                        var dst = Herd[s][j] ??= new List<Cohort>();
                        foreach (var o in l) { var t = Find(dst, o.Born, o.F); if (t == null) { t = new Cohort(o.Preg.Length, o.Lact.Length) { Born = o.Born, F = o.F }; dst.Add(t); } t.Add(o, o.N); }
                    }
                    if (any) SyncMass(s, j);
                }
            });
        }

        // ---------- 个体化与并回 ----------
        static readonly int[] NoXue = MakeNoXue();
        static int[] MakeNoXue() { var a = new int[Body.Xue]; Array.Fill(a, -1); return a; }
        static float Gauss(Random r) { double u = Math.Max(1e-12, r.NextDouble()), v = r.NextDouble(); return (float)(Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v)); }
        // 格 i 里 s 这一种的群抽成个体（整只的；不足一只的零头留在群里）：返回抽出的身体
        public List<Body> Materialize(int s, int i, Random r, int max = int.MaxValue)
        {
            var got = new List<Body>(); var l = Herd[s]?[i]; if (l == null) return got;
            var sp = Sp[s]; long tick = _f.Tick; float k0 = OrgFrac(sp);
            foreach (var c in l.ToArray())
            {
                int cnt = (int)MathF.Floor(c.N + 1e-4f); if (cnt <= 0) continue;
                float pregLeft = c.PregN, lactLeft = c.LactN;
                for (int j = 0; j < cnt && got.Count < max; j++)
                {
                    float age = AgeOf(c, tick);
                    Func<double> rng = r.NextDouble;
                    var b = BodyRules.Born(Beasts, i % WorldField.GW + (float)r.NextDouble(), i / WorldField.GW + (float)r.NextDouble(), age, tick, rng, NoXue, new float[Body.Xue], s);
                    b.BornTick = c.Born; b.Female = c.F; b.Mass = c.M;
                    float lo = Math.Max(age, 0.8f * sp.LifeYr), hi = 1.2f * sp.LifeYr; b.Life = lo >= hi ? age + 1f / 12 : lo + (hi - lo) * (float)r.NextDouble();
                    float rv = c.R + c.Sd * Gauss(r); b.Reserve = Math.Max(0, rv); b.Deficit = Math.Max(0, -rv);
                    b.ProtRes = Math.Max(0, c.Pr); b.ProtDef = Math.Max(0, -c.Pr); b.WaterLack = c.WL;
                    b.Drive = Drive.Roll(Drive.Beast, rng);
                    // 怀孕、哺乳的依次派给前几只
                    if (c.F && pregLeft >= 1 - 1e-4f) { int kk = 0; for (int q = c.Preg.Length - 1; q >= 0; q--) if (c.Preg[q] >= 1 - 1e-4f) { kk = q; break; } b.PregnantAt = tick - kk; b.PregFather = 0; c.Preg[kk] -= 1; pregLeft -= 1; }
                    else if (c.F && lactLeft >= 1 - 1e-4f) { int kk = 0; for (int q = 0; q < c.Lact.Length; q++) if (c.Lact[q] >= 1 - 1e-4f) { kk = q; break; } b.LactUntil = tick + 1; c.Lact[kk] -= 1; lactLeft -= 1; }
                    // 账：干物从群挪到身体（都在干物账里）；灵气按量从群出，凡兽存不住散回所在格；身体的水从海里来（活体的水不另记，成个体才进水账）
                    float dry = b.Mass * k0, tot = Mass[s][i], q0 = tot > 0 ? Qi[s][i] * Math.Min(1, dry / tot) : 0;
                    Qi[s][i] -= q0; _f.AddQi(sp.Elem, i, q0);
                    if (W != null) W.Sea -= BodyRules.BodyWater(b) / 1000;
                    c.N -= 1; Mass[s][i] = Math.Max(0, tot - dry);
                    got.Add(b);
                }
            }
            SyncMass(s, i);
            return got;
        }
        // 身体并回所在格的群（出生月、性别同的一群）：只数、干物、水、灵气相加；身体从世上除名
        public void Merge(Body b)
        {
            int s = b.Species, i = b.Cell; var sp = Sp[s]; long tick = _f.Tick;
            long born = tick - 1 - (long)MathF.Round(b.Age * 12);   // 出生月按年龄（同 AgeOf）
            var c = Into(s, i, born, b.Female);
            var o = new Cohort(c.Preg.Length, c.Lact.Length) { N = 1, M = b.Mass, R = b.Reserve - b.Deficit, Pr = b.ProtRes - b.ProtDef, WL = b.WaterLack };
            if (b.PregnantAt >= 0) o.Preg[(int)Math.Clamp(tick - b.PregnantAt, 0, o.Preg.Length - 1)] = 1;
            else if (BodyRules.Lactating(b, tick)) o.Lact[0] = 1;
            c.Add(o, 1);
            Qi[s][i] += b.AllQi; for (int e = 0; e < 5; e++) b.QiE[e] = 0; b.Tempered = b.Dantian = b.Core = 0; Array.Clear(b.XueFill, 0, b.XueFill.Length);
            if (W != null) W.Sea += BodyRules.BodyWater(b) / 1000;
            SyncMass(s, i);
            b.Mass = 0; b.WaterLack = 0; b.Alive = false; b.Cause = "merged";
            Beasts.Remove(b);
        }
        // 格里成个体的这一种有几只（World.HerdSync 每片更新；感知与「捉」读）
        public readonly Dictionary<int, int>[] Indiv = Enumerable.Range(0, Species.All.Length).Select(_ => new Dictionary<int, int>()).ToArray();   // 按物种
    }
}
