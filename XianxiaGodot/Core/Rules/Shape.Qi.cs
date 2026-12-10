// 灵气的形状（阶段 1b-2b-2）之二：动过的大格里，天地灵气按 1 m 细格的空气存、按细格算。不变式：Field[e][大格] = 细格空气灵气之和。
//   粗步（WorldField.StepElem）照旧按大格算；这个月大格的增减拆两份：上下（灵脉冒出、沉降）均摊到全部细格；
//   水平（扩散、风）只摊到从大格边上能走到的细格（墙几乎不透）——围起来的屋子不会被粗步「瞬移」灌进去。
//   然后在细格上松弛 QiRelax 遍：细格空气互扩（墙格透过率 0.05）、边上细格与没动过的邻大格成对交换、东西与所在细格交换、相邻东西接触传导（∝ 较小的亲近）。
//   交换都按「势 = 量 / 容量」从高往低流，每次挪的量 = k·(p1−p2)·c1c2/(c1+c2)，两边同时记账，五行各自守恒。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        public const int QiRelax = 30;
        public const float AirCap = 1f, AirK = 0.2f, EdgeK = 0.2f, ThingAirK = 0.5f, ContactK = 1f, WallPerm = 0.05f;

        // 大格灵气均匀铺进细格（QiField 还没接上时留空，之后由 EnsureQi 补）
        void InitQ(Patch p)
        {
            if (QiField == null || p.Q != null) return;
            p.Q = new float[5][];
            for (int e = 0; e < 5; e++) { p.Q[e] = new float[Patch.NN]; float v = QiField[e][p.Big] / Patch.NN; for (int k = 0; k < Patch.NN; k++) p.Q[e][k] = v; }
        }
        public void EnsureQi() { if (QiField != null) foreach (var p in Patches.Values) InitQ(p); }

        float Perm(Patch p, int k) => Solid(p.Parts[k]) ? WallPerm : 1f;

        public float QiPotential(int fx, int fy, int e)
        {
            var p = Get(BigOf(fx, fy));
            if (p == null || p.Q == null) return QiField[e][BigOf(fx, fy)] / (Patch.NN * AirCap);
            return p.Q[e][LocalOf(fx, fy)] / AirCap;
        }

        // 两边按「量 / 容量」拉平：k·(Q1/c1 − Q2/c2)·c1c2/(c1+c2) = k·(Q1·c2 − Q2·c1)/(c1 + c2)；写成后式不除以容量 →
        //   东西烂到只剩一点（容量 ~1e-40）时，原式 Q/c 溢成 ∞、再乘 0 成 NaN，灵气账从此 NaN（4a 第 9 年）
        static float MoveQ(float q1, float c1, float q2, float c2, float k) => c1 <= 0 || c2 <= 0 ? 0 : (float)(k * ((double)q1 * c2 - (double)q2 * c1) / ((double)c1 + c2));

        // 从大格边上走得到的细格（透过率 ≥ 0.5 的连通块）
        bool[] EdgeReach(Patch p)
        {
            var r = new bool[Patch.NN]; var q = new Queue<int>();
            for (int k = 0; k < Patch.NN; k++) { int x = k % N, y = k / N; if ((x == 0 || y == 0 || x == N - 1 || y == N - 1) && Perm(p, k) >= 0.5f) { r[k] = true; q.Enqueue(k); } }
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % N, y = k / N;
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= N || ny >= N) continue;
                    int kn = ny * N + nx; if (r[kn] || Perm(p, kn) < 0.5f) continue;
                    r[kn] = true; q.Enqueue(kn);
                }
            }
            return r;
        }

        // 粗步的增减分摊：vert 均摊到所有细格；horiz 增加摊到边上走得到的细格，减少按量比例扣
        public void QiAfterCoarse(int e, float[] vert, float[] horiz)
        {
            foreach (var p in Patches.Values)
            {
                if (p.Q == null) continue;   // 并行中不在这里建；Step 开头的 EnsureQi 已补齐
                var q = p.Q[e]; int b = p.Big;
                Spread(q, vert[b], null); vert[b] = 0;
                Spread(q, horiz[b], EdgeReach(p)); horiz[b] = 0;
            }
        }
        static void Spread(float[] q, float d, bool[] only)
        {
            if (d == 0) return;
            if (d > 0)
            {
                int c = 0; for (int k = 0; k < q.Length; k++) if (only == null || only[k]) c++;
                if (c == 0) { only = null; c = q.Length; }
                for (int k = 0; k < q.Length; k++) if (only == null || only[k]) q[k] += d / c;
            }
            else
            {
                float s = 0; foreach (var v in q) s += v; if (s <= 0) return;
                float r = Math.Min(1, -d / s); for (int k = 0; k < q.Length; k++) q[k] -= q[k] * r;
            }
        }

        public void QiStepAll() { EnsureQi(); for (int e = 0; e < 5; e++) QiRelaxElem(e); }

        // 细格上松弛一个月。先把这个月不变的东西（透过率、邻大格、东西的容量与接触对）算好，再跑 QiRelax 遍
        public void QiRelaxElem(int e)
        {
            if (QiField == null) return;
            var f = QiField[e]; int W = WorldField.GW, GHt = WorldField.GH;
            var ps = new List<Patch>(Patches.Count); foreach (var p in Patches.Values) if (p.Q != null) ps.Add(p);
            int np = ps.Count; if (np == 0) return;
            var pidx2 = new Dictionary<int, int>(np); for (int pi = 0; pi < np; pi++) pidx2[ps[pi].Big] = pi;
            var perm = new float[np][]; var nbP = new Patch[np * 4]; var nbJ = new int[np * 4];   // 东北西南：有细格的邻大格 / 没动过的邻大格下标（-1 无）
            for (int pi = 0; pi < np; pi++)
            {
                var p = ps[pi]; var pm = perm[pi] = new float[Patch.NN];
                for (int k = 0; k < Patch.NN; k++) pm[k] = Perm(p, k);
                int bx = p.Big % W, by = p.Big / W, d = 0;
                foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
                {
                    int nx = bx + dx, ny = by + dy, s4 = pi * 4 + d++; nbP[s4] = null; nbJ[s4] = -1;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= GHt) continue;
                    int j = ny * W + nx; var pn = Get(j);
                    if (pn != null) { if (pn.Q != null) nbP[s4] = pn; }
                    else if (!Owned[j]) nbJ[s4] = j;
                }
            }
            // 东西：与所在细格空气交换；与东、北相邻细格里的东西接触传导
            var tq = new List<(int pi, int k, Thing t, float c)>(); var cp = new List<(Thing a, float ca, Thing b, float cb, float k)>();
            if (Matter != null)
            {
                var at = new Dictionary<long, List<(Thing t, float c)>>();
                foreach (var t in Matter.All)
                {
                    if (t.At == Where.Inside) continue;
                    var (tx, ty) = Matter.Cell(t);                    // 身上的东西在持有者所在格
                    if (!InFine(tx, ty) || !pidx2.TryGetValue(BigOf(tx, ty), out int pi)) continue;
                    float ct = Matter.Capacity(t, e); if (ct <= 0) continue;
                    tq.Add((pi, LocalOf(tx, ty), t, ct));
                    long key = ((long)ty << 32) | (uint)tx; if (!at.TryGetValue(key, out var l)) at[key] = l = new List<(Thing, float)>(); l.Add((t, ct));
                }
                foreach (var (_, _, t, ct) in tq)
                    foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                        if (Matter.Cell(t) is var (tx, ty) && at.TryGetValue(((long)(ty + dy) << 32) | (uint)(tx + dx), out var nb))
                            foreach (var (o, co) in nb)
                                cp.Add((t, ct, o, co, Math.Min(1f, ContactK * Math.Min(Matter.Affinity(t, e), Matter.Affinity(o, e)))));   // k ≤ 1：成对交换不过冲
            }
            const float hk = AirK * 0.5f;   // 两格空气容量都是 1：c1c2/(c1+c2) = 1/2
            float ce = Patch.NN * AirCap, edgeF = EdgeK * AirCap * ce / (AirCap + ce);
            for (int it = 0; it < QiRelax; it++)
            {
                for (int pi = 0; pi < np; pi++)
                {
                    var p = ps[pi]; var q = p.Q[e]; var pm = perm[pi]; int big = p.Big;
                    Patch pE = nbP[pi * 4], pN = nbP[pi * 4 + 1]; int jE = nbJ[pi * 4], jN = nbJ[pi * 4 + 1], jW = nbJ[pi * 4 + 2], jS = nbJ[pi * 4 + 3];
                    float fE = jE >= 0 ? f[jE] / ce : 0, fN = jN >= 0 ? f[jN] / ce : 0, fW = jW >= 0 ? f[jW] / ce : 0, fS = jS >= 0 ? f[jS] / ce : 0;
                    float[] pmE = pE != null ? perm[pidx2[pE.Big]] : null, pmN = pN != null ? perm[pidx2[pN.Big]] : null;
                    float dE = 0, dN = 0, dW = 0, dS = 0, dSelf = 0;
                    for (int y = 0, k = 0; y < N; y++)
                        for (int x = 0; x < N; x++, k++)
                        {
                            float pk = pm[k];
                            if (x < N - 1) { float mv = hk * Math.Min(pk, pm[k + 1]) * (q[k] - q[k + 1]); q[k] -= mv; q[k + 1] += mv; }
                            else if (pE != null) { int kn = y * N; var qn = pE.Q[e]; float mv = hk * Math.Min(pk, pmE[kn]) * (q[k] - qn[kn]); q[k] -= mv; qn[kn] += mv; dSelf -= mv; f[pE.Big] += mv; }
                            else if (jE >= 0) { float mv = edgeF * pk * (q[k] / AirCap - fE); q[k] -= mv; dSelf -= mv; dE += mv; }
                            if (y < N - 1) { float mv = hk * Math.Min(pk, pm[k + N]) * (q[k] - q[k + N]); q[k] -= mv; q[k + N] += mv; }
                            else if (pN != null) { int kn = x; var qn = pN.Q[e]; float mv = hk * Math.Min(pk, pmN[kn]) * (q[k] - qn[kn]); q[k] -= mv; qn[kn] += mv; dSelf -= mv; f[pN.Big] += mv; }
                            else if (jN >= 0) { float mv = edgeF * pk * (q[k] / AirCap - fN); q[k] -= mv; dSelf -= mv; dN += mv; }
                            if (x == 0 && jW >= 0) { float mv = edgeF * pk * (q[k] / AirCap - fW); q[k] -= mv; dSelf -= mv; dW += mv; }
                            if (y == 0 && jS >= 0) { float mv = edgeF * pk * (q[k] / AirCap - fS); q[k] -= mv; dSelf -= mv; dS += mv; }
                        }
                    f[big] += dSelf;
                    if (jE >= 0) f[jE] += dE; if (jN >= 0) f[jN] += dN; if (jW >= 0) f[jW] += dW; if (jS >= 0) f[jS] += dS;
                }
                foreach (var (pi, k, t, ct) in tq)
                {
                    var p = ps[pi]; var q = p.Q[e];
                    float mv = MoveQ(t.Qi[e], ct, q[k], AirCap, ThingAirK);
                    t.Qi[e] -= mv; q[k] += mv; f[p.Big] += mv;
                }
                foreach (var (ta, ca, tb, cb, k2) in cp)
                {
                    float m2 = MoveQ(ta.Qi[e], ca, tb.Qi[e], cb, k2);
                    ta.Qi[e] -= m2; tb.Qi[e] += m2;
                }
            }
            // 消掉浮点误差：大格 = 细格之和，差额并入大格自己（总量不变的前提下记到第一格）
            foreach (var p in Patches.Values)
            {
                if (p.Q == null) continue;
                double s = 0; foreach (var v in p.Q[e]) s += v;
                p.Q[e][0] += (float)(f[p.Big] - s);
            }
        }
    }
}
