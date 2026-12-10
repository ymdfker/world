// 击身体：同 Strike 的压强判据，对象是只读的「皮肉」。锋利（压强过皮肉强度）→ 切口出血；钝 → 挫伤；峰值力过骨 → 骨折。不分部位
using System;
using Xianxia.Body;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float BleedK = 0.09f;      // 出血率 kg/s 每 kg 切口组织（一刀约失 0.2 kg）
        public const float BruiseJ = 200;       // 每 200 J 落到实处 = 1 份挫伤
        public const float BoneN = 3000;
        public const float BruiseDie = 50;      // 60 kg 身体挨满 50 份挫伤（≈ 10 kJ 落到实处）致死        // 骨折峰值力 N（长骨约 3–4 kN）
        static readonly Thing Flesh = MakeFlesh();
        static Thing MakeFlesh() { var t = new Thing { Block = 1 }; t.C[(int)Comp.Protein] = 0.25f; t.C[(int)Comp.Fat] = 0.05f; t.C[0] = 0.7f; return t; }

        // 够得着：臂长约 0.44 × 身高（Winter 2009《Biomechanics and Motor Control of Human Movement》表 4.1），1.7 m 人约 0.75 m；加半步 ≈ 1 m。
        //   原先打身体不看远近（走到他「原来」在的地方，他早走开 50 m 也照样打中）
        public const float ReachM = 1;
        public static bool InReach(B b, B o, double now = double.NaN)
        {   // 正走着的按此刻在路上的位置（Verbs.PosAt）
            var (bx, by) = double.IsNaN(now) ? (b.X, b.Y) : Verbs.PosAt(b, now); var (ox, oy) = double.IsNaN(now) ? (o.X, o.Y) : Verbs.PosAt(o, now);
            float dx = (bx - ox) * WorldField.CellMeters, dy = (by - oy) * WorldField.CellMeters; return dx * dx + dy * dy <= ReachM * ReachM;
        }

        // 一下打在 target 身上占致死量的多少（同 Hit 的式，aim 取 a；切口按凝住前流光的血 BleedK·kg·ClotTau 计）——方案估「要打几下」用
        public static float Dose(float n, float aim, Thing tool, float mass) => DoseOf(n * Swing, n * ImpactK, aim, tool, mass);

        public static void Hit(B b, Thing tool, B target, Push p, WorldField w, Clock c, int loud = 1)
        {
            if (target == null || !target.Alive) return;
            if (!InReach(b, target, c?.Now ?? double.NaN)) { Stamina.Spend(b, Math.Min(p.N, Stamina.Fmax(b)) * Swing, c); return; }   // 挥了个空
            double now = c?.Now ?? 0;
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Strike, Flesh, now));
            float E = n * Swing;
            Stamina.Spend(b, E * Skill.Save(b, tool, Mode.Strike, Flesh, now), c);
            Skill.Use(b, tool, Mode.Strike, Flesh, 1, now);
            if (w != null) Emit(b, w, p, loud, 50 + 10 * MathF.Log10(Math.Max(1, E)));
            Impact(tool, target, E, n * ImpactK, aim);
        }
        // 一下打在身上：落到实处的功 E、峰值力 peak。锋利（压强过皮肉强度）→ 切口出血；钝 → 挫伤；峰值力过骨 → 骨折。挥击、扔中同一式
        public static void Impact(Thing tool, B target, float E, float peak, float aim)
        {
            float pr = peak / (tool ?? Hand).Contact, sig = Flesh.Strength * 1e6f;
            if (pr > sig) { float kg = CutK * E * (1 - sig / pr) * aim; target.Wound += kg; target.Bleed += BleedK * kg; }
            else target.Bruise += E * aim / BruiseJ;
            if (peak > BoneN) target.Bruise += 1;
            if (target.Bruise >= BruiseDie * target.Mass / 60) target.Doom ??= "beaten";   // 钝伤积到致死（4a：空手打不出血也打得死）
        }
        // 同 Impact 的式：这一下占致死量多少（方案估用）
        public static float DoseOf(float E, float peak, float aim, Thing tool, float mass)
        {
            float pr = peak / (tool ?? Hand).Contact, sig = Flesh.Strength * 1e6f;
            if (pr > sig) return BleedK * CutK * E * (1 - sig / pr) * aim * BodyRules.ClotTau / (BodyRules.BleedDie * BodyRules.BloodK * Math.Max(0.1f, mass));
            return E * aim / BruiseJ / (BruiseDie * Math.Max(0.1f, mass) / 60);
        }
    }
}
