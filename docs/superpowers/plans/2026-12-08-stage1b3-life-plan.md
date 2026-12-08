# 阶段 1b-3「生物与养分」 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 Core 层实现一条生物规则（取能量 → 花能量 → 繁殖、衰老死亡）、12 个开局物种的参数表、两种记账（小物种按格记量 + 大动物用 Body）、光照分层、养分循环（腐殖 / 风化 / 粪 → 土 → 植物；径流入海）、生物灵气，并用无头测试守住守恒、遮光、季节、捕食、选择、灵草、风化、大动物、性能。

**Architecture:** 新增 `Core/Life`（命名空间 `Xianxia.Life`）：`Species`（参数表）、`Biota`（partial：骨架与账 / 一格一月 / 扩散与径流）、`Beast`（大动物物理函数，复用 `Xianxia.Body`）。`WorldField` 持有 `Biota`，每月在 `Matter.StepMonth` 之后调 `Biota.StepMonth`；开天后 `Biota` 是空的（不影响已有测试），`Populate()` 才铺物种。生物吸放灵气一律经 `WorldField.AddQi`（细格「大格 = 细格之和」不变）。身体只按干重记（纤维 + 糖 + 脂肉），水按 `WaterRatio` 隐含；养分按「每 kg 有机干物质含 `NutK` kg」隐含在一切有机物里，土里另有游离养分 `Nut`。

**Tech Stack:** C# 9 / .NET 8（Godot 4.7 C# 工程，Core 不依赖引擎）；无头测试 `Tests/run.sh`。

**Spec:** `docs/2026-12-08-stage1b3-life-nutrients-design.md`

---

## 工作环境（必读）

- 开发仓库：`/tmp/xx_godot`（git；提交 `git -c user.name=x -c user.email=x@local commit`）。下文路径都相对它。
- 无头测试：`bash Tests/run.sh [big] [only=名字片段]`，用官方 dotnet（`/usr/local/share/dotnet`，脚本里已写死，可用 `DOTNET_SDK` 覆盖）。全量约 2–3 分钟。
- Godot 工程编译：`/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj 2>&1 | tail -2`（`0 Error(s)`）。
- **用户要求：每个任务只做编译检查，不跑全量；全部任务完成后统一跑一次全量**（任务 6）。
- 已有接口（已核对签名）：
  - `WorldField`：`GW/GH/Idx/InMap/CellMeters`，`Terrain`(Land: `Height/Soil/Slope/Rock`)、`Climate`、`Water`、`Matter`、`Shape`，`Field[e][i]`、`Under[e][i]`、`Anomaly[i]`（可能为 null），`Tick`、`Month`，`AddQi(e, i, q)`，`Step()`（**不**推进 Tick，测试里自己 `Tick++`）。
  - `Climate.Temp(i, month, anomaly=0)`、`Rain(i, month, anomaly)`（mm/月）、`Sun[i]`（日照倍数）、`MeanTemp`。
  - `Water`：`Surf/Ground/Flow`（m³）、`Down`（-1 入海）、`Order`（上游在前）、`Sea`（double）、`GroundCap(i)`、`TotalVolume()`。
  - `Shape`：`Owned[i]`、`Get(big)`→`Patch{Parts[k]}`、`Patch.NN`、`Shape.Solid(part)`、`PartAt`、`Place(fx,fy,kind,mat)`、`N/FW/FH/BigOf`。
  - `Matter`：`All`、`Make(fx,fy,(Comp,kg)...)`、`Humus[big]`（东西烂出的腐殖 kg）、`CompAff[k][e]`、`StoreK`；`Thing.C[]/Qi[]/Dry/Moisture`。
  - `Body`：`X/Y/Cell/Mass/Age/Life/Alive/Cause/Female/Eaten/Reserve/Deficit/XueElem/XueCap0`，`Body.Xue`；`Bodies.Add/All/Qi()`；`BodyRules.Born/Month/Need/Ingest/ReserveMonths/NeedAdult`。
  - 测试：`T.Case/True/Eq/Near`，各测试类 `public static void Register()` 反射收集；`BTH.Rng/Person/None`。
- 注意：在 `namespace Xianxia.Life` 里 `Body` 会先解析成命名空间 `Xianxia.Body`，要在命名空间内写 `using Body = Xianxia.Body.Body;`。

## 文件结构

| 文件 | 职责 |
|---|---|
| Create `Core/Life/Species.cs` | `Feed`、`Species`（参数 + 能量折算 + 由成分算主属性），12 行开局表 |
| Create `Core/Life/Biota.cs` | 按格记量的数组、开局 `Populate`、`Add/AddSeed`、账（`DryTotal/NutTotal/QiTotal/Balance`）、`StepMonth`、共用物理小函数（适宜度、冷热系数、季节光、屋顶遮光、噪声） |
| Create `Core/Life/Biota.Cell.cs` | 一格一月：腐殖并入、风化、光照分层、光合/浮游/进食、`Budget`（维持/长/繁殖/烧自身）、选择与变异、灵气吸放、死亡、枯物腐坏；`Avail`、`Consume` |
| Create `Core/Life/Biota.Spread.cs` | 春季发芽与种子落邻格、兔鱼按食物偏向扩散（成对记账）、养分随径流（入海记 `SeaNut`） |
| Create `Core/Life/Beast.cs` | 大动物：`Spawn`、`Forage`（饱和捕食）、`Month`（需要随体重冷热、长身体、身体物理、死了变尸体）、`Breed`、`Corpse` |
| Modify `Core/Body/Body.cs` | 加 `Species`、`NeedOverride` |
| Modify `Core/Body/BodyRules.Life.cs` | `Need` 认 `NeedOverride` |
| Modify `Core/Rules/WorldField.cs` | 持有 `Biota`，`AttachShape` 里建，`Step` 里在 Matter 之后调 |
| Create `Tests/BiotaTests.cs` | 全部测试（11 个用例） |

## 账（守恒写在代码里，测试逐项对）

| 账 | 不变量 | 字段 |
|---|---|---|
| 干物质 | `DryTotal − Added − Fixed + Respired` = 常数（`DryTotal` = 生物 `Mass+Ed` + 枯物 `Lit` + 东西的纤维糖脂腐殖 + `Matter.Humus` + 活着的大动物干重） | `Added`（外面放进来）、`Fixed`（光合/浮游从空气固定）、`Respired`（呼出、分解） |
| 养分 | `ΣNut + NutK × DryTotal + SeaNut − NutK × Added − Weathered` = 常数 | `Nut[i]`、`SeaNut`、`Weathered`（唯一来源） |
| 灵气 | 天地 + 地下 + `Qi`（生物）+ `LitQi`（枯物）+ 东西 + 身体 = 常数 | 吸放全经 `AddQi`；枯物分解的灵气进 `Under` |
| 水 | `Water.TotalVolume()` + 东西里的水 = 常数 | 蒸腾：`Ground` → `Sea`；尸体的水从 `Sea` 取 |

`Balance()` 返回前两行的「常数」，测试比较前后。

---

## 任务 1：物种表与 Body 钩子

**Files:** Create `Core/Life/Species.cs`；Modify `Core/Body/Body.cs`、`Core/Body/BodyRules.Life.cs`；Create `Tests/BiotaTests.cs`

- [ ] **写 `Core/Life/Species.cs`：**

```csharp
// 物种参数表（阶段 1b-3）：生物规则只有一条（取能量 → 花能量 → 繁殖），物种之间只差这些参数。起调值，调参只改表。
//   身体按「干重」记（纤维 + 糖 + 脂肉 = 1），水按 WaterRatio 随身体走；五行亲近由成分按 Matter.CompAff 算（与东西同一张表）
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public enum Feed : byte { Photo, Plankton, Graze, Hunt }   // Plankton：鱼——水里浮游生物不单列，并进鱼的取能量

    public sealed class Species
    {
        public const int Grass = 0, Grain = 1, Tuber = 2, Shrub = 3, Fruit = 4, Pine = 5, Broad = 6, Fish = 7, Rabbit = 8, Deer = 9, Wolf = 10, Bear = 11;
        public const int Grouped = 9;                   // 前 9 种按格记量；其后是一只一只的 Body

        public int Id; public string Name; public Feed Feed;
        public float Fiber, Sugar, Fat, WaterRatio;     // 干身体配比；每 kg 干身体带多少 kg 水
        public float DigFiber, DigSugar = 0.8f, DigFat = 0.9f;   // 吃的一方：每 kg 干料的各成分折多少 kg 能量
        public float Height, LeafK, MaintK;             // 高度（遮光层次）；叶量系数；维持耗能系数
        public float Adult, LifeYr, MatureYr = 1; public bool Annual;
        public float Repro, Disperse; public int SeasonFrom = 1, SeasonTo = 12, Litter = 1;
        public float TOpt, TWidth, WetOpt = 0.5f;
        public float EdibleFrac, EdFiber = 0.2f;        // 植株能被啃的比例；种子/果/块根干料里纤维占比（其余是糖）
        public bool Big, Aquatic;
        public int[] Eats = Array.Empty<int>(); public float Attack, Handle; public int Range = 5;   // 饱和捕食；大动物够得着的半径（格）
        public int Elem; public float Aff;              // 主属性与亲近（静态构造里算）
        public float DryFrac => 1 / (1 + WaterRatio);
        public bool Plant => Feed == Feed.Photo;
        public bool InSeason(int m) => m >= SeasonFrom && m <= SeasonTo;

        // 吃一 kg 干的 prey（seed：吃的是种子/果/块根）折多少 kg 能量
        public float EnergyOf(Species prey, bool seed)
        {
            float fi = seed ? prey.EdFiber : prey.Fiber, su = seed ? 1 - prey.EdFiber : prey.Sugar, fa = seed ? 0 : prey.Fat;
            return fi * DigFiber + su * DigSugar + fa * DigFat;
        }

        public static readonly Species[] All =
        {
            new Species { Name = "草",     Feed = Feed.Photo, Fiber = 0.73f, Sugar = 0.24f, Fat = 0.03f, WaterRatio = 2.3f, Height = 0.5f, LeafK = 15f,  MaintK = 0.01f, Adult = 0.05f, LifeYr = 3,   Repro = 0.1f,  Disperse = 0.3f,  SeasonFrom = 6, SeasonTo = 9,  TOpt = 18, TWidth = 10, WetOpt = 0.4f,  EdibleFrac = 0.6f },
            new Species { Name = "野谷",   Feed = Feed.Photo, Fiber = 0.75f, Sugar = 0.22f, Fat = 0.03f, WaterRatio = 1.5f, Height = 1f,   LeafK = 20f,  MaintK = 0.01f, Adult = 0.1f,  LifeYr = 1, Annual = true, Repro = 0.4f, Disperse = 0.2f, SeasonFrom = 7, SeasonTo = 10, TOpt = 20, TWidth = 12, EdibleFrac = 0.3f, EdFiber = 0.15f },
            new Species { Name = "块根",   Feed = Feed.Photo, Fiber = 0.5f,  Sugar = 0.47f, Fat = 0.03f, WaterRatio = 2.3f, Height = 0.6f, LeafK = 15f,  MaintK = 0.01f, Adult = 0.5f,  LifeYr = 2,   Repro = 0.3f,  Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 17, TWidth = 9, WetOpt = 0.6f, EdibleFrac = 0.2f, EdFiber = 0.1f },
            new Species { Name = "灌木",   Feed = Feed.Photo, Fiber = 0.9f,  Sugar = 0.08f, Fat = 0.02f, WaterRatio = 1f,   Height = 2f,   LeafK = 5f,   MaintK = 0.01f, Adult = 20,    LifeYr = 20,  Repro = 0.1f,  Disperse = 0.1f,  SeasonFrom = 8, SeasonTo = 9,  TOpt = 15, TWidth = 12, EdibleFrac = 0.1f },
            new Species { Name = "果树",   Feed = Feed.Photo, Fiber = 0.92f, Sugar = 0.07f, Fat = 0.01f, WaterRatio = 0.8f, Height = 6f,   LeafK = 2f,   MaintK = 0.01f, Adult = 300,   LifeYr = 60,  Repro = 0.15f, Disperse = 0.05f, SeasonFrom = 8, SeasonTo = 10, TOpt = 18, TWidth = 10, EdibleFrac = 0.02f },
            new Species { Name = "松",     Feed = Feed.Photo, Fiber = 0.95f, Sugar = 0.03f, Fat = 0.02f, WaterRatio = 0.7f, Height = 15f,  LeafK = 1.5f, MaintK = 0.01f, Adult = 800,   LifeYr = 200, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 8,  TWidth = 14, WetOpt = 0.35f, EdibleFrac = 0.01f },
            new Species { Name = "阔叶树", Feed = Feed.Photo, Fiber = 0.96f, Sugar = 0.03f, Fat = 0.01f, WaterRatio = 0.8f, Height = 20f,  LeafK = 2f,   MaintK = 0.01f, Adult = 1000,  LifeYr = 150, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 16, TWidth = 10, WetOpt = 0.55f, EdibleFrac = 0.01f },
            new Species { Name = "鱼",     Feed = Feed.Plankton, Fiber = 0.1f, Sugar = 0.1f, Fat = 0.8f, WaterRatio = 3f,  MaintK = 0.5f, Adult = 1,  LifeYr = 4,  Disperse = 0.1f, TOpt = 15, TWidth = 10, Aquatic = true },
            new Species { Name = "兔",     Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 2,  LifeYr = 3,  Disperse = 0.1f, TOpt = 12, TWidth = 15, DigFiber = 0.4f, Eats = new[] { Grass, Grain, Tuber, Shrub }, Attack = 0.25f, Handle = 0.05f },
            new Species { Name = "鹿",     Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 2.3f, MaintK = 0.5f, Adult = 80, LifeYr = 15, MatureYr = 2, SeasonFrom = 5, SeasonTo = 5, TOpt = 10, TWidth = 18, DigFiber = 0.5f, Big = true, Eats = new[] { Grass, Shrub, Fruit, Broad }, Attack = 0.05f, Handle = 0.02f },
            new Species { Name = "狼",     Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 40, LifeYr = 12, MatureYr = 2, SeasonFrom = 4, SeasonTo = 4, Litter = 4, TOpt = 5, TWidth = 25, Big = true, Eats = new[] { Rabbit }, Attack = 0.1f, Handle = 0.1f },
            new Species { Name = "熊",     Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 250, LifeYr = 25, MatureYr = 4, SeasonFrom = 2, SeasonTo = 2, Litter = 2, TOpt = 5, TWidth = 25, DigFiber = 0.2f, Big = true, Eats = new[] { Fruit, Tuber, Fish, Rabbit }, Attack = 0.05f, Handle = 0.05f, Range = 6 },
        };

        static Species()
        {
            for (int s = 0; s < All.Length; s++)
            {
                var sp = All[s]; sp.Id = s; sp.Aff = -1;
                for (int e = 0; e < 5; e++)
                {
                    var A = Matter.CompAff;
                    float a = (sp.WaterRatio * A[0][e] + sp.Fiber * A[1][e] + sp.Sugar * A[2][e] + sp.Fat * A[3][e]) / (1 + sp.WaterRatio);
                    if (a > sp.Aff) { sp.Aff = a; sp.Elem = e; }
                }
            }
        }
    }
}
```

- [ ] **改 `Core/Body/Body.cs`**：在 `public int MotherId, FatherId;` 下一行加：

```csharp
        public int Species = -1;          // 1b-3：动物的物种（Xianxia.Life.Species 下标）；-1 = 人
        public float NeedOverride = -1;   // 1b-3：动物每月需要的能量（kg），由 Beast.Month 按体重、冷热写；-1 = 按人算
```

- [ ] **改 `Core/Body/BodyRules.Life.cs`** 的 `Need`：

```csharp
        public static float Need(Body b) => b.Bigu ? 0 : (1 - SelfSustain(b)) * (b.NeedOverride >= 0 ? b.NeedOverride : b.Age < 2 ? NeedInfant : b.Age < 16 ? NeedChild : NeedAdult);
```

- [ ] **写测试 `Tests/BiotaTests.cs`**（工具 + 第一个用例；`Fresh`、`Roof` 等工具后面任务才用到）：

```csharp
// 阶段 1b-3 生物与养分：守恒、遮光、季节、捕食、选择、灵草、风化、大动物、性能
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Life;
using Xianxia.Body;

public static class BiotaTests
{
    static WorldField _w;
    static WorldField W { get { if (_w == null) { _w = new WorldField { Seed = 6 }; _w.Init(); } return _w; } }
    static Biota Fresh() { W.Biota = new Biota(W); return W.Biota; }
    static int N => WorldField.GW * WorldField.GH;
    static bool Flat(WorldField w, int i) => w.Terrain.Height[i] > 20 && w.Terrain.Slope[i] < 0.3f && !w.Shape.Owned[i] && w.Water.Surf[i] < 1 && w.Terrain.Soil[i] > 0.3f;
    static void Months(WorldField w, int k, Action each = null) { for (int j = 0; j < k; j++) { w.Step(); each?.Invoke(); w.Tick++; } }
    static double QiAll(WorldField w, Biota L)
    {
        double s = L.QiTotal() + L.Beasts.Qi();
        for (int e = 0; e < 5; e++) { foreach (var v in w.Field[e]) s += v; foreach (var v in w.Under[e]) s += v; }
        foreach (var t in w.Matter.All) s += t.Qi.Sum();
        return s;
    }
    static double WaterAll(WorldField w) => w.Water.TotalVolume() * 1000 + w.Matter.All.Sum(t => (double)t.C[0]);
    static void Roof(WorldField w, int big)
    {
        int x0 = big % WorldField.GW * 10, y0 = big / WorldField.GW * 10; var s = w.Shape;
        var pil = new[] { (2, 2), (7, 2), (2, 7), (7, 7) };
        foreach (var (px, py) in pil) s.Place(x0 + px, y0 + py, PartKind.Pillar, Mat.Wood);
        var cells = from x in Enumerable.Range(0, 10) from y in Enumerable.Range(0, 10)
                    where !pil.Contains((x, y)) orderby pil.Min(p => Math.Abs(p.Item1 - x) + Math.Abs(p.Item2 - y)) select (x, y);
        foreach (var (x, y) in cells) s.Place(x0 + x, y0 + y, PartKind.Roof, Mat.Wood);
        T.Eq(96, Enumerable.Range(0, 100).Count(k => s.PartAt(x0 + k % 10, y0 + k / 10).Kind == PartKind.Roof), "顶都撑住");
    }

    public static void Register()
    {
        T.Case("生物·物种表：12 种；身体配比和为 1；主属性由成分算出；动物的需要按 NeedOverride", () =>
        {
            T.Eq(12, Species.All.Length, "12 种");
            foreach (var sp in Species.All) { T.Near(1, sp.Fiber + sp.Sugar + sp.Fat, 1e-4, sp.Name + " 配比"); T.True(sp.Aff > 0, sp.Name + " 有亲近"); }
            T.Eq(2, Species.All[Species.Fish].Elem, "鱼多水，亲近水");
            var bs = new Bodies(); var b = BTH.Person(bs, 30, 30, 30, BTH.None(), 0);
            T.Near(BodyRules.NeedAdult, BodyRules.Need(b), 1e-5, "人照旧");
            b.NeedOverride = 3; T.Near(3, BodyRules.Need(b), 1e-5, "动物按覆盖值");
        });
    }
}
```

  注意：这些工具引用了任务 2 才有的 `Biota`，**任务 1 不单独编译**，编译检查放在任务 2 末尾一起做（两个任务各自提交）。

- [ ] **提交**：`git add Core/Life/Species.cs Core/Body/Body.cs Core/Body/BodyRules.Life.cs Tests/BiotaTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-3: species table + body need override"`

## 任务 2：Biota 骨架、账与一格一月（光照分层、取能量、花能量、选择、灵气、死亡、枯物）

**Files:** Create `Core/Life/Biota.cs`、`Core/Life/Biota.Cell.cs`；Modify `Core/Rules/WorldField.cs`；Modify `Tests/BiotaTests.cs`

- [ ] **写测试**：在 `Register()` 末尾追加遮光、季节、选择、灵草四个用例：

```csharp
        T.Case("生物·遮光：同样的土和雨，林下的草长不过空地；屋顶下的格长不起来", () =>
        {
            var w = W; var L = Fresh();
            int a = Enumerable.Range(0, N - 6).First(i => i % WorldField.GW < WorldField.GW - 7 && Flat(w, i) && Flat(w, i + 3) && Flat(w, i + 6));
            int b = a + 3, c = a + 6;
            Roof(w, c);
            L.Add(Species.Broad, a, 3000);
            foreach (int i in new[] { a, b, c }) L.Add(Species.Grass, i, 20);
            Months(w, 24);
            float g = L.Mass[Species.Grass][b];
            T.True(L.Mass[Species.Grass][a] < 0.5f * g, $"林下 {L.Mass[Species.Grass][a]:F1} < 空地 {g:F1} 的一半");
            T.True(L.Mass[Species.Grass][c] < 0.2f * g, $"屋顶下 {L.Mass[Species.Grass][c]:F1} < 空地的两成");
        });
        T.Case("生物·季节：野谷春夏长、秋熟（种子在 10 月最多），11 月枯；冻着的月份不长", () =>
        {
            var w = W; var L = Fresh();
            int i = Enumerable.Range(0, N).First(k => Flat(w, k) && w.Climate.Temp(k, 1) <= 0 && w.Climate.Temp(k, 7) > 20);
            L.AddSeed(Species.Grain, i, 5);
            var ed = new float[13]; var ms = new float[13]; bool froze = false;
            for (int k = 0; k < 24; k++)
            {
                int m = w.Month; float t = w.Climate.Temp(i, m, w.Anomaly[i]);
                w.Step(); w.Tick++;
                if (t <= 0) { T.Near(0, L.Prod[i], 1e-9, $"{m} 月冻着不长"); froze = true; }
                if (k >= 12) { ed[m] = L.Ed[Species.Grain][i]; ms[m] = L.Mass[Species.Grain][i]; }
            }
            T.True(froze, "有冻着的月份");
            T.True(ms[7] > ms[4] && ms[4] > 0, "春夏长");
            T.True(ed[10] > 1.5f * ed[6] && ed[10] > ed[8], $"秋熟：10 月种子 {ed[10]:F2} 远多于 6 月 {ed[6]:F2}");
            T.Near(0, ms[12], 1e-9, "11 月枯，冬天没有植株");
        });
        T.Case("生物·选择：同一种草放在冷暖两地，冷处平均耐寒值逐年升高", () =>
        {
            var w = W; var L = Fresh();
            var ok = Enumerable.Range(0, N).Where(i => L.Land(i) && w.Terrain.Soil[i] > 0.5f && w.Terrain.Slope[i] < 0.4f).ToList();
            int cold = ok.OrderBy(i => w.Climate.Temp(i, 7)).First(), warm = ok.OrderBy(i => w.Climate.Temp(i, 7)).Last();
            L.Add(Species.Grass, cold, 30); L.Add(Species.Grass, warm, 30);
            var cy = new List<float> { L.Cold[Species.Grass][cold] };
            for (int y = 0; y < 10; y++) { Months(w, 12); cy.Add(L.Cold[Species.Grass][cold]); }
            T.True(L.Mass[Species.Grass][cold] > 0, "冷处的草活着");
            T.True(cy[5] > cy[0] + 0.5f && cy[10] > cy[5], $"冷处耐寒逐年升高 {cy[0]:F2} → {cy[5]:F2} → {cy[10]:F2}");
            T.True(cy[10] > L.Cold[Species.Grass][warm] + 1, $"冷处 {cy[10]:F2} 高于暖处 {L.Cold[Species.Grass][warm]:F2}");
        });
        T.Case("生物·灵草：灵气浓处的草所含灵气（每 kg）明显高于远处", () =>
        {
            var w = W; var L = Fresh(); int e = Species.All[Species.Grass].Elem;
            for (int i = 0; i < N; i++) if (L.Land(i)) L.Add(Species.Grass, i, 30);
            Months(w, 24);
            var g = Enumerable.Range(0, N).Where(i => L.Mass[Species.Grass][i] > 1).OrderBy(i => w.Field[e][i]).ToList();
            float Per(int i) => L.Qi[Species.Grass][i] / (L.Mass[Species.Grass][i] + L.Ed[Species.Grass][i]);
            int rich = g.Last(), poor = g[g.Count / 2];
            T.True(Per(rich) > 1.5f * Per(poor), $"灵气浓处 {Per(rich):F4}/kg，寻常处 {Per(poor):F4}/kg");
        });
```

- [ ] **写 `Core/Life/Biota.cs`**（`StepMonth` 先只跑一格一月；任务 3 再接扩散、径流）：

```csharp
// 生物与养分（阶段 1b-3）：小而多的物种按 10 m 大格记量（干重、可吃部分、主属性灵气、三个平均性状），大而少的是 Body（见 Beast）。
//   养分：每 kg 有机干物质（生物、枯物、东西里的纤维糖脂、腐殖）都含 NutK kg 养分；土里另有游离养分 Nut。
//   账（全部可查）：
//     干物质：Σ生物 + Σ枯物 + 东西有机 + Matter.Humus + 大动物干重 − Added − Fixed + Respired = 常数
//     养分：Σ Nut + NutK × 上面那些干物质 + SeaNut − NutK × Added − Weathered = 常数（风化是唯一来源）
//     灵气：天地 + 地下 + 生物 Qi + 枯物 LitQi + 东西 + 身体 = 常数（吸放都经 WorldField.AddQi，细格同步）
//     水：Water.TotalVolume + 东西里的水 = 常数（蒸腾：地下水 → 海；尸体的水从海里来）
using System;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        public const float NutK = 0.02f;                 // 每 kg 有机干物质含养分（kg）
        public const float Area = WorldField.CellMeters * WorldField.CellMeters;
        public const float NutPerSoil = 2f;              // 开局土里养分：每格 NutPerSoil ×（1 + 土厚 m）
        public const float WeatherK = 0.01f;             // 风化：每格每月（岩层系数 × 气温 × 湿度 各 ≈1 时）
        public const float LeachK = 0.0005f;             // 径流带走：本月流过的水深（m）× LeachK 的比例，至多 0.3
        public const float PhotoK = 15f;                 // 光合：满光、适宜时每格每月固定的干物质 kg（温带草地约 0.5 kg/m²·年）
        public const float Transp = 300f;                // 每 kg 干物质蒸腾的水 kg
        public const float Dormant = 0.1f;               // 植物不长的月份（太冷、太干）维持耗能打折
        public const float GrowEff = 0.5f;               // 动物多余能量长成身体的比例
        public const float Germ = 0.3f, EdRot = 0.03f, LitRot = 0.08f;   // 春（3 月）发芽比例；种子/果每月烂掉；枯物 20 °C 湿透时每月分解
        public const float AbsorbK = 0.05f, LeakK = 0.05f;               // 灵气：每月吸本格灵气的比例（按未满程度）；每月散回的比例
        public const float SelK = 0.3f, MutK = 0.02f;    // 自然选择漂移；变异 ±2%（按新长出部分占比）

        readonly WorldField _f;
        public WorldField F => _f;
        public static readonly Species[] Sp = Species.All;
        public const int NS = Species.Grouped;
        public readonly float[][] Mass = new float[NS][], Ed = new float[NS][], Qi = new float[NS][];   // 干重 kg；种子/果/块根干重 kg；主属性灵气
        public readonly float[][] Cold = new float[NS][], Grow = new float[NS][], Size = new float[NS][]; // 平均性状：耐寒 °C、生长速度倍数、体量倍数
        public readonly float[] Nut, Lit, Prod;          // 土里游离养分 kg；地上枯物干重 kg；本月该格固定的能量（只读）
        public readonly float[][] LitQi = new float[5][];
        public readonly Bodies Beasts = new Bodies();
        public double Weathered, Fixed, Respired, Added, SeaNut;
        readonly int[] _byHeight;
        readonly float[] _sw, _go, _wg, _qm, _inM, _inQ, _inC, _inG, _inZ;   // 扩散用的缓冲（见 Biota.Spread）

        Climate Cl => _f.Climate; Water W => _f.Water; Shape S => _f.Shape;

        public Biota(WorldField f)
        {
            _f = f; int n = WorldField.GW * WorldField.GH;
            for (int s = 0; s < NS; s++)
            {
                Mass[s] = new float[n]; Ed[s] = new float[n]; Qi[s] = new float[n]; Cold[s] = new float[n];
                Grow[s] = new float[n]; Size[s] = new float[n]; Array.Fill(Grow[s], 1f); Array.Fill(Size[s], 1f);
            }
            for (int e = 0; e < 5; e++) LitQi[e] = new float[n];
            Nut = new float[n]; Lit = new float[n]; Prod = new float[n];
            for (int i = 0; i < n; i++) if (f.Terrain.Height[i] >= 0) Nut[i] = NutPerSoil * (1 + f.Terrain.Soil[i]);
            _byHeight = new int[Species.Fish]; for (int s = 0; s < _byHeight.Length; s++) _byHeight[s] = s;
            Array.Sort(_byHeight, (a, b) => Sp[b].Height.CompareTo(Sp[a].Height));
            _acc = new Acc[WorldField.GH]; for (int y = 0; y < _acc.Length; y++) _acc[y] = new Acc();
            _sw = new float[n]; _go = new float[n]; _wg = new float[n]; _qm = new float[n];
            _inM = new float[n]; _inQ = new float[n]; _inC = new float[n]; _inG = new float[n]; _inZ = new float[n];
        }

        public bool Wet(int i) => W.Surf[i] > 0.5f * Area;      // 平均水深超过半米算水里
        public bool Land(int i) => _f.Terrain.Height[i] >= 0 && !Wet(i);

        // 外面放进来的（开局、测试）：记 Added
        public void Add(int s, int i, float dry) { if (dry <= 0) return; Mass[s][i] += dry; Added += dry; }
        public void AddSeed(int s, int i, float dry) { if (dry <= 0) return; Ed[s][i] += dry; Added += dry; }

        // 开局铺物种：按地方冷暖、干湿放（不自动调用；游戏开天后调一次）
        public void Populate()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int i = 0; i < n; i++)
            {
                if (_f.Terrain.Height[i] < 0) continue;
                if (Wet(i)) { Add(Species.Fish, i, 5); continue; }
                Add(Species.Grass, i, 30); AddSeed(Species.Grain, i, 1); Add(Species.Tuber, i, 2); Add(Species.Shrub, i, 10); Add(Species.Rabbit, i, 0.5f);
                Add(Cl.Temp(i, 7) < 20 ? Species.Pine : Species.Broad, i, 300);
                if (i % 13 == 0) Add(Species.Fruit, i, 100);
            }
        }

        // ---------- 账 ----------
        public double DryTotal()
        {
            double t = 0;
            for (int s = 0; s < NS; s++) { var m = Mass[s]; var e = Ed[s]; for (int i = 0; i < m.Length; i++) t += (double)m[i] + e[i]; }
            foreach (var v in Lit) t += v;
            var mt = _f.Matter;
            if (mt != null) { foreach (var th in mt.All) t += (double)th.C[1] + th.C[2] + th.C[3] + th.C[(int)Comp.Humus]; foreach (var v in mt.Humus) t += v; }
            foreach (var b in Beasts.All) if (b.Alive && b.Species >= 0) t += b.Mass * Sp[b.Species].DryFrac;
            return t;
        }
        public double NutTotal() { double t = SeaNut + NutK * DryTotal(); foreach (var v in Nut) t += v; return t; }
        public double QiTotal() { double t = 0; foreach (var a in Qi) foreach (var v in a) t += v; foreach (var a in LitQi) foreach (var v in a) t += v; return t; }
        // 应保持不变的两个数（干物质、养分）
        public (double dry, double nut) Balance() => (DryTotal() - Added - Fixed + Respired, NutTotal() - NutK * Added - Weathered);
        public double Sum(int s) { double t = 0; foreach (var v in Mass[s]) t += v; return t; }

        // ---------- 每月 ----------
        sealed class Acc { public double Fixed, Resp, Weather, Sea; public void Clear() { Fixed = Resp = Weather = Sea = 0; } }
        readonly Acc[] _acc;

        public void StepMonth(int m)
        {
            int GW = WorldField.GW;
            Par.For(0, WorldField.GH, y => { var a = _acc[y]; a.Clear(); for (int i = y * GW, e = i + GW; i < e; i++) Cell(i, m, a); });
            foreach (var a in _acc) { Fixed += a.Fixed; Respired += a.Resp; Weathered += a.Weather; W.Sea += a.Sea; }
        }

        // ---------- 共用的物理小函数 ----------
        public static float TempFit(Species sp, float T, float cold)
        {
            if (T <= 0 && sp.Plant) return 0;          // 冻土不长
            float d = (T - (sp.TOpt - cold)) / sp.TWidth; return Math.Max(0, 1 - d * d);
        }
        public static float ColdF(Species sp, float T, float cold) => 1 + Math.Max(0, Math.Abs(T - (sp.TOpt - cold)) - 0.5f * sp.TWidth) / sp.TWidth;
        public static float SeasonLight(int m) => 0.6f - 0.4f * MathF.Cos(2 * MathF.PI * (m - 1) / 12f);
        static float RockWeather(RockKind r) => r == RockKind.Igneous ? 1.5f : r == RockKind.Ore ? 0.8f : 1f;
        static float Noise(int i, long t, int k)
        {
            unchecked
            {
                uint h = (uint)i * 0x9E3779B1u ^ (uint)t * 0x85EBCA77u ^ (uint)k * 0xC2B2AE3Du;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h / 2147483648f - 1;
            }
        }
        // 屋顶、墙柱挡掉的光：细格里有顶或实心构件的比例
        float Roofed(int i)
        {
            if (S == null || !S.Owned[i]) return 0;
            var p = S.Get(i); if (p == null) return 0;
            int c = 0; for (int k = 0; k < Patch.NN; k++) if (p.Parts[k].Kind == PartKind.Roof || Shape.Solid(p.Parts[k])) c++;
            return c / (float)Patch.NN;
        }
    }
}
```

- [ ] **写 `Core/Life/Biota.Cell.cs`：**

```csharp
// 一格一个月（只动本格，按行并行）：养分来源（腐殖、风化）→ 光从高往低分 → 取能量（光合 / 浮游 / 进食）→ 花能量（维持、长身体、繁殖）
//   → 自然选择与变异 → 灵气吸放 → 衰老死亡变枯物 → 枯物腐坏还土。海与账按行累计。
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        void Cell(int i, int m, Acc a)
        {
            Prod[i] = 0;
            if (_f.Terrain.Height[i] < 0) return;
            float an = _f.Anomaly != null ? _f.Anomaly[i] : 0;
            float T = Cl.Temp(i, m, an), rain = Cl.Rain(i, m, an);
            // 1. 养分来源：东西烂成的腐殖并进土里（腐殖分解，养分留下）；岩石风化
            var hum = _f.Matter?.Humus;
            if (hum != null && hum[i] > 0) { Nut[i] += NutK * hum[i]; a.Resp += hum[i]; hum[i] = 0; }
            float wz = WeatherK * RockWeather(_f.Terrain.Rock[i]) * Math.Clamp(T / 15f, 0, 2) * Math.Clamp(rain / 60f, 0, 1);
            Nut[i] += wz; a.Weather += wz;
            bool wet = Wet(i);
            // 2. 植物：光从高往低分，最高的先拿
            float L = Cl.Sun[i] * SeasonLight(m) * (1 - Roofed(i)), L0 = L;
            float cap = W.GroundCap(i), gfill = cap > 0 ? W.Ground[i] / cap : 0;
            foreach (int s in _byHeight)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M <= 0) continue;
                float c = Cold[s][i];
                float tf = wet ? 0 : TempFit(sp, T, c), wf = Math.Clamp(gfill / sp.WetOpt, 0, 1);
                float fs = 1 - MathF.Exp(-sp.LeafK * M / Area);
                float P = PhotoK * Grow[s][i] * L * fs * tf * wf;
                L *= 1 - fs;
                float R = Maint(sp, s, i, M, T) * (tf * wf > 0 ? 1 : Dormant);
                a.Fixed += P; Prod[i] += P;
                float tw = Math.Min(W.Ground[i], P * Transp / 1000f); W.Ground[i] -= tw; a.Sea += tw;
                Budget(s, i, P, R, m, a);
                if (T > 0) Cold[s][i] += SelK * (TempFit(sp, T, c + 1) - TempFit(sp, T, c - 1));
            }
            // 3. 动物群：鱼吃水里的浮游（只在水里）；兔按饱和捕食吃本格的草谷根灌
            for (int s = Species.Fish; s < NS; s++)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M <= 0) continue;
                if (sp.Aquatic != wet) { Kill(s, i, M); continue; }   // 鱼离水、兔落水
                float c = Cold[s][i], E;
                if (sp.Feed == Feed.Plankton) { E = PhotoK * 0.3f * Grow[s][i] * L0 * TempFit(sp, T, c); a.Fixed += E; Prod[i] += E; }
                else
                {
                    float D = 0; foreach (int p in sp.Eats) D += Avail(p, i);
                    E = 0;
                    if (D > 0)
                    {
                        float want = sp.Attack * Grow[s][i] * M * (1 + sp.WaterRatio) * D / (1 + sp.Handle * D);
                        var q = _q5 ??= new float[5];
                        foreach (int p in sp.Eats) E += Consume(p, i, want * Avail(p, i) / D, sp, q);
                        for (int e = 0; e < 5; e++) { if (q[e] <= 0) continue; if (e == sp.Elem) Qi[s][i] += q[e]; else _f.AddQi(e, i, q[e]); q[e] = 0; }
                    }
                }
                Budget(s, i, E, Maint(sp, s, i, M, T), m, a);
                Cold[s][i] += SelK * (ColdF(sp, T, c - 1) - ColdF(sp, T, c + 1));
            }
            // 4. 灵气、衰老死亡、种子烂
            for (int s = 0; s < NS; s++)
            {
                var sp = Sp[s]; float M = Mass[s][i];
                if (M > 0) Kill(s, i, sp.Annual && m == 11 ? M : M / (sp.LifeYr * 12 * Size[s][i]));
                if (Ed[s][i] > 0) { float d = Ed[s][i] * EdRot; Ed[s][i] -= d; Lit[i] += d; }
                QiStep(s, i);
            }
            // 5. 枯物照物质四律腐坏：温度、湿度定快慢；分解掉的养分留土里，灵气归地下
            if (Lit[i] > 0)
            {
                float tfac = T <= 0 ? 0.02f : MathF.Pow(2, (T - 20) / 10), wfac = Math.Clamp(rain / 60f, 0.2f, 1);
                float sh = Math.Min(1, LitRot * tfac * wfac), dl = Lit[i] * sh;
                for (int e = 0; e < 5; e++) { float q = LitQi[e][i] * sh; LitQi[e][i] -= q; _f.Under[e][i] += q; }
                Lit[i] -= dl; Nut[i] += NutK * dl; a.Resp += dl;
            }
        }
        [ThreadStatic] static float[] _q5;

        // 维持耗能 ∝ 个体体重^0.75 × 冷热系数；一群 = 总湿重 × 个体体重^-0.25
        float Maint(Species sp, int s, int i, float dry, float T)
            => sp.MaintK * dry * (1 + sp.WaterRatio) * MathF.Pow(sp.Adult * Size[s][i], -0.25f) * ColdF(sp, T, Cold[s][i]);

        // 花能量：E 先付维持；有余按养分长身体（繁殖季一部分长成种子/果/块根，动物长成新个体就是群量变多）；不够烧自身
        void Budget(int s, int i, float E, float R, int m, Acc a)
        {
            var sp = Sp[s]; float net = E - R;
            if (net >= 0)
            {
                float g = Math.Min(net * (sp.Plant ? 1 : GrowEff), Nut[i] / NutK);
                a.Resp += E - g; Nut[i] -= NutK * g;
                if (sp.Repro > 0 && sp.InSeason(m)) { Ed[s][i] += g * sp.Repro; Mass[s][i] += g * (1 - sp.Repro); } else Mass[s][i] += g;
                Mutate(s, i, g);
            }
            else
            {
                float burn = Math.Min(-net, Mass[s][i]), tot = Mass[s][i] + Ed[s][i];
                float q = tot > 0 ? Qi[s][i] * burn / tot : 0; Qi[s][i] -= q; _f.AddQi(sp.Elem, i, q);
                Mass[s][i] -= burn; Nut[i] += NutK * burn; a.Resp += E + burn;
            }
        }

        void Mutate(int s, int i, float g)
        {
            float tot = Mass[s][i] + Ed[s][i]; if (g <= 0 || tot <= 0) return;
            float r = Math.Min(1, g / tot) * MutK; long t = _f.Tick;
            Cold[s][i] += r * Sp[s].TWidth * Noise(i, t, s * 3);
            Grow[s][i] *= 1 + r * Noise(i, t, s * 3 + 1);
            Size[s][i] *= 1 + r * Noise(i, t, s * 3 + 2);
        }

        // 死：干重变枯物，带走按量分到的灵气
        void Kill(int s, int i, float d)
        {
            float tot = Mass[s][i] + Ed[s][i]; d = Math.Min(d, Mass[s][i]); if (d <= 0) return;
            float q = Qi[s][i] * d / tot; Qi[s][i] -= q; LitQi[Sp[s].Elem][i] += q;
            Mass[s][i] -= d; Lit[i] += d;
            if (Mass[s][i] < 1e-4f && Ed[s][i] <= 0) { Lit[i] += Mass[s][i]; LitQi[Sp[s].Elem][i] += Qi[s][i]; Mass[s][i] = 0; Qi[s][i] = 0; }
        }

        // 灵气：按未满程度从本格吸，按存量慢慢散回；容量 = 亲近 × 干重 × Matter.StoreK（与东西同一公式）
        void QiStep(int s, int i)
        {
            var sp = Sp[s]; int e = sp.Elem; float tot = Mass[s][i] + Ed[s][i], q = Qi[s][i];
            if (tot <= 0) { if (q > 0) { LitQi[e][i] += q; Qi[s][i] = 0; } return; }
            float cap = sp.Aff * tot * Matter.StoreK, F = Math.Max(0, _f.Field[e][i]);
            float dq = AbsorbK * F * (1 - q / cap) - LeakK * q;
            dq = Math.Clamp(dq, -q, F);
            if (dq != 0) { _f.AddQi(e, i, -dq); Qi[s][i] = q + dq; }
        }

        // 能被吃的量：植物 = 种子/果/块根 + 植株能啃的部分；动物 = 全身
        public float Avail(int p, int i) => Sp[p].Plant ? Ed[p][i] + Sp[p].EdibleFrac * Mass[p][i] : Mass[p][i];

        // 吃掉 p 在格 i 的 kg 干料（先吃种子/果，再吃植株）：折成能量返回；消化不了的成粪（进枯物），消化掉部分的养分排回土里；
        //   被吃部分的灵气加进 qi（由吃的一方处理：存得住就存，存不住散回）
        public float Consume(int p, int i, float kg, Species eater, float[] qi)
        {
            var sp = Sp[p]; float tot = Mass[p][i] + Ed[p][i];
            float fe = Math.Min(kg, Ed[p][i]), fm = Math.Min(Math.Max(0, kg - fe), sp.Plant ? sp.EdibleFrac * Mass[p][i] : Mass[p][i]);
            float took = fe + fm; if (took <= 0 || tot <= 0) return 0;
            float q = Qi[p][i] * took / tot; Qi[p][i] -= q; qi[sp.Elem] += q;
            Ed[p][i] -= fe; Mass[p][i] -= fm;
            float E = Math.Min(took, fe * eater.EnergyOf(sp, true) + fm * eater.EnergyOf(sp, false));
            Lit[i] += took - E; Nut[i] += NutK * E;
            return E;
        }
    }
}
```

- [ ] **改 `Core/Rules/WorldField.cs`**（三处）：
  1. 在 `public Shape Shape;` 上一行加 `public Xianxia.Life.Biota Biota;           // 1b-3 生物与养分（开天后为空，Populate 才铺物种）`
  2. `AttachShape()` 末尾 `Shape.Matter = Matter;` 之后加 `Biota = new Xianxia.Life.Biota(this);`
  3. `Step()` 里 `Matter?.StepMonth(m);` 下一行加 `Biota?.StepMonth(m);`

- [ ] **编译检查**（用户要求：每任务只做编译检查）：`bash Tests/run.sh only=生物 2>&1 | grep -m5 "error"` 无输出；有空可看 `bash Tests/run.sh only=生物 | tail` 本任务用例通过。另 `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj 2>&1 | tail -2` 为 `0 Error(s)`。（任务 1 的文件一并在此编译通过；`Spread` 用的缓冲已在 `Biota.cs` 声明，未用不报错。）
- [ ] **提交**：`git add Core/Life/Biota.cs Core/Life/Biota.Cell.cs Core/Rules/WorldField.cs Tests/BiotaTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-3: Biota core — per-cell growth, light layers, nutrients, qi, death, litter"`

## 任务 3：扩散与径流

**Files:** Create `Core/Life/Biota.Spread.cs`；Modify `Core/Life/Biota.cs`、`Tests/BiotaTests.cs`

- [ ] **写测试**：追加扩散、风化：

```csharp
        T.Case("生物·扩散：春天种子发芽、一部分落到邻格；兔偏向草多的邻格；量守恒", () =>
        {
            var w = W; var L = Fresh(); int G = WorldField.GW;
            int i = Enumerable.Range(G + 1, N - 2 * G - 2).First(k => Flat(w, k) && Flat(w, k + 1) && Flat(w, k - 1) && Flat(w, k + G) && Flat(w, k - G));
            L.AddSeed(Species.Grass, i, 10); L.Add(Species.Rabbit, i, 1); L.Add(Species.Grass, i + 1, 50);
            var b0 = L.Balance();
            L.StepMonth(3);
            T.True(L.Mass[Species.Grass][i - 1] > 0, "种子落到邻格发芽");
            T.True(L.Mass[Species.Rabbit][i + 1] > L.Mass[Species.Rabbit][i - 1], "兔偏向草多的一边");
            var b1 = L.Balance();
            T.Near(b0.dry, b1.dry, 1e-2, "干物质账"); T.Near(b0.nut, b1.nut, 1e-2, "养分账");
        });
        T.Case("生物·风化：没有生物的荒地，土里养分逐年慢慢变多", () =>
        {
            var w = W; var L = Fresh();
            var flow = new double[N];
            Months(w, 12, () => { for (int k = 0; k < N; k++) flow[k] += w.Water.Flow[k]; });
            int i = Enumerable.Range(0, N).Where(k => Flat(w, k)).OrderBy(k => flow[k]).First();
            var y = new List<float> { L.Nut[i] };
            for (int k = 0; k < 5; k++) { Months(w, 12); y.Add(L.Nut[i]); }
            for (int k = 1; k <= 5; k++) T.True(y[k] > y[k - 1], $"第 {k} 年 {y[k - 1]:F3} → {y[k]:F3}");
            T.True(y[5] - y[0] < 0.2f * y[0], "慢慢");
        });
```

- [ ] **写 `Core/Life/Biota.Spread.cs`：**

```csharp
// 扩散与径流：种子春天发芽、一部分落到邻格；兔、鱼每月一部分偏向食物多的邻格（一群小动物的粗算，不是个体行为）；
//   养分随地表径流顺流向往下游走，流进海的记 SeaNut。都是成对记账，守恒。
using System;
using Xianxia.Rules;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        void Germinate()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int s = 0; s < Species.Fish; s++)
            {
                var sp = Sp[s]; var M = Mass[s]; var E = Ed[s];
                Par.For(0, WorldField.GH, y =>
                {
                    for (int i = y * WorldField.GW, e = i + WorldField.GW; i < e; i++)
                    {
                        _wg[i] = Land(i) ? 1 : 0;
                        float g = E[i] * Germ; if (g <= 0) { _go[i] = 0; continue; }
                        float stay = g * (1 - sp.Disperse); E[i] -= stay; M[i] += stay;
                        _go[i] = g - stay;
                    }
                });
                Spread(s, E, M);
            }
        }

        void MoveAnimals(int s)
        {
            var sp = Sp[s]; var M = Mass[s];
            Par.For(0, WorldField.GH, y =>
            {
                for (int i = y * WorldField.GW, e = i + WorldField.GW; i < e; i++)
                {
                    bool ok = _f.Terrain.Height[i] >= 0 && Wet(i) == sp.Aquatic;
                    float food = 0; if (ok) foreach (int p in sp.Eats) food += Avail(p, i);
                    _wg[i] = ok ? food + 0.01f : 0;
                    _go[i] = M[i] * sp.Disperse;
                }
            });
            Spread(s, M, M);
        }

        // 每格把 _go[i] 从 src 拿出，按四邻权重 _wg 分进邻格的 dst（四邻都去不了就不动）；灵气、平均性状随量走
        void Spread(int s, float[] src, float[] dst)
        {
            int W = WorldField.GW, H = WorldField.GH;
            float[] M = Mass[s], E = Ed[s], Q = Qi[s], C = Cold[s], G = Grow[s], Z = Size[s];
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float sw = 0;
                    if (x > 0) sw += _wg[i - 1]; if (x < W - 1) sw += _wg[i + 1]; if (y > 0) sw += _wg[i - W]; if (y < H - 1) sw += _wg[i + W];
                    _sw[i] = sw; float g = sw > 0 ? Math.Min(_go[i], src[i]) : 0; _go[i] = g;
                    float tot = M[i] + E[i]; _qm[i] = tot > 0 ? Q[i] * g / tot : 0;
                }
            });
            Par.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float wi = _wg[i], im = 0, iq = 0, ic = 0, ig = 0, iz = 0;
                    void From(int j) { float g = _go[j]; if (g <= 0) return; float f = wi / _sw[j]; im += g * f; iq += _qm[j] * f; ic += g * f * C[j]; ig += g * f * G[j]; iz += g * f * Z[j]; }
                    if (wi > 0) { if (x > 0) From(i - 1); if (x < W - 1) From(i + 1); if (y > 0) From(i - W); if (y < H - 1) From(i + W); }
                    _inM[i] = im; _inQ[i] = iq; _inC[i] = ic; _inG[i] = ig; _inZ[i] = iz;
                }
            });
            Par.For(0, H, y =>
            {
                for (int i = y * W, e = i + W; i < e; i++)
                {
                    src[i] -= _go[i]; Q[i] -= _qm[i];
                    float im = _inM[i]; if (im <= 0) continue;
                    float b = Math.Max(0, M[i] + E[i]), nm = b + im;
                    C[i] = (C[i] * b + _inC[i]) / nm; G[i] = (G[i] * b + _inG[i]) / nm; Z[i] = (Z[i] * b + _inZ[i]) / nm;
                    dst[i] += im; Q[i] += _inQ[i];
                }
            });
        }

        // 养分随径流顺流向下（上游先算）；流进海的记海账
        void Leach()
        {
            var h = _f.Terrain.Height;
            foreach (int i in W.Order)
            {
                if (h[i] < 0 || Nut[i] <= 0) continue;
                float mv = Nut[i] * Math.Min(0.3f, LeachK * W.Flow[i] / Area);
                if (mv <= 0) continue;
                Nut[i] -= mv; int d = W.Down[i];
                if (d < 0 || h[d] < 0) SeaNut += mv; else Nut[d] += mv;
            }
        }
    }
}
```

- [ ] **改 `Biota.StepMonth`**：在 `foreach (var a in _acc) ...` 一行之后加

```csharp
            if (m == 3) Germinate();
            MoveAnimals(Species.Fish); MoveAnimals(Species.Rabbit);
            Leach();
```

- [ ] **编译检查**（用户要求：每任务只做编译检查）：`bash Tests/run.sh only=生物 2>&1 | grep -m5 "error"` 无输出；有空可看 `bash Tests/run.sh only=生物 | tail` 本任务用例通过。另 `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj 2>&1 | tail -2` 为 `0 Error(s)`。
- [ ] **提交**：`git add Core/Life/Biota.Spread.cs Core/Life/Biota.cs Tests/BiotaTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-3: seed/animal spread + nutrient runoff"`

## 任务 4：大动物（Body）物理函数

**Files:** Create `Core/Life/Beast.cs`；Modify `Tests/BiotaTests.cs`

- [ ] **写测试**：在 `Roof` 工具之后加狼群驱动工具（测试充当意志层）：

```csharp
    // 一群狼由测试当「意志」：去附近兔最多的格、吃、过月、繁殖
    static void Wolves(Biota L, List<Body> pack, Func<double> rng)
    {
        foreach (var b in pack.ToList())
        {
            if (!b.Alive) continue;
            int cx = (int)b.X, cy = (int)b.Y, best = b.Cell;
            for (int y = cy - 6; y <= cy + 6; y++) for (int x = cx - 6; x <= cx + 6; x++)
                    if (WorldField.InMap(x, y) && L.Mass[Species.Rabbit][WorldField.Idx(x, y)] > L.Mass[Species.Rabbit][best]) best = WorldField.Idx(x, y);
            b.X = best % WorldField.GW + 0.5f; b.Y = best / WorldField.GW + 0.5f;
            Beast.Forage(b, L, Species.Rabbit);
            Beast.Month(b, L);
            pack.AddRange(Beast.Breed(b, L, rng));
        }
    }
```

  再在 `Register()` 末尾追加大动物、捕食：

```csharp
        T.Case("生物·大动物：狼吃兔群能维持体重；不吃饿死成尸体，尸体烂成腐殖还土", () =>
        {
            var w = W; var L = Fresh(); var rng = BTH.Rng(5);
            int c = Enumerable.Range(0, N).First(i => Flat(w, i) && i % WorldField.GW > 20 && i / WorldField.GW > 20);
            int cx = c % WorldField.GW, cy = c / WorldField.GW;
            var wolf = Beast.Spawn(L, Species.Wolf, cx + 0.5f, cy + 0.5f, 3, rng); float m0 = wolf.Mass;
            for (int k = 0; k < 12; k++)
            {
                for (int y = cy - 3; y <= cy + 3; y++) for (int x = cx - 3; x <= cx + 3; x++) { int j = WorldField.Idx(x, y); L.Add(Species.Rabbit, j, Math.Max(0, 3 - L.Mass[Species.Rabbit][j])); }
                T.True(Beast.Forage(wolf, L, Species.Rabbit) > 0, "吃到");
                w.Step(); Beast.Month(wolf, L); w.Tick++;
            }
            T.True(wolf.Alive && wolf.Deficit == 0 && wolf.Mass >= 0.99f * m0, "吃兔维持体重");
            int hc = Enumerable.Range(0, N).First(i => Flat(w, i) && Math.Abs(i % WorldField.GW - cx) + Math.Abs(i / WorldField.GW - cy) > 15);
            var h = Beast.Spawn(L, Species.Wolf, hc % WorldField.GW + 0.5f, hc / WorldField.GW + 0.5f, 3, rng);
            int months = 0; while (h.Alive && months < 12) { w.Step(); Beast.Month(h, L); w.Tick++; months++; }
            T.True(!h.Alive && h.Cause == "starve", $"饿死（{months} 个月）");
            var body = w.Matter.All.Last(t => t.C[(int)Comp.Fat] > 0);
            float dry0 = body.Dry, nut0 = L.Nut[hc];
            Months(w, 12);
            T.True(!w.Matter.All.Contains(body) || body.Dry < 0.5f * dry0, "尸体烂掉");
            T.True(L.Nut[hc] > nut0, "腐殖还土成养分");
        });
        T.Case("生物·捕食：草和兔——兔涨到草撑不住后回落；加狼后三者起伏、不全灭", () =>
        {
            var w = W; var L = Fresh(); var rng = BTH.Rng(4);
            for (int i = 0; i < N; i++) if (L.Land(i)) { L.Add(Species.Grass, i, 30); L.Add(Species.Rabbit, i, 0.2f); }
            var r = new List<double>();
            Months(w, 12 * 15, () => r.Add(L.Sum(Species.Rabbit)));
            int pk = r.IndexOf(r.Max());
            T.True(r.Skip(pk).Min() < 0.7 * r[pk], $"兔峰 {r[pk]:F0} 后回落到 {r.Skip(pk).Min():F0}");
            T.True(L.Sum(Species.Rabbit) > 0 && L.Sum(Species.Grass) > 0, "草兔都还在");
            var pack = new List<Body>();
            for (int k = 0; k < 12; k++) pack.Add(Beast.Spawn(L, Species.Wolf, WorldField.GW * (k + 1) / 13f, WorldField.GH / 2f, 3, rng));
            var n = new List<int>();
            Months(w, 12 * 20, () => { Wolves(L, pack, rng); n.Add(pack.Count(b => b.Alive)); });
            T.True(n.Last() > 0 && L.Sum(Species.Rabbit) > 0 && L.Sum(Species.Grass) > 0, $"三者都在（狼 {n.Last()}）");
            T.True(n.Max() >= n.Min() + 3, $"狼数起伏 {n.Min()}–{n.Max()}");
        });
```

- [ ] **写 `Core/Life/Beast.cs`：**

```csharp
// 大而少的动物（鹿、狼、熊、妖兽）：每只是一个 Body，复用身体物理（代谢、衰老、窍穴被动吸气、灵气散回）；物种参数定体量、寿命、食谱、繁殖。
//   本块只给物理函数：Spawn、Forage（饱和捕食吃某物种）、Month（代谢、长身体、死了变尸体）、Breed。往哪走、吃什么由调用方（阶段 3 意志层；现在是测试）定。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Life
{
    using Body = Xianxia.Body.Body;   // 命名空间 Xianxia.Body 与类同名

    public static class Beast
    {
        static readonly int[] NoXue = Make(-1);
        static int[] Make(int v) { var a = new int[Body.Xue]; Array.Fill(a, v); return a; }

        public static float MassAt(Species sp, float age) => sp.Adult * Math.Min(1, 0.05f + 0.95f * age / sp.MatureYr);
        public static float NeedOf(Species sp, Body b, float T) => sp.MaintK * MathF.Pow(b.Mass, 0.75f) * Biota.ColdF(sp, T, 0);

        static Body New(Biota L, int s, float x, float y, float age, Func<double> rng, float mass, int[] elem, float[] cap0)
        {
            var sp = Species.All[s];
            var b = BodyRules.Born(L.Beasts, x, y, age, L.F.Tick, rng, elem ?? NoXue, cap0 ?? new float[Body.Xue]);
            b.Species = s; b.Life = sp.LifeYr * (0.8f + 0.4f * (float)rng()); b.Mass = mass;
            b.NeedOverride = NeedOf(sp, b, Climate.MeanTemp);
            b.Reserve = BodyRules.ReserveMonths * BodyRules.Need(b);
            return b;
        }
        // 放一只进世界（开局、测试）：记 Added。elem 有亲近窍穴 = 妖兽
        public static Body Spawn(Biota L, int s, float x, float y, float age, Func<double> rng, int[] elem = null, float[] cap0 = null)
        {
            var sp = Species.All[s]; float m = MassAt(sp, age);
            L.Added += m * sp.DryFrac;
            return New(L, s, x, y, age, rng, m, elem, cap0);
        }

        // 在够得着的范围里吃 prey：想吃 = Attack × 体重 × D /（1 + Handle × D），D = 范围里能吃的量；各格按量分摊。返回能量
        public static float Forage(Body b, Biota L, int prey)
        {
            if (!b.Alive || b.Species < 0) return 0;
            var sp = Species.All[b.Species]; int cx = (int)b.X, cy = (int)b.Y, r = sp.Range;
            var cells = new List<(int i, float a)>(); float D = 0;
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (!WorldField.InMap(x, y)) continue;
                    int i = WorldField.Idx(x, y); float a = L.Avail(prey, i);
                    if (a > 0) { cells.Add((i, a)); D += a; }
                }
            if (D <= 0) return 0;
            float want = sp.Attack * b.Mass * D / (1 + sp.Handle * D), E = 0;
            var q = new float[5];
            foreach (var (i, a) in cells) E += L.Consume(prey, i, want * a / D, sp, q);
            L.Respired += E; b.Eaten += E;
            BodyRules.Ingest(b, L.F, q);             // 凡兽存不住，散回所在格
            return E;
        }

        // 一个月：维持需要随体重、冷热；吃够有余又没长成，余下的一半长成身体（这部分不呼出：从呼出账扣回，养分从所在格扣回）；
        //   然后走身体物理（被动吸气、衰老、代谢、饿死）；死了变尸体
        public static void Month(Body b, Biota L)
        {
            if (!b.Alive || b.Species < 0) return;
            var sp = Species.All[b.Species]; var w = L.F; int c = b.Cell;
            float T = w.Climate.Temp(c, w.Month, w.Anomaly != null ? w.Anomaly[c] : 0);
            b.NeedOverride = NeedOf(sp, b, T);
            float surplus = b.Eaten - BodyRules.Need(b) - b.Deficit, target = MassAt(sp, b.Age);
            if (surplus > 0 && b.Mass < target)
            {
                float g = Math.Min(Math.Min(surplus * Biota.GrowEff, (target - b.Mass) * sp.DryFrac), L.Nut[c] / Biota.NutK);
                b.Mass += g / sp.DryFrac; b.Eaten -= g; L.Respired -= g; L.Nut[c] -= Biota.NutK * g;
            }
            BodyRules.Month(b, w, L.Beasts, () => 0.5);
            if (!b.Alive) Corpse(b, L);
        }

        // 死了：身体变成一样东西（尸体），放在所在处；身上的水从海里来（身体的水不单独记账）
        public static Thing Corpse(Body b, Biota L)
        {
            if (b.Mass <= 0 || b.Species < 0 || L.F.Matter == null) return null;
            var sp = Species.All[b.Species]; float dry = b.Mass * sp.DryFrac, water = b.Mass - dry;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            var t = L.F.Matter.Make(fx, fy, (Comp.Fiber, dry * sp.Fiber), (Comp.Sugar, dry * sp.Sugar), (Comp.Fat, dry * sp.Fat), (Comp.Water, water));
            L.F.Water.Sea -= water / 1000; b.Mass = 0;
            return t;
        }

        // 繁殖：成年母兽在繁殖月、吃饱（不亏空、储备满）时生 Litter 只；幼崽的体重从母亲身上来，性状照抄（窍穴走身体遗传）
        public static List<Body> Breed(Body mother, Biota L, Func<double> rng)
        {
            var got = new List<Body>();
            if (!mother.Alive || !mother.Female || mother.Species < 0) return got;
            var sp = Species.All[mother.Species];
            if (mother.Age < sp.MatureYr || L.F.Month != sp.SeasonFrom || mother.Deficit > 0 || mother.Reserve < 0.9f * BodyRules.ReserveMonths * BodyRules.Need(mother)) return got;
            float pup = MassAt(sp, 0);
            if (mother.Mass < 2 * sp.Litter * pup) return got;
            for (int k = 0; k < sp.Litter; k++)
            {
                mother.Mass -= pup;
                var c = New(L, mother.Species, mother.X, mother.Y, 0, rng, pup, mother.XueElem, mother.XueCap0);
                c.MotherId = mother.Id; got.Add(c);
            }
            return got;
        }
    }
}
```

- [ ] **编译检查**（用户要求：每任务只做编译检查）：`bash Tests/run.sh only=生物 2>&1 | grep -m5 "error"` 无输出；有空可看 `bash Tests/run.sh only=生物 | tail` 本任务用例通过。另 `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj 2>&1 | tail -2` 为 `0 Error(s)`。
- [ ] **提交**：`git add Core/Life/Beast.cs Tests/BiotaTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-3: big animals as Body — forage, month, breed, corpse"`

## 任务 5：守恒总账与性能

**Files:** Modify `Tests/BiotaTests.cs`

- [ ] **追加守恒、性能两个用例**（守恒覆盖生长、被吃、死亡、腐坏、径流、大动物饿死成尸体；性能：200×120 全物种每月 < 30 ms，`big` 下 1000×1000 < 1500 ms 并打印 bench 行与内存）：

```csharp
        T.Case("生物·守恒：干物质、养分、灵气、水在生长、被吃、死亡、腐坏、径流各步对得上", () =>
        {
            var w = W; var L = Fresh(); L.Populate(); var rng = BTH.Rng(3);
            int c = Enumerable.Range(0, N).First(i => Flat(w, i));
            var pack = Enumerable.Range(0, 4).Select(k => Beast.Spawn(L, Species.Wolf, c % WorldField.GW + 0.5f, c / WorldField.GW + 0.5f, 3, rng)).ToList();
            var hungry = Beast.Spawn(L, Species.Bear, 1.5f, 1.5f, 5, rng);
            var (d0, n0) = L.Balance(); double q0 = QiAll(w, L), h0 = WaterAll(w);
            Months(w, 36, () => { Wolves(L, pack, rng); Beast.Month(hungry, L); });
            var (d1, n1) = L.Balance();
            T.Near(d0, d1, L.Added * 1e-5, "干物质账");
            T.Near(n0, n1, n0 * 1e-5, "养分账");
            T.Near(q0, QiAll(w, L), q0 * 1e-4, "灵气账");
            T.Near(h0, WaterAll(w), h0 * 1e-6, "水账");
            T.True(L.Fixed > 0 && L.Respired > 0 && L.Weathered > 0 && L.SeaNut > 0, "光合、呼出、风化、入海都发生了");
            T.True(!hungry.Alive, "不吃的熊饿死成尸体");
        });
        T.Case("生物·性能：全物种每月耗时（200×120 < 30 ms；1000×1000 < 1500 ms）", () =>
        {
            var w = W; var L = Fresh(); L.Populate();
            for (int k = 0; k < 2; k++) { L.StepMonth(w.Month); w.Tick++; }
            var sw = Stopwatch.StartNew();
            for (int k = 0; k < 12; k++) { L.StepMonth(w.Month); w.Tick++; }
            double ms = sw.Elapsed.TotalMilliseconds / 12;
            Console.WriteLine($"  bench 生物 {WorldField.GW}×{WorldField.GH}、12 物种：每月 {ms:F1} ms，内存 {GC.GetTotalMemory(false) / 1e6:F0} MB");
            T.True(ms < (WorldField.GW >= 1000 ? 1500 : 30), $"每月 {ms:F1} ms");
            Fresh();
        });
```

- [ ] **编译检查**同上；再跑一次大世界性能（只这一项）：`bash Tests/run.sh big only=性能 2>&1 | tail -3`，记录 bench 行（1000×1000 开天本身要几分钟）。约束：每月 < 1500 ms；内存约 9 物种 × 6 个 float 数组 × 4 MB ≈ 220 MB + 缓冲，超出 1.5 GB 视为问题。
- [ ] **提交**：`git add Tests/BiotaTests.cs && git -c user.name=x -c user.email=x@local commit -m "1b-3: conservation ledger + perf tests"`

## 任务 6：全量测试、修正、同步与推送

- [ ] **全量**：`bash Tests/run.sh 2>&1 | tail -15`，应 `全部通过`（原 76 + 新 11 = 87）。失败按 superpowers:systematic-debugging 查；**只调参数表与起调常数**（`Species.All`、`Biota` 顶部常数），不改规则。参考起调结果：200×120、种子 6 下兔群约 1 年内涨到约 2.4 万 kg 后崩到百 kg 级再回升；生物每月约 10 ms。
- [ ] **Godot 编译**：`/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj 2>&1 | tail -2` → `0 Error(s)`。
- [ ] **提交**（若有修正）：`git add -A && git -c user.name=x -c user.email=x@local commit -m "1b-3: tune after full run"`
- [ ] **同步到项目目录并推 GitHub：**

```bash
rsync -a --exclude .git --exclude .godot --exclude bin --exclude obj /tmp/xx_godot/ ~/Documents/projects/xianxia-world/XianxiaGodot/
bash /tmp/xx_world_sync.sh && cd /tmp/xx_world_repo && git add -A && git -c user.name=ymdfker -c user.email=ymdfker@users.noreply.github.com commit -m "阶段 1b-3 生物与养分" && git push
```

---

## 设计里的含糊处（本计划的定法）

1. **身体按干重记，水不单列**：生物的水随 `WaterRatio` 隐含；植物蒸腾把地下水送回海（水账守恒），尸体的水从海里取。
2. **养分是隐含成分**：一切有机干物质每 kg 含 `NutK = 0.02` kg 养分（东西里的纤维、糖、脂肉、腐殖也算），所以腐坏不必改 `Thing`；`Matter.Humus` 每月并入土里（腐殖分解：干物质记呼出，养分进 `Nut`）。烧掉（炭）不在养分账内——生物测试里不烧东西；人吃东西（`BodyRules.Into`）仍让物质离账，留到 1b-4。
3. **小物种的尸骨不建成 `Thing`**：按格记的枯物池 `Lit`/`LitQi`，用与物质四律同形的温度、湿度因子腐坏（为性能）；大动物的尸体才是 `Thing`，走 `Matter.StepMonth`。
4. **鱼的取能量**：水里浮游生物不单列，按水面光照并进鱼的「浮游」取能量（`Feed.Plankton`），从水格的 `Nut` 取养分。
5. **每格每物种只存主属性灵气**：主属性 = 按成分（湿重）算出的最高亲近（与 `Matter.Affinity` 同表），省内存；被吃时不同属性的灵气存不住就散回本格。草多水，所以「灵草」的主属性实际是水——照规则涌现，不硬改。
6. **自然选择只对耐寒做定向漂移**（适宜度在 ±1 °C 处的差），生长速度、体量只随繁殖变异（±2% × 新长部分占比）并随扩散混合；三者都可遗传。
7. **繁殖**：植物在繁殖季把新长的一部分长成 `Ed`（种子/果/块根），3 月发芽 30%、按 `Disperse` 落四邻；按格记的动物「繁殖 = 群量变多」；大动物 `Breed` 不要求公兽在旁（授精留给意志层），幼崽体重从母亲身上来。
8. **开局不自动铺物种**：`WorldField.Init` 后 `Biota` 为空，避免改变已有测试的灵气/水账；游戏开天后调 `Populate()`。`WorldField.RefreshAffinity` 的木亲近仍是常数（接树木留到以后）。
9. **一年生**：野谷 11 月整株枯（种子留着），冬天冻土（T ≤ 0）光合为 0、维持打一折（休眠）。
10. **性能上限**：200×120 每月 < 30 ms（实测约 10 ms）；1000×1000 每月 < 1500 ms 并打印（`big`）。
