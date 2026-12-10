// 意（一人一个）：看哪样亏 → 倒推 → 预测打分 → 排进行动队列。只读自己的心与本体感
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        public readonly B B; public readonly Mind M; public readonly WillParams P; public readonly Random Rng;
        public WorldField World; public Xianxia.Body.Bodies All;
        public Will(B b, Mind m, WillParams p, int seed) { B = b; M = m; P = p; Rng = new Random(seed ^ b.Id * 7919); m.Esteem = who => Esteem.Of(this, who); }

        // 世界里的东西：只为排动作时引用那一件（拿不到 = 已没了，照记忆排，做时落空）。驱动每片给一张表；单独调用时现查
        internal Dictionary<int, Thing> Things;
        internal Dictionary<int, List<Thing>> HeldBy;
        internal bool Given;          // 表由驱动给（每片一张）
        int _seen = -1;
        void Index()
        {
            if (World?.Matter == null) return;
            if (Things != null && (Given || _seen == World.Matter.All.Count)) return;
            _seen = World.Matter.All.Count;
            Things = new Dictionary<int, Thing>(); HeldBy = new Dictionary<int, List<Thing>>();
            Wills.IndexInto(World.Matter, Things, HeldBy);
        }
        public Thing Find(int id) { Index(); return Things != null && Things.TryGetValue(id, out var t) ? t : null; }
        // 本体感：身上的东西
        static readonly List<Thing> None = new List<Thing>();
        public List<Thing> Held() { Index(); return HeldBy != null && HeldBy.TryGetValue(B.Id, out var l) ? l : None; }
        public bool HoldsId(int id) { foreach (var t in Held()) if (t.Id == id) return true; return false; }
        public bool Holds(string cond) { foreach (var t in Held()) if ("持:" + (Comp)Matter.Looks(t) == cond) return true; return false; }
        public B Body(int id) => All?.Get(id);

        // 位置（米）
        public float Mx => B.X * WorldField.CellMeters;
        public float My => B.Y * WorldField.CellMeters;
        // 记得的某身体此刻在哪（米）；不记得 = null
        public (float x, float y)? PosOf(int id) => M.Get(Subject.Body, id, "X,Y")?.Value is ValueTuple<float, float> p ? p : ((float, float)?)null;
        // 记得的物种：人 = -1；没记 = 当作同类
        public int KindOf(int who) => M.Get(Subject.Body, who, "Kind")?.Value is int k ? k : B.Species;
        public static float Dist(float ax, float ay, float bx, float by) { float dx = ax - bx, dy = ay - by; return MathF.Sqrt(dx * dx + dy * dy); }

        // 记得的、此刻在苦主旁人范围内的身体数（不算我和他）
        public int Witnesses(int victim, long tick)
        {
            var vp = PosOf(victim); if (vp == null) return 0;
            int n = 0;
            foreach (var f in M.With("X,Y"))
            {
                if (f.Of != Subject.Body || f.Id == B.Id || f.Id == victim || f.Tick < tick || !(f.Value is ValueTuple<float, float> q)) continue;
                if (Dist(q.Item1, q.Item2, vp.Value.x, vp.Value.y) <= Mind.OthersM) n++;
            }
            return n;
        }

        // 记得的「样子」事实：每回想事（Prep）按样子分一次组；吃的目标看全部，「持:X」只看样子是 X 的东西
        internal IEnumerable<Fact> LooksFor(Volition.Goal g)
        {
            if (g.Food || !g.Want.StartsWith("持:") || !Enum.TryParse<Comp>(g.Want.Substring(2), out var c)) return M.With("Looks");
            if (_looks == null || _looksAt != _prep)
            {
                _looks = new Dictionary<int, List<Fact>>(); _looksAt = _prep;
                foreach (var f in M.With("Looks")) if (f.Of == Subject.Thing && f.Value is int k) { if (!_looks.TryGetValue(k, out var l)) _looks[k] = l = new List<Fact>(); l.Add(f); }
            }
            return _looks.TryGetValue((int)c, out var r) ? r : (IEnumerable<Fact>)Array.Empty<Fact>();
        }
        Dictionary<int, List<Fact>> _looks; int _looksAt = -1;
        // 我记得的、还活着的某人的血亲（id, 亲缘）：每回想事（Prep）各算一次
        internal List<(int id, float r)> KinOf(int victim)
        {
            if (_kinOf == null || _kinAt != _prep) { _kinOf = new Dictionary<int, List<(int, float)>>(); _kinAt = _prep; }
            if (_kinOf.TryGetValue(victim, out var l)) return l;
            l = new List<(int, float)>();
            foreach (var f in M.With("X,Y"))
            {
                if (f.Of != Subject.Body || f.Id == B.Id || f.Id == victim) continue;
                var o = Body(f.Id); if (o != null && !o.Alive) continue;
                float r = RelateOf(f.Id, victim); if (r > 0) l.Add((f.Id, r));
            }
            return _kinOf[victim] = l;
        }
        Dictionary<int, List<(int, float)>> _kinOf; int _kinAt = -1;
        // 两个别人之间的亲缘（同样只凭我记得的爹娘：父母子女、同胞 1/2，祖孙 1/4）
        public float RelateOf(int a, int b)
        {
            if (a == 0 || b == 0 || a == b) return 0;
            if (a == B.Id) return Relate(b); if (b == B.Id) return Relate(a);
            int Mom(int x) => M.Get(Subject.Body, x, "MotherId")?.Value is int v ? v : 0;
            int Dad(int x) => M.Get(Subject.Body, x, "FatherId")?.Value is int v ? v : 0;
            int am = Mom(a), ad = Dad(a), bm = Mom(b), bd = Dad(b);
            if (am == b || ad == b || bm == a || bd == a) return 0.5f;
            if (am != 0 && am == bm || ad != 0 && ad == bd) return 0.5f;
            if (am != 0 && (Mom(am) == b || Dad(am) == b) || ad != 0 && (Mom(ad) == b || Dad(ad) == b)) return 0.25f;
            if (bm != 0 && (Mom(bm) == a || Dad(bm) == a) || bd != 0 && (Mom(bd) == a || Dad(bd) == a)) return 0.25f;
            return 0;
        }
        // 亲缘（记忆两层）：父母子女同胞 1/2，祖孙 1/4
        public float Relate(int id)
        {
            if (id == 0 || id == B.Id) return 0;
            if (M.Kin(id)) return 0.5f;
            int Mom(int x) => M.Get(Subject.Body, x, "MotherId")?.Value is int v ? v : 0;
            int Dad(int x) => M.Get(Subject.Body, x, "FatherId")?.Value is int v ? v : 0;
            int mm = Mom(B.Id), md = Dad(B.Id), om = Mom(id), od = Dad(id);
            if (mm != 0 && mm == om || md != 0 && md == od) return 0.5f;                    // 同胞
            if (om != 0 && M.Kin(om) && om != Mom(B.Id) || od != 0 && M.Kin(od) && od != Dad(B.Id)) return 0.25f;   // 孙
            if (mm != 0 && (Mom(mm) == id || Dad(mm) == id) || md != 0 && (Mom(md) == id || Dad(md) == id)) return 0.25f;   // 祖
            return 0;
        }
    }
}
