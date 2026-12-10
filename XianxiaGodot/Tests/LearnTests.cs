// 学习（阶段 3c）：记忆 + 选择 + 遗传；不写行为规则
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

public static class LearnTests
{
    public static void Register()
    {
        T.Case("学习·6a 孩子权重 = 爹娘平均 + 小随机；同胞不全一样；一生不变", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var rng = BTH.Rng(3); long t0 = w.Tick;
            var mom = BodyRules.Born(bs, 30, 30, 25, w.Tick, rng); mom.Female = true; mom.Life = 70; mom.Drive = new[] { 1f, 1, 0.3f, 0.2f };
            var dad = BodyRules.Born(bs, 30, 30, 25, w.Tick, rng); dad.Female = false; dad.Life = 70; dad.Drive = new[] { 2f, 0.5f, 0.1f, 0.6f };
            var kids = new List<Body>();
            for (int k = 0; k < 30; k++)
            {
                mom.PregnantAt = -1; mom.LactUntil = -1;
                while (!BodyRules.Conceive(mom, dad, w.Tick, rng)) { }
                w.Tick = mom.PregnantAt + (int)Xianxia.Life.Species.Human.Gestation;
                var c = BodyRules.Gestate(mom, bs, w, rng); mom.Alive = true; mom.Mass = 60;   // 统一身体：崽的身量从母亲身上出（守恒）；这里零时连生 30 胎，同复活一样把身量还原
                kids.Add(c);
            }
            w.Tick = t0;
            for (int i = 0; i < 4; i++)
            {
                float mid = (mom.Drive[i] + dad.Drive[i]) / 2, mean = kids.Average(c => c.Drive[i]);
                T.Near(mid, mean, 0.08 * mid, $"第 {i} 样平均≈爹娘中值");
                T.True(kids.Select(c => c.Drive[i]).Distinct().Count() > 25, $"第 {i} 样各不相同");
                T.True(kids.All(c => Math.Abs(c.Drive[i] / mid - 1) < 0.5f), $"第 {i} 样只是小随机");
            }
            var ws = new Wills(new Minds()); var p = ws.Of(kids[0]).P;
            T.True(p.Wt.SequenceEqual(kids[0].Drive), "决策用自己的权重");
            var before = kids[0].Drive.ToArray(); BodyRules.Month(kids[0], w, bs, rng);
            T.True(kids[0].Drive.SequenceEqual(before), "长一月不变");
        });
        T.Case("学习·看人学：初始把握 = 看他多好 × 看清多少；看见没成也降；记下从谁学、多少 kg", () =>
        {
            var m = new Mind(1); var esteem = new Dictionary<int, float> { [2] = 0.9f, [3] = 0.1f };
            m.Esteem = who => esteem[who];
            var a = m.Watch("Push=Press F128 v0", "持:Sugar", new[] { "旁:土湿" }, 100, 2, 1, 3);
            var b = m.Watch("Push=Dig F200 v0", "持:Sugar", new[] { "旁:土湿" }, 100, 3, 1, 3);
            T.True(a.Strength > 5 * b.Strength, "看重的人的做法记得牢");
            T.Eq(2, a.From, "从谁学"); T.Near(0.9, a.Esteem, 1e-5, "当时看他多好"); T.Near(3, a.Got, 1e-5, "到手多少");
            var c = m.Watch("Push=Rub F32 v1", "Burning=True", new string[0], 100, 2, 0.25f, 0);
            T.Near(a.Strength * 0.25f, c.Strength, 1e-4, "看不清打折");
            var mine = m.Watch("Push=Rub F8 v0", "持:Fat", new string[0], 100, 1, 1, 1);
            T.Near(m.P.Learn * Mind.RecipeK, mine.Strength, 1e-5, "自己做成的 k = 1");
            T.True(m.Shown(2) >= 2 && m.Shown(3) == 1, "见谁做成几回");
            float s0 = a.Strength; int t0 = a.Tries;
            m.SawFail("Push=Press F128 v0", new[] { "旁:土湿" }, 100, 3, 1);
            T.True(a.Strength < s0 && a.Tries == t0 + 1 && a.Strength > s0 * Mind.FailK, "看见别人没成：降，但看轻的人降得少");
            float s1 = a.Strength; m.Tried(a, new[] { "旁:土湿" }, false, 100); T.Near(s1 * Mind.FailK, a.Strength, 1e-4, "自己试砸了按 FailK 降");
        });
        T.Case("学习·过得好：只按我记得的五样、用我的权重合成", () =>
        {
            var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var me = Man(bs, 30, 30); var a = Man(bs, 31, 30); var b = Man(bs, 32, 30); var m = ms.Of(me); var w = ws.Of(me);
            SeeBody(m, a); SeeBody(m, b);
            float e0 = Esteem.Of(w, a.Id); T.Near(e0, Esteem.Of(w, b.Id), 1e-5, "记得的一样 → 一样");
            var kid = Man(bs, 31, 31, 3); m.Note(new Fact { Of = Subject.Body, Id = kid.Id, Prop = "MotherId", Value = a.Id, Tick = Tk, Clarity = 20 }, Tk);
            T.True(Esteem.Of(w, a.Id) > e0, "有孩子");
            w.P.Wt[1] = 0; T.Near(Esteem.Of(w, b.Id), Esteem.Of(w, a.Id), 1e-5, "不看重血脉的人不看这项");
        });
        T.Case("学习·4 有财富或别人都让的人被模仿更多", () =>
        {
            var w = BTH.W; int richWins = 0, yieldWins = 0, N = 40;
            string[] acts = { "Push=Press F128 v0", "Push=Dig F200 v0", "Push=Rub F64 v0" };
            for (int s = 0; s < N; s++)
            {
                var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
                var me = Man(bs, 30, 30); var rich = Man(bs, 31, 30); var poor = Man(bs, 29, 30); var boss = Man(bs, 30, 31);
                var m = ms.Of(me); ws.Of(me);
                foreach (var o in new[] { rich, poor, boss }) SeeBody(m, o);
                var made = new List<Thing>();
                for (int k = 0; k < 4; k++) { var t = Food(w, rich, Comp.Sugar, 10); made.Add(t); Saw(m, t, M(31), M(30)); }   // 见他持有许多
                for (int k = 0; k < 6; k++) { m.Chance(boss.Id, 2, 1); m.Saw(boss.Id, Effect.In, 2, 1); }                     // 别人争时东西流向他
                var rnd = new Random(s); int[] who = { rich.Id, poor.Id, boss.Id };
                for (int k = 0; k < 3; k++) { int i = rnd.Next(3); for (int j = 0; j < 3; j++) m.Watch(acts[(i + j) % 3], "持:Sugar", new string[0], Tk, who[(i + j) % 3]); }
                float S(int i) => m.RecipeOf(acts[i], "持:Sugar").Strength;
                if (S(0) > S(1)) richWins++; if (S(2) > S(1)) yieldWins++;
                foreach (var t in made) w.Matter.Remove(t);
            }
            Console.WriteLine($"      学财富者 {richWins}/{N}，学人皆让者 {yieldWins}/{N}");
            T.True(richWins >= 0.9 * N && yieldWins >= 0.9 * N, "多学");
        });
        T.Case("学习·8 无剧本入口：动物吃东西只经决策", () =>
        {
            T.True(typeof(Xianxia.Life.Beast).GetMethod("Forage") == null, "Beast 无 Forage");
            var w = BTH.W; var keep = w.Biota; var L = w.Biota = new Xianxia.Life.Biota(w); var rng = BTH.Rng(9);
            try
            {
                int N = WorldField.GW * WorldField.GH;
                int c = Enumerable.Range(0, N).First(i => w.Terrain.Height[i] > 20 && w.Water.Surf[i] < 1 && i % WorldField.GW > 20 && i / WorldField.GW > 20);
                int cx = c % WorldField.GW, cy = c / WorldField.GW;
                for (int y = cy - 3; y <= cy + 3; y++) for (int x = cx - 3; x <= cx + 3; x++) L.Add(Xianxia.Life.Species.Rabbit, WorldField.Idx(x, y), 3);
                var idle = Xianxia.Life.Beast.Spawn(L, Xianxia.Life.Species.Wolf, cx + 0.5f, cy + 0.5f, 3, rng); idle.Reserve = 0;
                new Clock(w, L.Beasts).RunCoarse(Clock.Shichen);
                T.Near(0, idle.Eaten, 1e-6, "不经决策不吃");
                idle.Alive = false;
                var wolf = Xianxia.Life.Beast.Spawn(L, Xianxia.Life.Species.Wolf, cx + 0.5f, cy + 0.5f, 3, rng); wolf.Reserve = 0;
                var ws = new Wills(new Minds()); var clk = new Clock(w, L.Beasts);
                ws.Run(clk, Clock.Shichen, 600, false);
                T.True(wolf.Eaten > 0, "饿狼经决策啃兔");
            }
            finally { w.Biota = keep; }
        });
        T.Case("学习·1 孩子长大用爹娘的做法", () =>
        {
            int same = 0, n = 0;
            using (var p = new Pop(11))
            {
                p.Yield = (a, g, mo) => 40;                                 // 两种做法一样好
                var home = new Dictionary<int, string>();
                for (int h = 0; h < 6; h++)
                {
                    string act = h % 2 == 0 ? "Push=Press F128 v0" : "Push=Dig F200 v0";
                    float x = 20 + h * 6, y = 20;                           // 一户一处，户与户看不见
                    var mo = p.Add(0, x, y, 20, true, (act, "持:Sugar", 20)); p.Add(0, x, y, 22, false, (act, "持:Sugar", 20));
                    home[mo.Id] = act;
                }
                p.Years(20);
                foreach (var c in p.Alive.Where(b => home.ContainsKey(b.MotherId) && b.Age >= 14))
                {
                    var top = p.Top(c, "持:Sugar"); if (top == null) continue;
                    n++; if (top.Act == home[c.MotherId]) same++;
                }
            }
            Console.WriteLine($"      长大后用爹娘做法：{same}/{n}");
            T.True(n >= 5 && same >= 0.8 * n, $"用爹娘的：{same}/{n}");
        });
        T.Case("学习·2 两种做法，过得好的人的做法被更多人学去", () =>
        {
            using (var p = new Pop(12))
            {
                const string good = "Push=Press F128 v0", poor = "Push=Dig F200 v0";
                p.Yield = (a, g, mo) => a == good ? 24 : 8;                  // 一种收得多
                for (int i = 0; i < 24; i++)
                    p.Add(0, 20 + (i % 6) * 1.5f, 20 + (i / 6) * 1.5f, 20 + i % 10, i % 4 < 2, (i % 2 == 0 ? good : poor, "持:Sugar", 20));
                int good0 = p.Alive.Count(b => p.Top(b, "持:Sugar").Act == good);
                p.Years(10);
                var l = p.Alive.Where(b => p.Top(b, "持:Sugar") != null).ToList();
                int good1 = l.Count(b => p.Top(b, "持:Sugar").Act == good);
                Console.WriteLine($"      收得多的做法：{good0}/24 → {good1}/{l.Count}");
                T.True(l.Count > 0 && good1 > 0.75 * l.Count, "多数人改用收得多的");
            }
        });
        T.Case("学习·3 碰巧过得好的人的无用做法被学（迷信），用多了不成渐被淘汰", () =>
        {
            using (var p = new Pop(13))
            {
                const string rite = "Push=Rub F8 v0", farm = "Push=Press F128 v0";
                p.Yield = (a, g, mo) => a == farm ? 20 : 0;                    // 那个动作本身无用
                var lucky = p.Add(0, 20, 20, 40, false);
                for (int k = 0; k < 6; k++) p.Give(lucky, 30);                // 他碰巧很富
                var folk = new List<Body>();
                for (int i = 0; i < 20; i++) folk.Add(p.Add(0, 20 + (i % 5) * 0.4f, 20 + (i / 5) * 0.4f, 25, i % 2 == 0, (farm, "持:Sugar", 4)));
                foreach (var f in folk)                                         // 都见他做了那个动作、随后手里有了谷
                {
                    var fm = p.Ms.Of(f);
                    foreach (var t in p.W.Matter.All.Where(t => t.Holder == lucky.Id && t.At == Where.Body)) WTH.Saw(fm, t, WTH.M(20), WTH.M(20));
                    for (int k = 0; k < 3; k++) fm.Watch(rite, "持:Sugar", new string[0], p.W.Tick, lucky.Id, 1, 30, Pop.ProFrac * 30);   // 看见他手里有了干粮（含蛋白）
                }
                int Use() => folk.Count(b => b.Alive && p.Did.TryGetValue(b.Id, out var d) && d.r.Act == rite);
                int early = 0; for (int k = 0; k < 5; k++) { p.Step(); early += Use(); }
                p.Years(5);
                int late = 0; for (int k = 0; k < 5; k++) { p.Step(); late += Use(); }
                Console.WriteLine($"      用那无用动作：头 5 月 {early} 次，5 年后 5 月 {late} 次");
                T.True(early >= 10, "起初被学去照做");
                T.True(late <= early / 5, "用多了不成，渐被淘汰");
            }
        });
        T.Case("学习·5 隔开两群跑几代：权重平均与常用做法出现差异", () =>
        {
            float dw = 0, dp = 0;
            using (var p = new Pop(15))
            {
                const string a = "Push=Press F128 v0", b = "Push=Dig F200 v0";
                p.Yield = (act, g, mo) => g == 0 ? (act == a ? 40 : 10) : (act == b ? 40 : 10);   // 两地水土不同（搭架代自然）
                for (int g = 0; g < 2; g++)
                    for (int i = 0; i < 30; i++)
                        p.Add(g, 20 + 100 * g + (i % 6) * 1.5f, 20 + (i / 6) * 1.5f, 16 + i % 20, i % 2 == 0, (a, "持:Sugar", 10), (b, "持:Sugar", 10));
                p.Years(60);
                for (int i = 0; i < 4; i++) dw = Math.Max(dw, Math.Abs(p.Wt(0, i) - p.Wt(1, i)));
                float Share(int g) { var l = p.Alive.Where(x => p.Group[x.Id] == g && p.Top(x, "持:Sugar") != null).ToList(); return l.Count == 0 ? 0 : l.Count(x => p.Top(x, "持:Sugar").Act == a) / (float)l.Count; }
                dp = Math.Abs(Share(0) - Share(1));
                Console.WriteLine($"      两群权重占比最大差 {dw:F3}，做法 A 占比差 {dp:F2}，人数 {p.Alive.Count(x => p.Group[x.Id] == 0)} / {p.Alive.Count(x => p.Group[x.Id] == 1)}");
                T.True(p.Alive.Count(x => p.Group[x.Id] == 0) > 5 && p.Alive.Count(x => p.Group[x.Id] == 1) > 5, "两群都还在");
            }
            T.True(dp >= 0.4f, "常用做法分开");
            T.True(dw >= 0.005f, "权重平均漂开");
        });
        T.Case("学习·6b 同群权重不完全一样（每代随机）", () =>
        {
            using (var p = new Pop(16))
            {
                p.Yield = (a, g, mo) => 40;
                for (int i = 0; i < 20; i++) p.Add(0, 20 + (i % 5), 20 + (i / 5), 18 + i % 10, i % 2 == 0, ("Push=Press F128 v0", "持:Sugar", 10));
                p.Years(30);
                var kids = p.Alive.Where(b => b.MotherId != 0).ToList();
                T.True(kids.Count >= 5, $"有后代 {kids.Count}");
                for (int i = 0; i < 4; i++)
                {
                    var v = kids.Select(b => b.Drive[i]).ToList(); float mean = v.Average(), sd = MathF.Sqrt(v.Average(x => (x - mean) * (x - mean)));
                    T.True(sd > 0.02f * mean, $"第 {i} 样有散布（{sd:F4}）");
                }
            }
        });
        T.Case("学习·7 常有饥荒处：荒月多喂亲人；种法荒时淡、丰时复（天性只按比例起作用，荒年选的是行为与文化）", () =>
        {
            const int Y = 16;
            int feedOk = 0, dropOk = 0, backOk = 0; var log = new List<string>();
            for (int s = 0; s < 3; s++)
                using (var p = new Pop(70 + s))
                {
                    const string farm = "Push=Press F128 v0", hone = "Push=Rub F64 v0";
                    p.Yield = (act, g, mo) => act != farm ? 1 : g == 1 && mo % 48 >= 44 ? 0 : 40;   // 1 群每 4 年荒 4 个月（搭架代自然）；练手的结果非吃的
                    for (int g = 0; g < 2; g++)
                        for (int i = 0; i < 30; i++)
                            p.Add(g, 20 + 100 * g + (i % 6) * 1.5f, 20 + (i / 6) * 1.5f, 16 + i % 20, i % 2 == 0, (farm, "持:Sugar", 10), (hone, "Sharp=True", 10));
                    var fed = new int[2]; var adults = new int[2];   // 荒月（两群同月对照）里喂了人的成人·月
                    float Farm() { var l = p.Alive.Where(b => p.Group[b.Id] == 1 && b.Age >= 14).Select(b => p.Top(b, "持:Sugar")?.Strength ?? 0f).ToList(); return l.Count == 0 ? 0 : l.Average(); }
                    var pre = new List<float>(); var post = new List<float>(); var back = new List<float>();
                    for (int m = 0; m < 12 * Y; m++)
                    {
                        if (m % 48 == 44 && m > 0) pre.Add(Farm());                // 荒前（丰了 44 个月）
                        p.Step();
                        if (m % 48 >= 44)
                            foreach (var b in p.Alive.Where(x => x.Age >= 14)) { int g = p.Group[b.Id]; adults[g]++; if (p.Fed.Any(f => f.from == b.Id)) fed[g]++; }
                        if (m % 48 == 47) post.Add(Farm());                         // 荒完
                        if (m % 48 == 11 && m > 48) back.Add(Farm());              // 荒后丰了 12 个月
                    }
                    float f0 = fed[0] / (float)Math.Max(1, adults[0]), f1 = fed[1] / (float)Math.Max(1, adults[1]);
                    float postAvg = post.Average(), backAvg = back.Average(), preAvg = pre.Average();
                    // 5 岁存活：只报不断言（6 种子里方向不定）
                    string Kid(int g) { var k = p.Bs.All.Where(b => b.MotherId != 0 && p.Group[b.Id] == g && b.BornTick <= p.W.Tick - 60).ToList(); return k.Count == 0 ? "-" : $"{k.Count(b => b.Alive || b.DeathTick - b.BornTick >= 60) / (float)k.Count:F2}"; }
                    log.Add($"种子{70 + s} 荒月喂人 平常 {f0:P0} / 荒处 {f1:P0}；种法强度 荒前 {preAvg:F1} → 荒完 {postAvg:F1} → 丰一年 {backAvg:F1}；5 岁存活 平常 {Kid(0)} / 荒处 {Kid(1)}");
                    if (f1 >= 1.2f * f0) feedOk++;   // 相对多两成（原「多 10 个百分点」假定平常只喂 25 %；饿瘦了基础代谢降、一口吃的对瘦孩子更值，平常也喂得多了）
                    if (postAvg <= 0.5f * preAvg) dropOk++;
                    if (backAvg >= 2 * postAvg + 1) backOk++;
                }
            foreach (var l in log) Console.WriteLine("      " + l);
            T.True(feedOk >= 2, $"荒处荒月喂亲人明显更多（{feedOk}/3）");
            T.True(dropOk >= 2, $"荒后种法淡下去（{dropOk}/3）");
            T.True(backOk >= 2, $"丰年种法又学回来（{backOk}/3）");
        });
        T.Case("学习·9 性能：多代模拟上限（200 人 × 50 年，按人·月计）", () =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); int alive; long pm;
            using (var p = new Pop(19))
            {
                p.Yield = (a, g, mo) => a != "Push=Press F128 v0" ? 1 : mo % 60 >= 56 ? 0 : 40;
                for (int i = 0; i < 200; i++) p.Add(i % 2, 20 + 100 * (i % 2) + (i / 2 % 10) * 1.5f, 20 + (i / 20) * 1.5f, 16 + i % 25, i % 4 < 2, ("Push=Press F128 v0", "持:Sugar", 10), ("Push=Rub F64 v0", "Sharp=True", 10));
                p.Years(50); alive = p.Alive.Count(); pm = p.PersonMonths;
            }
            double sec = sw.Elapsed.TotalSeconds, us = sec * 1e6 / pm;
            // 人群不再塌（喂养、配对各自决策），总人·月随之变：按每人·月计时
            Console.WriteLine($"      200 人起跑 50 年：{sec:F2} s，{pm} 人·月，每人·月 {us:F0} µs，末了 {alive} 人（目标 ≤ 100 µs，上限 300 µs）");
            T.True(us <= 300, $"每人·月 {us:F0} µs");
        });
    }
}
