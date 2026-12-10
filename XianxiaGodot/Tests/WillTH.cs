// 3b 决策测试搭架：人、心、意、记忆注入（感知另有测试，这里直接往心里记事实）
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Volition;
using Xianxia.Act;
using Xianxia.Sense;

public static class WTH
{
    public const long Tk = 100;
    public static float M(float cell) => cell * WorldField.CellMeters;   // 大格 → 米
    public static Body Man(Bodies bs, float x, float y, float age = 25, float reserve = 18)
    { var b = bs.Add(new Body { X = x, Y = y, Age = age, Life = 70 }); b.Reserve = reserve; b.ProtRes = BodyRules.ProtResMonths * BodyRules.ProtNeed(b); return b; }
    // 穿上冬衣（BTH.W 此时约 −2 °C：光身子要抖、体温往下掉，决策就不再是「不缺」）：两层带毛兽皮约 4 clo（极地冬衣量级）
    public static void Dress(Body b)
    {
        var w = BTH.W; if (w?.Matter == null) return;
        for (int k = 0; k < 2; k++)
        {
            var t = w.Matter.Make(Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1), (Comp.Protein, 2.5f), (Comp.Fat, 0.3f), (Comp.Water, 0.2f));
            t.At = Where.Body; t.Holder = b.Id; t.Block = 0.1f; t.Worn = true;
        }
    }
    public static Body Beast(Bodies bs, int sp, float x, float y, float mass)
    { var b = bs.Add(new Body { X = x, Y = y, Age = 3, Life = 10, Species = sp, Mass = mass }); b.Reserve = mass * 0.1f; return b; }
    // 记一样地上的东西：亲见 via 空；听说 via = {说的人}
    public static Fact Saw(Mind m, Thing t, float mx, float my, params int[] via)
    {
        m.Note(new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Looks", Value = (int)Matter.Looks(t), Tick = Tk, X = mx, Y = my, Clarity = 20, Via = via }, Tk);
        return m.Note(new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = t.Holder, Tick = Tk, X = mx, Y = my, Clarity = 20, Via = via }, Tk);
    }
    public static void SeeBody(Mind m, Body o, long tk = Tk)
        => m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "X,Y", Value = (M(o.X), M(o.Y)), Tick = tk, X = M(o.X), Y = M(o.Y), Clarity = 20 }, tk);
    public static void Parent(Mind m, Body child, Body mom)
        => m.Note(new Fact { Of = Subject.Body, Id = child.Id, Prop = "MotherId", Value = mom.Id, Tick = Tk, Clarity = 20 }, Tk);
    public static Thing Food(WorldField w, Body holder, Comp c, float kg)
    {
        var t = w.Matter.Make((int)(holder?.X ?? 0), (int)(holder?.Y ?? 0), (c, kg * 0.3f), (Comp.Water, kg * 0.7f));
        if (holder != null) { t.At = Where.Body; t.Holder = holder.Id; }
        return t;
    }
    public static Thing Ground(WorldField w, int fx, int fy, Comp c, float kg) => w.Matter.Make(fx, fy, (c, kg * 0.3f), (Comp.Water, kg * 0.7f));
    // 瘦肉：兔肉约 水 76 %、蛋白 21 %、脂 3 %（USDA）；谷：水 12 %、糖 76 %、蛋白 10 %、纤维 2 %
    public static Thing Meat(WorldField w, Body holder, float kg, float fat = 0.03f)
    {
        var t = w.Matter.Make((int)(holder?.X ?? 0), (int)(holder?.Y ?? 0), (Comp.Protein, kg * 0.21f), (Comp.Fat, kg * fat), (Comp.Water, kg * (0.79f - fat)));
        if (holder != null) { t.At = Where.Body; t.Holder = holder.Id; }
        return t;
    }
    public static Thing Grain(WorldField w, Body holder, float kg, bool cooked = true)
    {
        var t = w.Matter.Make((int)(holder?.X ?? 0), (int)(holder?.Y ?? 0), (Comp.Sugar, kg * 0.76f), (Comp.Protein, kg * 0.10f), (Comp.Fiber, kg * 0.02f), (Comp.Water, kg * 0.12f));
        t.Cook = cooked ? 1 : 0;
        if (holder != null) { t.At = Where.Body; t.Holder = holder.Id; }
        return t;
    }
}
