// 捉（4a）：兔、鱼按格记量（Biota 的小生物），不是一只只的身体。人在那一格里走着找：
//   碰上 = 我走过的一条带（两边各「惊走距离」宽）里有几只（密度 × 带宽 × 步速）；碰上了它在 x 米处惊起（x 在 0..惊走距离 上均匀），
//   x 在臂长内就一把抓住；不然它跑了——手上有能扔的（陆上），就隔 x 米扔一下，打中且一下够致死量才算到手（Work.HitP、ThrowDose）。
//   到手：一只成体（物种 Adult 活重）从格里的量挪成一件东西（尸体）在手上，干物、灵气随走，水从海来（同 Beast.Corpse）——质量守恒。
//   等到第一只的时间按泊松过程抽：捉到即停。没有「捕鱼」「抓兔」的规则：去不去、捉多久由决策按同一打分选
using System;
using Xianxia.Body;
using Xianxia.Life;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        // 格里这一种有几只（按成体折）
        // 统一身体后：群里的只数 + 已成个体的（近处有身体感知时群抽成个体，见 Biota.Materialize）
        public static float Count(Biota L, int prey, int i) { L.Indiv[prey].TryGetValue(i, out int k); return L.HerdCount(prey, i) + k; }
        // 手上最趁手扔的一件（打中一只成体占致死量最多的）
        public static Thing Missile(B b, WorldField w, int prey)
        {
            if (w?.Matter == null || Species.All[prey].Aquatic) return null;
            Thing best = null; float bd = 0;
            foreach (var t in w.Matter.All) if (t.At == Where.Body && t.Holder == b.Id && !t.Worn && t.Mass > 0) { float d = ThrowDose(b, t, Species.All[prey].Adult); if (d > bd) { bd = d; best = t; } }
            return best;
        }
        // 每秒捉到几只（期望）：n 只在一格（Biota.Area m²）里
        public static float CatchRate(B b, int prey, float n, Thing missile, float aim)
        {
            var sp = Species.All[prey]; if (n <= 0 || sp.Fid <= 0) return 0;
            float enc = n / Biota.Area * 2 * sp.Fid * Verbs.WalkV;
            float grab = Math.Min(1, ReachM / sp.Fid), shot = 0;
            if (missile != null && sp.Fid > ReachM)
            {   // 隔 x 扔：x 在 (臂长, 惊走距离) 上均匀，取几点平均
                float kill = Math.Min(1, ThrowDose(b, missile, sp.Adult)), r = BodyR(sp.Adult), v = ReleaseV(b, missile.Mass); const int K = 8;
                for (int k = 0; k < K; k++) { float x = ReachM + (sp.Fid - ReachM) * (k + 0.5f) / K; if (x <= Range(v)) shot += HitP(x, r, aim) * kill / K; }
                shot *= 1 - grab;
            }
            return enc * (grab + shot);
        }

        public static readonly int[] Caught = new int[Species.Grouped];   // 诊断：各种捉到几只
        // 在这格找 sec 秒：返回真用的秒（捉到一只即停）
        public static double Catch(B b, Act a, double sec, WorldField w, Clock c, int loud = 1)
        {
            var L = w?.Biota; if (L == null || !b.Alive || a.Prey < 0 || a.Prey >= Species.Grouped) return sec;
            int i = a.Cell >= 0 ? a.Cell : b.Cell; if (b.Cell != i) return sec;   // 人不在那一格：碰不上
            var sp = Species.All[a.Prey]; double now = c?.Now ?? 0;
            float aim = Stamina.Aim(b, Skill.Of(b, null, Mode.Pull, null, now));
            var m = Missile(b, w, a.Prey);
            float rate = CatchRate(b, a.Prey, Count(L, a.Prey, i), m, aim);
            Skill.Use(b, null, Mode.Pull, null, 1, now);
            if (rate <= 0) return sec;
            var rng = new Random(Seed(w.Tick, b.Id, i, (long)(now * 16)));
            double t = -Math.Log(1 - rng.NextDouble()) / rate;
            if (t > sec) return sec;
            if (w.Matter == null) return sec;
            // 到手一只：格里已成个体的先（它死在手里成尸体，同一切身体的 BodyRules.Corpse）；否则从群里抽一只成个体再捉
            B prey = null;
            foreach (var o in L.Beasts.All) if (o.Alive && o.Species == a.Prey && o.Cell == i) { prey = o; break; }
            if (prey == null) { var got = L.Materialize(a.Prey, i, new Random(Seed(w.Tick, b.Id, i, (long)(now * 16) + 1)), 1); if (got.Count == 0) return sec; prey = got[0]; }
            BodyRules.Die(prey, w, "caught");
            var th = BodyRules.Corpse(prey, w); if (th == null) return sec;
            th.At = Where.Body; th.Holder = b.Id; th.Stowed = false;
            System.Threading.Interlocked.Increment(ref Caught[a.Prey]);
            c?.Dirty.Add(b.Id);
            if (loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 35, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = th.Id, Prop = "Holder", From = 0, To = b.Id } });
            return t;
        }
    }
}
