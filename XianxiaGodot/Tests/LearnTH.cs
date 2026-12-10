// 3c 多代搭架：一月一步。选择是真的（Will.Choose：真打分、真权重、真记忆）。
//   以下由搭架代行，只在测试里、不是规则：自然产出（Yield 查表；一月只够做一条做法，Sun = 代晒）、放着会烂（Temp 下按 Matter.RotFrac）、
//   感知（Show：把感知本会给的事实直接记进心里；哭声传给近处的人）、动作的物理（喂、同房时把两人挪到一处）。
//   喂谁、哭不哭、跟谁配都是各自 Choose 选的。不跑走路与逐秒物理（3a/3b 已测；多代跑不动）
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
    public readonly Random R; public const float See = 2;                  // 看得见、听得见的距离（格）
    public Func<string, int, int, float> Yield = (act, group, month) => 0;   // 搭架代自然：动作、群、第几月 → 成了得多少可消化 kg（0 = 没成）
    public readonly Dictionary<int, int> Group = new Dictionary<int, int>();
    public readonly Dictionary<int, (Recipe r, bool ok, float kg)> Did = new Dictionary<int, (Recipe, bool, float)>();   // 本月每人做的头一条做法
    public readonly List<(int id, Recipe r)> Done = new List<(int, Recipe)>();                                          // 本月做的全部做法
    public readonly List<(int from, int to, float kg, bool milk)> Fed = new List<(int, int, float, bool)>();           // 本月喂的
    public readonly HashSet<int> Cried = new HashSet<int>();                                                            // 本月哭的
    readonly Dictionary<int, int> _cries = new Dictionary<int, int>(), _asked = new Dictionary<int, int>();
    public int CryCount(int id) => _cries.TryGetValue(id, out var n) ? n : 0;
    public int Asked(int id) => _asked.TryGetValue(id, out var n) ? n : 0;   // 提过几回同房
    public int Births; public long PersonMonths;   // 生了几个；累计人·月（性能按此折）
    public bool NoBirth, Merge = true;                                      // 不让怀上；收成并进一袋
    public float Wet = 0.1f, Temp = 20; public string Sun;                  // 收成含水；放处温度；代晒的动作（晒到含水 0.1）
    readonly long _t0; readonly List<Thing> _made = new List<Thing>(); public int Month;
    Dictionary<int, List<Thing>> _held;
    public Pop(int seed) { R = new Random(seed); Ws = new Wills(Ms, seed); _t0 = W.Tick; }
    double U() => R.NextDouble();
    public Body Add(int group, float x, float y, float age, bool female, params (string act, string outcome, float s)[] lore)
    {
        var b = BodyRules.Born(Bs, x, y, age, W.Tick, U); b.Female = female; b.Life = 60 + 15 * (float)U(); Group[b.Id] = group;
        var m = Ms.Of(b);
        foreach (var (a, o, s) in lore) m.Inherit(new Recipe { Act = a, Outcome = o, Strength = s, Got = 10, GotPro = ProFrac * 10, Via = new[] { Ancestors.Elder } }, W.Tick);
        return b;
    }
    // 开局就有的孩子（在娘身边）；两岁内的娘正哺乳
    public Body Kid(Body mo, Body da, float age)
    {
        var c = BodyRules.Born(Bs, mo.X, mo.Y, age, W.Tick, U); c.MotherId = mo.Id; c.FatherId = da?.Id ?? 0; c.Life = 60 + 15 * (float)U(); Group[c.Id] = Group[mo.Id];
        if (age < 2) mo.LactUntil = W.Tick + 1;
        return c;
    }
    public IEnumerable<Body> Alive => Bs.All.Where(b => b.Alive);
    public Recipe Top(Body b, string outcome) => Ms.Of(b).Recipes.Where(r => r.Outcome == outcome).OrderByDescending(r => r.Strength).FirstOrDefault();
    public float Wt(int group, int i) { var l = Alive.Where(b => Group[b.Id] == group).ToList(); return l.Count == 0 ? 0 : l.Average(b => b.Drive[i] / b.Drive.Sum()); }
    static float D(Body a, Body b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    public const float ProFrac = 0.2f;   // 搭架的干粮：可消化里蛋白占 0.2（同 Give 的配比）
    public Thing Give(Body b, float dig) => Give(b, dig, Wet);
    public Thing Give(Body b, float dig, float wet)
    {
        var old = Merge ? _made.FirstOrDefault(x => x.Holder == b.Id && x.At == Where.Body && x.Mass > 1e-4f && Math.Abs(x.Moisture - wet) < 0.02f) : null;   // 收的都装进一个袋（一件东西）
        // 熟的干粮：糖 0.8 + 蛋白 0.2（干物比；狩猎采集饮食蛋白约 20 %），含水 wet（晒干的不烂；生淀粉只化一半、喂奶的母亲胃装不下，故熟的）
        var t = W.Matter.Make((int)b.X, (int)b.Y, (Comp.Sugar, 0.8f), (Comp.Protein, 0.2f), (Comp.Water, wet / (1 - wet))); t.At = Where.Body; t.Holder = b.Id; t.Cook = 1;
        float k = dig / t.Digestible; for (int c = 0; c < t.C.Length; c++) t.C[c] *= k;   // 补成恰好 dig kg 可消化
        if (old == null)
        {
            _made.Add(t);
            if (_held != null) { if (!_held.TryGetValue(b.Id, out var l)) _held[b.Id] = l = new List<Thing>(); l.Add(t); }
            return t;
        }
        for (int c = 0; c < t.C.Length; c++) old.C[c] += t.C[c];
        W.Matter.Remove(t); return old;
    }

    // 搭架代感知：他的位置、年纪、身量、性别、爹娘、（held）手里的东西
    void Show(Mind m, Body o, bool held = true)
    {
        long t = W.Tick; float x = WTH.M(o.X), y = WTH.M(o.Y);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "X,Y", Value = (x, y), Tick = t, X = x, Y = y, Clarity = 20 }, t);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "Age", Value = o.Age, Tick = t, X = x, Y = y, Clarity = 20 }, t);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "Mass", Value = o.Mass, Tick = t, X = x, Y = y, Clarity = 20 }, t);
        m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "Female", Value = o.Female, Tick = t, X = x, Y = y, Clarity = 20 }, t);
        if (o.MotherId != 0) m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "MotherId", Value = o.MotherId, Tick = t, Clarity = 20 }, t);
        if (o.FatherId != 0) m.Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = o.Id, Prop = "FatherId", Value = o.FatherId, Tick = t, Clarity = 20 }, t);
        if (held) foreach (var th in Stock(o.Id)) WTH.Saw(m, th, x, y);
    }
    // 近处的人（按格分桶）
    Dictionary<(int, int), List<Body>> _grid;
    IEnumerable<Body> Around(Body a)
    {
        int gx = (int)MathF.Floor(a.X / See), gy = (int)MathF.Floor(a.Y / See);
        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                if (_grid.TryGetValue((gx + dx, gy + dy), out var l)) foreach (var o in l) if (o.Alive && D(a, o) <= See) yield return o;
    }

    List<Thing> Stock(int id) => _held != null && _held.TryGetValue(id, out var l) ? l.Where(t => t.Holder == id && t.Mass > 1e-4f && t.At == Where.Body).ToList() : new List<Thing>();

    public void Step()
    {
        var all = Alive.OrderBy(b => b.Age).ToList(); PersonMonths += all.Count; Did.Clear(); Done.Clear(); Fed.Clear(); Cried.Clear(); long tick = W.Tick;
        var things = new Dictionary<int, Thing>(); var held = new Dictionary<int, List<Thing>>(); Wills.IndexInto(W.Matter, things, held); _held = held;   // 一月一张东西表（同 Wills.Run）
        _grid = new Dictionary<(int, int), List<Body>>();
        foreach (var b in all) { var k = ((int)MathF.Floor(b.X / See), (int)MathF.Floor(b.Y / See)); if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new List<Body>(); l.Add(b); }
        // ⓪ 看见近处的人（连自己）；各人只改自己的心，并行
        Par.For(0, all.Count, i => { var m = Ms.Of(all[i]); foreach (var o in Around(all[i])) Show(m, o); });
        // ① 各自挑：一轮里人人同时想（并行，只读），再依次做；快事（喂、哭、提议、应允）做完下一轮再挑，最多四轮（算力）；
        //    一月只够做一条做法（代晒另算）
        foreach (var b in all) { var w = Ws.Of(b); w.World = W; w.All = Bs; w.Things = things; w.HeldBy = held; w.Given = true; }
        var active = all; var worked = new HashSet<int>(); var doneBy = new Dictionary<int, HashSet<Recipe>>();
        for (int k = 0; k < 4 && active.Count > 0; k++)
        {
            var picks = new Plan[active.Count]; var act = active;
            Par.For(0, act.Count, i =>
            {
                var b = act[i]; if (!b.Alive) return; bool wk = worked.Contains(b.Id); doneBy.TryGetValue(b.Id, out var dn);
                picks[i] = Ws.Of(b).Choose(0, tick, out _, x => x.Recipe != null && (wk && x.Recipe.Act != Sun || dn != null && dn.Contains(x.Recipe)));
            });
            var next = new List<Body>();
            for (int i = 0; i < act.Count; i++)
            {
                var b = act[i]; var p = picks[i]; if (p == null || !b.Alive) continue; var w = Ws.Of(b);
                if (p.Recipe != null) { Work(b, w, p, tick); worked.Add(b.Id); if (!doneBy.TryGetValue(b.Id, out var dn)) doneBy[b.Id] = dn = new HashSet<Recipe>(); dn.Add(p.Recipe); next.Add(b); continue; }
                w.Chose(p, 0); if (Quick(b, w, p, tick)) next.Add(b);
            }
            active = next;
        }
        foreach (var b in all) Ws.Of(b).Heard.Clear();
        // ② 看：近处的人做了什么、成没成（成与不成都记）；各人只改自己的心，并行
        var did = new Dictionary<int, List<Recipe>>();
        foreach (var (id, r) in Done) { if (!did.TryGetValue(id, out var l)) did[id] = l = new List<Recipe>(); l.Add(r); }
        Par.For(0, all.Count, i =>
        {
            var a = all[i]; var m = Ms.Of(a);
            foreach (var o in Around(a))
            {
                if (o == a || !did.TryGetValue(o.Id, out var rs)) continue;
                Show(m, o);
                foreach (var r in rs)
                {
                    var (ok, kg, wet, reuse) = _res[(o.Id, r)]; var present = r.Conds.Keys.Where(c => !c.StartsWith("持:")).ToList();
                    if (ok) m.Watch(r.Act, r.Outcome, present, tick, o.Id, 1, kg, ProFrac * kg, wet, reuse);   // 看得见到手的干湿、是不是手上那件变的
                    else m.SawFail(r.Act, present, tick, o.Id, 1);
                }
            }
        });
        _res.Clear();
        // ③ 吃：两岁起自己吃自己身上的（喂奶的母亲 Eaten 已扣，自然多吃）
        foreach (var b in all.Where(x => x.Alive && BodyRules.CanEatSolid(x))) Eat(b, b, BodyRules.Need(b) + BodyRules.GrowWant(b));
        // ③b 喝：搭架代泉边（统一身体：多代搭架也记水——喂奶的母亲出奶带水、长身体要水），缺多少喝多少，水从海里来
        foreach (var b in all.Where(x => x.Alive && x.WaterLack > 0)) { if (W.Water != null) W.Water.Sea -= b.WaterLack / 1000; b.Drank += b.WaterLack; b.WaterLack = 0; }
        // ④ 身体一月；放着的烂
        Par.For(0, all.Count, i => Ms.Of(all[i]).Month(W.Tick));       // 记忆一月（淡忘）
        foreach (var b in all)
        {
            var c = BodyRules.Month(b, W, Bs, U);
            if (c != null) { Group[c.Id] = Group[b.Id]; c.Life = 60 + 15 * (float)U(); Births++; }
        }
        Rot();
        _made.RemoveAll(t => t.Mass <= 1e-4f || t.At != Where.Body);
        W.Tick++; Month++;
    }
    readonly Dictionary<(int, Recipe), (bool ok, float kg, float wet, bool reuse)> _res = new Dictionary<(int, Recipe), (bool, float, float, bool)>();
    // 做法：搭架代自然给结果（Sun：把身上同样的湿东西晒到含水 0.1）
    void Work(Body b, Will w, Plan p, long tick)
    {
        w.Chosen(p);
        bool food = w.FoodOutcome(p.Recipe.Outcome); float kg; Thing got = null;
        if (p.Recipe.Act == Sun)
        {
            kg = 0;
            foreach (var t in Stock(b.Id)) if (t.Moisture > 0.15f) { t.C[0] = 0.1f / 0.9f * t.Dry; kg += t.Digestible; got = t; }
        }
        else { kg = Yield(p.Recipe.Act, Group[b.Id], Month); if (kg > 0 && food) got = Give(b, kg); }
        bool ok = kg > 0; if (!food) kg = 0;                               // 非吃的做法：成了只是成了（练手）
        w.Result(ok, kg, tick, ProFrac * kg, got, Temp);
        if (!Did.ContainsKey(b.Id)) Did[b.Id] = (p.Recipe, ok, kg);
        Done.Add((b.Id, p.Recipe)); _res[(b.Id, p.Recipe)] = (ok, kg, got?.Moisture ?? -1, p.Recipe.Act == Sun);
    }
    // 快事：喂、哭、说（提议同房）、同房。返回做了没有
    bool Quick(Body b, Will w, Plan p, long tick)
    {
        bool any = false;
        foreach (var a in p.Acts)
            switch (a.Verb)
            {
                case Xianxia.Act.Verb.Feed:
                    {
                        var to = a.Other; if (to == null || !to.Alive) break;
                        float x = b.X, y = b.Y; b.X = to.X; b.Y = to.Y; float kg;
                        if (a.Target == null) kg = BodyRules.Nurse(b, to, (float)(a.Sec / Xianxia.Act.Verbs.SuckSecPerKg), tick);
                        else { float d0 = to.Eaten + to.EatenPro; BodyRules.Feed(b, to, a.Target, (float)(a.Sec / Xianxia.Act.Verbs.BiteSec(a.Target, 1)), W); kg = to.Eaten + to.EatenPro - d0; }
                        b.X = x; b.Y = y;
                        if (kg > 0) { Fed.Add((b.Id, to.Id, kg, a.Target == null)); any = true; }
                        break;
                    }
                case Xianxia.Act.Verb.Speak:
                    if (a.Said == null)
                    {
                        Cried.Add(b.Id); _cries[b.Id] = CryCount(b.Id) + 1; any = true;
                        foreach (var o in Around(b)) Ms.Of(o).Note(new Fact { Of = Xianxia.Sense.Subject.Body, Id = b.Id, Prop = "Cry", Value = true, Tick = tick, X = WTH.M(b.X), Y = WTH.M(b.Y), Clarity = 20 }, tick);
                    }
                    else if (a.Said is Offer o && o.Want == Speech.Mate && Bs.Get(o.To) is Body to && to.Alive)
                    { Ws.Of(to).Heard.Add((b.Id, o)); _asked[b.Id] = Asked(b.Id) + 1; any = true; }
                    break;
                case Xianxia.Act.Verb.Mate:
                    {
                        var to = a.Other; if (to == null || !to.Alive) break;
                        any = true; w.Heard.RemoveAll(h => h.who == to.Id); if (NoBirth) break;
                        float x = b.X, y = b.Y; b.X = to.X; b.Y = to.Y; BodyRules.Conceive(b, to, tick, U); b.X = x; b.Y = y;
                        break;
                    }
            }
        return any;
    }
    // 放着的烂：同 Matter 月步的腐坏式，腐殖留在东西里
    void Rot()
    {
        foreach (var t in _made)
        {
            if (t.Mass <= 1e-4f) continue;
            foreach (int c in Comps.Organic) { float d = t.C[c] * Matter.RotFrac(t, c, Temp, 30); t.C[c] -= d; t.C[(int)Comp.Humus] += d; }
        }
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
