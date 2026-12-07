// 生理：饥饱、吃、喂、辟谷（任务 9）；性别、生育、遗传（任务 10）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class LifeTests
{
    public static void Register()
    {
        T.Case("饥饱：成人储备一个半月；吃不够先动储备、再亏空（衰弱）；亏空满一个月饿死", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); a.IsPlayer = true;   // 玩家：不跑剧本式行为
            T.Near(45, a.Reserve, 1e-4, "储备 = 1.5 × 30");
            s.Step(); T.True(a.Alive && a.Deficit == 0, "第一个月吃储备");
            s.Step(); T.True(a.Alive && a.Deficit > 0 && s.Weak(a) < 1, "第二个月亏空、衰弱");
            s.Step(); T.True(!a.Alive && a.Cause == "starve", "第三个月饿死");
        });
        T.Case("吃饱了不饿；筑基辟谷", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); a.IsPlayer = true;
            var b = TH.Cultivator(s, 31, 30); b.IsPlayer = true; b.Realm = 1;
            for (int m = 0; m < 12; m++)
            {
                var g = new Food { Kind = FoodKind.Grain, Jin = 30 }; a.Foods.Add(g);
                T.Near(30, s.Eat(a, g, 30), 1e-4, "吃下 30 斤");
                s.Step();
            }
            T.True(a.Alive && a.Deficit == 0, "一年不饿");
            T.True(b.Alive && b.Deficit == 0, "筑基一年不吃也没事");
        });
        T.Case("婴孩自己不能吃，要人喂；不喂两三个月就饿死", () =>
        {
            var s = TH.Sim();
            var mom = TH.Cultivator(s, 30, 30); mom.IsPlayer = true; mom.Realm = 1;
            var baby = TH.Person(s, 30, 30, 0.5f, TH.None(), 0); baby.IsPlayer = true;
            var g = new Food { Kind = FoodKind.Grain, Jin = 100 }; baby.Foods.Add(g);
            T.Near(0, s.Eat(baby, g, 10), 1e-9, "自己吃不了");
            baby.Foods.Remove(g); mom.Foods.Add(g);
            var far = TH.Person(s, 40, 30, 30, TH.None(), 0);
            T.Near(0, s.Feed(far, baby, g, 10), 1e-9, "隔得远喂不了");
            for (int m = 0; m < 6; m++) { T.Near(10, s.Feed(mom, baby, g, 10), 1e-4, "喂 10 斤"); s.Step(); }
            T.True(baby.Alive, "喂着就活着");
            var orphan = TH.Person(s, 30, 30, 0.5f, TH.None(), 0); orphan.IsPlayer = true;
            for (int m = 0; m < 3; m++) s.Step();
            T.True(!orphan.Alive && orphan.Cause == "starve", "没人喂饿死");
        });
        T.Case("吃灵谷：凡人只得饱腹，灵气散回；修士吸进自己属性的", () =>
        {
            var s = TH.Sim();
            var m = TH.Person(s, 30, 30, 30, TH.None(), 0);
            var c = TH.Cultivator(s, 30, 30, 1, 100, 10, 11); for (int e = 0; e < 5; e++) c.QiE[e] = 0;
            var g1 = new Food { Kind = FoodKind.Grain, Jin = 30 }; g1.Q[1] = 12; m.Foods.Add(g1);
            var g2 = new Food { Kind = FoodKind.Grain, Jin = 30 }; g2.Q[1] = 12; c.Foods.Add(g2);
            double t0 = TH.Total(s);
            s.Eat(m, g1, 30); s.Eat(c, g2, 30);
            T.Near(30, m.Eaten, 1e-4, "凡人吃饱"); T.Near(0, m.Qi, 1e-9, "凡人一点灵气没进");
            T.True(c.QiE[1] > 0 && c.QiE[1] <= 12, $"修士按吸纳效率吸进木气 {c.QiE[1]}");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("同房：一男一女、一格之内、女方在生育年龄且没怀着，每月约 20% 怀上", () =>
        {
            var s = TH.Sim();
            int hit = 0, n = 3000;
            var w = TH.Person(s, 30, 30, 25, TH.None(), 0); w.Female = true;
            var m = TH.Person(s, 30, 30, 25, TH.None(), 0); m.Female = false;
            for (int k = 0; k < n; k++) { w.PregnantAt = -1; if (s.Lie(w, m)) hit++; }
            T.True(hit > n * 0.17 && hit < n * 0.23, $"受孕率 {hit / (float)n}");
            w.PregnantAt = -1;
            var w2 = TH.Person(s, 30, 30, 25, TH.None(), 0); w2.Female = true;
            T.True(!s.Lie(w, w2), "同性");
            var far = TH.Person(s, 40, 30, 25, TH.None(), 0); far.Female = false;
            T.True(!Enumerable.Range(0, 200).Any(_ => s.Lie(w, far)), "隔得远");
            var girl = TH.Person(s, 30, 30, 14, TH.None(), 0); girl.Female = true;
            T.True(!Enumerable.Range(0, 200).Any(_ => s.Lie(girl, m)), "十四岁");
            var old = TH.Person(s, 30, 30, 25, TH.None(), 0); old.Female = true; old.Age = old.Life * 0.61f;
            T.True(!Enumerable.Range(0, 200).Any(_ => s.Lie(old, m)), "过了寿元的六成");
            w.PregnantAt = 0;
            T.True(!Enumerable.Range(0, 200).Any(_ => s.Lie(w, m)), "怀着的不会再怀");
        });
        T.Case("怀胎十月在母亲身边生下婴孩；孩子的窍穴来自父母", () =>
        {
            var s = TH.Sim();
            var w = TH.Cultivator(s, 30, 30); w.Female = true; w.Realm = 1; w.IsPlayer = true;
            var m = TH.Cultivator(s, 30, 30); m.Female = false; m.Realm = 1; m.IsPlayer = true;
            int guard = 0; while (!s.Lie(w, m) && guard++ < 500) { }
            T.True(w.PregnantAt >= 0, "怀上了");
            int before = s.Agents.Count;
            for (int k = 0; k < 9; k++) s.Step();
            T.Eq(before, s.Agents.Count(a => a.Alive), "九个月还没生");
            s.Step();
            var baby = s.Agents.FirstOrDefault(a => a.MotherId == w.Id);
            T.True(baby != null, "第十个月生了");
            T.True(Math.Abs(baby.X - w.X) < 1e-3 && Math.Abs(baby.Y - w.Y) < 1e-3, "生在母亲身边");
            T.Eq(m.Id, baby.FatherId, "父亲");
            T.True(baby.XueElem.Count(e => e == 1) >= 30, "父母全身木窍：孩子绝大多数是木窍");
            T.True(baby.Age < 0.1f && baby.Opened == 0, "刚出生、窍穴未开");
        });
        T.Case("哺乳：生下孩子就有奶；喂奶算母亲多吃；月月喂一直有奶、哺乳期不受孕；不喂就回奶、又能受孕", () =>
        {
            var s = TH.Sim();
            var w = TH.Cultivator(s, 30, 30); w.Female = true; w.Realm = 1; w.IsPlayer = true;
            var m = TH.Cultivator(s, 30, 30); m.Female = false; m.Realm = 1; m.IsPlayer = true;
            int guard = 0; while (!s.Lie(w, m) && guard++ < 500) { }
            for (int k = 0; k < 10; k++) s.Step();
            var baby = s.Agents.First(a => a.MotherId == w.Id);
            T.True(s.Lactating(w), "生下就有奶");
            T.True(!s.Fertile(w), "哺乳期不受孕");
            float we = w.Eaten, be = baby.Eaten;
            float got = s.Nurse(w, baby, 50);
            T.Near(WorldSim.MilkMax, got, 1e-4, "一月最多出这么多奶");
            T.Near(be + got, baby.Eaten, 1e-4, "孩子吃到");
            T.Near(we - got, w.Eaten, 1e-4, "母亲得多吃这么多");
            T.True(s.Nurse(m, baby, 5) == 0, "男子没有奶");
            for (int k = 0; k < 6; k++) { s.Step(); s.Nurse(w, baby, 10); }
            T.True(s.Lactating(w) && !s.Fertile(w), "月月喂：一直有奶");
            s.Step(); s.Step();
            T.True(!s.Lactating(w) && s.Fertile(w), "不喂了：回奶，又能受孕");
            T.True(s.Nurse(w, baby, 10) == 0, "回奶后喂不出");
        });
    }
}
