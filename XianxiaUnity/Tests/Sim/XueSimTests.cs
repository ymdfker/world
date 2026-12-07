// 模拟层：出生、吸纳、引气入体、冲穴、引导、死亡散灵；每一步灵气守恒
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class XueSimTests
{
    public static void Register()
    {
        T.Case("出生：窍穴全没开，效率为 0；第一代按掷法；凡人没有神识", () =>
        {
            var s = TH.Sim();
            for (int k = 0; k < 200; k++)
            {
                var a = s.NewAgent(30, 30, 16);
                T.Eq(0, a.Opened, "开窍数"); T.Eq(0UL, a.XueOpen, "位图");
                T.Near(0, a.Qi, 1e-9, "灵气"); T.Near(0, a.Eff.Sum(), 1e-9, "效率");
                T.True(a.Life >= 55 && a.Life <= 85, $"凡人寿数 {a.Life}");
                for (int i = 0; i < 36; i++) T.True((a.XueElem[i] >= 0) == (a.XueCap0[i] > 0), "亲近才有天生容量");
                T.Near(0, a.Shenshi, 1e-9, "没开窍就没有神识");
            }
            var b = TH.Person(s, 30, 30, 20, Enumerable.Repeat(2, 36).ToArray(), 7);
            T.True(b.XueElem.All(e => e == 2) && b.XueCap0.All(c => c == 7), "指定窍穴照抄");
        });
        T.Case("吸纳：凡人吸不进；只吸已开窍穴的属性，存满就停；守恒", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Earth);   // 土气最浓处（木气 1b-3 才有，处处都稀）
            var m = TH.Person(s, vx, vy, 20, TH.None(), 0);
            T.Near(0, s.Cultivate(m), 1e-9, "凡人");
            var a = TH.Cultivator(s, vx, vy, 4); for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            double worst = 0;
            for (int k = 0; k < 3000 && a.QiE[4] < a.CapOf(4) - 1e-3; k++)
            {
                s.Field.Step();                                   // 天地流转（地上地下互换、扩散，本身守恒；不计入）
                double t0 = TH.Total(s); s.Cultivate(a);
                worst = Math.Max(worst, Math.Abs(TH.Total(s) - t0));
            }
            T.Near(a.CapOf(4), a.QiE[4], 1e-3, "土存满");
            T.True(a.QiE[0] + a.QiE[1] + a.QiE[2] + a.QiE[3] == 0, "别的属性一点不进");
            T.Near(0, s.Cultivate(a), 1e-9, "存满后吸不进");
            T.True(worst < 1e-2, $"打坐每一步守恒（最大偏差 {worst}）");
        });
        T.Case("引气入体：灵气灌进未开的亲近窍穴，灌满天生容量开第一个窍；守恒", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Earth);   // 用土气最浓处（木气 1b-3 才有树木托着，处处都稀）
            var el = TH.None(); el[10] = 4; el[20] = 4; el[5] = 1;
            var a = TH.Person(s, vx, vy, 20, el, 5);
            double worst = 0;
            for (int k = 0; k < 3000 && a.Opened == 0; k++)
            {
                s.Field.Step();
                double t1 = TH.Total(s); s.Cultivate(a);
                worst = Math.Max(worst, Math.Abs(TH.Total(s) - t1));
            }
            T.Eq(1, a.Opened, "开了一个");
            int i = Enumerable.Range(0, 36).First(a.IsOpen);
            T.Eq(4, a.XueElem[i], "此处土气浓、木气稀：开的是土窍");
            T.Near(5, a.XueCap[i], 1e-5, "容量 = 天生容量");
            T.True(a.QiE[4] >= 5 - 1e-3, "灌进去的成了存量");
            T.True(a.Life >= 85, "开窍成练气，寿元按练气");
            for (int k = 0; k < 50; k++) s.Cultivate(a);
            T.Eq(1, a.Opened, "开了第一个以后，不再引气入体（之后要冲穴）");
            T.True(worst < 1e-2, $"每一步守恒（最大偏差 {worst}）");
        });
        T.Case("冲穴：不亲近的冲不得；隔一个未开窍穴散 10%；灌满就开；散失回到天地", () =>
        {
            var s = TH.Sim();
            var el = TH.None(); el[10] = 1; el[13] = 1; el[14] = 3;   // 10-11-13，11 不亲近
            var a = TH.Person(s, 30, 30, 20, el, 10);
            s.OpenXue(a, 10); a.QiE[1] = 10;
            T.True(!s.CanTarget(a, 11), "不亲近");
            T.Eq(0f, s.Push(a, 11, 5).Drawn, "推不进不亲近的窍穴");
            double t0 = TH.Total(s);
            var r = s.Push(a, 13, 100);
            T.Near(10, r.Drawn, 1e-4, "存量只有 10，全推出去"); T.Near(9, r.Arrived, 1e-4, "到了 9"); T.True(!r.Opened, "还差 1");
            T.Near(9, a.XueFill[13], 1e-4, "灌进 9");
            T.Near(t0, TH.Total(s), 1e-2, "散失回到天地");
            a.QiE[1] = 5; t0 = TH.Total(s);
            r = s.Push(a, 13, 100);
            T.True(r.Opened && a.IsOpen(13), "灌满开穴");
            T.Near(1 / 0.9, r.Drawn, 1e-3, "只取够数的");
            T.Near(5 - 1 / 0.9 + 10, a.QiE[1], 1e-3, "新窍的灵气成了存量");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("冲穴：五行转化——木推相邻的火窍，到达九成", () =>
        {
            var s = TH.Sim();
            var el = TH.None(); el[10] = 1; el[11] = 3;
            var a = TH.Person(s, 30, 30, 20, el, 10);
            s.OpenXue(a, 10); a.QiE[1] = 10;
            var r = s.Push(a, 11, 4);
            T.Near(3.6, r.Arrived, 1e-4, "相生损 10%");
            T.Near(6, a.QiE[1], 1e-4, "从木里取");
        });
        T.Case("引导：绿区推得进；过红线伤经脉——存量散三成、目标灌进的散一半、半年冲不得、改选别的；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 10, 10);
            a.Meditating = true; a.LastGain = 1;
            T.True(s.SetTarget(a, 11), "设目标");
            var g = s.Guide(a, 1, 0.6f, 1);
            T.True(g.Added > 0 && a.XueFill[11] > 0, "推进去了");
            double t0 = TH.Total(s); float q0 = a.Qi, f0 = a.XueFill[11];
            g = s.Guide(a, 1, 0.99f, 1);
            T.True(g.Hurt && s.Hurt(a, 11), "受损");
            T.Near(q0 * 0.7, a.Qi, 1e-3, "存量散三成");
            T.Near(f0 * 0.5, a.XueFill[11], 1e-3, "目标里灌进的散一半");
            T.True(a.XueTarget != 11, "改选别的");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("身死：存量、半灌的窍穴、肉身、丹田、金丹，一身灵气全散回天地", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            a.Body = 30; a.Dantian = 20; a.Core = 5; a.XueFill[20] = 3;
            double t0 = TH.Total(s);
            s.Die(a, "old");
            T.Near(0, WorldSim.BodyQi(a), 1e-9, "体内一点不剩");
            T.Near(t0, TH.FieldSum(s), 1e-2, "全回到灵气场");
        });
        T.Case("由窍穴算出：已开窍穴数、容量、神识、灵根", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 10, 10, 11, 13);
            T.Eq(3, a.Counts[1], "木窍 3"); T.Near(30, a.CapSum, 1e-4, "容量合计");
            T.Near(40 + 6 * Math.Sqrt(30), a.Shenshi, 1e-3, "神识");
            a.Body = 120; T.Near(40 + 6 * Math.Sqrt(30) + 40, a.Shenshi, 1e-3, "肉身浓度 2 加 40");
            T.Eq(Element.Wood, a.LG.Dominant, "灵根主属性");
            T.Near(Math.Pow(30 / 150.0, 1.3), a.Eff[1], 1e-5, "效率");
        });
    }
}
