// 扩散与径流：种子春天发芽、一部分落到邻格；兔、鱼每月一部分偏向食物多的邻格（一群小动物的粗算，不是个体行为）；
//   养分随地表径流顺流向往下游走，流进海的记 SeaNut。都是成对记账，守恒。
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        void Germinate()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int s = 0; s < Species.Fish; s++)
            {
                var sp = Sp[s]; var M = Mass[s]; var E = Ed[s];
                Par.For(0, WorldField.GH, y =>
                {
                    for (int i = y * WorldField.GW, e = i + WorldField.GW; i < e; i++)
                    {
                        _wg[i] = Land(i) ? 1 : 0;
                        float g = E[i] * Germ * Ground[i]; if (g <= 0) { _go[i] = 0; continue; }   // 种子要见光才萌发（冠下红光/远红光比低、苗也活不成）：比例 × 落到地面的光；不萌发的留在土里（照常慢慢烂）
                        float stay = g * (1 - sp.Disperse); E[i] -= stay; M[i] += stay; Reach[s][i] += sp.EdibleFrac * stay;
                        _go[i] = g - stay;
                    }
                });
                Spread(s, E, M);
            }
        }

        void MoveAnimals(int s)
        {
            var sp = Sp[s]; var M = Mass[s];
            Par.For(0, WorldField.GH, y =>
            {
                for (int i = y * WorldField.GW, e = i + WorldField.GW; i < e; i++)
                {
                    bool ok = _f.Terrain.Height[i] >= 0 && Wet(i) == sp.Aquatic;
                    float food = 0; if (ok) foreach (int p in sp.Eats) food += Avail(p, i);
                    _wg[i] = ok ? food + 0.01f : 0;
                    _go[i] = M[i] * sp.Disperse;
                }
            });
            Spread(s, M, M);
        }

        // 每格把 _go[i] 从 src 拿出，按四邻权重 _wg 分进邻格的 dst（四邻都去不了就不动）；灵气、平均性状随量走
        void Spread(int s, Layer src, Layer dst)
        {
            int W = WorldField.GW, H = WorldField.GH;
            Layer M = Mass[s], E = Ed[s], Q = Qi[s], C = Cold[s], G = Grow[s], Z = Size[s];
            // 四邻权重之和、随量带走的灵气：用到时现算（不另开整张缓冲）
            float SumW(int i, int x, int y) { float sw = 0; if (x > 0) sw += _wg[i - 1]; if (x < W - 1) sw += _wg[i + 1]; if (y > 0) sw += _wg[i - W]; if (y < H - 1) sw += _wg[i + W]; return sw; }
            float QOut(int i, float g) { float tot = M[i] + E[i]; return tot > 0 ? Q[i] * Math.Min(1, g / tot) : 0; }
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float sw = SumW(i, x, y);
                    _go[i] = sw > 0 ? Math.Min(_go[i], src[i]) : 0;
                }
            });
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float wi = _wg[i], im = 0, iq = 0, ic = 0, ig = 0, iz = 0;
                    void From(int j, int jx, int jy) { float g = _go[j]; if (g <= 0) return; float f = wi / SumW(j, jx, jy); im += g * f; iq += QOut(j, g) * f; ic += g * f * C[j]; ig += g * f * G[j]; iz += g * f * Z[j]; }
                    if (wi > 0) { if (x > 0) From(i - 1, x - 1, y); if (x < W - 1) From(i + 1, x + 1, y); if (y > 0) From(i - W, x, y - 1); if (y < H - 1) From(i + W, x, y + 1); }
                    _inM[i] = im; _inQ[i] = iq; _inC[i] = ic; _inG[i] = ig; _inZ[i] = iz;
                }
            });
            Par.For(0, H, y =>
            {
                for (int i = y * W, e = i + W; i < e; i++)
                {
                    float g = _go[i], qm = QOut(i, g); src[i] -= g; Q[i] -= qm;
                    float im = _inM[i]; if (im <= 0) continue;
                    float b = Math.Max(0, M[i] + E[i]), nm = b + im;
                    C[i] = (C[i] * b + _inC[i]) / nm; G[i] = (G[i] * b + _inG[i]) / nm; Z[i] = (Z[i] * b + _inZ[i]) / nm;
                    dst[i] += im; Q[i] += _inQ[i]; if (Sp[s].Plant && dst == M) Reach[s][i] += Sp[s].EdibleFrac * im;
                }
            });
        }

        // 养分随径流顺流向下（上游先算）；流进海的记海账
        void Leach()
        {
            var h = _f.Terrain.Height;
            foreach (int i in W.Order)
            {
                if (h[i] < 0 || Nut[i] <= 0) continue;
                float mv = Nut[i] * Math.Min(0.3f, LeachK * W.Flow[i] / Area);
                if (mv <= 0) continue;
                Nut[i] -= mv; int d = W.Down[i];
                if (d < 0 || h[d] < 0) SeaNut += mv; else Nut[d] += mv;
            }
        }
    }
}
