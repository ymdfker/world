// 物质（阶段 2a）：东西改变时发的信号、留的地面痕迹；腐坏速率（气味的来源）。
//   换手：东西的持有者从 A 变成 B——世界只记这个状态变化，是「给」还是「抢」由看的人判断。
using System;
using Xianxia.Sense;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public Signals Sig => _f?.Signals;
        public const float HandSize = 0.5f;   // 交接时手、臂在动：看得见的变化最少有手那么大
        // 看上去主要是什么：干物质里最多的成分（全是水就是水）
        public static int Looks(Thing t) { int best = 0; float m = -1; for (int k = 1; k < Comps.N; k++) if (t.C[k] > m) { m = t.C[k]; best = k; } return m > 0 ? best : 0; }
        public static float Size(Thing t) => Math.Max(0.05f, MathF.Cbrt(Math.Max(0, t.Volume)));

        void Emit(int fx, int fy, Signal s) { if (Sig == null) return; s.X = fx + 0.5f; s.Y = fy + 0.5f; s.Tick = _f.Tick; Sig.Emit(s); }

        // 东西换地方：到地上 (fx, fy)，或到身体 holder 身上（fx, fy = 交接处）。发出「Holder / At 从什么变成什么」
        public void Hand(Thing t, Where at, int holder, int fx, int fy)
        {
            var from = (t.At, t.Holder);
            t.At = at; t.Holder = at == Where.Ground ? 0 : holder; t.Fx = fx; t.Fy = fy;
            if (at == Where.Ground && S != null && Shape.InFine(fx, fy)) S.Touch(Shape.BigOf(fx, fy));   // 图外没有地形格可动
            if (from.Holder != t.Holder) Emit(fx, fy, new Signal { Show = Math.Max(Size(t), HandSize), Sound = 30, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from.Holder, To = t.Holder } });
            if (from.At != t.At) Emit(fx, fy, new Signal { Show = Size(t), What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "At", From = from.At, To = t.At } });
        }

        // 腐烂快慢因子：温度 Q10≈2（≤0 °C 近乎停）；含水 ≤ 15 % 几乎不烂（干肉、谷）；密封 ×0.3
        public static float RotF(Thing t, float ta)
        {
            float tf = ta <= 0 ? 0.02f : (float)Math.Pow(2, (ta - 20) / 10);
            float wf = Math.Clamp((t.Moisture - 0.15f) / 0.35f, 0, 1);
            return tf * wf * (t.Sealed ? 0.3f : 1);
        }
        // 成分 c 在 ta 下放 days 天烂掉的比例
        public static float RotFrac(Thing t, int c, float ta, float days) => 1 - MathF.Exp(-Comps.Rot[c] * RotF(t, ta) * days);
        // 每月烂掉多少 kg（气味的源强）
        public static float RotRate(Thing t, float ta)
        {
            float s = 0; foreach (int c in Comps.Organic) s += t.C[c] * RotFrac(t, c, ta, 30); return s;
        }

        // 用力削、刻发出的声音：硬对硬响（每 kg 料、每分钟用力）
        void CutSound(Thing target, float force)
        {
            var (cx, cy) = Cell(target);
            Emit(cx, cy, new Signal { Sound = 55 + 5 * Math.Min(8, target.Hardness) + 10 * MathF.Log10(Math.Max(0.1f, force)), Show = 0.5f,
                What = new Change { Of = Subject.Thing, Id = target.Id, Prop = "C" } });
        }
    }
}
