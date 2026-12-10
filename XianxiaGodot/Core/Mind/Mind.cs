// 认知（阶段 2b）：一个身体的记忆。认知不是新规则：存下感知 + 推断；记忆强弱由「对自己的利害」定（趋利避害）。
//   强度 = 清晰度 × 要紧度，按月指数衰减（惰性结算），再见、回想加强，低于阈值即忘；不设条数上限。
//   要紧度 = 对自己身体、所持东西、血亲的直接影响量 + 新奇度。间接价值待阶段 3 意志。
//   无意志：说什么、做什么由调用方（测试）定。
using System;
using System.Collections.Generic;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public readonly int Me;
        public readonly MindParams P;
        readonly Dictionary<Key, Fact> _facts = new Dictionary<Key, Fact>();
        readonly Dictionary<string, Dictionary<Key, Fact>> _byProp = new Dictionary<string, Dictionary<Key, Fact>>();   // 按属性名的索引
        static readonly Fact[] NoFacts = new Fact[0];
        public float Peak;                  // 本次 Take 记下的事实最大要紧度（打断用）
        public Mind(int me, MindParams p = null) { Me = me; P = p ?? MindParams.Human; }

        public int Count => _facts.Count;
        public IEnumerable<Fact> Facts => _facts.Values;
        public Fact Get(Subject of, int id, string prop) => _facts.TryGetValue(new Key(of, id, prop), out var f) ? f : null;
        public Fact Get(Key k) => _facts.TryGetValue(k, out var f) ? f : null;
        public ICollection<Fact> With(string prop) => _byProp.TryGetValue(prop, out var d) ? d.Values : (ICollection<Fact>)NoFacts;
        public bool Knows(Key k, long tick) => _facts.TryGetValue(k, out var f) && Cur(f, tick) >= P.Forget;

        // 此刻的强度（惰性衰减）
        public float Cur(Fact f, long tick) => tick <= f.At ? f.Strength : f.Strength * MathF.Pow(P.Keep, tick - f.At);

        // 记下一条事实（亲见：Via 空；听说：Via 非空，由 Hear 进来）
        public Fact Note(Fact f, long tick)
        {
            var k = f.Key; _facts.TryGetValue(k, out var old);
            if (old != null && old.Hand > 0 && f.Hand == 0 && f.Tick - old.Tick <= 1 && old.Tick <= f.Tick + 1)
                Verify(old.Via, Same(old.Value, f.Value));            // 对证：听来的，亲眼见了
            if (old != null && old.Hand == 0 && f.Hand > 0)
            {   // 听来的不盖过亲见的；同一时候的事说得不一样 → 说话人错一次
                if (f.Tick - old.Tick <= 1 && old.Tick - f.Tick <= 1) Verify(f.Via, Same(old.Value, f.Value));
                Touch(old, P.Again, tick); return old;
            }
            float w = Relevance(f, old);
            if (f.Hand > 0) w *= Belief(f);
            float add = P.Learn * Math.Min(1, f.Clarity / Organs.WhoAt) * w;
            float s = old != null ? Cur(old, tick) : 0;
            f.Weight = w; f.Strength = s + add; f.At = tick;
            _facts[k] = f;
            if (!_byProp.TryGetValue(k.Prop, out var d)) _byProp[k.Prop] = d = new Dictionary<Key, Fact>();
            d[k] = f;
            if (w > Peak) Peak = w;
            return f;
        }
        // 亲身对证落空（去了、伸手了，没有）：这条记忆作废
        public void Drop(Key k) { if (_facts.Remove(k) && _byProp.TryGetValue(k.Prop, out var d)) d.Remove(k); }
        void Touch(Fact f, float w, long tick) { f.Strength = Cur(f, tick) + P.Learn * w; f.At = tick; }

        // 回想（含转述）一次：加强
        public Fact Recall(Key k, long tick) { var f = Get(k); if (f != null) Touch(f, P.Recall * Math.Max(f.Weight, P.Again), tick); return f; }

        // 要紧度：对自己身体、所持东西、血亲的直接影响量 + 新奇度
        public float Relevance(Fact f, Fact old)
        {
            float r = 0;
            if (f.Of == Subject.Body && f.Id == Me) r += P.SelfK * Mag(f);
            else if (f.Of == Subject.Thing && f.Prop == "Holder" && (IsMe(f.From) || IsMe(f.Value) || Mine(f.Id))) r += P.ThingK;
            else if (f.Of == Subject.Body && Kin(f.Id)) r += P.KinK * (f.From != null ? Mag(f) : 1);
            if ((f.Prop == "MotherId" || f.Prop == "FatherId") && (f.Id == Me || IsMe(f.Value))) r += P.KinK;
            r += old == null || !Same(old.Value, f.Value) || f.From != null ? P.New : P.Again;
            return r;
        }
        bool IsMe(object v) => v is int i && i == Me && Me != 0;
        bool Mine(int thing) => Get(Subject.Thing, thing, "Holder") is Fact h && IsMe(h.Value);
        // 血亲：记得的生养关系（可认错、冒认：记的是自己信的）
        public bool Kin(int id)
        {
            if (id == 0 || id == Me) return false;
            if (Get(Subject.Body, Me, "MotherId")?.Value is int m && m == id) return true;
            if (Get(Subject.Body, Me, "FatherId")?.Value is int fa && fa == id) return true;
            return IsMe(Get(Subject.Body, id, "MotherId")?.Value) || IsMe(Get(Subject.Body, id, "FatherId")?.Value);
        }
        // 变化量：数值差；没了命最大；其余算 1
        static float Mag(Fact f)
        {
            if (f.Value is bool b && !b && f.Prop == "Alive") return 10;
            if (f.From != null && Num(f.From, out var a) && Num(f.Value, out var c)) return 1 + Math.Abs(c - a);
            return 1;
        }

        // 每月批量：淡忘（强度结算到此刻，低于阈值即删）；印象、做法同样淡
        public void Month(long tick)
        {
            List<Key> drop = null;
            foreach (var kv in _facts)
            {
                var f = kv.Value; f.Strength = Cur(f, tick); f.At = tick;
                if (f.Strength < P.Forget) (drop ??= new List<Key>()).Add(kv.Key);
            }
            if (drop != null) foreach (var k in drop) { _facts.Remove(k); if (_byProp.TryGetValue(k.Prop, out var d)) d.Remove(k); }
            FadeImpressions(); FadeRecipes(tick); ForgetHeard(tick); FadeYield();
        }

        // 两个值算不算一样（粗：量差 10% 内、位置 20 m 内；Id 要相同）
        public static bool Same(object a, object b)
        {
            if (a == null || b == null) return a == b;
            if (a is int i && b is int j) return i == j;   // 整数是身份（Id）、个数：要一样
            if (Num(a, out var x) && Num(b, out var y)) return Math.Abs(x - y) <= 0.1f * Math.Max(Math.Abs(x), Math.Abs(y)) + 1e-3f;
            if (a is ValueTuple<float, float> p && b is ValueTuple<float, float> q) { float dx = p.Item1 - q.Item1, dy = p.Item2 - q.Item2; return dx * dx + dy * dy <= 400; }
            return a.Equals(b);
        }
        static bool Num(object o, out float v)
        {
            switch (o) { case float f: v = f; return true; case int i: v = i; return true; case double d: v = (float)d; return true; }
            v = 0; return false;
        }
    }
}
