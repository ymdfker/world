// 世界模拟 · 感知（设计稿第 2 节）
//   眼睛：人人都有，范围内的人在哪、在做什么、大致年纪都看得见；修为、身家看不见
//   神识：调度灵气去探查。每次都要花灵气（用掉的散回天地），力道 = 投入 × 神识 / 100，随距离衰减；
//         压过对方护体（灵气存量 × (1 + 肉身浓度)）才看得出对方的身体开发程度；对方体内有灵气就会察觉。随身之物探不到。
// 什么时候看、探谁、花多少，由人自己决定（阶段 2、3）。
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class Sight { public int Id; public float X, Y; public Act Doing; public string Note; public int Age; }
    public sealed class ProbeResult { public bool Through; public bool Cultivator; public int Realm; public float CapSum, Rho; }

    public sealed partial class WorldSim
    {
        public const float EyeRange = 12;   // 格

        public Sight Look(Agent a, Agent b)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
            if (Hypot(a.X - b.X, a.Y - b.Y) > EyeRange) return null;
            bool now = b.DoingTick == Field.Tick;
            return new Sight { Id = b.Id, X = b.X, Y = b.Y, Doing = now ? b.Doing : Act.None, Note = now ? b.DoingNote : null, Age = (int)b.Age };
        }

        public static float Guard(Agent b) => b.Qi * (1 + b.Rho);

        public ProbeResult Probe(Agent a, Agent b, float q)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
            if (a.Shenshi <= 0 || a.Qi <= 0 || q <= 0) return null;
            float dm = Hypot(a.X - b.X, a.Y - b.Y) * WorldField.CellMeters;
            if (dm > QiRules.ShenshiMaxRange) return null;
            var d = DrawQi(a, q);
            float spent = 0; foreach (var v in d) spent += v;
            Deposit(a, d);
            float force = spent * a.Shenshi / 100f / QiRules.DistFactor(dm);
            if (b.Qi > 0)   // 每个探查者只记最近一次
            {
                int i = b.Felt.FindIndex(f => f.who == a.Id);
                if (i >= 0) b.Felt[i] = (a.Id, Field.Tick); else b.Felt.Add((a.Id, Field.Tick));
            }
            var r = new ProbeResult { Through = force > Guard(b) };
            if (r.Through) { r.Cultivator = b.Opened > 0; r.Realm = b.Realm; r.CapSum = b.CapSum; r.Rho = b.Rho; }
            return r;
        }
    }
}
