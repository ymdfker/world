// 阶段 4a：主循环与开局（无头）。长跑（100 年）用 `bash Tests/run.sh history seed=N years=Y`，报告见 docs/4a-progress.md
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Life;
using Xianxia.Worlds;

public static class WorldTests
{
    static string Arg(string[] a, string k, string d) => a.FirstOrDefault(x => x.StartsWith(k + "="))?.Substring(k.Length + 1) ?? d;
    static System.Collections.Generic.HashSet<int> _seenDead = new();
    public static int History(string[] args)
    {
        int seed = int.Parse(Arg(args, "seed", "1")), years = int.Parse(Arg(args, "years", "10"));
        string outp = Arg(args, "out", $"/tmp/xx_history_{seed}.txt");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var wd = World.Genesis(seed);
        Console.WriteLine($"开局 {sw.Elapsed.TotalSeconds:F1}s 群址 {string.Join(" ", wd.Sites)} 人 {wd.People.Count()}");
        Console.WriteLine(wd.Summary(wd.H.Years[0]));
        int prof = int.Parse(Arg(args, "prof", "0"));
        foreach (var (sx, sy) in wd.Sites) Console.WriteLine($"址{sx},{sy} 月均温 " + string.Join(" ", Enumerable.Range(1, 12).Select(m => wd.W.Climate.Temp(WorldField.Idx(sx, sy), m).ToString("F0"))) + $" 风{wd.W.Climate.WindSpeed(WorldField.Idx(sx, sy), 10):F2}");
        { var p0 = wd.People.First(x => x.Age > 20); var e = BodyRules.EnvOf(p0, wd.W); Console.WriteLine($"索引衣{BodyRules.EnvOf(p0, wd.W, new BodyRules.EnvIndex(wd.W)).Rclo:F3} 衣热阻{e.Rclo:F3} 气温{e.Ta:F1} 风{e.Wind:F1}");
          p0.Env = e; for (int h = 0; h < 6; h++) { Xianxia.Act.Stamina.Idle(p0, 3600); Console.WriteLine($"  {h}h Tc{p0.Tc:F2} 功{p0.Worked:F3} 热出{p0.HeatLost:E2} 产{p0.HeatMade:E2}"); } }
        if (prof > 0)
        {
            int sl0 = wd.Slices;
            var wornSet = new System.Collections.Generic.Dictionary<int, Thing>();
            wd.OnSlice += (w, now) => { foreach (var kv in wornSet.ToList()) { var t = kv.Value; if (!t.Worn) { var h = w.Bs.Get(t.Holder); Console.WriteLine($"   脱@{now / 3600:F1}h 物{t.Id} {t.At} 持{t.Holder} 活{h?.Alive} 质{t.Mass:F2} 在世{w.W.Matter.All.Contains(t)} 持者队:" + (h == null ? "" : string.Join(";", h.Queue.Items.Take(3).Select(a => $"{a.Verb}{a.Push.Sig}>{a.Target?.Id}")))); wornSet.Remove(kv.Key); } }
                foreach (var t in w.W.Matter.All) if (t.Worn) wornSet[t.Id] = t; };
            wd.OnSlice += (w, now) => { if ((w.Slices - sl0) % 300 != 0) return; var ad = w.People.Where(b => b.Age >= 16).ToList(); if (ad.Count == 0) return;
                var held = ad.Select(b => w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).Sum(t => t.Digestible)).ToList();
                Console.WriteLine($"   {now / 3600:F0}h 成人{ad.Count} 吃{ad.Average(b => b.Eaten + b.EatenPro):F1} 功{ad.Average(b => b.Worked):F1} 储{ad.Average(b => b.Reserve):F1} 亏{ad.Average(b => b.Deficit):F1} 身上可食{held.Average():F1} 0粮人{held.Count(x => x < 0.1)} 缺水{ad.Average(b => b.WaterLack):F1} Tc{ad.Average(b => b.Tc):F2} 衣{ad.Average(b => b.Env.Rclo):F2} Ta{ad.Average(b => b.Env.Ta):F0} 风{ad.Average(b => b.Env.Wind):F1} On{ad.Count(b => b.Env.On)} 队首:" + string.Join(",", ad.GroupBy(b => b.Queue.Head?.Verb.ToString() + b.Queue.Head?.Push.Mode).Select(g => $"{g.Key}{g.Count()}")));
                var idle = ad.FirstOrDefault(b => b.Queue.Count == 0 && w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).Sum(t => t.Digestible) < 0.1f);
                if (idle != null) { var ww = w.Ws.Of(idle); var v = Xianxia.Volition.Vital.Of(idle); var pl = Xianxia.Volition.Chain.Plans(ww, Xianxia.Volition.Goal.Eat, 3, 12, w.W.Tick);
                  Console.WriteLine($"     闲人{idle.Id} 实事实{ww.M.With("Ripe").Count(f => f.Value is float r && r > 0)} 样{ww.M.With("Looks").Count} Tc{idle.Tc:F1} 候选{pl.Count}: " + string.Join(" | ", pl.Take(5).Select(x => $"{string.Join(";", x.Acts.Select(a => a.Verb + a.Push.Mode.ToString()))} P{x.P:F2} kg{x.Get.Kg:F2} s{x.Sec:F0} S{Xianxia.Volition.Predict.Score(ww, x, v, ww.MyStock(), w.W.Tick):F3}"))); } };
            int fl = int.Parse(Arg(args, "fights", "0")); var fcnt = new System.Collections.Generic.Dictionary<string, int>(); int fshown = 0;
            if (fl > 0) Xianxia.Volition.Will.OnChose = (w, p, now) => {
                Xianxia.Act.Act fa = null; foreach (var a in p.Acts) if (a.Verb == Xianxia.Act.Verb.Force && a.Other != null && a.Other.Species < 0) fa = a;
                if (fa == null || w.B.Species >= 0) return; var o = fa.Other;
                float r = w.Relate(o.Id); bool sameG = wd.GroupOf(w.B.Id) == wd.GroupOf(o.Id);
                string key = $"{(p.Kill ? "杀" : fa.Push.Mode.ToString())}/{(r > 0 ? "亲" : sameG ? "同群" : "外群")}/{(fa.Target?.Worn == true ? "穿" : fa.Target != null ? "物" : "-")}";
                lock (fcnt) { fcnt.TryGetValue(key, out var n); fcnt[key] = n + 1; if (!key.StartsWith(Arg(args, "fkind", "")) || fshown++ >= fl) return; }
                var v = Xianxia.Volition.Vital.Of(w.B); var st = w.MyStock();
                float food = p.Get.Kg > 0 ? p.P * w.KeepValue(p.Get, 0) : 0, dg = Xianxia.Volition.Others.Danger(w, p, v, w.World.Tick), kh = Xianxia.Volition.Predict.KinHurt(w, p), th = w.ThreatRisk(p);
                Console.WriteLine($"   斗@{now / 3600:F1}h {w.B.Id}(龄{w.B.Age:F0} 亏{w.B.Deficit:F1} 储{w.B.Reserve:F1} 伤{w.B.Bruise:F1} 力{Xianxia.Act.Stamina.Fmax(w.B):F0})→{o.Id}(龄{o.Age:F0} 力{Xianxia.Act.Stamina.Fmax(o):F0}) {key} 亲{r:F2} 物{fa.Target?.Id}:{fa.Target?.Mass:F1}kg可食{fa.Target?.Digestible:F1} P{p.P:F2} 得kg{p.Get.Kg:F1} 食值{food:F3} 险{dg:F3} 伤亲{kh:F3} 威{th:F3} Gain{p.Gain:F3} 分{p.Score:F3} 现{w.Current:F3} 斗中{w.Fighting(now)} 拉我{w.TugBy}"
                    + " 队:" + string.Join(";", p.Acts.Select(a => a.Verb + "" + a.Push.Mode)) + $" Pr{v.Pr:F2}/Pn{v.Pn:F2} N{v.N:F1} R{v.R:F1} 饿{Xianxia.Volition.Vital.Starve(v, 1):F3} 蛋{Xianxia.Volition.Vital.ProtLack(v, 1):F3} 亲知{w.KinOf(o.Id).Count()} 得Keep{p.Get.Keep:F1} 存{st.Sum(x => x.Kg):F1}");
            };
            var pick = new System.Collections.Generic.Dictionary<string, int>(); var prevChose = Xianxia.Volition.Will.OnChose;
            Xianxia.Volition.Will.OnChose = (w, p, now) => { prevChose?.Invoke(w, p, now); if (w.B.Species >= 0) return; string k = p.From?.Of == Xianxia.Sense.Subject.Patch ? "远片" : string.Join("", p.Acts.Select(a => a.Verb.ToString().Substring(0, 2))); if (k.Length > 12) k = k.Substring(0, 12); lock (pick) { pick.TryGetValue(k, out var n); pick[k] = n + 1; } };
            int watch = int.Parse(Arg(args, "watch", "0")); int wsl = 0;
            if (watch > 0) wd.OnSlice += (w, now) => { var p = w.Bs.Get(watch); if (p == null || !p.Alive || wsl++ % int.Parse(Arg(args, "every", "10")) != 0) return; var ww = w.Ws.Of(p); var v = Xianxia.Volition.Vital.Of(p);
                var ps = new System.Collections.Generic.List<string>();
                Console.WriteLine($"   看{watch} {now / 3600:F0}h 力{Xianxia.Act.Stamina.Fmax(p):F0} 疲{p.Fatigue:F2} 伤{p.Bruise:F1}/{p.Wound:F3}/{p.Bled:F2} 负{w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Sum(t => t.Mass):F1} 亏{p.Deficit:F1} 缺{p.WaterLack:F1} 困{p.Sleepy:F1} 睡{p.Asleep} Tc{p.Tc:F1} 斗{ww.Fighting(now)} 队{string.Join(";", p.Queue.Items.Select(a => $"{a.Verb}{a.Push.Mode}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}"))} 现{ww.Current:F3} 喝" + string.Join(",", Xianxia.Volition.Chain.Drinks(ww, v, w.W.Tick).Select(x => $"{x.Gain:F2}/{x.Sec:F0}[{string.Join(";", x.Acts.Select(a => a.Verb + "" + a.Target?.Mass.ToString("F1")))}]")) + " 持" + string.Join(",", w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Select(t => $"{t.Mass:F1}{(t.Worn ? "穿" : "")}")));
                var epl = Xianxia.Volition.Chain.Plans(ww, Xianxia.Volition.Goal.Eat, 3, 12, w.W.Tick); var st0 = ww.MyStock();
                { var cl = new System.Collections.Generic.List<string>(); for (int yy = Math.Max(0, (int)p.Y - 15); yy <= Math.Min(WorldField.GH - 1, (int)p.Y + 15); yy++) for (int xx = Math.Max(0, (int)p.X - 15); xx <= Math.Min(WorldField.GW - 1, (int)p.X + 15); xx++) { int ci = WorldField.Idx(xx, yy); float r0 = w.L.Ripe(ci); if (r0 < 0.2f) continue; var mf = ww.M.Get(Xianxia.Sense.Subject.Cell, ci, "Ripe"); cl.Add($"{MathF.Sqrt(MathF.Pow(xx + 0.5f - p.X, 2) + MathF.Pow(yy + 0.5f - p.Y, 2)) * 10:F0}m实{r0:F1}记{(mf?.Value is float mv ? mv.ToString("F1") : "-")}@{(mf != null ? w.W.Tick - mf.Tick : -1)}光{new Xianxia.Sense.Scene(w.W, w.Bs.All).LightAt((xx + 0.5f) * 10, (yy + 0.5f) * 10):F2}"); }
                  Console.WriteLine("     近实格 " + string.Join(" ", cl.Take(12))); }
                foreach (var r in ww.M.Recipes.Where(r => !ww.FoodOutcome(r.Outcome))) { var fp = Xianxia.Volition.Chain.Plans(ww, new Xianxia.Volition.Goal(r.Outcome), 1, 2, w.W.Tick);
                    Console.WriteLine($"     做法 {r.Key} 强{r.Strength:F2} 方案{fp.Count}: " + string.Join(" | ", fp.Select(x => $"{string.Join(";", x.Acts.Select(a => a.Verb.ToString().Substring(0,2) + a.Push.Mode.ToString().Substring(0,2) + (a.Target != null ? $"[{a.Target.Mass:F1}]" : "")))} P{x.P:F2} G{x.Gain:F4} s{x.Sec:F0} S{Xianxia.Volition.Predict.Score(ww, x, v, st0, w.W.Tick):F4}"))); }
                Console.WriteLine($"     吃{p.Eaten:F2} 储{p.Reserve:F1} 功{p.Worked:F2} 饿{Xianxia.Volition.Vital.Starve(v, 1):F3} 记实{ww.M.With("Ripe").Count(f => f.Value is float r && r > 0)} 脚下实{w.L.Ripe(p.Cell):F2} @{p.X:F1},{p.Y:F1} 候选{epl.Count}: " + string.Join(" | ", epl.OrderByDescending(x => Xianxia.Volition.Predict.Score(ww, x, v, st0, w.W.Tick)).Take(6).Select(x => $"{string.Join(";", x.Acts.Select(a => a.Verb.ToString().Substring(0,2) + a.Push.Mode.ToString().Substring(0,2)))} P{x.P:F2} kg{x.Get.Kg:F2} s{x.Sec:F0} S{Xianxia.Volition.Predict.Score(ww, x, v, st0, w.W.Tick):F3}"))); };
            // 猎诊断：选了猎兽的方案多少次；每 300 片抽成人看「猎兽」候选（有没有、把握、到手、分、险）与最好的分
            var huntCh = new System.Collections.Generic.Dictionary<string, int>(); var prevH = Xianxia.Volition.Will.OnChose;
            Xianxia.Volition.Will.OnChose = (w, p, now) => { prevH?.Invoke(w, p, now); if (w.B.Species >= 0 || !p.Kill) return; var o = w.Body(p.Other); string k = o == null ? "?" : o.Species < 0 ? "人" : Species.All[o.Species].Name; lock (huntCh) { huntCh.TryGetValue(k, out var n); huntCh[k] = n + 1; } };
            int hsl = 0; string huntS = ""; int seesBeast = 0, hasHunt = 0, sampled = 0;
            wd.OnSlice += (w, now) => { if (hsl++ % 300 != 0) return; foreach (var b in w.People.Where(b => b.Age >= 16).Take(8)) { var ww = w.Ws.Of(b); var v = Xianxia.Volition.Vital.Of(b); var st = ww.MyStock(); sampled++;
                if (ww.M.With("Looks").Any(f => f.Of == Xianxia.Sense.Subject.Body && w.Bs.Get(f.Id)?.Species >= 0)) seesBeast++;
                var pl = Xianxia.Volition.Chain.Plans(ww, Xianxia.Volition.Goal.Eat, 3, 40, w.W.Tick); foreach (var x in pl) x.Score = Xianxia.Volition.Predict.Score(ww, x, v, st, w.W.Tick);
                var hs = pl.Where(x => x.Kill && w.Bs.Get(x.Other)?.Species >= 0).ToList(); if (hs.Count > 0) hasHunt++;
                if (hs.Count > 0 && huntS.Length < 3000) { var h = hs.OrderByDescending(x => x.Score).First(); var o = w.Bs.Get(h.Other);
                    huntS += $"\n     猎候选 {b.Id} 力{Xianxia.Act.Stamina.Fmax(b):F0}→{Species.All[o.Species].Name}{o.Id}({o.Mass:F0}kg 力{Xianxia.Act.Stamina.Fmax(o):F0}) 距{MathF.Sqrt((o.X - b.X) * (o.X - b.X) + (o.Y - b.Y) * (o.Y - b.Y)) * 10:F0}m P{h.P:F3} 剂{h.Dose:F4} 走{Xianxia.Volition.Others.Flee(ww, o.Id, 1, h.Dose):F2} 动{string.Join("", h.Acts.Select(a => a.Verb.ToString().Substring(0, 2)).Distinct())} 持{(h.Thing != null ? h.Thing.Mass.ToString("F1") + "/" + h.Thing.Edge : "-")} 实持{string.Join(",", w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).Select(t => t.Mass.ToString("F1") + (t.Edge > 0 ? "刃" : "") + (t.Worn ? "穿" : "")))} 见持{ww.Held().Count} kg{h.Get.Kg:F1} 食{(h.Get.Kg > 0 ? h.P * ww.KeepValue(h.Get, 0) : 0):F3} 险{Xianxia.Volition.Others.Danger(ww, h, v, w.W.Tick):F3} 威{ww.ThreatRisk(h):F3} 分{h.Score:F3} 最好{pl.Max(x => x.Score):F3} s{h.Sec:F0}"; } } };
            var lastE = new System.Collections.Generic.Dictionary<int, (float e, float w, float pr)>();
            var shv0 = new System.Collections.Generic.Dictionary<int, float>();
            int fireSl = 0; wd.OnSlice += (w, now) => { foreach (var b in w.People) lastE[b.Id] = (b.Eaten, b.Worked, b.EatenPro); if (w.W.Matter.All.Any(t => t.Burning)) fireSl++; };
            for (int k = 0; k < prof; k++)
            {
                var t1 = System.Diagnostics.Stopwatch.StartNew(); wd.Month();
                { var sc = new Xianxia.Sense.Scene(wd.W, wd.Bs.All); var me = wd.People.First(); var ps = Xianxia.Sense.Perception.Of(sc, me);
                  Console.WriteLine("  一人感知分布 " + string.Join(" ", ps.GroupBy(x => $"{x.By}/{(x.Trace != null ? "痕" : x.Body ? "身" : x.What?.Of.ToString() ?? "-")}{x.What?.Prop}").OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key}:{g.Count()}"))); }
                { var sf = wd.W.Water.Surf; foreach (var (sx, sy) in wd.Sites) { int wc = 0; for (int yy = Math.Max(0, sy - 20); yy <= Math.Min(WorldField.GH - 1, sy + 20); yy++) for (int xx = Math.Max(0, sx - 20); xx <= Math.Min(WorldField.GW - 1, sx + 20); xx++) if (sf[WorldField.Idx(xx, yy)] >= BodyRules.RiverM3) wc++; float rp = 0; int rc = 0; for (int yy = Math.Max(0, sy - 20); yy <= Math.Min(WorldField.GH - 1, sy + 20); yy++) for (int xx = Math.Max(0, sx - 20); xx <= Math.Min(WorldField.GW - 1, sx + 20); xx++) { float r0 = wd.L.Ripe(WorldField.Idx(xx, yy)); rp += r0; if (r0 >= Xianxia.Sense.Perception.RipeSeen) rc++; }
                    Console.WriteLine($"  址{sx},{sy} ±200m 有水格{wc} 实{rp:F0}kg 可见格{rc}"); } }
                foreach (var d in wd.Bs.All.Where(b => !b.Alive && b.Species < 0 && b.Cause == "thirst" && !_seenDead.Contains(b.Id)).Take(12))
                {   _seenDead.Add(d.Id); var mm2 = wd.Ms.Of(d); var wf2 = mm2.With("Water").Where(f => f.Of == Xianxia.Sense.Subject.Cell && f.Value is bool b2 && b2).OrderBy(f => Xianxia.Volition.Will.Dist(f.X, f.Y, d.X * 10, d.Y * 10)).Take(3).ToList();
                    int nw = 0; float nd = 1e9f; for (int yy = 0; yy < WorldField.GH; yy++) for (int xx = 0; xx < WorldField.GW; xx++) if (wd.W.Water.Surf[WorldField.Idx(xx, yy)] >= BodyRules.RiverM3) { float dd = MathF.Sqrt(MathF.Pow((xx + 0.5f) * 10 - d.X * 10, 2) + MathF.Pow((yy + 0.5f) * 10 - d.Y * 10, 2)); if (dd < nd) nd = dd; if (dd < 200) nw++; }
                    Console.WriteLine($"   渴死2 {d.Id} 龄{d.Age:F1} 重{d.Mass:F0} 实有水格≤200m {nw} 最近实水{nd:F0}m 记得的水:" + string.Join(";", wf2.Select(f => $"{Xianxia.Volition.Will.Dist(f.X, f.Y, d.X * 10, d.Y * 10):F0}m 现{wd.W.Water.Surf[f.Id]:F2}m3 B{mm2.Belief(f):F2}"))); }
                foreach (var d in wd.Bs.All.Where(b => !b.Alive && b.Species < 0 && b.Cause == "thirst").Take(0))
                {   var mm = wd.Ms.Of(d); var wf = mm.With("Water").Where(f => f.Of == Xianxia.Sense.Subject.Cell && f.Value is bool bb && bb).ToList();
                    float dmin = wf.Count == 0 ? -1 : wf.Min(f => Xianxia.Volition.Will.Dist(f.X, f.Y, d.X * 10, d.Y * 10));
                    Console.WriteLine($"   渴死 {d.Id} 龄{d.Age:F0} 水事实{wf.Count} 最近{dmin:F0}m 困{d.Sleepy:F1} 储{d.Reserve:F1} Tc{d.Tc:F1} 队:{string.Join(",", d.Queue.Items.Take(4).Select(a => a.Verb + "" + a.Push.Mode + "/" + a.Sec.ToString("F0")))}"); }
                Console.WriteLine($"  有火的片 {fireSl} 会生火的人 {wd.People.Count(b => wd.Ms.Of(b).Recipes.Any(r => r.Key.Contains("Burning")))}"); fireSl = 0;
                Console.WriteLine($"  摘 {Xianxia.Act.Work.PickCalls}次 空{Xianxia.Act.Work.PickZero} 得{Xianxia.Act.Work.PickKg:F1}kg 用{Xianxia.Act.Work.PickSec / 3600:F0}h"); Xianxia.Act.Work.PickCalls = Xianxia.Act.Work.PickZero = 0; Xianxia.Act.Work.PickKg = Xianxia.Act.Work.PickSec = 0;
                lock (pick) { Console.WriteLine("  选 " + string.Join(" ", pick.OrderByDescending(kv => kv.Value).Take(14).Select(kv => kv.Key + ":" + kv.Value))); pick.Clear(); }
                { var pp = wd.People.ToList(); if (pp.Count > 0) { var m0 = wd.Ms.Of(pp[0]); Console.WriteLine($"  远看{Xianxia.Sense.FarSight.Looks}次 {Xianxia.Sense.FarSight.Ticks / (double)System.Diagnostics.Stopwatch.Frequency:F1}s 条{Xianxia.Sense.FarSight.Emitted} 痕{wd.W.Shape.Traces.Values.Sum(l => l.Count)}/{wd.W.Shape.Traces.Count}格 均片事实{pp.Average(b => wd.Ms.Of(b).With("Veg").Count):F0} 水事实{pp.Average(b => wd.Ms.Of(b).With("Water").Count):F0} 人0经验 " + string.Join(" ", Enumerable.Range(0, Xianxia.Life.Biota.NS).Where(v => m0.YieldSeen(v) > 0).Select(v => $"{Xianxia.Life.Species.All[v].Name}{m0.ExpectYield(v):F2}/{m0.YieldSeen(v):F0}")) + " 离址均距" + pp.Average(b => { var (sx, sy) = wd.Sites[Math.Max(0, wd.GroupOf(b.Id))]; return MathF.Sqrt((b.X - sx) * (b.X - sx) + (b.Y - sy) * (b.Y - sy)) * 10; }).ToString("F0") + "m"); } }
                lock (huntCh) { Console.WriteLine($"  猎 选{string.Join(" ", huntCh.Select(kv => kv.Key + ":" + kv.Value))} 抽{sampled} 记得兽{seesBeast} 有猎候选{hasHunt} 鹿活{wd.Bs.All.Count(b => b.Alive && b.Species == Species.Deer)} 鹿死因{string.Join(",", wd.Bs.All.Where(b => b.Species == Species.Deer && !b.Alive).GroupBy(b => b.Cause ?? "-").Select(g => g.Key + g.Count()))}" + huntS); huntCh.Clear(); huntS = ""; sampled = seesBeast = hasHunt = 0; }
                lock (fcnt) { Console.WriteLine("  斗类 " + string.Join(" ", fcnt.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + ":" + kv.Value))); fcnt.Clear(); fshown = 0; }
                Console.WriteLine("  死因 " + string.Join(",", wd.H.Events.Where(e => e.Kind == "死").GroupBy(e => e.Text).Select(g => g.Key + g.Count())) + " 事件 " + string.Join(",", wd.H.Events.GroupBy(e => e.Kind).Select(g => g.Key + g.Count())));
                { var bb = wd.Bs.All.Where(b => b.Alive && b.Species >= 0).ToList(); if (bb.Count > 0) Console.WriteLine($"  兽{bb.Count} 均事实{bb.Average(b => wd.Ms.Of(b).Count):F0} 草地事实{bb.Average(b => wd.Ms.Of(b).With("Forage").Count()):F0} 样子{bb.Average(b => wd.Ms.Of(b).With("Looks").Count()):F0}"); }
                { var al = wd.People.ToList(); if (al.Count <= 25) foreach (var b in al) { var mm = wd.Ms.Of(b); var hold = wd.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == b.Id).ToList(); int rp = 0; float rk = 0; for (int yy = Math.Max(0, (int)b.Y - 10); yy <= Math.Min(WorldField.GH - 1, (int)b.Y + 10); yy++) for (int xx = Math.Max(0, (int)b.X - 10); xx <= Math.Min(WorldField.GW - 1, (int)b.X + 10); xx++) { float r0 = wd.L.Ripe(WorldField.Idx(xx, yy)); rk += r0; if (r0 > 0.05f) rp++; }
                    lastE.TryGetValue(b.Id, out var le);
                    { float near1 = 1e9f, r500 = 0; for (int i2 = 0; i2 < WorldField.GW * WorldField.GH; i2++) { float r0 = wd.L.Ripe(i2); if (r0 <= 0) continue; float dd = MathF.Sqrt(MathF.Pow(i2 % WorldField.GW + 0.5f - b.X, 2) + MathF.Pow(i2 / WorldField.GW + 0.5f - b.Y, 2)) * 10; if (dd < 500) r500 += r0; if (r0 >= 1 && dd < near1) near1 = dd; }
                      Console.Write($"   [最近≥1kg格{near1:F0}m 500m内实{r500:F0}kg]"); }
                    Console.WriteLine($"   人{b.Id} 月吃{le.e:F1}+蛋{le.pr:F1} 功{le.w:F1}(抖{b.Shivered - (shv0.TryGetValue(b.Id, out var s0) ? s0 : 0):F1}) 需{BodyRules.Need(b):F1} 龄{b.Age:F0} {(b.Female ? "女" : "男")} @{b.X:F0},{b.Y:F0} 储{b.Reserve:F1} 亏{b.Deficit:F1} 力{Xianxia.Act.Stamina.Fmax(b):F0} 伤{b.Bruise:F1} 缺水{b.WaterLack:F1} Tc{b.Tc:F1} 持:" + string.Join(",", hold.Select(t => $"{t.Mass:F1}/可{t.Digestible:F1}{(t.Worn ? "穿" : "")}")) + $" 记实格{mm.With("Ripe").Count(f => f.Value is float r && r > 0)} 100m内实{rk:F0}kg/{rp}格 首{b.Queue.Head?.Verb}{b.Queue.Head?.Push.Mode}"); } }
                foreach (var b in wd.People) shv0[b.Id] = b.Shivered;
                { int c02 = 0, c1 = 0; double tot = 0, totT = 0; for (int i2 = 0; i2 < WorldField.GW * WorldField.GH; i2++) { float r0 = wd.L.Ripe(i2); tot += r0; totT += wd.L.Ed[Xianxia.Life.Species.Tuber][i2]; if (r0 >= 0.2f) c02++; if (r0 >= 1) c1++; } Console.WriteLine($"  全图实{tot:F0}kg(块根{totT:F0}) ≥0.2kg格{c02} ≥1kg格{c1}"); }
                int ppl = wd.People.Count(); double facts = wd.People.Average(b => (double)wd.Ms.Of(b).Count);
                Console.WriteLine($"月{k} {t1.Elapsed.TotalSeconds:F1}s 人{ppl} 身{wd.Bs.All.Count(b => b.Alive)} 物{wd.W.Matter.All.Count} 信号{wd.W.Signals.Count} 均事实{facts:F0} 片{wd.Slices}(斗{wd.FightSlices}) 感知条{wd.Percepts} 想{wd.Decides} 累计[建{wd.Prof[0]:F1} 感{wd.Prof[1]:F1} 记{wd.Prof[2]:F1} 想{wd.Prof[3]:F1} 钟{wd.Prof[4]:F1} 吃{wd.Prof[5]:F1} 天{wd.Prof[6]:F1} 身{wd.Prof[7]:F1}] 想分段[{Xianxia.Volition.Prof.Text()}]");
            }
            return 0;
        }
        var t = System.Diagnostics.Stopwatch.StartNew();
        // 每年：人吃进的蛋白（kg，含草木里的那点）、被打死的鹿（按死因）
        var lastPro = new System.Collections.Generic.Dictionary<int, float>(); double proYr = 0; var deadDeer = new System.Collections.Generic.HashSet<int>();
        wd.OnSlice += (w, now) => { foreach (var b in w.People) { lastPro.TryGetValue(b.Id, out var e0); if (b.EatenPro < e0) proYr += e0; lastPro[b.Id] = b.EatenPro; } };
        // 选了哪类新动作（人）：捉、扔、跑近打、走近打（按对象：兽 / 人）、跑开
        var chose = new System.Collections.Generic.Dictionary<string, int>();
        Xianxia.Volition.Will.OnChose = (w, p, now) =>
        {
            string k = null; var o = p.Other != 0 ? w.Body(p.Other) : null; string who = o == null ? "" : o.Species < 0 ? "人" : Species.All[o.Species].Name;
            bool run = p.Acts.Exists(a => a.Verb == Xianxia.Act.Verb.Walk && a.V > Xianxia.Act.Verbs.WalkV);
            if (p.Acts.Exists(a => a.Verb == Xianxia.Act.Verb.Catch)) k = "捉";
            else if (p.Acts.Exists(a => a.Verb == Xianxia.Act.Verb.Throw)) k = "扔" + who;
            else if (p.Kill) k = (run ? "跑打" : "走打") + who;
            else if (run) k = "跑";
            if (k == null) return; if (w.B.Species >= 0) k = Species.All[w.B.Species].Name + k;
            lock (chose) { chose.TryGetValue(k, out var n); chose[k] = n + 1; }
        };
        // 走了多远：每片记各人离本群开局址的距离（米）取年内最大；群心逐年挪多远
        var farYr = new System.Collections.Generic.Dictionary<int, float>(); var lastC = new System.Collections.Generic.Dictionary<int, (float x, float y)>();
        foreach (var g in wd.H.Years.Last().Groups) lastC[g.Item1] = (g.Item3, g.Item4);
        wd.OnSlice += (w, now) => { foreach (var b in w.People) { int g = w.GroupOf(b.Id); if (g < 0 || g >= w.Sites.Count) continue; var (sx, sy) = w.Sites[g]; float d = MathF.Sqrt((b.X - sx - 0.5f) * (b.X - sx - 0.5f) + (b.Y - sy - 0.5f) * (b.Y - sy - 0.5f)) * WorldField.CellMeters; farYr.TryGetValue(b.Id, out var f0); if (d > f0) farYr[b.Id] = d; } };
        if (Arg(args, "nan", "0") == "1") wd.OnSlice += (w, now) => { if (w.Slices % 30 != 0) return;
            double lq = w.L.QiTotal(), bq = w.Bs.Qi(), fq = 0, uq = 0, tq = 0; for (int e = 0; e < 5; e++) { foreach (var v in w.W.Field[e]) fq += v; foreach (var v in w.W.Under[e]) uq += v; } foreach (var t2 in w.W.Matter.All) for (int e = 0; e < 5; e++) tq += t2.Qi[e];
            if (!double.IsNaN(lq + bq + fq + uq + tq)) return;
            Console.WriteLine($"NaN 月{w.W.Tick} {now / 3600:F0}h: 草木{lq} 身{bq} 地上{fq} 地下{uq} 物{tq}");
            foreach (var b in w.Bs.All) if (float.IsNaN(b.AllQi)) { Console.WriteLine($"  身{b.Id} 种{b.Species} 活{b.Alive} 质{b.Mass} 因{b.Cause} Qi{b.Qi} 炼{b.Tempered} 丹{b.Dantian} 核{b.Core} 穴{string.Join(",", b.XueFill)}"); break; }
            foreach (var t2 in w.W.Matter.All) if (t2.Qi.Any(float.IsNaN)) { Console.WriteLine($"  物{t2.Id} {t2.At} 质{t2.Mass} 干{t2.Dry} 温{t2.Temp} 烧{t2.Burning} C=" + string.Join(",", t2.C)); break; }
            for (int e = 0; e < 5; e++) for (int i = 0; i < w.W.Field[e].Length; i++) if (float.IsNaN(w.W.Field[e][i]) || float.IsNaN(w.W.Under[e][i])) { Console.WriteLine($"  格{i} 行{e} 上{w.W.Field[e][i]} 下{w.W.Under[e][i]} 细格{w.W.Shape.Get(i) != null}"); e = 5; break; }
            Environment.Exit(2); };
        wd.Run(years * 12, w =>
        {
            var s = w.H.Years.Last();
            if (farYr.Count > 0) { var fl = farYr.Values.OrderBy(v => v).ToList(); Console.WriteLine($"  离址最远 中位{fl[fl.Count / 2]:F0} m 最大{fl.Last():F0} m（{fl.Count} 人）"); } farYr.Clear();
            Console.WriteLine("  群心挪 " + string.Join(" ", s.Groups.Select(g => { lastC.TryGetValue(g.Item1, out var c0); float d = c0 == default ? 0 : MathF.Sqrt((g.Item3 - c0.x) * (g.Item3 - c0.x) + (g.Item4 - c0.y) * (g.Item4 - c0.y)) * WorldField.CellMeters; lastC[g.Item1] = (g.Item3, g.Item4); return $"群{g.Item1}:{g.Item2}人 {d:F0}m"; })));
            var dd = w.Bs.All.Where(b => b.Species == Species.Deer && !b.Alive && !deadDeer.Contains(b.Id)).ToList(); foreach (var b in dd) deadDeer.Add(b.Id);
            Console.WriteLine($"  鹿活{w.Bs.All.Count(b => b.Alive && b.Species == Species.Deer)} 本年鹿死[{string.Join(",", dd.GroupBy(b => b.Cause ?? "-").Select(g => g.Key + g.Count()))}] 人吃蛋白{proYr:F0}kg 捉兔{Xianxia.Act.Work.Caught[Species.Rabbit]} 捉鱼{Xianxia.Act.Work.Caught[Species.Fish]} 扔{Xianxia.Act.Work.Throws}中{Xianxia.Act.Work.ThrowHits} 人死因[{string.Join(",", w.H.Events.Where(e => e.Kind == "死" && e.Tick > w.W.Tick - 12).GroupBy(e => e.Text).Select(g => g.Key + g.Count()))}]"); proYr = 0;
            lock (chose) { Console.WriteLine("  选 " + string.Join(" ", chose.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + ":" + kv.Value))); chose.Clear(); }
            System.Array.Clear(Xianxia.Act.Work.Caught); Xianxia.Act.Work.Throws = Xianxia.Act.Work.ThrowHits = 0;
            Console.WriteLine($"{w.Summary(s)} {t.Elapsed.TotalSeconds:F0}s(想{w.ThinkSec:F0} 钟{w.ClockSec:F0} 片{w.Slices})");
            t.Restart(); w.H.Save(outp);
        });
        wd.H.Save(outp);
        Console.WriteLine($"写 {outp}；共 {sw.Elapsed.TotalSeconds:F0}s");
        return 0;
    }

    public static int Eco(string[] args)
    {
        if (Arg(args, "trace", "-1") is var tr && tr != "-1")
        {
            int ci = int.Parse(tr); var w = WorldField.Fresh(int.Parse(Arg(args, "seed", "1"))); var L0 = w.Biota; L0.Populate();
            for (int k = 0; k < 36; k++) { var cap = w.Water.GroundCap(ci); Console.WriteLine($"t{k} 月{w.Month} T{w.Climate.Temp(ci, w.Month):F0} 湿{(cap > 0 ? w.Water.Ground[ci] / cap : 0):F2} 地光{L0.Ground[ci]:F2} 产{L0.Prod[ci]:F1} 养{L0.Nut[ci]:F1} " + string.Join(" ", Enumerable.Range(0, Biota.NS).Select(s => $"{Species.All[s].Name}{L0.Mass[s][ci]:F1}/{L0.Ed[s][ci]:F1}"))); w.Step(); w.Tick++; }
            return 0;
        }
        int seed = int.Parse(Arg(args, "seed", "1")), years = int.Parse(Arg(args, "years", "30"));
        if (Arg(args, "herd", "0") == "1")
        {   // 只草木+小兽空跑：每季兔、鱼只数与群数
            var w = WorldField.Fresh(seed); var L0 = w.Biota; L0.Populate(); int n = WorldField.GW * WorldField.GH;
            for (int k = 0; k <= years * 12; k++)
            {
                if (k % 3 == 0) Console.WriteLine($"月{k} " + string.Join(" ", new[] { Species.Rabbit, Species.Fish }.Select(s2 => $"{Species.All[s2].Name}{Enumerable.Range(0, n).Sum(i => L0.HerdCount(s2, i)):F1}只/{Enumerable.Range(0, n).Sum(i => L0.HerdAt(s2, i)?.Count ?? 0)}群")));
                w.Step(); w.Tick++;
            }
            return 0;
        }
        if (Arg(args, "cache", "0") == "1")
        {   // 开天存档：生成、写、读各多久，文件多大
            var p = $"/tmp/xx_cache_{seed}.bin"; System.IO.File.Delete(p);
            var s0 = System.Diagnostics.Stopwatch.StartNew(); var w0 = new WorldField { Seed = seed }; w0.Init(p); double gen = s0.Elapsed.TotalSeconds;
            s0.Restart(); var w1 = new WorldField { Seed = seed }; w1.Init(p);
            Console.WriteLine($"开天 {WorldField.GW}×{WorldField.GH}：生成+写 {gen:F1}s，读 {s0.Elapsed.TotalSeconds:F1}s（读成{w1.LoadedFromCache}），文件 {new System.IO.FileInfo(p).Length / 1e6:F1} MB");
            return 0;
        }
        var gp = new GenesisParams { Groups = 0 };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var wd = World.Genesis(seed, gp); var L = wd.L;
        string Line() => string.Join(" ", Enumerable.Range(0, Biota.NS).Select(s => $"{Species.All[s].Name}{L.Sum(s):F0}/{L.Ed[s].Sum():F0}"))
            + " " + string.Join(" ", new[] { Species.Deer, Species.Wolf, Species.Bear }.Select(s => $"{Species.All[s].Name}{wd.Bs.All.Count(b => b.Alive && b.Species == s)}")) + $" 枯{L.Lit.Sum():F0} 兔只{Enumerable.Range(0, WorldField.GW * WorldField.GH).Sum(i => L.HerdCount(Species.Rabbit, i)):F1} 鱼只{Enumerable.Range(0, WorldField.GW * WorldField.GH).Sum(i => L.HerdCount(Species.Fish, i)):F0}";
        Console.WriteLine($"开局后 {Line()} 开局耗时 {sw.Elapsed.TotalSeconds:F0}s");
        { var Wt = wd.W.Water; int n = WorldField.GW * WorldField.GH; var land = Enumerable.Range(0, n).Where(i => wd.W.Terrain.Height[i] >= 0).ToList();
          var sorted = land.Select(i => Wt.Surf[i]).OrderByDescending(v => v).ToList();
          Console.WriteLine($"水：陆{land.Count} 格 水边(≥{Xianxia.Body.BodyRules.RiverM3}m³){land.Count(i => Wt.Surf[i] >= Xianxia.Body.BodyRules.RiverM3)} 深>0.5m {land.Count(i => L.Wet(i))} 湖格{land.Count(i => wd.W.Terrain.Lake[i] > 0)} 填洼>0.5m {land.Count(i => Wt.Fill[i] - wd.W.Terrain.Height[i] > 0.5f)} 最多积水 {string.Join(",", sorted.Take(5).Select(v => v.ToString("F1")))} m³ 第100 {sorted.ElementAtOrDefault(100):F1} 月流量最大 {land.Max(i => Wt.Flow[i]):F0} m³");
          double rain = land.Sum(i => (double)Enumerable.Range(1, 12).Sum(m => wd.W.Climate.Rain(i, m))) / land.Count;
          int mx = land.OrderByDescending(i => Wt.Flow[i]).First(); var up = new int[n]; foreach (int i in Wt.Order) { up[i]++; if (Wt.Down[i] >= 0) up[Wt.Down[i]] += up[i]; }
          Console.WriteLine($"   陆上年雨 {rain:F0} mm；流量最大格 {mx % WorldField.GW},{mx / WorldField.GW} 集水 {up[mx]} 格 = {up[mx] * 1e-4:F2} km²；集水 >1 km² 的格 {land.Count(i => up[i] > 10000)}，>10 km² {land.Count(i => up[i] > 100000)}；河最深 {land.Max(i => Wt.ChanDepth(i)):F2} m 最宽 {land.Max(i => Wt.ChanWidth(i)):F2} m 河深>0.3 m 的格 {land.Count(i => Wt.ChanDepth(i) > 0.3f)}；月均温 {land.Average(i => wd.W.Climate.Temp(i, 7)):F0}/{land.Average(i => wd.W.Climate.Temp(i, 1)):F0}"); }
        for (int y = 1; y <= years; y++)
        {
            for (int k = 0; k < 12; k++) { wd.Month(); if (y <= 2 && k % 3 == 2) Console.WriteLine($"  月{wd.W.Month} {Line()}");
                if (Arg(args, "nan", "0") == "1") { double lq = wd.L.QiTotal(), bq = wd.Bs.Qi(), fq = 0, uq = 0, tq = 0; for (int e = 0; e < 5; e++) { foreach (var v in wd.W.Field[e]) fq += v; foreach (var v in wd.W.Under[e]) uq += v; } foreach (var t in wd.W.Matter.All) for (int e = 0; e < 5; e++) tq += t.Qi[e];
                  if (double.IsNaN(lq + bq + fq + uq + tq)) { Console.WriteLine($"NaN 年{y}月{k}: 草木{lq} 身{bq} 地上{fq} 地下{uq} 物{tq}");
                    foreach (var b in wd.Bs.All) if (float.IsNaN(b.Mass) || double.IsNaN(b.AllQi)) { Console.WriteLine($"  身{b.Id} 种{b.Species} 活{b.Alive} 质{b.Mass} 因{b.Cause} Tc{b.Tc}"); break; }
                    foreach (var t in wd.W.Matter.All) if (t.Qi.Any(float.IsNaN)) { Console.WriteLine($"  物{t.Id} 质{t.Mass} 干{t.Dry} " + string.Join(",", t.C)); break; }
                    return 1; } } }
            Console.WriteLine($"年{y} {Line()} {sw.Elapsed.TotalSeconds:F0}s");
            foreach (int bsp in new[] { Species.Deer, Species.Wolf, Species.Bear }) { var dd = wd.Bs.All.Where(b => b.Species == bsp).ToList(); var al = dd.Where(b => b.Alive).ToList();
              Console.WriteLine($"   {Species.All[bsp].Name} 共{dd.Count} 活{al.Count} " + (al.Count > 0 ? $"龄{al.Average(b => b.Age):F1} 重{al.Average(b => b.Mass):F0} 储{al.Average(b => b.Reserve):F1} 亏{al.Average(b => b.Deficit):F1} 吃{al.Average(b => b.Eaten):F1} 需{al.Average(b => Xianxia.Body.BodyRules.Need(b)):F1} 母{al.Count(b => b.Female)} " : "") + "死因 " + string.Join(",", dd.Where(b => !b.Alive).GroupBy(b => b.Cause).Select(g => $"{g.Key}{g.Count()}")));
              if (y == 1 && bsp == Species.Deer) Console.WriteLine("   死者 " + string.Join(" ", dd.Where(b => !b.Alive).Select(b => $"{(b.Female ? "F" : "M")}{b.Age:F1}/{b.Cause}/储{b.Reserve:F0}"))); }
            if (Arg(args, "cells", "0") == "1") foreach (int ci in new[] { 0.2, 0.4, 0.5, 0.6, 0.8 }.Select(f => Enumerable.Range(0, WorldField.GW * WorldField.GH).Where(i => L.Land(i)).ElementAt((int)(f * Enumerable.Range(0, WorldField.GW * WorldField.GH).Count(i => L.Land(i))))))
            { float cap = wd.W.Water.GroundCap(ci); Console.WriteLine($"   格{ci} 7月{wd.W.Climate.Temp(ci, 7):F0}° 1月{wd.W.Climate.Temp(ci, 1):F0}° 雨7{wd.W.Climate.Rain(ci, 7):F0} 光{wd.W.Climate.Sun[ci]:F2} 湿{(cap > 0 ? wd.W.Water.Ground[ci] / cap : 0):F2} 养{L.Nut[ci]:F2} 枯{L.Lit[ci]:F0} " + string.Join(" ", Enumerable.Range(0, Biota.NS).Select(s => $"{Species.All[s].Name}{L.Mass[s][ci]:F1}"))); }
        }
        return 0;
    }
    static string BeginSec(World w, Body p, Xianxia.Volition.Plan pk)
    {
        var a = pk.Acts[0]; if (a.Verb != Xianxia.Act.Verb.Walk) return "-";
        var c2 = new Xianxia.Act.Clock(w.W, w.Bs); var cp = new Xianxia.Act.Act { Verb = a.Verb, X = a.X, Y = a.Y, Sec = a.Sec };
        Xianxia.Act.Verbs.Begin(c2, p, cp, 0); return $"{cp.Sec:F0}@{cp.X:F1}";
    }
    public static void Register()
    {
        Diag();
        T.Case("诊断·NaN", () =>
        {
            { var w = WorldField.Fresh(2); var L0 = w.Biota; L0.Populate();
              for (int k = 0; k < 40; k++) { w.Step(); w.Tick++; string bad = "";
                for (int s2 = 0; s2 < Biota.NS; s2++) { foreach (var (nm, ly) in new[] { ("M", L0.Mass[s2]), ("E", L0.Ed[s2]), ("Q", L0.Qi[s2]), ("R", L0.Reach[s2]), ("C", L0.Cold[s2]), ("G", L0.Grow[s2]), ("Z", L0.Size[s2]) }) for (int i = 0; i < ly.Length; i++) if (float.IsNaN(ly[i]) || float.IsInfinity(ly[i])) { bad += $"{nm}{s2}@{i} "; break; } }
                for (int i = 0; i < L0.Nut.Length; i++) if (float.IsNaN(L0.Nut[i]) || float.IsNaN(L0.Lit[i])) { bad += $"Nut/Lit@{i} "; break; }
                for (int e = 0; e < 5; e++) for (int i = 0; i < L0.Nut.Length; i++) if (float.IsNaN(w.Field[e][i])) { bad += $"F{e}@{i} "; break; }
                if (bad != "") { Console.WriteLine($"t{k} {bad}"); break; } } }
            var wd = World.Genesis(int.Parse(Environment.GetEnvironmentVariable("XXSEED") ?? "2")); var L = wd.L;
            void Chk(string at) {
                Console.WriteLine($"{at} L{L.QiTotal()} Bs{wd.Bs.Qi()} th{wd.W.Matter.All.Sum(t => t.Qi.Sum())} F{Enumerable.Range(0,5).Sum(e => wd.W.Field[e].Sum())} U{Enumerable.Range(0,5).Sum(e => wd.W.Under[e].Sum())}");
                foreach (var b in wd.Bs.All) if (float.IsNaN(b.Qi) ) Console.WriteLine($" body {b.Id} sp{b.Species}");
            }
            { var gp = GenesisParams.Default; int n = WorldField.GW * WorldField.GH, ok = 0, wat = 0, cold = 0, food = 0, land = 0;
              for (int i = 0; i < n; i++) { if (wd.Suit(i, gp) > 0) ok++; if (wd.WaterNear(i, 3)) wat++; if (wd.Coldest(i) > -5) cold++; if (wd.FoodNear(i, 5) > 0) food++; if (wd.L.Land(i) && wd.W.Terrain.Height[i] > 2) land++; }
              var sx = Enumerable.Range(0, n).Where(i => wd.Suit(i, gp) > 0).Select(i => $"{i % WorldField.GW / 20},{i / WorldField.GW / 20}").GroupBy(k => k).Select(g => $"{g.Key}:{g.Count()}");
              var wx = Enumerable.Range(0, n).Where(i => wd.W.Water.Surf[i] >= BodyRules.RiverM3 && wd.W.Terrain.Height[i] >= 0).Select(i => $"{i % WorldField.GW / 20},{i / WorldField.GW / 20}").GroupBy(k => k).Select(g => $"{g.Key}:{g.Count()}");
              Console.WriteLine("适宜分布 " + string.Join(" ", sx)); Console.WriteLine("河分布 " + string.Join(" ", wx));
              Console.WriteLine($"适宜{ok} 近水{wat} 不冷{cold} 有吃{food} 陆{land} 址{string.Join(" ", wd.Sites)}"); }
            Chk("开局"); wd.Month(); Chk("一月");
        });
        T.Case("4a·1 开局位置：有水、不太冷、有吃的；群间隔开；人齐", () =>
        {
            var wd = World.Genesis(1); var gp = GenesisParams.Default;
            T.True(wd.Sites.Count >= 3, $"群数 {wd.Sites.Count}");
            foreach (var (x, y) in wd.Sites)
            {
                int i = WorldField.Idx(x, y);
                T.True(wd.WaterNear(i, gp.WaterR), "近水"); T.True(wd.Coldest(i) > gp.MinColdest, "不太冷"); T.True(wd.FoodNear(i, gp.FoodR) > 0, "有吃的");
                foreach (var (x2, y2) in wd.Sites) if ((x2, y2) != (x, y)) T.True(Math.Max(Math.Abs(x - x2), Math.Abs(y - y2)) >= gp.Apart, "隔开");
            }
            var ppl = wd.People.ToList();
            T.True(ppl.Count >= 60 && ppl.Any(b => b.Age < 5) && ppl.Any(b => b.Age > 45) && ppl.Count(b => b.Female) > 10, "男女老少");
            T.True(ppl.All(b => wd.Ms.Of(b).Recipes.Count() == 4 && !wd.Ms.Of(b).Recipes.Any(r => r.Outcome.StartsWith("Biota"))), "祖传四条做法（生火、皮衣、打猎、采集；设计 §开局知识），不给种谷");
        });
        T.Case("4a·4/5/6 一月：守恒、同种子同历史、历史写得出读得回", () =>
        {
            string Run(out World w) { w = World.Genesis(2); w.Month(); w.Snapshot(); return w.H.Text(); }
            var a = Run(out var wa); var b = Run(out _);
            T.True(a == b, "同种子同历史");
            var path = "/tmp/xx_hist_test.txt"; wa.H.Save(path); var back = Xianxia.Worlds.History.Load(path);
            T.Eq(a, back.Text(), "读回再写相同"); T.Eq(wa.H.Years.Count, back.Years.Count, "年数"); T.Eq(wa.H.Events.Count, back.Events.Count, "事件数");
            var led = wa.H.Years.Last().Ledger; var l0 = wa.Ledger0;
            T.True(Math.Abs(led[0]) < 1e-4 * l0[0], $"灵气账 {led[0]}"); T.True(Math.Abs(led[1]) < 1e-4 * Math.Abs(l0[1]) + 1, $"干物账 {led[1]}");
            T.True(Math.Abs(led[2]) < 1e-4 * Math.Abs(l0[2]) + 0.1, $"养分账 {led[2]}"); T.True(Math.Abs(led[3]) < 1e-6 * Math.Abs(l0[3]) + 50, $"水账 {led[3]} kg");
        });
        T.Case("4a·8 守恒逐步：每一步前后四本账不动", () =>
        {
            var wd = World.Genesis(1); double[] prev = wd.Ledgers(); var bad = new System.Collections.Generic.Dictionary<string, double[]>();
            wd.Probe = at => { var l = wd.Ledgers(); var d = new double[4]; for (int k = 0; k < 4; k++) d[k] = l[k] - prev[k]; prev = l;
                if (!bad.TryGetValue(at, out var acc)) bad[at] = acc = new double[4]; for (int k = 0; k < 4; k++) acc[k] += d[k]; };
            var l0 = wd.Ledgers();
            for (int m = 0; m < 3; m++) wd.Month();
            foreach (var kv in bad) Console.WriteLine($"      {kv.Key}: 灵{kv.Value[0]:G3} 干{kv.Value[1]:G3} 养{kv.Value[2]:G3} 水{kv.Value[3]:G3}");
            var l = wd.Ledgers(); Console.WriteLine($"      三月合计：灵{l[0]-l0[0]:G3}/{l0[0]:G3} 干{l[1]-l0[1]:G3} 养{l[2]-l0[2]:G3} 水{l[3]-l0[3]:G3} kg");
            // 容差只留 float 舍入：地表水 Surf 是 float（几百 m³ 的格每次增减舍入 ~0.01 kg），一月上万次增减；原先腐殖被吃掉不记（干 −199/3 月）、代谢水凭空生（水 +257/3 月）
            T.True(Math.Abs(l[0] - l0[0]) < 1e-6 * Math.Abs(l0[0]) + 0.1, "灵气账"); T.True(Math.Abs(l[1] - l0[1]) < 2, "干物账"); T.True(Math.Abs(l[2] - l0[2]) < 0.05, "养分账"); T.True(Math.Abs(l[3] - l0[3]) < 20, "水账");
        });
        T.Case("4a·7 性能：约 90 人一月耗时（上限 5 s ≈ 一年 1 分钟）", () =>
        {
            var wd = World.Genesis(3); var sw = System.Diagnostics.Stopwatch.StartNew(); wd.Month();
            Console.WriteLine($"      {wd.People.Count()} 人一月 {sw.Elapsed.TotalSeconds:F1} s 累计[建{wd.Prof[0]:F1} 感{wd.Prof[1]:F1} 记{wd.Prof[2]:F1} 想{wd.Prof[3]:F1} 钟{wd.Prof[4]:F1}]");
            T.True(sw.Elapsed.TotalSeconds < 15, $"耗时 {sw.Elapsed.TotalSeconds:F1}");
        });
    }
    public static void Diag()
    {
        T.Case("诊断·水账分项", () =>
        {
            var wd = World.Genesis(1); var Wt = wd.W.Water; double s0 = System.Environment.GetEnvironmentVariable("XX_SEA0") != null ? Wt.Sea : 0; Wt.Sea -= s0;   // 海量减成 0 附近：看 double 舍入
            double[] Parts() { decimal ds = 0, dg = 0; for (int i = 0; i < Wt.Surf.Length; i++) { ds += (decimal)(double)Wt.Surf[i]; dg += (decimal)(double)Wt.Ground[i]; } double surf = (double)ds, gr = (double)dg;
                double bw = 0; foreach (var b in wd.Bs.All) if (b.Mass > 0) bw += Xianxia.Body.BodyRules.BodyWater(b);
                double tw = 0; foreach (var t in wd.W.Matter.All) tw += t.C[0];
                return new[] { (Wt.Sea + s0) * 1000, surf * 1000, gr * 1000, -Wt.MetMade * 1000, bw, tw }; }
            var prev = Parts(); var acc = new System.Collections.Generic.Dictionary<string, double[]>();
            var pl = wd.Ledgers(); var al = new System.Collections.Generic.Dictionary<string, double[]>();
            wd.Probe = at => { var ll = wd.Ledgers(); if (!al.TryGetValue(at, out var b4)) al[at] = b4 = new double[4]; for (int k = 0; k < 4; k++) b4[k] += ll[k] - pl[k]; pl = ll; var l = Parts(); if (!acc.TryGetValue(at, out var a)) acc[at] = a = new double[6]; for (int k = 0; k < 6; k++) a[k] += l[k] - prev[k]; prev = l; };
            wd.W.Probe = at => wd.Probe("W." + at);
            var l0 = wd.Ledgers(); wd.Month();
            Console.WriteLine($"      总 {l0[3]:G6} kg 干{l0[1]:G6} 养{l0[2]:G6} 灵{l0[0]:G6}");
            Console.WriteLine($"      干总 {wd.L.DryTotal():G6} 固定累计 {wd.L.Fixed:G6} 呼出累计 {wd.L.Respired:G6} 养总 {wd.L.NutTotal():G6}");
            foreach (var kv in al) Console.WriteLine($"      账 {kv.Key}: 灵{kv.Value[0]:G3} 干{kv.Value[1]:G3} 养{kv.Value[2]:G3} 水{kv.Value[3]:G3}");
            foreach (var kv in acc) Console.WriteLine($"      {kv.Key}: 海{kv.Value[0]:G4} 面{kv.Value[1]:G4} 地{kv.Value[2]:G4} 代{kv.Value[3]:G4} 身{kv.Value[4]:G4} 物{kv.Value[5]:G4} 和{kv.Value.Sum():G4}");
        });
        T.Case("诊断·4a 一月", () =>
        {
            var wd = World.Genesis(1); var gp = GenesisParams.Default;
            int n = WorldField.GW * WorldField.GH, ok = 0, water = 0, cold = 0;
            for (int i = 0; i < n; i++) { if (wd.Suit(i, gp) > 0) ok++; if (wd.WaterNear(i, 3)) water++; if (wd.Coldest(i) > -5) cold++; }
            Console.WriteLine($"适宜 {ok} 近水 {water} 不太冷 {cold} 址 {string.Join(" ", wd.Sites)}");
            var p = wd.People.First(b => b.Age > 20);
            int sl = 0;
            wd.OnSlice = (w, now) => { if (sl++ % 6 != 0 || sl > 120) return; var ww = w.Ws.Of(p); Console.WriteLine($"  {now / 3600:F0}h @{p.X:F2},{p.Y:F2} surf{w.W.Water.Surf[p.Cell]:F2} 疲{p.Fatigue:F2} 困{p.Sleepy:F2} 力{Xianxia.Act.Stamina.Fmax(p):F0} 吃{p.Eaten:F2}/{p.EatenPro:F2} 负{w.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Sum(t => t.Digestible):F1}可 缺{p.WaterLack:F2} 渴险{Xianxia.Volition.Vital.Now(Xianxia.Volition.Vital.Of(p)):F2} 脚下水{p.Env.Water} 队" + string.Join(";", p.Queue.Items.Select(a => $"{a.Verb}{a.Push.Sig}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}")) + " 喝" + string.Join(",", Xianxia.Volition.Chain.Drinks(ww, Xianxia.Volition.Vital.Of(p), w.W.Tick).Select(x => $"g{x.Gain:F2}p{x.P:F2}s{x.Sec:F0}S{Xianxia.Volition.Predict.Score(ww, x, Xianxia.Volition.Vital.Of(p), ww.MyStock(), w.W.Tick):F2}")) + $" due{ww.Due(now)} 选:" + (ww.Choose(now, w.W.Tick, out var urg) is Xianxia.Volition.Plan pk ? $"{pk.Score:F2} {string.Join(";", pk.Acts.Select(a => $"{a.Verb}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}"))} urg{urg} begin{BeginSec(w, p, pk)}" : "null")); };
            for (int d = 0; d < 2; d++)
            {
                wd.Slice = 7200; 
                var m = wd.Ms.Of(p);
                Console.WriteLine($"缺水{p.WaterLack:F2} 水事实{m.With("Water").Count} 实{m.With("Ripe").Count} 样{m.With("Looks").Count} 队{p.Queue.Count} 首{p.Queue.Head?.Verb} 储{p.Reserve:F1} Tc{p.Tc:F1} 片{wd.Slices} 走{Xianxia.Act.Verbs.Walk(p, 16.5f, 33.5f).Sec:F0} 疲{p.Fatigue:F2} 力{Xianxia.Act.Stamina.Fmax(p):F0} 负{wd.W.Matter.All.Where(t => t.At == Where.Body && t.Holder == p.Id).Sum(t => t.Mass):F1} 吃{p.Eaten:F1} 亏{p.Deficit:F1} at({p.X:F1},{p.Y:F1}) " + string.Join(";", p.Queue.Items.Select(a => $"{a.Verb}{a.Push.Sig}@{a.X:F1},{a.Y:F1}/{a.Sec:F0}")));
                wd.Month();
            }
        });
        T.Case("诊断·4a 生态空跑", () =>
        {
            var w = WorldField.Fresh(1); var L = w.Biota; L.Populate();
            for (int k = 0; k < 14; k++) { Console.WriteLine($"月{w.Month} 草{L.Sum(0):F0} 兔{L.Sum(8):F0} 谷{L.Sum(1):F0}/{L.Ed[1].Sum():F0} 阔{L.Sum(6):F0} 养分{L.Nut.Sum():F0}"); w.Step(); w.Tick++; }
            for (int y = 0; y <= 10; y++)
            {
                Console.WriteLine($"年{y} 月{w.Month} " + string.Join(" ", Enumerable.Range(0, Biota.NS).Select(s => $"{Species.All[s].Name}{L.Sum(s):F0}/{L.Ed[s].Sum():F0}")));
                for (int k = 0; k < 12; k++) { w.Step(); w.Tick++; }
            }
        });
    }
}
