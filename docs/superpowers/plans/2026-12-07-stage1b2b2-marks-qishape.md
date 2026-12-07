# 阶段 1b-2b-2「痕迹与灵气的形状」 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 东西上能刻、写痕迹，痕迹随东西磨损、腐坏、燃烧、淋雨消退；东西按成分亲近五行灵气、吸存、在相邻东西和细格空气间传导，摆放形状因此决定灵气怎么流（聚灵、通道、屏障）。

**Architecture:** 痕迹挂在 `Thing` 上（`Matter.Marks.cs`）。灵气形状分两层：`Thing` 按成分算亲近与容量（`Matter.Qi.cs`）；动过的大格挂 10×10 细格空气灵气（`Shape.Qi.cs`），`WorldField.StepElem` 把大格这个月的灵气增减拆成「上下」（均摊到全部细格）和「水平」（只摊到与边相通的细格），再在细格上松弛：细格空气互扩（墙几乎不透）、细格与没动过的邻大格成对交换、东西与所在细格交换、相邻东西接触传导。`Field[e][big]` 始终 = 该大格细格空气灵气之和；东西里的灵气记在 `Thing.Qi`；五行各自守恒。

**Tech Stack:** C# 9，无 Unity 依赖；无头测试 `Tests/Sim/run.sh`（支持 `only=名字片段`）。

**Spec:** `docs/superpowers/specs/2026-12-07-stage1b2b2-marks-qishape-design.md`

---

## 工作环境（必读）

- 开发仓库 `/tmp/xx_par/main`（git；提交 `git -c user.name=x -c user.email=x@local commit`）。
- 用户要求：每个任务只做编译检查（`bash /tmp/xx_compile.sh`，在仓库根目录执行；若不存在则跑 `run.sh` 见到测试开始就停），最后一个任务统一跑全量 `bash Tests/Sim/run.sh`。3D 编译 `bash /tmp/xx_main_build/build.sh ed 2>&1 | tail -2` 两项 0 错误。
- 已有：`Thing`（`C[8]`、`Qi[5]`、`Temp`、`Dry`、`Hardness`、`At/Fx/Fy`、`Sealed`、`CopyState`）、`Comps`（`N`、`Absorb[]`）、`Matter`（`All`、`Add/Remove/Make/Merge/At`、`Cut`、私有 `Shave`、`StepMonth`、`HotStep`、`InRoom`、`_f`、`S`）、`Shape`（`Touch/Get/Owned/Patches/BigOf/LocalOf/InFine/PartAt/Solid`）、`WorldField`（`Field/Under/Aff[e][i]`、`StepElem(e)`、`Diffusion`、`AttachShape()`）。
- `Matter.Hot.cs` 燃烧把灵气直接加到 `_f.Field[e][big]`；本计划改成经 `ReleaseQi`，保证细格之和不变式。

## 文件结构

| 文件 | 职责 |
|---|---|
| Create `Assets/Scripts/Rules/Matter.Marks.cs` | `Mark`、刻、写、消退 |
| Create `Assets/Scripts/Rules/Matter.Qi.cs` | 成分五行亲近表、东西的亲近与容量、`ReleaseQi` |
| Create `Assets/Scripts/Rules/Shape.Qi.cs` | 细格空气灵气、粗步增减分摊、细格松弛与交换 |
| Modify `Matter.cs`、`Matter.Month.cs`、`Matter.Hot.cs`、`Matter.Force.cs` | 痕迹字段、合并跳过、消退挂钩、灵气走 `ReleaseQi`、摆东西时建细格 |
| Modify `Shape.cs` | `Patch.Q`、`Touch` 时从大格灵气铺细格 |
| Modify `WorldField.cs` | `StepElem` 记上下/水平增减，调 `Shape.QiStep` |
| Create `Tests/Sim/QiShapeTests.cs` | 全部测试 |

---

### Task 1: 痕迹

**Files:** Create `Matter.Marks.cs`、`Tests/Sim/QiShapeTests.cs`；Modify `Matter.cs`（`Thing.Marks`、`Merge` 返回 bool）、`Matter.Force.cs`（`Shave` 消退）、`Matter.Month.cs`（腐坏、淋雨消退）、`Matter.Hot.cs`（烧掉消退）

- [ ] **Step 1: 测试**

```csharp
// 痕迹与灵气的形状（阶段 1b-2b-2）
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class QiShapeTests
{
    static WorldField _f;
    static WorldField F { get { if (_f == null) { _f = new WorldField { Seed = 4 }; _f.Init(); } return _f; } }
    static int _pick;
    static (int fx, int fy, int big) Flat()
    {
        var f = F; int n = WorldField.GW * WorldField.GH, skip = _pick++;
        for (int i = 0; i < n; i++)
        {
            if (f.Terrain.Height[i] < 50 || f.Terrain.Slope[i] > 0.2f || f.Shape.Owned[i] || f.Water.Surf[i] > 1) continue;
            if (skip-- > 0) continue;
            return (i % WorldField.GW * 10 + 5, i / WorldField.GW * 10 + 5, i);
        }
        throw new Exception("没有平地");
    }
    static double QiE(WorldField f, int e) { double s = 0; foreach (var v in f.Field[e]) s += v; foreach (var v in f.Under[e]) s += v; foreach (var t in f.Matter.All) s += t.Qi[e]; return s; }

    public static void Register()
    {
        T.Case("痕迹：铁刻得动石、石刻不动铁；炭写得上木板、写不上铁；淋雨字消、屋里不消；削掉一半痕迹变浅；烧完没了；带痕迹的不合并", () =>
        {
            var m = F.Matter; var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 2)); iron.Block = 1;
            var slab = m.Make(fx, fy, (Comp.Mineral, 40)); slab.Block = 1;
            var mk = m.Carve(iron, slab, "界", 1, 30);
            T.True(mk != null && mk.Depth > 0, "铁刻石");
            T.True(m.Carve(slab, iron, "界", 1, 30) == null, "石刻不动铁");
            float d1 = mk.Depth; m.Carve(iron, slab, "界", 1, 30, mk); T.True(mk.Depth > d1, "刻得越久越深");
            var board = m.Make(fx + 1, fy, (Comp.Fiber, 5)); board.Block = 1;
            var ink = m.Make(fx + 1, fy, (Comp.Char, 0.2f));
            float b0 = board.Mass;
            var w = m.Write(ink, board, "账", 0.01f);
            T.True(w != null && board.Mass > b0, "炭写木板，墨的质量到木板上");
            T.True(m.Write(ink, iron, "账", 0.01f) == null, "写不上铁");
            // 淋雨：露天一年；对照：屋里（用密封模拟不淋雨）
            var dry = m.Make(fx + 2, fy, (Comp.Fiber, 5)); dry.Block = 1; dry.Sealed = true;
            var wd = m.Write(ink, dry, "账", 0.01f);
            for (int k = 0; k < 12; k++) m.StepMonth(k + 1);
            T.True(!board.Marks.Contains(w), "淋一年雨字没了");
            T.True(dry.Marks.Contains(wd), "不淋雨的还在");
            float before = mk.Depth; m.Cut(iron, slab, 50, 100);
            T.True(mk.Depth < before, "削掉一部分，刻痕变浅");
            var other = m.Make(fx, fy, (Comp.Mineral, 40)); other.Block = 1;
            T.True(!m.Merge(slab, other), "带痕迹的不合并");
            var plank = m.Make(fx + 5, fy, (Comp.Fiber, 5), (Comp.Water, 0.2f)); plank.Block = 1;
            var pw = m.Write(ink, plank, "契", 0.01f); plank.Temp = 400; m.RunHot(7);
            T.True(!plank.Marks.Contains(pw), "烧完痕迹没了");
        });
    }
}
```

- [ ] **Step 2: 实现**

`Matter.cs`：`Thing` 里加 `public List<Mark> Marks;`（null 表示没有，省内存）；`CopyState` 不复制痕迹。`Merge` 改为：

```csharp
        public bool Merge(Thing a, Thing b)
        {
            if ((a.Marks != null && a.Marks.Count > 0) || (b.Marks != null && b.Marks.Count > 0)) return false;   // 带痕迹的各是各
            /* 原有合并代码不变 */
            return true;
        }
```

`Matter.Marks.cs`：

```csharp
// 痕迹（阶段 1b-2b-2）：力作用在东西表面留下的记号。世界只记「哪样东西上有什么、多深」，内容是什么意思由看的人认（阶段 2/3）。
//   刻：工具比表面硬才刻得上，深浅 ∝ 硬度差 × 用力 × 时间；削下的料照切削规则成碎屑。
//   写：一份「墨」留在能吸的表面上（成分 Absorb > 0）；墨的质量并进被写的东西。
//   消退：东西被削、烂、烧掉干料的比例 p，痕迹减 2p；写的痕迹淋雨每月再减 0.3。到 0 删除。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed class Mark { public object Content; public float Depth; public bool Written; }

    public sealed partial class Matter
    {
        public const float CarveRate = 0.002f;     // 深浅 / (硬度差 · 用力 · 分钟)
        public const float RainFade = 0.3f;

        // 刻：返回这条刻痕（继续刻同一条传 into）；刻不上返回 null
        public Mark Carve(Thing tool, Thing target, object content, float force, float minutes, Mark into = null)
        {
            float d = tool.Hardness - target.Hardness;
            if (d <= 0) { Cut(tool, target, force, minutes); return null; }   // 工具更软：只是磨了工具
            Cut(tool, target, force * 0.1f, minutes);                           // 刻痕也削下一点料
            var mk = into ?? new Mark { Content = content };
            mk.Depth = Math.Min(1, mk.Depth + CarveRate * d * force * minutes);
            (target.Marks ??= new List<Mark>()); if (!target.Marks.Contains(mk)) target.Marks.Add(mk);
            return mk;
        }

        // 写：从 ink 里取 kg 的墨写到 target 上；表面吸不住返回 null
        public Mark Write(Thing ink, Thing target, object content, float kg)
        {
            float dry = target.Dry; if (dry <= 0 || ink.Dry < kg) return null;
            float absorb = 0; for (int k = 1; k < Comps.N; k++) absorb += target.C[k] * Comps.Absorb[k];
            if (absorb / dry < 0.05f) return null;
            float idry = ink.Dry;
            for (int k = 1; k < Comps.N; k++) { float v = ink.C[k] * kg / idry; ink.C[k] -= v; target.C[k] += v; }
            for (int e = 0; e < 5; e++) { float q = ink.Qi[e] * kg / idry; ink.Qi[e] -= q; target.Qi[e] += q; }
            var mk = new Mark { Content = content, Depth = 1, Written = true };
            (target.Marks ??= new List<Mark>()).Add(mk);
            return mk;
        }

        // 东西失去干料比例 p（削、烂、烧）：痕迹变浅
        public static void Fade(Thing t, float p, bool writtenOnly = false)
        {
            if (t.Marks == null || p <= 0) return;
            for (int i = t.Marks.Count - 1; i >= 0; i--)
            {
                var mk = t.Marks[i]; if (writtenOnly && !mk.Written) continue;
                mk.Depth -= p; if (mk.Depth <= 1e-4f) t.Marks.RemoveAt(i);
            }
        }
    }
}
```

挂钩：
- `Matter.Force.cs` `Shave(t, kg)` 开头 `float dry = t.Dry;` 之后加 `Fade(t, 2 * kg / dry);`
- `Matter.Month.cs` 腐坏：在腐坏循环前记 `float dryBefore = t.Dry;`，腐殖还土之后 `if (dryBefore > 0) Fade(t, 2 * Math.Max(0, dryBefore - t.Dry) / dryBefore);`；淋湿分支（`rained`）里加 `Fade(t, RainFade, writtenOnly: true);`
- `Matter.Hot.cs` 燃烧：`dry0 > 0` 时加 `Fade(t, 2 * gone / dry0);`；东西因质量 < 1e-4 被移除时痕迹随之消失（无需处理）。

- [ ] **Step 3: 编译检查**；**Step 4: 提交** `"1b-2b-2: marks: carve, write, fade"`

---

### Task 2: 东西的五行亲近、容量；灵气走 `ReleaseQi`；摆东西建细格

**Files:** Create `Matter.Qi.cs`；Modify `Matter.cs`（`Make`、`Add` 地上东西 `Touch`）、`Matter.Hot.cs`（燃烧灵气走 `ReleaseQi`）、`Tests/Sim/QiShapeTests.cs`

- [ ] **Step 1: 测试**

```csharp
        T.Case("亲近：铁亲近金、木头亲近木、炭越热火越亲近；容量随亲近和质量", () =>
        {
            var m = F.Matter; var (fx, fy, _) = Flat();
            var iron = m.Make(fx, fy, (Comp.Metal, 1)); var wood = m.Make(fx, fy, (Comp.Fiber, 1));
            var coal = m.Make(fx, fy, (Comp.Char, 1));
            T.True(Matter.Affinity(iron, 0) > 0.8f && Matter.Affinity(iron, 1) < 0.1f, "铁亲近金");
            T.True(Matter.Affinity(wood, 1) > 0.7f, "木头亲近木");
            float cold = Matter.Affinity(coal, 3); coal.Temp = 500;
            T.True(Matter.Affinity(coal, 3) > cold, "热炭火亲近更高");
            var big = m.Make(fx, fy, (Comp.Metal, 10));
            T.True(Matter.Capacity(big, 0) > Matter.Capacity(iron, 0) * 5, "量大存得多");
            T.True(F.Shape.Owned[Shape.BigOf(fx, fy)], "摆了东西的大格有细格");
        });
```

- [ ] **Step 2: 实现 `Matter.Qi.cs`**

```csharp
// 灵气的形状（阶段 1b-2b-2）之一：东西的五行亲近由成分按质量加权（参数表），火的亲近随温度升（与 1b-1 地气同一做法）。
//   容量 = 亲近 × 干料 × StoreK：亲近高、量大的东西存得多。ReleaseQi：灵气回到某细格的空气里（保持「大格灵气 = 细格之和」）。
using System;

namespace Xianxia.Rules
{
    public sealed partial class Matter
    {
        //                                         金    木    水    火    土
        public static readonly float[][] CompAff = {
            new[] { 0f,   0.1f, 0.9f, 0f,   0f   },   // 水
            new[] { 0f,   0.8f, 0.1f, 0.1f, 0f   },   // 纤维
            new[] { 0f,   0.5f, 0.1f, 0.1f, 0.1f },   // 糖
            new[] { 0f,   0.3f, 0.2f, 0.2f, 0f   },   // 脂肉
            new[] { 0f,   0.1f, 0f,   0.7f, 0.1f },   // 炭
            new[] { 0.1f, 0f,   0f,   0f,   0.7f },   // 矿物
            new[] { 0.9f, 0f,   0f,   0f,   0.1f },   // 金属
            new[] { 0f,   0.3f, 0.2f, 0f,   0.5f },   // 腐殖
        };
        public const float StoreK = 1f;

        public static float Affinity(Thing t, int e)
        {
            float m = t.Mass; if (m <= 0) return 0;
            float s = 0; for (int k = 0; k < Comps.N; k++) s += t.C[k] * CompAff[k][e];
            s /= m;
            if (e == 3) s += Math.Max(0, t.Temp - 15) / 20f * 0.1f;
            return Math.Min(1.5f, s);
        }
        public static float Capacity(Thing t, int e) => Affinity(t, e) * Math.Max(0, t.Dry) * StoreK;

        // 灵气回到 (fx, fy) 所在处的天地灵气：有细格就进细格空气，并同步大格
        public void ReleaseQi(int fx, int fy, int e, float q)
        {
            if (q == 0) return;
            int big = Shape.BigOf(fx, fy);
            var p = S?.Get(big);
            if (p != null && p.Q != null) p.Q[e][Shape.LocalOf(fx, fy)] += q;
            _f.Field[e][big] += q;
        }
    }
}
```

`Matter.cs` 的 `Add`：`if (t.At == Where.Ground && S != null) S.Touch(Shape.BigOf(t.Fx, t.Fy));`（`Make` 走 `Add`）。
`Matter.Hot.cs` 燃烧：把 `_f.Field[e][big] += qq;` 换成 `ReleaseQi(t.Fx, t.Fy, e, qq);`。

- [ ] **Step 3: 编译检查**；**Step 4: 提交** `"1b-2b-2: thing affinity and capacity, ReleaseQi, things touch patches"`

---

### Task 3: 细格灵气与松弛，接进 `WorldField`

**Files:** Create `Shape.Qi.cs`；Modify `Shape.cs`（`Patch.Q`，`Touch` 铺灵气，`QiField` 引用）、`WorldField.cs`（`AttachShape` 设 `Shape.QiField = Field; Shape.Matter = Matter`，`StepElem` 记增减并调 `Shape.QiStep`）、`Tests/Sim/QiShapeTests.cs`

- [ ] **Step 1: 测试**

```csharp
        T.Case("灵气的形状：金属通道把灵脉的灵气引到 5 m 外；一圈土墙挡住外面变浓；五行各自守恒；100 个大格每月 < 60 ms", () =>
        {
            var f = F; var m = f.Matter; var s = f.Shape;
            int W = WorldField.GW, n = W * WorldField.GH;
            // 通道：取最旺的灵脉格，在它和东邻两格摆东西；A 组铺金属条，B 组（另一条灵脉）不铺，比较 5 m 外那格
            var veins = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 0 && !s.Owned[i] && !s.Owned[i + 1]).OrderByDescending(i => f.Terrain.Crack[i]).Take(2).ToList();
            int a = veins[0], b = veins[1];
            int ax = a % W * 10 + 9, ay = a / W * 10 + 5, bx = b % W * 10 + 9, by = b / W * 10 + 5;
            s.Touch(a); s.Touch(a + 1); s.Touch(b); s.Touch(b + 1);
            for (int k = 0; k <= 5; k++) { var r = m.Make(ax + k - 4, ay, (Comp.Metal, 20)); r.Block = 1; }
            var endA = m.Make(ax + 1 + 5, ay, (Comp.Metal, 0.01f)); var endB = m.Make(bx + 1 + 5, by, (Comp.Metal, 0.01f));   // 终点各放一小块金属当「探针」
            double q0 = QiE(f, 0);
            for (int k = 0; k < 12; k++) { f.Step(); f.Tick++; }
            float pa = s.QiPotential(ax + 6, ay, 0) / Math.Max(1e-9f, s.QiPotential(ax - 30, ay, 0) + 1e-9f);
            float pb = s.QiPotential(bx + 6, by, 0) / Math.Max(1e-9f, s.QiPotential(bx - 30, by, 0) + 1e-9f);
            T.True(pa > pb * 1.2f, $"有通道的终点相对浓度更高：{pa:F3} vs {pb:F3}");
            T.Near(q0, QiE(f, 0), q0 * 1e-5, "金行守恒");
            // 屏障：两块平地，一块围 5×5 土墙（内 3×3），一块不围；把两块周围的大格灵气都加一倍，看中心一个月涨多少
            var (wx, wy, wb) = Flat(); var (ux, uy, ub) = Flat();
            s.Touch(wb); s.Touch(ub);
            for (int i = -2; i <= 2; i++) { s.Place(wx + i, wy - 2, PartKind.Wall, Mat.Soil); s.Place(wx + i, wy + 2, PartKind.Wall, Mat.Soil); s.Place(wx - 2, wy + i, PartKind.Wall, Mat.Soil); s.Place(wx + 2, wy + i, PartKind.Wall, Mat.Soil); }
            float w0 = s.QiPotential(wx, wy, 4), u0 = s.QiPotential(ux, uy, 4);
            foreach (var c in new[] { wb, ub }) foreach (var d in new[] { 1, -1, W, -W }) { float add = f.Field[4][c + d]; f.Field[4][c + d] += add; f.Under[4][c + d] -= add; }   // 从地下挪上来，总量不变
            f.Step(); f.Tick++;
            float wr = s.QiPotential(wx, wy, 4) - w0, ur = s.QiPotential(ux, uy, 4) - u0;
            T.True(wr < ur * 0.5f, $"围墙里涨得慢：{wr:F4} vs {ur:F4}");
            for (int e = 0; e < 5; e++) { double t0 = QiE(f, e); f.Step(); f.Tick++; T.Near(t0, QiE(f, e), Math.Abs(t0) * 1e-5, $"第 {e} 行守恒"); }
            // 性能
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 30 && !s.Owned[i]).Take(100).ToList();
            foreach (int i in land) s.Touch(i);
            var sw = System.Diagnostics.Stopwatch.StartNew(); s.QiStepAll(); double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"      细格灵气：{s.Patches.Count} 个大格一次松弛 {ms:F1} ms");
            T.True(ms < 60, $"< 60 ms：{ms:F1}");
        });
```

- [ ] **Step 2: `Shape.cs`**：`Patch` 加 `public float[][] Q;`（5 × 100，细格空气灵气）。`Shape` 加 `public float[][] QiField; public Matter Matter;`。`Touch` 新建 patch 后：

```csharp
            if (QiField != null) { p.Q = new float[5][]; for (int e = 0; e < 5; e++) { p.Q[e] = new float[Patch.NN]; float v = QiField[e][big] / Patch.NN; for (int k = 0; k < Patch.NN; k++) p.Q[e][k] = v; } }
```

- [ ] **Step 3: 实现 `Shape.Qi.cs`**

```csharp
// 灵气的形状（阶段 1b-2b-2）之二：动过的大格里，天地灵气按 1 m 细格的空气存、按细格算。不变式：Field[e][大格] = 细格空气灵气之和。
//   粗步（WorldField.StepElem）照旧按大格算；这个月大格的增减拆两份：上下（灵脉冒出、沉降）均摊到全部细格；
//   水平（扩散、风）只摊到从大格边上能走到的细格（墙几乎不透）——围起来的屋子不会被粗步「瞬移」灌进去。
//   然后在细格上松弛 QiRelax 遍：细格空气互扩（墙格透过率 0.05）、边上细格与没动过的邻大格成对交换、东西与所在细格交换、相邻东西接触传导（∝ 较小的亲近）。
//   交换都按「势 = 量 / 容量」从高往低流，每次挪的量 = k·(p1−p2)·c1c2/(c1+c2)，两边同时记账，五行各自守恒。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        public const int QiRelax = 30;
        public const float AirCap = 1f, AirK = 0.2f, EdgeK = 0.2f, ThingAirK = 0.1f, ContactK = 0.2f, WallPerm = 0.05f;

        float Perm(Patch p, int k) => Solid(p.Parts[k]) ? WallPerm : 1f;

        public float QiPotential(int fx, int fy, int e)
        {
            var p = Get(BigOf(fx, fy));
            if (p == null || p.Q == null) return QiField[e][BigOf(fx, fy)] / (Patch.NN * AirCap);
            return p.Q[e][LocalOf(fx, fy)] / AirCap;
        }

        static float Move(float p1, float c1, float p2, float c2, float k) => c1 <= 0 || c2 <= 0 ? 0 : k * (p1 - p2) * c1 * c2 / (c1 + c2);

        // 从大格边上走得到的细格（透过率 ≥ 0.5 的连通块）
        bool[] EdgeReach(Patch p)
        {
            var r = new bool[Patch.NN]; var q = new Queue<int>();
            for (int k = 0; k < Patch.NN; k++) { int x = k % N, y = k / N; if ((x == 0 || y == 0 || x == N - 1 || y == N - 1) && Perm(p, k) >= 0.5f) { r[k] = true; q.Enqueue(k); } }
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % N, y = k / N;
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= N || ny >= N) continue;
                    int kn = ny * N + nx; if (r[kn] || Perm(p, kn) < 0.5f) continue;
                    r[kn] = true; q.Enqueue(kn);
                }
            }
            return r;
        }

        // 粗步的增减分摊：vert 均摊到所有细格；horiz 增加摊到边上走得到的细格，减少按量比例扣
        public void QiAfterCoarse(int e, float[] vert, float[] horiz)
        {
            foreach (var p in Patches.Values)
            {
                if (p.Q == null) continue;
                var q = p.Q[e]; int b = p.Big;
                Spread(q, vert[b], null); vert[b] = 0;
                Spread(q, horiz[b], EdgeReach(p)); horiz[b] = 0;
            }
        }
        static void Spread(float[] q, float d, bool[] only)
        {
            if (d == 0) return;
            if (d > 0)
            {
                int c = 0; for (int k = 0; k < q.Length; k++) if (only == null || only[k]) c++;
                if (c == 0) { only = null; c = q.Length; }
                for (int k = 0; k < q.Length; k++) if (only == null || only[k]) q[k] += d / c;
            }
            else
            {
                float s = 0; foreach (var v in q) s += v; if (s <= 0) return;
                float r = Math.Min(1, -d / s); for (int k = 0; k < q.Length; k++) q[k] -= q[k] * r;
            }
        }

        public void QiStepAll() { for (int e = 0; e < 5; e++) QiRelaxElem(e); }

        // 细格上松弛一个月
        public void QiRelaxElem(int e)
        {
            if (QiField == null) return;
            var f = QiField[e]; int W = WorldField.GW;
            // 东西按细格分组（只看地上的）
            var at = new Dictionary<long, List<Thing>>();
            if (Matter != null) foreach (var t in Matter.All) if (t.At == Where.Ground && Owned[BigOf(t.Fx, t.Fy)]) { long key = ((long)t.Fy << 32) | (uint)t.Fx; if (!at.TryGetValue(key, out var l)) at[key] = l = new List<Thing>(); l.Add(t); }
            for (int it = 0; it < QiRelax; it++)
                foreach (var p in Patches.Values)
                {
                    if (p.Q == null) continue;
                    var q = p.Q[e]; int bx = p.Big % W * N, by = p.Big / W * N;
                    for (int k = 0; k < Patch.NN; k++)
                    {
                        int fx = bx + k % N, fy = by + k / N;
                        // 往东、往北两个方向成对交换（每对只算一次）；边上的格还要和没动过的邻大格交换
                        foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
                        {
                            int nx = fx + dx, ny = fy + dy; if (!InFine(nx, ny)) continue;
                            var pn = Get(BigOf(nx, ny));
                            if (pn != null && pn.Q != null)
                            {
                                if (dx < 0 || dy < 0) continue;   // 细格对细格只算东、北，避免重复
                                int kn = LocalOf(nx, ny); float perm = Math.Min(Perm(p, k), Perm(pn, kn));
                                float mv = Move(q[k] / AirCap, AirCap, pn.Q[e][kn] / AirCap, AirCap, AirK * perm);
                                q[k] -= mv; pn.Q[e][kn] += mv;
                                if (pn != p) { f[p.Big] -= mv; f[pn.Big] += mv; }
                            }
                            else
                            {
                                int j = BigOf(nx, ny); if (Owned[j]) continue;
                                float cj = Patch.NN * AirCap;
                                float mv = Move(q[k] / AirCap, AirCap, f[j] / cj, cj, EdgeK * Perm(p, k));
                                q[k] -= mv; f[p.Big] -= mv; f[j] += mv;
                            }
                        }
                        // 东西 ↔ 所在细格空气；东西 ↔ 东、北相邻细格里的东西（接触传导）
                        if (at.TryGetValue(((long)fy << 32) | (uint)fx, out var here))
                            foreach (var t in here)
                            {
                                float ct = Matter.Capacity(t, e); if (ct <= 0) continue;
                                float mv = Move(t.Qi[e] / ct, ct, q[k] / AirCap, AirCap, ThingAirK);
                                t.Qi[e] -= mv; q[k] += mv; f[p.Big] += mv;
                                foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                                    if (at.TryGetValue(((long)(fy + dy) << 32) | (uint)(fx + dx), out var nb))
                                        foreach (var o in nb)
                                        {
                                            float co = Matter.Capacity(o, e); if (co <= 0) continue;
                                            float k2 = ContactK * Math.Min(Matter.Affinity(t, e), Matter.Affinity(o, e));
                                            float m2 = Move(t.Qi[e] / ct, ct, o.Qi[e] / co, co, k2);
                                            t.Qi[e] -= m2; o.Qi[e] += m2;
                                        }
                            }
                    }
                }
            // 消掉浮点误差：大格 = 细格之和，差额并入大格自己（总量不变的前提下记到第一格）
            foreach (var p in Patches.Values)
            {
                if (p.Q == null) continue;
                double s = 0; foreach (var v in p.Q[e]) s += v;
                p.Q[e][0] += (float)(f[p.Big] - s);
            }
        }
    }
}
```

- [ ] **Step 4: `WorldField.cs`**

`AttachShape()` 末尾加 `Shape.QiField = Field; Shape.Matter = Matter;`（注意 `Matter` 要在 `Shape` 之后创建，且 `Shape.Matter` 在 `Matter` 创建后赋值）。

`StepElem(e)` 里：
- 加两个缓冲 `_vert5[e]`、`_horiz5[e]`（`float[n]`，同 `_tmp5` 做法）。
- 第 1 步上下交换循环里：`if (Shape != null && Shape.Owned[i]) vert[i] += up - down;`
- 第 2 步扩散前对动过的大格记 `before[i] = f[i]`（只需对 `Shape.Patches` 的键遍历：先 `foreach (var b in Shape.Patches.Keys) hb[b] = f[b];`），第 3 步风之后 `foreach (var b in Shape.Patches.Keys) horiz[b] = f[b] - hb[b];`
- 末尾：`if (Shape != null && Shape.Patches.Count > 0) { Shape.QiAfterCoarse(e, vert, horiz); Shape.QiRelaxElem(e); }`

`StepElem` 是 `Par.For(0, 5, StepElem)` 并行的：五行各自只碰 `Q[e]`、`Field[e]`、`Thing.Qi[e]`，互不冲突；`Shape.Patches` 在这一步里只读。`EdgeReach` 每行重算一次（5×），可接受。

- [ ] **Step 5: 编译检查**；**Step 6: 提交** `"1b-2b-2: fine-grid qi, coarse split, relaxation, wiring"`

---

### Task 4: 统一测试、拷进项目、推送

- [ ] `bash Tests/Sim/run.sh 2>&1 | tail -15` → 全过（约 122）。失败按物理意图修；参数（`AirK`、`ContactK`、`StoreK`、`WallPerm` 等）可在合理范围内调；测试设定确实不现实才改设定，断言意思不变，汇报说明。
- [ ] `bash /tmp/xx_main_build/build.sh ed 2>&1 | tail -2` → 0 错误。
- [ ] 拷进项目：
```bash
P=~/Documents/projects/xianxia-world/XianxiaUnity
for f in $(git diff --name-only HEAD~4 -- Assets Tests); do cp $f $P/$f; done
```
- [ ] 推送：
```bash
bash /tmp/xx_world_sync.sh
cd /tmp/xx_world_repo && git add -A && git -c user.name=ymdfker -c user.email=ymdfker@users.noreply.github.com commit -m "阶段 1b-2b-2 痕迹与灵气的形状" && git push
```
