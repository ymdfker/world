// 细格水（阶段 1b-2a，用户选 A）：动过的大格里，水按 1 m 细格算。
//   不变式：Water.Surf[大格] = 该大格所有细格水量之和（m³）。所有搬水都经 Move/Put，两边同时记账，总量守恒。
//   每月：Water 第 1 步算好雨、渗、蒸发后，增减按细格分摊（雨只落在不挡雨的格）；地下水位以上的坑底冒水（井）；
//   第 2 步轮到这个大格时，细格之间按水面高低松弛若干遍，边上与没动过的邻格按「邻格水面 = 地势 + 水深」成对交换；墙和关着的门不过水。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        public const int Relax = 30;                 // 每月松弛遍数
        const float BigArea = WorldField.CellMeters * WorldField.CellMeters;

        float Level(Patch p, int k) => p.Surface(k) + p.Depth[k];

        // 这一大格里能接雨的面积比例（不实心、不在屋里）
        public float RainFactor(int big)
        {
            var p = Get(big); if (p == null) return 1;
            int open = 0;
            for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k]) && p.Room[k] == 0) open++;
            return open / (float)Patch.NN;
        }

        // 测试用：从海里挪 depth 米水到这个细格（总量不变）
        public void AddWater(int fx, int fy, float depth)
        {
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            float v = depth * A; p.Depth[k] += depth; _w.AddSurf(p.Big, v); _w.Sea -= v;
        }

        // 第 1 步之后：增加的（雨、泉）均摊到接得到雨的格（没有就摊到所有不实心的格），减少的（渗、蒸发）按水深比例扣
        public void AfterVertical(float[] delta)
        {
            foreach (var p in Patches.Values)
            {
                int b = p.Big; if (_t.Height[b] < 0) continue;
                float d = delta[b]; delta[b] = 0;
                if (d > 0)
                {
                    var take = new List<int>();
                    for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k]) && p.Room[k] == 0) take.Add(k);
                    if (take.Count == 0) for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k])) take.Add(k);
                    if (take.Count == 0) continue;
                    float per = d / take.Count / A; foreach (int k in take) p.Depth[k] += per;
                }
                else if (d < 0)
                {
                    float sum = 0; for (int k = 0; k < Patch.NN; k++) sum += p.Depth[k];
                    if (sum <= 0) continue;
                    float r = Math.Min(1, -d / (sum * A));
                    for (int k = 0; k < Patch.NN; k++) p.Depth[k] -= p.Depth[k] * r;
                }
                Resync(p);
                Seep(p);
            }
        }

        // 井：地下水位 = 天然地面 − 表土厚 + 地下水饱和厚度；坑底低于水位就从地下水冒出来，补到水位为止
        void Seep(Patch p)
        {
            int b = p.Big; float cap = _w.GroundCap(b); if (cap <= 0) return;
            float sat = _w.Ground[b] / (Water.Porosity * BigArea);
            for (int k = 0; k < Patch.NN; k++)
            {
                if (Solid(p.Parts[k])) continue;
                float table = p.Nat[k] - _t.Soil[b] + sat, lv = Level(p, k);
                if (lv >= table) continue;
                float v = Math.Min((table - lv) * A, _w.Ground[b] * 0.5f);
                if (v <= 0) continue;
                _w.AddGround(b, -v); p.Depth[k] += v / A; _w.AddSurf(b, v);
            }
        }

        // 从大格 from 流进来的水，放到朝着 from 的那条边上不实心的格；返回实际进来的量
        public float Inflow(int big, int from, float vol)
        {
            var p = Get(big); int W = WorldField.GW;
            int dx = Math.Sign(from % W - big % W), dy = Math.Sign(from / W - big / W);
            var edge = new List<int>();
            if (dx != 0 && dy != 0)
            {   // 斜上游：水落在朝它的那个角
                int ck = (dy > 0 ? N - 1 : 0) * N + (dx > 0 ? N - 1 : 0);
                if (!Solid(p.Parts[ck])) edge.Add(ck);
            }
            if (edge.Count == 0)
            for (int k = 0; k < Patch.NN; k++)
            {
                int lx = k % N, ly = k / N;
                bool on = (dx > 0 && lx == N - 1) || (dx < 0 && lx == 0) || (dy > 0 && ly == N - 1) || (dy < 0 && ly == 0);
                if (on && !Solid(p.Parts[k])) edge.Add(k);
            }
            if (edge.Count == 0) return 0;
            float per = vol / edge.Count / A; foreach (int k in edge) p.Depth[k] += per;
            _w.AddSurf(big, vol);
            return vol;
        }

        // 第 2 步轮到动过的大格：细格间松弛 + 与四邻交换（角上细格另与斜邻交换）；返回流进海的量
        public double Route(int big, float[] flow)
        {
            var p = Get(big); if (_t.Height[big] < 0) return 0;
            int W = WorldField.GW, bx = big % W * N, by = big / W * N;
            double toSea = 0;
            for (int it = 0; it < Relax; it++)
                for (int k = 0; k < Patch.NN; k++)
                {
                    if (p.Depth[k] <= 1e-6f || Solid(p.Parts[k])) continue;
                    int fx = bx + k % N, fy = by + k / N;
                    int lx = k % N, ly = k / N;
                    bool corner = (lx == 0 || lx == N - 1) && (ly == 0 || ly == N - 1);
                    for (int d = 0; d < (corner ? 8 : 4); d++)
                    {
                        if (p.Depth[k] <= 1e-6f) break;
                        int nx = fx + DX[d], ny = fy + DY[d];
                        if (!InFine(nx, ny)) continue;
                        if (d >= 4)
                        {   // 斜对角：只有角上细格对斜邻大格（大格的下游可以是斜的）；两侧细格都实心则是堵死的角，不过水
                            if (nx / N == fx / N || ny / N == fy / N) continue;
                            if (SolidAt(nx, fy) && SolidAt(fx, ny)) continue;
                        }
                        float lv = Level(p, k);
                        var pn = Get(BigOf(nx, ny));
                        if (pn != null)
                        {   // 细格对细格（同一大格或另一个动过的大格）
                            int kn = LocalOf(nx, ny); if (Solid(pn.Parts[kn])) continue;
                            float ln = Level(pn, kn); if (lv <= ln + 1e-4f) continue;
                            Move(p, k, pn, kn, Math.Min(p.Depth[k], (lv - ln) / 2) * A);
                            continue;
                        }
                        // 细格对没动过的大格：邻格水面 = 地势 + 水深（海 = 0）
                        int j = BigOf(nx, ny);
                        bool sea = _t.Height[j] < 0;
                        float lj = sea ? 0 : _t.Height[j] + _w.Surf[j] / BigArea;
                        if (lv > lj + 1e-4f)
                        {
                            float v = Math.Min(p.Depth[k], (lv - lj) / 2) * A;
                            p.Depth[k] -= v / A; _w.AddSurf(big, -v); flow[big] += v;
                            if (sea) toSea += v; else _w.AddSurf(j, v);
                        }
                        else if (!sea && lj > lv + 1e-4f && _w.Surf[j] > 0)
                        {
                            float v = Math.Min(_w.Surf[j] / N, (lj - lv) / 2 * A);
                            _w.AddSurf(j, -v); p.Depth[k] += v / A; _w.AddSurf(big, v);
                        }
                    }
                }
            Resync(p);
            return toSea;
        }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 }, DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        void Move(Patch a, int ka, Patch b, int kb, float v)
        {
            if (v <= 0) return;
            a.Depth[ka] -= v / A; b.Depth[kb] += v / A;
            if (a != b && _w != null) { _w.AddSurf(a.Big, -v); _w.AddSurf(b.Big, v); }
        }

        // 大格地表水 = 细格水量之和（消掉浮点误差，差额记到海上，总量不变）
        void Resync(Patch p)
        {
            double s = 0; for (int k = 0; k < Patch.NN; k++) { if (p.Depth[k] < 0) p.Depth[k] = 0; s += p.Depth[k] * A; }
            float fs = (float)s; _w.Sea += (double)_w.Surf[p.Big] - fs; _w.Surf[p.Big] = fs;   // 写回的是 float：按写回值记海
        }

        // 变实心的格（放墙、关门）：这格的水挪给旁边最低的不实心细格
        void PushWaterOut(Patch p, int k)
        {
            if (p.Depth[k] <= 0) return;
            int fx = p.Big % WorldField.GW * N + k % N, fy = p.Big / WorldField.GW * N + k / N;
            Patch best = null; int bk = -1; float bl = float.MaxValue;
            foreach (var (nx, ny) in new[] { (fx + 1, fy), (fx - 1, fy), (fx, fy + 1), (fx, fy - 1) })
            {
                if (!InFine(nx, ny)) continue;
                var pn = Get(BigOf(nx, ny)); if (pn == null) continue;
                int kn = LocalOf(nx, ny); if (Solid(pn.Parts[kn])) continue;
                float l = Level(pn, kn); if (l < bl) { bl = l; best = pn; bk = kn; }
            }
            if (best != null) Move(p, k, best, bk, p.Depth[k] * A);
        }
    }
}
