# 阶段 1b-2a「形」 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 1b-1 的 10 m 大格世界上加 1 m 细格：地下分层、挖与堆、塌落、构件与支撑、封闭空间、动过的大格按细格算水。全部是无头规则，加测试守着。

**Architecture:** 新增 `Strata`（地下分层，纯函数）和 `Shape`（细格，按大格稀疏存 `Patch`，分三个 partial 文件：挖堆塌、构件屋子、细格水）。`Water` 加一个 `Fine` 挂钩：被动过的大格不走「填洼 + 下游」，改由 `Shape` 在细格上松弛求水面并与邻格成对交换。`WorldField` 持有 `Shape`，每月先按需重算流向，再走水、再走细格的损耗与屋内气温。

**Tech Stack:** C# 9（Unity 6 / .NET Standard 2.1 可编译），无 Unity 依赖；无头测试 `Tests/Sim/run.sh`（自写断言 `T.Case/T.True/T.Near`）。

**Spec:** `docs/superpowers/specs/2026-12-07-stage1b2a-shape-design.md`

---

## 工作环境（必读）

- 开发仓库：`/tmp/xx_par/main`（git；提交用 `git -c user.name=x -c user.email=x@local commit`）。路径都相对它。
- 无头测试：`bash Tests/Sim/run.sh`（默认小世界 200 × 120；全部通过时末行 `全部通过（N）`）。
- 3D 离线编译检查：`bash /tmp/xx_main_build/build.sh ed`（末两行 `rt errors: 0`、`ed errors: 0`）。
- 坐标：大格 `(x, y)`，下标 `WorldField.Idx(x, y) = y * GW + x`；细格 `(fx, fy)`，`fx ∈ [0, GW·10)`，所属大格 `(fx/10, fy/10)`，格内下标 `(fy%10)·10 + fx%10`。y 小 = 南（海在南）。
- 单位：米、立方米。大格面积 100 m²，细格 1 m²。
- 不碰 Unity 层（`Assets/Scripts/Game`）；不做画面、玩家操作。

## 文件结构

| 文件 | 职责 |
|---|---|
| Create `Assets/Scripts/Rules/Strata.cs` | 料 `Mat`、地下分层 `MatAt`、按深度区间取料 `Take`、松散判定 |
| Create `Assets/Scripts/Rules/Shape.cs` | `Patch`（一个大格的 10×10 细格）、`Shape` 核心：建格、地面高度、挖、堆、塌落、同步大格地势 |
| Create `Assets/Scripts/Rules/Shape.Parts.cs` | 构件、支撑与倒塌、损耗、屋子（封闭空间）、屋内气温、视线遮挡 |
| Create `Assets/Scripts/Rules/Shape.Water.cs` | 细格水：降雨增减分摊、井（地下水渗出）、进水、松弛与边界交换 |
| Modify `Assets/Scripts/Rules/Water.cs` | `Fine` 挂钩：雨按遮蔽折减、动过的大格改走细格 |
| Modify `Assets/Scripts/Rules/WorldField.cs` | 持有 `Shape`；每月按需重算流向、调 `Shape.Step` |
| Create `Tests/Sim/ShapeTests.cs` | 本块全部测试 |

---

### Task 1: 地下分层 `Strata`

**Files:**
- Create: `Assets/Scripts/Rules/Strata.cs`
- Create: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

`Tests/Sim/ShapeTests.cs`：

```csharp
// 形（阶段 1b-2a）：地下分层、细格挖堆、塌落、构件支撑、封闭空间、细格水
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class ShapeTests
{
    static Land L(int seed = 11) { var t = new Land(seed); t.Build(); return t; }

    public static void Register()
    {
        T.Case("地下分层：同一处同一深度永远同一种料；从上到下土、碎石、岩；断层上能挖到矿；取料体积守恒", () =>
        {
            var t = L(); int n = WorldField.GW * WorldField.GH;
            int land = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Crack[i] < 0.05f);
            T.Eq(Mat.Soil, Strata.MatAt(t, land, 0.01f), "最上面是表土");
            T.Eq(Mat.Gravel, Strata.MatAt(t, land, t.Soil[land] + 0.01f), "表土下是风化层");
            var deep = Strata.MatAt(t, land, 40);
            T.True(deep == Mat.Stone || deep == Mat.Igneous, "深处是岩");
            T.Eq(Strata.MatAt(t, land, 3.3f), Strata.MatAt(t, land, 3.3f), "确定");
            for (float d = 0; d < 60; d += 0.5f) T.True(Strata.MatAt(t, land, d) != Mat.Ore, "离断层远的地方挖不到矿");
            int ore = Enumerable.Range(0, n).First(i => t.Height[i] > 0 && t.Rock[i] == RockKind.Ore);
            float top = t.Soil[ore] + Strata.GravelThick(t, ore);
            T.Eq(Mat.Ore, Strata.MatAt(t, ore, top + 0.1f), "矿岩露头格：风化层下就是矿");
            var got = new Dictionary<Mat, float>();
            Strata.Take(t, ore, 0, 30, 1f, got);
            T.Near(30, got.Values.Sum(), 1e-3, "取 30 m 深、1 m² 的柱子，共 30 m³");
            T.True(got[Mat.Soil] > 0 && got[Mat.Gravel] > 0 && got[Mat.Ore] > 0, "土、碎石、矿都有");
        });
    }
}
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `The type or namespace name 'Mat' could not be found`。

- [ ] **Step 3: 实现 `Strata.cs`**

```csharp
// 地下分层（阶段 1b-2a）：「种子 + 坐标 + 深度」的确定函数，现算不存。
//   从上往下：表土（Land.Soil）→ 风化层（碎石夹土，坡缓处厚）→ 岩（火成岩或普通岩，取 Land.Rock）；
//   断层附近夹一层含金属矿岩：Land.Rock 是矿的格子（露头）紧贴风化层下面，其余裂隙大的格子埋得深些。
//   Land.Rock 仍是「最上面的岩层」，1b-1 的亲近、灵脉不变。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    // 料：挖出来、堆上去、做构件用的东西（1b-2b 统一成「东西」）。茅草、木头要到 1b-3 才长得出来，先在这里占位
    public enum Mat : byte { Soil, Gravel, Stone, Igneous, Ore, Thatch, Wood }

    public static class Strata
    {
        public static float GravelThick(Land t, int i) => Math.Clamp(2.5f * (1 - t.Slope[i] / 0.8f), 0.3f, 2.5f);

        // 矿层：(顶深, 厚度)；没有就是 (0, 0)
        public static (float top, float thick) OreBand(Land t, int i)
        {
            float rockTop = t.Soil[i] + GravelThick(t, i), c = t.Crack[i];
            if (t.Rock[i] == RockKind.Ore) return (rockTop, 3 + 4 * c);
            if (c > 0.3f) return (rockTop + 2 + 10 * (1 - c), 1 + 4 * c);
            return (0, 0);
        }

        public static Mat MatAt(Land t, int i, float depth)
        {
            float s = t.Soil[i]; if (depth < s) return Mat.Soil;
            float g = s + GravelThick(t, i); if (depth < g) return Mat.Gravel;
            var (ot, oh) = OreBand(t, i);
            if (oh > 0 && depth >= ot && depth < ot + oh) return Mat.Ore;
            return t.Rock[i] == RockKind.Igneous ? Mat.Igneous : Mat.Stone;
        }

        // 取出深度 [d0, d1) 这一段、面积 area 的料，按种类累加进 into（m³）
        public static void Take(Land t, int i, float d0, float d1, float area, Dictionary<Mat, float> into)
        {
            if (d1 <= d0) return;
            var (ot, oh) = OreBand(t, i);
            float s = t.Soil[i], g = s + GravelThick(t, i);
            var cuts = new List<float> { d0, d1, s, g };
            if (oh > 0) { cuts.Add(ot); cuts.Add(ot + oh); }
            cuts.RemoveAll(c => c < d0 || c > d1);
            cuts.Sort();
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                float a = cuts[k], b = cuts[k + 1]; if (b - a <= 0) continue;
                var m = MatAt(t, i, (a + b) / 2);
                into[m] = (into.TryGetValue(m, out var v) ? v : 0) + (b - a) * area;
            }
        }

        // 松散：土、碎石，以及一切堆起来的料。松散的料坡陡了会塌
        public static bool LooseNatural(Mat m) => m == Mat.Soil || m == Mat.Gravel;
    }
}
```

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "地下分层\|全部\|失败"`
Expected: `  ok  地下分层：…`，末行 `全部通过（105）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Strata.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: strata (layers by depth)"
```

---

### Task 2: 细格核心：建格、地面高度、挖、堆、同步大格

**Files:**
- Create: `Assets/Scripts/Rules/Shape.cs`
- Modify: `Tests/Sim/ShapeTests.cs`（在 `Register()` 末尾追加）

- [ ] **Step 1: 写失败的测试**

在 `Register()` 里追加：

```csharp
        T.Case("细格：只在动过的大格存；挖到什么得到什么；料守恒；挖深堆高改大格地势并要求重算流向", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.1f);
            int bx = big % WorldField.GW, by = big / WorldField.GW, fx = bx * 10 + 4, fy = by * 10 + 4;
            T.True(s.Patches.Count == 0, "开局一个细格都不存");
            float h0 = t.Height[big], surf0 = s.SurfaceAt(fx, fy);
            var got = s.Dig(fx, fy, 1.5f);
            T.Eq(1, s.Patches.Count, "动了一个大格，只存它");
            T.Near(1.5, got.Values.Sum(), 1e-4, "挖 1.5 m 深、1 m²，得 1.5 m³");
            T.True(got.ContainsKey(Mat.Soil), "先挖到表土");
            T.Near(surf0 - 1.5, s.SurfaceAt(fx, fy), 1e-4, "地面低了 1.5 m");
            T.Near(h0 - 1.5 / 100, t.Height[big], 1e-4, "大格平均地势跟着变");
            T.True(s.RerouteDirty, "地势变了，要重算流向");
            // 堆回去：先挖出的料原样堆回，地面复原
            foreach (var kv in got) s.Pile(fx, fy, kv.Key, kv.Value);
            T.Near(surf0, s.SurfaceAt(fx, fy), 1e-4, "堆回去地面复原");
            var again = s.Dig(fx, fy, 1.5f);
            T.Near(1.5, again.Values.Sum(), 1e-4, "再挖：先取堆上去的");
            T.Near(got[Mat.Soil], again.TryGetValue(Mat.Soil, out var v) ? v : 0, 1e-4, "取回来的还是原来那些料");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `The type or namespace name 'Shape' could not be found`。

- [ ] **Step 3: 实现 `Shape.cs`**

```csharp
// 形（阶段 1b-2a）：1 m 细格。一个 10 m 大格第一次被动（挖、堆、放构件）才建出它的 10×10 细格（Patch），之后一直存着。
//   细格地面 = 天然地面 − 挖深 + 堆积厚度。天然地面由大格地势双线性插值得到（与 3D 取高同一做法）。
//   大格地势 = 被动时的地势 + 细格地面相对天然的平均变化；一变就标记要重算流向。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public enum PartKind : byte { None, Wall, Door, Roof, Pillar, Fence, Floor }

    public struct Part
    {
        public PartKind Kind; public Mat M; public float Vol, Wear; public bool Open;
    }

    public sealed class Patch
    {
        public const int N = 10, NN = 100;
        public readonly int Big;
        public float H0;                                            // 被动时的大格地势
        public readonly float[] Nat = new float[NN];                // 天然地面（米）
        public readonly float[] Dug = new float[NN];                // 天然分层被挖掉多深
        public readonly List<(Mat m, float t)>[] Pile = new List<(Mat, float)>[NN];   // 堆上去的料，末尾是最上层
        public readonly Part[] Parts = new Part[NN];
        public readonly float[] Depth = new float[NN];              // 水深（米）
        public readonly int[] Room = new int[NN];                   // 所在屋子编号，0 = 不在屋里
        public Patch(int big) { Big = big; for (int k = 0; k < NN; k++) Pile[k] = new List<(Mat, float)>(); }
        public float PileThick(int k) { float s = 0; foreach (var p in Pile[k]) s += p.t; return s; }
        public float Surface(int k) => Nat[k] - Dug[k] + PileThick(k);
    }

    public sealed partial class Shape
    {
        public const int N = Patch.N;
        public const float A = 1f;                    // 细格面积 m²
        public const float Repose = 0.70f;            // 松散料安息角 35° 的正切：相邻 1 m 的高差上限
        readonly Land _t; readonly Climate _c; readonly Water _w;
        public readonly Dictionary<int, Patch> Patches = new Dictionary<int, Patch>();
        public bool[] Owned;                          // 大格是否有细格（水用，按下标查得快）
        public bool RerouteDirty;

        public Shape(Land t, Climate c, Water w) { _t = t; _c = c; _w = w; Owned = new bool[WorldField.GW * WorldField.GH]; }

        public static int FW => WorldField.GW * N;
        public static int FH => WorldField.GH * N;
        public static bool InFine(int fx, int fy) => fx >= 0 && fy >= 0 && fx < FW && fy < FH;
        public static int BigOf(int fx, int fy) => (fy / N) * WorldField.GW + fx / N;
        public static int LocalOf(int fx, int fy) => (fy % N) * N + fx % N;
        public Patch Get(int big) => Patches.TryGetValue(big, out var p) ? p : null;

        // 天然地面：大格中心之间双线性插值
        public float NatSample(int fx, int fy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            float gx = (fx + 0.5f) / N - 0.5f, gy = (fy + 0.5f) / N - 0.5f;
            gx = Math.Clamp(gx, 0, W - 1.001f); gy = Math.Clamp(gy, 0, H - 1.001f);
            int x0 = (int)gx, y0 = (int)gy; float tx = gx - x0, ty = gy - y0;
            float a = _t.Height[y0 * W + x0], b = _t.Height[y0 * W + x0 + 1], c = _t.Height[(y0 + 1) * W + x0], d = _t.Height[(y0 + 1) * W + x0 + 1];
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }

        public Patch Touch(int big)
        {
            if (Patches.TryGetValue(big, out var p)) return p;
            p = new Patch(big) { H0 = _t.Height[big] };
            int bx = big % WorldField.GW, by = big / WorldField.GW;
            for (int k = 0; k < Patch.NN; k++) p.Nat[k] = NatSample(bx * N + k % N, by * N + k / N);
            // 原有的地表水均匀铺进细格
            if (_w != null && _w.Surf != null && _w.Surf[big] > 0) { float d = _w.Surf[big] / (Patch.NN * A); for (int k = 0; k < Patch.NN; k++) p.Depth[k] = d; }
            Patches[big] = p; Owned[big] = true;
            return p;
        }

        public float SurfaceAt(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy));
            return p != null ? p.Surface(LocalOf(fx, fy)) : NatSample(fx, fy);
        }
        public float NatAt(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy));
            return p != null ? p.Nat[LocalOf(fx, fy)] : NatSample(fx, fy);
        }

        void SyncBig(Patch p)
        {
            float s = 0; for (int k = 0; k < Patch.NN; k++) s += p.Surface(k) - p.Nat[k];
            float h = p.H0 + s / Patch.NN; int b = p.Big;
            if (Math.Abs(_t.Height[b] - h) > 1e-5f) { _t.SetHeight(b % WorldField.GW, b / WorldField.GW, h); RerouteDirty = true; }
        }

        static void Add(Dictionary<Mat, float> d, Mat m, float v) => d[m] = (d.TryGetValue(m, out var o) ? o : 0) + v;

        // 从顶上往下取 depth 深：先取堆上去的，再取天然分层。不塌、不同步（内部用）
        Dictionary<Mat, float> DigRaw(Patch p, int k, float depth, Dictionary<Mat, float> got)
        {
            float left = depth; var pile = p.Pile[k];
            while (left > 1e-6f && pile.Count > 0)
            {
                var (m, th) = pile[pile.Count - 1]; float d = Math.Min(th, left);
                Add(got, m, d * A); left -= d;
                if (th - d <= 1e-6f) pile.RemoveAt(pile.Count - 1); else pile[pile.Count - 1] = (m, th - d);
            }
            if (left > 1e-6f) { Strata.Take(_t, p.Big, p.Dug[k], p.Dug[k] + left, A, got); p.Dug[k] += left; }
            return got;
        }

        void PileRaw(Patch p, int k, Mat m, float vol)
        {
            float th = vol / A; if (th <= 0) return;
            var pile = p.Pile[k];
            if (pile.Count > 0 && pile[pile.Count - 1].m == m) pile[pile.Count - 1] = (m, pile[pile.Count - 1].t + th);
            else pile.Add((m, th));
        }

        // 挖：有构件的格要先拆。返回挖到的料（m³）
        public Dictionary<Mat, float> Dig(int fx, int fy, float depth)
        {
            var got = new Dictionary<Mat, float>();
            if (depth <= 0 || !InFine(fx, fy)) return got;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return got;
            DigRaw(p, k, depth, got);
            Settle(fx, fy);
            return got;
        }

        // 堆：把 vol m³ 的料放到顶上。有构件的格不能堆
        public bool Pile(int fx, int fy, Mat m, float vol)
        {
            if (vol <= 0 || !InFine(fx, fy)) return false;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return false;
            PileRaw(p, k, m, vol);
            Settle(fx, fy);
            return true;
        }

        // 塌落（Task 3 实现）；现在只同步大格
        void Settle(int fx, int fy) { SyncBig(Touch(BigOf(fx, fy))); }
    }
}
```

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "细格：\|全部\|失败"`
Expected: `  ok  细格：…`，`全部通过（106）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Shape.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: fine patches, dig, pile, big-cell height sync"
```

---

### Task 3: 塌落（安息角）

**Files:**
- Modify: `Assets/Scripts/Rules/Shape.cs`（替换 `Settle`，加 `LooseTop`）
- Modify: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

```csharp
        T.Case("塌落：土堆塌成安息角，料不增不减；凿进岩里的直壁不塌；天然坡不因被动而塌", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.05f && t.Crack[i] < 0.05f);
            int fx = big % WorldField.GW * 10 + 5, fy = big / WorldField.GW * 10 + 5;
            float baseSum() { float a = 0; for (int x = fx - 6; x <= fx + 6; x++) for (int y = fy - 6; y <= fy + 6; y++) a += s.SurfaceAt(x, y); return a; }
            float before = baseSum();
            s.Pile(fx, fy, Mat.Soil, 6);   // 一格上堆 6 m³（6 m 高的土柱）
            float maxStep = 0;
            for (int x = fx - 6; x <= fx + 6; x++)
                for (int y = fy - 6; y <= fy + 6; y++)
                    foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                        maxStep = Math.Max(maxStep, Math.Abs(s.SurfaceAt(x, y) - s.SurfaceAt(x + dx, y + dy)) - Math.Abs(s.NatAt(x, y) - s.NatAt(x + dx, y + dy)));
            T.True(maxStep <= Shape.Repose + 1e-3f, $"相邻高差不超过安息角：{maxStep:F3}");
            T.Near(before + 6, baseSum(), 1e-2, "料不增不减（地面总抬高 6 m³）");
            T.True(s.SurfaceAt(fx, fy) - s.NatAt(fx, fy) < 3, "土柱塌矮了");
            // 岩：先把土和碎石挖掉，再往岩里凿 3 m 的直坑，坑壁不塌
            int g = big; float loose = t.Soil[g] + Strata.GravelThick(t, g);
            int rx = fx + 3, ry = fy - 3;
            for (int x = rx - 3; x <= rx + 3; x++) for (int y = ry - 3; y <= ry + 3; y++) s.Dig(x, y, loose + 0.01f);
            float wall = s.SurfaceAt(rx + 1, ry);
            s.Dig(rx, ry, 3);
            T.Near(wall, s.SurfaceAt(rx + 1, ry), 1e-4, "岩壁不塌");
            T.True(s.SurfaceAt(rx + 1, ry) - s.SurfaceAt(rx, ry) > 2.9f, "坑是直壁");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "塌落"`
Expected: `FAIL  塌落：…相邻高差不超过安息角…`

- [ ] **Step 3: 实现塌落**

把 `Shape.cs` 里的 `void Settle(int fx, int fy) { SyncBig(Touch(BigOf(fx, fy))); }` 换成：

```csharp
        // 顶上能塌的松散料有多厚：堆上去的全算，再加上还没挖穿的天然土、碎石
        float LooseTop(Patch p, int k) => p.PileThick(k) + Math.Max(0, _t.Soil[p.Big] + Strata.GravelThick(_t, p.Big) - p.Dug[k]);

        // 塌落：相邻细格高差超过「安息角」与「天然坡」中较大的那个，高处顶上的松散料滑一部分到低处，直到稳住。
        //   天然坡本来就稳，不因被动而塌；有构件的格不塌、也不接塌下来的料。
        void Settle(int fx, int fy)
        {
            var q = new Queue<(int, int)>(); q.Enqueue((fx, fy));
            var changed = new HashSet<Patch> { Touch(BigOf(fx, fy)) };
            int guard = 0;
            while (q.Count > 0 && guard++ < 200000)
            {
                var (x, y) = q.Dequeue();
                var p = Get(BigOf(x, y)); if (p == null) continue;
                int k = LocalOf(x, y); if (p.Parts[k].Kind != PartKind.None) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!InFine(nx, ny)) continue;
                    float h = p.Surface(k), hn = SurfaceAt(nx, ny);
                    float limit = Math.Max(Repose, NatAt(x, y) - NatAt(nx, ny));
                    if (h - hn <= limit + 1e-4f) continue;
                    var pn = Touch(BigOf(nx, ny)); int kn = LocalOf(nx, ny);
                    if (pn.Parts[kn].Kind != PartKind.None) continue;
                    float mv = Math.Min(LooseTop(p, k), (h - hn - limit) / 2);
                    if (mv < 1e-4f) continue;
                    var took = DigRaw(p, k, mv, new Dictionary<Mat, float>());
                    foreach (var kv in took) PileRaw(pn, kn, kv.Key, kv.Value);
                    changed.Add(pn);
                    q.Enqueue((nx, ny)); q.Enqueue((x, y));
                }
            }
            foreach (var p in changed) SyncBig(p);
        }
```

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "塌落\|细格：\|全部\|失败"`
Expected: 两条 `ok`，`全部通过（107）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Shape.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: slumping at angle of repose"
```

---

### Task 4: 构件、支撑与倒塌、损耗

**Files:**
- Create: `Assets/Scripts/Rules/Shape.Parts.cs`
- Modify: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

```csharp
        T.Case("构件：顶要靠墙柱撑着，跨度看材料；拆柱，它撑的顶塌成一堆料；拆下收回八成；打得坏；会损耗", () =>
        {
            var t = L(); var s = new Shape(t, null, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.05f);
            int x0 = big % WorldField.GW * 10 + 1, y0 = big / WorldField.GW * 10 + 1;
            T.True(s.Place(x0, y0, PartKind.Pillar, Mat.Stone), "立一根石柱");
            // 木梁顶：从柱子往东一路铺 6 格，跨度 4，第 5、6 格撑不住
            for (int k = 1; k <= 6; k++) s.Place(x0 + k, y0, PartKind.Roof, Mat.Wood);
            for (int k = 1; k <= 4; k++) T.Eq(PartKind.Roof, s.PartAt(x0 + k, y0).Kind, $"第 {k} 格顶撑得住");
            T.Eq(PartKind.None, s.PartAt(x0 + 5, y0).Kind, "第 5 格塌了");
            T.True(s.SurfaceAt(x0 + 5, y0) > s.NatAt(x0 + 5, y0), "塌下来成了地上的一堆料");
            // 拆柱：它撑着的顶全塌
            float surf = s.SurfaceAt(x0, y0);
            var back = s.Remove(x0, y0);
            T.Near(0.8 * Shape.VolumeOf(PartKind.Pillar), back.Values.Sum(), 1e-4, "拆下收回八成");
            T.True(s.SurfaceAt(x0, y0) > surf, "剩下两成落在原地");
            for (int k = 1; k <= 4; k++) T.Eq(PartKind.None, s.PartAt(x0 + k, y0).Kind, "没了支撑，顶全塌");
            // 打坏
            s.Place(x0, y0 + 3, PartKind.Wall, Mat.Soil);
            T.True(!s.Damage(x0, y0 + 3, 1), "轻打不坏");
            T.True(s.Damage(x0, y0 + 3, 1000), "重打就坏");
            T.Eq(PartKind.None, s.PartAt(x0, y0 + 3).Kind, "坏了就没了");
            // 损耗：茅草顶几年就烂，石墙几百年
            s.Place(x0 + 2, y0 + 5, PartKind.Wall, Mat.Stone); s.Place(x0 + 3, y0 + 5, PartKind.Roof, Mat.Thatch);
            for (int m = 0; m < 12 * 10; m++) s.Step((m % 12) + 1);
            T.Eq(PartKind.Wall, s.PartAt(x0 + 2, y0 + 5).Kind, "石墙十年还在");
            T.Eq(PartKind.None, s.PartAt(x0 + 3, y0 + 5).Kind, "茅草顶十年烂了");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `'Shape' does not contain a definition for 'Place'`。

- [ ] **Step 3: 实现 `Shape.Parts.cs`**

```csharp
// 构件（阶段 1b-2a）：墙、门、顶、柱、篱笆、地板，一格一样。构件是料做的：会损耗、能拆（收回八成，两成落在原地）、能打坏（整个变成一堆料）。
//   支撑：墙、柱撑顶；顶从最近的支撑算起能伸多远看顶的材料，撑不住就塌成那格地上的一堆料。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        // ---------- 物理参数（起调） ----------
        public static float VolumeOf(PartKind k) => k switch
        {
            PartKind.Wall => 2.5f, PartKind.Pillar => 0.5f, PartKind.Door => 0.2f, PartKind.Roof => 0.3f, PartKind.Fence => 0.3f, PartKind.Floor => 0.1f, _ => 0,
        };
        public static int Span(Mat m) => m switch { Mat.Wood => 4, Mat.Thatch => 1, Mat.Stone => 1, Mat.Igneous => 1, _ => 0 };   // 顶能伸出几格；0 = 做不了顶
        public static float Strength(PartKind k, Mat m)
        {
            float s = m switch { Mat.Soil => 20, Mat.Gravel => 15, Mat.Stone => 80, Mat.Igneous => 90, Mat.Ore => 80, Mat.Wood => 50, _ => 5 };
            return s * (k == PartKind.Wall || k == PartKind.Pillar ? 1 : 0.5f);
        }
        public static float WearPerMonth(Mat m) => 1f / 12 / (m switch { Mat.Soil => 30, Mat.Gravel => 20, Mat.Wood => 60, Mat.Thatch => 8, _ => 300 });
        public const float Salvage = 0.8f;

        public static bool Solid(Part p) => p.Kind == PartKind.Wall || p.Kind == PartKind.Pillar || (p.Kind == PartKind.Door && !p.Open);

        public Part PartAt(int fx, int fy) { var p = Get(BigOf(fx, fy)); return p != null ? p.Parts[LocalOf(fx, fy)] : default; }
        bool SolidAt(int fx, int fy) => InFine(fx, fy) && Solid(PartAt(fx, fy));

        // 放构件：格里已有构件就放不了；顶要材料做得了顶。料由调用方备好（VolumeOf 立方米）
        public bool Place(int fx, int fy, PartKind kind, Mat m)
        {
            if (kind == PartKind.None || !InFine(fx, fy)) return false;
            if (kind == PartKind.Roof && Span(m) == 0) return false;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return false;
            p.Parts[k] = new Part { Kind = kind, M = m, Vol = VolumeOf(kind) };
            if (Solid(p.Parts[k])) PushWaterOut(p, k);
            AfterPartsChanged(fx, fy);
            return true;
        }

        // 拆：收回八成，两成落在原地
        public Dictionary<Mat, float> Remove(int fx, int fy)
        {
            var got = new Dictionary<Mat, float>();
            var p = Get(BigOf(fx, fy)); if (p == null) return got;
            int k = LocalOf(fx, fy); var part = p.Parts[k]; if (part.Kind == PartKind.None) return got;
            p.Parts[k] = default;
            Add(got, part.M, part.Vol * Salvage);
            PileRaw(p, k, part.M, part.Vol * (1 - Salvage));
            SyncBig(p);
            AfterPartsChanged(fx, fy);
            return got;
        }

        // 打：力大过坚固程度就坏，整个变成原地一堆料
        public bool Damage(int fx, int fy, float force)
        {
            var part = PartAt(fx, fy);
            if (part.Kind == PartKind.None || force < Strength(part.Kind, part.M)) return false;
            Break(fx, fy); AfterPartsChanged(fx, fy);
            return true;
        }

        public void SetDoor(int fx, int fy, bool open)
        {
            var p = Get(BigOf(fx, fy)); if (p == null) return;
            int k = LocalOf(fx, fy); if (p.Parts[k].Kind != PartKind.Door || p.Parts[k].Open == open) return;
            p.Parts[k].Open = open;
            if (!open) PushWaterOut(p, k);
            AfterPartsChanged(fx, fy);
        }

        void Break(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy)); int k = LocalOf(fx, fy); var part = p.Parts[k];
            p.Parts[k] = default;
            PileRaw(p, k, part.M, part.Vol);
            SyncBig(p);
        }

        void AfterPartsChanged(int fx, int fy) { CheckRoofs(fx, fy); RecomputeRooms(fx, fy); }

        // 支撑：以附近（±12 细格）的墙、柱为源，沿相连的顶做广度搜索；离支撑的步数超过本格材料跨度的顶塌下
        const int SupportReach = 12;
        void CheckRoofs(int fx, int fy)
        {
            var dist = new Dictionary<(int, int), int>(); var q = new Queue<(int, int)>();
            for (int x = fx - SupportReach; x <= fx + SupportReach; x++)
                for (int y = fy - SupportReach; y <= fy + SupportReach; y++)
                {
                    if (!InFine(x, y)) continue;
                    var k = PartAt(x, y).Kind;
                    if (k == PartKind.Wall || k == PartKind.Pillar) { dist[(x, y)] = 0; q.Enqueue((x, y)); }
                }
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue(); int d = dist[(x, y)];
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (!InFine(nx, ny) || dist.ContainsKey((nx, ny))) continue;
                    var part = PartAt(nx, ny);
                    if (part.Kind != PartKind.Roof || d + 1 > Span(part.M)) continue;
                    dist[(nx, ny)] = d + 1; q.Enqueue((nx, ny));
                }
            }
            for (int x = fx - SupportReach; x <= fx + SupportReach; x++)
                for (int y = fy - SupportReach; y <= fy + SupportReach; y++)
                    if (InFine(x, y) && PartAt(x, y).Kind == PartKind.Roof && !dist.ContainsKey((x, y))) Break(x, y);
        }

        // 每月：构件损耗（烂透了就塌），屋内气温向外面靠拢
        int _month = 1;
        public void Step(int month)
        {
            _month = month;
            var broke = new List<(int, int)>();
            foreach (var p in Patches.Values)
                for (int k = 0; k < Patch.NN; k++)
                {
                    if (p.Parts[k].Kind == PartKind.None) continue;
                    p.Parts[k].Wear += WearPerMonth(p.Parts[k].M);
                    if (p.Parts[k].Wear >= 1) broke.Add((p.Big % WorldField.GW * N + k % N, p.Big / WorldField.GW * N + k / N));
                }
            foreach (var (x, y) in broke) { Break(x, y); AfterPartsChanged(x, y); }
            StepRooms(month);
        }

        // 屋子（Task 5 实现）
        void RecomputeRooms(int fx, int fy) { }
        void StepRooms(int month) { }
        // 细格水（Task 6 实现）：变实心的格把水挪给旁边
        void PushWaterOut(Patch p, int k) { }
    }
}
```

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "构件：\|全部\|失败"`
Expected: `  ok  构件：…`，`全部通过（108）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Shape.Parts.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: parts, support and collapse, wear"
```

---

### Task 5: 屋子（封闭空间）、屋内气温、视线遮挡

**Files:**
- Modify: `Assets/Scripts/Rules/Shape.Parts.cs`（替换 `RecomputeRooms`、`StepRooms` 两个空方法，加屋子数据与查询）
- Modify: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

```csharp
        T.Case("封闭空间：墙围住、顶盖满才算屋子；开门就不算；屋里温差比外面小；墙挡视线", () =>
        {
            var t = L(); var c = new Climate(11, t); c.Build();
            var s = new Shape(t, c, null);
            int n = WorldField.GW * WorldField.GH;
            int big = Enumerable.Range(0, n).First(i => t.Height[i] > 50 && t.Slope[i] < 0.05f);
            int x0 = big % WorldField.GW * 10 + 2, y0 = big / WorldField.GW * 10 + 2;
            // 5×5 的土墙圈，南墙中间一扇门；里面 3×3 铺木顶
            for (int i = 0; i < 5; i++) { s.Place(x0 + i, y0, i == 2 ? PartKind.Door : PartKind.Wall, i == 2 ? Mat.Wood : Mat.Soil); s.Place(x0 + i, y0 + 4, PartKind.Wall, Mat.Soil); }
            for (int j = 1; j < 4; j++) { s.Place(x0, y0 + j, PartKind.Wall, Mat.Soil); s.Place(x0 + 4, y0 + j, PartKind.Wall, Mat.Soil); }
            T.Eq(0, s.RoomAt(x0 + 2, y0 + 2), "没顶不算屋子");
            for (int i = 1; i < 4; i++) for (int j = 1; j < 4; j++) s.Place(x0 + i, y0 + j, PartKind.Roof, Mat.Wood);
            int room = s.RoomAt(x0 + 2, y0 + 2);
            T.True(room > 0 && s.Sheltered(x0 + 1, y0 + 3), "围上、盖满就是屋子，挡风雨");
            T.Eq(0, s.RoomAt(x0 + 6, y0 + 2), "墙外不算");
            s.SetDoor(x0 + 2, y0, true);
            T.Eq(0, s.RoomAt(x0 + 2, y0 + 2), "开门就不封闭");
            s.SetDoor(x0 + 2, y0, false);
            room = s.RoomAt(x0 + 2, y0 + 2); T.True(room > 0, "关门又封闭");
            // 屋里温差：跑两年，记第二年的冷暖幅度
            float inMin = 99, inMax = -99, outMin = 99, outMax = -99;
            for (int m = 0; m < 24; m++)
            {
                int mo = (m % 12) + 1; s.Step(mo);
                if (m < 12) continue;
                float ti = s.RoomTemp(s.RoomAt(x0 + 2, y0 + 2)), to = c.Temp(big, mo);
                inMin = Math.Min(inMin, ti); inMax = Math.Max(inMax, ti); outMin = Math.Min(outMin, to); outMax = Math.Max(outMax, to);
            }
            T.True(inMax - inMin < 0.8f * (outMax - outMin), $"屋里温差 {inMax - inMin:F1} 小于外面 {outMax - outMin:F1}");
            T.True(s.LineBlocked(x0 - 2, y0 + 2, x0 + 2, y0 + 2), "墙挡视线");
            T.True(!s.LineBlocked(x0 - 2, y0 + 6, x0 + 6, y0 + 6), "空地不挡");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `'Shape' does not contain a definition for 'RoomAt'`。

- [ ] **Step 3: 实现**

在 `Shape.Parts.cs` 中，删掉这两行：

```csharp
        void RecomputeRooms(int fx, int fy) { }
        void StepRooms(int month) { }
```

换成：

```csharp
        // ---------- 屋子（封闭空间） ----------
        //   以实心格（墙、柱、关着的门）为边界填色：填不到没动过的大格、地图外、也没超过 MaxRoom 格，而且每格都有顶的一片，就是一间屋子
        public sealed class Room { public int Id; public List<(int x, int y)> Cells = new List<(int, int)>(); public float Temp, K; }
        public readonly Dictionary<int, Room> Rooms = new Dictionary<int, Room>();
        int _nextRoom = 1;
        public const int MaxRoom = 400;
        public static float TempK(Mat m) => m switch { Mat.Soil => 0.4f, Mat.Gravel => 0.45f, Mat.Wood => 0.5f, Mat.Thatch => 0.6f, _ => 0.25f };   // 屋内每月向外面气温靠拢差值的比例

        public int RoomAt(int fx, int fy) { var p = Get(BigOf(fx, fy)); return p != null ? p.Room[LocalOf(fx, fy)] : 0; }
        public bool Sheltered(int fx, int fy) => RoomAt(fx, fy) > 0;
        public float RoomTemp(int id) => Rooms.TryGetValue(id, out var r) ? r.Temp : float.NaN;

        void RecomputeRooms(int fx, int fy)
        {
            const int R = 22;   // 改动点周围这一片
            // 先拆掉这一片里已有的屋子（整间拆，免得半间）
            var seeds = new List<(int, int)>();
            for (int x = fx - R; x <= fx + R; x++)
                for (int y = fy - R; y <= fy + R; y++)
                {
                    if (!InFine(x, y)) continue;
                    var p = Get(BigOf(x, y)); if (p == null) continue;
                    int id = p.Room[LocalOf(x, y)];
                    if (id > 0 && Rooms.TryGetValue(id, out var old))
                    {
                        foreach (var (cx, cy) in old.Cells) { var pc = Get(BigOf(cx, cy)); pc.Room[LocalOf(cx, cy)] = 0; seeds.Add((cx, cy)); }
                        Rooms.Remove(id);
                    }
                    seeds.Add((x, y));
                }
            var seen = new HashSet<(int, int)>();
            foreach (var (sx, sy) in seeds)
            {
                if (seen.Contains((sx, sy)) || !InFine(sx, sy) || Get(BigOf(sx, sy)) == null || SolidAt(sx, sy)) continue;
                var cells = new List<(int, int)>(); var q = new Queue<(int, int)>(); bool open = false;
                q.Enqueue((sx, sy)); seen.Add((sx, sy));
                while (q.Count > 0)
                {
                    var (x, y) = q.Dequeue(); cells.Add((x, y));
                    if (PartAt(x, y).Kind != PartKind.Roof) open = true;
                    if (cells.Count > MaxRoom) { open = true; break; }
                    foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    {
                        if (!InFine(nx, ny) || Get(BigOf(nx, ny)) == null) { open = true; continue; }
                        if (SolidAt(nx, ny) || seen.Contains((nx, ny))) continue;
                        seen.Add((nx, ny)); q.Enqueue((nx, ny));
                    }
                }
                if (open) continue;
                var room = new Room { Id = _nextRoom++, Cells = cells };
                // 墙的保温：围着这间屋的实心格材料的平均靠拢比例
                float ks = 0; int kn = 0;
                foreach (var (x, y) in cells)
                    foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                        if (SolidAt(nx, ny)) { ks += TempK(PartAt(nx, ny).M); kn++; }
                room.K = kn > 0 ? ks / kn : 1;
                var (c0x, c0y) = cells[0];
                room.Temp = _c != null ? _c.Temp(BigOf(c0x, c0y), _month) : 0;
                foreach (var (x, y) in cells) Get(BigOf(x, y)).Room[LocalOf(x, y)] = room.Id;
                Rooms[room.Id] = room;
            }
        }

        void StepRooms(int month)
        {
            if (_c == null) return;
            foreach (var r in Rooms.Values)
            {
                var (x, y) = r.Cells[0];
                r.Temp += r.K * (_c.Temp(BigOf(x, y), month) - r.Temp);
            }
        }

        // 两点之间有没有被实心格挡住（不算两端），给阶段 2 的视线、声音用
        public bool LineBlocked(int ax, int ay, int bx, int by)
        {
            int dx = Math.Abs(bx - ax), dy = -Math.Abs(by - ay), sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1, err = dx + dy, x = ax, y = ay;
            while (true)
            {
                if ((x != ax || y != ay) && (x != bx || y != by) && SolidAt(x, y)) return true;
                if (x == bx && y == by) return false;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
        }
```

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "封闭空间\|构件：\|全部\|失败"`
Expected: 两条 `ok`，`全部通过（109）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Shape.Parts.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: enclosed rooms, indoor temperature, line of sight"
```

---

### Task 6: 细格水，并接进 `Water`

**Files:**
- Create: `Assets/Scripts/Rules/Shape.Water.cs`
- Modify: `Assets/Scripts/Rules/Shape.Parts.cs`（删掉空的 `PushWaterOut`）
- Modify: `Assets/Scripts/Rules/Water.cs`
- Modify: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

```csharp
        T.Case("细格水：总量守恒；渠把河水引过来；堤挡水；下雨地窖进水；挖到水位出水", () =>
        {
            var t = L(); var c = new Climate(11, t); c.Build(); var w = new Water(t, c); w.Build();
            for (int m = 0; m < 120; m++) w.Step((m % 12) + 1, m / 12);
            var s = new Shape(t, c, w); w.Fine = s;
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            void Month(int m) { if (s.RerouteDirty) { w.Reroute(); s.RerouteDirty = false; } w.Step((m % 12) + 1, m / 12); s.Step((m % 12) + 1); }
            double total0 = w.TotalVolume();

            // 渠：河边一个比河面高的干格，挖一条从河那边进来的深沟，沟里会有水
            int river = Enumerable.Range(0, n).Where(i => t.Height[i] > 30).OrderByDescending(i => w.Flow[i]).First();
            int rx = river % W, ry = river / W; float level = t.Height[river] + w.Surf[river] / 100;
            var side = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d => { int j = (ry + d.Item2) * W + rx + d.Item1; return t.Height[j] > level + 0.5f && w.Down[river] != j; });
            int dry = (ry + side.Item2) * W + rx + side.Item1;
            float dig = t.Height[dry] - level + 1.5f;
            for (int k = 0; k < 10; k++)
            {
                // 沟沿着朝河的方向、横穿这个大格（10 格长、1 格宽），挖到河面以下
                int fx = (rx + side.Item1) * 10 + (side.Item1 != 0 ? (side.Item1 > 0 ? k : 9 - k) : 5);
                int fy = (ry + side.Item2) * 10 + (side.Item2 != 0 ? (side.Item2 > 0 ? k : 9 - k) : 5);
                for (float d = 0; d < dig; d += 1) s.Dig(fx, fy, Math.Min(1, dig - d));
            }
            for (int m = 0; m < 6; m++) Month(m);
            T.True(s.Get(dry).Depth.Sum() > 0.5f, $"沟里有水：{s.Get(dry).Depth.Sum():F2} m³");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");

            // 堤：干平地上，西半边灌 1 m 水，中间一道 2 m 高的土堤，东半边不进水
            int flat = Enumerable.Range(0, n).First(i => t.Height[i] > 80 && t.Slope[i] < 0.03f && !s.Owned[i] && w.Surf[i] < 1 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
            int bx = flat % W * 10, by = flat / W * 10;
            for (int y = 0; y < 10; y++) s.Pile(bx + 5, by + y, Mat.Soil, 2);
            var pf = s.Get(flat);
            for (int y = 0; y < 10; y++) for (int x = 0; x < 4; x++) s.AddWater(bx + x, by + y, 1);   // 水从海里挪来，总量不变
            double total1 = w.TotalVolume();
            w.Step(6, 20);
            float east = 0; for (int y = 0; y < 10; y++) for (int x = 6; x < 10; x++) east += pf.Depth[y * 10 + x];
            T.True(east < 0.05f, $"堤东边没进水：{east:F3}");
            T.Near(total1, w.TotalVolume(), total1 * 1e-6, "守恒");

            // 地窖：平地挖 2×2、2 m 深的坑，下一年雨，坑里有水
            int cel = Enumerable.Range(0, n).First(i => t.Height[i] > 80 && t.Slope[i] < 0.03f && !s.Owned[i] && c.AnnualRain[i] > 600 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
            int cx = cel % W * 10 + 4, cy = cel / W * 10 + 4;
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) s.Dig(cx + x, cy + y, 2);
            for (int m = 0; m < 12; m++) Month(m);
            T.True(s.Get(cel).Depth[4 * 10 + 4] > 0.01f, "地窖进水");

            // 井：挖到地下水位以下，坑底渗出水，地下水变少
            int well = Enumerable.Range(0, n).First(i => t.Height[i] > 30 && !s.Owned[i] && w.Ground[i] > 0.6f * w.GroundCap(i) && t.Soil[i] > 1 && Enumerable.Range(-1, 3).All(d => !s.Owned[i + d] && !s.Owned[i + d * W]));
            int wx = well % W * 10 + 5, wy = well / W * 10 + 5;
            float g0 = w.Ground[well];
            s.Dig(wx, wy, t.Soil[well] + 1);
            Month(0);
            T.True(s.Get(well).Depth[5 * 10 + 5] > 0.1f, "井里出水");
            T.True(w.Ground[well] < g0, "地下水变少");
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "全程守恒");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `'Water' does not contain a definition for 'Fine'`。

- [ ] **Step 3a: 改 `Water.cs`**

在字段区（`double[] _rowSea;` 下一行）加：

```csharp
        public Shape Fine;                          // 1b-2a：动过的大格，水交给细格算
        float[] _fineDelta;                         // 第 1 步里动过的大格地表水的增减，交给细格分摊
```

把 `Step` 第 1 步里的这行：

```csharp
                    float rain = _c.Rain(i, month, an) / 1000f * Area;
```

换成：

```csharp
                    float rain = _c.Rain(i, month, an) / 1000f * Area;
                    if (Fine != null && Fine.Owned[i]) rain *= Fine.RainFactor(i);   // 屋顶、墙挡掉的雨
```

把这行：

```csharp
                    Surf[i] = s; Ground[i] = g;
```

换成：

```csharp
                    if (Fine != null && Fine.Owned[i]) _fineDelta[i] = s - Surf[i];
                    Surf[i] = s; Ground[i] = g;
```

在 `Array.Clear(Flow, 0, n);` 后加：

```csharp
            if (Fine != null && (_fineDelta == null || _fineDelta.Length != n)) _fineDelta = new float[n];
```

把 `for (int y = 0; y < H; y++) Sea += _rowSea[y];` 换成：

```csharp
            for (int y = 0; y < H; y++) Sea += _rowSea[y];
            if (Fine != null) Fine.AfterVertical(_fineDelta);   // 雨、渗、蒸发的增减分摊到细格；井出水
```

把第 2 步整个 `foreach (int i in Order) { … }` 换成：

```csharp
            foreach (int i in Order)
            {
                if (Fine != null && Fine.Owned[i]) { Sea += Fine.Route(i, Flow); continue; }   // 动过的大格：细格上求水面、与四邻成对交换
                float keep = Math.Max(0, (Fill[i] - _t.Height[i]) * Area);
                float pass = Surf[i] - keep;
                if (pass <= 0) continue;
                int d = Down[i];
                if (d >= 0 && Fine != null && Fine.Owned[d])
                {   // 流进动过的大格：从朝着来处的那条边进去；边上全是墙就进不去，留在原地
                    float took = Fine.Inflow(d, i, pass);
                    Surf[i] -= took; Flow[i] += took;
                    continue;
                }
                double before = Surf[i];
                Surf[i] = keep; Flow[i] += pass;
                if (d < 0 || _t.Height[d] < 0) Sea += before - keep;
                else { double bd = Surf[d]; Surf[d] += pass; Sea += before - keep - (Surf[d] - bd); }
            }
```

- [ ] **Step 3b: 删掉 `Shape.Parts.cs` 末尾的空方法**

删掉这两行：

```csharp
        // 细格水（Task 6 实现）：变实心的格把水挪给旁边
        void PushWaterOut(Patch p, int k) { }
```

- [ ] **Step 3c: 实现 `Shape.Water.cs`**

```csharp
// 细格水（阶段 1b-2a，用户选 A）：动过的大格里，水按 1 m 细格算。
//   不变式：Water.Surf[大格] = 该大格所有细格水量之和（m³）。所有搬水都经 Move/Put，两边同时记账，总量守恒。
//   每月：Water 第 1 步算好雨、渗、蒸发后，增减按细格分摊（雨只落在不挡雨的格）；地下水位以上的坑底冒水（井）；
//   第 2 步轮到这个大格时，细格之间按水面高低松弛若干遍，边上与没动过的邻格按「邻格水面 = 地势 + 水深」成对交换；墙和关着的门不过水。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        public const int Relax = 30;                 // 每月松弛遍数
        const float BigArea = WorldField.CellMeters * WorldField.CellMeters;

        float Level(Patch p, int k) => p.Surface(k) + p.Depth[k];

        // 这一大格里能接雨的面积比例（不实心、不在屋里）
        public float RainFactor(int big)
        {
            var p = Get(big); if (p == null) return 1;
            int open = 0;
            for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k]) && p.Room[k] == 0) open++;
            return open / (float)Patch.NN;
        }

        // 测试用：从海里挪 depth 米水到这个细格（总量不变）
        public void AddWater(int fx, int fy, float depth)
        {
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            float v = depth * A; p.Depth[k] += depth; _w.Surf[p.Big] += v; _w.Sea -= v;
        }

        // 第 1 步之后：增加的（雨、泉）均摊到接得到雨的格（没有就摊到所有不实心的格），减少的（渗、蒸发）按水深比例扣
        public void AfterVertical(float[] delta)
        {
            foreach (var p in Patches.Values)
            {
                int b = p.Big; if (_t.Height[b] < 0) continue;
                float d = delta[b]; delta[b] = 0;
                if (d > 0)
                {
                    var take = new List<int>();
                    for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k]) && p.Room[k] == 0) take.Add(k);
                    if (take.Count == 0) for (int k = 0; k < Patch.NN; k++) if (!Solid(p.Parts[k])) take.Add(k);
                    if (take.Count == 0) continue;
                    float per = d / take.Count / A; foreach (int k in take) p.Depth[k] += per;
                }
                else if (d < 0)
                {
                    float sum = 0; for (int k = 0; k < Patch.NN; k++) sum += p.Depth[k];
                    if (sum <= 0) continue;
                    float r = Math.Min(1, -d / (sum * A));
                    for (int k = 0; k < Patch.NN; k++) p.Depth[k] -= p.Depth[k] * r;
                }
                Resync(p);
                Seep(p);
            }
        }

        // 井：地下水位 = 天然地面 − 表土厚 + 地下水饱和厚度；坑底低于水位就从地下水冒出来，补到水位为止
        void Seep(Patch p)
        {
            int b = p.Big; float cap = _w.GroundCap(b); if (cap <= 0) return;
            float sat = _w.Ground[b] / (Water.Porosity * BigArea);
            for (int k = 0; k < Patch.NN; k++)
            {
                if (Solid(p.Parts[k])) continue;
                float table = p.Nat[k] - _t.Soil[b] + sat, lv = Level(p, k);
                if (lv >= table) continue;
                float v = Math.Min((table - lv) * A, _w.Ground[b] * 0.5f);
                if (v <= 0) continue;
                _w.Ground[b] -= v; p.Depth[k] += v / A; _w.Surf[b] += v;
            }
        }

        // 从大格 from 流进来的水，放到朝着 from 的那条边上不实心的格；返回实际进来的量
        public float Inflow(int big, int from, float vol)
        {
            var p = Get(big); int W = WorldField.GW;
            int dx = Math.Sign(from % W - big % W), dy = Math.Sign(from / W - big / W);
            var edge = new List<int>();
            for (int k = 0; k < Patch.NN; k++)
            {
                int lx = k % N, ly = k / N;
                bool on = (dx > 0 && lx == N - 1) || (dx < 0 && lx == 0) || (dy > 0 && ly == N - 1) || (dy < 0 && ly == 0);
                if (on && !Solid(p.Parts[k])) edge.Add(k);
            }
            if (edge.Count == 0) return 0;
            float per = vol / edge.Count / A; foreach (int k in edge) p.Depth[k] += per;
            _w.Surf[big] += vol;
            return vol;
        }

        // 第 2 步轮到动过的大格：细格间松弛 + 与四邻交换；返回流进海的量
        public float Route(int big, float[] flow)
        {
            var p = Get(big); if (_t.Height[big] < 0) return 0;
            int W = WorldField.GW, bx = big % W * N, by = big / W * N;
            double toSea = 0;
            for (int it = 0; it < Relax; it++)
                for (int k = 0; k < Patch.NN; k++)
                {
                    if (p.Depth[k] <= 1e-6f || Solid(p.Parts[k])) continue;
                    int fx = bx + k % N, fy = by + k / N;
                    for (int d = 0; d < 4; d++)
                    {
                        if (p.Depth[k] <= 1e-6f) break;
                        int nx = fx + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = fy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (!InFine(nx, ny)) continue;
                        float lv = Level(p, k);
                        var pn = Get(BigOf(nx, ny));
                        if (pn != null)
                        {   // 细格对细格（同一大格或另一个动过的大格）
                            int kn = LocalOf(nx, ny); if (Solid(pn.Parts[kn])) continue;
                            float ln = Level(pn, kn); if (lv <= ln + 1e-4f) continue;
                            Move(p, k, pn, kn, Math.Min(p.Depth[k], (lv - ln) / 2) * A);
                            if (pn != p) flow[big] += 0;   // 同属细格区，不记河流量
                            continue;
                        }
                        // 细格对没动过的大格：邻格水面 = 地势 + 水深（海 = 0）
                        int j = BigOf(nx, ny);
                        bool sea = _t.Height[j] < 0;
                        float lj = sea ? 0 : _t.Height[j] + _w.Surf[j] / BigArea;
                        if (lv > lj + 1e-4f)
                        {
                            float v = Math.Min(p.Depth[k], (lv - lj) / 2) * A;
                            p.Depth[k] -= v / A; _w.Surf[big] -= v; flow[big] += v;
                            if (sea) toSea += v; else _w.Surf[j] += v;
                        }
                        else if (!sea && lj > lv + 1e-4f && _w.Surf[j] > 0)
                        {
                            float v = Math.Min(_w.Surf[j] / N, (lj - lv) / 2 * A);
                            _w.Surf[j] -= v; p.Depth[k] += v / A; _w.Surf[big] += v;
                        }
                    }
                }
            Resync(p);
            return (float)toSea;
        }

        void Move(Patch a, int ka, Patch b, int kb, float v)
        {
            if (v <= 0) return;
            a.Depth[ka] -= v / A; b.Depth[kb] += v / A;
            if (a != b) { _w.Surf[a.Big] -= v; _w.Surf[b.Big] += v; }
        }

        // 大格地表水 = 细格水量之和（消掉浮点误差，差额记到海上，总量不变）
        void Resync(Patch p)
        {
            double s = 0; for (int k = 0; k < Patch.NN; k++) { if (p.Depth[k] < 0) p.Depth[k] = 0; s += p.Depth[k] * A; }
            _w.Sea += _w.Surf[p.Big] - s; _w.Surf[p.Big] = (float)s;
        }

        // 变实心的格（放墙、关门）：这格的水挪给旁边最低的不实心细格
        void PushWaterOut(Patch p, int k)
        {
            if (p.Depth[k] <= 0) return;
            int fx = p.Big % WorldField.GW * N + k % N, fy = p.Big / WorldField.GW * N + k / N;
            Patch best = null; int bk = -1; float bl = float.MaxValue;
            foreach (var (nx, ny) in new[] { (fx + 1, fy), (fx - 1, fy), (fx, fy + 1), (fx, fy - 1) })
            {
                if (!InFine(nx, ny)) continue;
                var pn = Get(BigOf(nx, ny)); if (pn == null) continue;
                int kn = LocalOf(nx, ny); if (Solid(pn.Parts[kn])) continue;
                float l = Level(pn, kn); if (l < bl) { bl = l; best = pn; bk = kn; }
            }
            if (best != null) Move(p, k, best, bk, p.Depth[k] * A);
        }
    }
}
```

注意：`Shape` 构造时传进来的 `_w` 可能是 `null`（只测形状的用例），细格水的方法只在 `Water.Fine` 挂上后才会被调用；`Touch` 里已对 `_w == null` 做了判断。`PushWaterOut` 在 `_w == null` 时也不会动大格账（`Move` 里 `a == b` 或调用方没有水）。为保险，把 `Move` 改成：

```csharp
        void Move(Patch a, int ka, Patch b, int kb, float v)
        {
            if (v <= 0) return;
            a.Depth[ka] -= v / A; b.Depth[kb] += v / A;
            if (a != b && _w != null) { _w.Surf[a.Big] -= v; _w.Surf[b.Big] += v; }
        }
```

（直接写这一版即可，不必先写上面那版。）

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "细格水\|水：\|全部\|失败"`
Expected: `  ok  细格水：…`、`  ok  水：陆地…`，`全部通过（110）`。

如果「沟里有水」失败：打印 `level`、`t.Height[dry]`、沟底高度（`s.SurfaceAt`）与 `w.Surf[river]`，确认沟底低于河面、河格 `Surf` 大于 0；确认 `Route` 里对没动过邻格的「拉水」分支被执行。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/Shape.Water.cs Assets/Scripts/Rules/Shape.Parts.cs Assets/Scripts/Rules/Water.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: fine-grid water coupled to Water"
```

---

### Task 7: 接进 `WorldField`，基准测试

**Files:**
- Modify: `Assets/Scripts/Rules/WorldField.cs`
- Modify: `Tests/Sim/ShapeTests.cs`

- [ ] **Step 1: 写失败的测试**

```csharp
        T.Case("接入世界：WorldField 带着细格走；改地势后下个月自动重算流向；100 个动过的大格每月多花的时间有上限", () =>
        {
            var f = new WorldField { Seed = 4 }; f.Init();
            T.True(f.Shape != null && f.Water.Fine == f.Shape, "世界带着细格");
            int W = WorldField.GW, n = W * WorldField.GH;
            var land = Enumerable.Range(0, n).Where(i => f.Terrain.Height[i] > 30).Take(100).ToList();
            double total0 = f.Water.TotalVolume();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int m = 0; m < 12; m++) { f.Step(); f.Tick++; }
            double baseMs = sw.Elapsed.TotalMilliseconds / 12;
            foreach (int i in land) f.Shape.Dig(i % W * 10 + 3, i / W * 10 + 3, 1.2f);
            T.True(f.Shape.RerouteDirty, "挖了要重算");
            sw.Restart();
            for (int m = 0; m < 12; m++) { f.Step(); f.Tick++; }
            double withMs = sw.Elapsed.TotalMilliseconds / 12;
            T.True(!f.Shape.RerouteDirty, "下个月已重算");
            T.Near(total0, f.Water.TotalVolume(), total0 * 1e-5, "水守恒");
            Console.WriteLine($"      细格开销：每月 {withMs - baseMs:F1} ms（100 个动过的大格；基线 {baseMs:F1} ms）");
            T.True(withMs - baseMs < 60, $"100 个动过的大格每月多花 < 60 ms：{withMs - baseMs:F1}");
        });
```

- [ ] **Step 2: 运行，确认失败**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -3`
Expected: 编译错误 `'WorldField' does not contain a definition for 'Shape'`。

- [ ] **Step 3: 实现**

在 `WorldField.cs` 字段区（`public Water Water;` 下一行）加：

```csharp
        public Shape Shape;                        // 1b-2a 细格：开天之后的改动，不进开天存档
```

在 `Init` 里，读档成功分支的 `LoadedFromCache = true;` 前加 `AttachShape();`；在方法末尾 `PlaceTowns();` 后加 `AttachShape();`。再加方法：

```csharp
        void AttachShape() { Shape = new Shape(Terrain, Climate, Water); Water.Fine = Shape; }
```

`Step()` 改成在 `Water.Step(m, Year);` 之前加：

```csharp
            if (Shape != null && Shape.RerouteDirty) { Water.Reroute(); Shape.RerouteDirty = false; }   // 有人改了地势：重算流向
```

并在 `Water.Step(m, Year);` 之后加：

```csharp
            Shape?.Step(m);
```

注意：`SpinUp()` 在 `AttachShape()` 之前跑，空跑时 `Water.Fine` 为 `null`，与 1b-1 完全一样；开天存档（`WorldCache`）只按字段类型反射 `float[]/int[]/double/double[]/float[][]/RockKind[]`，`Shape` 与 `Water.Fine` 不会被存，`Water._fineDelta` 在存档时为 `null`（写 −1）。

- [ ] **Step 4: 运行，确认通过**

Run: `bash Tests/Sim/run.sh 2>&1 | grep "接入世界\|细格开销\|开天存档\|全部\|失败"`
Expected: `ok  接入世界…`，一行「细格开销：每月 … ms」，两条开天存档用例仍 `ok`，`全部通过（111）`。

- [ ] **Step 5: 提交**

```bash
git add Assets/Scripts/Rules/WorldField.cs Tests/Sim/ShapeTests.cs
git -c user.name=x -c user.email=x@local commit -m "1b-2a: wire Shape into WorldField, perf bound"
```

---

### Task 8: 全量验证、拷进项目、推到 GitHub

**Files:** 无新改动（只验证、同步）

- [ ] **Step 1: 全部测试**

Run: `bash Tests/Sim/run.sh 2>&1 | tail -1`
Expected: `全部通过（111）`

- [ ] **Step 2: 大世界基准（确认没动过任何格子时不变慢）**

Run: `bash Tests/Sim/run.sh bench big 1 1 2>&1 | grep "Field.Step"`
Expected: `Field.Step` 每月耗时与之前（约 130–150 ms/月）同一量级。

- [ ] **Step 3: 3D 离线编译**

Run: `bash /tmp/xx_main_build/build.sh ed 2>&1 | tail -2`
Expected: `rt errors: 0`、`ed errors: 0`

- [ ] **Step 4: 拷进项目**

```bash
P=~/Documents/projects/xianxia-world/XianxiaUnity
for f in Assets/Scripts/Rules/Strata.cs Assets/Scripts/Rules/Shape.cs Assets/Scripts/Rules/Shape.Parts.cs Assets/Scripts/Rules/Shape.Water.cs Assets/Scripts/Rules/Water.cs Assets/Scripts/Rules/WorldField.cs Tests/Sim/ShapeTests.cs; do cp $f $P/$f; done
```

- [ ] **Step 5: 同步到 GitHub 仓库并推送**

```bash
bash /tmp/xx_world_sync.sh
cd /tmp/xx_world_repo && git add -A && git -c user.name=ymdfker -c user.email=ymdfker@users.noreply.github.com commit -m "阶段 1b-2a 形：地下分层、细格挖堆塌落、构件支撑、封闭空间、细格水" && git push
```
