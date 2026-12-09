// 3c 多代搭架：一月一步。选择是真的（Will.Choose：真打分、真权重、真记忆）。
//   以下由搭架代行，只在测试里、不是规则：自然产出（Yield 查表）、哺育（未成年吃爹娘身上的）、配对（同群近处随机）、
//   感知（Show：把感知本会给的事实直接记进心里）。不跑走路与逐秒物理（3a/3b 已测；多代跑不动）
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Volition;

public sealed class Pop : IDisposable
{
    public readonly WorldField W = BTH.W; public readonly Bodies Bs = new Bodies(); public readonly Minds Ms = new Minds(); public readonly Wills Ws;
    public readonly Random R; public const float See = 2;                  // 看得见的距离（格）
    public Func<string, int, int, float> Yield = (act, group, month) => 0;   // 搭架代自然：动作、群、第几月 → 成了得多少可消化 kg（0 = 没成）
    public readonly Dictionary<int, int> Group = new Dictionary<int, int>();
    public readonly Dictionary<int, (Recipe r, bool ok, float kg)> Did = new Dictionary<int, (Recipe, bool, float)>();
    readonly long _t0; readonly List<Thing> _made = new List<Thing>(); public int Month;
    public Pop(int seed) { R = new Random(seed); Ws = new Wills(Ms, seed); _t0 = W.Tick; }
    double U() => R.NextDouble();
    public Body Add(int group, float x, float y, float age, bool female, params (string act, string outcome, float s)[] lore)
    {
        var b = BodyRules.Born(Bs, x, y, age, W.Tick, U); b.Female = female; b.Life = 60 + 15 * (float)U(); Group[b.Id] = group;
        var m = Ms.Of(b);
        foreach (var (a, o, s) in lore) m.Inherit(new Recipe { Act = a, Outcome = o, Strength = s, Got = 10, GotPro = ProFrac * 10, Via = new[] { Ancestors.Elder } }, W.Tick);
        return b;
    }
    public IEnumerable<Body> Alive => Bs.All.Where(b => b.Alive);
    public Recipe Top(Body b, string outcome) => Ms.Of(b).Recipes.Where(r => r.Outcome == outcome).OrderByDescending(r => r.Strength).FirstOrDefault();
    public float Wt(int group, int i) { var l = Alive.Where(b => Group[b.Id] == group).ToList(); return l.Count == 0 ? 0 : l.Average(b => b.Drive[i] / b.Drive.Sum()); }
    static float D(Body a, Body b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    public const float ProFrac = 0.2f;   // 搭架的干粮：可消化里蛋白占 0.2（同 Give 的配比）
    public Thing Give(Body b, float dig)
    {
        var old = _made.FirstOrDefault(x => x.Holder == b.Id && x.At == Where.Body && x.Mass > 1e-4f);   // 收的都装进一个袋（一件东西）
        // 熟的干粮：糖 0.8 + 蛋白 0.2（干物比；狩猎采集饮食蛋白约 20 %），含水 10 %（晒干的不烂；生淀粉只化一半、喂奶的母亲胃装不下，故熟的）
        var t = W.Matter.Make((int)b.X, (int)b.Y, (Comp.Sugar, 0.8f), (Comp.Protein, 0.2f), (Comp.Water, 0.1f)); t.At = Where.Body; t.Holder = b.Id; t.Cook = 1;
        float k = dig / t.Digestible; for (int c = 0; c < t.C.Length; c++) t.C[c] *= k;   // 补成恰好 dig kg 可消化
        if (old == null) { _made.Add(t); return t; }
        for (int c = 0; c < t.C.Length; c++) old.C[c] += t.C[c];
        W.Matter.Remove(t); return old;
    }

    // 搭架代感知：他的位置、年纪、身量、爹娘、手里的东西
    void Show(Mind m, Body o)
    {
        long t = W.Tick; float x = WTH.M(o.X), y = WTH.M(o.Y);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "X,Y", Value = (x, y), Tick = t, X = x, Y = y, Clarity = 20 }, t);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "Age", Value = (int)o.Age, Tick = t, X = x, Y = y, Clarity = 20 }, t);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "Mass", Value = o.Mass, Tick = t, X = x, Y = y, Clarity = 20 }, t);
        if (o.MotherId != 0) m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "MotherId", Value = o.MotherId, Tick = t, Clarity = 20 }, t);
        if (o.FatherId != 0) m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "FatherId", Value = o.FatherId, Tick = t, Clarity = 20 }, t);
        foreach (var th in _made) if (th.Holder == o.Id && th.Mass > 0) WTH.Saw(m, th, x, y);
    }

    List<Thing> Stock(int id) => _made.Where(t => t.Holder == id && t.Mass > 1e-4f && t.At == Where.Body).ToList();

    public void Step()
    {
        var all = Alive.ToList(); Did.Clear(); long tick = W.Tick;
        var things = new Dictionary<int, Thing>(); var held = new Dictionary<int, List<Thing>>(); Wills.IndexInto(W.Matter, things, held);   // 一月一张东西表（同 Wills.Run）
        // ① 成年人挑方案（真打分）；② 搭架代自然给结果
        foreach (var b in all)
        {
            if (b.Age < 14) continue;
            var w = Ws.Of(b); w.World = W; w.All = Bs; w.Things = things; w.HeldBy = held; w.Given = true;
            var p = w.Choose(0, tick, out _);
            if (p?.Recipe == null) continue;
            w.Chosen(p);
            float y = Yield(p.Recipe.Act, Group[b.Id], Month); bool ok = y > 0, food = w.FoodOutcome(p.Recipe.Outcome);
            float kg = food ? y : 0;                                       // 非吃的做法：成了只是成了（练手）
            if (ok && food) Give(b, kg);
            w.Result(ok, kg, tick, ProFrac * kg);
            Did[b.Id] = (p.Recipe, ok, kg);
        }
        // ③ 看：近处的人做了什么、成没成（成与不成都记）
        foreach (var a in all)
        {
            var m = Ms.Of(a);
            foreach (var kv in Did)
            {
                var o = Bs.Get(kv.Key); if (o == a || D(a, o) > See) continue;
                Show(m, o);
                var (r, ok, kg) = kv.Value; var present = r.Conds.Keys.Where(c => !c.StartsWith("持:")).ToList();
                if (ok) m.Watch(r.Act, r.Outcome, present, tick, o.Id, 1, kg, ProFrac * kg);
                else m.SawFail(r.Act, present, tick, o.Id, 1);
            }
        }
        // ④ 吃：自己吃自己身上的；搭架代行哺育：两岁内母亲喂奶，未成年吃爹娘身上的
        foreach (var b in all.Where(x => x.Age < 14))
        {
            var mom = Bs.Get(b.MotherId); var dad = Bs.Get(b.FatherId);
            float need = BodyRules.Need(b);
            if (b.Age < 2) { if (mom != null && mom.Alive) BodyRules.Nurse(mom, b, need, tick); continue; }
            foreach (var par in new[] { mom, dad }) if (par != null && par.Alive && need - b.Eaten > 0) { float x = par.X, y = par.Y; par.X = b.X; par.Y = b.Y; Eat(par, b, need); par.X = x; par.Y = y; }
        }
        foreach (var b in all.Where(x => x.Age >= 14)) Eat(b, b, BodyRules.Need(b));   // 喂奶的母亲 Eaten 已扣，自然多吃
        // ⑤ 身体一月；⑥ 搭架代配对
        foreach (var b in all)
        {
            Ms.Of(b).Month(W.Tick);                                       // 记忆一月（淡忘）
            var c = BodyRules.Month(b, W, Bs, U);
            if (c != null) { Group[c.Id] = Group[b.Id]; c.Life = 60 + 15 * (float)U(); }
        }
        foreach (var f in all.Where(x => x.Alive && BodyRules.Fertile(x, W.Tick)))
        {
            var men = all.Where(x => x.Alive && !x.Female && x.Age >= BodyRules.FertileFrom && Group[x.Id] == Group[f.Id] && D(x, f) <= See).ToList();
            if (men.Count > 0) { var m = men[R.Next(men.Count)]; float mx = m.X, my = m.Y; m.X = f.X; m.Y = f.Y; BodyRules.Conceive(f, m, W.Tick, U); m.X = mx; m.Y = my; }
        }
        _made.RemoveAll(t => t.Mass <= 1e-4f || t.At != Where.Body);
        W.Tick++; Month++;
    }
    // from 身上的吃的进 to 的嘴，直到 to 本月吃够 need（可消化 kg）
    void Eat(Body from, Body to, float need)
    {
        foreach (var th in Stock(from.Id))
        {
            float lack = need - (to.Eaten + to.EatenPro); if (lack <= 1e-4f) break;
            float wet = lack / Math.Max(1e-3f, th.Digestible / th.Mass);
            if (from == to) BodyRules.Eat(to, th, wet, W); else BodyRules.Feed(from, to, th, wet, W);
        }
    }
    public void Years(int y) { for (int k = 0; k < 12 * y; k++) Step(); }
    public void Dispose() { foreach (var t in _made) W.Matter.Remove(t); W.Tick = _t0; }
}
