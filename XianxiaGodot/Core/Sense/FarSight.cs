// 远看（4a 觅食）：同一条看的规则（清晰度 = 眼力 × 光 × 大小 / 距离 × 树叶透光；地势挡住就看不见），用在远处。
//   远处看不清一株一颗（一颗果 0.05 m，眼力 200 → 10 m 外就察觉不到），只看得出一片地（Block×Block 大格，40 m）的样子：
//   顶上哪种草木叶最多（看得出是哪类 = 清晰度 ≥ KindAt）、有没有水。站在哪片里，那片的每格都在近看范围内，看得出这片平均每格有多少能摘的（Yield）。
//   算法：从眼睛向四周放射线、按半片一步走（视域的标准做法：只看沿途最高的仰角，低于它的被地势挡住；叶量沿途累加），
//   清晰度一路只减不增，降到认不出哪类就停这条线。射线是抽样（远处的片可能漏看），每片地的样子每月按草木算一次（草木一月一变）。
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Xianxia.Rules;

namespace Xianxia.Sense
{
    using Body = Xianxia.Body.Body;

    public static class FarSight
    {
        public const int Block = 4;              // 一片 = Block × Block 大格
        public const int Rays = 96;              // 放几条射线（抽样）
        public static float BlockM => Block * WorldField.CellMeters;
        public static int BW => (WorldField.GW + Block - 1) / Block;
        public static int BH => (WorldField.GH + Block - 1) / Block;
        public static int BlockOf(int cell) => (cell / WorldField.GW / Block) * BW + cell % WorldField.GW / Block;
        public static (float x, float y) Center(int blk) => (((blk % BW) * Block + Block / 2f) * WorldField.CellMeters, ((blk / BW) * Block + Block / 2f) * WorldField.CellMeters);

        sealed class Cache { public long Tick = long.MinValue; public int[] Veg, Water; public float[] H, Leaf, Att; }
        static readonly ConditionalWeakTable<WorldField, Cache> _c = new ConditionalWeakTable<WorldField, Cache>();
        static Cache Of(WorldField w)
        {
            var c = _c.GetOrCreateValue(w);
            lock (c)
            {
                if (c.Tick == w.Tick && c.Veg != null) return c;
                int nb = BW * BH; var veg = new int[nb]; var wat = new int[nb]; var h = new float[nb]; var leaf = new float[nb];
                var L = w.Biota; int NS = Xianxia.Life.Biota.NS; var sp = Xianxia.Life.Biota.Sp; var la = new float[NS];
                for (int b = 0; b < nb; b++)
                {
                    int bx = b % BW * Block, by = b / BW * Block, n = 0; Array.Clear(la, 0, NS); wat[b] = -1;
                    for (int y = by; y < by + Block; y++) for (int x = bx; x < bx + Block; x++)
                        {
                            if (!WorldField.InMap(x, y)) continue; int i = WorldField.Idx(x, y); n++;
                            h[b] += w.Terrain.Height[i];
                            if (w.Water != null && wat[b] < 0 && w.Water.Surf[i] >= Xianxia.Body.BodyRules.RiverM3) wat[b] = i;
                            if (L == null) continue;
                            for (int s = 0; s < NS; s++) if (sp[s].Plant)
                                {
                                    float a = sp[s].LeafK * L.Mass[s][i] / Xianxia.Life.Biota.Area; la[s] += a;
                                    if (sp[s].Height > Scene.TallPlant) leaf[b] += a;
                                }
                        }
                    if (n > 0) { h[b] /= n; leaf[b] /= n; }
                    int best = -1; float bv = 0; for (int s = 0; s < NS; s++) if (la[s] > bv) { bv = la[s]; best = s; }
                    veg[b] = best;   // -1 = 光地 / 水面
                }
                var att = new float[nb]; for (int b = 0; b < nb; b++) att[b] = MathF.Exp(-leaf[b] * Block / 2f);   // 穿过半片（一步）的透光
                c.Veg = veg; c.Water = wat; c.H = h; c.Leaf = leaf; c.Att = att; c.Tick = w.Tick;
                return c;
            }
        }
        public static int VegOf(WorldField w, int blk) => Of(w).Veg[blk];
        // 这片平均每格摘得下多少（干重 kg；只算地，不算水面）——站在片里才看得出
        public static float YieldOf(WorldField w, int blk)
        {
            var L = w.Biota; if (L == null) return 0; float s = 0; int n = 0;
            int bx = blk % BW * Block, by = blk / BW * Block;
            for (int y = by; y < by + Block; y++) for (int x = bx; x < bx + Block; x++)
                    if (WorldField.InMap(x, y)) { int i = WorldField.Idx(x, y); if (!L.Land(i)) continue; s += L.Ripe(i); n++; }
            return n > 0 ? s / n : 0;
        }

        public static long Looks, Ticks, Emitted;   // 诊断
        public static void Look(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int n0 = into.Count;
            try { LookIn(sc, me, eye, mx, my, mz, into); }
            finally { System.Threading.Interlocked.Increment(ref Looks); System.Threading.Interlocked.Add(ref Ticks, System.Diagnostics.Stopwatch.GetTimestamp() - t0); System.Threading.Interlocked.Add(ref Emitted, into.Count - n0); }
        }
        static void LookIn(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
        {
            var w = sc.W; var c = Of(w); float bm = BlockM, cm = WorldField.CellMeters;
            int nb = BW * BH; var seen = new bool[nb]; long tick = w.Tick;
            int own = BlockOf(me.Cell);
            void Emit(int b, float d, float clar)
            {
                seen[b] = true; var (px, py) = Center(b); var g = Organs.GradeOf(clar);
                if (c.Veg[b] >= 0) into.Add(new Percept { Tick = tick, By = Channel.Light, X = px, Y = py, Clarity = clar, Grade = g, What = new Change { Of = Subject.Patch, Id = b, Prop = "Veg", To = c.Veg[b] } });
                int wc = c.Water[b];
                if (wc >= 0 && b != own) into.Add(new Percept { Tick = tick, By = Channel.Light, X = (wc % WorldField.GW + 0.5f) * cm, Y = (wc / WorldField.GW + 0.5f) * cm, Clarity = clar, Grade = g, What = new Change { Of = Subject.Cell, Id = wc, Prop = "Water", To = true } });
            }
            Emit(own, bm / 2, Math.Max(Organs.WhoAt, eye * sc.SkyLight * bm / (bm / 2)));
            if (c.Veg[own] >= 0)   // 脚下这片：每格都在近看范围里，看得出平均每格有多少能摘的
                into.Add(new Percept { Tick = tick, By = Channel.Light, X = Center(own).x, Y = Center(own).y, Clarity = Organs.WhoAt, Grade = Grade.Who, What = new Change { Of = Subject.Patch, Id = own, Prop = "Yield", To = YieldOf(w, own) } });
            float k0 = eye * sc.SkyLight * bm; if (k0 / (bm / 2) < Organs.KindAt) return;
            float step = bm / 2, maxD = MathF.Sqrt(WorldField.GW * WorldField.GW + WorldField.GH * WorldField.GH) * cm;
            for (int r = 0; r < Rays; r++)
            {
                float a = 2 * MathF.PI * r / Rays, ux = MathF.Cos(a), uy = MathF.Sin(a), slope = float.NegativeInfinity, att = 1; int last = own;
                for (float d = step; d < maxD; d += step)
                {
                    float x = mx + ux * d, y = my + uy * d; int gx = (int)(x / cm), gy = (int)(y / cm);
                    if (!WorldField.InMap(gx, gy)) break;
                    int b = (gy / Block) * BW + gx / Block;
                    float clar = k0 / d * att;
                    if (clar < Organs.KindAt) break;                     // 只减不增：再远也认不出了
                    float s = (c.H[b] - mz) / d;
                    if (b != last)
                    {
                        if (s >= slope && !seen[b]) Emit(b, d, clar);
                        last = b;
                    }
                    slope = Math.Max(slope, s);
                    att *= c.Att[b];                                     // 穿过这片的树叶（同 Scene.Path：透光 = exp(−叶量 × 走过的格数)）
                }
            }
        }
    }
}
