// 阶段 2b 认知：无头测试（谁说什么、做什么由测试直接定；意志在阶段 3）
using System;
using System.Collections.Generic;
using System.Linq;
using Stopwatch = System.Diagnostics.Stopwatch;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Sense;
using Xianxia.Cognition;

public static class MindTests
{
    static WorldField _w;
    static WorldField W
    {
        get
        {
            if (_w != null) return _w;
            _w = WorldField.Fresh(6); BodyRules.Bind(Bs, _w);
            for (int y = 55; y <= 65; y++) for (int x = 60; x <= 140; x++) { _w.Terrain.SetHeight(x, y, 100); _w.Terrain.Soil[WorldField.Idx(x, y)] = 1; }
            _w.Hour = 12;
            return _w;
        }
    }
    static Bodies Bs = new Bodies();
    static Minds Ms = new Minds();
    public static void Reset() { _w = null; Bs = new Bodies(); Ms = new Minds(); }
    static Body At(float mx, float my, float age = 25) => BTH.Person(Bs, mx / 10, my / 10, age, BTH.None(), 0);
    static void Take(Body me, IEnumerable<string> around = null)
        => Ms.Of(me).Take(Perception.Of(new Scene(W, Bs.All), me), BodyRules.Mx(me), BodyRules.My(me), (int)me.Age, W.Tick, around);
    static Thing Stick(Body holder, float kg = 10)
    {
        var t = new Thing { At = Where.Body, Holder = holder.Id }; t.C[(int)Comp.Fiber] = kg; t.C[(int)Comp.Water] = 0.5f;
        return W.Matter.Add(t);
    }
    static void Gone(params Body[] bs) { foreach (var b in bs) b.Alive = false; }
    static readonly Key TreeK = new Key(Subject.Cell, 7001, "Biota:松");
    static List<Percept> Tree(long t) => new List<Percept> { new Percept { Tick = t, By = Channel.Light, Clarity = 20, Grade = Grade.Who, X = 700, Y = 600,
        What = new Change { Of = Subject.Cell, Id = 7001, Prop = "Biota:松", To = 800f } } };

    public static void Register()
    {
        T.Case("认知·记忆：被打的事记得久，看见树很快忘；反复看见的不忘", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 1000; w.Tick = t0;
            var a = At(800.5f, 600.5f); var v = At(804.5f, 600.5f); var r = At(820.5f, 600.5f);
            BodyRules.Emit(a, w, new Signal { Sound = 50, Show = 1, What = new Change { Of = Subject.Body, Id = v.Id, Prop = "XueHurt", From = 0f, To = 3f } });
            Take(v);
            var mv = Ms.Of(v); var mr = Ms.Of(r); var hit = new Key(Subject.Body, v.Id, "XueHurt");
            T.True(mv.Knows(hit, t0), "记下被打");
            mv.Take(Tree(t0), 804.5f, 600.5f, 25, t0); mr.Take(Tree(t0), 820.5f, 600.5f, 25, t0);
            T.True(mv.Get(hit).Strength > 10 * mv.Get(TreeK).Strength, $"被打远比看见树要紧：{mv.Get(hit).Strength:F2} vs {mv.Get(TreeK).Strength:F2}");
            for (long k = 1; k <= 12; k++) { long t = t0 + k; mr.Take(Tree(t), 820.5f, 600.5f, 25, t); mv.Month(t); mr.Month(t); }
            T.True(mv.Knows(hit, t0 + 12), "一年后还记得被打");
            T.True(mv.Get(TreeK) == null, "一年后忘了只看过一眼的树");
            T.True(mr.Knows(TreeK, t0 + 12), "天天看见的树不忘");
            T.True(mv.Of(a.Id) != null && mv.Of(a.Id).Did[(int)Effect.Harm].Sum() > 0.5f, "记下他让我身体变坏（印象）");
            Gone(a, v, r); w.Signals.Clear();
        });

        T.Case("认知·听说：听来的事实带来源和手数；手越多信越少", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 2000; w.Tick = t0;
            var a = At(700.5f, 620.5f); var b = At(704.5f, 620.5f); var c = At(900.5f, 620.5f);
            var k = new Key(Subject.Cell, 7002, "Biota:谷");
            Ms.Of(a).Note(new Fact { Of = Subject.Cell, Id = 7002, Prop = "Biota:谷", Value = 500f, Tick = t0, X = 1000, Y = 600 }, t0);
            BodyRules.Speak(a, w, Ms.Of(a).Tell(k, t0), 60);
            Take(b); Take(c);
            var fb = Ms.Of(b).Get(k);
            T.True(fb != null && fb.Hand == 1 && fb.Via[0] == a.Id && Mind.Same(500f, fb.Value), "b 听见：来源 a、一手");
            T.True(Ms.Of(c).Get(k) == null, "远处的 c 没听清");
            w.Signals.Clear(); b.X = 89.6f;   // b 走到 c 旁
            BodyRules.Speak(b, w, Ms.Of(b).Tell(k, t0), 60);
            Take(c);
            var fc = Ms.Of(c).Get(k);
            T.True(fc != null && fc.Hand == 2 && fc.Via[0] == b.Id && fc.Via[1] == a.Id, $"c 听 b 转述：两手，链 b←a（{fc?.Hand}）");
            float bb = Ms.Of(b).Belief(fb), bc = Ms.Of(c).Belief(fc);
            T.True(bc < bb && bb < 1, $"手越多信越少：{bb:F2} > {bc:F2}");
            T.True(Ms.Of(c).Get(k).Strength < Ms.Of(b).Get(k).Strength, "信得少，记得也浅");
            Gone(a, b, c); w.Signals.Clear();
        });

        T.Case("认知·对证：说假话的人被对证几次后不再被信；说真话的可信度上升", () =>
        {
            var w = W; long t0 = 3000;
            var liar = At(720.5f, 640.5f); var honest = At(722.5f, 640.5f); var e = At(724.5f, 640.5f); var k = At(726.5f, 640.5f);
            var me = Ms.Of(e); float prior = me.Trust(liar.Id);
            for (int i = 0; i < 3; i++)
            {
                w.Signals.Clear(); w.Tick = t0 + i;
                var t = Stick(k);   // k 手里拿着一根木头（看得见）
                BodyRules.Speak(liar, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = liar.Id, Tick = w.Tick }, 60);
                BodyRules.Speak(honest, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = k.Id, Tick = w.Tick }, 60);
                Take(e);
                T.True(me.Get(Subject.Thing, t.Id, "Holder") is Fact f && f.Hand == 0 && (int)f.Value == k.Id, "亲见的不被听来的盖过");
            }
            T.True(me.Record(liar.Id).bad == 3 && me.Record(honest.Id).ok == 3, $"对证计数：假 {me.Record(liar.Id)}、真 {me.Record(honest.Id)}");
            T.True(me.Trust(liar.Id) < 0.4f && me.Trust(liar.Id) < prior, $"说假话的不再被信：{me.Trust(liar.Id):F2}（先验 {prior:F2}）");
            T.True(me.Trust(honest.Id) > prior, $"说真话的可信度上升：{me.Trust(honest.Id):F2}");
            // 两人各说一件 e 看不见的事：信说真话的多
            w.Signals.Clear(); w.Tick = t0 + 5;
            BodyRules.Speak(liar, w, new Fact { Of = Subject.Cell, Id = 7003, Prop = "Water", Value = 1f, Tick = w.Tick }, 60);
            BodyRules.Speak(honest, w, new Fact { Of = Subject.Cell, Id = 7004, Prop = "Water", Value = 1f, Tick = w.Tick }, 60);
            Take(e);
            float bl = me.Belief(me.Get(Subject.Cell, 7003, "Water")), bh = me.Belief(me.Get(Subject.Cell, 7004, "Water"));
            T.True(bl < 0.5f && bh > 0.7f, $"新话：假话者 {bl:F2}，真话者 {bh:F2}");
            foreach (var th in w.Matter.All.Where(x => x.Holder == k.Id).ToList()) w.Matter.Remove(th);
            Gone(liar, honest, e, k); w.Signals.Clear();
        });

        T.Case("认知·印象：多次见某人把别人的东西拿到自己身上 → 预测他拿我东西的概率升高", () =>
        {
            var w = W; long t0 = 4000;
            var a = At(740.5f, 600.5f); var o = At(742.5f, 602.5f); var c = At(760.5f, 600.5f);
            var mo = Ms.Of(o);
            float p0 = mo.Predict(a.Id, Effect.In, true, false);
            for (int i = 0; i < 5; i++)
            {
                w.Signals.Clear(); w.Tick = t0 + i;
                var v = At(742.5f, 600.5f); var t = Stick(v);
                var d = At(762.5f, 600.5f);   // c 身边也有人，c 不拿
                w.Matter.Hand(t, Where.Body, a.Id, 741, 600);
                Take(o);
                w.Matter.Remove(t); Gone(v, d);
            }
            float pa = mo.Predict(a.Id, Effect.In, true, false), pc = mo.Predict(c.Id, Effect.In, true, false);
            T.True(pa > 0.3f && pa > 3 * p0, $"他拿我东西的概率升高：{p0:F2} → {pa:F2}");
            T.True(pc < 0.1f, $"只在别人身边、不拿的人：{pc:F2}");
            T.True(mo.Of(c.Id) != null && mo.Of(c.Id).Chances.Sum() >= 5, "c 的机会也记了");
            Gone(a, o, c); w.Signals.Clear();
        });

        T.Case("认知·做法：看人生火 → 记下做法（动作 + 持物 + 周围 → 结果）；转述到第三人仍在；对不上的条件被排除", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 5000; w.Tick = t0;
            var f = At(780.5f, 620.5f); var o = At(782.5f, 620.5f);
            var s1 = Stick(f, 2); var s2 = Stick(f, 2);
            var dry = new[] { "旁:干" };
            Take(o, dry);
            BodyRules.Emit(f, w, new Signal { Show = 0.5f, Sound = 20, What = new Change { Of = Subject.Body, Id = f.Id, Prop = "Push", To = Xianxia.Act.Push.Rub(32, 1).Sig } });
            var tinder = w.Matter.Make(781, 620, (Comp.Fiber, 1)); tinder.Burning = true;
            Take(o, dry);
            var mo = Ms.Of(o); var r = mo.RecipeOf("Push=" + Xianxia.Act.Push.Rub(32, 1).Sig, "Burning=True");
            T.True(r != null && r.Via.Length == 0 && r.Conds.ContainsKey("持:Fiber") && r.Conds.ContainsKey("旁:干"), $"记下做法：{(r == null ? "无" : string.Join(",", r.Conds.Keys))}");
            T.True(mo.Suggest(new[] { "持:Fiber", "旁:干" }, t0).Contains(r), "条件相似时想得起");
            T.True(!mo.Suggest(new[] { "持:Mineral" }, t0).Contains(r), "条件不像时想不起");
            Gone(f); w.Matter.Remove(tinder); w.Matter.Remove(s1); w.Matter.Remove(s2); w.Signals.Clear();
            // 转述：o → x → y
            var x = At(784.5f, 620.5f);
            BodyRules.Speak(o, w, mo.TellRecipe(r.Key, t0), 60); Take(x); w.Signals.Clear();
            var y = At(786.5f, 620.5f); o.Alive = false;
            BodyRules.Speak(x, w, Ms.Of(x).TellRecipe(r.Key, t0), 60); Take(y);
            var ry = Ms.Of(y).RecipeOf("Push=" + Xianxia.Act.Push.Rub(32, 1).Sig, "Burning=True");
            T.True(ry != null && ry.Via.Length == 2 && ry.Via[0] == x.Id && ry.Via[1] == o.Id && ry.Conds.ContainsKey("持:Fiber"), "第三人仍记得（两手）");
            // 照做三次都成、都不在干处：「旁:干」被排除
            for (int i = 0; i < 3; i++) mo.Tried(r, new[] { "持:Fiber", "旁:湿" }, true, t0);
            T.True(!r.Conds.ContainsKey("旁:干") && r.Conds.ContainsKey("持:Fiber"), "对不上的条件淡出，留下持物");
            // 祖先初始记忆
            var z = Ms.Of(At(788.5f, 620.5f)); Ancestors.Give(z, t0);
            T.True(z.RecipeOf("Push=" + Xianxia.Act.Push.Rub(32, 1).Sig, "Burning=True") != null && z.Recipes.Count() == Ancestors.Lore.Length, "开局给的祖先做法");
            Gone(x, y); w.Signals.Clear();
        });

        T.Case("认知·血亲：亲见生产 → 认得血亲；只听说的可被骗", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 6000; w.Tick = t0;
            var m = At(800.5f, 640.5f); m.Female = true; var o = At(803.5f, 640.5f); var liar = At(830.5f, 640.5f);
            m.PregnantAt = t0 - (int)Xianxia.Life.Species.Human.Gestation; m.PregFather = o.Id;
            var c = BodyRules.Gestate(m, Bs, w, () => 0.5);
            T.True(c != null, "生下");
            Take(o);
            var k = new Key(Subject.Body, c.Id, "MotherId");
            T.True(Ms.Of(o).Get(k) is Fact f && f.Hand == 0 && (int)f.Value == m.Id, "亲见生产：知道谁生的");
            w.Signals.Clear(); w.Tick = t0 + 12 * 10; c.Age = 10;
            // 十年后，liar 对孩子说「我是你母亲」；o 也在旁听见
            liar.X = 80.25f; o.X = 80.15f; c.X = 80.2f; c.Y = 64.05f; o.Y = 64.05f; liar.Y = 64.05f;
            BodyRules.Speak(liar, w, new Fact { Of = Subject.Body, Id = c.Id, Prop = "MotherId", Value = liar.Id, Tick = t0 }, 60);
            Take(c); Take(o);
            var mc = Ms.Of(c);
            T.True(mc.Kin(liar.Id) && !mc.Kin(m.Id), "只听说的孩子被冒认");
            T.True(Ms.Of(o).Get(k).Hand == 0 && (int)Ms.Of(o).Get(k).Value == m.Id, "亲见的不被骗");
            T.True(Ms.Of(o).Record(liar.Id).bad == 1, $"亲见者记下说话人错一次：{Ms.Of(o).Record(liar.Id)}");
            Gone(m, o, liar, c); w.Signals.Clear();
        });

        T.Case("认知·本体感：自己身体的状态与变化不经眼耳、睡着也知道；母亲认得自己生的孩子", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 6500; w.Tick = t0;
            // 母亲闭着眼（看不见）生下孩子：她不靠看见自己的信号，而是身体知道
            var m = At(820.5f, 660.5f); m.Female = true; m.EyeK = 0; var o = At(823.5f, 660.5f);
            m.PregnantAt = t0 - (int)Xianxia.Life.Species.Human.Gestation; m.PregFather = o.Id;
            var c = BodyRules.Gestate(m, Bs, w, () => 0.5);
            T.True(c != null && m.Alive, "生下");
            Take(m);
            var mm = Ms.Of(m); var k = new Key(Subject.Body, c.Id, "MotherId");
            T.True(mm.Get(k) is Fact f && f.Hand == 0 && (int)f.Value == m.Id, "母亲亲知：孩子是自己生的");
            T.True(mm.Kin(c.Id), "母亲认得孩子是血亲");
            w.Signals.Clear();
            // 重伤者：睡着、瞎眼，照样记得自己的伤，而且痛醒
            var p = At(840.5f, 660.5f); p.EyeK = 0; p.Asleep = true; p.XueHurt[0] = 5;
            Take(p);
            var mp = Ms.Of(p); var hk = new Key(Subject.Body, p.Id, "XueHurt");
            T.True(!p.Asleep, "痛醒");
            T.True(mp.Get(hk) is Fact h && Mind.Same(5f, h.Value) && h.Hand == 0, "知道自己伤多重");
            mp.Take(Tree(t0), 840.5f, 660.5f, 25, t0);
            T.True(mp.Get(hk).Strength > 10 * mp.Get(TreeK).Strength, $"伤远比树要紧：{mp.Get(hk).Strength:F2} vs {mp.Get(TreeK).Strength:F2}");
            // 再伤一次（睡着、瞎眼）：伤势变化被记成一次变化，记得更深
            float s0 = mp.Cur(mp.Get(hk), t0); p.Asleep = true; p.XueHurt[1] = 20;
            Take(p);
            T.True(mp.Get(hk).From != null && mp.Get(hk).Strength > s0 + 10, $"睡着又受重伤：记成变化，更深（{s0:F2} → {mp.Get(hk).Strength:F2}）");
            // 轻伤不足以痛醒，但身体照样知道；囊中之物自己知道
            var q = At(844.5f, 660.5f); q.Asleep = true; q.XueHurt[0] = 0.3f;
            var bag = Stick(q, 1); bag.Stowed = true;
            Take(q);
            T.True(q.Asleep, "轻伤没痛醒");
            T.True(Ms.Of(q).Get(new Key(Subject.Body, q.Id, "XueHurt")) is Fact hq && Mind.Same(0.3f, hq.Value), "睡着也知道轻伤");
            T.True(Ms.Of(q).Get(Subject.Thing, bag.Id, "Holder") is Fact hb && (int)hb.Value == q.Id, "知道囊中有这样东西");
            T.True(Ms.Of(o).Get(Subject.Thing, bag.Id, "Holder") == null, "旁人不知道别人囊中之物");
            // 睡着被别人碰到身体：知道，并惊醒
            var s = At(848.5f, 660.5f); s.Asleep = true; s.EarK = 1e-3f;
            BodyRules.Emit(o, w, new Signal { Sound = 1, What = new Change { Of = Subject.Body, Id = s.Id, Prop = "XueHurt", From = 0f, To = 2f } });
            Take(s);
            T.True(!s.Asleep && Ms.Of(s).Knows(new Key(Subject.Body, s.Id, "XueHurt"), t0), "被碰到：知道、惊醒");
            w.Matter.Remove(bag); Gone(m, o, c, p, q, s); w.Signals.Clear();
        });

        T.Case("认知·来源链：A 骗 B、B 如实转述给 C（带来源）、C 亲见不符 → 源头 A 担得多、转述者 B 担得少", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 6800; w.Tick = t0;
            var a = At(700.5f, 680.5f); var b = At(703.5f, 680.5f); var c = At(900.5f, 680.5f); var k = At(901.5f, 680.5f);
            var t = Stick(k, 2);
            BodyRules.Speak(a, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = a.Id, Tick = t0 }, 60);   // 假话
            Take(b); w.Signals.Clear();
            b.X = 89.8f; BodyRules.Speak(b, w, Ms.Of(b).Tell(new Key(Subject.Thing, t.Id, "Holder"), t0), 60);
            var mc = Ms.Of(c); float ta0 = mc.Trust(a.Id), tb0 = mc.Trust(b.Id);
            c.EyeK = 0; Take(c); c.EyeK = 1;   // 先只听见（闭着眼）
            var fc = mc.Get(Subject.Thing, t.Id, "Holder");
            T.True(fc != null && fc.Hand == 2 && fc.Via[0] == b.Id && fc.Via[1] == a.Id, "c 听到的带着来源链 b←a");
            Take(c);   // 同一时候亲眼看见东西在 k 手里（那两句话还在空气里，再听见也不算新消息）
            T.True(mc.Get(Subject.Thing, t.Id, "Holder") is Fact f && f.Hand == 0 && (int)f.Value == k.Id, "亲见盖过听来的");
            float da = ta0 - mc.Trust(a.Id), db = tb0 - mc.Trust(b.Id);
            T.True(da > 0 && db > 0 && da > db, $"源头 a 掉得多：a {da:F3}、b {db:F3}");
            T.True(mc.Record(a.Id).bad == 1 && mc.Record(b.Id).bad == Mind.RelayK, $"记账：a {mc.Record(a.Id)}、b {mc.Record(b.Id)}");
            // 撒谎者也可谎报来源：B 说「是 D 告诉我的」——链按我所知记账
            w.Signals.Clear(); var d = At(950.5f, 680.5f); var e = At(902.5f, 680.5f); var me = Ms.Of(e);
            BodyRules.Speak(b, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = b.Id, Tick = t0, Via = new[] { d.Id } }, 60);
            e.EyeK = 0; Take(e); e.EyeK = 1; Take(e);
            T.True(me.Record(d.Id).bad == 1 && me.Record(b.Id).bad == Mind.RelayK, $"被谎报的来源背了锅：d {me.Record(d.Id)}、b {me.Record(b.Id)}");
            w.Matter.Remove(t); Gone(a, b, c, k, d, e); w.Signals.Clear();
        });

        T.Case("认知·同一句话：再听见三遍也只是一句——不重记、对证只记一次账", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 6900; w.Tick = t0;
            var a = At(700.5f, 690.5f); var c = At(703.5f, 690.5f); var k = At(704.5f, 690.5f);
            var t = Stick(k, 2); var mc = Ms.Of(c);
            BodyRules.Speak(a, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = a.Id, Tick = t0 }, 60);   // 假话
            c.EyeK = 0; Take(c); var f1 = mc.Get(Subject.Thing, t.Id, "Holder"); float s1 = f1.Strength;
            Take(c); Take(c);   // 话还在空气里，又听见两遍
            var f3 = mc.Get(Subject.Thing, t.Id, "Holder");
            T.True(f3 != null && f3.Hand == 1 && Math.Abs(f3.Strength - s1) < 1e-4f, $"三遍仍是一句：强度 {s1:F3} → {f3?.Strength:F3}");
            c.EyeK = 1; Take(c); Take(c);   // 睁眼看见真相（话仍在）
            T.True(mc.Record(a.Id).bad == 1 && mc.Record(a.Id).ok == 0, $"对证只记一次账：{mc.Record(a.Id)}");
            w.Matter.Remove(t); Gone(a, c, k); w.Signals.Clear();
        });

        T.Case("认知·无标签：感知与认知里只有物理属性与变化，没有贼、好人、抢之类", () =>
        {
            string[] bad = { "thief", "rob", "steal", "theft", "good", "evil", "enemy", "friend", "liar", "cheat", "贼", "偷", "抢", "好人", "坏人", "骗", "恩", "仇" };
            bool Clean(string s) => s == null || !bad.Any(b => s.ToLowerInvariant().Contains(b));
            foreach (var ty in new[] { typeof(Percept), typeof(Change), typeof(Fact), typeof(Impression), typeof(Recipe), typeof(Mind), typeof(Effect) })
            {
                foreach (var m in ty.GetMembers()) T.True(Clean(m.Name), $"{ty.Name}.{m.Name}");
            }
            T.True(typeof(Percept).GetFields().All(f => f.FieldType != typeof(string)), "感知结果里没有字符串（标签）字段");
            // 自己造些记忆：两人对视、一人拿着木棍、开口说话，各自感知并记下（不靠前面的测试）
            var w = W; w.Signals.Clear();
            var p = At(800.5f, 600.5f); var q = At(803.5f, 600.5f); Stick(q);
            BodyRules.Speak(q, w, "喂", 80);
            Take(p); Take(q);
            int n = 0;
            foreach (var m in Ms.All)
            {
                foreach (var f in m.Facts) { n++; T.True(Clean(f.Prop) && Clean(f.Value as string) && Clean(f.From as string), $"事实 {f.Key}"); }
                foreach (var r in m.Recipes) T.True(Clean(r.Act) && Clean(r.Outcome) && r.Conds.Keys.All(Clean), $"做法 {r.Key}");
            }
            T.True(n > 0, "记下了事实");
            var props = Ms.All.SelectMany(m => m.Facts).Select(f => f.Prop).Distinct().ToList();
            Console.WriteLine($"      记忆里的属性：{string.Join(" ", props)}");
        });

        T.Case("认知·性能：1000 人 × 每人 2000 条，每月淡忘、全体一次感知并记下在上限内", () =>
        {
            const int N = 1000, F = 2000; long t0 = 7000;
            var ms = new Minds(); var bs = new Bodies();
            var rng = new Random(5);
            var land = new List<int>(); for (int i = 0; i < WorldField.GW * WorldField.GH; i++) if (W.Terrain.Height[i] > 0) land.Add(i);
            for (int i = 0; i < N; i++) { int c = land[rng.Next(land.Count)]; BTH.Person(bs, c % WorldField.GW + (float)rng.NextDouble(), c / WorldField.GW + (float)rng.NextDouble(), 25, BTH.None(), 0); }
            long mem0 = GC.GetTotalMemory(true);
            var sw = Stopwatch.StartNew();
            Par.For(0, N, i =>
            {
                var m = ms.Of(bs.All[i]); var r = new Random(i);
                for (int j = 0; j < F; j++)
                    m.Note(new Fact { Of = Subject.Cell, Id = j + 1, Prop = "Biota", Value = (float)r.Next(1000), Tick = t0, Clarity = 1 + 30 * (float)r.NextDouble() }, t0 - r.Next(12));
            });
            sw.Stop(); long fill = sw.ElapsedMilliseconds;
            long mem = GC.GetTotalMemory(true) - mem0;
            sw.Restart(); ms.Month(t0 + 1); sw.Stop(); long month = sw.ElapsedMilliseconds;
            int left = ms.All.Sum(m => m.Count);
            var w = W; w.Signals.Clear(); w.Tick = t0 + 1;
            foreach (var p in bs.All) BodyRules.Speak(p, w, null, 60);
            sw.Restart(); ms.Sense(new Scene(w, bs.All), bs.All); sw.Stop(); long sense = sw.ElapsedMilliseconds;
            w.Signals.Clear();
            Console.WriteLine($"      写入 {N}×{F}：{fill} ms；内存约 {mem / 1048576} MB；月淡忘：{month} ms（剩 {left} 条）；全体感知并记下：{sense} ms");
            T.True(month < 1000, $"月淡忘 < 1000 ms：{month}");
            T.True(sense < 5000, $"全体感知并记下 < 5000 ms：{sense}");
            T.True(mem < 1500L * 1048576, $"内存 < 1.5 GB：{mem / 1048576} MB");
        });
    }
}
