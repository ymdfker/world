// 动作（阶段 3a）：行动队列、事件表、细算粗算、体力、用力结果、熟练
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Act;

public static class ActTests
{
    static Body Man(Bodies bs, float x = 30.5f, float y = 30.5f) { var b = bs.Add(new Body { X = x, Y = y, Age = 25, Life = 70 }); b.Reserve = 18; return b; }

    public static void Register()
    {
        T.Case("动作·时间：队列按耗时依次做，事件表按时刻推进；细算粗算走到同一时刻", () =>
        {
            var bs = new Bodies(); var a = Man(bs); var b = Man(bs);
            Act.Wait(a, 100); Act.Wait(a, 50); Act.Wait(b, 120);
            var c = new Clock(null, bs);
            c.RunFine(110);
            T.Near(100, a.Queue.Done, 1e-6, "a 做完第一件的时刻");
            T.Eq(1, a.Queue.Count, "a 还剩一件"); T.Eq(1, b.Queue.Count, "b 还在做");
            c.RunFine(200);
            T.Eq(0, a.Queue.Count + b.Queue.Count, "都做完"); T.Near(200, c.Now, 1e-6, "钟");
            var bs2 = new Bodies(); var a2 = Man(bs2); for (int i = 0; i < 10; i++) Act.Wait(a2, 30);
            var c2 = new Clock(null, bs2); c2.RunCoarse(1000);
            T.Eq(0, a2.Queue.Count, "粗算一笔做完 10 件"); T.Near(300, a2.Queue.Done, 1e-6, "粗算完成时刻");
        });
        T.Case("动作·体力：连干累到动不了、歇着恢复；不睡越来越困、准头降，睡后恢复；重活储备掉得快", () =>
        {
            var bs = new Bodies(); var a = Man(bs); var c = new Clock(null, bs);
            float f0 = Stamina.Fmax(a);
            for (int i = 0; i < 4 * 3600; i++) a.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(f0 * 0.9f), Sec = 1 });   // 满力推一块不动的东西
            while (a.Fatigue < Stamina.Stuck && c.Now < 4 * 3600) c.RunFine(c.Now + 10);
            T.True(a.Fatigue >= Stamina.Stuck && a.Queue.Count > 0, $"累到动不了：疲劳 {a.Fatigue}，{c.Now} 秒");
            T.True(Stamina.Fmax(a) < 0.1f * f0, "力气打折");
            T.True(a.Queue.Head.Verb == Verb.Wait, "队首插了一段歇");
            a.Queue = new Queue(); Act.Wait(a, 3 * 3600); c.RunFine(c.Now + 3 * 3600);
            T.True(a.Fatigue < 0.05f, $"歇三个时辰恢复：{a.Fatigue}");
            // 困倦：醒 20 小时
            float aim0 = Stamina.Aim(a, 0); Act.Wait(a, 20 * 3600); c.RunFine(c.Now + 20 * 3600);
            T.True(a.Sleepy >= 0.99f && Stamina.Aim(a, 0) < 0.6f * aim0, $"困：{a.Sleepy}");
            T.True(Xianxia.Sense.Organs.Gain(a) < 0.6f, "感知迟钝");
            float s0 = a.Sleepy;   // 醒了 27 小时：欠约 1.7 份；每睡 8 小时还一份
            a.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 }); c.RunFine(c.Now + 4 * 3600);
            T.True(a.Asleep, "睡着接 2a 的醒睡标记");
            c.RunFine(c.Now + 4 * 3600);
            T.True(!a.Asleep && a.Sleepy < s0 - 0.99f, $"睡后恢复一份：{s0} → {a.Sleepy}");
            // 储备：同一个月，一人重活一人歇
            var h = Man(bs); var r = Man(bs);
            Stamina.Spend(h, 30 * 8 * 3600 * 60.0);     // 30 天 × 8 小时 × 60 W 机械功（重体力；原 150 W 一月多耗 32 kg，按瘦体折算已过致死亏空）
            h.Eaten = r.Eaten = BodyRules.Need(h);
            BodyRules.Metabolize(h, null); BodyRules.Metabolize(r, null);
            T.True(h.Reserve < r.Reserve - 5, $"重活储备掉得快：{h.Reserve} vs {r.Reserve}");
        });
        T.Case("动作·砸砍：钝石砸木慢、锋利石片快；力不够砍不断；工具软则磨工具", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 40.5f, 40.5f);
            int before = w.Matter.All.Count;
            Thing Held(Thing t, float edge) { t.Block = 1; t.Edge = edge; t.At = Where.Body; t.Holder = a.Id; return t; }
            Thing Stone(float edge) => Held(w.Matter.Make(405, 405, (Comp.Mineral, 1)), edge);
            // 每次一截新木（3 kg 干木，成块），一下下砍到断成两段（缺口够深 → Split，木头干料骤减一半）为止
            int Blows(Thing tool, float n)
            {
                var log = w.Matter.Make(405, 405, (Comp.Fiber, 3), (Comp.Water, 0.3f)); log.Block = 1;
                int k = 0;
                while (k < 3000 && log.Dry > 1.5f) { Work.Strike(a, tool, log, Push.Strike(n), w, null); a.Fatigue = 0; k++; }
                return k;
            }
            int blunt = Blows(Stone(2e-5f), 500), sharp = Blows(Stone(2e-6f), 500);
            T.True(sharp < blunt && blunt < 3000, $"钝 {blunt} 下、锋 {sharp} 下");
            T.Eq(3000, Blows(Stone(2e-5f), 100), "力不够砍不断");
            var reed = Held(w.Matter.Make(405, 405, (Comp.Sugar, 0.2f)), 2e-6f);
            float d0 = reed.Dry; var rock = w.Matter.Make(405, 405, (Comp.Mineral, 5)); rock.Block = 1;
            Work.Strike(a, reed, rock, Push.Strike(500), w, null);
            T.True(reed.Dry < d0 && rock.Dry == 5, "工具软则磨工具");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);   // 不给共用世界留碎屑
        });
        T.Case("动作·磨火：干木对干木磨半个时辰着火；湿木不着；石磨干木够热也着；力小不着", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 42.5f, 40.5f);
            int before = w.Matter.All.Count, fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
            (Thing tool, Thing bed) Pair(Comp tc, float wet) {
                var t = w.Matter.Make(fx, fy, (tc, 0.3f), (Comp.Water, 0.3f * wet)); t.Block = 1; t.Edge = 1e-4f; t.At = Where.Body; t.Holder = a.Id;
                var d = w.Matter.Make(fx, fy, (Comp.Fiber, 1), (Comp.Water, wet)); d.Block = 1; return (t, d); }
            bool Fire(Comp tc, float wet, float n) { var (t, d) = Pair(tc, wet); var c = new Clock(w, bs); a.Fatigue = 0;
                a.Queue.Add(new Act { Verb = Verb.Force, Tool = t, Target = d, Push = Push.Rub(n, 1), Sec = Clock.Shichen / 2 });
                c.RunFine(Clock.Shichen / 2); a.Queue = new Queue(); return d.Burning || t.Burning; }
            T.True(Fire(Comp.Fiber, 0.05f, 60), "干木着");
            T.True(!Fire(Comp.Fiber, 0.5f, 60), "湿木不着");
            T.True(Fire(Comp.Mineral, 0.05f, 60), "石磨干木着");
            T.True(!Fire(Comp.Fiber, 0.05f, 5), "力小不着");
            double sea0 = w.Water.Sea; Fire(Comp.Fiber, 0.5f, 60); T.True(w.Water.Sea > sea0, "蒸掉的水回到水账");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);
        });
        T.Case("动作·挖与拉：湿土好挖、干硬慢；拉夺力大不累者赢，累了伤了脱手", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 44.5f, 40.5f);
            int before = w.Matter.All.Count, fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
            T.True(Work.DigRate(a, 1, 0.25f, 100) > Work.DigRate(a, 1, 0.05f, 100), "湿土比干土好挖");
            T.True(Work.DigRate(a, 1, 0.25f, 100) > Work.DigRate(a, 1, 0.6f, 100), "泥泞也慢");
            var back = BTH.Keep(w, fx, fy);
            Work.Dig(a, null, fx, fy, 100, 600, w, null); T.True(w.Matter.All.Count > before, "挖出土来");
            var big = Man(bs, 44.5f, 40.5f); big.Mass = 80; var small = Man(bs, 44.5f, 40.5f); small.Mass = 50;
            var stick = w.Matter.Make(fx, fy, (Comp.Fiber, 1)); stick.At = Where.Body; stick.Holder = small.Id;
            Work.Pull(big, small, stick, w, null); T.Eq(big.Id, stick.Holder, "力大的夺到");
            Work.Pull(small, big, stick, w, null); T.Eq(big.Id, stick.Holder, "力大不累者守得住");
            big.Fatigue = 0.5f; Work.Pull(small, big, stick, w, null); T.Eq(small.Id, stick.Holder, "累了脱手");
            big.Fatigue = 0; stick.Holder = big.Id; big.XueHurt[0] = 40; Work.Pull(small, big, stick, w, null); T.Eq(small.Id, stick.Holder, "伤了脱手");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before); back();
        });
        T.Case("动作·熟练：同一用法练多了更快更省、越练涨越慢；换材料基本不带过去；不练慢慢退", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 46.5f, 40.5f);
            int before = w.Matter.All.Count, fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
            var flake = w.Matter.Make(fx, fy, (Comp.Mineral, 0.3f)); flake.Block = 1; flake.Edge = 2e-6f;
            var wood = w.Matter.Make(fx, fy, (Comp.Fiber, 50)); wood.Block = 1;
            var bone = w.Matter.Make(fx, fy, (Comp.Fat, 1), (Comp.Mineral, 4)); bone.Block = 1;
            float p0 = Skill.Of(a, flake, Mode.Strike, wood, 0), s0 = Skill.Save(a, flake, Mode.Strike, wood, 0);
            Skill.Use(a, flake, Mode.Strike, wood, 200, 0); float p1 = Skill.Of(a, flake, Mode.Strike, wood, 0);
            Skill.Use(a, flake, Mode.Strike, wood, 200, 0); float p2 = Skill.Of(a, flake, Mode.Strike, wood, 0);
            T.True(p1 > p0 && p2 - p1 < p1 - p0, $"越练涨越慢 {p0} {p1} {p2}");
            T.True(Skill.Save(a, flake, Mode.Strike, wood, 0) < s0 && Stamina.Aim(a, p2) > Stamina.Aim(a, p0), "更省更准");
            T.True(Skill.Of(a, flake, Mode.Strike, bone, 0) < 0.05f, "换对象材料不带过去");
            T.True(Skill.Of(a, flake, Mode.Rub, wood, 0) < 0.05f, "换方式不带过去");
            T.True(Skill.Of(a, flake, Mode.Strike, wood, 2 * Skill.Tforget) < 0.5f * p2, "不练慢慢退");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);
        });
        T.Case("动作·动词：走、说进队列按耗时做；用力有声、着火有光，被 2a 感知收到", () =>
        {
            var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w);
            var a = Man(bs, 48.5f, 40.5f); var o = Man(bs, 48.6f, 40.5f);
            int before = w.Matter.All.Count, fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
            var c = new Clock(w, bs); w.Signals.Clear();
            a.Queue.Add(Verbs.Walk(a, 48.65f, 40.5f));              // 走 1.5 m（大格 10 m）
            a.Queue.Add(new Act { Verb = Verb.Speak, Said = "x", Sec = 2 });
            var (t, d) = (w.Matter.Make(fx, fy, (Comp.Fiber, 0.3f)), w.Matter.Make(fx + 1, fy, (Comp.Fiber, 1)));
            t.Block = d.Block = 1; t.Edge = 1e-4f; t.At = Where.Body; t.Holder = a.Id;
            a.Queue.Add(new Act { Verb = Verb.Force, Tool = t, Target = d, Push = Push.Rub(60, 1), Sec = 1800 });
            c.RunFine(1900);
            T.True(a.X > 48.6f && d.Burning, $"走到、磨着：{a.X} {d.Burning}");
            var ps = Xianxia.Sense.Perception.Of(new Xianxia.Sense.Scene(w, bs.All), o);
            T.True(ps.Any(p => p.By == Xianxia.Sense.Channel.Sound && p.Said != null), "听到说话");
            T.True(ps.Any(p => p.By == Xianxia.Sense.Channel.Sound && p.What?.Prop == "Push"), "听到用力");
            T.True(ps.Any(p => p.By == Xianxia.Sense.Channel.Light && p.What?.Prop == "Burning"), "看到着火");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before); w.Signals.Clear();
        });
        T.Case("动作·做法与动物：动作信号的物理量就是做法的动作；祖先做法用物理量；兔子同样会累", () =>
        {
            T.True(Xianxia.Cognition.Ancestors.Lore.All(l => l.act.StartsWith("Push=")), "祖先做法写物理量");
            T.Eq("Push=" + Push.Rub(32, 1).Sig, Xianxia.Cognition.Ancestors.Lore[0].act, "生火做法与 Push.Sig 一致");
            T.Eq("Rub F32 v1", Push.Rub(40, 1.2f).Sig, "相近用力归一");
            T.Eq(Push.Rub(30, 1).Sig, Push.Rub(36, 0.9f).Sig, "同一做法");
            var w = BTH.W; var bs = new Bodies();
            var r = Xianxia.Life.Beast.Spawn(w.Biota, Xianxia.Life.Species.Rabbit, 50.5f, 40.5f, 2, BTH.Rng(5));
            for (int i = 0; i < 3600; i++) r.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(Stamina.Fmax(r)), Sec = 1 });
            Verbs.Do(new Clock(w, bs), r, r.Queue.Head, 3600, 0, true);   // 兔子不在 bs 里：直接推
            T.True(r.Fatigue > 0.5f && r.Worked > 0, $"兔子同样累、同样耗储备：{r.Fatigue}");
            w.Biota.Beasts.All.Remove(r); w.Biota.Added -= r.Mass * Xianxia.Life.Species.All[r.Species].DryFrac;   // 不给共用世界留兔子
        });
        T.Case("动作·细粗一致：同场景各跑一个月，体力、产出、做功账、质量守恒对得上", () =>
        {
            var f = Month(false); var k = Month(true);
            Console.WriteLine($"      细：储备 {f.reserve:F3} 疲劳 {f.fat:F3} 困 {f.sleepy:F3} 木屑 {f.cut:F2} kg 土 {f.dug:F0} kg 着火 {f.fires} 功 {f.work / 1e6:F2} MJ 体热 {f.heat / 1e6:F2} MJ 质量差 {f.mass:E1}");
            Console.WriteLine($"      粗：储备 {k.reserve:F3} 疲劳 {k.fat:F3} 困 {k.sleepy:F3} 木屑 {k.cut:F2} kg 土 {k.dug:F0} kg 着火 {k.fires} 功 {k.work / 1e6:F2} MJ 体热 {k.heat / 1e6:F2} MJ 质量差 {k.mass:E1}");
            T.True(f.cut > 0 && f.dug > 0 && f.fires > 0, "有产出");
            T.Near(f.reserve, k.reserve, 0.02 * Math.Abs(f.reserve) + 1e-3, "储备");
            T.Near(f.fat, k.fat, 0.02, "疲劳"); T.Near(f.sleepy, k.sleepy, 0.02, "困倦");
            T.Near(f.cut, k.cut, 0.05 * f.cut + 1e-3, "木屑"); T.Near(f.dug, k.dug, 0.05 * f.dug + 1, "挖出的土");
            T.Near(f.fires, k.fires, 0.05 * f.fires + 1, "着火");
            T.Near(f.work, k.work, 1e-3 * f.work, "做功账"); T.Near(f.heat, k.heat, 1e-3 * f.heat, "体热账");
            T.Near(0, f.mass, 1e-6 * f.dug + 0.5, "细算质量守恒"); T.Near(0, k.mass, 1e-6 * k.dug + 0.5, "粗算质量守恒");
        });
        T.Case("动作·细粗一致：走一串同去向、磨到半截着火，一笔拆开与逐件同果", () =>
        {
            var w = BTH.W; int before = w.Matter.All.Count;
            (float x, double done, int left, bool fire) Go(bool coarse)
            {
                var bs = new Bodies(); var a = Man(bs, 54.5f, 40.5f); int fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
                var load = w.Matter.Make(fx, fy, (Comp.Mineral, 20)); load.At = Where.Body; load.Holder = a.Id;   // 负重走得慢
                for (int k = 0; k < 5; k++) a.Queue.Add(Verbs.Walk(a, 54.8f, 40.5f));   // 同去向：第一件走到，后几件不动
                var st = w.Matter.Make(fx, fy, (Comp.Fiber, 0.3f)); st.Block = 1; st.Edge = 1e-4f; st.At = Where.Body; st.Holder = a.Id;
                var bed = w.Matter.Make(fx, fy, (Comp.Fiber, 1)); bed.Block = 1;
                for (int k = 0; k < 10; k++) a.Queue.Add(new Act { Verb = Verb.Force, Tool = st, Target = bed, Push = Push.Rub(60, 1), Sec = 600 });
                var c = new Clock(w, bs); if (coarse) c.RunCoarse(6000); else c.RunFine(6000);
                var r = (a.X, a.Queue.Done, a.Queue.Count, bed.Burning || st.Burning);
                w.Matter.All.RemoveRange(before, w.Matter.All.Count - before); return r;   // 新 Bodies 的编号会重用：先清走这次的东西
            }
            var f = Go(false); var k = Go(true);
            T.True(f.fire, "磨到半截着火");
            T.Near(f.x, k.x, 1e-5, "走到同处"); T.Near(f.done, k.done, 1e-6, "同一时刻做完"); T.Eq(f.left, k.left, "剩下件数"); T.Eq(f.fire, k.fire, "着火");
        });
        T.Case("动作·性能：1000 人排满一个月粗算 ≤ 3 s；一人一天细算 ≤ 0.5 s（断言放宽 3 倍）", () =>
        {
            var bs = new Bodies();
            for (int i = 0; i < 1000; i++) { var b = Man(bs, 30.5f + i % 40, 30.5f + i / 40); for (int d = 0; d < 30; d++) { for (int k = 0; k < 6; k++) b.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(200), Sec = 3600 }); b.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 }); Act.Wait(b, 10 * 3600); } }
            var sw = System.Diagnostics.Stopwatch.StartNew(); new Clock(null, bs).RunCoarse(Clock.Month); double coarse = sw.Elapsed.TotalSeconds;
            var w = BTH.W; int before = w.Matter.All.Count; var one = new Bodies(); var a = Man(one, 52.5f, 40.5f);
            int fx = (int)BodyRules.Mx(a), fy = (int)BodyRules.My(a);
            var st = w.Matter.Make(fx, fy, (Comp.Fiber, 0.3f)); st.Block = 1; st.Edge = 1e-4f; st.At = Where.Body; st.Holder = a.Id;
            var bed = w.Matter.Make(fx, fy, (Comp.Fiber, 1), (Comp.Water, 0.5f)); bed.Block = 1;   // 湿：磨满两小时不着，最坏情形
            a.Queue.Add(new Act { Verb = Verb.Force, Tool = st, Target = bed, Push = Push.Rub(60, 1), Sec = 7200 });
            for (int k = 0; k < 2000; k++) a.Queue.Add(new Act { Verb = Verb.Walk, X = 52.5f + (k % 2) * 0.05f, Y = 40.5f, Sec = 1.2 });
            a.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 });
            sw.Restart(); new Clock(w, one).RunFine(86400); double fine = sw.Elapsed.TotalSeconds;
            T.Eq(0, a.Queue.Count, $"一天做完：剩 {a.Queue.Count}");
            string load = ""; try { var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("uptime") { RedirectStandardOutput = true }); load = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); } catch { }
            Console.WriteLine($"      粗算 1000 人一月 {coarse:F2} s；细算一人一天 {fine * 1000:F1} ms；{load}");
            T.True(coarse < 9, $"粗算 {coarse}"); T.True(fine < 1.5, $"细算 {fine}");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);
        });
    }

    // 一个月的场景（6 人：每天砍 600 下、挖一小时、钻木半小时、睡 8 小时，余下歇）。用共用世界，跑完还原地形、清走东西
    static (double reserve, double fat, double sleepy, double cut, double dug, double fires, double mass, double work, double heat) Month(bool coarse)
    {
        var w = BTH.W; var bs = new Bodies(); int before = w.Matter.All.Count; double sea0 = w.Water.Sea;
        var backs = new System.Collections.Generic.List<Action>(); var cells = new System.Collections.Generic.List<(int, int)>();
        for (int i = 0; i < 6; i++)
        {
            var b = Man(bs, 60.5f + 2 * i, 50.5f);
            int fx = (int)BodyRules.Mx(b), fy = (int)BodyRules.My(b);
            backs.Add(BTH.Keep(w, fx, fy));
            for (int y = fy - 4; y <= fy + 4; y++) for (int x = fx - 3; x <= fx + 5; x++) cells.Add((x, y));
            var tool = w.Matter.Make(fx, fy, (Comp.Mineral, 0.3f)); tool.Block = 1; tool.Edge = 2e-6f; tool.At = Where.Body; tool.Holder = b.Id;
            var gourd = w.Matter.Make(fx, fy, (Comp.Water, 150)); gourd.Sealed = true; gourd.At = Where.Body; gourd.Holder = b.Id;   // 带水（身体第 1 组：不喝几天就渴死）
            for (int d = 0; d < 30; d++)
            {
                b.Queue.Add(new Act { Verb = Verb.Drink, Target = gourd, Sec = 200 });
                var log = w.Matter.Make(fx, fy, (Comp.Fiber, 5)); log.Block = 1;
                for (int k = 0; k < 600; k++) b.Queue.Add(new Act { Verb = Verb.Force, Tool = tool, Target = log, Push = Push.Strike(400), Sec = 2 });
                b.Queue.Add(new Act { Verb = Verb.Dig, Fx = fx + 1, Fy = fy, Push = Push.Press(300), Sec = 3600 });
                var st = w.Matter.Make(fx, fy, (Comp.Fiber, 0.3f)); st.Block = 1; st.Edge = 1e-4f; st.At = Where.Body; st.Holder = b.Id;
                var bed = w.Matter.Make(fx, fy, (Comp.Fiber, 1)); bed.Block = 1;
                b.Queue.Add(new Act { Verb = Verb.Force, Tool = st, Target = bed, Push = Push.Rub(60, 1), Sec = 1800 });
                b.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 });
                Act.Wait(b, 86400 - 200 - 600 * 2 - 3600 - 1800 - 8 * 3600);
            }
        }
        const float Bottom = 30;
        double Mass() => w.Matter.All.Skip(before).Sum(t => (double)t.Mass) + cells.Sum(c => w.Shape.SoilMass(c.Item1, c.Item2, Bottom)) + (w.Water.Sea - sea0) * 1000 - bs.All.Sum(x => (double)x.WaterLack);   // 身体缺的水也记
        double m0 = Mass();
        var c = new Clock(w, bs); if (coarse) c.RunCoarse(Clock.Month); else c.RunFine(Clock.Month);
        var made = w.Matter.All.Skip(before).ToList();
        double fires = made.Count(t => t.Burning), m1 = Mass();
        double cut = made.Where(t => t.Block == 0 && t.C[(int)Comp.Fiber] > 0).Sum(t => (double)t.Mass);
        double dug = made.Where(t => t.Block < 1 && t.C[(int)Comp.Mineral] > 0).Sum(t => (double)t.Mass);
        foreach (var b in bs.All) { b.Eaten = BodyRules.Need(b); BodyRules.Metabolize(b, null); }
        w.Matter.All.RemoveRange(before, w.Matter.All.Count - before); w.Water.Sea = sea0;
        for (int i = backs.Count - 1; i >= 0; i--) backs[i]();
        return (bs.All.Average(b => b.Reserve), bs.All.Average(b => b.Fatigue), bs.All.Average(b => b.Sleepy), cut, dug, fires, m1 - m0, c.WorkDone, c.BodyHeat);
    }
}
