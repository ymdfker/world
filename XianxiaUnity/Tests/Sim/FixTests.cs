// 审阅修补：东西不凭空消失、灵气不凭空消失、几处边角
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class FixTests
{
    static ArtItem Art(float stored) => new ArtItem { Template = ArtTemplate.None, Stored = stored, StoredE = Element.Wood, HasStoredE = true };

    public static void Register()
    {
        T.Case("换阵：旧阵器不在身上就留在原地", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30.5f, 30.5f);
            var old = Art(5); a.Formation = new FormationSite { X = 20, Y = 21, Item = old };
            var nu = Art(6); a.Arts.Add(nu);
            s.LayFormation(a, nu, 30, 30);
            T.True(a.Formation.Item == nu, "新阵");
            T.True(s.Ground.Any(g => g.Thing == old && g.X == 20 && g.Y == 21), "旧阵器在原地");
        });
        T.Case("布下的阵器（不在法宝里）也能给人，不会消失", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30.5f, 30);
            var it = Art(5); a.Formation = new FormationSite { X = 30, Y = 30, Item = it };
            T.True(s.Carries(a, it), "算随身");
            T.True(s.Give(a, b, it) && b.Arts.Contains(it) && a.Formation == null, "给了");
            var x = Art(1); a.Arts.Add(x); var other = Art(1); a.Formation = new FormationSite { Item = x };
            T.True(!s.Give(a, b, other), "不在身上的给不了");
            T.True(a.Formation != null, "给失败不动自己的阵");
        });
        T.Case("捡到同种矿并成一堆", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30.5f, 30.5f, 30, TH.None(), 0);
            var o1 = new OreStack { Id = "iron", N = 2 }; o1.Q[3] = 1; a.Ores.Add(o1);
            var o2 = new OreStack { Id = "iron", N = 3 }; o2.Q[3] = 2;
            var g = s.Drop(30, 30, o2);
            double t0 = TH.Total(s);
            T.True(s.PickUp(a, g), "捡到");
            T.Eq(1, a.Ores.Count, "一堆");
            T.Eq(5, a.Ores[0].N, "数目相加");
            T.Near(3, a.Ores[0].Q[3], 1e-5, "灵气相加");
            T.Near(t0, TH.Total(s), 1e-3, "守恒");
        });
        T.Case("自己给自己、自己拿自己：不成", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0);
            var f = new Food { Jin = 1 }; a.Foods.Add(f); a.Yielding = true;
            T.True(!s.Give(a, a, f) && !s.Take(a, a, f), "不成");
            T.True(a.Foods.Contains(f), "还在身上");
        });
        T.Case("冲穴：最省的起点那一属性没灵气了，换有灵气的起点推", () =>
        {
            var s = TH.Sim();
            var elem = Enumerable.Repeat(1, 36).ToArray(); elem[13] = 2;
            var a = TH.Person(s, 30, 30, 25, elem, 10);
            foreach (var i in new[] { 10, 11, 13 }) s.OpenXue(a, i);
            int t = Enumerable.Range(0, 36).FirstOrDefault(i => s.CanTarget(a, i) && Meridians.BestRoute(a.XueElem, a.XueOpen, i).Src >= 0
                && Meridians.BestRoute(a.XueElem, a.XueOpen, i, j => a.XueElem[j] != a.XueElem[Meridians.BestRoute(a.XueElem, a.XueOpen, i).Src]).Src >= 0);
            var best = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
            int dry = a.XueElem[best.Src], wet = dry == 1 ? 2 : 1;
            for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            a.QiE[wet] = 5;
            double t0 = TH.Total(s);
            var r = s.Push(a, t, 1);
            T.True(r.Drawn > 0, "推得动");
            T.Near(4, a.QiE[wet], 1e-4, "从有灵气的那一属性推");
            T.Near(t0, TH.Total(s), 1e-3, "守恒");
        });
        T.Case("身死：不亲近的窍穴里残存的灵气也散回天地", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0);
            a.XueFill[5] = 3;
            double t0 = TH.Total(s);
            s.Die(a, "old");
            T.Near(t0, TH.Total(s), 1e-3, "散回");
        });
        T.Case("秋冬照料不记到来年", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30.5f, 30.5f, 30, TH.None(), 0);
            var c = new Crop { X = 30, Y = 30 }; s.Crops.Add(c);
            while (s.Month != 10) s.Field.Tick++;
            T.True(s.Tend(a, c), "照料了");
            T.Eq(-1L, c.TendTick, "不记");
            while (s.Month != 5) s.Field.Tick++;
            s.Tend(a, c); T.Eq(s.Field.Tick, c.TendTick, "生长期照记");
        });
        T.Case("死因分开记：饿死、难产、寿终", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 30, 30, 30, TH.None(), 0); var c = TH.Person(s, 30, 30, 30, TH.None(), 0);
            s.Die(a, "starve"); s.Die(b, "childbirth"); s.Die(c, "old");
            T.Eq(1, s.Stat.Starve, "饿死"); T.Eq(1, s.Stat.Childbirth, "难产"); T.Eq(1, s.Stat.Old, "寿终");
        });
        T.Case("法宝不会一物两处：炼器修剪后不拿地上的去布阵；抢走布着的阵器连阵一起撤", () =>
        {
            var s = TH.Sim();
            // 炼器：反复开炉（含守地阵），身上超过三件就修剪，每次都核对
            var a = TH.Cultivator(s, 30.5f, 30.5f); a.Realm = 1; a.Life = 999;
            var forge = typeof(WorldSim).GetMethod("TryForge", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            for (int k = 0; k < 3000 && s.ArtsMade < 40; k++)
            {
                if (WorldSim.OreUnits(a) < 4) foreach (var m in Materials.All.Take(4)) WorldSim.AddOre(a, m.Id, 2);
                try { forge.Invoke(s, new object[] { a }); } catch (System.Reflection.TargetInvocationException e) { throw e.InnerException; }
                T.True(NoDoubleRef(s, out string why), $"炼器后：{why}");
            }
            T.True(s.ArtsMade > 0, $"确实炼成过法宝（{s.ArtsMade}）");
            // 抢：败者布着阵（阵器也在法宝里），倒地后被抢走
            var loser = TH.Cultivator(s, 40, 40); var winner = TH.Cultivator(s, 40.5f, 40);
            winner.Traits.Greed = 0.2f;
            var fm = new ArtItem { Template = ArtTemplate.Formation, Stored = 50, StoredE = Element.Wood, HasStoredE = true, Art = a.Arts.Concat(s.Ground.Select(g => g.Thing).OfType<ArtItem>()).First(x => x.Art != null).Art };
            loser.Arts.Add(fm); loser.Formation = new FormationSite { X = 40, Y = 40, Item = fm };
            s.KnockDown(loser);
            T.True(s.Rob(loser, winner) != null, "抢到了");
            T.True(winner.Arts.Contains(fm) && !loser.Arts.Contains(fm), "阵器到了胜者手里");
            T.True(loser.Formation == null, "败者的阵随之撤掉");
            T.True(NoDoubleRef(s, out string why2), $"抢夺后：{why2}");
        });
        T.Case("冲击元婴：成败（或身死）灵气都守恒", () =>
        {
            int ok = 0, fail = 0, died = 0;
            for (int i = 0; i < 40; i++)
            {
                var s = TH.Sim(5 + i);
                var a = TH.Cultivator(s, 30.5f, 30.5f); a.Realm = 2; a.Life = 999;
                a.Body = 30; a.Dantian = 100; a.Core = WorldSim.YingBase; a.Xinmo = i % 2 == 0 ? 0 : 3;
                double t0 = TH.Total(s);
                T.True(s.BreakReady(a), "金丹足量即可冲关（不看灵根）");
                var r = s.TryBreakthrough(a);
                if (r == WorldSim.BreakResult.Success) { ok++; T.Eq(3, a.Realm, "成婴"); }
                else if (r == WorldSim.BreakResult.Failed) { fail++; T.True(a.Core < WorldSim.YingBase, "金丹受损"); }
                else if (r == WorldSim.BreakResult.Died) died++;
                T.Near(t0, TH.Total(s), 1e-2, $"守恒（{r}）");
            }
            T.True(ok > 0 && fail + died > 0, $"成 {ok} 败 {fail} 死 {died}");
        });
        T.Case("身死：脑子里的功法、丹方、器方随人而去", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            var t = new Tech { Id = 9001, Name = "测试诀", Type = TechType.Strike, E = Element.Wood, Q = 0.5f };
            s.TechRegistry[t.Id] = t;
            s.LearnTech(a, t.Id, 0.5f);
            s.LearnRecipe(a, new Recipe { Herbs = { ("qingling", 1) }, Fire1 = 1, T1 = 1, Fire2 = 1, Tc = 1 }, 1);
            T.True(a.Techs.Count == 1 && a.Recipes.Count == 1, "生前记得");
            s.Die(a, "old");
            T.True(a.Techs.Count == 0 && a.Recipes.Count == 0 && a.Designs.Count == 0, "死后全无");
        });
        T.Case("倒地：当月不能动，下月起来", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30.5f, 30.5f); a.Realm = 1; a.Life = 999;   // 筑基辟谷，不怕饿
            T.True(s.CanAct(a), "原本能动");
            s.KnockDown(a);
            T.True(!s.CanAct(a), "倒地当月不能动");
            T.True(s.Drop(a, new HerbItem()) == null, "倒地时什么也做不了");
            s.Step();
            T.True(a.Alive && s.CanAct(a), "下个月起来了");
        });
        T.Case("知识不设门数上限：功法、丹方、器方学多少记多少", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            for (int i = 0; i < 6; i++)
            {
                var t = new Tech { Id = 9100 + i, Name = "诀" + i, Type = i % 2 == 0 ? TechType.Strike : TechType.Body, E = Element.Wood, Q = 0.1f * (i + 1) };
                s.TechRegistry[t.Id] = t;
                T.True(s.LearnTech(a, t.Id, 0.2f), $"学会第 {i + 1} 门");
            }
            T.Eq(6, a.Techs.Count, "六门都记得");
            for (int i = 0; i < 8; i++) T.True(s.LearnRecipe(a, new Recipe { Herbs = { ("qingling", i + 1) }, Fire1 = 1, T1 = 1, Fire2 = 1, Tc = 1 }, i), $"丹方 {i}");
            T.Eq(8, a.Recipes.Count, "八张丹方都记得");
            T.True(a.Recipes[0].Score >= a.Recipes[7].Score, "最好的排在前");
            for (int i = 0; i < 6; i++) T.True(s.LearnDesign(a, new Design { Parts = { ("lingyu", i + 1) }, Power = 5 }, i), $"器方 {i}");
            T.Eq(6, a.Designs.Count, "六张器方都记得");
            T.Near(0.6f * 0.2f, s.BodyEff(a), 1e-4, "斗法挑所有会的里最好的身法");
        });
    }

    // 每件法宝只在一处：某人法宝里 / 某人布着的阵（不在其法宝里时）/ 地上
    static bool NoDoubleRef(WorldSim s, out string why)
    {
        var seen = new System.Collections.Generic.Dictionary<ArtItem, string>();
        string err = "";
        bool Add(ArtItem it, string w) { if (seen.TryGetValue(it, out var o)) { err = $"{it.Template} 法宝同时在 {o} 和 {w}"; return false; } seen[it] = w; return true; }
        why = Check() ? "" : err;
        return why == "";
        bool Check()
        {
        foreach (var a in s.Agents)
        {
            foreach (var it in a.Arts) if (!Add(it, $"{a.Name} 的法宝")) return false;
            if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item) && !Add(a.Formation.Item, $"{a.Name} 的阵")) return false;
        }
        foreach (var g in s.Ground) if (g.Thing is ArtItem it && !Add(it, "地上")) return false;
        return true;
        }
    }
}
