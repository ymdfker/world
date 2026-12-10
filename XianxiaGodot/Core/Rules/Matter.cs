// 物质四律（阶段 1b-2b-1）之「组成」：一样东西 = 8 种基本成分各多少 kg + 五行灵气 + 温度 + 成块程度 + 熟化程度。
//   性质（重量、体积、热容、硬度、强度、能否烧、可消化）都由组成算出；木头、肉、陶、铁只是配比不同。
//   成分参数是物理参数表，不是规则；加新现象只改表。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Sense;

namespace Xianxia.Rules
{
    public enum Comp : byte { Water, Fiber, Sugar, Fat, Char, Mineral, Metal, Humus, Protein }   // 蛋白追加在末尾：旧下标不动

    public static class Comps
    {
        public const int N = 9;
        //                                      水     纤维   糖     脂     炭     矿物   金属   腐殖   蛋白
        public static readonly float[] Density = { 1000, 600, 1500, 950, 400, 2600, 7800, 1200, 1350 };          // kg/m³
        // 导热率 W/(m·K)（实心）：水 0.6；木材横纹 0.12–0.2 取 0.15、皮革 0.16、动物脂 0.2、干淀粉/糖 0.3、炭 0.1、干腐殖 0.25（ASHRAE Fundamentals 2017 第 33 章）；
        //   花岗岩等 2–3 取 2.5（Clauser & Huenges 1995）；青铜/铁 50–80 取 50
        public static readonly float[] K       = { 0.6f, 0.15f, 0.3f, 0.2f, 0.1f, 2.5f, 50, 0.25f, 0.16f };
        public const float KAir = 0.026f;   // 静止空气 W/(m·K)
        public static readonly float[] Cp      = { 4.2f, 1.7f, 1.3f, 2.5f, 0.8f, 0.8f, 0.45f, 1.5f, 1.6f };     // kJ/(kg·°C)
        public static readonly float[] Ignite  = { 1e9f, 300, 280, 250, 400, 1e9f, 1e9f, 1e9f, 250 };          // 燃点 °C
        public static readonly float[] HeatMJ  = { 0, 17, 16, 30, 30, 0, 0, 0, 17 };                          // 燃烧热 MJ/kg
        public static readonly float[] Hard    = { 0, 2, 1, 0.5f, 1, 5, 7, 0.5f, 0.5f };                        // 整块时的硬度
        public static readonly float[] Strong  = { 0, 40, 2, 5, 3, 30, 200, 1, 5 };                          // 整块时的强度
        public static readonly float[] Rot     = { 0, 0.002f, 0.15f, 0.05f, 0, 0, 0, 0, 0.3f };                // 20 °C、湿透时每天烂的速率（1/天）：生肉两三天坏（蛋白）；落叶一两年（纤维）
        public static readonly float[] Absorb  = { 0, 0.6f, 0.6f, 0.6f, 0.3f, 0.15f, 0, 0.6f, 0.6f };
        public static readonly int[] Organic  = { 1, 2, 3, 8 };      // 会烂、能吃的
        public static readonly int[] Burnable = { 1, 2, 3, 4, 8 };   // 能烧的          // 每 kg 干料散着时能吸多少 kg 水
        public static bool Fuel(int c) => Array.IndexOf(Burnable, c) >= 0;
        public const float FatK = 2.2f;   // 每 kg 脂的能量折糖当量：37 / 17 MJ/kg
        public const float CookT = 70, HotT = 60, SinterT = 800, SmeltT = 1100, MeltMetal = 1500;
        public const float WetMax = 0.25f;     // 含水超过这个点不着
        public const float WetOut = 0.35f;     // 烧着的东西含水超过这个就灭
    }

    public enum Where : byte { Ground, Body, Inside }

    public sealed class Thing
    {
        public int Id;
        public List<Mark> Marks;   // 痕迹；null 表示没有。CopyState 不复制
        public readonly float[] C = new float[Comps.N];
        public readonly float[] Qi = new float[5];
        public float Temp = 15, Block, Cook;
        public float Stripped; public int StripBy;   // 穿着的被人往下扒：已扒了几秒、谁在扒（见 Work.Pull）
        public bool Burning, Sealed;               // Sealed：所在容器密封（没有空气）
        public Where At; public int Fx, Fy, Holder;   // Fx, Fy 只对地上的东西有意义；在身上的东西的位置由持有者推出（Matter.Pos），不存副本
        public bool Worn;                          // 在身上时：穿着（保温）；换手、放下即脱
        public bool Stowed;                        // 在身上时：false 拿在手里（看得见），true 收在囊中（看不见）
        public float Edge;                         // 着力处接触面积 m²；0 = 按体积估（钝）。锋利 = 接触面小
        public float Notch, Dry0;                  // 缺口累计削去 kg；开缺口时的干料（断的判据）。CopyState 不复制

        public float Mass { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k]; return s; } }
        public float Dry => Mass - C[(int)Comp.Water];
        public float Moisture { get { float m = Mass; return m > 0 ? C[(int)Comp.Water] / m : 0; } }
        public float HeatCap { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k] * Comps.Cp[k]; return s; } }
        public float Volume { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k] / Comps.Density[k]; return s; } }
        public float FuelMass { get { float s = 0; foreach (int c in Comps.Burnable) s += C[c]; return s; } }
        public float IgniteAt { get { float t = 1e9f; foreach (int k in Comps.Burnable) if (C[k] > 0.05f * Dry) t = Math.Min(t, Comps.Ignite[k]); return t; } }
        public float Hardness => Weighted(Comps.Hard) * (0.3f + 0.7f * Block);
        public float Strength => Weighted(Comps.Strong) * (0.1f + 0.9f * Block);
        public float Contact => Edge > 0 ? Edge : 0.1f * MathF.Pow(Math.Max(1e-6f, Volume), 2f / 3);
        public float Starch => C[2] * (0.5f + 0.5f * Cook);                        // 生淀粉只化一半
        public float Protein => C[8] * (0.9f + 0.1f * Cook);                       // 生肉蛋白约 90 % 可消化
        public float FatE => Comps.FatK * C[3] * (0.9f + 0.1f * Cook);
        public float Digestible => Starch + FatE + Protein;                        // 看上去能吃多少（总能含蛋白，糖当量 kg）
        float Weighted(float[] p) { float d = Dry; if (d <= 0) return 0; float s = 0; for (int k = 1; k < Comps.N; k++) s += C[k] * p[k]; return s / d; }
        public Thing CopyState() { var t = new Thing { Temp = Temp, Block = Block, Cook = Cook, Sealed = Sealed, At = At, Fx = Fx, Fy = Fy, Holder = Holder, Stowed = Stowed, Edge = Edge }; return t; }
    }

    public sealed partial class Matter
    {
        readonly WorldField _f;
        public readonly List<Thing> All = new List<Thing>();
        public readonly float[] Humus;            // 还给各大格土里的腐殖（kg），1b-3 植物生长读它
        int _next = 1;

        public Matter(WorldField f) { _f = f; Humus = new float[WorldField.GW * WorldField.GH]; }
        Shape S => _f.Shape; Climate Cl => _f.Climate; Water W => _f.Water;

        public Thing Add(Thing t) { t.Id = _next++; All.Add(t); if (t.At == Where.Ground && S != null && Shape.InFine(t.Fx, t.Fy)) S.Touch(Shape.BigOf(t.Fx, t.Fy)); return t; }   // 图外没有地形格可动
        public void Remove(Thing t) => All.Remove(t);
        public Thing Make(int fx, int fy, params (Comp c, float kg)[] parts)
        {
            var t = new Thing { At = Where.Ground, Fx = fx, Fy = fy };
            foreach (var (c, kg) in parts) t.C[(int)c] += kg;
            return Add(t);
        }
        // 东西在哪（米）：地上按所在细格；在身上就是持有者的位置（随身体走）。持有者找不到（死了、没接上）就退回最后的交接处
        public (float x, float y) Pos(Thing t)
        {
            if (t.At != Where.Ground && t.Holder != 0 && _f?.BodyAt != null && _f.BodyAt(t.Holder) is (float, float) p) return p;
            return (t.Fx + 0.5f, t.Fy + 0.5f);
        }
        public (int fx, int fy) Cell(Thing t) { var (x, y) = Pos(t); return (Math.Clamp((int)MathF.Floor(x), 0, Shape.FW - 1), Math.Clamp((int)MathF.Floor(y), 0, Shape.FH - 1)); }

        public IEnumerable<Thing> At(int fx, int fy) => All.Where(t => t.At == Where.Ground && t.Fx == fx && t.Fy == fy);

        // 合并：b 并进 a。质量、灵气相加；温度按热容加权；成块、熟化按量加权
        public bool Merge(Thing a, Thing b)
        {
            if ((a.Marks != null && a.Marks.Count > 0) || (b.Marks != null && b.Marks.Count > 0)) return false;   // 带痕迹的各是各
            float ma = a.Mass, mb = b.Mass, ha = a.HeatCap, hb = b.HeatCap;
            if (ha + hb > 0) a.Temp = (a.Temp * ha + b.Temp * hb) / (ha + hb);
            if (ma + mb > 0) { a.Block = (a.Block * ma + b.Block * mb) / (ma + mb); a.Cook = (a.Cook * ma + b.Cook * mb) / (ma + mb); }
            for (int k = 0; k < Comps.N; k++) a.C[k] += b.C[k];
            for (int e = 0; e < 5; e++) a.Qi[e] += b.Qi[e];
            a.Burning |= b.Burning;
            Remove(b);
            return true;
        }

        // 天然料：堆积密度（kg/m³）与配比、成块程度
        static (float bulk, (Comp, float)[] mix, float block) Natural(Mat m) => m switch
        {
            Mat.Soil    => (1500, new[] { (Comp.Mineral, 0.80f), (Comp.Humus, 0.05f), (Comp.Water, 0.15f) }, 0.1f),
            Mat.Gravel  => (1800, new[] { (Comp.Mineral, 0.95f), (Comp.Water, 0.05f) }, 0.2f),
            Mat.Stone   => (2600, new[] { (Comp.Mineral, 1f) }, 1f),
            Mat.Igneous => (2800, new[] { (Comp.Mineral, 1f) }, 1f),
            Mat.Ore     => (3200, new[] { (Comp.Mineral, 0.85f), (Comp.Metal, 0.15f) }, 1f),
            Mat.Thatch  => (100,  new[] { (Comp.Fiber, 0.85f), (Comp.Water, 0.15f) }, 0.3f),
            Mat.Wood    => (600,  new[] { (Comp.Fiber, 0.70f), (Comp.Water, 0.30f) }, 1f),
            _ => (1500, new[] { (Comp.Mineral, 1f) }, 0.1f),
        };
        public static float BulkDensity(Mat m) => Natural(m).bulk;

        // vol m³ 的天然料变成一样东西（未登记）
        public static Thing FromMat(Mat m, float vol)
        {
            var (bulk, mix, block) = Natural(m);
            var t = new Thing { Block = block };
            foreach (var (c, f) in mix) t.C[(int)c] += vol * bulk * f;
            return t;
        }

        // 东西最像哪种天然料（堆回地上时用）
        public static Mat MatOf(Thing t)
        {
            float d = Math.Max(1e-6f, t.Dry);
            if (t.C[(int)Comp.Fiber] / d > 0.5f) return t.Block > 0.6f ? Mat.Wood : Mat.Thatch;
            if (t.C[(int)Comp.Metal] / d > 0.05f) return Mat.Ore;
            if (t.Block > 0.6f) return Mat.Stone;
            return t.C[(int)Comp.Humus] / d > 0.02f || t.Moisture > 0.1f ? Mat.Soil : Mat.Gravel;
        }

        // 挖：挖出的料变成东西，放在这格地上
        public List<Thing> Dig(int fx, int fy, float depth)
        {
            var got = new List<Thing>();
            foreach (var kv in S.Dig(fx, fy, depth))
            {
                var t = FromMat(kv.Key, kv.Value); t.At = Where.Ground; t.Fx = fx; t.Fy = fy;
                t.Temp = AirTemp(t, 1);
                got.Add(Add(t));
            }
            if (got.Count > 0)
            {
                Traces.Leave(S, new Trace { Fx = fx, Fy = fy, Is = Stuff.Loose, Depth = depth, Size = 1, Tick = _f.Tick });   // 翻动过的土：挖多深就多深
                Emit(fx, fy, new Signal { Sound = 65, Show = 1, What = new Change { Of = Subject.Cell, Id = fy * Shape.FW + fx, Prop = "Dug" } });
            }
            return got;
        }

        // 堆：东西按最像的天然料、按那种料的堆积密度折成体积，铺到细格上，离开东西表
        public bool PileBack(Thing t, int fx, int fy)
        {
            var m = MatOf(t);
            if (!S.Pile(fx, fy, m, t.Mass / BulkDensity(m))) return false;
            int big = Shape.BigOf(fx, fy);
            for (int e = 0; e < 5; e++) _f.Under[e][big] += t.Qi[e];   // 埋进土里的灵气归地下
            Remove(t);
            return true;
        }

        // 东西所在处的气温：屋里用屋温，否则用当地气温
        public float AirTemp(Thing t, int month)
        {
            var (fx, fy) = Cell(t);
            int big = Shape.BigOf(fx, fy);
            int room = S != null ? S.RoomAt(fx, fy) : 0;
            if (room > 0) return S.RoomTemp(room);
            return Cl.Temp(big, month, _f.Anomaly != null ? _f.Anomaly[big] : 0);
        }
        bool InRoom(Thing t) { var (fx, fy) = Cell(t); return S != null && S.RoomAt(fx, fy) > 0; }
        float WaterDepth(Thing t) { var (fx, fy) = Cell(t); var p = S?.Get(Shape.BigOf(fx, fy)); return p != null ? p.Depth[Shape.LocalOf(fx, fy)] : 0; }
    }
}
