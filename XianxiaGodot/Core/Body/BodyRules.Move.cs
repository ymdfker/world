// 身体规则 · 动与发声（阶段 2a）：身体移动、说话、身死、灵气进出，都是物理变化，顺手发信号、留痕迹。
//   走：从原处到新处，每一步（0.75 m）在软地上踩一个脚印（深浅 ∝ 体重），落脚处发出脚步声（响度 ∝ 体重），身形在动看得见。
//   说话：声音带着话；响度由说的人定（小声 40、说话 60、喊 85 dB）。
//   灵气进出身体（吸纳、引气、散回）扰动周围灵气，扰动量 = 进出的量。
using System;
using Xianxia.Rules;
using Xianxia.Sense;

namespace Xianxia.Body
{
    public static partial class BodyRules
    {
        public const float Stride = 0.75f;          // 米
        public const float StepDb = 45;             // 60 kg 的人走路，1 m 处 dB

        public static float Mx(Body b) => b.X * WorldField.CellMeters;
        // 把一群身体接到世界上：世界据此知道「在某人身上的东西」在哪（东西随身体走，不存位置副本）
        public static void Bind(Bodies all, WorldField f) => f.BodyAt = id => all.Get(id) is Body b ? (Mx(b), My(b)) : ((float, float)?)null;
        public static float My(Body b) => b.Y * WorldField.CellMeters;

        public static void Emit(Body b, WorldField w, Signal s)
        {
            if (w == null) return;
            s.Tick = w.Tick; s.Src = b.Id; s.SrcKind = b.Species;
            if (s.X == 0 && s.Y == 0) { s.X = Mx(b); s.Y = My(b); }
            w.Signals.Emit(s);
        }

        // 走到 (x, y)（大格连续坐标）。往哪走、走多快由调用方定
        public static void Walk(Body b, WorldField w, float x, float y)
        {
            if (!b.Alive) return;
            float x0 = Mx(b), y0 = My(b), x1 = x * WorldField.CellMeters, y1 = y * WorldField.CellMeters;
            float dx = x1 - x0, dy = y1 - y0, d = MathF.Sqrt(dx * dx + dy * dy);
            var s = w?.Shape;
            if (s != null && d > 0)
            {
                float ux = dx / d, uy = dy / d, depth = Traces.PrintK * b.Mass / QiRules.BodyMass;
                for (float t = Stride; t <= d + 1e-3f; t += Stride)
                {
                    int fx = (int)MathF.Floor(x0 + ux * t), fy = (int)MathF.Floor(y0 + uy * t);
                    if (Shape.InFine(fx, fy) && Traces.Soft(s, fx, fy))
                        Traces.Leave(s, new Trace { Fx = fx, Fy = fy, Is = Stuff.Print, Depth = depth, Size = 0.3f * Sense.Organs.Size(b) / 1.7f, Src = b.Id, SrcKind = b.Species, Dx = ux, Dy = uy, Tick = w.Tick });
                }
            }
            var from = (x0, y0);   // 记忆里身体的位置一律按米（同看见身体时记的 Mx/My）；原先这里给大格坐标 → 听见脚步的人把他记到原点附近，猎他时往 (0,0) 走
            b.X = x; b.Y = y;
            if (d > 0) Emit(b, w, new Signal { X = x1, Y = y1, Sound = StepDb + 10 * MathF.Log10(Math.Max(0.01f, b.Mass / QiRules.BodyMass)), Show = Sense.Organs.Size(b),
                What = new Change { Of = Subject.Body, Id = b.Id, Prop = "X,Y", From = from, To = (x1, y1) } });
        }

        // 说话：words 是什么由说的人定（世界不解释）。2b：可以是一条事实（Cognition.Fact，可为假）或一条做法（Cognition.Recipe）
        public static void Speak(Body b, WorldField w, object words, float db = 60)
        {
            if (!b.Alive) return;
            Emit(b, w, new Signal { Sound = db, Said = words });
        }

        // 哭：不带话的大声；看得见、听得见是这个身体在出声
        public static void Cry(Body b, WorldField w, float db = 70)
        {
            if (!b.Alive) return;
            Emit(b, w, new Signal { Sound = db, Show = 0.3f, What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Body, Id = b.Id, Prop = "Cry", To = true } });
        }

        // 灵气进出身体扰动周围灵气
        static void Stir(Body b, WorldField w, float q) { if (q > 0) Emit(b, w, new Signal { Qi = q }); }
    }
}
