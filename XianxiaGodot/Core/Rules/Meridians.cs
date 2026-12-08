// 经脉：36 个窍穴、40 条经脉
//   窍穴亲近：每个窍穴有概率天生与某属性灵气亲近，亲近的才能引入、存储灵气，容量各不相同；一个都没有就是凡人
//   灵根串：同属性、已开、经脉直连的一串窍穴；吸纳效率 = Σ 每串 (串容量合计 / C0)^1.3
//   冲穴：从已开窍穴沿经脉推灵气到未开的亲近窍穴；路过未开窍穴每个散失 10%，再按五行转化损耗
// 纯 C#，不依赖 Unity；玩家和 NPC 同一套
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public static class Meridians
    {
        public const int N = 36;
        public const int Qihai = 10;                       // 气海（内视画丹田位置用）
        public const ulong All = (1UL << N) - 1;
        // 物理参数（起调值，阶段 4 开天时再调）
        public const float C0 = 150f, ChainPow = 1.3f;     // 一条容量合计 150 的灵根效率为 1
        public const float CapMedian = 8f, CapSigma = 0.6f;// 天生容量：对数正态
        public const float Mu = 0.02f, Jitter = 0.10f;     // 遗传：变异概率、照搬时的浮动
        public const float HopLoss = 0.10f;                // 冲穴：每路过一个未开窍穴散失的比例

        public static readonly string[] Names =
        {
            "百会", "印堂", "玉枕", "天突", "大椎", "膻中", "夹脊", "中脘", "命门", "神阙", "气海", "关元", "尾闾", "会阴",
            "左肩井", "左极泉", "左曲池", "左内关", "左劳宫", "右肩井", "右极泉", "右曲池", "右内关", "右劳宫",
            "左环跳", "左风市", "左犊鼻", "左足三里", "左三阴交", "左涌泉", "右环跳", "右风市", "右犊鼻", "右足三里", "右三阴交", "右涌泉",
        };

        // 经脉（a → b 也是周天流光的方向）：小周天环 + 双臂 + 双腿，四肢各有两个接入点
        public static readonly (int a, int b)[] Edges =
        {
            (10, 11), (11, 13), (13, 12), (12, 8), (8, 6), (6, 4), (4, 2), (2, 0), (0, 1), (1, 3), (3, 5), (5, 7), (7, 9), (9, 10),
            (4, 14), (14, 15), (15, 16), (16, 17), (17, 18), (5, 15),
            (4, 19), (19, 20), (20, 21), (21, 22), (22, 23), (5, 20),
            (13, 24), (24, 25), (25, 26), (26, 27), (27, 28), (28, 29), (12, 24),
            (13, 30), (30, 31), (31, 32), (32, 33), (33, 34), (34, 35), (12, 30),
        };
        public static readonly int[][] Adj = BuildAdj();

        static int[][] BuildAdj()
        {
            var l = new List<int>[N];
            for (int i = 0; i < N; i++) l[i] = new List<int>();
            foreach (var (a, b) in Edges) { l[a].Add(b); l[b].Add(a); }
            var r = new int[N][];
            for (int i = 0; i < N; i++) r[i] = l[i].ToArray();
            return r;
        }

        public static bool Has(ulong mask, int i) => (mask >> i & 1UL) != 0;
        public static int Count(ulong mask) { int n = 0; while (mask != 0) { mask &= mask - 1; n++; } return n; }
        public static int Affine(int[] elem) { int n = 0; foreach (var e in elem) if (e >= 0) n++; return n; }

        // ---------- 出生 ----------
        // 天生容量：对数正态（多数小、少数大）
        public static float RollCap(Func<double> rng)
        {
            double u1 = Math.Max(1e-12, rng()), u2 = rng();
            double g = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
            return (float)(CapMedian * Math.Exp(CapSigma * g));
        }
        static int PickW(double[] w, Func<double> rng)
        {
            double s = 0; foreach (var x in w) s += x;
            double r = rng() * s;
            for (int e = 0; e < w.Length; e++) { r -= w[e]; if (r < 0) return e; }
            return w.Length - 1;
        }

        // 开天第一批人（初始条件）：先按人掷亲近倾向 t（八成人为 0，其余 5%–60%）和属性偏向，再逐穴掷
        public static void RollFirst(int[] elem, float[] cap0, Func<double> rng)
        {
            float t = rng() < 0.8 ? 0 : 0.05f + 0.55f * (float)rng();
            var w = new double[5];
            for (int e = 0; e < 5; e++) w[e] = Math.Pow(rng(), 3);
            for (int i = 0; i < N; i++)
            {
                if (t > 0 && rng() < t) { elem[i] = PickW(w, rng); cap0[i] = RollCap(rng); }
                else { elem[i] = -1; cap0[i] = 0; }
            }
        }

        // 遗传：每穴以 μ 变异（按父母亲近窍穴比例的平均值重掷，属性按父母的亲近属性比例抽），否则随机照搬父母一方 ±10%
        public static void Inherit(int[] ma, float[] ma0, int[] pa, float[] pa0, int[] elem, float[] cap0, Func<double> rng)
        {
            var w = new double[5]; int n = 0;
            for (int i = 0; i < N; i++) { if (ma[i] >= 0) { w[ma[i]]++; n++; } if (pa[i] >= 0) { w[pa[i]]++; n++; } }
            double p = n / (2.0 * N);
            for (int i = 0; i < N; i++)
            {
                if (rng() < Mu)
                {
                    if (n > 0 && rng() < p) { elem[i] = PickW(w, rng); cap0[i] = RollCap(rng); }
                    else { elem[i] = -1; cap0[i] = 0; }
                }
                else
                {
                    bool fromMa = rng() < 0.5;
                    int e = fromMa ? ma[i] : pa[i]; float c = fromMa ? ma0[i] : pa0[i];
                    elem[i] = e;
                    cap0[i] = e >= 0 ? c * (1 + Jitter * (2 * (float)rng() - 1)) : 0;
                }
            }
        }

        // ---------- 灵根串与吸纳效率 ----------
        // 同属性、经脉直连的已开亲近窍穴连成一串。comp[i] = 所在串的编号（未开为 -1）；返回每串的（属性, 窍穴数, 容量合计）
        public static List<(int e, int len, float cap)> Chains(int[] elem, ulong open, int[] comp = null, float[] cap = null)
        {
            comp ??= new int[N];
            for (int i = 0; i < N; i++) comp[i] = -1;
            var res = new List<(int, int, float)>();
            var stack = new Stack<int>();
            for (int s = 0; s < N; s++)
            {
                if (!Has(open, s) || comp[s] >= 0 || elem[s] < 0) continue;
                int id = res.Count, len = 0; float c = 0;
                comp[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); len++; if (cap != null) c += cap[i];
                    foreach (var j in Adj[i]) if (comp[j] < 0 && Has(open, j) && elem[j] == elem[s]) { comp[j] = id; stack.Push(j); }
                }
                res.Add((elem[s], len, c));
            }
            return res;
        }

        public static int Longest(int[] elem, ulong open, int e)
        {
            int best = 0;
            foreach (var c in Chains(elem, open)) if (c.e == e && c.len > best) best = c.len;
            return best;
        }

        // 吸纳效率 = Σ 该属性每串 (串容量合计 / C0)^1.3
        public static void Efficiency(int[] elem, ulong open, float[] cap, float[] eff)
        {
            for (int e = 0; e < 5; e++) eff[e] = 0;
            foreach (var c in Chains(elem, open, null, cap)) eff[c.e] += (float)Math.Pow(c.cap / C0, ChainPow);
        }

        // ---------- 冲穴 ----------
        // 五行转化损耗（from 属性的灵气变成 to 属性）：同 0、生 10%、被生 25%、克与被克 45%
        public static float ConvLoss(int from, int to)
        {
            var r = WuXing.Relation((Element)from, (Element)to);
            return r == WxRelation.Same ? 0 : r == WxRelation.Sheng ? 0.10f : r == WxRelation.BeiSheng ? 0.25f : 0.45f;
        }

        // 可冲：未开的亲近窍穴，且身上已有开了的窍穴（经脉全连通，有开就有路）
        public static bool Openable(int[] elem, ulong open, int t) => t >= 0 && t < N && elem[t] >= 0 && !Has(open, t) && open != 0;

        public struct Route { public int Src, Hops; public float Keep; }

        // 最省的路线：从某个已开窍穴出发，路过的未开窍穴越少、五行越顺越好。Keep = 推出去的灵气有多少能到
        public static Route BestRoute(int[] elem, ulong open, int t, Func<int, bool> srcOk = null)
        {
            var best = new Route { Src = -1 };
            if (t < 0 || t >= N || open == 0 || elem[t] < 0) return best;
            var dist = new int[N];
            for (int i = 0; i < N; i++) dist[i] = int.MaxValue;
            dist[t] = 0;
            for (int pass = 0; pass < N; pass++)
            {
                bool changed = false;
                for (int u = 0; u < N; u++)
                {
                    if (dist[u] == int.MaxValue) continue;
                    if (u != t && Has(open, u)) continue;   // 到了已开的窍穴就是起点
                    int step = u == t ? 0 : 1;              // 路过一个未开的窍穴
                    foreach (var v in Adj[u]) if (dist[u] + step < dist[v]) { dist[v] = dist[u] + step; changed = true; }
                }
                if (!changed) break;
            }
            for (int j = 0; j < N; j++)
            {
                if (j == t || !Has(open, j) || elem[j] < 0 || dist[j] == int.MaxValue || (srcOk != null && !srcOk(j))) continue;   // 已开的都是亲近窍穴；防御
                float keep = (float)Math.Pow(1 - HopLoss, dist[j]) * (1 - ConvLoss(elem[j], elem[t]));
                if (keep > best.Keep) best = new Route { Src = j, Hops = dist[j], Keep = keep };
            }
            return best;
        }

        // 已开窍穴的五行分布（斗法里「某属性有几窍」、内视用）
        public static int[] OpenCounts(int[] elem, ulong open)
        {
            var c = new int[5];
            for (int i = 0; i < N; i++) if (Has(open, i) && elem[i] >= 0) c[elem[i]]++;
            return c;
        }
    }
}
