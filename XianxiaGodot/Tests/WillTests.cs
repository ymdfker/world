// 决策（阶段 3b）：倒推 + 预测 + 打分；只有趋利避害一条，不写行为规则
using System;
using System.Linq;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Sense;
using Xianxia.Volition;
using Xianxia.Act;
using static WTH;

public static class WillTests
{
    public static void Register()
    {
        T.Case("决策·死亡风险：饿、伤、老都抬风险；储备够预测期则饿项为 0", () =>
        {
            var bs = new Bodies(); var a = Man(bs, 30, 30, 25, 18); var v = Vital.Of(a);
            T.Near(0, Vital.Starve(v, 1), 1e-6, "储备够一月");
            var hungry = v; hungry.R = 2; T.True(Vital.Risk(hungry, 1) > Vital.Risk(v, 1) + 0.1f, "饿");
            var hurt = v; hurt.H = 1; T.True(Vital.Risk(hurt, 1) > Vital.Risk(v, 1), "伤");
            var old = v; old.A = 80; T.True(Vital.Risk(old, 1) > Vital.Risk(v, 1), "老");
        });
        T.Case("决策·2 不缺就歇，不乱跑", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var a = Man(bs, 30.5f, 30.5f, 25, 30); Dress(a);   // 冬天（约 −2 °C）：穿上冬衣才谈得上「不缺」
            var g = Ground(w, 330, 330, Comp.Sugar, 2); Saw(ms.Of(a), g, M(33), M(33));
            var c = new Clock(w, bs); ws.Run(c, 2 * Clock.Shichen, Clock.Shichen, true);
            T.Near(30.5, a.X, 1e-3, "没走"); T.True(g.Holder == 0, "没去拿");
            T.True(a.Queue.Count == 0 || a.Queue.Head.Verb == Verb.Wait || a.Queue.Head.Verb == Verb.Sleep, "歇着");
            w.Matter.Remove(g);
        });
        T.Case("决策·1 饿了走去记得有吃的地方；同等条件下亲见的优先于听说的", () =>
        {
            var w = BTH.W; var seenN = 0;
            for (int s = 0; s < 40; s++)
            {
                var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
                var a = Man(bs, 30.5f, 30.5f, 25, 1); var teller = Man(bs, 60, 60); var m = ms.Of(a);
                var east = Ground(w, 335, 305, Comp.Sugar, 2); var west = Ground(w, 275, 305, Comp.Sugar, 2);   // 同远
                bool eastSeen = s % 2 == 0;
                Saw(m, east, M(33.5f), M(30.5f), eastSeen ? new int[0] : new[] { teller.Id });
                Saw(m, west, M(27.5f), M(30.5f), eastSeen ? new[] { teller.Id } : new int[0]);
                var c = new Clock(w, bs); ws.Run(c, 600, 600, true);
                var walk = a.Queue.Count > 0 ? a.Queue.Head : null;
                T.True(walk != null || a.X != 30.5f, $"饿了动身（种子 {s}）");
                float tx = walk != null && walk.Verb == Verb.Walk ? walk.X : a.X;
                if ((tx > 30.5f) == eastSeen) seenN++;
                a.Queue = new Queue(); w.Matter.Remove(east); w.Matter.Remove(west);
            }
            Console.WriteLine($"      亲见的多选：{seenN}/40"); T.True(seenN >= 32, $"亲见的多选：{seenN}/40");
        });
        T.Case("决策·3 对方壮且有旁人不抢；对方弱、无人看见，抢的概率高", () =>
        {
            var w = BTH.W; int robStrong = 0, robWeak = 0, N = 60;
            for (int s = 0; s < N; s++)
                foreach (bool strong in new[] { true, false })
                {
                    var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
                    var a = Man(bs, 30.5f, 30.5f, 25, 0.5f);
                    var h = strong ? Man(bs, 31, 30.5f, 28) : Man(bs, 31, 30.5f, 70);
                    if (!strong) { h.Mass = 45; h.XueHurt[0] = BodyRules.HurtK; }
                    var m = ms.Of(a); SeeBody(m, h); m.Note(new Fact { Of = Subject.Body, Id = h.Id, Prop = "Age", Value = (int)h.Age, Tick = Tk, Clarity = 20 }, Tk);
                    var f = Food(w, h, Comp.Sugar, 3); Saw(m, f, M(31), M(30.5f));
                    if (strong) for (int k = 0; k < 3; k++) { var by = Man(bs, 30.8f, 30.9f + 0.1f * k); SeeBody(m, by); }
                    var wl = ws.Of(a); wl.World = w; wl.All = bs; wl.Decide(0, Tk);
                    bool rob = a.Queue.Count > 0 && a.Queue.Items.Any(x => x.Verb == Verb.Force && x.Push.Mode == Mode.Pull);
                    if (rob) { if (strong) robStrong++; else robWeak++; }
                    w.Matter.Remove(f);
                }
            Console.WriteLine($"      抢弱者 {robWeak}/{N}，抢壮者有旁人 {robStrong}/{N}");
            T.True(robWeak > 2 * robStrong + 5, $"抢弱者 {robWeak}/{N}，抢壮者有旁人 {robStrong}/{N}");
            T.True(robStrong <= N / 5, "壮且有旁人：少抢");
        });
        T.Case("决策·8 对生人起初猜错，交往后预测变准", () =>
        {
            var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var a = Man(bs, 30, 30); var s = Man(bs, 31, 30, 25); var m = ms.Of(a); SeeBody(m, s);
            var wl = ws.Of(a); wl.All = bs;
            int sit = Impression.SitOf(false, false);
            float guess0 = Others.Expect(wl, s.Id, Effect.Harm, false, false, Tk);   // 生人：替他算（我不碰他，他没理由伤我）
            float truth = 0.8f;                                                      // 实际他八成会伤人
            float err0 = Math.Abs(guess0 - truth);
            for (int i = 0; i < 20; i++) { m.Chance(s.Id, sit, 1); if (i % 5 != 0) m.Saw(s.Id, Effect.Harm, sit, 1); }
            float guess1 = Others.Expect(wl, s.Id, Effect.Harm, false, false, Tk);
            Console.WriteLine($"      起初 {guess0:F3}，交往后 {guess1:F3}");
            T.True(err0 > 0.4f, $"起初猜错：{guess0}");
            T.True(Math.Abs(guess1 - truth) < 0.15f, $"交往后变准：{guess1}");
        });
        T.Case("决策·4 被拉东西：打得过攥紧，打不过松手", () =>
        {
            var w = BTH.W;
            foreach (bool iStrong in new[] { true, false })
            {
                var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
                var me = Man(bs, 30.5f, 30.5f, iStrong ? 25 : 70); var pu = Man(bs, 30.6f, 30.5f, iStrong ? 70 : 25); Dress(me); Dress(pu);   // 冬天：都穿着冬衣（光身子冻着时先顾体温）
                if (!iStrong) me.XueHurt[0] = 2 * BodyRules.HurtK; else pu.XueHurt[0] = 2 * BodyRules.HurtK;
                var f = Food(w, me, Comp.Sugar, 2);
                var m = ms.Of(me); SeeBody(m, pu); m.Note(new Fact { Of = Subject.Body, Id = pu.Id, Prop = "Age", Value = (int)pu.Age, Tick = Tk, Clarity = 20 }, Tk);
                pu.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Pull(Stamina.Fmax(pu)), Other = me, Target = f, Sec = 1 });
                var c = new Clock(w, bs);
                List<Percept> Sense(Body b) => b == me && me.Tug.at >= c.Now - 1
                    ? new List<Percept> { new Percept { Tick = Tk, By = Channel.Self, Who = pu.Id, Clarity = 20, Grade = Grade.Who,
                        What = new Change { Of = Subject.Body, Id = me.Id, Prop = "Tug", To = pu.Id } } } : null;
                ws.Run(c, 5, 1, true, Sense);
                var h = me.Queue.Count > 0 ? me.Queue.Head : null;
                if (iStrong) T.True(f.Holder == me.Id && (h == null || h.Verb != Verb.Give), $"打得过：攥紧（持{f.Holder} 我{me.Id} 首{h?.Verb}）");
                else T.True(f.Holder == pu.Id || (h != null && h.Verb == Verb.Give && h.Other == pu), "打不过：松手");
                T.True(ws.Of(me).Fight >= 0, "对抗中按细钟每小步重选");
                w.Matter.Remove(f);
            }
        });
        T.Case("决策·5 看见狼：打断手上事，逃开或拿石头应对", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var a = Man(bs, 30.5f, 30.5f); int wolfSp = Xianxia.Life.Species.Wolf;
            var wolf = Beast(bs, wolfSp, 31.5f, 30.5f, 40);
            var m = ms.Of(a); int key = Mind.KindKey(wolfSp), sit = Impression.SitOf(false, false);
            for (int i = 0; i < 6; i++) { m.Chance(key, sit, 1); m.Saw(key, Effect.Harm, sit, 1); }   // 见过狼伤人
            var stone = Ground(w, 305, 306, Comp.Mineral, 1);
            a.Queue.Add(new Act { Verb = Verb.Dig, Fx = 305, Fy = 305, Push = Push.Press(200), Sec = 3600 });
            var wl = ws.Of(a); wl.Started = 0; wl.Current = 0.01f;
            var c = new Clock(w, bs);
            List<Percept> Sense(Body b) => b == a ? new List<Percept> { new Percept { Tick = Tk, By = Channel.Light, Body = true, Who = wolf.Id, Kind = wolfSp,
                X = M(wolf.X), Y = M(wolf.Y), Clarity = 20, Grade = Grade.Who, Age = 3, Mass = wolf.Mass } } : null;
            ws.Run(c, 10, 1, true, Sense);
            var h = a.Queue.Count > 0 ? a.Queue.Head : null;
            T.True(h != null && h.Verb != Verb.Dig, "打断挖");
            bool flee = h.Verb == Verb.Walk && Math.Abs(h.X - wolf.X) > Math.Abs(a.X - wolf.X) + 0.5f;
            bool arm = h.Verb == Verb.Take && h.Target == stone || h.Verb == Verb.Force && h.Push.Mode == Mode.Strike;
            T.True(flee || arm || a.X < 30.4f, $"逃或拿石头：{h.Verb}");
            w.Matter.Remove(stone);
        });
        T.Case("决策·6 知道吃的在哪，告诉血亲；对竞争者可能撒谎", () =>
        {
            var w = BTH.W; int kinTruth = 0, rivTruth = 0, rivLie = 0, N = 40;
            for (int s = 0; s < N; s++)
            {
                var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
                var a = Man(bs, 30.5f, 30.5f, 40, 30); var kid = Man(bs, 30.6f, 30.5f, 14, 1); var riv = Man(bs, 30.4f, 30.5f, 30, 1);
                var m = ms.Of(a); Parent(m, kid, a); SeeBody(m, kid); SeeBody(m, riv);
                var g = w.Matter.Make(340, 340, (Comp.Sugar, 2.4f), (Comp.Water, 0.6f));   // 半干块根：放一个半月（腐烂按日速率后，湿的几天就烂）
                Saw(m, g, M(34), M(34));
                foreach (var (lis, isKin) in new[] { (kid, true), (riv, false) })
                {
                    var wl = ws.Of(a); wl.World = w; wl.All = bs;
                    var say = Speech.Best(wl, lis, Tk);                         // 对此人最好的一句（或不说）
                    bool truth = say?.Said is Fact f && f.Id == g.Id && Math.Abs(f.X - M(34)) < 1;
                    bool lie = say?.Said is Fact f2 && f2.Id == g.Id && Math.Abs(f2.X - M(34)) >= 1;
                    if (isKin) { if (truth) kinTruth++; } else { if (truth) rivTruth++; if (lie) rivLie++; }
                }
                w.Matter.Remove(g);
            }
            Console.WriteLine($"      告诉血亲 {kinTruth}/{N}；对竞争者 真 {rivTruth}、假 {rivLie}");
            T.True(kinTruth >= N * 0.85, $"告诉血亲：{kinTruth}/{N}");
            T.True(rivTruth < kinTruth / 2, $"对竞争者少说真话：{rivTruth}");
            T.True(rivLie > 0, $"可能撒谎：{rivLie}");
        });
        T.Case("决策·7 兔主缺能量、谷主缺蛋白：提议交换被接受（交易出现）", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, 3);
            var a = Man(bs, 30.5f, 30.5f, 25, 2); var b = Man(bs, 30.6f, 30.5f, 25, 2); Dress(a); Dress(b);   // 冬天（约 −2 °C）：都穿着冬衣（光身子冻着时先顾体温，原先靠把口粮「穿」在身上取暖才谈成）
            b.Female = true; b.PregnantAt = w.Tick; b.ProtRes = 0;            // 怀着孩子：蛋白要得多
            // 兔主：几只瘦兔（蛋白折能封顶、两三天就烂）；谷主：一仓干谷（能量够半年，蛋白只够约三分之一）
            var rabbits = Enumerable.Range(0, 6).Select(_ => Meat(w, a, 1.5f)).ToList();
            var grain = Enumerable.Range(0, 24).Select(_ => Grain(w, b, 4f)).ToList();
            var ma = ms.Of(a); var mb = ms.Of(b); SeeBody(ma, b); SeeBody(mb, a);
            foreach (var t in grain) Saw(ma, t, M(b.X), M(b.Y));
            foreach (var t in rabbits) Saw(mb, t, M(a.X), M(a.Y));
            { var wa = ws.Of(a); var wb = ws.Of(b); wa.World = wb.World = w; wa.All = wb.All = bs; wa.Prep(Tk); wb.Prep(Tk);
              Console.WriteLine($"      兔主得一袋谷 {wa.GainAdd(wa.V0, wa.Stock, wa.LotOf(grain[0])):F4}、失一兔 {wa.Gain(wa.V0, wa.Stock.FindAll(x => x.Id != rabbits[0].Id), wa.Stock, 1):F4}；谷主得一兔 {wb.GainAdd(wb.V0, wb.Stock, wb.LotOf(rabbits[0])):F4}、失一袋 {wb.Gain(wb.V0, wb.Stock.FindAll(x => x.Id != grain[0].Id), wb.Stock, 6):F4}");  }
            var c = new Clock(w, bs);
            // 话经感知送到：谁 Speak 了 Offer，听者本片收到（2a 的声传播另有测试）
            List<Percept> Sense(Body x)
            {
                var l = new List<Percept>();
                foreach (var o in bs.All) if (o != x && o.Queue.Count > 0 && o.Queue.Head.Verb == Verb.Speak && o.Queue.Head.Said != null)
                    l.Add(new Percept { Tick = Tk, By = Channel.Sound, Who = o.Id, Said = o.Queue.Head.Said, SaidId = o.Queue.Head.GetHashCode(), SaidTick = Tk, Clarity = 20, Grade = Grade.Who });
                return l;
            }
            ws.Run(c, 600, 2, true, Sense);   // 片长 < 说一句的时长（3 s）：说的话每句都送到
            int ga = grain.Count(t => t.Holder == a.Id), rb = rabbits.Count(t => t.Holder == b.Id);
            Console.WriteLine($"      兔主得谷 {ga}，谷主得兔 {rb}");
            foreach (var t in rabbits.Concat(grain)) w.Matter.Remove(t);
            T.True(ga > 0, "兔主拿到谷");
            T.True(rb > 0, "谷主拿到兔");
        });
        T.Case("决策·9 狼追兔、兔逃，同一套决策", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            int wolfSp = Xianxia.Life.Species.Wolf, hareSp = Xianxia.Life.Species.Rabbit;   // 吃肉的一种、吃草的一种
            var wolf = Beast(bs, wolfSp, 30.5f, 30.5f, 40); wolf.Reserve = 0;
            var hare = Beast(bs, hareSp, 31.5f, 30.5f, 2);
            var mw = ms.Of(wolf); var mh = ms.Of(hare);
            int sit = Impression.SitOf(false, true);
            for (int i = 0; i < 6; i++) { mh.Chance(Mind.KindKey(wolfSp), sit, 1); mh.Saw(Mind.KindKey(wolfSp), Effect.Harm, sit, 1); }   // 兔见过狼咬
            mw.Note(new Fact { Of = Subject.Body, Id = hare.Id, Prop = "Looks", Value = (int)Comp.Protein, Tick = Tk, X = M(hare.X), Y = M(hare.Y), Clarity = 20 }, Tk);   // 狼记得兔是肉
            List<Percept> Sense(Body b)
            {
                var o = b == wolf ? hare : wolf;
                return new List<Percept> { new Percept { Tick = Tk, By = Channel.Scent, Body = true, Who = o.Id, Kind = o.Species, X = M(o.X), Y = M(o.Y), Clarity = 20, Grade = Grade.Who, Mass = o.Mass } };
            }
            var c = new Clock(w, bs); ws.Run(c, 5, 1, true, Sense);
            T.True(wolf.Queue.Count > 0 && (wolf.Queue.Head.Verb == Verb.Walk && wolf.Queue.Head.X > wolf.X || wolf.Queue.Head.Verb == Verb.Force), "狼追");
            T.True(hare.Queue.Count > 0 && hare.Queue.Head.Verb == Verb.Walk && hare.Queue.Head.X > hare.X, "兔逃（背着狼）");
            T.True(ws.Of(wolf).P.Depth == WillParams.Beast.Depth && !ws.Of(wolf).P.Speaks && !ws.Of(hare).P.Speaks, "动物：浅、不说话");
        });
        T.Case("决策·10 性能：1000 人一个月决策耗时上限", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var rng = new Random(7); var foods = new List<Thing>();
            for (int i = 0; i < 1000; i++)
            {
                var b = Man(bs, 10 + (float)rng.NextDouble() * 100, 10 + (float)rng.NextDouble() * 80, 20 + rng.Next(40), (float)rng.NextDouble() * 20);
                var m = ms.Of(b);
                for (int k = 0; k < 20; k++)   // 每人约 60 条事实：20 样东西 × (Looks, Holder) + 20 个身体
                {
                    var g = Ground(w, rng.Next(100, 1100), rng.Next(100, 900), k % 2 == 0 ? Comp.Sugar : Comp.Protein, 1); foods.Add(g);
                    Saw(m, g, g.Fx + 0.5f, g.Fy + 0.5f);
                }
            }
            foreach (var b in bs.All) { var m = ms.Of(b); for (int k = 0; k < 20; k++) SeeBody(m, bs.All[rng.Next(1000)]); }
            var c = new Clock(w, bs); var sw = System.Diagnostics.Stopwatch.StartNew();
            ws.Run(c, Clock.Month, Clock.Shichen, false);
            sw.Stop(); Console.WriteLine($"      1000 人一月：决策 {ws.Spent:F2} s（上限 4 s，断言 12 s）；连粗算共 {sw.Elapsed.TotalSeconds:F2} s（走路留脚印占大头）");
            var left = new HashSet<Thing>(foods); w.Matter.All.RemoveAll(left.Contains);
            T.True(ws.Spent <= 12, $"上限：{ws.Spent:F2} s");
        });
        T.Case("决策·倒推：饿 → 从记忆找地上的吃的；没有则找做法、找持有人；深度、候选有上限", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var a = Man(bs, 30.5f, 30.5f, 25, 1);
            var m = ms.Of(a); var g = Ground(w, 320, 320, Comp.Sugar, 2); Saw(m, g, M(32), M(32));
            var other = Man(bs, 31, 31); var held = Meat(w, other, 1.5f); Saw(m, held, M(31), M(31));
            var wl = new Will(a, m, WillParams.Human, 1) { World = w, All = bs };
            var ps = Chain.Plans(wl, Goal.Eat, WillParams.Human.Depth, WillParams.Human.Cands, Tk);
            T.True(ps.Any(p => p.Acts.Any(x => x.Verb == Verb.Take && x.Target == g)), "地上的");
            T.True(ps.Any(p => p.Other == other.Id), "持有人");
            T.True(ps.Count <= WillParams.Human.Cands, "候选上限");
            var shallow = Chain.Plans(wl, new Goal("Burning=True"), 0, 4, Tk);
            T.True(shallow.All(p => p.Depth == 0), "深度 0 不往回推");
            Ancestors.Give(m, Tk); var tinder = Ground(w, 310, 310, Comp.Fiber, 1); Saw(m, tinder, M(31), M(31));
            var deep = Chain.Plans(wl, new Goal("Burning=True"), 2, 4, Tk);
            T.True(deep.Any(p => p.Depth == 2 && p.Acts.Any(x => x.Verb == Verb.Take && x.Target == tinder) && p.Acts.Last().Push.Mode == Mode.Rub), "缺前提往回推：先拿干柴再搓");
            w.Matter.Remove(g); w.Matter.Remove(held); w.Matter.Remove(tinder);
        });
    }
}
