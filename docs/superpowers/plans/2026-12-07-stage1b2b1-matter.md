# 阶段 1b-2b-1「物质四律」 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 Rules 层实现物质四律——组成、热、变化、力——让腐坏、晾干、做饭、燃烧蔓延、烧炭、烧陶、冶炼、工具、搬运都作为它们的实例出现，并有无头测试守着。

**Architecture:** 新增 `Matter`（东西表，partial 分四个文件：成分与东西、慢变（每月）、热区（每分钟）、力）。东西放在 1b-2a 的细格上，读 `Climate` 气温/降雨/风、`Shape` 屋子/水深、`Water` 记水账、`WorldField` 灵气格。`WorldField` 持有 `Matter`，每月在 `Shape.Step` 后调 `Matter.StepMonth`。

**Tech Stack:** C# 9，无 Unity 依赖；无头测试 `Tests/Sim/run.sh`。

**Spec:** `docs/superpowers/specs/2026-12-07-stage1b2b1-things-design.md`

---

## 工作环境（必读）

- 开发仓库：`/tmp/xx_par/main`（git；提交 `git -c user.name=x -c user.email=x@local commit`）。路径都相对它。
- 无头测试：`bash Tests/Sim/run.sh`（慢，几分钟）。**用户要求：不要每步都跑全量。** 每个任务写完代码后只做编译检查：`bash Tests/Sim/run.sh 2>&1 | grep -m3 "error"`（有编译错会先报），全部任务做完再统一跑一遍全量。
- 3D 编译：`bash /tmp/xx_main_build/build.sh ed 2>&1 | tail -2`（末两行 `rt errors: 0`、`ed errors: 0`）。
- 已有接口：
  - `WorldField`：`GW, GH, Idx`，`Terrain`(Land)、`Climate`、`Water`、`Shape`，`Field[e][i]`（天地灵气）、`Under[e][i]`（地下灵气），`Anomaly[i]`（可能为 null），`Tick`，`Init()`，`Step()`。
  - `Climate.Temp(i, month, anomaly)`、`Rain(i, month, anomaly)`（mm/月）、`WindSpeed(i, month)`。
  - `Water.Surf[i]`（m³）、`Water.Sea`（double，m³；蒸发归海）、`TotalVolume()`。
  - `Shape`：`BigOf(fx,fy)`、`LocalOf`、`Get(big)`、`Patch.Depth[k]`、`RoomAt`、`RoomTemp(id)`、`SurfaceAt`、`Dig(fx,fy,depth)→Dictionary<Mat,float>`（m³）、`Pile(fx,fy,Mat,vol)`、`Place`、`PartAt`、`Part{Kind,M,Vol}`、私有 `AfterPartsChanged(fx,fy)`。
  - `Mat { Soil, Gravel, Stone, Igneous, Ore, Thatch, Wood }`。
- 单位：kg、°C、kJ、分钟、月。

## 文件结构

| 文件 | 职责 |
|---|---|
| Create `Assets/Scripts/Rules/Matter.cs` | 成分表 `Comps`、`Thing`、`Matter` 存储/合并/天然料换算/与 Shape 的挖堆衔接 |
| Create `Assets/Scripts/Rules/Matter.Month.cs` | 慢变：气温、淋湿、晾干、腐坏、腐殖与灵气还格 |
| Create `Assets/Scripts/Rules/Matter.Hot.cs` | 热区：燃烧/烧炭、蔓延（风、雨）、沸腾、熟化、烧结、冶炼、熔流、构件着火、热账 |
| Create `Assets/Scripts/Rules/Matter.Force.cs` | 硬度强度、切削、断裂、搬运 |
| Modify `Assets/Scripts/Rules/Shape.Parts.cs` | 加 `TakePart`（构件整个取走、不留料） |
| Modify `Assets/Scripts/Rules/WorldField.cs` | 持有 `Matter`，每月调用 |
| Create `Tests/Sim/MatterTests.cs` | 全部测试 |

---

### Task 1: 成分、东西、合并、天然料换算、挖堆衔接

**Files:** Create `Assets/Scripts/Rules/Matter.cs`、`Tests/Sim/MatterTests.cs`

- [ ] **Step 1: 测试**

```csharp
// 物质四律（阶段 1b-2b-1）：组成、热、变化、力
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class MatterTests
{
    static WorldField _f;
    static WorldField F { get { if (_f == null) { _f = new WorldField { Seed = 4 }; _f.Init(); } return _f; } }
    static int _pick;
    // 取一块没动过的平地大格，返回它中心细格坐标；每次调用取不同的格
    static (int fx, int fy, int big) Flat()
    {
        var f = F; int n = WorldField.GW * WorldField.GH, skip = _pick++;
        for (int i = 0; i < n; i++)
        {
            if (f.Terrain.Height[i] < 50 || f.Terrain.Slope[i] > 0.05f || f.Shape.Owned[i] || f.Water.Surf[i] > 1) continue;
            if (skip-- > 0) continue;
            return (i % WorldField.GW * 10 + 5, i / WorldField.GW * 10 + 5, i);
        }
        throw new Exception("没有平地");
    }
    static Thing Wood(Matter m, int fx, int fy, float kg = 10, float wet = 0.1f)
        => m.Make(fx, fy, (Comp.Fiber, kg * (1 - wet)), (Comp.Water, kg * wet));
    static double QiAll(WorldField f, Matter m)
    {
        double s = 0; for (int e = 0; e < 5; e++) { foreach (var v in f.Field[e]) s += v; foreach (var v in f.Under[e]) s += v; }
        foreach (var t in m.All) s += t.Qi.Sum(); return s;
    }

    public static void Register()
    {
        T.Case("组成：性质由成分算出；合并守恒；天然料换算；挖出来是东西，堆回去再挖量对得上", () =>
        {
            var m = new Matter(F); var (fx, fy, _) = Flat();
            var a = m.Make(fx, fy, (Comp.Fiber, 6), (Comp.Water, 4)); a.Temp = 10; a.Qi[1] = 2;
            var b = m.Make(fx, fy, (Comp.Fiber, 10)); b.Temp = 30; b.Qi[1] = 3; b.Block = 1;
            T.Near(10, a.Mass, 1e-4, "重量 = 成分之和");
            T.Near(0.4, a.Moisture, 1e-4, "含水");
            T.True(b.Hardness > a.Hardness, "成块的更硬");
            float h = a.HeatCap * a.Temp + b.HeatCap * b.Temp, cap = a.HeatCap + b.HeatCap;
            m.Merge(a, b);
            T.Near(20, a.Mass, 1e-4, "合并质量守恒"); T.Near(5, a.Qi[1], 1e-4, "合并灵气守恒");
            T.Near(h / cap, a.Temp, 1e-3, "温度按热容加权");
            T.True(!m.All.Contains(b), "并掉的那份没了");
            var ore = Matter.FromMat(Mat.Ore, 1);
            T.True(ore.C[(int)Comp.Metal] > 0 && ore.C[(int)Comp.Mineral] > ore.C[(int)Comp.Metal], "矿石 = 矿物里含金属");
            var dug = m.Dig(fx + 2, fy, 1.2f);
            float kg = dug.Sum(t => t.Mass);
            T.True(kg > 1000 && dug.All(t => t.At == Where.Ground && t.Fx == fx + 2), "挖出 1.2 m³，一千多公斤的东西放在坑边");
            foreach (var t in dug.ToList()) m.PileBack(t, fx + 2, fy);
            T.Near(kg, m.Dig(fx + 2, fy, 1.2f).Sum(t => t.Mass), kg * 1e-3, "堆回去再挖，量对得上");
        });
    }
}
```

- [ ] **Step 2: 实现 `Matter.cs`**

```csharp
// 物质四律（阶段 1b-2b-1）之「组成」：一样东西 = 8 种基本成分各多少 kg + 五行灵气 + 温度 + 成块程度 + 熟化程度。
//   性质（重量、体积、热容、硬度、强度、能否烧、可消化）都由组成算出；木头、肉、陶、铁只是配比不同。
//   成分参数是物理参数表，不是规则；加新现象只改表。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public enum Comp : byte { Water, Fiber, Sugar, Fat, Char, Mineral, Metal, Humus }

    public static class Comps
    {
        public const int N = 8;
        //                                      水     纤维   糖     脂肉   炭     矿物   金属   腐殖
        public static readonly float[] Density = { 1000, 600, 1500, 950, 400, 2600, 7800, 1200 };          // kg/m³
        public static readonly float[] Cp      = { 4.2f, 1.7f, 1.3f, 2.5f, 0.8f, 0.8f, 0.45f, 1.5f };     // kJ/(kg·°C)
        public static readonly float[] Ignite  = { 1e9f, 300, 280, 250, 400, 1e9f, 1e9f, 1e9f };          // 燃点 °C
        public static readonly float[] HeatMJ  = { 0, 17, 16, 30, 30, 0, 0, 0 };                          // 燃烧热 MJ/kg
        public static readonly float[] Hard    = { 0, 2, 1, 0.5f, 1, 5, 7, 0.5f };                        // 整块时的硬度
        public static readonly float[] Strong  = { 0, 40, 2, 5, 3, 30, 200, 1 };                          // 整块时的强度
        public static readonly float[] Rot     = { 0, 0.02f, 0.5f, 0.6f, 0, 0, 0, 0 };                    // 20 °C、湿透时每月烂掉的比例
        public static readonly float[] Absorb  = { 0, 0.6f, 0.6f, 0.6f, 0.3f, 0.15f, 0, 0.6f };          // 每 kg 干料散着时能吸多少 kg 水
        public static bool Fuel(int c) => c == (int)Comp.Fiber || c == (int)Comp.Sugar || c == (int)Comp.Fat || c == (int)Comp.Char;
        public const float CookT = 70, HotT = 60, SinterT = 800, SmeltT = 1100, MeltMetal = 1500;
        public const float WetMax = 0.25f;     // 含水超过这个点不着
        public const float WetOut = 0.35f;     // 烧着的东西含水超过这个就灭
    }

    public enum Where : byte { Ground, Body, Inside }

    public sealed class Thing
    {
        public int Id;
        public readonly float[] C = new float[Comps.N];
        public readonly float[] Qi = new float[5];
        public float Temp = 15, Block, Cook;
        public bool Burning, Sealed;               // Sealed：所在容器密封（没有空气）
        public Where At; public int Fx, Fy, Holder;

        public float Mass { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k]; return s; } }
        public float Dry => Mass - C[(int)Comp.Water];
        public float Moisture { get { float m = Mass; return m > 0 ? C[(int)Comp.Water] / m : 0; } }
        public float HeatCap { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k] * Comps.Cp[k]; return s; } }
        public float Volume { get { float s = 0; for (int k = 0; k < Comps.N; k++) s += C[k] / Comps.Density[k]; return s; } }
        public float FuelMass => C[1] + C[2] + C[3] + C[4];
        public float IgniteAt { get { float t = 1e9f; for (int k = 1; k <= 4; k++) if (C[k] > 0.05f * Dry) t = Math.Min(t, Comps.Ignite[k]); return t; } }
        public float Hardness => Weighted(Comps.Hard) * (0.3f + 0.7f * Block);
        public float Strength => Weighted(Comps.Strong) * (0.1f + 0.9f * Block);
        public float Digestible => (C[2] + C[3]) * (0.5f + 0.5f * Cook);
        float Weighted(float[] p) { float d = Dry; if (d <= 0) return 0; float s = 0; for (int k = 1; k < Comps.N; k++) s += C[k] * p[k]; return s / d; }
        public Thing CopyState() { var t = new Thing { Temp = Temp, Block = Block, Cook = Cook, Sealed = Sealed, At = At, Fx = Fx, Fy = Fy, Holder = Holder }; return t; }
    }

    public sealed partial class Matter
    {
        readonly WorldField _f;
        public readonly List<Thing> All = new List<Thing>();
        public readonly float[] Humus;            // 还给各大格土里的腐殖（kg），1b-3 植物生长读它
        int _next = 1;

        public Matter(WorldField f) { _f = f; Humus = new float[WorldField.GW * WorldField.GH]; }
        Shape S => _f.Shape; Climate Cl => _f.Climate; Water W => _f.Water;

        public Thing Add(Thing t) { t.Id = _next++; All.Add(t); return t; }
        public void Remove(Thing t) => All.Remove(t);
        public Thing Make(int fx, int fy, params (Comp c, float kg)[] parts)
        {
            var t = new Thing { At = Where.Ground, Fx = fx, Fy = fy };
            foreach (var (c, kg) in parts) t.C[(int)c] += kg;
            return Add(t);
        }
        public IEnumerable<Thing> At(int fx, int fy) => All.Where(t => t.At == Where.Ground && t.Fx == fx && t.Fy == fy);

        // 合并：b 并进 a。质量、灵气相加；温度按热容加权；成块、熟化按量加权
        public void Merge(Thing a, Thing b)
        {
            float ma = a.Mass, mb = b.Mass, ha = a.HeatCap, hb = b.HeatCap;
            if (ha + hb > 0) a.Temp = (a.Temp * ha + b.Temp * hb) / (ha + hb);
            if (ma + mb > 0) { a.Block = (a.Block * ma + b.Block * mb) / (ma + mb); a.Cook = (a.Cook * ma + b.Cook * mb) / (ma + mb); }
            for (int k = 0; k < Comps.N; k++) a.C[k] += b.C[k];
            for (int e = 0; e < 5; e++) a.Qi[e] += b.Qi[e];
            a.Burning |= b.Burning;
            Remove(b);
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
            int big = Shape.BigOf(t.Fx, t.Fy);
            int room = S != null ? S.RoomAt(t.Fx, t.Fy) : 0;
            if (room > 0) return S.RoomTemp(room);
            return Cl.Temp(big, month, _f.Anomaly != null ? _f.Anomaly[big] : 0);
        }
        bool InRoom(Thing t) => S != null && S.RoomAt(t.Fx, t.Fy) > 0;
        float WaterDepth(Thing t) { var p = S?.Get(Shape.BigOf(t.Fx, t.Fy)); return p != null ? p.Depth[Shape.LocalOf(t.Fx, t.Fy)] : 0; }
    }
}
```

- [ ] **Step 3: 编译检查** `bash Tests/Sim/run.sh 2>&1 | grep -m3 "error"`，应无输出（可 Ctrl-C 等它开始跑测试即可；或用 `timeout 120`）。
- [ ] **Step 4: 提交** `git add -A Assets/Scripts/Rules/Matter.cs Tests/Sim/MatterTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-2b-1: components, things, merge, dig/pile"`

---

### Task 2: 慢变（每月）：气温、淋湿、晾干、腐坏、还格

**Files:** Create `Assets/Scripts/Rules/Matter.Month.cs`；Modify `Tests/Sim/MatterTests.cs`

- [ ] **Step 1: 测试**（追加到 `Register()`）

```csharp
        T.Case("变化（慢）：热处比冷处烂得快；密封、屋里、晒干都慢；烂掉的灵气和养分还给格；水、灵气守恒", () =>
        {
            var f = F; var m = new Matter(f);
            Thing Meat(int fx, int fy, float wet) { var t = m.Make(fx, fy, (Comp.Fat, 5 * (1 - wet)), (Comp.Water, 5 * wet)); t.Qi[2] = 1; return t; }
            // 找冷、热两地
            int n = WorldField.GW * WorldField.GH;
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 10 && !f.Shape.Owned[i]).ToList();
            int hot = land.OrderByDescending(i => f.Climate.Temp(i, 7)).First(), cold = land.OrderBy(i => f.Climate.Temp(i, 7)).First();
            var mh = Meat(hot % WorldField.GW * 10, hot / WorldField.GW * 10, 0.6f);
            var mc = Meat(cold % WorldField.GW * 10, cold / WorldField.GW * 10, 0.6f);
            var (fx, fy, big) = Flat();
            var open = Meat(fx, fy, 0.6f);
            var jar = Meat(fx + 1, fy, 0.6f); jar.Sealed = true;
            var dried = Meat(fx + 2, fy, 0.05f);
            double water0 = f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]);
            double qi0 = QiAll(f, m);
            for (int k = 0; k < 3; k++) m.StepMonth(7);
            T.True(mh.C[(int)Comp.Fat] < mc.C[(int)Comp.Fat], $"热处烂得快：{mh.C[3]:F2} < {mc.C[3]:F2}");
            T.True(jar.C[(int)Comp.Fat] > open.C[(int)Comp.Fat], "密封比敞放烂得慢");
            T.True(m.Humus[big] > 0, "烂掉的养分还给格");
            T.Near(qi0, QiAll(f, m), qi0 * 1e-6, "灵气守恒");
            T.Near(water0, f.Water.TotalVolume() * 1000 + m.All.Sum(t => t.C[0]), water0 * 1e-6, "水守恒（东西里的水也算）");
            // 晒干的比湿的烂得慢（同一处、同样起始干料）
            T.True(dried.C[(int)Comp.Fat] / (5 * 0.95f) > open.C[(int)Comp.Fat] / (5 * 0.4f), "晒干的烂得慢");
        });
```

- [ ] **Step 2: 实现 `Matter.Month.cs`**

```csharp
// 物质四律之「变化」的慢变部分（每月一遍）：东西的温度随所在处气温；淋雨、泡水吸水，通风处晾干；有机成分随温度、湿度腐坏成腐殖。
//   水账：吸的水从所在大格地表水里取，晾干的水归海（与 Water 的蒸发同一去处），总水量守恒。
//   灵气账：腐殖带着按质量分到的灵气还给所在大格的地下灵气；离开东西的水不带灵气（灵气按干料分）。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public const float Rainy = 30;          // mm/月：超过这个算淋湿
        public const float EvapBase = 0.15f;    // 15 °C、风速 1 时每月蒸发掉的含水比例

        public void StepMonth(int month)
        {
            var list = All.ToArray();
            foreach (var t in list)
            {
                if (t.At != Where.Ground) continue;   // 身上、容器里的东西由持有者那一侧处理（1b-4），这里只管地上的
                int big = Shape.BigOf(t.Fx, t.Fy);
                float ta = AirTemp(t, month);
                if (!t.Burning && t.Temp < Comps.HotT) t.Temp = ta;
                float an = _f.Anomaly != null ? _f.Anomaly[big] : 0;
                bool roofed = InRoom(t) || t.Sealed;
                bool rained = !roofed && Cl.Rain(big, month, an) > Rainy;
                bool soaked = !t.Sealed && WaterDepth(t) > 0.05f;
                // 吸水
                if (rained || soaked)
                {
                    float cap = 0; for (int k = 1; k < Comps.N; k++) cap += t.C[k] * Comps.Absorb[k] * (1 - 0.8f * t.Block);
                    float need = cap - t.C[0];
                    if (need > 0)
                    {
                        float avail = W.Surf[big] * 1000;
                        float take = Math.Min(need, avail);
                        t.C[0] += take; W.Surf[big] -= take / 1000;
                    }
                }
                else if (!t.Sealed && t.C[0] > 0)
                {   // 晾干
                    float r = EvapBase * (float)Math.Pow(2, (ta - 15) / 10) * Cl.WindSpeed(big, month);
                    if (ta < 0) r *= 0.1f;
                    float ev = t.C[0] * Math.Clamp(r, 0, 0.95f);
                    t.C[0] -= ev; W.Sea += ev / 1000;
                }
                // 腐坏
                float tf = ta <= 0 ? 0.02f : (float)Math.Pow(2, (ta - 20) / 10);
                float wf = Math.Clamp((t.Moisture - 0.1f) / 0.4f, 0, 1);
                float sf = t.Sealed ? 0.3f : 1;
                for (int c = 1; c <= 3; c++)
                {
                    float d = t.C[c] * Math.Min(1, Comps.Rot[c] * tf * wf * sf);
                    if (d <= 0) continue;
                    t.C[c] -= d; t.C[(int)Comp.Humus] += d;
                }
                // 地上的腐殖还给土，带走按干料比例分到的灵气
                float h = t.C[(int)Comp.Humus], dry = t.Dry;
                if (h > 0 && dry > 0)
                {
                    float share = h / dry;
                    for (int e = 0; e < 5; e++) { float q = t.Qi[e] * share; t.Qi[e] -= q; _f.Under[e][big] += q; }
                    Humus[big] += h; t.C[(int)Comp.Humus] = 0;
                }
                if (t.Mass < 1e-4f) { for (int e = 0; e < 5; e++) _f.Under[e][big] += t.Qi[e]; W.Sea += t.C[0] / 1000; Remove(t); }
            }
            if (AnyHot()) RunHot(month);
        }
    }
}
```

（`AnyHot`、`RunHot` 在 Task 3；本任务先在文件末尾临时加 `bool AnyHot() => false; void RunHot(int month) { }`，Task 3 删掉。）

- [ ] **Step 3: 编译检查**；**Step 4: 提交** `"1b-2b-1: monthly change: wetting, drying, rot, return to soil"`

---

### Task 3: 热区（每分钟）：燃烧、蔓延、沸腾、熟化、烧结、冶炼、熔流、构件着火

**Files:** Create `Assets/Scripts/Rules/Matter.Hot.cs`；Modify `Matter.Month.cs`（删临时桩）、`Shape.Parts.cs`（加 `TakePart`）、`Tests/Sim/MatterTests.cs`

- [ ] **Step 1: 测试**

```csharp
        T.Case("变化（快）：干木点得着、湿木不着；蔓延到相邻、隔一格空地不燃；顺风快；下雨灭；烧完剩灰；热量、灵气、质量守恒", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            for (int k = 0; k < 4; k++) Wood(m, fx + k, fy);
            var far = Wood(m, fx + 5, fy);                       // 隔一格空地
            var wet = Wood(m, fx, fy + 4, 10, 0.5f); wet.Temp = 400;
            var first = m.At(fx, fy).First(); first.Temp = 400; first.Qi[1] = 5;
            double qi0 = QiAll(f, m), h0 = m.HeatContent();
            m.RunHot(7);
            T.True(m.At(fx + 3, fy).All(t => t.FuelMass < 0.5f), "火蔓延到相邻干木并烧完");
            T.True(far.FuelMass > 8.5f, "隔一格空地不燃");
            T.True(wet.FuelMass > 8.5f && !wet.Burning, "湿木点不着");
            T.True(m.At(fx, fy).Any(t => t.C[(int)Comp.Mineral] > 0), "剩下灰");
            T.Near(qi0, QiAll(f, m), qi0 * 1e-6, "灵气守恒（散回天地）");
            T.Near(m.HeatContent() - h0, m.Released - m.ToAir, Math.Max(1, m.Released * 0.01), "热量账对得上");
        });

        T.Case("风：顺风那边先着；雨：烧着的木头被浇灭", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            var c = Wood(m, fx, fy); var up = Wood(m, fx, fy - 1); var down = Wood(m, fx, fy + 1);
            c.Temp = 400; m.Wind = (0, 1);
            int tUp = -1, tDown = -1;
            for (int s = 0; s < 600 && (tUp < 0 || tDown < 0); s++) { m.HotStep(7); if (up.Burning && tUp < 0) tUp = s; if (down.Burning && tDown < 0) tDown = s; }
            T.True(tDown >= 0 && (tUp < 0 || tDown < tUp), $"顺风先着：顺 {tDown}，逆 {tUp}");
            var (gx, gy, _) = Flat(); var r = Wood(m, gx, gy); r.Temp = 400; m.Wind = (0, 0);
            for (int s = 0; s < 5; s++) m.HotStep(7);
            T.True(r.Burning, "先烧着");
            m.RainNow = 30; for (int s = 0; s < 60; s++) m.HotStep(7); m.RainNow = 0;
            T.True(!r.Burning && r.FuelMass > 1, "下雨浇灭，还剩没烧完的木头");
        });

        T.Case("熟化、烧炭、烧陶、冶炼；木柱烧掉，它撑的顶塌下", () =>
        {
            var f = F; var m = new Matter(f); var (fx, fy, _) = Flat();
            var meat = m.Make(fx, fy, (Comp.Fat, 2), (Comp.Water, 2)); meat.Temp = 90;
            var fire = Wood(m, fx, fy, 30, 0.05f); fire.Temp = 400;
            for (int s = 0; s < 120; s++) m.HotStep(7);
            T.True(meat.Cook > 0.3f, $"肉在火边熟了：{meat.Cook:F2}");
            var (kx, ky, _) = Flat();
            var kiln = Wood(m, kx, ky, 20, 0.05f); kiln.Sealed = true; kiln.Temp = 450;
            for (int s = 0; s < 600; s++) { kiln.Temp = Math.Max(kiln.Temp, 450); m.HotStep(7); }
            T.True(kiln.C[(int)Comp.Char] > 2, $"少空气烧成炭：{kiln.C[(int)Comp.Char]:F1} kg");
            var clay = m.Make(kx + 2, ky, (Comp.Mineral, 5)); clay.Block = 0.2f; float soft = clay.Hardness;
            for (int s = 0; s < 120; s++) { clay.Temp = 900; m.HotStep(7); }
            T.True(clay.Hardness > soft * 1.5f, "粘土烧过变硬成陶");
            var ore = Matter.FromMat(Mat.Ore, 0.01f); ore.Fx = kx + 4; ore.Fy = ky; m.Add(ore);
            var coal = m.Make(kx + 4, ky, (Comp.Char, 10));
            float metal0 = ore.C[(int)Comp.Metal];
            for (int s = 0; s < 240; s++) { ore.Temp = coal.Temp = 1200; m.HotStep(7); }
            T.True(m.At(kx + 4, ky).Concat(m.All.Where(t => t.At == Where.Ground && Math.Abs(t.Fx - kx - 4) + Math.Abs(t.Fy - ky) <= 3))
                     .Any(t => t != ore && t.C[(int)Comp.Metal] > 0.5f * metal0), "矿石加炭到高温分出金属");
            // 木柱 + 木顶
            var (px, py, _) = Flat();
            f.Shape.Place(px, py, PartKind.Pillar, Mat.Wood); f.Shape.Place(px + 1, py, PartKind.Roof, Mat.Wood);
            var torch = Wood(m, px - 1, py, 20, 0.05f); torch.Temp = 500;
            m.RunHot(7);
            T.Eq(PartKind.None, f.Shape.PartAt(px, py).Kind, "木柱着火烧掉");
            T.Eq(PartKind.None, f.Shape.PartAt(px + 1, py).Kind, "它撑的顶塌下");
        });
```

- [ ] **Step 2: `Shape.Parts.cs` 加**

```csharp
        // 整个取走构件、不留料（构件变成东西时用，例如着火）；之后按支撑重算
        public Part TakePart(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy)); if (p == null) return default;
            int k = LocalOf(fx, fy); var part = p.Parts[k];
            if (part.Kind == PartKind.None) return part;
            p.Parts[k] = default;
            AfterPartsChanged(fx, fy);
            return part;
        }
```

- [ ] **Step 3: 实现 `Matter.Hot.cs`**（并删掉 `Matter.Month.cs` 末尾两行临时桩）

```csharp
// 物质四律之「热」与「变化」的快变部分：有东西烫到 60 °C 以上就开热区，按 1 分钟一步跑，全冷下来就停。
//   每步：烧着的东西耗掉可燃成分放热（少空气则成炭），热一部分留给自己、一部分给同格和四邻细格的东西（顺风多、逆风少）、其余散到空气；
//   超过 100 °C 的水吸热蒸发；东西向空气散热；到燃点、够干、有空气就着；含水过高就灭；
//   熟化（≥70 °C）、烧结（≥800 °C）、冶炼（矿石 + 同格的炭，≥1100 °C）、熔化的金属往低处流；木、草构件受热就变成东西参与燃烧。
//   热账：Released = 燃烧放出的热；ToAir = 散到空气、随蒸汽和烧掉的质量带走的热。东西热量之和的变化 = Released − ToAir。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public (int dx, int dy) Wind = (0, 0);     // 热区里的风向（细格方向）；RunHot 按季节设
        public float RainNow;                      // 热区里正在下的雨（mm/小时）；RunHot 按月雨量估
        public double Released, ToAir;             // 热账（kJ）
        public int HotMinutes;
        const float BurnFrac = 0.02f, BurnMin = 0.002f;   // 每分钟烧掉可燃成分的比例 + 最少量
        const float KeepSelf = 0.4f, ToNear = 0.4f;        // 放出的热：留自己 / 给邻近 / 其余散空气
        const float CoolK = 0.01f;                         // 每分钟向空气散掉温差的比例
        const float Latent = 2260;                         // 水的汽化热 kJ/kg

        public double HeatContent() { double s = 0; foreach (var t in All) s += t.HeatCap * t.Temp; return s; }
        public bool AnyHot() { foreach (var t in All) if (t.Burning || t.Temp >= Comps.HotT) return true; return false; }

        public void RunHot(int month, int maxMinutes = 7 * 24 * 60)
        {
            Wind = month >= 4 && month <= 9 ? (0, 1) : (0, -1);
            for (int s = 0; s < maxMinutes && AnyHot(); s++) HotStep(month);
            Wind = (0, 0);
        }

        static long Key(int fx, int fy) => ((long)fy << 32) | (uint)fx;

        // 改成分时保持温度不变，热容变化带走/带来的热记进 ToAir
        void Change(Thing t, int c, float delta) { ToAir -= delta * Comps.Cp[c] * t.Temp; t.C[c] += delta; }

        public void HotStep(int month)
        {
            HotMinutes++;
            var cells = new Dictionary<long, List<Thing>>();
            foreach (var t in All) if (t.At == Where.Ground) { long k = Key(t.Fx, t.Fy); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Thing>(); l.Add(t); }
            var hot = All.Where(t => t.Burning || t.Temp >= Comps.HotT).ToList();
            foreach (var t in hot)
            {
                if (!All.Contains(t)) continue;
                int big = Shape.BigOf(t.Fx, t.Fy);
                float air = t.Sealed ? 0.1f : 1f;
                // 下雨：露天的东西淋湿（雨水从海里来，水账守恒）、降温
                if (RainNow > 0 && !t.Sealed && !InRoom(t))
                {
                    float wkg = RainNow / 60f * 1f;   // 1 m² 每分钟接的雨（kg）
                    W.Sea -= wkg / 1000; Change(t, 0, wkg); Exchange(t, wkg * Comps.Cp[0] * (AirTemp(t, month) - t.Temp));
                }
                // 燃烧
                if (t.Burning)
                {
                    if (t.FuelMass < 1e-3f || t.Moisture > Comps.WetOut) t.Burning = false;
                    else
                    {
                        float fuel = t.FuelMass, dm = Math.Min(fuel, (BurnFrac * fuel + BurnMin) * air), q = 0, gone = 0, dry0 = t.Dry;
                        for (int c = 1; c <= 4; c++)
                        {
                            if (t.C[c] <= 0) continue;
                            float part = t.C[c] / fuel * dm;
                            Change(t, c, -part);
                            if (air < 0.5f && c != (int)Comp.Char) { Change(t, (int)Comp.Char, part * 0.3f); q += part * 0.7f * Comps.HeatMJ[c] * 100; gone += part * 0.7f; }
                            else { q += part * Comps.HeatMJ[c] * 1000; Change(t, (int)Comp.Mineral, part * 0.01f); gone += part * 0.99f; }
                        }
                        // 烧掉的质量带着按干料分到的灵气散回天地
                        if (dry0 > 0) for (int e = 0; e < 5; e++) { float qq = t.Qi[e] * gone / dry0; t.Qi[e] -= qq; _f.Field[e][big] += qq; }
                        Released += q;
                        Spread(t, q, cells);
                    }
                }
                // 沸腾：100 °C 以上的水吸热跑掉，归海
                if (t.Temp > 100 && t.C[0] > 0)
                {
                    float excess = (t.Temp - 100) * t.HeatCap, ev = Math.Min(t.C[0], excess / Latent);
                    float before = t.HeatCap * t.Temp;
                    t.C[0] -= ev; W.Sea += ev / 1000;
                    t.Temp = t.HeatCap > 0 ? (before - ev * Latent - ev * Comps.Cp[0] * 100) / t.HeatCap : t.Temp;
                    ToAir += ev * Latent + ev * Comps.Cp[0] * 100;
                }
                // 向空气散热
                float ta = AirTemp(t, month), dT = (t.Temp - ta) * CoolK * (t.Sealed ? 0.3f : 1);
                ToAir += dT * t.HeatCap; t.Temp -= dT;
                // 起燃
                if (!t.Burning && t.FuelMass > 1e-3f && t.Temp >= t.IgniteAt && t.Moisture < Comps.WetMax && air > 0) t.Burning = true;
                // 熟化
                if (t.Temp >= Comps.CookT && t.C[2] + t.C[3] > 0) t.Cook = Math.Min(1, t.Cook + 0.01f * (t.Temp - Comps.CookT) / 30);
                // 烧结
                if (t.Temp >= Comps.SinterT && t.C[(int)Comp.Mineral] > 0.5f * t.Dry) t.Block = Math.Min(1, t.Block + 0.01f);
                // 冶炼
                if (t.Temp >= Comps.SmeltT && t.C[(int)Comp.Metal] > 0 && t.C[(int)Comp.Mineral] > t.C[(int)Comp.Metal]) Smelt(t, cells);
                // 熔化的金属往低处流
                if (t.Temp >= Comps.MeltMetal && t.C[(int)Comp.Metal] > 0.8f * t.Dry && t.At == Where.Ground) Flow(t);
            }
        }

        // 给东西加热（kJ）
        static void Exchange(Thing t, float kj) { float hc = t.HeatCap; if (hc > 0) t.Temp += kj / hc; }

        // 放出的热：留自己一部分，给同格其它东西和四邻细格（顺风 ×2、逆风 ×0.5），其余散空气。邻格的木、草构件受热就变成东西
        void Spread(Thing src, float q, Dictionary<long, List<Thing>> cells)
        {
            Exchange(src, q * KeepSelf);
            var recv = new List<(Thing t, float w)>();
            void AddCell(int x, int y, float w)
            {
                if (!Shape.InFine(x, y)) return;
                var part = S?.PartAt(x, y) ?? default;
                if (part.Kind != PartKind.None && (part.M == Mat.Wood || part.M == Mat.Thatch))
                {
                    S.TakePart(x, y);
                    var pt = FromMat(part.M, part.Vol); pt.At = Where.Ground; pt.Fx = x; pt.Fy = y; pt.Temp = src.Temp * 0 + 15; Add(pt);
                    ToAir -= pt.HeatCap * pt.Temp;   // 构件进入东西表，带进来的热记账
                    long k = Key(x, y); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Thing>(); l.Add(pt);
                }
                if (cells.TryGetValue(Key(x, y), out var list)) foreach (var o in list) if (o != src && All.Contains(o)) recv.Add((o, w));
            }
            AddCell(src.Fx, src.Fy, 2);
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                float w = 1; if (dx == Wind.dx && dy == Wind.dy && (dx != 0 || dy != 0)) w = 2; else if (dx == -Wind.dx && dy == -Wind.dy && (dx != 0 || dy != 0)) w = 0.5f;
                AddCell(src.Fx + dx, src.Fy + dy, w);
            }
            float give = q * ToNear;
            if (recv.Count == 0) { ToAir += give + q * (1 - KeepSelf - ToNear); return; }
            float sw = recv.Sum(r => r.w);
            foreach (var (t, w) in recv) Exchange(t, give * w / sw);
            ToAir += q * (1 - KeepSelf - ToNear);
        }

        // 冶炼：矿石里的金属每分钟分出 1%，耗同格的炭（每 kg 金属 0.3 kg 炭，炭的热给矿石）
        void Smelt(Thing ore, Dictionary<long, List<Thing>> cells)
        {
            if (!cells.TryGetValue(Key(ore.Fx, ore.Fy), out var list)) return;
            var coal = list.FirstOrDefault(o => o != ore && All.Contains(o) && o.C[(int)Comp.Char] > 0.01f);
            if (coal == null && ore.C[(int)Comp.Char] <= 0.01f) coal = null;
            var src = coal ?? (ore.C[(int)Comp.Char] > 0.01f ? ore : null); if (src == null) return;
            float dm = Math.Min(ore.C[(int)Comp.Metal] * 0.01f + 1e-4f, Math.Min(ore.C[(int)Comp.Metal], src.C[(int)Comp.Char] / 0.3f));
            if (dm <= 0) return;
            float c = dm * 0.3f;
            Change(src, (int)Comp.Char, -c); float q = c * Comps.HeatMJ[(int)Comp.Char] * 1000; Released += q; Exchange(ore, q * 0.5f); ToAir += q * 0.5f;
            float dry0 = ore.Dry;
            var metal = list.FirstOrDefault(o => o != ore && All.Contains(o) && o.C[(int)Comp.Metal] > 0.8f * Math.Max(1e-6f, o.Dry));
            if (metal == null)
            {
                metal = ore.CopyState(); metal.Block = 1; Add(metal); list.Add(metal);
            }
            float h = dm * Comps.Cp[(int)Comp.Metal];
            ore.C[(int)Comp.Metal] -= dm; ToAir += h * ore.Temp;           // 离开矿石
            ToAir -= h * metal.Temp; metal.C[(int)Comp.Metal] += dm;       // 进入金属
            for (int e = 0; e < 5; e++) { float qq = ore.Qi[e] * dm / dry0; ore.Qi[e] -= qq; metal.Qi[e] += qq; }
        }

        // 熔化的金属流到最低的相邻细格
        void Flow(Thing t)
        {
            if (S == null) return;
            float h = S.SurfaceAt(t.Fx, t.Fy); int bx = t.Fx, by = t.Fy;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int x = t.Fx + dx, y = t.Fy + dy; if (!Shape.InFine(x, y)) continue;
                float hn = S.SurfaceAt(x, y); if (hn < h - 0.1f) { h = hn; bx = x; by = y; }
            }
            t.Fx = bx; t.Fy = by;
        }
    }
}
```

- [ ] **Step 4: 编译检查**；**Step 5: 提交** `"1b-2b-1: hot zone: fire, spread, wind, rain, cook, sinter, smelt, burning parts"`

---

### Task 4: 力：硬度、切削、断裂、搬运

**Files:** Create `Assets/Scripts/Rules/Matter.Force.cs`；Modify `Tests/Sim/MatterTests.cs`

- [ ] **Step 1: 测试**

```csharp
        T.Case("力：铁凿得动石、石凿不动铁；受力过强度就断；力气大背得多、背重变慢、两人合力抬得起", () =>
        {
            var m = new Matter(F); var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 1)); iron.Block = 1;
            var stone = m.Make(fx, fy, (Comp.Mineral, 50)); stone.Block = 1;
            float s0 = stone.Mass, i0 = iron.Mass;
            T.True(m.Cut(iron, stone, 1, 60) > 0 && stone.Mass < s0, "铁凿石");
            float i1 = iron.Mass;
            T.True(m.Cut(stone, iron, 1, 60) == 0 && iron.Mass == i1, "石凿不动铁");
            T.True(stone.Mass < s0 && iron.Mass <= i0, "凿下的石屑成了另一份东西");
            var stick = m.Make(fx, fy, (Comp.Fiber, 1)); stick.Block = 1;
            T.True(!Matter.Breaks(stick, 10) && Matter.Breaks(stick, 1000), "受力过强度就断");
            float cap = Matter.Capacity(1);
            T.True(Matter.Capacity(2) > cap, "力气大背得多");
            T.Near(1, Matter.SpeedFactor(0.4f * cap, cap), 1e-6, "轻载不减速");
            T.True(Matter.SpeedFactor(0.9f * cap, cap) < 0.6f, "背重变慢");
            T.Eq(0f, Matter.SpeedFactor(1.5f * cap, cap), "超上限走不动");
            T.True(Matter.SpeedFactor(1.5f * cap, Matter.Capacity(1, 1)) > 0, "两人合力抬得起");
        });
```

- [ ] **Step 2: 实现 `Matter.Force.cs`**

```csharp
// 物质四律之「力」：硬度、强度由组成与成块程度算出（Thing.Hardness/Strength）。
//   切、凿、磨：工具比对象硬才削得下对象的料，速率 ∝ 硬度差 × 用力 × 时间；否则磨损的是工具。
//   受力超过强度就断。搬运：背得动的上限 ∝ 力气，几个人力气相加；超过一半开始变慢，满载 0.3，超上限走不动。
using System;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        public const float CutRate = 0.01f;          // kg / (硬度差 · 用力 · 分钟)
        public const float CarryPerStrength = 30;     // 力气 1（凡人成年）背得动 30 kg

        // 返回削下来的 kg；削下的料成为同格的一份新东西
        public float Cut(Thing tool, Thing target, float force, float minutes)
        {
            float d = tool.Hardness - target.Hardness;
            if (d <= 0)
            {   // 工具更软：磨掉工具自己
                float wear = Math.Min(tool.Dry, CutRate * 0.1f * (0.1f - d) * force * minutes);
                Shave(tool, wear);
                return 0;
            }
            float kg = Math.Min(target.Dry, CutRate * d * force * minutes);
            Shave(target, kg);
            return kg;
        }

        // 从 t 的干料里按比例削掉 kg，成为同处的一份散料（成块程度 0）
        void Shave(Thing t, float kg)
        {
            float dry = t.Dry; if (kg <= 0 || dry <= 0) return;
            var chip = t.CopyState(); chip.Block = 0; chip.Burning = false;
            for (int k = 1; k < Comps.N; k++) { float d = t.C[k] * kg / dry; t.C[k] -= d; chip.C[k] += d; }
            for (int e = 0; e < 5; e++) { float q = t.Qi[e] * kg / dry; t.Qi[e] -= q; chip.Qi[e] += q; }
            Add(chip);
        }

        public static bool Breaks(Thing t, float force) => force > t.Strength * Math.Max(1e-3f, t.Dry);
        public static float Capacity(params float[] strengths) => CarryPerStrength * strengths.Sum();
        public static float SpeedFactor(float load, float cap)
        {
            if (load <= 0.5f * cap) return 1;
            if (load > cap) return 0;
            return 1 - 0.7f * (load - 0.5f * cap) / (0.5f * cap);
        }
    }
}
```

- [ ] **Step 3: 编译检查**；**Step 4: 提交** `"1b-2b-1: force: hardness, cutting, breaking, carrying"`

---

### Task 5: 接入 `WorldField`、性能

**Files:** Modify `Assets/Scripts/Rules/WorldField.cs`、`Tests/Sim/MatterTests.cs`

- [ ] **Step 1: 测试**

```csharp
        T.Case("接入世界：WorldField 带着东西走；1000 份东西每月 < 20 ms；100 格的火烧完 < 3 s", () =>
        {
            var f = F; T.True(f.Matter != null, "世界带着东西表");
            var m = new Matter(f); var (fx, fy, _) = Flat();
            for (int k = 0; k < 1000; k++) m.Make(fx + k % 40 - 20, fy + k / 40 - 12, (Comp.Sugar, 1), (Comp.Water, 1));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            m.StepMonth(6);
            double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      1000 份东西一个月：{ms:F1} ms");
            T.True(ms < 20, $"每月 < 20 ms：{ms:F1}");
            var m2 = new Matter(f); var (gx, gy, _) = Flat();
            for (int x = 0; x < 10; x++) for (int y = 0; y < 10; y++) Wood(m2, gx + x - 5, gy + y - 5, 10, 0.05f);
            m2.At(gx - 5, gy - 5).First().Temp = 400;
            sw.Restart(); m2.RunHot(7); double fire = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      100 格的火：{fire:F0} ms，{m2.HotMinutes} 分钟");
            T.True(fire < 3000, $"火 < 3 s：{fire:F0}");
            T.True(m2.All.Sum(t => t.FuelMass) < 100, "整片烧完");
        });
```

- [ ] **Step 2: `WorldField.cs`**：字段区加 `public Matter Matter;`；`AttachShape()` 改为 `{ Shape = new Shape(Terrain, Climate, Water); Water.Fine = Shape; Matter = new Matter(this); }`；`Step()` 里 `Shape?.Step(m);` 后加 `Matter?.StepMonth(m);`。

- [ ] **Step 3: 编译检查**；**Step 4: 提交** `"1b-2b-1: wire Matter into WorldField, perf"`

---

### Task 6: 统一测试、拷进项目、推送

- [ ] `bash Tests/Sim/run.sh 2>&1 | tail -15` → 全部通过（119 左右）。失败就按物理意图修实现；只有测试设定确实不现实（例如选格不合适）才改测试设定，断言意思不变，并在汇报里说明。
- [ ] `bash /tmp/xx_main_build/build.sh ed 2>&1 | tail -2` → 0 错误。
- [ ] 拷进项目：
```bash
P=~/Documents/projects/xianxia-world/XianxiaUnity
for f in Assets/Scripts/Rules/Matter.cs Assets/Scripts/Rules/Matter.Month.cs Assets/Scripts/Rules/Matter.Hot.cs Assets/Scripts/Rules/Matter.Force.cs Assets/Scripts/Rules/Shape.Parts.cs Assets/Scripts/Rules/WorldField.cs Tests/Sim/MatterTests.cs; do cp $f $P/$f; done
```
- [ ] 推送：
```bash
bash /tmp/xx_world_sync.sh
cd /tmp/xx_world_repo && git add -A && git -c user.name=ymdfker -c user.email=ymdfker@users.noreply.github.com commit -m "阶段 1b-2b-1 物质四律：组成、热、变化、力" && git push
```
