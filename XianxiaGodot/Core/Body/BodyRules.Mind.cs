// 身体规则 · 神识与心魔誓
//   眼睛：范围内看得见人在哪、大致年纪（在做什么由表现层另记）；修为看不见。
//   神识：花灵气（散回天地）探查，力道 = 投入 × 神识 / 100 ÷ 距离衰减；压过护体（存量 × (1+ρ)）才看得透；对方体内有灵气就察觉。随身之物探不到。
//   心魔誓：天道记下誓言；违背就心魔 +1（冲关成功率减半，永不消退）。发不发、守不守由人定。
using System;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public sealed class Sight { public int Id; public float X, Y; public int Age; }
    public sealed class ProbeResult { public bool Through; public bool Cultivator; public int Realm; public float CapSum, Rho; }

    public static partial class BodyRules
    {
        public const float EyeRange = 12;   // 格

        public static Sight Look(Body a, Body b)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive || Dist(a, b) > EyeRange) return null;
            return new Sight { Id = b.Id, X = b.X, Y = b.Y, Age = (int)b.Age };
        }

        public static float Guard(Body b) => b.Qi * (1 + b.Rho);

        public static ProbeResult Probe(Body a, Body b, float q, WorldField w)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
            if (a.Shenshi <= 0 || a.Qi <= 0 || q <= 0) return null;
            float dm = Dist(a, b) * WorldField.CellMeters;
            if (dm > QiRules.ShenshiMaxRange) return null;
            var d = Draw(a, q); float spent = d.Sum();
            Deposit(a, w, d);
            float force = spent * a.Shenshi / 100f / QiRules.DistFactor(dm);
            if (b.Qi > 0)
            {
                int i = b.Felt.FindIndex(f => f.who == a.Id);
                if (i >= 0) b.Felt[i] = (a.Id, w.Tick); else b.Felt.Add((a.Id, w.Tick));
            }
            var r = new ProbeResult { Through = force > Guard(b) };
            if (r.Through) { r.Cultivator = b.Opened > 0; r.Realm = b.Realm; r.CapSum = b.CapSum; r.Rho = b.Rho; }
            return r;
        }

        // ---------- 心魔誓 ----------
        public static Oath Swear(Bodies all, Body a, long tick, params Clause[] clauses)
        {
            var o = new Oath { Id = all != null ? all.NextOath++ : 0, At = tick };
            o.Clauses.AddRange(clauses);
            a.Oaths.Add(o);
            return o;
        }
        // 做了一件事：违背的誓作废并罚；履行的义务记下
        public static void CheckOath(Body a, Deed d)
        {
            foreach (var o in a.Oaths)
            {
                if (o.Broken) continue;
                foreach (var c in o.Clauses)
                {
                    if (c.Done || c.Who != d.Target) continue;
                    bool hit = string.IsNullOrEmpty(c.Thing) || c.Thing == d.Thing;
                    if (c.Kind == ClauseKind.NoAttack && d.Kind == DeedKind.Attack) { Break(a, o); break; }
                    if (c.Kind == ClauseKind.Defend && d.Kind == DeedKind.LeftUnaided) { Break(a, o); break; }
                    if (hit && c.Kind == ClauseKind.Give && d.Kind == DeedKind.Give) c.Done = true;
                    if (hit && c.Kind == ClauseKind.Teach && d.Kind == DeedKind.Teach) c.Done = true;
                }
            }
        }
        // 到期没履行的义务
        public static void CheckOathsDue(Body a, long tick)
        {
            foreach (var o in a.Oaths)
                if (!o.Broken && o.Clauses.Any(c => !c.Done && c.Due >= 0 && tick > c.Due && (c.Kind == ClauseKind.Give || c.Kind == ClauseKind.Teach)))
                    Break(a, o);
        }
        static void Break(Body a, Oath o) { o.Broken = true; a.Xinmo++; }
    }
}
