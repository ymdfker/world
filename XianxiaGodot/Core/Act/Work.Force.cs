// 用力之击、压：压强 = 力 ÷ 接触面，超过对象强度才削得进；削多少按每下的功；缺口够深就断。
//   工具比对象软则磨的是工具（沿用 Matter 的硬度规则）。
using System;
using Xianxia.Body;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float ImpactK = 3;     // 击打峰值力 / 肌力
        public const float Swing = 0.3f;    // 一下挥动的行程 m（每下功 = F·Swing）
        public const float CutK = 2e-5f;    // kg / J：功全用到点上、远超强度时每焦削下多少
        public const float HandArea = 1e-3f;   // 空手着力面 m²
        static readonly Thing Hand = Hands();  // 空手：一把肉，只读硬度，不进世界
        static Thing Hands() { var h = new Thing { Block = 1, Edge = HandArea }; h.C[(int)Comp.Fat] = 0.5f; return h; }

        // 击一下：返回削下的 kg
        public static float Strike(B b, Thing tool, Thing target, Push p, WorldField w, Clock c, int loud = 1)
        {
            double now = c?.Now ?? 0;
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Strike, target, now));
            float E = n * Swing;
            Stamina.Spend(b, E * Skill.Save(b, tool, Mode.Strike, target, now), c);
            Skill.Use(b, tool, Mode.Strike, target, 1, now);
            Emit(b, w, p, loud, 50 + 10 * MathF.Log10(Math.Max(1, E)));
            float pr = n * ImpactK / (tool ?? Hand).Contact, sig = target.Strength * 1e6f;
            if (pr <= sig) return 0;
            float kg = w.Matter.CutKg(tool ?? Hand, target, CutK * E * (1 - sig / pr) * aim);
            Notch(w, target, kg);
            return kg;
        }

        // 压：静力 n·Sec。整体受力超 Matter.Breaks 则断；压强超强度且有工具、有内容则刻下（写刻）
        public static bool Press(B b, Thing tool, Thing target, Push p, WorldField w, Clock c, object content = null, int loud = 1)
        {
            double now = c?.Now ?? 0;
            float n = Math.Min(p.N, Stamina.Fmax(b));
            Stamina.Spend(b, n * Stamina.VIso * p.Sec * Skill.Save(b, tool, Mode.Press, target, now), c);
            Skill.Use(b, tool, Mode.Press, target, 1, now);
            Emit(b, w, p, loud, 30 + 10 * MathF.Log10(Math.Max(1, n)));
            if (Matter.Breaks(target, n)) { w.Matter.Split(target); return true; }
            float pr = n / (tool ?? Hand).Contact;
            if (tool != null && content != null && pr > target.Strength * 1e6f) w.Matter.Carve(tool, target, content, n, p.Sec / 60);
            return false;
        }

        // 拉：夺物时拉力对握力；握力由力气、疲劳、伤、熟练定（Stamina.Grip）；输者脱手。拉的人累在动词层，守的人在此（使劲不动）
        public static bool Pull(B puller, B holder, Thing t, WorldField w, Clock c, double sec = 1)
        {
            double now = c?.Now ?? 0;
            holder.Tug = (puller.Id, t.Id, now);
            c?.Dirty.Add(holder.Id); c?.Dirty.Add(puller.Id);
            float pull = Stamina.Fmax(puller), grip = Stamina.Grip(holder, Skill.Of(holder, null, Mode.Pull, t, now));
            Stamina.Work(holder, Stamina.IsoPower(holder, grip), sec);
            Stamina.Spend(puller, pull * Stamina.VIso * sec, c); Stamina.Spend(holder, grip * Stamina.VIso * sec, c);
            Skill.Use(holder, null, Mode.Pull, t, 1, now);
            if (pull <= grip) return false;
            int from = t.Holder; t.Holder = puller.Id; t.Stowed = false; t.Worn = false;
            BodyRules.Emit(puller, w, new Signal { Sound = 40, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from, To = puller.Id } });
            return true;
        }

        // 缺口：累计削去够多就断成两段
        static void Notch(WorldField w, Thing t, float kg)
        {
            if (kg <= 0) return;
            if (t.Notch == 0) t.Dry0 = t.Dry + kg;
            t.Notch += kg;
            if (t.Notch >= Matter.NotchFrac * t.Dry0) w.Matter.Split(t);
        }

        // 用力这一动作本身被看见、听见：信号内容是物理量（方式、力、速度），即 2b 做法里的「动作」。
        //   loud = 同处相同的几件合成一发（粗算一笔 n 件）：声能叠加 +10·log10(n)；0 = 不发
        static void Emit(B b, WorldField w, Push p, int loud, float db)
        {
            if (loud <= 0) return;
            BodyRules.Emit(b, w, new Signal { Sound = db + 10 * MathF.Log10(loud), Show = 0.5f, What = new Change { Of = Subject.Body, Id = b.Id, Prop = "Push", To = p.Sig } });
        }
    }
}
