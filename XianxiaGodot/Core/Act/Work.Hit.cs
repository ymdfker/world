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

        public static void Hit(B b, Thing tool, B target, Push p, WorldField w, Clock c, int loud = 1)
        {
            if (target == null || !target.Alive) return;
            double now = c?.Now ?? 0;
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Strike, Flesh, now));
            float E = n * Swing;
            Stamina.Spend(b, E * Skill.Save(b, tool, Mode.Strike, Flesh, now), c);
            Skill.Use(b, tool, Mode.Strike, Flesh, 1, now);
            if (w != null) Emit(b, w, p, loud, 50 + 10 * MathF.Log10(Math.Max(1, E)));
            float pr = n * ImpactK / (tool ?? Hand).Contact, sig = Flesh.Strength * 1e6f;
            if (pr > sig) { float kg = CutK * E * (1 - sig / pr) * aim; target.Wound += kg; target.Bleed += BleedK * kg; }
            else target.Bruise += E * aim / BruiseJ;
            if (n * ImpactK > BoneN) target.Bruise += 1;
            if (target.Bruise >= BruiseDie * target.Mass / 60) target.Doom ??= "beaten";   // 钝伤积到致死（4a：空手打不出血也打得死）
        }
    }
}
