// 水（阶段 1b-1）：按流向分配，每月一次。
//   降雨（从海的水汽来）→ 一部分渗进地下 → 其余顺流向往下汇（汇得多的就是河）→ 洼地积水成湖、满了溢出 → 地表水蒸发回海；
//   地下水慢慢冒出（泉眼、断层冒得快）。世界南边是海：陆地 + 地下 + 海 总量守恒。
using System;
using System.Threading.Tasks;

namespace Xianxia.Rules
{
    public sealed class Water
    {
        readonly Land _t; readonly Climate _c;
        public float[] Surf, Ground, Flow, Fill;   // 地表水 m³、地下水 m³、本月流过的水 m³、填洼高度 m
        public int[] Down, Order;                   // 下游格（-1 = 入海）、处理顺序（上游在前）
        public double Sea;                          // 海自开天以来的增减（m³）。海本量放 Sea0：7×10¹⁰ m³ 的 double 一个 ulp ≈ 15 g，每片成千上万笔几克的尿汗蒸发加上去，小于半 ulp 的整笔被吞（大图一月吞 ~65 kg）
        public double Sea0;                         // 开天时的海量（m³），不再变
        public double MetMade;                      // 身体代谢生出的水累计（m³）：养分氧化成 CO₂ + H₂O，同干物账的「呼出」，水账扣掉它才平
        const float Area = WorldField.CellMeters * WorldField.CellMeters;
        double[] _rowSea;                           // 并行时每行的海水增减，最后按行顺序加（结果确定）
        public Shape Fine;                          // 1b-2a：动过的大格，水交给细格算
        float[] _fineDelta;                         // 第 1 步里动过的大格地表水的增减，交给细格分摊

        // ---------- 物理参数（起调） ----------
        public const float Porosity = 0.3f, InfilMax = 0.4f, Baseflow = 0.03f, SpringBoost = 6f, EvapPerDegree = 0.004f;   // 每月：m/°C

        public Water(Land t, Climate c) { _t = t; _c = c; }

        public void Build()
        {
            int n = WorldField.GW * WorldField.GH;
            Surf = new float[n]; Ground = new float[n]; Flow = new float[n]; _rowSea = new double[WorldField.GH];
            Sea = 0; Sea0 = 0; for (int i = 0; i < n; i++) if (_t.Height[i] < 0) Sea0 += -_t.Height[i] * Area;
            Reroute();
        }

        public float GroundCap(int i) => Porosity * _t.Soil[i] * Area;

        // 河道（由本月流量推出，不进水账：是正流过的水）：流量 Q = Flow / 一月秒数；
        //   河宽 w = 4·Q^0.5（下游水力几何，Leopold & Maddock 1953：指数 ≈0.5，系数文献 3–7 取 4）；
        //   水深按 Manning：Q = w·d^{5/3}·S^{1/2}/n，n = 0.035（天然清洁河道 0.03–0.04，Chow 1959），坡度至少 1e-4
        public const float WidthK = 4f, ManningN = 0.035f, MinSlope = 1e-4f, SecPerMonth = 2.592e6f;
        public float ChanQ(int i) => Flow[i] / SecPerMonth;
        public float ChanWidth(int i) { float q = ChanQ(i); return q <= 0 ? 0 : WidthK * MathF.Sqrt(q); }
        public float ChanDepth(int i)
        {
            float q = ChanQ(i), w = ChanWidth(i); if (q <= 0 || w <= 0) return 0;
            return MathF.Pow(ManningN * q / (w * MathF.Sqrt(Math.Max(MinSlope, _t.Slope[i]))), 0.6f);
        }
        // 格里平均水深：积水（湖、洼）按面积摊开；河道按河宽占格宽的份额摊开
        public float MeanDepth(int i) => Math.Max(Surf[i] / Area, ChanDepth(i) * Math.Min(1, ChanWidth(i) / WorldField.CellMeters));
        // 往格里加/减地表水、地下水：float 写回的舍入差记海（总量不变；同第 1 步「按实际写回值算」）
        public void AddSurf(int i, float v) { float s0 = Surf[i]; Surf[i] = s0 + v; Sea += v - ((double)Surf[i] - s0); }
        public void AddGround(int i, float v) { float g0 = Ground[i]; Ground[i] = g0 + v; Sea += v - ((double)Ground[i] - g0); }
        public double TotalVolume() { double s = 0; for (int i = 0; i < Surf.Length; i++) s += (double)Surf[i] + Ground[i]; return s + Sea + Sea0; }   // 海本量最后加：先加它，后面上百万格每加一次都按 7×10¹⁰ 的 ulp 舍入，读数自带 ±百 kg 的噪

        // priority-flood：从海出发，得到填洼高度和下游（自带二叉小顶堆：Unity 的 .NET Standard 2.1 没有 PriorityQueue）
        public void Reroute()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            Fill = new float[n]; Down = new int[n]; var done = new bool[n];
            var heap = new MinHeap(n);
            var order = new int[n]; int no = 0;
            for (int i = 0; i < n; i++) if (_t.Height[i] < 0) { Fill[i] = _t.Height[i]; Down[i] = -1; done[i] = true; heap.Push(i, Fill[i]); }
            int[] ox = { 1, -1, 0, 0, 1, 1, -1, -1 }, oy = { 0, 0, 1, -1, 1, -1, 1, -1 };
            var rank = new int[n];
            while (heap.Count > 0)
            {
                int c = heap.Pop();
                if (Down[c] >= 0) { rank[c] = no; order[no++] = c; } else rank[c] = -1;
                int cx = c % W, cy = c / W;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + ox[k], y = cy + oy[k];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (done[j]) continue;
                    done[j] = true; Fill[j] = Math.Max(_t.Height[j], Fill[c] + 1e-3f); Down[j] = c;
                    heap.Push(j, Fill[j]);
                }
            }
            // 下游取填洼面上最陡的下坡邻格（只挑先出队的，顺序仍成立）；湖里平的就沿用 flood 的来路
            for (int k = 0; k < no; k++)
            {
                int i = order[k], cx = i % W, cy = i / W; float best = 0;
                for (int q = 0; q < 8; q++)
                {
                    int x = cx + ox[q], y = cy + oy[q];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (rank[j] >= k) continue;
                    float sl = (Fill[i] - Fill[j]) / (q < 4 ? 1 : 1.4142f);
                    if (sl > best + 1e-6f && Fill[i] - Fill[j] > 0.005f) { best = sl; Down[i] = j; }
                }
            }
            // 越晚出队的越在上游
            Order = new int[no]; for (int k = 0; k < no; k++) Order[k] = order[no - 1 - k];
        }

        public void Step(int month, int year)
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            Array.Clear(Flow, 0, n);
            if (Fine != null && (_fineDelta == null || _fineDelta.Length != n)) _fineDelta = new float[n];
            // 1. 降雨（从海来）、下渗、地下水外泄、蒸发（回海）；按行并行，海的增减按行累计
            Par.For(0, H, y =>
            {
                double sea = 0;
                for (int i = y * W, e = i + W; i < e; i++)
                {
                    if (_t.Height[i] < 0) continue;
                    float an = Anomaly(i);
                    float rain = _c.Rain(i, month, an) / 1000f * Area;
                    if (Fine != null && Fine.Owned[i]) rain *= Fine.RainFactor(i);   // 屋顶、墙挡掉的雨
                    float s = Surf[i], g = Ground[i];
                    s += rain;
                    float inf = Math.Min(s, Math.Min(InfilMax * rain, GroundCap(i) - g));
                    if (inf > 0) { s -= inf; g += inf; }
                    float bf = g * Baseflow * (1 + SpringBoost * _t.Crack[i]);
                    if (bf > g) bf = g;
                    g -= bf; s += bf;
                    float temp = _c.Temp(i, month, an);
                    float evap = Math.Min(s, Math.Max(0, temp) * EvapPerDegree * Area * _c.WindSpeed(i, month) * Math.Min(1, s / (0.05f * Area)));
                    s -= evap;
                    // 海的增减 = 这格水量的减少（雨从海来、蒸发回海；按实际写回值算，float 舍入也守恒）
                    sea += ((double)Surf[i] + Ground[i]) - ((double)s + g);
                    if (Fine != null && Fine.Owned[i]) _fineDelta[i] = s - Surf[i];
                    Surf[i] = s; Ground[i] = g;
                }
                _rowSea[y] = sea;
            });
            for (int y = 0; y < H; y++) Sea += _rowSea[y];
            if (Fine != null) Fine.AfterVertical(_fineDelta);   // 雨、渗、蒸发的增减分摊到细格；井出水
            // 2. 顺流向汇：洼地留到填洼高度，多的往下游
            foreach (int i in Order)
            {
                if (Fine != null && Fine.Owned[i]) { double toSea = Fine.Route(i, Flow); Sea += toSea; continue; }   // 先算完再加：Route 里 Resync 也动 Sea，写成 Sea += Route() 会先读旧 Sea、把那些增减覆盖掉（大图一月漏 ~7 kg）；动过的大格：细格上求水面、与四邻成对交换
                float keep = Math.Max(0, (Fill[i] - _t.Height[i]) * Area);
                float pass = Surf[i] - keep;
                if (pass <= 0) continue;
                int d = Down[i];
                if (d >= 0 && Fine != null && Fine.Owned[d])
                {   // 流进动过的大格：从朝着来处的那条边进去；边上全是墙就进不去，留在原地
                    float took = Fine.Inflow(d, i, pass);
                    AddSurf(i, -took); Flow[i] += took;
                    continue;
                }
                double before = Surf[i];
                Surf[i] = keep; Flow[i] += pass;
                if (d < 0 || _t.Height[d] < 0) Sea += before - keep;
                else { double bd = Surf[d]; Surf[d] += pass; Sea += before - keep - (Surf[d] - bd); }
            }
        }

        public float[] AnomalyField;   // WorldField 每年正月写入
        float Anomaly(int i) => AnomalyField == null ? 0 : AnomalyField[i];

        sealed class MinHeap
        {
            int[] _id; float[] _k; public int Count;
            public MinHeap(int cap) { _id = new int[Math.Max(1, cap)]; _k = new float[Math.Max(1, cap)]; }
            public void Push(int id, float key)
            {
                int i = Count++;
                while (i > 0) { int p = (i - 1) >> 1; if (_k[p] <= key) break; _id[i] = _id[p]; _k[i] = _k[p]; i = p; }
                _id[i] = id; _k[i] = key;
            }
            public int Pop()
            {
                int top = _id[0]; int last = --Count; if (last == 0) return top;
                int id = _id[last]; float key = _k[last]; int i = 0;
                while (true)
                {
                    int l = 2 * i + 1; if (l >= last) break;
                    int r = l + 1; int m = r < last && _k[r] < _k[l] ? r : l;
                    if (_k[m] >= key) break;
                    _id[i] = _id[m]; _k[i] = _k[m]; i = m;
                }
                _id[i] = id; _k[i] = key; return top;
            }
        }
    }
}
