// 食物：野生谷果按季生长、成熟才能采、采狠了来年少；种植按地力和照料出产；谷果按各自速率腐坏；守恒
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class FoodTests
{
    static int FertileCell(WorldSim s) => TH.FertileArea(s);
    static int OtherFertileCell(WorldSim s, int not) { int best = not == 0 ? 1 : 0; for (int i = 0; i < s.Fertility.Length; i++) if (i != not && s.Fertility[i] > s.Fertility[best]) best = i; return best; }
    static void NextMonth(WorldSim s, params Agent[] who) { s.Field.Tick++; foreach (var a in who) a.Gathered = 0; s.StepFood(); }

    public static void Register()
    {
        T.Case("野生谷：秋天成熟前采不到；成熟后在身边 ForageR 格内采；成人一月最多 90 斤、孩童 45", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            var kid = TH.Person(s, x, y, 10, TH.None(), 0);
            while (s.Month != 8) NextMonth(s, a, kid);
            T.True(s.Gather(a, FoodKind.Grain, 50) == null, "八月：还没熟");
            NextMonth(s, a, kid);
            float one = s.WildRipe[0][c], area = s.ForageRipe(x, y, FoodKind.Grain);
            T.True(one < 5 && area > 200, $"一格野地只结 {one:F1} 斤，身边一片 {area:F0} 斤");
            var g = s.Gather(a, FoodKind.Grain, 500);
            T.True(g != null && Math.Abs(g.Jin - 90) < 1e-3, $"成人一月最多 90 斤：{g?.Jin}");
            T.Near(area - 90, s.ForageRipe(x, y, FoodKind.Grain), 1e-2, "从身边一片里采走");
            T.True(s.Gather(a, FoodKind.Grain, 500) == null, "力气用尽");
            T.Near(45, s.Gather(kid, FoodKind.Grain, 500).Jin, 1e-3, "孩童减半");
            T.True(a.Foods.Contains(g), "采到的在身上");
        });
        T.Case("采集范围：只采 ForageR 格内，按各格成熟量比例；灵气跟着走、守恒", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            while (s.Month != 10) NextMonth(s, a);
            var before = (float[])s.WildRipe[0].Clone();
            double t0 = TH.Total(s);
            float area = s.ForageRipe(x, y, FoodKind.Grain);
            var g = s.Gather(a, FoodKind.Grain, 30);
            T.Near(30, g.Jin, 1e-3, "采 30 斤");
            float frac = 30 / area; int touchedOut = 0;
            for (int i = 0; i < before.Length; i++)
            {
                float d = before[i] - s.WildRipe[0][i];
                float cx = i % WorldField.GW + 0.5f, cy = i / WorldField.GW + 0.5f;
                bool inR = Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= WorldSim.ForageR;
                if (!inR && d != 0) touchedOut++;
                if (inR) T.Near(before[i] * frac, d, 1e-3, "按比例");
            }
            T.Eq(0, touchedOut, "范围外不动");
            T.Near(t0, TH.Total(s), 1e-3, "守恒");
        });
        T.Case("野生谷：采狠了，来年少", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            while (s.Month != 10) NextMonth(s, a);
            float ripe1 = s.WildRipe[0][c];
            T.True(ripe1 > 1, $"头一年成熟 {ripe1:F1} 斤");
            for (int k = 0; k < 200 && s.ForageRipe(x, y, FoodKind.Grain) > 0.01f; k++) { a.Gathered = 0; s.Gather(a, FoodKind.Grain, 999); }
            for (int k = 0; k < 12; k++) NextMonth(s, a);
            T.True(s.WildRipe[0][c] < ripe1 * 0.3f, $"来年只剩 {s.WildRipe[0][c]:F2} 斤");
        });
        T.Case("种植：收成 = 25 × 地力 × 年景 × 照料系数（一格撒满 2 斤）；没人照料差很多；入冬没收就烂在地里", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var a = TH.Person(s, cx + 0.5f, cy + 0.5f, 30, TH.None(), 0);
            var seed = new Food { Kind = FoodKind.Grain, Jin = 4 }; a.Foods.Add(seed);
            var tended = s.Sow(a, seed, 2); var wild = s.Sow(a, seed, 2, cx + 3, cy);
            T.True(tended != null && wild != null && !a.Foods.Contains(seed), "种子全撒下");
            T.True(s.Sow(a, new Food { Kind = FoodKind.Grain, Jin = 2 }, 2, cx + 20, cy) == null, "WorkR 外撒不了");
            int ci = WorldField.Idx(cx, cy), wi = WorldField.Idx(cx + 3, cy);
            float f = s.Fertility[ci], fw = s.Fertility[wi];
            while (s.Month != 9) { s.Tend(a, tended); NextMonth(s, a); }
            T.True(tended.Ripe && wild.Ripe, "秋天成熟");
            T.Near(25 * f * s.Weather[ci], tended.Yield, 1e-2, "月月照料");
            T.Near(25 * fw * s.Weather[wi] * 0.3, wild.Yield, 1e-2, "从不照料");
            var got = s.Reap(a, tended);
            T.True(got != null && got.Jin > 0, "收进手里");
            for (int k = 0; k < 4; k++) NextMonth(s, a);
            T.True(!s.Crops.Contains(wild), "入冬没收：烂了");
        });
        T.Case("一格的地有限：撒 10 倍种子收成和撒满一样，多撒的白扔、灵气散回；两家同撒一格按种子分", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var a = TH.Person(s, cx + 0.5f, cy + 0.5f, 30, TH.None(), 0);
            var big = new Food { Kind = FoodKind.Grain, Jin = 20 }; big.Q[1] = 4; a.Foods.Add(big);
            var std = new Food { Kind = FoodKind.Grain, Jin = 2 }; std.Q[1] = 0.4f; a.Foods.Add(std);
            var h1 = new Food { Kind = FoodKind.Grain, Jin = 2 }; a.Foods.Add(h1);
            double t0 = TH.Total(s);
            var c10 = s.Sow(a, big, 20, cx, cy);
            T.Near(t0, TH.Total(s), 1e-3, "多撒的种子所含灵气散回，守恒");
            T.Near(WorldSim.SeedSat, c10.Seed, 1e-4, "只有饱和量落进地里");
            T.Near(0.4, c10.Q[1], 1e-4, "落地的种子带着自己那份灵气");
            T.True(!a.Foods.Contains(big), "20 斤全撒出去了");
            T.True(s.Sow(a, new Food { Kind = FoodKind.Grain, Jin = 1 }, 1, cx, cy) == null, "撒满的格再撒：全白扔");
            var c1 = s.Sow(a, std, 2, cx + 2, cy);
            var p1 = s.Sow(a, h1, 1, cx + 4, cy); var p2 = s.Sow(a, h1, 1, cx + 4, cy);
            T.True(p1 != null && p2 != null, "两块各 1 斤同在一格");
            while (s.Month != 9) { foreach (var cr in new[] { c10, c1, p1, p2 }) s.Tend(a, cr); NextMonth(s, a); }
            float k10 = s.Fertility[WorldField.Idx(cx, cy)] * s.Weather[WorldField.Idx(cx, cy)];
            float k1 = s.Fertility[WorldField.Idx(cx + 2, cy)] * s.Weather[WorldField.Idx(cx + 2, cy)];
            float kp = s.Fertility[WorldField.Idx(cx + 4, cy)] * s.Weather[WorldField.Idx(cx + 4, cy)];
            // 收成按成熟时（地力尚未扣减前）的地力算：反推回扣减前
            float pre = 1 / (1 - WorldSim.FertDrain);
            T.Near(c10.Yield / (k10 * pre), c1.Yield / (k1 * pre), 1e-2, "撒 20 斤和撒 2 斤一样");
            T.Near(p1.Yield, p2.Yield, 1e-4, "同格两块平分");
            T.Near(WorldSim.CropYield, (p1.Yield + p2.Yield) / (kp * pre), 1e-2, "同格合计 = 一格满种");
        });
        T.Case("地力：收一季掉一截，撂荒年年回升到天然地力", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var a = TH.Person(s, cx + 0.5f, cy + 0.5f, 30, TH.None(), 0);
            float f0 = s.Fertility[c];
            T.Near(f0, s.FertBase[c], 1e-6, "开天时 = 天然地力");
            for (int yr = 0; yr < 6; yr++)
            {
                var sd = new Food { Kind = FoodKind.Grain, Jin = 2 }; a.Foods.Add(sd);
                var cr = s.Sow(a, sd, 2);
                while (s.Month != 9) NextMonth(s, a);
                while (s.Month != 1) NextMonth(s, a);
            }
            float f6 = s.Fertility[c];
            T.True(f6 < f0 * 0.85f && f6 > f0 * 0.5f, $"连种六年：{f0:F2} → {f6:F2}");
            for (int k = 0; k < 12 * 10; k++) NextMonth(s, a);
            T.True(s.Fertility[c] > f6 + (f0 - f6) * 0.8f, $"撂荒十年回到 {s.Fertility[c]:F2}");
        });
        T.Case("照料：一个月最多照料 150 格（孩童 75），再多伺候不过来", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var a = TH.Person(s, cx + 0.5f, cy + 0.5f, 30, TH.None(), 0);
            while (s.Month != 4) NextMonth(s, a);
            int ok = 0;
            for (int i = 0; i < 200; i++) { var cr = new Crop { X = cx, Y = cy, Seed = 0.01f }; s.Crops.Add(cr); if (s.Tend(a, cr) && cr.TendTick == s.Field.Tick) ok++; }
            T.Eq(150, ok, "照料了 150 格");
        });
        T.Case("年景：每年重掷，成片，夹在 [0.6, 1.3]；野生和庄稼都乘它", () =>
        {
            var s = TH.Sim();
            float mn = s.Weather.Min(), mx = s.Weather.Max(), avg0 = s.Weather.Average();
            T.True(mn >= 0.6f && mx <= 1.3f, $"范围 {mn:F2}–{mx:F2}");
            float jump = 0; for (int i = 1; i < s.Weather.Length; i++) if (i % WorldField.GW != 0) jump = Math.Max(jump, Math.Abs(s.Weather[i] - s.Weather[i - 1]));
            T.True(jump < 0.05f, $"相邻格差 {jump:F3}");
            var avgs = new System.Collections.Generic.List<float> { avg0 };
            for (int k = 0; k < 12 * 6; k++) { s.Field.Tick++; s.StepFood(); if (s.Month == 1) avgs.Add(s.Weather.Average()); }
            T.True(avgs.Max() - avgs.Min() > 0.1f, $"年年不同：{string.Join(" ", avgs.Select(v => v.ToString("F2")))}");
        });
        T.Case("腐坏：谷每月损 1%，果每月烂一半；烂掉的灵气散回；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0);
            var g = new Food { Kind = FoodKind.Grain, Jin = 100 }; g.Q[1] = 10;
            var f = new Food { Kind = FoodKind.Fruit, Jin = 100 }; f.Q[1] = 10;
            a.Foods.Add(g); a.Foods.Add(f);
            double t0 = TH.Total(s);
            NextMonth(s, a);
            T.Near(99, g.Jin, 1e-3, "谷"); T.Near(50, f.Jin, 1e-3, "果");
            T.Near(t0, TH.Total(s), 1e-1, "守恒");
        });
        T.Case("一整年的野生谷果、庄稼：守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0);
            var seed = new Food { Kind = FoodKind.Grain, Jin = 10 }; seed.Q[2] = 1; a.Foods.Add(seed); s.Sow(a, seed, 10);
            double worst = 0;
            for (int k = 0; k < 14; k++) { double t0 = TH.Total(s); NextMonth(s, a); worst = Math.Max(worst, Math.Abs(TH.Total(s) - t0)); }
            T.True(worst < 0.5, $"每月最大偏差 {worst}");
        });
        T.Case("块根：四季能挖（冬春也有）；挖走的要慢慢长回；挖出来放不久；灵气守恒", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            while (s.Month != 2) NextMonth(s, a);
            float area = s.ForageRipe(x, y, FoodKind.Root);
            T.True(area > 100, $"二月（青黄不接）身边能挖 {area:F0} 斤");
            double t0 = TH.Total(s);
            var r = s.Gather(a, FoodKind.Root, 500);
            T.True(r != null && Math.Abs(r.Jin - 90) < 1e-3, $"受力气限制：{r?.Jin}");
            T.True(Math.Abs(TH.Total(s) - t0) < 1e-3, "挖出来灵气跟着走");
            float left = s.ForageRipe(x, y, FoodKind.Root);
            NextMonth(s, a);   // 三月开始长
            float grown = s.ForageRipe(x, y, FoodKind.Root);
            T.True(grown > left && grown < area, $"慢慢长回：{left:F0} → {grown:F0}（原 {area:F0}）");
            T.True(r.Jin < 90 * 0.9f, $"挖出来放一个月就损耗：{r.Jin:F1}");
            T.Near(WorldSim.WildRootCap * s.Fertility[c], s.WildRipe[2][c], WorldSim.WildRootCap * 1.3, "一格存量不过上限 × 地力 × 年景");
        });
        T.Case("块根：两年不挖，存量稳定在上限附近；冬天不长也不烂", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s);
            while (s.Month != 11) NextMonth(s);
            for (int k = 0; k < 24; k++) NextMonth(s);
            float v11 = s.WildRipe[2][c];
            NextMonth(s);
            T.Near(v11, s.WildRipe[2][c], 1e-4, "十二月不长不烂");
            T.True(v11 <= WorldSim.WildRootCap * WorldSim.WeatherMax + 1e-3, $"不超上限：{v11}");
        });
    }
}
