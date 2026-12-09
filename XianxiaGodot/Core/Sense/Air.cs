// 感知（阶段 2a）之空气：气味是放进空气里的东西，不是从源头现算的。
//   源（活物、腐烂的东西、烟）每一步往空气里放一团团气味（高斯烟团，kg）；烟团随当地风飘，越飘越散（σ = 1 + 0.25 × 飘过的路程），
//   按寿命 Life 分解消退；飘的路上穿过实心构件，按 WallPerm 挡下；封着的东西不放。
//   源没了，空气里已有的烟团还在，飘走、散淡之后才闻不到——气味的「余味」由此而来。
//   浓度（kg/m³）= Σ 烟团 2m / ((2π)^1.5 σ³) × exp(−r² / 2σ²)（贴地，地面反射算两倍）。
//   淡到最灵的鼻子（Faint）也闻不到的烟团丢掉；烟团按 160 m 分桶，供感知者就近查。
using System;
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Sense
{
    using Body = Xianxia.Body.Body;

    public struct Puff
    {
        public float X, Y, Ox, Oy;   // 现在的中心；放出处（源当时的位置）
        public float M, D;           // 气味量 kg；飘过的路程 m
        public Body Body; public Thing Thing; public string Prop;
        public float Sigma => 1 + 0.25f * D;
        public float Peak { get { float s = Sigma; return 2 * M / (15.7496f * s * s * s); } }
        public float At(float x, float y) { float s = Sigma, dx = x - X, dy = y - Y; return 2 * M / (15.7496f * s * s * s) * MathF.Exp(-(dx * dx + dy * dy) / (2 * s * s)); }
    }

    public sealed class Air
    {
        // ---------- 物理参数（起调） ----------
        public const float SecPerMonth = 2.628e6f;
        public const float Life = 7200;                      // 气味分子在空气里分解、沉降的寿命（秒）
        public const float Faint = Organs.NoseFloor * 1e-2f; // 比最灵的鼻子（人的百倍）还淡：丢掉
        public const float Spacing = 4;                      // 一步之内沿风向每隔几米放一团（步长再长也至多 16 团）

        readonly List<Puff> _all = new List<Puff>();
        readonly Dictionary<long, List<Puff>> _bucket = new Dictionary<long, List<Puff>>();
        public float MaxReach;                               // 最远一团能被闻到的半径（m），定查找范围
        public int Count => _all.Count;
        public void Clear() { _all.Clear(); _bucket.Clear(); MaxReach = 0; }

        // 过 dt 秒：旧烟团飘、散、消退；场景里的每个源放出 dt 秒的气味
        public void Step(Scene sc, float dt)
        {
            var w = sc.W; var (wx, wy) = sc.WindDir; float decay = MathF.Exp(-dt / Life);
            var next = new List<Puff>(_all.Count + sc.Sources.Count * 4);
            foreach (var p0 in _all)
            {
                var p = p0; float u = sc.Wind(p.X, p.Y);
                float nx = p.X + wx * u * dt, ny = p.Y + wy * u * dt;
                var path = sc.Path(p.X, p.Y, sc.Ground(p.X, p.Y) + 1, nx, ny, sc.Ground(nx, ny) + 1);
                p.M *= decay * MathF.Pow(Shape.WallPerm, path.Walls);
                p.X = nx; p.Y = ny; p.D += u * dt;
                if (p.Peak >= Faint) next.Add(p);
            }
            foreach (var s in sc.Sources)
            {
                float u = sc.Wind(s.X, s.Y), q = s.Q / SecPerMonth * dt;
                int k = Math.Clamp((int)MathF.Ceiling(u * dt / Spacing), 1, 16);
                for (int i = 0; i < k; i++)
                {   // 第 i 团放出已有 (i + 0.5)/k × dt 秒：均匀铺在这一步里吹过的那段路上
                    float age = (i + 0.5f) / k * dt, d = u * age;
                    var p = new Puff { X = s.X + wx * d, Y = s.Y + wy * d, Ox = s.X, Oy = s.Y, D = d, M = q / k * MathF.Exp(-age / Life), Body = s.Body, Thing = s.Thing, Prop = s.Prop };
                    if (p.Peak >= Faint) next.Add(p);
                }
            }
            _all.Clear(); _all.AddRange(next);
            _bucket.Clear(); MaxReach = 0;
            foreach (var p in _all)
            {
                Scene.Put(_bucket, p.X, p.Y, p);
                MaxReach = Math.Max(MaxReach, p.Sigma * MathF.Sqrt(2 * MathF.Log(p.Peak / Faint)));
            }
        }

        public void Near(float x, float y, List<Puff> into) => Scene.Near(_bucket, x, y, MaxReach, into);
    }
}
