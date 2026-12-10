// 扔（4a）：把手上的一件甩出去。出手速度按臂的功（力 × 臂长）分给东西与前臂手（同一份功，东西越轻飞得越快）；
//   飞到他那里要时间，他在走就挪开了；方向有散布（准头），越远偏得越多；打中按动能 + 锋利走 Work.Impact（同挥击的伤）；
//   东西落在打中处或偏落处，地上捡得回来。没有「猎」的规则：扔谁、何时扔由决策按同一打分选
using System;
using Xianxia.Body;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        // 臂长 ≈0.44 × 身高 1.7 m ≈0.75 m；前臂 + 手占体重 1.6 % + 0.6 %（Winter 2009《Biomechanics and Motor Control of Human Movement》表 4.1）。
        //   核：60 kg 人、600 N → 功 450 J；0.3 kg 石 ≈24 m/s（实测投石 20–30 m/s）、0.145 kg 棒球 ≈25 m/s（业余 25–30）、7.26 kg 铅球 ≈10 m/s（业余 9–11）
        public const float ArmM = 0.75f, ArmMassK = 0.022f;
        // 出手方向的散布（弧度，一个标准差）：职业投手落点 SD ≈0.2 m @18.4 m ≈0.011（PITCHf/x 落点分析）；按准头 Aim 放大（生手 Aim 0.5 → 0.022）
        public const float AimRad = 0.011f;
        public const float FleshRho = 1000;   // 身体密度 ≈1000 kg/m³：身体按等体积球算挡得住的半径（60 kg ≈0.24 m、80 kg 鹿 ≈0.27 m、2 kg 兔 ≈0.08 m）
        public const double ThrowSec = 1;     // 引臂、出手约 1 s

        public static float ArmJ(B b) => Stamina.Fmax(b) * ArmM;
        public static float ReleaseV(B b, float m) => MathF.Sqrt(2 * ArmJ(b) / (Math.Max(1e-3f, m) + ArmMassK * b.Mass));
        public static float Range(float v) => v * v / Verbs.G;   // 45° 出手、不计空气阻力
        public static float BodyR(float mass) => MathF.Cbrt(3 * Math.Max(1e-3f, mass) / (4 * MathF.PI * FleshRho));
        // 隔 d 米扔向半径 r 的身体打中的概率：方向散布 σ = AimRad / aim × d（二维正态落在圆内）
        public static float HitP(float d, float r, float aim)
        {
            if (d <= ReachM) return 1; float s = AimRad / Math.Max(0.05f, aim) * d;
            return 1 - MathF.Exp(-r * r / (2 * s * s));
        }
        // 打中占致死量多少（方案估用）：动能 ½mv²，峰值力同挥击（E·ImpactK/Swing：同一停住的距离）
        public static float ThrowDose(B b, Thing t, float mass)
        {
            float v = ReleaseV(b, t.Mass), E = 0.5f * t.Mass * v * v;
            return DoseOf(E, E * ImpactK / Swing, 1, t, mass);
        }

        public static int Throws, ThrowHits;   // 诊断
        // 定种子：几个整数打散成一个（splitmix64），相邻的种子不出相关的头一个数
        public static int Seed(long a, long b, long c, long d)
        {
            ulong x = (ulong)a * 0x9E3779B97F4A7C15UL ^ (ulong)b * 0xBF58476D1CE4E5B9UL ^ (ulong)c * 0x94D049BB133111EBUL ^ (ulong)d * 0xD6E8FEB86659FD93UL;
            x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL; x ^= x >> 27; x *= 0x94D049BB133111EBUL; x ^= x >> 31;
            return (int)(x & 0x7FFFFFFF);
        }
        // 扔 t 向 target：返回打中没有
        public static bool Throw(B b, Thing t, B target, WorldField w, Clock c, int loud = 1)
        {
            if (t == null || t.At != Where.Body || t.Holder != b.Id || target == null || !b.Alive) return false;
            double now = c?.Now ?? 0;
            float aim = Stamina.Aim(b, Skill.Of(b, t, Mode.Throw, Flesh, now));
            float J = ArmJ(b); Stamina.Spend(b, J, c); Skill.Use(b, t, Mode.Throw, Flesh, 1, now);
            float v = ReleaseV(b, t.Mass), cm = WorldField.CellMeters;
            var (bx, by) = Verbs.PosAt(b, now); var (sx, sy) = Verbs.PosAt(target, now);
            float d0 = MathF.Sqrt((sx - bx) * (sx - bx) + (sy - by) * (sy - by)) * cm;
            // 瞄：他在走就照他走的方向、速度提前量瞄（看得见他在动）；飞到时他真在哪按他那时的路（中途转向、停下就偏了）
            var (ax, ay) = Verbs.PosAt(target, now + d0 / Math.Max(1e-3f, v));
            float dx = (ax - bx) * cm, dy = (ay - by) * cm, d = MathF.Sqrt(dx * dx + dy * dy);
            var (tx, ty) = Verbs.PosAt(target, now + d / Math.Max(1e-3f, v));
            var rng = new Random(Seed(w?.Tick ?? 0, b.Id, target.Id, (long)(now * 16)));
            double u1 = 1 - rng.NextDouble(), u2 = rng.NextDouble(); float s = AimRad / Math.Max(0.05f, aim) * d;
            float g = (float)Math.Sqrt(-2 * Math.Log(u1)), ex = s * g * MathF.Cos((float)(2 * Math.PI * u2)), ey = s * g * MathF.Sin((float)(2 * Math.PI * u2));
            float lx = ax * cm + ex, ly = ay * cm + ey, R = Range(v);
            if (d > R && d > 0) { lx = bx * cm + dx / d * R + ex; ly = by * cm + dy / d * R + ey; }   // 够不着：落在射程处
            float mx = lx - tx * cm, my = ly - ty * cm;
            bool hit = target.Alive && d <= R && mx * mx + my * my <= BodyR(target.Mass) * BodyR(target.Mass);
            System.Threading.Interlocked.Increment(ref Throws);
            if (hit)
            {
                System.Threading.Interlocked.Increment(ref ThrowHits);
                float E = 0.5f * t.Mass * v * v; Impact(t, target, E, E * ImpactK / Swing, 1);
                lx = tx * cm; ly = ty * cm;   // 打中了掉在他脚下
                c?.Dirty.Add(target.Id);
            }
            int from = t.Holder; t.Worn = false; t.Stowed = false; t.Holder = 0; t.At = Where.Ground;
            t.Fx = Math.Clamp((int)(lx / cm * Shape.N), 0, Shape.FW - 1); t.Fy = Math.Clamp((int)(ly / cm * Shape.N), 0, Shape.FH - 1);
            c?.Dirty.Add(b.Id);
            if (w != null && loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 40, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from, To = 0 } });
            return hit;
        }
    }
}
