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

        public const float StripSec = 5;   // 扒下一件不肯脱的人身上的衣：从肩臂头上褪下约 5 s（自己脱一件套头衣约 3–5 s）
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
            if (pull <= grip) { t.Stripped = 0; return false; }
            if (t.Worn)
            {   // 穿着的裹在身上：皮子扯不断（生皮抗拉约 20 MPa × 截面 ~6 cm² ≈ 12 kN，远过人力），只能顺着身子往下扒——
                //   要连着赢够 StripSec 秒（把衣从肩、臂、头上褪下）；中间一回没赢过就前功尽弃。睡着、死了的不守（握力 0）一下就扒得下
                if (t.StripBy != puller.Id) { t.StripBy = puller.Id; t.Stripped = 0; }
                t.Stripped += (float)sec;
                if (t.Stripped < StripSec && grip > 0) return false;
                t.Stripped = 0; t.StripBy = 0;
            }
            int from = t.Holder; t.Holder = puller.Id; t.Stowed = false; t.Worn = false;
            BodyRules.Emit(puller, w, new Signal { Sound = 40, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from, To = puller.Id } });
            return true;
        }

        // 摘（4a）：拉、没有对手也没有拿着的东西 = 拉所在格的草木，把种子 / 果 / 块根拉下来到手。
        //   手摘的快慢：PickDry kg 干重 / s（野生谷、坚果、块根的采集回报约 1–3 kg/h），准头打折；摘下的并进手上同样刚摘的一件
        public const float PickDry = 2f / 3600;
        public static int PickCalls, PickZero; public static double PickKg, PickSec; static readonly object PickLock = new object();   // 诊断
        // 返回真用的秒：这格摘光了就停（看得见手边没了），原先摘不到也站满一整件的时长
        public static double Pick(B b, double sec, WorldField w, Clock c, int loud = 1)
        {
            var L = w?.Biota; if (L == null || !b.Alive) return 0;
            int big = b.Cell; double now = c?.Now ?? 0;
            float kg = (float)(PickDry * sec) * Stamina.Aim(b, Skill.Of(b, null, Mode.Pull, null, now));
            Skill.Use(b, null, Mode.Pull, null, 1, now);
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            System.Threading.Interlocked.Increment(ref PickCalls);
            var t = L.Pick(big, kg, fx, fy); if (t == null) { System.Threading.Interlocked.Increment(ref PickZero); return 0; }
            float got = t.Dry; double used = kg > 0 ? sec * Math.Min(1, got / kg) : sec;
            lock (PickLock) { PickKg += got; PickSec += used; }
            t.At = Where.Body; t.Holder = b.Id; t.Stowed = false;
            Thing into = null;
            foreach (var o in w.Matter.All)
                if (o != t && o.At == Where.Body && o.Holder == b.Id && !o.Worn && o.Cook == 0 && Matter.Looks(o) == Matter.Looks(t) && Math.Abs(o.Moisture - t.Moisture) < 0.05f && o.Burning == t.Burning) { into = o; break; }
            if (into != null && w.Matter.Merge(into, t)) { w.Matter.Remove(t); t = into; }
            c?.Dirty.Add(b.Id);
            if (loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 25, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = 0, To = b.Id } });
            return used;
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
