# 阶段 1b-1：天与地 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> 注：地形类实际名为 `Xianxia.Rules.Land`（文件 `Rules/Land.cs`），`WorldField.Terrain` 字段类型是 `Land`。

**Goal:** 把 100 × 60 的平地灵气场换成按种子生成的 10 × 10 千米世界：地形地质、水（含南边的海）、气候、阳光、灵气地上地下闭合循环与万物五行亲近、远处粗算，3D 地形按区块加载。

**Architecture:** 纯 C# 的 `Xianxia.Rules` 里新增 `Noise`、`Terrain`、`Climate`、`Water` 四个类，`WorldField` 持有它们并改成可配置尺寸、带区块活跃标记。10 m 大格的场用稠密数组（1000 × 1000 每层 4 MB，放得下），区块是「活跃度」和「画面加载」的单位；1 m 细格的稀疏存储留给 1b-2。3D 层新增 `TerrainStreamer` 按玩家位置分级生成地形块。

**Tech Stack:** C# 9（langversion 9.0），.NET 8 无头测试（`Tests/Sim/run.sh`），Unity 6 URP（离线编译 `/tmp/xx_main_build/build.sh ed`）。

**设计文档：** `docs/superpowers/specs/2026-12-07-stage1b1-sky-and-earth-design.md`

---

## 工作约定（每个任务都适用）

- 代码在临时仓库 `/tmp/xx_par/main`（git，镜像了 `Assets/Scripts`、`Tests`、`EditorPatched/Assets/Editor/DevProbe.cs`）。用户项目不是 git，不要在项目里建 `.git`。
- 并行时每个任务开自己的 worktree：`cd /tmp/xx_par/main && git worktree add ../<name> -b <name>`。
- 提交：`git -c user.name=x -c user.email=x@local commit -am "<msg>"`。
- 测试：在仓库根目录跑 `bash Tests/Sim/run.sh`，最后一行必须是 `全部通过（N）`。不要用 `| tail` 吞掉编译错误：先看完整输出里有没有 `error`。
- 3D 编译：`bash /tmp/xx_main_build/build.sh ed`，必须 `rt errors: 0 / ed errors: 0`（脚本编的是 `/tmp/xx_par/main`；在 worktree 里干活时先复制一份 build 目录，把 mk.py 里的源路径改成该 worktree）。
- 测试框架：`T.Case(name, () => {...})`，断言 `T.True(cond, msg)`、`T.Near(expect, actual, tol, msg)`、`T.Eq(a, b, msg)`；每个测试文件是一个 `public static class XxxTests { public static void Register() {...} }`，`T.cs` 会自动反射调用 `Register`。
- 坐标约定：格子坐标 `(x, y)`，x 向东、y 向北，`y = 0` 是最南一行（海在南边，即 y 小的一侧）。一格 10 m。
- 世界尺寸是进程级静态配置：同一个进程里所有 `WorldField` 必须同尺寸（测试统一用小世界，Pace/Bench 统一用大世界，分两个进程跑）。
- 不改人口、不调求生剧本（`WorldSim.Survive.cs`），只改到能编、能跑。

---

## 文件结构

| 文件 | 职责 | 动作 |
|---|---|---|
| `Assets/Scripts/Rules/Noise.cs` | 坐标哈希、Perlin、fBm、脊状噪声（纯函数） | 新建 |
| `Assets/Scripts/Rules/Terrain.cs` | 地势、海、表土厚度、岩层、断层裂隙（纯函数 + 缓存数组） | 新建 |
| `Assets/Scripts/Rules/Climate.cs` | 气温、风、降雨（雨影）、年际起伏、日照 | 新建 |
| `Assets/Scripts/Rules/Water.cs` | 流向（priority-flood）、地表水、地下水、湖、海、蒸发 | 新建 |
| `Assets/Scripts/Rules/WorldField.cs` | 可配置尺寸、区块、地上/地下灵气、亲近、循环、远处粗算、开局空跑 | 重写 |
| `Assets/Scripts/Sim/WorldSim.Food.cs` | 地力、年景改由地形与气候算 | 改 |
| `Assets/Scripts/Sim/WorldSim.cs` 等 | 适配新接口、标记活跃区块、开局落在陆地 | 改 |
| `Assets/Scripts/Game/TerrainStreamer.cs` | Unity 按区块分级生成地形、水面 | 新建 |
| `Assets/Scripts/Game/WorldRuntime.cs`、`QiFx.cs`、`GameUI.cs`、`NpcAvatars.cs`、`Combat.cs`、`ItemMarkers.cs`、`PlayerCraft.cs` | 接新地形 | 改 |
| `Tests/Sim/WorldGenTests.cs` | 噪声、地形、气候、水、灵气、粗算的测试 | 新建 |
| `Tests/Sim/TH.cs` | 小世界、`VeinOf` 改法 | 改 |
| `Tests/Sim/Bench.cs` | 大世界一年基准 | 改 |

---

### Task 1：世界尺寸可配置 + 区块

**Files:**
- Modify: `Assets/Scripts/Rules/WorldField.cs`
- Modify: 所有引用 `WorldField.GW/GH` 的文件（只要能编译，值不变）
- Test: `Tests/Sim/WorldGenTests.cs`（新建）

- [ ] **Step 1：写失败测试** `Tests/Sim/WorldGenTests.cs`

```csharp
// 天与地：世界框架、地形、气候、水、灵气循环（阶段 1b-1）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class WorldGenTests
{
    public static void Register()
    {
        T.Case("世界尺寸可配置；区块 16×16 大格；格子与区块互相换算", () =>
        {
            T.Eq(16, WorldField.ChunkCells, "区块边长");
            T.Eq((WorldField.GW + 15) / 16, WorldField.CW, "横向区块数");
            T.Eq((WorldField.GH + 15) / 16, WorldField.CH, "纵向区块数");
            T.Eq(WorldField.ChunkOf(17, 33), 2 * WorldField.CW + 1, "格子所在区块");
        });
    }
}
```

- [ ] **Step 2：跑测试，确认编译失败**（`ChunkCells` 等不存在）

Run: `bash Tests/Sim/run.sh`  Expected: `error CS0117: 'WorldField' does not contain a definition for 'ChunkCells'`

- [ ] **Step 3：实现**。在 `WorldField` 里把常量改成静态可配置属性，加区块换算：

```csharp
        // 世界尺寸（进程级配置）：测试用小世界，游戏用 1000 × 1000（10 km）
        public static int GW { get; private set; } = 200;
        public static int GH { get; private set; } = 120;
        public const float CellMeters = 10f;
        public const int ChunkCells = 16;                       // 区块 = 16 × 16 大格 = 160 m
        public static int CW => (GW + ChunkCells - 1) / ChunkCells;
        public static int CH => (GH + ChunkCells - 1) / ChunkCells;
        public static int ChunkOf(int x, int y) => (y / ChunkCells) * CW + x / ChunkCells;
        public static void Configure(int w, int h) { GW = w; GH = h; }
```

删掉旧的 `public const int GW = 100, GH = 60;`。全仓库搜 `const` 场景里用到 `GW`/`GH` 当常量的地方（例如 `switch`、属性默认值、`const int X = WorldField.GW`），改成运行时取值。

- [ ] **Step 4：跑测试**。Run: `bash Tests/Sim/run.sh`。Expected：新测试通过。旧测试此时可能因为地图从 100×60 变成 200×120 有个别失败——逐个看：凡是写死了坐标（如 `30, 30`）的仍在图内即可；凡是依赖「图很小所以几步就走到」的，改成用 `TH` 里的找点函数。全部通过后再继续。
- [ ] **Step 5：3D 编译** `bash /tmp/xx_main_build/build.sh ed` → 0/0。
- [ ] **Step 6：提交** `git commit -am "world: configurable size + chunks"`

---

### Task 2：噪声

**Files:**
- Create: `Assets/Scripts/Rules/Noise.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

- [ ] **Step 1：写失败测试**（加进 `Register()`）

```csharp
        T.Case("噪声：同种子同坐标结果相同；不同种子不同；值域有界；连续", () =>
        {
            T.Eq(Noise.Perlin(3.3f, 7.1f, 5), Noise.Perlin(3.3f, 7.1f, 5), "确定");
            T.True(Noise.Perlin(3.3f, 7.1f, 5) != Noise.Perlin(3.3f, 7.1f, 6), "种子不同");
            float lo = 9, hi = -9;
            for (int i = 0; i < 20000; i++) { float v = Noise.Fbm(i * 0.137f, i * 0.071f, 9, 5); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            T.True(lo > -1 && hi < 1 && hi - lo > 0.6f, $"fBm 值域 [{lo:F2}, {hi:F2}]");
            T.True(Math.Abs(Noise.Perlin(2.000f, 4f, 1) - Noise.Perlin(2.001f, 4f, 1)) < 0.01f, "连续");
            float r = Noise.Ridged(1.7f, 2.9f, 3, 4);
            T.True(r >= 0 && r <= 1, "脊状噪声在 [0,1]");
        });
```

- [ ] **Step 2：确认失败**（`Noise` 不存在）。
- [ ] **Step 3：实现** `Assets/Scripts/Rules/Noise.cs`

```csharp
// 噪声：坐标哈希、梯度噪声（Perlin）、分形叠加（fBm）、脊状噪声。全是「种子 + 坐标」的纯函数：
// 任何区块单独生成都与整体一致，与生成顺序无关。纯 C#，不依赖 Unity。
using System;

namespace Xianxia.Rules
{
    public static class Noise
    {
        public static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA6Bu ^ (uint)y * 0xC2B2AE35u;
                h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                return h;
            }
        }
        public static float Rand01(int x, int y, int seed) => Hash(x, y, seed) / 4294967296f;

        static float Grad(int ix, int iy, int seed, float dx, float dy)
        {
            float a = (Hash(ix, iy, seed) & 1023) / 1024f * 6.2831853f;
            return dx * MathF.Cos(a) + dy * MathF.Sin(a);
        }
        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        // 约在 [-0.71, 0.71]
        public static float Perlin(float x, float y, int seed)
        {
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0, u = Fade(fx), v = Fade(fy);
            float a = Grad(x0, y0, seed, fx, fy), b = Grad(x0 + 1, y0, seed, fx - 1, fy);
            float c = Grad(x0, y0 + 1, seed, fx, fy - 1), d = Grad(x0 + 1, y0 + 1, seed, fx - 1, fy - 1);
            float ab = a + (b - a) * u, cd = c + (d - c) * u;
            return ab + (cd - ab) * v;
        }

        // 分形叠加，归一到约 [-0.71, 0.71]
        public static float Fbm(float x, float y, int seed, int octaves)
        {
            float s = 0, amp = 1, f = 1, norm = 0;
            for (int i = 0; i < octaves; i++) { s += amp * Perlin(x * f, y * f, seed + i * 1013); norm += amp; amp *= 0.5f; f *= 2; }
            return s / norm;
        }

        // 脊状：山脊处接近 1，[0, 1]
        public static float Ridged(float x, float y, int seed, int octaves)
        {
            float s = 0, amp = 1, f = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                float r = 1 - Math.Min(1, MathF.Abs(Perlin(x * f, y * f, seed + i * 7919)) / 0.71f);
                s += amp * r * r; norm += amp; amp *= 0.5f; f *= 2;
            }
            return s / norm;
        }
    }
}
```

- [ ] **Step 4：跑测试** → 全部通过。
- [ ] **Step 5：提交** `git commit -am "rules: noise"`（新文件先 `git add`）

---

### Task 3：地形与地质（含南边的海）

**Files:**
- Create: `Assets/Scripts/Rules/Terrain.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

地势单位米。海：南边一条带（y 小的一侧）海拔 < 0。东西北三面边缘抬成高山。

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("地形：纯函数，分开生成的区块与整体一致；南边是海；东西北是高山", () =>
        {
            var t = new Land(11); t.Build();
            int W = WorldField.GW, H = WorldField.GH;
            // 与生成顺序无关：直接按坐标现算 = 缓存数组
            for (int k = 0; k < 500; k++) { int x = (k * 37) % W, y = (k * 53) % H; T.Near(Land.HeightAt(11, x, y), t.Height[y * W + x], 1e-4, "现算 = 缓存"); }
            T.True(t.IsSea(W / 2, 0), "最南一行是海");
            T.True(t.Height[(H - 1) * W + W / 2] > 600, "北缘是高山");
            T.True(t.Height[(H / 2) * W + 0] > 600 && t.Height[(H / 2) * W + W - 1] > 600, "东西缘是高山");
            int land = 0; for (int i = 0; i < W * H; i++) if (t.Height[i] > 0) land++;
            T.True(land > W * H * 0.6, $"陆地占多数：{land * 100 / (W * H)}%");
        });
        T.Case("地质：表土谷地厚、陡坡薄；断层上有裂隙；矿岩在断层附近；岩层各有亲近", () =>
        {
            var t = new Land(11); t.Build();
            int W = WorldField.GW, H = WorldField.GH;
            double soilFlat = 0, soilSteep = 0; int nf = 0, ns = 0, oreNear = 0, ore = 0;
            for (int i = 0; i < W * H; i++)
            {
                if (t.Height[i] <= 0) continue;
                if (t.Slope[i] < 0.05f) { soilFlat += t.Soil[i]; nf++; } else if (t.Slope[i] > 0.4f) { soilSteep += t.Soil[i]; ns++; }
                if (t.Rock[i] == RockKind.Ore) { ore++; if (t.Crack[i] > 0.3f) oreNear++; }
            }
            T.True(nf > 0 && ns > 0 && soilFlat / nf > soilSteep / ns, "平地表土比陡坡厚");
            T.True(ore > 0 && oreNear == ore, "矿岩都在断层附近");
            T.True(t.Crack.Max() > 0.9f, "有裂隙");
            T.True(Land.RockAffinity(RockKind.Ore)[(int)Element.Metal] > 0.5f, "矿岩亲近金");
            T.True(Land.RockAffinity(RockKind.Igneous)[(int)Element.Fire] > 0.5f, "火成岩亲近火");
        });
```

- [ ] **Step 2：确认失败**。
- [ ] **Step 3：实现** `Assets/Scripts/Rules/Terrain.cs`

```csharp
// 地形与地质（阶段 1b-1）：地势（米）、南边的海、东西北三面高山、表土厚度、坡度、岩层、断层裂隙。
// 地势、岩层、裂隙都是「种子 + 坐标」的纯函数；Build() 只是把它们缓存进数组。
using System;

namespace Xianxia.Rules
{
    public enum RockKind : byte { Stone, Igneous, Ore }

    public sealed class Terrain
    {
        public readonly int Seed;
        public float[] Height, Soil, Slope, Crack;     // 米、米、坡度（高差/水平距离）、裂隙 0–1
        public RockKind[] Rock;
        public Terrain(int seed) { Seed = seed; }

        // ---------- 物理参数（起调） ----------
        public const float SeaBand = 0.12f;            // 南边海带占地图高度的比例
        public const int RimCells = 25;                // 东西北三面抬山的宽度（格）
        public const float RimHeight = 1400;           // 边缘山高
        public const int FaultCount = 6;               // 断层条数（按 10 km 世界；小世界按面积缩）

        public static float HeightAt(int seed, int x, int y)
        {
            int W = WorldField.GW, H = WorldField.GH;
            float baseH = 140 + 160 * Noise.Fbm(x / 400f, y / 400f, seed, 5);
            float mask = Math.Max(0, Noise.Fbm(x / 700f, y / 700f, seed + 3, 3) + 0.1f) * 2.2f;
            float ridge = Noise.Ridged(x / 260f, y / 260f, seed + 7, 4);
            float mountain = 1100 * Math.Max(0, ridge - 0.5f) / 0.5f * Math.Min(1, mask);
            float h = baseH + mountain;
            // 东西北三面高山
            int d = Math.Min(Math.Min(x, W - 1 - x), H - 1 - y);
            if (d < RimCells) { float k = 1 - d / (float)RimCells; h += RimHeight * k * k; }
            // 南边：海岸带往下沉到海平面以下
            float coast = H * SeaBand + 8 * Noise.Fbm(x / 90f, 0.5f, seed + 11, 3) * 4;
            if (y < coast) h = Math.Min(h, -10 - (coast - y) * 2);
            else if (y < coast + 30) h = Math.Min(h, (y - coast) / 30f * h);
            return h;
        }

        public static float CrackAt(int seed, int x, int y)
        {
            int W = WorldField.GW, H = WorldField.GH;
            int n = Math.Max(2, (int)Math.Round(FaultCount * (W * (double)H) / 1e6));
            float best = 0;
            for (int k = 0; k < n; k++)
            {
                float ax = Noise.Rand01(k, 1, seed + 77) * W, ay = Noise.Rand01(k, 2, seed + 77) * H;
                float ang = Noise.Rand01(k, 3, seed + 77) * MathF.PI;
                float dx = MathF.Cos(ang), dy = MathF.Sin(ang);
                float dist = MathF.Abs((x - ax) * dy - (y - ay) * dx);   // 点到直线距离（格）
                best = Math.Max(best, MathF.Exp(-dist * dist / 18f));
            }
            return best;
        }

        public static RockKind RockAt(int seed, int x, int y, float crack)
        {
            if (crack > 0.3f && Noise.Rand01(x / 8, y / 8, seed + 91) < 0.35f) return RockKind.Ore;
            if (Noise.Fbm(x / 300f, y / 300f, seed + 5, 3) > 0.3f) return RockKind.Igneous;
            return RockKind.Stone;
        }

        // 岩层的五行亲近（金木水火土），0–1
        public static float[] RockAffinity(RockKind r) => r switch
        {
            RockKind.Ore => new[] { 0.8f, 0, 0, 0, 0.2f },
            RockKind.Igneous => new[] { 0.05f, 0, 0, 0.7f, 0.2f },
            _ => new[] { 0.05f, 0, 0.05f, 0, 0.3f },
        };

        public void Build()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            Height = new float[n]; Soil = new float[n]; Slope = new float[n]; Crack = new float[n]; Rock = new RockKind[n];
            System.Threading.Tasks.Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++) { int i = y * W + x; Height[i] = HeightAt(Seed, x, y); Crack[i] = CrackAt(Seed, x, y); Rock[i] = RockAt(Seed, x, y, Crack[i]); }
            });
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float hx = Height[y * W + Math.Min(W - 1, x + 1)] - Height[y * W + Math.Max(0, x - 1)];
                    float hy = Height[Math.Min(H - 1, y + 1) * W + x] - Height[Math.Max(0, y - 1) * W + x];
                    Slope[i] = MathF.Sqrt(hx * hx + hy * hy) / (2 * WorldField.CellMeters);
                    Soil[i] = Height[i] <= 0 ? 0 : Math.Clamp(3f * (1 - Slope[i] / 0.6f), 0.2f, 3f);
                }
        }

        public bool IsSea(int x, int y) => Height[y * WorldField.GW + x] < 0;

        // 改地势（为 1b-2 挖、堆预备）
        public void SetHeight(int x, int y, float h) { Height[y * WorldField.GW + x] = h; }
    }
}
```

> 注：`HeightAt` 的海岸用 `Noise.Fbm(x/90, 0.5, ...)` 让海岸线有起伏；起调参数后续在 Task 10 的可视化里再调。如果「陆地占多数」测试在小世界里不过，调 `SeaBand`，不要改测试。

- [ ] **Step 4：跑测试** → 通过。
- [ ] **Step 5：提交** `git commit -am "rules: terrain + geology + south sea"`

---

### Task 4：气候与阳光

**Files:**
- Create: `Assets/Scripts/Rules/Climate.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("气候：海拔每高 100 m 冷 0.6°C；夏暖冬冷；迎风坡雨多于背风坡；年际起伏有持续性；南坡日照多", () =>
        {
            var t = new Land(11); t.Build(); var c = new Climate(11, t); c.Build();
            int W = WorldField.GW, H = WorldField.GH;
            int lo = -1, hi = -1;
            for (int i = 0; i < W * H; i++) { if (t.Height[i] > 0 && (lo < 0 || t.Height[i] < t.Height[lo])) lo = i; if (hi < 0 || t.Height[i] > t.Height[hi]) hi = i; }
            float dT = c.Temp(lo, 7) - c.Temp(hi, 7), dH = t.Height[hi] - t.Height[lo];
            T.Near(0.006 * dH, dT, 0.5, "温度直减率");
            T.True(c.Temp(lo, 7) > c.Temp(lo, 1) + 15, "夏暖冬冷");
            // 迎风坡/背风坡：年降雨最大的陆地格子 vs 最高山下风处
            T.True(c.AnnualRain.Max() > 2 * c.AnnualRain.Where((r, i) => t.Height[i] > 0).Min(), "雨影造成明显干湿差");
            // 持续性：相邻年份起伏的相关 > 0
            double cov = 0; for (int y = 1; y < 40; y++) cov += c.YearAnomaly(y, W / 2, H / 2) * c.YearAnomaly(y - 1, W / 2, H / 2);
            T.True(cov > 0, "旱涝连年");
            T.True(c.Sun.Length == W * H && c.Sun.All(s => s > 0 && s < 1.6f), "日照在合理范围");
        });
```

- [ ] **Step 2：确认失败**。
- [ ] **Step 3：实现** `Assets/Scripts/Rules/Climate.cs`

```csharp
// 气候与天气（阶段 1b-1）：气温（季节 + 海拔直减）、盛行风（夏东南、冬西北）、降雨（迎风坡多、背风坡雨影）、
// 年际起伏（成片、有持续性，用种子可重现）、日照（季节 + 坡向）。取代随机「年景」。
using System;

namespace Xianxia.Rules
{
    public sealed class Climate
    {
        public readonly int Seed; readonly Land _t;
        public float[] AnnualRainSummer, AnnualRainWinter, AnnualRain, Sun;   // mm/年（两季的风各算一份）、日照倍数
        public Climate(int seed, Land t) { Seed = seed; _t = t; }

        // ---------- 物理参数（起调） ----------
        public const float MeanTemp = 12, SeasonAmp = 14, Lapse = 0.006f;   // °C、°C、°C/m
        public const float BaseRain = 800;                                  // mm/年（平原常年）
        public const float AnomRain = 0.3f, AnomTemp = 1.5f, Persist = 0.6f;
        static readonly float[] RainShare = { .03f, .04f, .06f, .09f, .12f, .15f, .16f, .13f, .09f, .06f, .04f, .03f };   // 各月占全年

        public static (float dx, float dy) WindDir(int month) => month >= 4 && month <= 9 ? (-0.707f, 0.707f) : (0.707f, -0.707f);   // 夏：从东南吹向西北；冬：从西北吹向东南

        public void Build()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            AnnualRainSummer = RainFor(-0.707f, 0.707f);
            AnnualRainWinter = RainFor(0.707f, -0.707f);
            AnnualRain = new float[n]; Sun = new float[n];
            for (int i = 0; i < n; i++) AnnualRain[i] = 0.7f * AnnualRainSummer[i] + 0.3f * AnnualRainWinter[i];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float hs = _t.Height[Math.Max(0, y - 1) * W + x] - _t.Height[Math.Min(H - 1, y + 1) * W + x];   // 南低北高 = 朝南
                    Sun[i] = Math.Clamp(1 + 0.6f * hs / (2 * WorldField.CellMeters), 0.4f, 1.5f);
                }
        }

        // 沿风向（dx, dy 是风吹去的方向）推进：迎风抬升处多雨，翻过高山后雨少
        float[] RainFor(float dx, float dy)
        {
            int W = WorldField.GW, H = WorldField.GH;
            var r = new float[W * H];
            System.Threading.Tasks.Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float h = Math.Max(0, _t.Height[i]);
                    float maxUp = 0, up5 = h;
                    for (int s = 1; s <= 150; s += 3)
                    {
                        int ux = (int)(x - dx * s), uy = (int)(y - dy * s);
                        if (ux < 0 || uy < 0 || ux >= W || uy >= H) break;
                        float uh = Math.Max(0, _t.Height[uy * W + ux]);
                        if (s <= 6) up5 = uh;
                        maxUp = Math.Max(maxUp, uh);
                    }
                    float lift = Math.Max(0, h - up5), shadow = Math.Max(0, maxUp - h);
                    r[i] = BaseRain * (1 + lift / 120f) * MathF.Exp(-shadow / 500f);
                }
            });
            return r;
        }

        // 年际起伏：AR(1)，每年一片成片的噪声；同种子可重现
        public float YearAnomaly(int year, int x, int y)
        {
            float a = 0;
            for (int k = Math.Max(0, year - 12); k <= year; k++) a = Persist * a + 0.8f * Noise.Fbm(x / 1500f + k * 3.7f, y / 1500f, Seed + 400, 2) / 0.71f;
            return Math.Clamp(a, -1.5f, 1.5f);
        }

        public float Temp(int i, int month, float anomaly = 0)
            => MeanTemp - SeasonAmp * MathF.Cos(2 * MathF.PI * (month - 1) / 12f) - Lapse * Math.Max(0, _t.Height[i]) + AnomTemp * anomaly;

        // 本月降雨（mm）
        public float Rain(int i, int month, float anomaly = 0)
        {
            float year = month >= 4 && month <= 9 ? AnnualRainSummer[i] : AnnualRainWinter[i];
            return year * RainShare[month - 1] * Math.Clamp(1 + AnomRain * anomaly, 0.3f, 2f);
        }

        // 风速倍数：山挡风（下风面小、迎风面大）
        public float WindSpeed(int i, int month)
        {
            int W = WorldField.GW, H = WorldField.GH, x = i % W, y = i / W;
            var (dx, dy) = WindDir(month);
            int ux = Math.Clamp((int)(x - dx * 4), 0, W - 1), uy = Math.Clamp((int)(y - dy * 4), 0, H - 1);
            return Math.Clamp(1 - (_t.Height[uy * W + ux] - _t.Height[i]) / 300f, 0.2f, 1.6f);
        }
    }
}
```

> `YearAnomaly` 每次重算 12 年的递推，开销小（只在每年正月对每格调一次，或按区块采样）；如果 Task 10 基准显示它是热点，改成在 `WorldField` 里每年正月递推一次存数组。

- [ ] **Step 4：跑测试** → 通过。
- [ ] **Step 5：提交** `git commit -am "rules: climate + sunlight"`

---

### Task 5：水（地表、地下、湖、海）

**Files:**
- Create: `Assets/Scripts/Rules/Water.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

做法：priority-flood 从所有海格出发，得到每个陆地格的「填洼高度」`Fill` 和往下游的 `Down`；处理顺序 `Order` 按 `Fill` 从高到低（上游先算）。洼地格（`Fill > Height`）能存水到 `Fill`（这就是湖），满了就溢出去 `Down`。海是一个总水池 `Sea`（立方米）。降雨从海里来，蒸发回海里。

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("水：陆地 + 地下 + 海 总量守恒；河往低处流；有湖；改地势后改道", () =>
        {
            var t = new Land(11); t.Build(); var c = new Climate(11, t); c.Build();
            var w = new Water(t, c); w.Build();
            int W = WorldField.GW, H = WorldField.GH;
            double total0 = w.TotalVolume();
            for (int m = 0; m < 120; m++) w.Step((m % 12) + 1, m / 12);
            T.Near(total0, w.TotalVolume(), total0 * 1e-6, "守恒");
            // 河：通过量最大的陆地格，它的下游更低（或相等，在湖里）
            int river = Enumerable.Range(0, W * H).Where(i => t.Height[i] > 0).OrderByDescending(i => w.Flow[i]).First();
            T.True(w.Flow[river] > 0 && w.Fill[w.Down[river]] <= w.Fill[river], "河往低处流");
            T.True(Enumerable.Range(0, W * H).Any(i => t.Height[i] > 0 && w.Surf[i] > 50), "有积水（湖或河）");
            // 改道：在河道下游筑一道高坝，重算后流向改变
            int d = w.Down[river];
            t.SetHeight(d % W, d / W, t.Height[d] + 500); w.Reroute();
            T.True(w.Down[river] != d, "筑坝后改道");
        });
```

- [ ] **Step 2：确认失败**。
- [ ] **Step 3：实现** `Assets/Scripts/Rules/Water.cs`

```csharp
// 水（阶段 1b-1）：按流向分配，每月一次。
//   降雨（从海的水汽来）→ 一部分渗进地下 → 其余顺流向往下汇（汇得多的就是河）→ 洼地积水成湖、满了溢出 → 地表水蒸发回海；
//   地下水慢慢冒出（泉眼、断层冒得快）。世界南边是海：陆地 + 地下 + 海 总量守恒。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed class Water
    {
        readonly Land _t; readonly Climate _c;
        public float[] Surf, Ground, Flow, Fill;   // 地表水 m³、地下水 m³、本月流过的水 m³、填洼高度 m
        public int[] Down, Order;                   // 下游格（-1 = 入海）、处理顺序（上游在前）
        public double Sea;                          // 海（m³）
        const float Area = WorldField.CellMeters * WorldField.CellMeters;

        // ---------- 物理参数（起调） ----------
        public const float Porosity = 0.3f, InfilMax = 0.4f, Baseflow = 0.03f, SpringBoost = 6f, EvapPerDegree = 0.004f;   // 每月：m/°C

        public Water(Land t, Climate c) { _t = t; _c = c; }

        public void Build()
        {
            int n = WorldField.GW * WorldField.GH;
            Surf = new float[n]; Ground = new float[n]; Flow = new float[n];
            Sea = 0; for (int i = 0; i < n; i++) if (_t.Height[i] < 0) Sea += -_t.Height[i] * Area;
            Reroute();
        }

        public float GroundCap(int i) => Porosity * _t.Soil[i] * Area;
        public double TotalVolume() { double s = Sea; for (int i = 0; i < Surf.Length; i++) s += Surf[i] + Ground[i]; return s; }

        // priority-flood：从海出发，得到填洼高度和下游
        public void Reroute()
        {
            int W = WorldField.GW, H = WorldField.GH, n = W * H;
            Fill = new float[n]; Down = new int[n]; var done = new bool[n];
            var pq = new PriorityQueue<int, float>();
            var order = new List<int>(n);
            for (int i = 0; i < n; i++) if (_t.Height[i] < 0) { Fill[i] = _t.Height[i]; Down[i] = -1; done[i] = true; pq.Enqueue(i, Fill[i]); }
            int[] ox = { 1, -1, 0, 0, 1, 1, -1, -1 }, oy = { 0, 0, 1, -1, 1, -1, 1, -1 };
            while (pq.TryDequeue(out int c, out _))
            {
                int cx = c % W, cy = c / W;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + ox[k], y = cy + oy[k];
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int j = y * W + x; if (done[j]) continue;
                    done[j] = true; Fill[j] = Math.Max(_t.Height[j], Fill[c] + 1e-3f); Down[j] = c;
                    pq.Enqueue(j, Fill[j]); order.Add(j);
                }
            }
            order.Reverse();   // 越晚出队的越在上游
            Order = order.ToArray();
        }

        public void Step(int month, int year)
        {
            int W = WorldField.GW, n = W * WorldField.GH;
            Array.Clear(Flow, 0, n);
            // 1. 降雨（从海来）、下渗、地下水外泄、蒸发（回海）
            for (int i = 0; i < n; i++)
            {
                if (_t.Height[i] < 0) continue;
                float anom = 0;   // 年际起伏由 WorldField 每年正月写进 _anom；这里按需取
                float rain = _c.Rain(i, month, Anomaly(i)) / 1000f * Area;
                Sea -= rain; Surf[i] += rain;
                float inf = Math.Min(Surf[i], Math.Min(InfilMax * rain, GroundCap(i) - Ground[i]));
                if (inf > 0) { Surf[i] -= inf; Ground[i] += inf; }
                float bf = Ground[i] * Baseflow * (1 + SpringBoost * _t.Crack[i]);
                Ground[i] -= bf; Surf[i] += bf;
                float temp = _c.Temp(i, month, Anomaly(i));
                float evap = Math.Min(Surf[i], Math.Max(0, temp) * EvapPerDegree * Area * _c.WindSpeed(i, month) * Math.Min(1, Surf[i] / (0.05f * Area)));
                Surf[i] -= evap; Sea += evap;
            }
            // 2. 顺流向汇：洼地留到填洼高度，多的往下游
            foreach (int i in Order)
            {
                float keep = Math.Max(0, (Fill[i] - _t.Height[i]) * Area);
                float pass = Math.Max(0, Surf[i] - keep);
                if (pass <= 0) continue;
                Surf[i] -= pass; Flow[i] += pass;
                int d = Down[i];
                if (d < 0 || _t.Height[d] < 0) Sea += pass; else Surf[d] += pass;
            }
        }

        public float[] AnomalyField;   // WorldField 每年正月写入
        float Anomaly(int i) => AnomalyField == null ? 0 : AnomalyField[i];
    }
}
```

> 注意：`Order` 按出队顺序反转后，下游格总在上游格之后，所以一次遍历就能把水从山顶送到海。`Fill[j] = max(h, Fill[c] + 1e-3)` 保证洼地有出口（不会有死循环）。删掉 `float anom = 0;` 这一行（上面只是标出年际起伏来自 `AnomalyField`），编译器会警告未使用变量。

- [ ] **Step 4：跑测试** → 通过。如果「有积水」不过，先打印 `Surf` 最大值看量级，调 `InfilMax`/`EvapPerDegree`，不改测试阈值以外的东西。
- [ ] **Step 5：提交** `git commit -am "rules: hydrology with south sea"`

---

### Task 6：灵气地上地下闭合循环 + 万物五行亲近

**Files:**
- Modify: `Assets/Scripts/Rules/WorldField.cs`
- Modify: `Tests/Sim/TH.cs`、`Tests/Sim/SurviveTests.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

`WorldField` 改成持有 `Terrain`、`Climate`、`Water`，加：
- `Under[5][]`：地下灵气；`Field[5][]` 仍是地上灵气（保留名字，减少改动）。
- `Aff[5][]`：每格地上的五行亲近（岩层 + 水 + 表土 + 热），每月刷新。
- 往上冒：`up = Under × Seep × (1 + CrackBoost × Crack)`。
- 往下沉：`down = Field × Settle / (1 + AffHold × Aff)`（越亲近越留得住）。
- 扩散：保留现有四邻扩散，加风向偏移：每月把 `WindDrift` 比例推给下风邻格。
- 删除 `VeinOutput`、`Decay`、`Background`、`Vein.Out` 的「涌出」语义。`Veins` 改成派生：裂隙最大的若干格（局部极大），属性取该格地下灵气最多的那一种，`Out` 改名为 `Seep`（每月冒出量，仅供界面显示）。

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("灵气：五行分别守恒（地上 + 地下）；灵脉在裂隙上；矿岩附近金灵气浓、火成岩附近火灵气浓", () =>
        {
            var f = new WorldField { Seed = 11 }; f.Init();
            double[] t0 = new double[5]; for (int e = 0; e < 5; e++) t0[e] = f.Field[e].Sum(v => (double)v) + f.Under[e].Sum(v => (double)v);
            for (int m = 0; m < 24; m++) f.Step();
            for (int e = 0; e < 5; e++) { double t1 = f.Field[e].Sum(v => (double)v) + f.Under[e].Sum(v => (double)v); T.Near(t0[e], t1, t0[e] * 1e-5 + 1e-3, $"属性 {e} 守恒"); }
            T.True(f.Veins.Count > 0 && f.Veins.All(v => f.Terrain.Crack[v.Y * WorldField.GW + v.X] > 0.8f), "灵脉都在裂隙上");
            double MeanNear(RockKind r, int e) { double s = 0; int k = 0; for (int i = 0; i < f.Field[e].Length; i++) if (f.Terrain.Rock[i] == r && f.Terrain.Height[i] > 0) { s += f.Field[e][i]; k++; } return k == 0 ? 0 : s / k; }
            double Mean(int e) { double s = 0; int k = 0; for (int i = 0; i < f.Field[e].Length; i++) if (f.Terrain.Height[i] > 0) { s += f.Field[e][i]; k++; } return s / k; }
            T.True(MeanNear(RockKind.Ore, 0) > Mean(0), "矿岩上金灵气比平均浓");
            T.True(MeanNear(RockKind.Igneous, 3) > Mean(3), "火成岩上火灵气比平均浓");
        });
        T.Case("灵脉会被抽干，没人抽又慢慢回满", () =>
        {
            var f = new WorldField { Seed = 11 }; f.Init();
            var v = f.Veins[0]; int i = v.Y * WorldField.GW + v.X; int e = (int)v.E;
            float before = f.Field[e][i];
            for (int m = 0; m < 12; m++) { f.Absorb(v.X, v.Y, v.E, 1e9f); f.Step(); }
            T.True(f.Field[e][i] < before * 0.5f, "抽了一年，灵脉处变稀");
            for (int m = 0; m < 240; m++) f.Step();
            T.True(f.Field[e][i] > before * 0.8f, "放二十年，回来了");
        });
```

- [ ] **Step 2：确认失败**（`Under`、`Terrain` 不存在）。
- [ ] **Step 3：实现**。`WorldField` 关键部分（替换掉旧的 `Init`、`Step`、`StepElem`、`Veins` 生成，保留 `Mulberry32`、`At`、`Total`、`Absorb`、`Deposit`、坐标换算）：

```csharp
    public sealed class Vein { public int X, Y; public Element E; public float Seep; }
    public sealed class Town { public int X, Y; public string Name; }

    public sealed class WorldField
    {
        // （Task 1 的尺寸与区块代码放在这里）

        public int Seed = 7;
        public float Diffusion = 0.2f;
        // ---------- 灵气循环参数（起调） ----------
        public const float Seep = 0.0005f, CrackBoost = 60f, Settle = 0.01f, AffHold = 4f, WindDrift = 0.03f;
        public const float UnderPerCell = 50f;    // 开局每格地下灵气（五行合计，按岩层亲近分配）

        public readonly float[][] Field = new float[5][], Under = new float[5][], Aff = new float[5][];
        public readonly List<Vein> Veins = new List<Vein>();
        public readonly List<Town> Towns = new List<Town>();
        public Land Terrain;   // 类名 Land，避免和 UnityEngine.Terrain 重名 public Climate Climate; public Water Water;
        public float[] Anomaly;                    // 今年的年际起伏（每年正月刷新）
        public Mulberry32 Rng;
        public long Tick;
        public int Month => (int)(Tick % 12) + 1;
        public int Year => (int)(Tick / 12);

        public void Init()
        {
            Rng = new Mulberry32(Seed); Tick = 0;
            int n = GW * GH;
            Terrain = new Land(Seed); Terrain.Build();
            Climate = new Climate(Seed, Terrain); Climate.Build();
            Water = new Water(Terrain, Climate); Water.Build();
            Anomaly = new float[n]; Water.AnomalyField = Anomaly;
            for (int e = 0; e < 5; e++) { Field[e] = new float[n]; Under[e] = new float[n]; Aff[e] = new float[n]; }
            for (int i = 0; i < n; i++)
            {
                var a = Land.RockAffinity(Terrain.Rock[i]); float s = 0;
                for (int e = 0; e < 5; e++) s += a[e] + 0.02f;
                for (int e = 0; e < 5; e++) Under[e][i] = UnderPerCell * (a[e] + 0.02f) / s;
            }
            InitActive();
            SpinUp();
            BuildVeins();
            PlaceTowns();
        }

        // 万物五行亲近：岩层 + 地表水 + 表土 + 热（1b-3 接上生物）
        void RefreshAffinity()
        {
            int n = GW * GH, m = Month;
            System.Threading.Tasks.Parallel.For(0, n, i =>
            {
                var r = Land.RockAffinity(Terrain.Rock[i]);
                float wet = Math.Min(1, Water.Surf[i] / (0.5f * CellMeters * CellMeters));
                float soil = Terrain.Soil[i] / 3f;
                float heat = Math.Max(0, Climate.Temp(i, m, Anomaly[i]) - 15) / 20f;
                Aff[0][i] = r[0];
                Aff[1][i] = 0.02f;                       // 木：1b-3 由树木接上
                Aff[2][i] = Math.Max(r[2], wet);
                Aff[3][i] = r[3] + heat;
                Aff[4][i] = Math.Max(r[4], 0.6f * soil);
            });
        }
```

（续 `WorldField`）

```csharp
        public void Step()
        {
            int m = Month;
            if (m == 1) for (int i = 0; i < Anomaly.Length; i++) Anomaly[i] = Climate.YearAnomaly(Year, i % GW, i / GW);
            Water.Step(m, Year);
            RefreshAffinity();
            System.Threading.Tasks.Parallel.For(0, 5, StepElem);
        }

        readonly float[][] _tmp5 = new float[5][];
        void StepElem(int e)
        {
            var f = Field[e]; var u = Under[e]; var aff = Aff[e]; var crack = Terrain.Crack;
            int n = GW * GH; var tmp = _tmp5[e] ??= new float[n];
            // 1. 上下交换（区块不活跃时按 Task 7 的粗算步长）
            for (int i = 0; i < n; i++)
            {
                int dt = StepsFor(i); if (dt == 0) continue;
                float up = Math.Min(u[i], u[i] * Seep * (1 + CrackBoost * crack[i]) * dt);
                float down = Math.Min(f[i], f[i] * Settle / (1 + AffHold * aff[i]) * dt);
                u[i] += down - up; f[i] += up - down;
            }
            // 2. 地上扩散（四邻，边界取自己）+ 风向偏移
            var (wdx, wdy) = Climate.WindDir(Month);
            int sx = wdx > 0 ? 1 : -1, sy = wdy > 0 ? GW : -GW;
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < GW; x++)
                {
                    int i = y * GW + x; float c = f[i];
                    float l = x > 0 ? f[i - 1] : c, r = x < GW - 1 ? f[i + 1] : c, dn = y > 0 ? f[i - GW] : c, up = y < GH - 1 ? f[i + GW] : c;
                    tmp[i] = c * (1 - Diffusion) + Diffusion * 0.25f * (l + r + dn + up);
                }
            // 风把一小部分推到下风格（成对记账，守恒）
            Array.Copy(tmp, f, n);
            for (int y = 1; y < GH - 1; y++)
                for (int x = 1; x < GW - 1; x++)
                {
                    int i = y * GW + x;
                    float mv = f[i] * WindDrift * 0.5f;
                    f[i] -= 2 * mv; f[i + sx] += mv; f[i + sy] += mv;
                }
        }

        void SpinUp()
        {
            // 地上灵气直接设到平衡附近，再空跑：水 30 年、灵气 2 年
            for (int i = 0; i < GW * GH; i++)
                for (int e = 0; e < 5; e++)
                {
                    float up = Under[e][i] * Seep * (1 + CrackBoost * Terrain.Crack[i]);
                    float eq = up / (Settle / (1 + AffHold * 0.2f));
                    float take = Math.Min(Under[e][i], eq); Under[e][i] -= take; Field[e][i] += take;
                }
            for (int k = 0; k < 360; k++) { Water.Step((k % 12) + 1, k / 12); }
            for (int k = 0; k < 24; k++) Step();
            Tick = 0;
        }

        void BuildVeins()
        {
            Veins.Clear();
            var cand = new List<int>();
            for (int y = 2; y < GH - 2; y++)
                for (int x = 2; x < GW - 2; x++)
                {
                    int i = y * GW + x; float c = Terrain.Crack[i];
                    if (c < 0.8f || Terrain.Height[i] <= 0) continue;
                    bool max = true;
                    for (int dy = -2; dy <= 2 && max; dy++) for (int dx = -2; dx <= 2; dx++) if (Terrain.Crack[i + dy * GW + dx] > c) { max = false; break; }
                    if (max) cand.Add(i);
                }
            cand.Sort((a, b) => Terrain.Crack[b].CompareTo(Terrain.Crack[a]));
            foreach (int i in cand)
            {
                if (Veins.Exists(v => Math.Abs(v.X - i % GW) + Math.Abs(v.Y - i / GW) < 20)) continue;
                int be = 0; for (int e = 1; e < 5; e++) if (Under[e][i] > Under[be][i]) be = e;
                Veins.Add(new Vein { X = i % GW, Y = i / GW, E = (Element)be, Seep = Under[be][i] * Seep * (1 + CrackBoost * Terrain.Crack[i]) });
                if (Veins.Count >= Math.Max(5, GW * GH / 20000)) break;
            }
        }

        void PlaceTowns()
        {
            string[] names = { "青石镇", "柳河村", "落霞集", "北山堡", "南溪寨", "云水渡", "松风岭", "白石口" };
            Towns.Clear();
            int want = Math.Clamp(GW * GH / 40000, 4, names.Length);
            for (int k = 0; k < 4000 && Towns.Count < want; k++)
            {
                int x = Rng.RangeInt(RimCellsSafe, GW - 1 - RimCellsSafe), y = Rng.RangeInt(RimCellsSafe, GH - 1 - RimCellsSafe);
                int i = y * GW + x;
                if (Terrain.Height[i] <= 2 || Terrain.Slope[i] > 0.15f || Water.Surf[i] > 5) continue;   // 陆地、平、不在水里
                if (Towns.Exists(t => Math.Abs(t.X - x) + Math.Abs(t.Y - y) < GW / 6)) continue;
                Towns.Add(new Town { X = x, Y = y, Name = names[Towns.Count] });
            }
        }
        const int RimCellsSafe = Land.RimCellsMax + 5;
```

`Absorb`、`Deposit`、`At`、`Total` 保持不变（它们操作 `Field`，即地上灵气）。

改 `Tests/Sim/TH.cs`：

```csharp
    public static WorldSim Sim(int seed = 5) { var f = new WorldField { Seed = seed }; f.Init(); var s = new WorldSim(f); s.InitFertility(); return s; }
    public static double FieldSum(WorldSim s) { double t = 0; foreach (var arr in s.Field.Field) foreach (var v in arr) t += v; foreach (var arr in s.Field.Under) foreach (var v in arr) t += v; return t; }
    // 某属性地上灵气最浓的陆地格（不一定是灵脉）
    public static (float x, float y) VeinOf(WorldSim s, Element e)
    {
        var f = s.Field.Field[(int)e]; int best = -1;
        for (int i = 0; i < f.Length; i++) if (s.Field.Terrain.Height[i] > 0 && (best < 0 || f[i] > f[best])) best = i;
        return (best % WorldField.GW + 0.5f, best / WorldField.GW + 0.5f);
    }
```

改 `Tests/Sim/SurviveTests.cs` 第 47 行：删掉 `s.Field.Decay = 0; foreach (var v in s.Field.Veins) v.Out = 0;   // 只剩扩散：天地本身守恒`（世界本身已闭合守恒）。

全仓库 `v.Out` → `v.Seep`（`QiFx.cs`、`WorldSim.cs`、`WorldSim.Items.cs` 等）。

- [ ] **Step 4：跑全部测试**。守恒测试会用新的 `FieldSum`（含地下）。凡是旧测试假设「灵脉附近灵气很浓、一个月就能吸满」的，改用 `TH.VeinOf` 找到的格子，并把期望改成「比平均浓」。全部通过。
- [ ] **Step 5：3D 编译 0/0**（`QiFx` 等只是 `Out` → `Seep`）。
- [ ] **Step 6：提交** `git commit -am "qi: closed above/below cycle + universal affinity; veins derived"`

---

### Task 7：远处粗算（区块活跃度）

**Files:**
- Modify: `Assets/Scripts/Rules/WorldField.cs`、`Assets/Scripts/Sim/WorldSim.cs`
- Test: `Tests/Sim/WorldGenTests.cs`

规则：活跃区块每月算上下交换；不活跃区块每 `CoarseEvery = 3` 个月算一次、步长 3。水、扩散仍全图每月算（便宜且跨区块）。

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("远处粗算：守恒不变；与全细算的分布接近", () =>
        {
            var a = new WorldField { Seed = 13 }; a.Init();
            var b = new WorldField { Seed = 13 }; b.Init();
            b.SetAllActive(true);
            a.SetAllActive(false); a.MarkActive(WorldField.GW / 2, WorldField.GH / 2);
            double ta = 0, tb = 0;
            for (int m = 0; m < 36; m++) { a.Step(); b.Step(); }
            for (int e = 0; e < 5; e++) { ta += a.Field[e].Sum(v => (double)v) + a.Under[e].Sum(v => (double)v); tb += b.Field[e].Sum(v => (double)v) + b.Under[e].Sum(v => (double)v); }
            T.Near(tb, ta, tb * 1e-5, "两种算法总量一致");
            double diff = 0, mag = 0;
            for (int i = 0; i < a.Field[0].Length; i++) { diff += Math.Abs(a.Field[0][i] - b.Field[0][i]); mag += b.Field[0][i]; }
            T.True(diff / mag < 0.05, $"分布差异 {diff / mag:P1}");
        });
```

- [ ] **Step 2：确认失败**。
- [ ] **Step 3：实现**（加进 `WorldField`）

```csharp
        public const int CoarseEvery = 3;
        bool[] _active;
        void InitActive() { _active = new bool[CW * CH]; }
        public void SetAllActive(bool on) { for (int k = 0; k < _active.Length; k++) _active[k] = on; }
        public void MarkActive(int x, int y) { if (x >= 0 && y >= 0 && x < GW && y < GH) _active[ChunkOf(x, y)] = true; }
        public void ClearActive() => SetAllActive(false);
        // 这一格这个月算几步：活跃 1；不活跃的每 CoarseEvery 个月算一次、步长 CoarseEvery；其余 0
        int StepsFor(int i)
        {
            if (_active[ChunkOf(i % GW, i / GW)]) return 1;
            return (Tick % CoarseEvery) == CoarseEvery - 1 ? CoarseEvery : 0;
        }
```

`SpinUp` 里先 `SetAllActive(true)`，结束后 `SetAllActive(false)`。

`WorldSim` 每月开头（调用 `Field.Step()` 之前）：

```csharp
            Field.ClearActive();
            foreach (var a in Agents) if (a.Alive) Field.MarkActive((int)a.X, (int)a.Y);
            foreach (var c in Crops) if (!c.Gone) Field.MarkActive(c.X, c.Y);
```

- [ ] **Step 4：跑全部测试** → 通过。
- [ ] **Step 5：提交** `git commit -am "world: coarse stepping for inactive chunks"`

---

### Task 8：现有模拟迁移到新地形

**Files:**
- Modify: `Assets/Scripts/Sim/WorldSim.Food.cs`、`WorldSim.cs`、`WorldSim.Items.cs`、`WorldSim.Survive.cs`、`WorldSim.Crafts.cs`
- Test: 现有测试全过；新增 1 个

- [ ] **Step 1：写失败测试**

```csharp
        T.Case("迁移：开局的人都在陆地上；海和湖上地力为 0；年景来自气候起伏", () =>
        {
            var s = TH.Sim(); s.Init();
            T.True(s.Agents.All(a => s.Field.Terrain.Height[(int)a.Y * WorldField.GW + (int)a.X] > 0), "都在陆地上");
            for (int i = 0; i < s.Fertility.Length; i++) if (s.Field.Terrain.Height[i] <= 0) T.True(s.FertBase[i] == 0, "海里没有地力");
            T.True(s.Weather.Min() >= WorldSim.WeatherMin && s.Weather.Max() <= WorldSim.WeatherMax, "年景在范围内");
        });
```

- [ ] **Step 2：确认失败**（目前人可能落在海里，地力也不看地形）。
- [ ] **Step 3：实现**
  - `InitFertility()`：

```csharp
        public void InitFertility()
        {
            var t = Field.Terrain; var c = Field.Climate;
            for (int i = 0; i < Fertility.Length; i++)
            {
                if (t.Height[i] <= 0 || Field.Water.Surf[i] > 50) { FertBase[i] = Fertility[i] = 0; continue; }
                float soil = t.Soil[i] / 3f, wet = Math.Clamp(c.AnnualRain[i] / 1200f, 0, 1);
                FertBase[i] = Fertility[i] = Math.Clamp(0.2f + 0.5f * soil + 0.3f * wet - 0.3f * Math.Max(0, t.Slope[i] - 0.2f), 0, 1);
            }
            RollWeather();
            InitWild();
        }
```

  - `RollWeather()` 改成读气候起伏（不再自己掷随机数）：

```csharp
        void RollWeather()
        {
            for (int i = 0; i < Weather.Length; i++)
                Weather[i] = Math.Clamp(1 + 0.25f * Field.Climate.YearAnomaly(Year, i % WorldField.GW, i / WorldField.GW), WeatherMin, WeatherMax);
        }
```

  - `NoiseLayer` 若只剩地力在用，删掉；仍有别处用就保留。
  - `InitAgents()`：落点围着 `Field.Towns`；落到海、湖或山坡上就重掷（最多 50 次），仍不行就落在镇中心。
  - 所有「找个随机格子」的代码（灵药、矿的生成，`WorldSim.cs` 里游走选点）：跳过 `Terrain.Height <= 0` 的格子。
- [ ] **Step 4：跑全部测试** → 通过。
- [ ] **Step 5：3D 编译 0/0**。
- [ ] **Step 6：提交** `git commit -am "sim: migrate food/agents onto generated terrain"`

---

### Task 9：大世界基准与 pace

**Files:**
- Modify: `Tests/Sim/Bench.cs`、`Tests/Sim/Pace.cs`、`Tests/Sim/T.cs`

- [ ] **Step 1**：`T.cs` 的 `Main` 开头加：参数里有 `big` 就 `WorldField.Configure(1000, 1000)`，否则 `WorldField.Configure(200, 120)`。`run.sh pace` 与 `run.sh bench` 的调用都传 `big`（在 `Pace.Run`、`Bench.Run` 入口前判断）。
- [ ] **Step 2**：`Bench.cs` 加一项「天地一年」：

```csharp
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var f = new WorldField { Seed = 7 }; f.Init();
        Console.WriteLine($"开天（生成 + 空跑）{sw.Elapsed.TotalSeconds:F1} 秒");
        sw.Restart(); for (int m = 0; m < 12; m++) f.Step();
        Console.WriteLine($"10 km 天地一年 {sw.Elapsed.TotalSeconds:F2} 秒（目标 ≤ 3 秒）");
```

- [ ] **Step 3**：Run `bash Tests/Sim/run.sh bench big`。Expected：天地一年 ≤ 3 秒；开天 ≤ 60 秒。超了就按热点优化：`YearAnomaly` 改成每年正月递推存数组；`RefreshAffinity` 改成只对活跃区块每月刷、其余随粗算步长刷；`Water.Step` 第 1 段并行。
- [ ] **Step 4**：Run `bash Tests/Sim/run.sh pace big`，确认能跑完 100 年不报错（人口数字只记录，不调）。
- [ ] **Step 5：提交** `git commit -am "bench: 10km world"`

---

### Task 10：生成结果可视化（给人看，不进游戏）

**Files:**
- Create: `Tests/Sim/MapDump.cs`

- [ ] **Step 1**：`run.sh map big` 输出 `/tmp/xx_map/height.ppm`、`rain.ppm`、`water.ppm`、`qi_<e>.ppm`（PPM 是纯文本头 + 字节，不需要任何库）：

```csharp
using System; using System.IO; using Xianxia.Rules;
public static class MapDump
{
    public static void Run()
    {
        var f = new WorldField { Seed = 7 }; f.Init();
        Directory.CreateDirectory("/tmp/xx_map");
        Dump("height", i => f.Terrain.Height[i] < 0 ? (0, 40, 120) : Gray(f.Terrain.Height[i] / 1500f));
        Dump("rain", i => Gray(f.Climate.AnnualRain[i] / 2000f));
        Dump("water", i => f.Water.Surf[i] > 5 ? (40, 90, 220) : Gray(f.Terrain.Height[i] / 1500f));
        for (int e = 0; e < 5; e++) { int ee = e; float mx = 0; foreach (var v in f.Field[e]) mx = Math.Max(mx, v); Dump("qi_" + e, i => Gray(f.Field[ee][i] / mx)); }
        Console.WriteLine("写到 /tmp/xx_map/");
    }
    static (int, int, int) Gray(float v) { int g = (int)(Math.Clamp(v, 0, 1) * 255); return (g, g, g); }
    static void Dump(string name, Func<int, (int r, int g, int b)> px)
    {
        int W = WorldField.GW, H = WorldField.GH;
        using var s = File.Create($"/tmp/xx_map/{name}.ppm");
        var head = System.Text.Encoding.ASCII.GetBytes($"P6 {W} {H} 255\n"); s.Write(head, 0, head.Length);
        for (int y = H - 1; y >= 0; y--) for (int x = 0; x < W; x++) { var (r, g, b) = px(y * W + x); s.WriteByte((byte)r); s.WriteByte((byte)g); s.WriteByte((byte)b); }
    }
}
```

- [ ] **Step 2**：`T.cs` 加 `if (args[0] == "map") { MapDump.Run(); return 0; }`。
- [ ] **Step 3**：Run `bash Tests/Sim/run.sh map big`，用 `sips -s format png /tmp/xx_map/height.ppm --out /tmp/xx_map/height.png` 转 PNG，读图检查：北、东、西是山，南边是海，有河从山里流到海，雨影明显。不对就调 Terrain/Climate 参数（不改测试）。
- [ ] **Step 4：提交** `git commit -am "tools: map dump"`

---

### Task 11：Unity 按区块加载地形与水面

**Files:**
- Create: `Assets/Scripts/Game/TerrainStreamer.cs`
- Modify: `Assets/Scripts/Game/WorldRuntime.cs`、`QiFx.cs`、`GameUI.cs`
- 离线编译：`bash /tmp/xx_main_build/build.sh ed`（mk.py 的源文件列表要加 `TerrainStreamer.cs`；它按目录收文件的话不用改）

做法：
- 不再用场景里的 `Terrain.activeTerrain`。`WorldRuntime.Start()` 里 `WorldField.Configure(1000, 1000)` 后再 `Init()`。
- `TerrainStreamer`：以玩家所在区块为中心——
  - 3 × 3 区块：每块一个 `Mesh`，顶点间距 2.5 m（65 × 65 顶点），高度用 `WorldField` 地势双线性插值；
  - 外圈 7 × 7 里其余区块：顶点间距 10 m（17 × 17）；
  - 远景：整张世界一张粗网格（每 40 m 一个顶点，按 4 块拼，每块 ≤ 65k 顶点），垂直下沉 0.5 m 防止与近景穿插；
  - 玩家跨区块时增量增删（对象池复用），每帧最多建 2 块，避免卡顿；
  - 每块加 `MeshCollider`（只近 3 × 3）。
- 水面：近 3 × 3 区块里 `Water.Surf[i] > 5` 的格子生成一张水面网格，高度 = 地势 + 水深；海用一张大平面在 y = 0。
- `WorldRuntime.GroundY(x, z)` 改成取模拟层地势的双线性插值（不依赖 Unity 地形），人物、法宝、标记全用它。
- 地表着色：顶点色按高度（低处草绿、高处岩灰、更高积雪白）、按坡度（陡处岩灰）；材质沿用项目里的国风卡通 Shader（`Assets/Shaders/Guofeng` 下的地面材质），找不到就用 URP Lit 并在日志里提示。
- 旧的 `World/WorldGen.cs`（网页原型噪声）不再被运行时调用；保留文件，只在编辑器菜单里用，暂不删。
- 灵脉可视化（`QiFx.InitVeins`）用 `v.Seep` 替代 `v.Out`。

- [ ] **Step 1**：写 `TerrainStreamer.cs`（`MonoBehaviour`，`Init(WorldField f)`、`Update()` 里按玩家位置增量加载）。
- [ ] **Step 2**：改 `WorldRuntime`：`GroundY` 走模拟层；`Start()` 里加 `gameObject.AddComponent<TerrainStreamer>().Init(Field)`；玩家出生点放到第一个镇。
- [ ] **Step 3**：3D 编译 `rt errors: 0 / ed errors: 0`。
- [ ] **Step 4：提交** `git commit -am "3d: chunked terrain streaming"`

> 3D 的运行效果在全部做完后由用户在 Unity 里测试（用户定：先做完再测），本任务只保证编译通过、逻辑自洽。

---

### Task 12：收尾

- [ ] **Step 1**：全部测试 `bash Tests/Sim/run.sh` → `全部通过（N）`；`bash Tests/Sim/run.sh bench big` 达标；3D 编译 0/0。
- [ ] **Step 2**：守恒探针 `/tmp/xx_probe` 若引用了 `Decay`/`Out`，同步改掉再跑一次。
- [ ] **Step 3**：拷回项目：

```bash
P=~/Documents/projects/xianxia-world/XianxiaUnity; M=/tmp/xx_par/main
rsync -a --exclude .git $M/Assets/Scripts/ $P/Assets/Scripts/
rsync -a $M/Tests/ $P/Tests/
cp $M/EditorPatched/Assets/Editor/DevProbe.cs $P/Assets/Editor/DevProbe.cs
cd $P && bash Tests/Sim/run.sh && bash /tmp/xx_proj_build/build.sh ed
```

新建的 `.cs` 文件不带 `.meta`，Unity 打开时会自动生成，不要手写 meta。

- [ ] **Step 4**：向用户报告（中文）：地图图片（`/tmp/xx_map/*.png` 复制到项目 `docs/` 下给用户看）、基准数字、测试数、哪些参数是起调值。

---

## 自查记录

- 设计 1.1/1.2（尺寸、区块、按坐标接口）→ Task 1；稠密数组 + 区块作活跃与加载单位（细格稀疏存储属 1b-2）。
- 1.3 远处粗算 → Task 7。
- 2 地形地质、南海、三面山、断层、岩层亲近 → Task 3。
- 3 水（降雨、下渗、汇流、湖、蒸发、泉、改道、海、开局空跑）→ Task 5、Task 6 的 `SpinUp`。
- 4 气候（直减、风、雨影、年际起伏、日照）→ Task 4；取代随机年景 → Task 8。
- 5 灵气（分别守恒、万物亲近、上冒下沉、灵脉派生、抽干回满、删凭空涌出衰减）→ Task 6。
- 6 3D → Task 11。
- 7 现有代码影响 → Task 1、6、8、11。
- 8 测试 1–7 → Task 2–9（性能目标定为 10 km 天地一年 ≤ 3 秒，开天 ≤ 60 秒）。
- 局部改道：计划里 `Reroute()` 是全图重算（1000 × 1000 一次约零点几秒，只在挖、堆时调用）；1b-2 若挖地频繁再改成局部。
