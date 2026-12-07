// 地上的东西、捡、给、拿、倒地（设计稿 6.1–6.3）
// 只有物理：东西在哪、够不够得着、对方能不能抵抗。归谁、该不该拿，世界不管。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class GroundItem { public int Id, X, Y; public object Thing; }

    public partial class WorldSim
    {
        public readonly List<GroundItem> Ground = new List<GroundItem>();
        int _groundNextId = 1;

        // ---------- 倒地 ----------
        public bool IsDown(Agent a) => a.DownUntil >= Field.Tick;
        public void KnockDown(Agent a) { if (a.Alive) a.DownUntil = Field.Tick; }
        public bool CanAct(Agent a) => a.Alive && !IsDown(a);

        // ---------- 随身的东西 ----------
        public bool Carries(Agent a, object t) => t switch
        {
            HerbItem h => a.Bag.Contains(h),
            OreStack o => a.Ores.Contains(o),
            Pill p => a.Pills.Contains(p),
            ArtItem it => a.Arts.Contains(it) || a.Formation?.Item == it,
            Food f => a.Foods.Contains(f),
            JadeSlip j => a.Slips.Contains(j),
            _ => false,
        };
        bool TakeOff(Agent a, object t)
        {
            switch (t)
            {
                case HerbItem h: return a.Bag.Remove(h);
                case OreStack o: return a.Ores.Remove(o);
                case Pill p: return a.Pills.Remove(p);
                case ArtItem it:
                    bool laid = a.Formation?.Item == it;
                    if (a.Arts.Remove(it) || laid) { if (laid) a.Formation = null; return true; }
                    return false;
                case Food f: return a.Foods.Remove(f);
                case JadeSlip j: return a.Slips.Remove(j);
            }
            return false;
        }
        void PutOn(Agent a, object t)
        {
            switch (t)
            {
                case HerbItem h: h.Held = 0; a.Bag.Add(h); break;
                case OreStack o: AddOre(a, o.Id, o.N, o.Q); break;   // 同种矿并成一堆
                case Pill p: a.Pills.Add(p); break;
                case ArtItem it: it.OwnerId = a.Id; a.Arts.Add(it); break;
                case Food f: a.Foods.Add(f); break;
                case JadeSlip j: a.Slips.Add(j); break;
            }
        }

        // 放在地上
        public GroundItem Drop(int x, int y, object t)
        {
            var g = new GroundItem { Id = _groundNextId++, X = x, Y = y, Thing = t };
            Ground.Add(g);
            return g;
        }
        // 把自己身上的东西放在脚下
        public GroundItem Drop(Agent a, object t)
        {
            if (!CanAct(a) || !TakeOff(a, t)) return null;
            return Drop(Math.Max(0, Math.Min(WorldField.GW - 1, (int)a.X)), Math.Max(0, Math.Min(WorldField.GH - 1, (int)a.Y)), t);
        }
        static float DistTo(Agent a, GroundItem g) => Hypot(a.X - (g.X + 0.5f), a.Y - (g.Y + 0.5f));

        // 捡：一格之内地上的东西
        public bool PickUp(Agent a, GroundItem g)
        {
            if (!CanAct(a) || g == null || !Ground.Contains(g) || DistTo(a, g) > Reach) return false;
            Ground.Remove(g); PutOn(a, g.Thing);
            return true;
        }
        // 给：自己身上的东西，给一格之内的人
        public bool Give(Agent a, Agent b, object t)
        {
            if (!CanAct(a) || b == null || a == b || !b.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach || !TakeOff(a, t)) return false;
            PutOn(b, t);
            CheckOath(a, new Deed { Kind = DeedKind.Give, Target = b.Id, Thing = ThingKey(t) });
            return true;
        }
        // 拿：从一格之内的人身上拿；对方倒地或不抵抗才拿得到（能抵抗的人，东西要打下来才拿得走）
        public bool Take(Agent a, Agent b, object t)
        {
            if (!CanAct(a) || b == null || a == b || !b.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            if (!IsDown(b) && !b.Yielding) return false;
            if (!TakeOff(b, t)) return false;
            PutOn(a, t);
            return true;
        }

        // 死了：随身之物全落在原地
        void DropAll(Agent a)
        {
            int x = Math.Max(0, Math.Min(WorldField.GW - 1, (int)a.X)), y = Math.Max(0, Math.Min(WorldField.GH - 1, (int)a.Y));
            foreach (var t in a.Bag.Cast<object>().Concat(a.Ores).Concat(a.Pills).Concat(a.Arts).Concat(a.Foods).Concat(a.Slips).ToList())
                Drop(x, y, t);
            if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item)) Drop(x, y, a.Formation.Item);
            a.Bag.Clear(); a.Ores.Clear(); a.Pills.Clear(); a.Arts.Clear(); a.Foods.Clear(); a.Slips.Clear();
            a.Formation = null;
        }

        // 地上的东西：沾染、腐坏（食物）
        void StepGround()
        {
            for (int i = Ground.Count - 1; i >= 0; i--)
            {
                var g = Ground[i];
                switch (g.Thing)
                {
                    case HerbItem h: SoakHerb(g.X, g.Y, h); break;
                    case OreStack o: SoakOre(g.X, g.Y, o.Id, o.N, o.Q); break;
                    case Food f:
                        AgeFood(g.X, g.Y, f);
                        if (f.Jin < 0.01f) { for (int e = 0; e < 5; e++) Field.Deposit(g.X, g.Y, (Element)e, f.Q[e]); Ground.RemoveAt(i); }
                        break;
                }
            }
        }
    }
}
