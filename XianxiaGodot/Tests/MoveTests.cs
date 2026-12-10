// 4a 动作：走是一路挪过去的、跑的耗能、扔、捉小生物
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Act;
using Xianxia.Life;

public static class MoveTests
{
    static Body Man(Bodies bs, float x = 30.5f, float y = 30.5f) { var b = bs.Add(new Body { X = x, Y = y, Age = 25, Life = 70 }); b.Reserve = 18; return b; }

    public static void Register()
    {
        T.Case("动作·走：走在半路时身体就在路上（跨片挪、别人够得着的是路上的他）；细算粗算同处", () =>
        {
            foreach (bool coarse in new[] { false, true })
            {
                var bs = new Bodies(); var a = Man(bs);
                a.Queue.Add(Verbs.Walk(a, 40.5f, 30.5f));   // 100 m，1.3 m/s ≈ 77 s
                var c = new Clock(null, bs);
                if (coarse) c.RunCoarse(30); else c.RunFine(30);
                T.Near(30.5 + 30 * Verbs.WalkV / 10, a.X, 1e-3, $"走了 30 s 在路上（{(coarse ? "粗" : "细")}）");
                T.Eq(1, a.Queue.Count, "余下的路还在队首");
                if (coarse) c.RunCoarse(200); else c.RunFine(200);
                T.Near(40.5, a.X, 1e-4, "走到头");
            }
            // 片内：另一人在某刻够不够得着，按那一刻他在路上的位置
            var bs2 = new Bodies(); var r = Man(bs2); var h = Man(bs2, 30.5f, 30.5f);
            r.Queue.Add(Verbs.Walk(r, 40.5f, 30.5f)); r.Queue.Start = 0; r.Queue.Done = 0;
            T.True(Work.InReach(h, r, 0.5), "刚起步还够得着");
            T.True(!Work.InReach(h, r, 10), "走了 10 s 已在 13 m 外，够不着");
        });
        T.Case("动作·跑：速度是选的；人跑每米耗能约走的两倍、与速度无关（Margaria）；跑得太猛跑不远就累垮停在路上", () =>
        {
            var bs = new Bodies(); var w = Man(bs); var r = Man(bs, 30.5f, 40.5f);
            w.Queue.Add(Verbs.Walk(w, 40.5f, 30.5f)); r.Queue.Add(Verbs.Walk(r, 40.5f, 40.5f, Verbs.VMax(r)));
            T.Near(100 / Species.Human.VMax, r.Queue.Head.Sec, 1e-3, "冲刺 100 m 的秒");
            var c = new Clock(null, bs); c.RunCoarse(200);
            T.Near(40.5, r.X, 1e-4, "跑到"); 
            float jw = w.Worked, jr = r.Worked;
            T.Near(Species.Human.RunJ / Verbs.WalkJ, jr / jw, 0.01, "跑每米耗能 / 走");
            T.True(r.Fatigue > w.Fatigue, $"跑累得多：{r.Fatigue:F3} > {w.Fatigue:F3}");
            // 冲刺 5 km：撑不到头
            var bs2 = new Bodies(); var s = Man(bs2); s.Queue.Add(Verbs.Walk(s, 530.5f, 30.5f, Verbs.VMax(s)));
            var c2 = new Clock(null, bs2); c2.RunCoarse(3600);
            T.True(s.X > 31 && s.X < 530, $"累垮停在路上：{(s.X - 30.5f) * 10:F0} m");
            T.True(s.Queue.Count == 0 || s.Queue.Head.Verb == Verb.Wait, "队首插了歇或已歇完");
        });
        T.Case("动作·耐力：人能以 ~2.9 m/s 跑一个多小时（VO₂max 70 %）；热天里鹿以小跑追不放会热死，人不会；鹿歇着、冬天不冻死", () =>
        {
            var bs = new Bodies(); var a = Man(bs);
            float vs = Stamina.Pcap(a) / (Species.Human.RunJ * a.Mass);
            T.True(vs > 2.7f && vs < 3.3f, $"能持续的跑速 {vs:F2} m/s");
            a.Queue.Add(Verbs.Walk(a, 30.5f + 1000, 30.5f, 2.8f));   // 10 km
            var c = new Clock(null, bs); c.RunCoarse(4 * 3600);
            T.Near(1030.5, a.X, 1e-3, "10 km 跑到头"); T.True(a.Fatigue < Stamina.Stuck, $"没累垮 {a.Fatigue:F2}");
            // 热天（30 °C、风 3 m/s）：同样功率跑 1 h
            var h = Man(bs); h.Env = new Env { On = true, Ta = 30, Wind = 3 };
            Stamina.Work(h, Species.Human.RunJ * h.Mass * 2.8f, 3600);
            T.True(h.Alive && h.Doom == null && h.Tc < 40, $"人热天跑 1 h 体温 {h.Tc:F1}");
            var deer = bs.Add(new Body { Species = Species.Deer, Mass = 80, Age = 4, Life = 15 });
            deer.Env = new Env { On = true, Ta = 30, Wind = 3, Fur = Species.All[Species.Deer].FurS };
            float vd = Stamina.Pcap(deer) / (Verbs.WalkJ * deer.Mass);
            T.True(vd > 4, $"鹿有氧能撑的速 {vd:F1} m/s（体力上不输人）");
            double tHeat = 0; while (deer.Doom == null && tHeat < 4 * 3600) { Stamina.Work(deer, Verbs.WalkJ * deer.Mass * 0.8f * vd, 300); tHeat += 300; }
            T.True(deer.Doom == "heat" && tHeat < 2 * 3600, $"鹿热天小跑 {tHeat / 60:F0} 分钟热死（{deer.Doom}）");
            var rest = bs.Add(new Body { Species = Species.Deer, Mass = 80, Age = 4, Life = 15 });
            rest.Env = new Env { On = true, Ta = 30, Wind = 3, Fur = Species.All[Species.Deer].FurS }; Stamina.Idle(rest, 86400);
            T.True(rest.Doom == null && rest.Tc < 39.5f, $"鹿热天歇着 {rest.Tc:F1} °C");
            var cold = bs.Add(new Body { Species = Species.Deer, Mass = 80, Age = 4, Life = 15 });
            cold.Env = new Env { On = true, Ta = -20, Wind = 3, Fur = Species.All[Species.Deer].FurW }; Stamina.Idle(cold, 86400);
            T.True(cold.Doom == null && cold.Tc > 35, $"鹿冬毛 −20 °C 歇着 {cold.Tc:F1} °C");
        });
        T.Case("动作·扔：0.3 kg 石出手 20–30 m/s、射程几十米；越远越难中；打中按动能伤人、石落在他脚下捡得回", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 40.5f, 40.5f);
            Thing Stone(float kg) { var t = w.Matter.Make(405, 405, (Comp.Mineral, kg)); t.Block = 1; t.At = Where.Body; t.Holder = a.Id; return t; }
            var s = Stone(0.3f); float v = Work.ReleaseV(a, 0.3f);
            T.True(v > 20 && v < 30, $"出手 {v:F1} m/s");
            T.True(Work.ReleaseV(a, 7.26f) > 8 && Work.ReleaseV(a, 7.26f) < 12, $"铅球 {Work.ReleaseV(a, 7.26f):F1} m/s");
            T.True(Work.Range(v) > 40, $"射程 {Work.Range(v):F0} m");
            float r = Work.BodyR(60), aim = Stamina.Aim(a, 0);
            T.True(Work.HitP(5, r, aim) > Work.HitP(15, r, aim) && Work.HitP(15, r, aim) > Work.HitP(40, r, aim), $"越远越难中 {Work.HitP(5, r, aim):F2} {Work.HitP(15, r, aim):F2} {Work.HitP(40, r, aim):F2}");
            // 隔 8 m 扔 200 回：中的比例对得上 HitP
            int hits = 0; const int N = 200;
            for (int k = 0; k < N; k++)
            {
                var o = bs.Add(new Body { X = 41.3f, Y = 40.5f, Age = 25, Life = 70, Mass = 60 });
                a = Man(bs, 40.5f, 40.5f);   // 每回一个生手（练多了准头会涨）
                var st = Stone(0.3f); var c = new Clock(w, bs) { Now = k };
                if (Work.Throw(a, st, o, w, c)) { hits++; T.True(o.Bruise > 0 || o.Wound > 0, "中了有伤"); T.True(st.At == Where.Ground && Math.Abs(st.Fx - 413) <= 1, $"落在他脚下 {st.Fx}"); }
                else T.True(st.At == Where.Ground && st.Holder == 0, "没中也落地");
            }
            float want = Work.HitP(8, Work.BodyR(60), Stamina.Aim(a, 0));
            T.True(Math.Abs(hits / (float)N - want) < 0.12f, $"8 m 中 {hits}/{N}，算 {want:F2}");
            // 锋利石片比钝石一下伤得多（出血）；一下扔中占鹿致死量
            var flake = Stone(0.3f); flake.Edge = 2e-6f;
            T.True(Work.ThrowDose(a, flake, 80) > Work.ThrowDose(a, s, 80), $"石片 {Work.ThrowDose(a, flake, 80):F3} > 钝石 {Work.ThrowDose(a, s, 80):F3}");
        });
        T.Case("动作·捉：兔、鱼从格里的量捉出一只成体成一件尸体在手上，质量守恒；兔多捉得快；鱼徒手", () =>
        {
            var w = WorldField.Fresh(1); var L = w.Biota; var bs = new Bodies();
            int land = -1, wet = -1;
            for (int i = 0; i < WorldField.GW * WorldField.GH && (land < 0 || wet < 0); i++) { if (land < 0 && L.Land(i)) land = i; if (wet < 0 && L.Wet(i)) wet = i; }
            var sp = Xianxia.Life.Species.All[Xianxia.Life.Species.Rabbit];
            L.Add(Xianxia.Life.Species.Rabbit, land, 20 * sp.Adult * sp.DryFrac);   // 一格 20 只（统一身体：按群放进去）
            var a = Man(bs, land % WorldField.GW + 0.5f, land / WorldField.GW + 0.5f);
            int n0 = w.Matter.All.Count; double sea0 = w.Water.Sea; float m0 = L.Mass[Xianxia.Life.Species.Rabbit][land];
            double used = 0;
            for (int k = 0; k < 20 && w.Matter.All.Count == n0; k++)
            {
                var act = new Act { Verb = Verb.Catch, Prey = Xianxia.Life.Species.Rabbit, Cell = land, Sec = 1800 };
                used += Work.Catch(a, act, 1800, w, new Clock(w, bs) { Now = k * 1800 });
            }
            T.Eq(n0 + 1, w.Matter.All.Count, $"捉到一只（找了 {used / 3600:F1} h）");
            var got = w.Matter.All.Last();
            T.Near(sp.Adult, got.Mass, 1e-3, "一只成体活重");
            T.Near(m0 - sp.Adult * sp.DryFrac, L.Mass[Xianxia.Life.Species.Rabbit][land], 1e-4, "格里少了一只的干重");
            T.Near(got.Dry, m0 - L.Mass[Xianxia.Life.Species.Rabbit][land], 1e-4, "干物守恒");
            T.Near(sea0 - (sp.Adult - sp.Adult * sp.DryFrac) / 1000, w.Water.Sea, 1e-7, "水从海来");
            T.True(got.At == Where.Body && got.Holder == a.Id, "在手上");
            float few = Work.CatchRate(a, Xianxia.Life.Species.Rabbit, 2, null, 0.5f), many = Work.CatchRate(a, Xianxia.Life.Species.Rabbit, 20, null, 0.5f);
            T.True(many > few * 5, "兔多捉得快");
            var st = w.Matter.Make(0, 0, (Comp.Mineral, 0.3f)); st.Block = 1; st.Edge = 2e-6f; st.At = Where.Body; st.Holder = a.Id;
            T.True(Work.CatchRate(a, Xianxia.Life.Species.Rabbit, 20, st, 0.5f) > many, "手上有石片扔得着跑开的");
            T.True(Work.CatchRate(a, Xianxia.Life.Species.Fish, 20, null, 0.5f) > 0, "鱼徒手捉得着");
            var b2 = Man(bs, land % WorldField.GW + 3.5f, land / WorldField.GW + 0.5f); int n1 = w.Matter.All.Count;
            Work.Catch(b2, new Act { Verb = Verb.Catch, Prey = Xianxia.Life.Species.Rabbit, Cell = land, Sec = 1e6 }, 1e6, w, new Clock(w, bs));
            T.Eq(n1, w.Matter.All.Count, "不在那一格捉不到");
        });
        T.Case("诊断·鱼兔", () =>
        {
            var wd = Xianxia.Worlds.World.Genesis(1); var L = wd.L; int n = WorldField.GW * WorldField.GH;
            foreach (int g in new[] { Species.Rabbit, Species.Fish })
            {
                int c1 = 0, cw = 0; double tot = 0; float mx = 0;
                for (int i = 0; i < n; i++) { float k = Work.Count(L, g, i); tot += k; if (k >= 1) c1++; if (k > mx) mx = k; if (L.Wet(i)) cw++; }
                Console.WriteLine($"{Species.All[g].Name} 共{tot:F0}只 ≥1只格{c1} 最多{mx:F1} 水格{cw}");
            }
            foreach (var (sx, sy) in wd.Sites) { double r = 0, f = 0; int wet = 0; for (int y = sy - 20; y <= sy + 20; y++) for (int x = sx - 20; x <= sx + 20; x++) { if (!WorldField.InMap(x, y)) continue; int i = WorldField.Idx(x, y); r += Work.Count(L, Species.Rabbit, i); f += Work.Count(L, Species.Fish, i); if (L.Wet(i)) wet++; } Console.WriteLine($"址{sx},{sy} ±200m 兔{r:F0} 鱼{f:F0} 深水格{wet}"); }
        });
        T.Case("决策·猎捉：饿了的人手上有石片、记得有鹿、记得有兔的格：候选里有走近打、跑近打（快而费力）、隔着扔、去那格捉兔，各带物理算的把握", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Xianxia.Cognition.Minds(); var ws = new Xianxia.Volition.Wills(ms, 3);
            var a = WTH.Man(bs, 30.5f, 30.5f, 25, 1);
            var flake = w.Matter.Make(305, 305, (Comp.Mineral, 0.3f)); flake.Block = 1; flake.Edge = 2e-6f; flake.At = Where.Body; flake.Holder = a.Id;
            var deer = WTH.Beast(bs, Species.Deer, 33.5f, 30.5f, 80);
            var m = ms.Of(a); WTH.SeeBody(m, deer);
            m.Note(new Xianxia.Cognition.Fact { Of = Xianxia.Sense.Subject.Body, Id = deer.Id, Prop = "Kind", Value = Species.Deer, Tick = WTH.Tk, X = WTH.M(deer.X), Y = WTH.M(deer.Y), Clarity = 20 }, WTH.Tk);
            m.Note(new Xianxia.Cognition.Fact { Of = Xianxia.Sense.Subject.Body, Id = deer.Id, Prop = "Mass", Value = 80f, Tick = WTH.Tk, X = WTH.M(deer.X), Y = WTH.M(deer.Y), Clarity = 20 }, WTH.Tk);
            m.Note(new Xianxia.Cognition.Fact { Of = Xianxia.Sense.Subject.Body, Id = deer.Id, Prop = "Looks", Value = (int)Comp.Protein, Tick = WTH.Tk, X = WTH.M(deer.X), Y = WTH.M(deer.Y), Clarity = 20 }, WTH.Tk);
            int cell = WorldField.Idx(32, 30);
            m.Note(new Xianxia.Cognition.Fact { Of = Xianxia.Sense.Subject.Cell, Id = cell, Prop = "Rabbit", Value = 10f, Tick = WTH.Tk, X = 325, Y = 305, Clarity = 20 }, WTH.Tk);
            var wl = ws.Of(a); wl.World = w; wl.All = bs;
            var ps = Xianxia.Volition.Chain.Plans(wl, Xianxia.Volition.Goal.Eat, 2, 40, WTH.Tk);
            var walk = ps.FirstOrDefault(p => p.Kill && p.Acts.Any(x => x.Verb == Verb.Force) && p.Acts.All(x => x.Verb != Verb.Walk || x.V == 0));
            var run = ps.FirstOrDefault(p => p.Kill && p.Acts.Any(x => x.Verb == Verb.Walk && x.V > Verbs.WalkV));
            var hurl = ps.FirstOrDefault(p => p.Acts.Any(x => x.Verb == Verb.Throw));
            var cat = ps.FirstOrDefault(p => p.Acts.Any(x => x.Verb == Verb.Catch));
            T.True(walk != null && run != null && hurl != null && cat != null, $"四样都在候选里：{string.Join(" | ", ps.Select(p => string.Join(";", p.Acts.Take(2).Select(x => x.Verb.ToString()))))}");
            T.True(run.Sec < walk.Sec && run.Joules > walk.Joules, $"跑近：快 {run.Sec:F0}<{walk.Sec:F0} s、费力 {run.Joules:F0}>{walk.Joules:F0} J");
            T.True(hurl.P > 0 && hurl.P <= Work.HitP(1, Work.BodyR(80), 1), $"扔的把握 {hurl.P:F3}");
            T.True(cat.P > 0 && cat.P < 1 && cat.Get.Kg > 0 && cat.Get.Pro > 0, $"捉兔把握 {cat.P:F2}、到手 {cat.Get.Kg:F2} kg");
        });
    }
}
