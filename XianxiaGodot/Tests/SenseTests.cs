// 阶段 2a 感知：无头测试（感知者由测试直接调用，意志在阶段 3）
using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Sense;

public static class SenseTests
{
    static WorldField _w;
    // 自己的世界：把 (60..140, 55..65) 大格整平成 100 m 高、1 m 厚土的平地（开局状态），视线只受测试摆的东西影响
    public static WorldField W
    {
        get
        {
            if (_w != null) return _w;
            _w = WorldField.Fresh(6); BodyRules.Bind(Bs, _w);
            for (int y = 55; y <= 65; y++) for (int x = 60; x <= 140; x++) { _w.Terrain.SetHeight(x, y, 100); _w.Terrain.Soil[WorldField.Idx(x, y)] = 1; }
            return _w;
        }
    }
    static Bodies Bs = new Bodies();
    public static void Reset() { _w = null; Bs = new Bodies(); }
    static Body At(float mx, float my) => BTH.Person(Bs, mx / 10, my / 10, 25, BTH.None(), 0);
    static List<Percept> Sense(Body me, IEnumerable<Body> all = null) => Perception.Of(new Scene(W, all ?? Bs.All), me);
    // 让空气过 n 步、每步 dt 秒（气味放出、飘、散）
    static void Breathe(int n, float dt = 5) { for (int k = 0; k < n; k++) W.Air.Step(new Scene(W, Bs.All), dt); }

    public static void Register()
    {
        T.Case("感知·墙与光：墙后看不见但听得见；夜里看不清，火光处看得见", () =>
        {
            var w = W; w.Hour = 12; w.Signals.Clear();
            var a = At(800.5f, 600.5f); var b = At(806.5f, 600.5f);
            T.True(Perception.SeeBody(new Scene(w, Bs.All), a, b, out _) >= Organs.WhoAt, "没墙时看得清");
            for (int y = 595; y <= 605; y++) T.True(w.Shape.Place(803, y, PartKind.Wall, Mat.Wood), "砌墙");
            T.Eq(0f, Perception.SeeBody(new Scene(w, Bs.All), a, b, out _), "墙后看不见");
            w.Signals.Clear();   // 砌墙的声音散了
            BodyRules.Speak(b, w, "喂", 80);
            var heard = Sense(a).Where(p => p.By == Channel.Sound).ToList();
            T.True(heard.Count == 1 && heard[0].Clarity >= 1, $"墙后听得见（{heard.Count}）");
            T.True(Sense(a).All(p => !(p.By == Channel.Light && p.Body && p.X == BodyRules.Mx(b))), "看的结果里没有墙后的人");

            var c = At(800.5f, 630.5f); var d = At(810.5f, 630.5f);
            w.Hour = 0;
            float night = Perception.SeeBody(new Scene(w, Bs.All), c, d, out _);
            T.True(night < 1, $"夜里 10 m 看不见：{night:F2}");
            var fire = w.Matter.Make(809, 630, (Comp.Fiber, 5)); fire.Burning = true;
            float lit = Perception.SeeBody(new Scene(w, Bs.All), c, d, out _);
            T.True(lit >= Organs.KindAt, $"火光旁看得出是个人：{lit:F2}");
            T.True(Sense(c).Any(p => p.By == Channel.Light && p.What != null && p.What.Prop == "Burning"), "看见火");
            w.Matter.Remove(fire); w.Hour = 12;
        });

        T.Case("感知·距离：越远越模糊——认出是谁、只辨「一个人」、只知有东西、看不见；树林挡视线", () =>
        {
            var w = W; w.Hour = 12;
            var a = At(650.5f, 640.5f);
            Grade G(float dist) { var b = At(650.5f + dist, 640.5f); var g = Organs.GradeOf(Perception.SeeBody(new Scene(w, Bs.All), a, b, out _)); b.Alive = false; return g; }
            T.Eq(Grade.Who, G(10), "10 m");
            T.Eq(Grade.Kind, G(60), "60 m");
            T.Eq(Grade.Something, G(200), "200 m");
            T.Eq(Grade.None, G(600), "600 m");
            int pine = Array.FindIndex(Xianxia.Life.Species.All, s => s.Name == "松"), cell = WorldField.Idx(68, 64);
            w.Biota.Mass[pine][cell] = 800;
            T.Eq(Grade.None, G(60), "隔着一格松林");
            w.Biota.Mass[pine][cell] = 0;
            var near = At(655.5f, 640.5f); var s = Sense(a).FirstOrDefault(p => p.Body && p.By == Channel.Light && p.X == BodyRules.Mx(near));
            T.True(s != null && s.Who == near.Id && s.Kind == -1, "认出是谁才有 Id");
            near.Alive = false;
        });

        T.Case("感知·气味：顺风闻得到、逆风闻不到；尸体气味先浓后淡", () =>
        {
            var w = W; w.Tick = 5; w.Hour = 12;   // 6 月：东南风，吹向西北
            var (wx, wy) = Climate.WindDir(w.Month);
            var corpse = w.Matter.Make(900, 600, (Comp.Fat, 2), (Comp.Protein, 6), (Comp.Sugar, 2), (Comp.Fiber, 10), (Comp.Water, 50));
            var down = At(900.5f + 30 * wx, 600.5f + 30 * wy); var up = At(900.5f - 30 * wx, 600.5f - 30 * wy);
            float C(Body me) => Sense(me).Where(p => p.By == Channel.Scent && p.What != null || (p.By == Channel.Scent && !p.Body && p.X == 900.5f)).Select(p => p.Clarity).DefaultIfEmpty(0).Max();
            w.Air.Clear(); Breathe(12);
            float c0 = C(down);
            T.True(c0 >= 1, $"下风 30 m 闻得到：{c0:F2}");
            T.Eq(0f, C(up), "上风 30 m 闻不到");
            float q0 = Matter.RotRate(corpse, w.Matter.AirTemp(corpse, w.Month));
            for (int k = 0; k < 4; k++) { w.Matter.StepMonth(w.Month); w.Tick++; }
            float q4 = w.Matter.All.Contains(corpse) ? Matter.RotRate(corpse, w.Matter.AirTemp(corpse, w.Month)) : 0;
            w.Tick = 5; w.Air.Clear(); Breathe(12); float c4 = C(down);
            T.True(q4 < 0.3f * q0 && c4 < 0.5f * c0, $"四个月后淡了：源强 {q0:F2}→{q4:F2}，清晰度 {c0:F1}→{c4:F1}");
            w.Matter.Remove(corpse); down.Alive = false; up.Alive = false; w.Air.Clear();
        });

        T.Case("感知·余味：气味在空气里——拿走尸体，下风处下一步还闻得到，过一阵才没；上风仍闻不到", () =>
        {
            var w = W; w.Tick = 5; w.Hour = 12; w.Air.Clear();
            var (wx, wy) = Climate.WindDir(w.Month);
            var corpse = w.Matter.Make(1000, 620, (Comp.Fat, 2), (Comp.Protein, 6), (Comp.Sugar, 2), (Comp.Fiber, 10), (Comp.Water, 50));
            var down = At(1000.5f + 30 * wx, 620.5f + 30 * wy); var up = At(1000.5f - 30 * wx, 620.5f - 30 * wy);
            float C(Body me) => Sense(me).Where(p => p.By == Channel.Scent && !p.Body && p.What != null && p.What.Id == corpse.Id || p.By == Channel.Scent && !p.Body && p.X == 1000.5f).Select(p => p.Clarity).DefaultIfEmpty(0).Max();
            Breathe(12);
            float c0 = C(down);
            T.True(c0 >= 1 && C(up) == 0, $"有尸体：下风闻得到 {c0:F1}，上风闻不到");
            w.Matter.Remove(corpse);
            Breathe(1, 2);
            float c1 = C(down);
            T.True(c1 >= 1, $"拿走后 2 秒：下风还闻得到 {c1:F1}");
            T.Eq(0f, C(up), "上风仍闻不到");
            Breathe(60);
            T.Eq(0f, C(down), "五分钟后：散尽了");
            down.Alive = false; up.Alive = false; w.Air.Clear();
        });

        T.Case("感知·火光被墙挡：墙后的火照不亮这边；空地上的火照得亮；两处火相加", () =>
        {
            var w = W; w.Hour = 0; w.Signals.Clear();
            var a = At(700.5f, 560.5f); var b = At(708.5f, 560.5f);
            float dark = Perception.SeeBody(new Scene(w, Bs.All), a, b, out float l0);
            var fire = w.Matter.Make(712, 560, (Comp.Fiber, 5)); fire.Burning = true;
            float open = Perception.SeeBody(new Scene(w, Bs.All), a, b, out float l1);
            T.True(dark < 1 && open >= Organs.KindAt, $"空地上的火照亮了人：{dark:F2} → {open:F2}");
            for (int y = 555; y <= 565; y++) T.True(w.Shape.Place(710, y, PartKind.Wall, Mat.Wood), "砌墙");
            var sc = new Scene(w, Bs.All);
            float walled = Perception.SeeBody(sc, a, b, out float l2);
            T.True(walled < 1 && l2 < 2 * l0 + 1e-4f, $"火在墙后：这边不亮（光 {l2:F4}，清晰度 {walled:F2}）");
            T.True(sc.LightAt(712.5f, 562.5f) > 10 * l2, "墙那边是亮的");
            var f2 = w.Matter.Make(707, 562, (Comp.Fiber, 5)); f2.Burning = true;
            var sc2 = new Scene(w, Bs.All);
            float one = sc2.LightAt(707.5f, 560.5f);
            var f3 = w.Matter.Make(707, 559, (Comp.Fiber, 5)); f3.Burning = true;
            var sc3 = new Scene(w, Bs.All);
            T.True(sc3.LightAt(707.5f, 560.5f) > 1.8f * one, "两处火叠加");
            float k5 = Scene.FireK * MathF.Pow(5, 2 / 3f);
            T.True(sc3.MaxLight >= sc3.SkyLight + k5 / 2 + k5 / 10 - 1e-3f, $"最亮处估计含叠加：{sc3.MaxLight:F2}");
            foreach (var t in new[] { fire, f2, f3 }) w.Matter.Remove(t);
            a.Alive = false; b.Alive = false; w.Hour = 12;
        });

        T.Case("感知·东西随身：拿起的东西位置就是持有者的位置，走到哪带到哪；手里拿的看得见，收进囊里看不见", () =>
        {
            var w = W; w.Hour = 12; w.Signals.Clear(); w.Air.Clear();
            var a = At(760.5f, 580.5f); var c = At(796.5f, 580.5f);
            var t = w.Matter.Make(760, 580, (Comp.Sugar, 0.7f), (Comp.Fiber, 0.15f), (Comp.Water, 0.15f));
            w.Matter.Hand(t, Where.Body, a.Id, 760, 580);
            BodyRules.Walk(a, w, 79.5f, 58.05f);
            var (px, py) = w.Matter.Pos(t);
            T.True(Math.Abs(px - BodyRules.Mx(a)) < 1e-3f && Math.Abs(py - BodyRules.My(a)) < 1e-3f, $"东西在持有者处：({px:F1},{py:F1}) vs ({BodyRules.Mx(a):F1},{BodyRules.My(a):F1})");
            T.True(Math.Abs(BodyRules.Mx(a) - 760.5f) > 20, "持有者确实走远了");
            w.Signals.Clear();
            bool Sees() => Sense(c).Any(p => p.By == Channel.Light && p.What != null && p.What.Id == t.Id && p.What.Prop == "Holder" && (int)p.What.To == a.Id);
            T.True(Sees(), "新地方旁边的人看见他手里拿着它");
            t.Stowed = true;
            T.True(!Sees(), "收进囊里就看不见");
            a.Alive = false; c.Alive = false; w.Matter.Remove(t);
        });

        T.Case("感知·痕迹：脚印看得见、下雨就淡、数月消失；挖土痕迹比脚印久", () =>
        {
            var w = W; w.Tick = 4; w.Hour = 12;
            var b = At(700.5f, 620.5f); BodyRules.Walk(b, w, 72.05f, 62.05f);
            w.Matter.Dig(705, 625, 0.3f);
            List<Trace> Tr() => Enumerable.Range(0, 3).SelectMany(dx => Traces.At(w.Shape, WorldField.Idx(70 + dx, 62))).ToList();
            var prints = Tr().Where(t => t.Is == Stuff.Print).ToList();
            T.True(prints.Count >= 20, $"走 20 m 留下脚印：{prints.Count}");
            T.True(Tr().Any(t => t.Is == Stuff.Loose && Math.Abs(t.Depth - 0.3f) < 1e-4), "挖过的土");
            var obs = At(700.5f, 615.5f);
            var seen = Sense(obs).Where(p => p.Trace != null && p.Trace.Is == Stuff.Print).ToList();
            T.True(seen.Count > 0 && seen.All(p => p.Trace.SrcKind == -1), $"看见脚印、认得出是人的：{seen.Count}");
            float d0 = prints[0].Depth, rain = w.Climate.Rain(WorldField.Idx(70, 62), w.Month, w.Anomaly[WorldField.Idx(70, 62)]);
            Traces.Month(w); w.Tick++;
            T.True(prints[0].Depth < d0, $"下一个月雨 {rain:F0} mm，脚印淡了");
            int gone = -1;
            for (int m = 1; m <= 24; m++) { Traces.Month(w); w.Tick++; if (gone < 0 && !Tr().Any(t => t.Is == Stuff.Print)) gone = m + 1; }
            T.True(gone > 0 && gone <= 12, $"脚印 {gone} 个月消失");
            T.True(Tr().Any(t => t.Is == Stuff.Loose), "两年后挖过的土还在");
            b.Alive = false; obs.Alive = false; w.Tick = 5;
        });

        T.Case("感知·睡：睡着的人听不到小声，大声惊醒", () =>
        {
            var w = W; w.Signals.Clear();
            var a = At(650.5f, 600.5f); var b = At(652.5f, 600.5f); a.Asleep = true;
            T.True(Organs.Eye(a) == 0, "闭着眼");
            BodyRules.Speak(b, w, "小声", 50);
            T.True(!Sense(a).Any(p => p.By == Channel.Sound), "小声听不到");
            T.True(a.Asleep, "还睡着");
            a.Asleep = false; T.True(Sense(a).Any(p => p.By == Channel.Sound), "醒着能听到同样的小声"); a.Asleep = true;
            w.Signals.Clear();
            BodyRules.Speak(b, w, "大声", 90);
            T.True(Sense(a).Any(p => p.By == Channel.Sound), "大声听到");
            T.True(!a.Asleep, "惊醒");
            a.Alive = false; b.Alive = false;
        });

        T.Case("感知·换手：东西换手只产生状态变化（Holder A→B），没有事件标签；远了只知某样东西的持有者在变", () =>
        {
            var w = W; w.Signals.Clear();
            var a = At(660.5f, 610.5f); var b = At(661.5f, 610.5f); var c = At(663.5f, 610.5f); var far = At(690.5f, 610.5f);
            var t = BTH.Grain(Bs, a, 1); w.Matter.Add(t);
            w.Matter.Hand(t, Where.Body, b.Id, 661, 610);
            var ps = Sense(c).Where(p => p.What != null && p.What.Prop == "Holder" && p.What.From != null).ToList();   // 换手（From→To）；手里拿着的状态 From 为空
            T.True(ps.Count == 1 && (int)ps[0].What.From == a.Id && (int)ps[0].What.To == b.Id && ps[0].What.Id == t.Id, "近处看清：物 X 的持有者 A→B");
            T.True(typeof(Thing).GetField("Holder") != null, "Prop 是东西的物理属性");
            T.True(typeof(Percept).GetFields().All(f => f.FieldType != typeof(string)), "感知结果里没有标签字段");
            var pf = Sense(far).Where(p => p.What != null && p.What.Prop == "Holder").ToList();
            T.True(pf.All(p => p.What.From == null && p.What.To == null && p.What.Id == 0), "远处只知持有者在变，不知谁给谁");
            foreach (var x in new[] { a, b, c, far }) x.Alive = false; w.Matter.Remove(t);
        });

        T.Case("感知·神识：修士神识感到隔墙有人引气，凡人感不到", () =>
        {
            var w = W; w.Signals.Clear();
            for (int x = 683; x <= 688; x++) { w.Shape.Place(x, 598, PartKind.Wall, Mat.Stone); w.Shape.Place(x, 603, PartKind.Wall, Mat.Stone); }
            for (int y = 599; y <= 602; y++) { w.Shape.Place(683, y, PartKind.Wall, Mat.Stone); w.Shape.Place(688, y, PartKind.Wall, Mat.Stone); }
            var a = BTH.Cultivator(Bs, 68.05f, 60.05f); var m = At(680.5f, 601.5f);
            var b = BTH.Cultivator(Bs, 68.55f, 60.05f); for (int e = 0; e < 5; e++) b.QiE[e] = 0;
            w.AddQi(1, b.Cell, 50);
            T.Eq(0f, Perception.SeeBody(new Scene(w, Bs.All), a, b, out _), "隔墙看不见");
            float got = BodyRules.Absorb(b, w);
            T.True(got > 0, "引气");
            var qa = Sense(a).Where(p => p.By == Channel.Qi).ToList();
            T.True(qa.Count > 0, $"修士感到（吸 {got:F2}）");
            T.True(!Sense(m).Any(p => p.By == Channel.Qi), "凡人感不到");
            foreach (var x in new[] { a, m, b }) x.Alive = false;
        });

        T.Case("感知·性能：1000 个感知者、2000 个瞬时信号、20 处火，同一时刻全体感知在上限内", () =>
        {
            var w = W; w.Signals.Clear(); w.Hour = 12;
            var bs = new Bodies(); var rng = new Random(3); var land = new List<int>();
            for (int i = 0; i < WorldField.GW * WorldField.GH; i++) if (w.Terrain.Height[i] > 0) land.Add(i);
            for (int k = 0; k < 1000; k++) { int i = land[rng.Next(land.Count)]; BTH.Person(bs, i % WorldField.GW + (float)rng.NextDouble(), i / WorldField.GW + (float)rng.NextDouble(), 25, BTH.None(), 0); }
            var fires = new List<Thing>();
            for (int k = 0; k < 20; k++) { var p = bs.All[k * 37]; var f = w.Matter.Make((int)BodyRules.Mx(p) + 2, (int)BodyRules.My(p), (Comp.Fiber, 5)); f.Burning = true; fires.Add(f); }
            foreach (var p in bs.All) { BodyRules.Walk(p, w, p.X + 0.1f, p.Y); BodyRules.Speak(p, w, null, 60); }
            var sa = Stopwatch.StartNew();
            w.Air.Clear(); for (int k = 0; k < 6; k++) w.Air.Step(new Scene(w, bs.All), 5);
            sa.Stop();
            var sw = Stopwatch.StartNew();
            var sc = new Scene(w, bs.All);
            var all = Perception.All(sc, bs.All);
            sw.Stop();
            int n = all.Sum(l => l.Count);
            Console.WriteLine($"      空气 6 步：{sa.ElapsedMilliseconds} ms，{w.Air.Count} 团");
            Console.WriteLine($"      感知：1000 人、{w.Signals.Count} 个信号、20 处火：{sw.ElapsedMilliseconds} ms，共 {n} 条（人均 {n / 1000.0:F1}）");
            foreach (var f in fires) w.Matter.Remove(f);
            w.Signals.Clear(); w.Air.Clear();
            T.True(sw.ElapsedMilliseconds < 3000, $"< 3000 ms：{sw.ElapsedMilliseconds}");
        });
    }
}
