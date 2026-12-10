// 身体第 1 组：身体的物理量（营养、冷暖、渴、伤、腐烂、守恒）
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Act;
using static WTH;

public static class BodyPhysTests
{
    static float Org(Thing t) => Comps.Organic.Sum(c => t.C[c]);
    public static void Register()
    {
        T.Case("身体物理·7 守恒：水、热、营养、质量对账", () =>
        {
            var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w); int before = w.Matter.All.Count;
            var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 5, Wind = 2, Fire = 80 };
            var gourd = w.Matter.Make(305, 305, (Comp.Water, 10)); gourd.At = Where.Body; gourd.Holder = b.Id;
            var meat = Meat(w, b, 3); var grain = Grain(w, b, 3);
            double sea0 = w.Water.Sea;   // 海量太大，直接加会吃掉精度：对变化量记账（本例不动地表水）
            double Water() => (w.Water.Sea - sea0) * 1000 + w.Matter.All.Sum(t => (double)t.C[0]) + bs.All.Sum(x => (double)BodyRules.BodyWater(x));   // 统一身体：身体按实重记，身体的水 = 身量 × 水比 − 缺水（流血会少身量）
            double Mass() => w.Matter.All.Sum(t => (double)t.Mass);
            double w0 = Water(), m0 = Mass(); float tc0 = b.Tc;
            BodyRules.Eat(b, meat, 2, w); BodyRules.Eat(b, grain, 2, w); BodyRules.Drink(b, gourd, 1, w);
            Stamina.Work(b, 100, 3600);
            b.Wound += 0.003f; b.Bleed += Work.BleedK * 0.003f;
            Stamina.Idle(b, 4 * 3600); BodyRules.Flush(b, w);
            Console.WriteLine($"      水 {w0:F3} → {Water():F3}；质量差 {m0 - Mass():F4} 吞 {b.Ate.Sum():F4} 喝 {b.Drank:F4} 血 {b.BledOut:F4}；热 产 {b.HeatMade / 1e6:F3} 火 {b.HeatFire / 1e6:F3} 散 {b.HeatLost / 1e6:F3} MJ，体温 {tc0:F2}→{b.Tc:F2}");
            T.Near(w0, Water(), 1e-3, "水守恒");
            T.Near(m0 - Mass(), b.Ate.Sum() + b.Drank - b.BledOut, 1e-3, "质量守恒");
            T.Near(b.HeatMade + b.HeatFire - b.HeatLost, BodyRules.BodyCp * b.Mass * (b.Tc - tc0), 1e-3 * Math.Abs(b.HeatMade), "热守恒");
            float ate = b.EatenPro, res0 = b.ProtRes, re0 = b.ProtRebuilt, bu0 = b.ProtBurned, wa0 = b.ProtWaste;
            BodyRules.Metabolize(b, w);
            T.Near(ate, (b.ProtRebuilt - re0) + (b.ProtBurned - bu0) + (b.ProtWaste - wa0) + (b.ProtRes - res0), 1e-4, "蛋白守恒");
            T.True(b.Ate[(int)Comp.Protein] > 0 && b.Ate[(int)Comp.Sugar] > 0, "吃进的成分都记了账");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);
        });
        T.Case("身体物理·4 石片划口流血、钝石挫伤；伤慢慢好，蛋白够的好得快；失血过多死", () =>
        {
            var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w); var c = new Clock(w, bs);
            Body Mk() { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 20, Wind = 1 }; return b; }
            int before = w.Matter.All.Count;
            var hitter = Mk();
            var flake = w.Matter.Make(0, 0, (Comp.Mineral, 0.2f)); flake.Block = 1; flake.Edge = 1e-5f;   // 锋利
            var rock = w.Matter.Make(0, 0, (Comp.Mineral, 1f)); rock.Block = 1;                            // 钝
            var cut = Mk(); var bruised = Mk();
            Work.Hit(hitter, flake, cut, Push.Strike(600), w, c);
            Work.Hit(hitter, rock, bruised, Push.Strike(600), w, c);
            Console.WriteLine($"      石片：切口 {cut.Wound * 1000:F1} g 出血率 {cut.Bleed * 1000:F2} g/s；钝石：挫伤 {bruised.Bruise:F2} 切口 {bruised.Wound:F4}");
            T.True(cut.Wound > 0 && cut.Bleed > 0, "石片划口流血");
            T.True(bruised.Bruise > 0 && bruised.Wound == 0, "钝石挫伤不出血");
            int things0 = w.Matter.All.Count;
            Stamina.Idle(cut, 3600); BodyRules.Flush(cut, w);
            T.True(cut.Bled > 0 && cut.Bleed < 0.01f * cut.Bled, "流了血、凝住了");
            T.True(w.Matter.All.Count == things0 + 1, "血落在地上");
            T.True(Stamina.Fmax(bruised) < Stamina.Fmax(Mk()), "伤了力气小");
            var fed = Mk(); var starved = Mk(); fed.Wound = starved.Wound = 0.01f; starved.ProtRes = 0; starved.ProtDef = 2;
            for (int m = 0; m < 2; m++) foreach (var b in new[] { fed, starved }) { b.Eaten = BodyRules.Need(b); if (b == fed) b.EatenPro = BodyRules.ProtNeed(b) + 1; BodyRules.HealBody(b); BodyRules.Metabolize(b, w); }
            Console.WriteLine($"      两月后切口：蛋白够 {fed.Wound * 1000:F2} g、缺 {starved.Wound * 1000:F2} g");
            T.True(fed.Wound < starved.Wound, "蛋白够的好得快");
            T.True(starved.Wound < 0.01f, "缺也慢慢好");
            var victim = Mk();
            for (int k = 0; k < 20 && victim.Alive; k++) { Work.Hit(hitter, flake, victim, Push.Strike(600), w, c); Stamina.Idle(victim, 30); BodyRules.Flush(victim, w); hitter.Fatigue = 0; }
            Stamina.Idle(victim, 3600); BodyRules.Flush(victim, w);
            Console.WriteLine($"      连划：失血 {victim.Bled:F2} kg / 血量 {BodyRules.BloodVol(victim):F2}，{(victim.Alive ? "活" : victim.Cause)}");
            T.True(!victim.Alive && victim.Cause == "bleed", "失血过多死");
            w.Matter.All.RemoveRange(before, w.Matter.All.Count - before);
        });
        T.Case("身体物理·2 冬天不穿不火冻伤；皮衣、靠火不冻；重活发热出汗", () =>
        {
            var w = BTH.W; long tk0 = w.Tick; w.Tick = tk0 - tk0 % 12;   // 正月
            var bs = new Bodies(); BodyRules.Bind(bs, w);
            int cell = Enumerable.Range(0, WorldField.GW * WorldField.GH).First(i => w.Terrain.Height[i] > 0 && w.Water.Surf[i] < 0.5f && w.Climate.Temp(i, 1, w.Anomaly != null ? w.Anomaly[i] : 0) is float t && t < -2 && t > -10);
            float cx = cell % WorldField.GW + 0.5f, cy = cell / WorldField.GW + 0.5f;
            Body Mk() => BTH.Person(bs, cx, cy, 25, BTH.None(), 0);
            double H6 = 6 * 3600;
            var naked = Mk(); naked.Env = BodyRules.EnvOf(naked, w);
            var furred = Mk(); var fur = w.Matter.Make(0, 0, (Comp.Protein, 2f), (Comp.Fat, 0.3f), (Comp.Water, 0.3f)); fur.Block = 0.2f; fur.At = Where.Body; fur.Holder = furred.Id; fur.Worn = true;
            furred.Env = BodyRules.EnvOf(furred, w);
            var byFire = Mk(); int fx = (int)(cx * Shape.N), fy = (int)(cy * Shape.N);
            var fire = w.Matter.Make(fx + 1, fy, (Comp.Fiber, 5f)); fire.Burning = true; fire.Temp = 800; byFire.X = (fx + 0.5f) / Shape.N; byFire.Y = (fy + 0.5f) / Shape.N;
            byFire.Env = BodyRules.EnvOf(byFire, w);
            Console.WriteLine($"      气温 {naked.Env.Ta:F1}°C 风 {naked.Env.Wind:F1} m/s；皮衣热阻 {furred.Env.Rclo:F2}；火 {byFire.Env.Fire:F0} W");
            foreach (var b in new[] { naked, furred, byFire }) { Stamina.Idle(b, H6); BodyRules.Flush(b, w); }
            Console.WriteLine($"      六小时后体温：光身 {naked.Tc:F1}（{naked.Cause}），皮衣 {furred.Tc:F1}，靠火 {byFire.Tc:F1}");
            T.True(!naked.Alive || naked.Tc < BodyRules.Frostbite, "冬天不穿不靠火冻伤");
            T.True(furred.Alive && furred.Tc > BodyRules.Frostbite, "皮衣不冻");
            T.True(byFire.Alive && byFire.Tc > BodyRules.Frostbite, "靠火不冻");
            T.True(furred.Worked > 0, "冷了发抖多耗能");
            fur.C[0] = 2f; float wr = BodyRules.Insul(fur, BodyRules.Area(60)) / furred.Env.Rclo; Console.WriteLine($"      湿衣热阻 / 干 = {wr:F2}"); T.True(wr <= 0.5f, "湿衣保温大打折扣（实测湿透约为干的一半，浸水 8–16%）");   // 原阈值 0.5 为拍定，现按实测：12 种鸟兽皮毛湿透约 1/2
            var hot = Mk(); hot.Env = new Env { On = true, Ta = 25, Wind = 1 }; var idle = Mk(); idle.Env = hot.Env;
            Stamina.Work(hot, 150, 7200); Stamina.Idle(idle, 7200);
            Console.WriteLine($"      25°C 重活两小时：体温 {hot.Tc:F2}（歇着 {idle.Tc:F2}），缺水 {hot.WaterLack:F2} kg");
            T.True(hot.Tc > 37.3f && hot.Tc > idle.Tc, "重活发热");
            T.True(hot.WaterLack > idle.WaterLack + 0.5f, "出汗丢水");
            var c = new Clock(w, bs); var dresser = Mk(); var coat = w.Matter.Make(0, 0, (Comp.Protein, 2f)); coat.At = Where.Body; coat.Holder = dresser.Id;
            foreach (var b in bs.All) b.Queue = new Queue();
            dresser.Queue.Add(new Act { Verb = Verb.Wear, Target = coat, Sec = 30 }); c.RunFine(60);
            T.True(coat.Worn && dresser.Env.Rclo > 0, "穿上");
            dresser.Queue.Add(new Act { Verb = Verb.Give, Target = coat, Other = furred, Sec = 2 }); c.RunFine(120);
            T.True(!coat.Worn, "给人即脱");
            foreach (var x in new[] { fur, fire, coat }) w.Matter.Remove(x);
            w.Tick = tk0;
        });
        T.Case("身体物理·3 不喝几天死；喝就不死；出汗多喝得多", () =>
        {
            var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w);
            Body Mk() { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 20, Wind = 1 }; return b; }
            const double Day = 86400;
            var dry = Mk(); int died = -1;
            for (int d = 1; d <= 8 && dry.Alive; d++) { Stamina.Idle(dry, Day); BodyRules.Flush(dry, w); if (!dry.Alive) died = d; }
            Console.WriteLine($"      不喝第 {died} 天死（{dry.Cause}）");
            T.True(died >= 3 && died <= 5 && dry.Cause == "thirst", "不喝三到五天渴死");
            var ok = Mk(); var gourd = w.Matter.Make(305, 305, (Comp.Water, 40)); gourd.At = Where.Body; gourd.Holder = ok.Id;
            for (int d = 0; d < 10; d++) { Stamina.Idle(ok, Day); BodyRules.Drink(ok, gourd, 5, w); BodyRules.Flush(ok, w); }
            T.True(ok.Alive && ok.WaterLack < 0.5f, "喝就不死");
            var a = Mk(); var c = Mk(); a.Env.Ta = c.Env.Ta = 25;
            Stamina.Work(a, 150, 7200); Stamina.Idle(c, 7200);
            Console.WriteLine($"      两小时：重活缺水 {a.WaterLack:F2} kg、歇着 {c.WaterLack:F2} kg");
            T.True(a.WaterLack > c.WaterLack + 0.5f, "出汗多喝得多");
            int river = Enumerable.Range(0, w.Water.Surf.Length).First(i => w.Water.Surf[i] > 1 && w.Terrain.Height[i] > 0);
            var r = Mk(); r.X = river % WorldField.GW + 0.5f; r.Y = river / WorldField.GW + 0.5f; r.WaterLack = 2;
            r.Env = BodyRules.EnvOf(r, w);
            T.True(r.Env.Water, "河边有能喝的水");
            double before = w.Water.TotalVolume();
            T.True(BodyRules.Drink(r, null, 2, w) > 1.9f, "河边喝到");
            T.Near(before - 0.002, w.Water.TotalVolume(), 1e-6, "喝的水从地表水来");
            // 走 Clock：空着歇五天也渴死（体温、失水随时间走）
            var bs2 = new Bodies(); BodyRules.Bind(bs2, w); var lone = BTH.Person(bs2, 30.5f, 30.5f, 25, BTH.None(), 0);
            new Clock(w, bs2).RunCoarse(5 * Day);
            T.True(!lone.Alive && (lone.Cause == "thirst" || lone.Cause == "cold"), $"Clock 里不喝也死：{lone.Cause}");
            w.Matter.Remove(gourd);
        });
        T.Case("身体物理·1 只吃谷的孕妇缺蛋白；只吃瘦肉能量不足；混合都够", () =>
        {
            var w = BTH.W; var bs = new Bodies();
            // 按「看上去能吃多少」（Digestible）吃到月需的 1.25 倍；foods 轮着吃
            void Feed(Body b, Func<float, Thing>[] foods)
            {
                float want = 1.25f * BodyRules.Need(b) / foods.Length;
                foreach (var mk in foods) { var u = mk(1); float per = u.Digestible / u.Mass; w.Matter.Remove(u); var f = mk(want / per); BodyRules.Eat(b, f, f.Mass, w); w.Matter.Remove(f); }
            }
            Body Make(bool female) { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Female = female; b.Reserve = 0; b.ProtRes = 0; return b; }
            var mom = Make(true); mom.PregnantAt = w.Tick;   // 怀着（只看蛋白账，不等生）
            var lean = Make(false); var mix = Make(false);
            for (int k = 0; k < 3; k++)
            {
                Feed(mom, new Func<float, Thing>[] { kg => Grain(w, mom, kg) });
                Feed(lean, new Func<float, Thing>[] { kg => Meat(w, lean, kg) });
                Feed(mix, new Func<float, Thing>[] { kg => Grain(w, mix, kg), kg => Meat(w, mix, kg) });
                foreach (var b in new[] { mom, lean, mix }) BodyRules.Metabolize(b, w);
            }
            Console.WriteLine($"      孕妇 蛋白亏 {mom.ProtDef:F2} 能量亏 {mom.Deficit:F2}；瘦肉 能量亏 {lean.Deficit:F2} 蛋白亏 {lean.ProtDef:F2} 排掉 {lean.ProtWaste:F2}；混合 {mix.Deficit:F2}/{mix.ProtDef:F2}");
            T.True(mom.ProtDef > 0.3f, "只吃谷的孕妇缺蛋白");
            T.True(mom.Deficit <= 0, "她能量够");
            T.True(lean.Deficit > 0, "只吃瘦肉能量不足（兔饥饿）");
            T.True(lean.ProtDef <= 0 && lean.ProtWaste > 0, "瘦肉蛋白有余，多的排掉");
            T.True(mix.Deficit <= 0 && mix.ProtDef <= 0, "混合都够");
            // 缺蛋白的孩子长不好
            var kid = Make(false); kid.Age = 8; BodyRules.Metabolize(kid, w);
            T.True(kid.Stunt > 0, "缺蛋白的孩子发育差");
        });
        T.Case("身体物理·5 生肉常温两三天坏；晒干放一年；冬天坏得慢；谷放得住", () =>
        {
            var w = BTH.W;
            var raw = Meat(w, null, 1); var dried = w.Matter.Make(0, 0, (Comp.Protein, 0.8f), (Comp.Fat, 0.08f), (Comp.Water, 0.12f));
            var grain = Grain(w, null, 1, false);
            int p = (int)Comp.Protein, s = (int)Comp.Sugar;
            float d1 = Matter.RotFrac(raw, p, 20, 1), d3 = Matter.RotFrac(raw, p, 20, 3);
            Console.WriteLine($"      生肉 20°C 1 天烂 {d1:P0}、3 天 {d3:P0}；干肉一年 {Matter.RotFrac(dried, p, 20, 365):P1}；谷一年 {Matter.RotFrac(grain, s, 20, 365):P1}；生肉 −5°C 30 天 {Matter.RotFrac(raw, p, -5, 30):P0}");
            T.True(d1 < 0.5f && d3 > 0.5f, "常温生肉两三天坏（过半）");
            T.True(Matter.RotFrac(dried, p, 20, 365) < 0.05f, "晒干的肉放一年");
            T.True(Matter.RotFrac(grain, s, 20, 365) < 0.05f, "干谷放一年");
            T.True(Matter.RotFrac(raw, p, -5, 30) < 0.3f, "冻着一月烂得少");
            T.True(Matter.RotFrac(raw, p, 30, 1) > 1.5f * d1, "热天更快（Q10≈2）");
            T.True(Xianxia.Volition.Will.KeepOfThing(raw) < 0.3f, "估值：生肉放不过几天");
            foreach (var t in new[] { raw, dried, grain }) w.Matter.Remove(t);
            // 月步走同一函数：独立世界里放一月，生肉有机物烂掉大半，干肉几乎不动
            var f = new WorldField { Seed = 5 }; f.Init(); var m = f.Matter;
            var m1 = m.Make(500, 300, (Comp.Protein, 0.21f), (Comp.Fat, 0.03f), (Comp.Water, 0.76f));
            var m2 = m.Make(500, 300, (Comp.Protein, 0.8f), (Comp.Fat, 0.08f), (Comp.Water, 0.12f));
            float o1 = Org(m1), o2 = Org(m2); m1.Sealed = m2.Sealed = true;
            m.StepMonth(7);
            T.True(Org(m1) < 0.7f * o1, $"生肉一月烂得多：{o1:F3} → {Org(m1):F3}");
            T.True(Org(m2) > 0.97f * o2, $"干肉一月几乎不烂：{o2:F3} → {Org(m2):F3}");
        });
    }
}
