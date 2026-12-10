// 认知（阶段 2b）之接入感知：一次感知（同一时刻的一批 Percept）记进记忆。
//   认出是谁（≥ Who）的才记成事实（主体有 Id）；只认出哪类、只知有东西的不记（无从索引）。
//   同一批里：某人身边有别人 = 一次机会；东西从别人到他 / 从他到别人、他发出的变化让别人身体变坏 = 印象；
//   他身体动了（动作）且身边的东西变了（与我记得的不同）= 一条做法（动作 + 他手里东西的主要成分 + 周围状态 → 结果）。
//   本体感（Self）：自己身体的状态与变化，与亲见同样记（亲见、清清楚楚）。
//   听清的话：是事实或做法就按听说记下（来源 = 说话人）。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public const float NearM = 3, OthersM = 20;   // 够得着（机会、动作与结果相连）；旁人范围
        // 物种级印象的键：见某物种的身体做了什么，同记一笔在这里（生人先看物种）
        public static int KindKey(int kind) => -(kind + 2);

        // around：周围状态（"旁:干" 等），由调用方按此人所处给；感知暂不出天气、季节
        public void Take(List<Percept> ps, float myX, float myY, int myAge, long tick, IEnumerable<string> around = null, double now = -1)
        {
            if (now < 0) now = tick * (double)Air.SecPerMonth;
            Peak = 0;
            var who = new Dictionary<int, (float x, float y, int age)>(); var clar = new Dictionary<int, float>();
            Dictionary<int, int> kinds = null;
            Dictionary<int, List<string>> held = null, acts = null;
            List<(float x, float y, string o)> outs = null;
            List<(int a, int v, Effect e)> deeds = null;
            if (Me != 0) who[Me] = (myX, myY, myAge);
            foreach (var p in ps)
            {
                if (p.Body && p.Who != 0)
                {
                    who[p.Who] = (p.X, p.Y, (int)p.Age);
                    clar[p.Who] = Math.Max(clar.TryGetValue(p.Who, out var c0) ? c0 : 0, p.Clarity);
                    Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "X,Y", Value = (p.X, p.Y), Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                    if (p.Kind != int.MinValue)
                    {
                        (kinds ??= new Dictionary<int, int>())[p.Who] = p.Kind;
                        Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "Kind", Value = p.Kind, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                        if (p.Mass > 0) Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "Mass", Value = p.Mass, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                    }
                    if (p.Age >= 0) Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "Age", Value = p.Age, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                    if (p.Looks >= 0 && p.Who != Me) Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "Looks", Value = p.Looks, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                    continue;
                }
                if (p.Said != null && p.Who != 0 && Heard(p.SaidId, p.SaidTick))
                {
                    if (p.Said is Fact sf) Hear(sf, p.Who, tick);
                    else if (p.Said is Recipe sr) HearRecipe(sr, p.Who, tick);
                }
                var c = p.What; if (c == null || c.Id == 0) continue;
                var old = Get(c.Of, c.Id, c.Prop);
                // 本体感给的是此刻状态；与记得的自己不同，就是一次变化（从记得的变成现在的）
                if (p.By == Channel.Self && c.From == null && old != null && !Same(old.Value, c.To)) c = new Change { Of = c.Of, Id = c.Id, Prop = c.Prop, From = old.Value, To = c.To };
                bool changed = c.From != null || old == null || !Same(old.Value, c.To);
                Note(new Fact { Of = c.Of, Id = c.Id, Prop = c.Prop, From = c.From, Value = c.To, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                if (c.Of == Subject.Patch && c.Prop == "Yield" && c.To is float yk && Get(Subject.Patch, c.Id, "Veg")?.Value is int veg) LearnYield(veg, yk);   // 走进这片看到的：记进这种草木的经验
                if (c.Of == Subject.Cell && c.Prop == "Ripe") { var lk = new Key(Subject.Cell, c.Id, "Looks"); if (p.Looks >= 0) Note(new Fact { Of = Subject.Cell, Id = c.Id, Prop = "Looks", Value = p.Looks, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick); else Drop(lk); }
                if (p.Looks >= 0 && c.Of == Subject.Thing) Note(new Fact { Of = Subject.Thing, Id = c.Id, Prop = "Looks", Value = p.Looks, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                if (p.By == Channel.Self && c.Of == Subject.Body) continue;   // 身体状态不是动作，也不是谁对谁做了什么（那由看见 / 听见的那份定）
                if (c.Of == Subject.Thing && c.Prop == "Holder")
                {
                    if (c.From == null && c.To is int h && h != 0 && p.Looks >= 0) Add(ref held, h, "持:" + (Comp)p.Looks);
                    if (c.From is int a && c.To is int b && a != 0 && b != 0) { Add(ref deeds, (b, a, Effect.In)); Add(ref deeds, (a, b, Effect.Out)); }
                }
                else if (c.Of == Subject.Body && p.Who != 0 && c.Id == p.Who) { if (c.Prop != "X,Y") Add(ref acts, p.Who, $"{c.Prop}={c.To}"); }
                else if (c.Of == Subject.Body && p.Who != 0 && c.Id != p.Who && Worse(c)) Add(ref deeds, (p.Who, c.Id, Effect.Harm));
                else if (c.Of == Subject.Thing && changed && c.To != null) (outs ??= new List<(float, float, string)>()).Add((p.X, p.Y, $"{c.Prop}={c.To}"));
            }

            // 机会：每个认得的人身边（够得着）有一个人，算一次
            foreach (var kv in who)
                foreach (var kv2 in who)
                    if (kv.Key != kv2.Key && kv.Key != Me && D(kv.Value, kv2.Value) <= NearM) { int s = Situ(who, kv.Key, kv2.Key); Chance(kv.Key, s, 1); if (kinds != null && kinds.TryGetValue(kv.Key, out var k)) Chance(KindKey(k), s, 1); }
            if (deeds != null)
                foreach (var (a, v, e) in deeds)
                {
                    int s = who.ContainsKey(a) && who.ContainsKey(v) ? Situ(who, a, v) : Impression.SitOf(true, false);
                    Saw(a, e, s, 1); if (kinds != null && kinds.TryGetValue(a, out var k)) Saw(KindKey(k), e, s, 1);
                }

            // 做法：动作者身边的东西变了。没马上出结果的挂着等：近处后来出了结果 = 成（记下等了多久）；
            //   等过 2 × max(学到的动手到出结果, 看到他动手的时长) 还没有 = 看见一次没成（对证我记得的同动作做法）
            if (acts != null)
                foreach (var kv in acts)
                {
                    if (!who.TryGetValue(kv.Key, out var pa)) continue;
                    var present = new List<string>();
                    if (held != null && held.TryGetValue(kv.Key, out var hl)) present.AddRange(hl);
                    if (around != null) present.AddRange(around);
                    float cl = kv.Key == Me ? 1 : Math.Min(1, (clar.TryGetValue(kv.Key, out var cv) ? cv : ClearAt) / ClearAt);
                    foreach (var act in kv.Value)
                    {
                        var pd = _pend.Find(x => x.Who == kv.Key && x.Act == act);
                        if (pd == null) _pend.Add(pd = new Pend { Who = kv.Key, Act = act, T0 = now });
                        pd.Last = now; pd.X = pa.x; pd.Y = pa.y; pd.Present = present; pd.Clear = Math.Max(pd.Clear, cl);
                    }
                }
            for (int i = _pend.Count - 1; i >= 0; i--)
            {
                var pd = _pend[i]; bool any = false;
                if (outs != null)
                    foreach (var (ox, oy, o) in outs)
                    {
                        if (D((pd.X, pd.Y, 0), (ox, oy, 0)) > NearM) continue;
                        any = true; Watch(pd.Act, o, pd.Present, tick, pd.Who, pd.Clear, lag: (float)(now - pd.T0));
                    }
                if (any) { _pend.RemoveAt(i); continue; }
                if (now - pd.T0 > 2 * Math.Max(LagOf(pd.Act), pd.Last - pd.T0)) { SawFail(pd.Act, pd.Present, tick, pd.Who, pd.Clear); _pend.RemoveAt(i); }
            }
        }
        sealed class Pend { public int Who; public string Act; public double T0, Last; public float X, Y, Clear; public List<string> Present; }
        readonly List<Pend> _pend = new List<Pend>();   // 看到动手、还没见结果的

        static float D((float x, float y, int age) a, (float x, float y, int age) b) { float dx = a.x - b.x, dy = a.y - b.y; return MathF.Sqrt(dx * dx + dy * dy); }
        // 情境：除了 a、v 还有没有旁人（我自己是看的人也算）；v 是否比 a 弱（看得出的年纪：老小对壮年）
        int Situ(Dictionary<int, (float x, float y, int age)> who, int a, int v)
        {
            bool others = false;
            foreach (var kv in who) if (kv.Key != a && kv.Key != v && D(kv.Value, who[a]) <= OthersM) { others = true; break; }
            return Impression.SitOf(others, Weak(who[v].age) && !Weak(who[a].age));
        }
        static bool Weak(int age) => age >= 0 && (age < 14 || age > 60);
        static bool Worse(Change c)
        {
            if (c.Prop == "Alive") return c.To is bool b && !b;
            if (c.From is float f && c.To is float t) return c.Prop.Contains("Hurt") ? t > f : t < f;
            return false;
        }
        static void Add<TK, TV>(ref Dictionary<TK, List<TV>> d, TK k, TV v) { d ??= new Dictionary<TK, List<TV>>(); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<TV>(); l.Add(v); }
        static void Add<TV>(ref List<TV> l, TV v) { (l ??= new List<TV>()).Add(v); }
    }

    // 所有心：按身体 Id 外挂（身体仍是纯数据）。人用 Human 参数，动物用 Beast
    public sealed class Minds
    {
        readonly Dictionary<int, Mind> _m = new Dictionary<int, Mind>();
        public int Count => _m.Count;
        public Mind Of(Xianxia.Body.Body b)
        {
            lock (_m)
            {
                if (!_m.TryGetValue(b.Id, out var m))
                {
                    _m[b.Id] = m = new Mind(b.Id, b.Species < 0 ? MindParams.Human : MindParams.Beast);
                    if (b.Species < 0 && b.Age < 1f / 12) m.Innate(Mind.KindKey(b.Species), Effect.Out, Mind.InnateHelp, Mind.InnateN);   // 刚出生就有的先验
                }
                return m;
            }
        }
        public Mind Get(int id) { lock (_m) return _m.TryGetValue(id, out var m) ? m : null; }
        public IEnumerable<Mind> All => _m.Values;
        // 同一时刻：全体感知并记下（并行；每颗心只改自己）
        public void Sense(Scene sc, IList<Xianxia.Body.Body> who, Func<Xianxia.Body.Body, IEnumerable<string>> around = null)
        {
            var ms = new Mind[who.Count]; for (int i = 0; i < who.Count; i++) ms[i] = Of(who[i]);
            var ps = Perception.All(sc, who);
            Par.For(0, who.Count, i => { var b = who[i]; ms[i].Take(ps[i], Xianxia.Body.BodyRules.Mx(b), Xianxia.Body.BodyRules.My(b), (int)b.Age, sc.W.Tick, around?.Invoke(b)); });
        }
        // 每月：全体淡忘（并行）
        public void Month(long tick) { var l = new List<Mind>(_m.Values); Par.For(0, l.Count, i => l[i].Month(tick)); }
    }
}
