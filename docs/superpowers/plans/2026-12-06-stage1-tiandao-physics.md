# 阶段 1：天道改造 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把世界的修炼物理换成「窍穴亲近 + 身体开发 + 灵气是可调度资源」，并补上神识、灵物、饮食、生育遗传、地上的东西、倒地、知识玉简、心魔誓这些天道物理函数；全部有无头单元测试，Unity 工程能编译。

**Architecture:** 规则层（`Assets/Scripts/Rules`）放纯物理公式，模拟层（`Assets/Scripts/Sim`，`WorldSim` 的 partial 文件）放作用在人和天地上的物理函数。本阶段**只写「做了会怎样」**，不写「人什么时候做什么」（阶段 3）。现有剧本式 NPC 行为照旧在跑；它们不吃饭、不生育、不开发身体，世界会失衡，这在预期之内。3D 层（`Assets/Scripts/Game`、`Player`、`Editor`）只改到能编译，内视按设计稿 1.9 显示。

**Tech Stack:** Unity 6000.6.12f1（URP），C# 9；无头测试用 Unity 自带 dotnet + Roslyn csc（`Tests/Sim/run.sh`）。

**上位文档：** `docs/superpowers/specs/2026-12-06-stage1-tiandao-physics-design.md`（下文简称「设计稿」）。

---

## 0. 约定

### 0.1 目录与命令（都在 `XianxiaUnity/` 下执行）

- 无头测试（编译 Rules + Sim + Tests/Sim 并运行全部用例）：
  ```bash
  cd ~/Documents/projects/xianxia-world/XianxiaUnity && Tests/Sim/run.sh
  ```
  全过时末行输出 `全部通过（N）`；有失败时输出 `FAIL  用例名：原因` 和 `k / N 失败`。
- Unity 运行时程序集离线编译（3D 层改完后用；rsp 由 Unity 生成在 `/tmp/xx_csc.rsp`，编辑器程序集是 `/tmp/xx_csc_ed.rsp`）：
  ```bash
  E=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk; C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1); $E/dotnet $C @/tmp/xx_csc.rsp > /tmp/xx_build.log 2>&1; grep -c "error CS" /tmp/xx_build.log
  ```
  期望输出 `0`。编辑器程序集把 `xx_csc.rsp` 换成 `xx_csc_ed.rsp` 再跑一次。如果 `/tmp` 里的 rsp 已被清掉：让用户切到 Unity 窗口触发一次编译，用 `Library/Bee/artifacts/` 下最新的 `Assembly-CSharp.rsp` / `Assembly-CSharp-Editor.rsp` 代替。
- 工程不是 git 仓库：每个任务末尾的「检查点」就是「无头测试全过」，不提交。

### 0.2 测试写法

- 测试类放 `Tests/Sim/*.cs`，提供 `public static void Register()`，里面用 `T.Case("名字", () => { ... })` 登记用例。
- 断言只用：`T.True(cond, msg)`、`T.Eq(want, got, msg)`、`T.Near(want, got, eps, msg)`。
- 共用的测试工具放新文件 `Tests/Sim/TH.cs`（任务 3 创建）。

### 0.3 本计划替设计稿定下的物理细节（用户 2026-12-06 认可）

1. **倒地与身死**：肉身打到 0 以下就倒地；一下把肉身打到 −0.5 × 肉身上限及以下，当场身死。补不补刀是赢家的选择，阶段 3 之前沿用现有的杀意掷骰（代码里标注「阶段 3 换成决策」）。
2. **东西沾染灵气**：草木、谷果、矿石的灵气趋向平衡含量 = 浓缩倍数 S × 属性亲和 × 所在格该属性浓度 × 质量；少了就从场里吸，多了就散回场里，每月走差额的 k 倍。所以离开灵气浓的地方，灵物会慢慢减效。药种表里每种药的灵气配比当作它的属性亲和；矿料用炼器表里的 `Aff`；谷果五属性亲和都是 1。被人带在身上的灵物同样按此人所在的格交换。丹药、法宝、玉简不参与。
3. **丹炉守恒**：炉内物理不动。出炉时按药材实际所含灵气对丹药做比例折算，剩下的灵气全部散回当地；弃炉、炸炉时，药材所含灵气全部散回当地。炸炉反震 15% 的灵气也散回当地，不再凭空消失。
4. **炼器**：耗掉的矿料，所含灵气散回当地。
5. **野生草木**：一格最多一株；每个生长月（1–6 月），空格以「地力 × 0.003」的概率长出一株，药种随机；每株每月以 1/(60×12) 的概率枯死，所含灵气散回当地；质量 M（份）= min(4, 0.5 + 0.15 × 年份)。
6. **玉简**：每写一枚耗一份「灵玉」（`lingyu`）矿料，矿料所含灵气散回当地。
7. **神识强度** = 40 + 6 × √(已开窍穴容量合计) + 20 × 肉身浓度 ρ；没有已开窍穴的人为 0。

### 0.4 其余起调值（设计稿第 10 节之外、本计划用到的）

| 名字 | 值 | 用处 |
|---|---|---|
| `BodyMass` | 60 | 肉身浓度 ρ = 肉身所含灵气 `Body` / 60 |
| ρ₁ / ρ₂ | 2 / 6 | 结丹、结婴成功率到顶时的肉身浓度 |
| `DanLoss` | 0.10 | 凝丹时散失的比例 |
| `InductK` | 0.05 | 引气入体：每月从脚下灌进未开亲近窍穴 = 该属性浓度 × 0.05 |
| `Reach` | 1.5 格 | 捡、给、拿、喂、传授、同房的距离（一格之内，含斜角） |
| `EyeRange` | 12 格 | 眼睛看得见的距离 |
| `GatherMax` | 成人 90 斤/月，孩童 45 | 一个月最多采多少 |
| `WildCap` | 谷 120、果 80 斤/格 | 野生储量上限 = 地力 × 它 |
| `GrowR` | 0.5/月 | 野生植物春夏按 logistic 生长 |
| `SeedIn` | 0.002 | 每月从周边飘来的种子，占上限的比例（采光了也能慢慢长回来） |
| 浓缩 S / 交换 k | 草木 3（每份）/ 0.04；谷果 0.02（每斤）/ 0.02；矿 2（每份）/ 0.01 | 0.3 第 2 条；灵脉旁一株四份的老药约含 3×4×浓度，一百斤灵谷约含 2×浓度 |
| 胎儿夭折 | 无 | 本阶段不设 |

---

## 1. 文件结构

| 文件 | 职责 | 任务 |
|---|---|---|
| `Assets/Scripts/Rules/Meridians.cs` | 经脉图；窍穴出生掷法与遗传；按容量的灵根串与吸纳效率；冲穴路线（路途散失 + 五行转化） | 1 |
| `Assets/Scripts/Rules/WuXing.cs`（`LingGen`） | 由已开窍穴数 + 效率构造；`Efficiency` 就是吸纳效率 | 2 |
| `Assets/Scripts/Rules/Alchemy.cs` | `Furnace.Take` 用真实吸纳效率 | 2 |
| `Assets/Scripts/Rules/Duel.cs` | 斗法结局加「倒地」 | 12 |
| `Assets/Scripts/Sim/Agent.cs` | 人的数据：窍穴三件套、五份灵气存量、肉身、生理、誓言、玉简；兼容只读属性 | 3、6、8、9、10、11、13、14 |
| `Assets/Scripts/Sim/WorldSim.cs` | 出生、开天人口、每月推进、吸纳、死亡 | 3、7、8、9、10、11、13、14 |
| `Assets/Scripts/Sim/WorldSim.Xue.cs` | 引气入体、冲穴、引导、开穴、拓宽 | 3、4 |
| `Assets/Scripts/Sim/WorldSim.Body.cs`（新） | 灵气进出的工具函数、淬体、凝丹、冲关、饥饱、吃、喂、同房、怀孕、分娩 | 3、4、5、9、10 |
| `Assets/Scripts/Sim/WorldSim.Sense.cs`（新） | 眼睛看、神识探查 | 6 |
| `Assets/Scripts/Sim/WorldSim.Spirit.cs`（新） | 万物沾染灵气；世界里所有物件所含灵气合计 | 7、8、11 |
| `Assets/Scripts/Sim/WorldSim.Food.cs`（新） | 地力、四季、野生谷果、采集、种植、腐坏 | 7、8 |
| `Assets/Scripts/Sim/WorldSim.Ground.cs`（新） | 地上的东西：放、捡、给、拿；身上所有东西落地；倒地 | 11、13、14 |
| `Assets/Scripts/Sim/WorldSim.Knowledge.cs`（新） | 口授、玉简写读 | 13、14 |
| `Assets/Scripts/Sim/WorldSim.Oath.cs`（新） | 立誓、违誓判定、到期检查 | 14 |
| `Assets/Scripts/Sim/WorldSim.Items.cs` | 灵草改为野生草木物理；去掉 `HerbValueFor`、`DeathItems` | 3、7、11 |
| `Assets/Scripts/Sim/WorldSim.Combat.cs` | 斗法三种结局；删 `DeathKnowledge`、`TeachTechs` | 3、10、11、12、13 |
| `Assets/Scripts/Sim/WorldSim.Crafts.cs` | 丹炉守恒、炼器耗矿散灵；删 `TeachRecipes`、`TeachDesigns` | 3、7、13 |
| `Assets/Scripts/Sim/WorldSim.Social.cs` | 跟着改：`InnateEff`→`InnateCap`；斗法后倒地；删「输了必逃」 | 3、12、14 |
| `Tests/Sim/*.cs` | 见各任务 | 全部 |
| `Assets/Scripts/Game/*`、`Player/QiCultivator.cs`、`Editor/DevProbe.cs`、`DevTools/AutoPlaytest.cs` | 改到能编译；灵力池 = 体内五份存量；内视按设计稿 1.9 | 15 |

任务 3 是一次性的数据迁移：删掉旧字段会让模拟层多处同时编译不过，所以必须在同一个任务里改完，不然无头测试跑不起来。其余任务都是在能编译、测试全过的基础上加功能。

---
## 任务 1：经脉规则——窍穴亲近、遗传、按容量的灵根、冲穴路线

**Files:**
- Modify: `Assets/Scripts/Rules/Meridians.cs`（整文件替换）
- Test: `Tests/Sim/MeridianTests.cs`（整文件替换）

注意：本任务改完后 `Sim/` 里还有地方调用旧的 `Layout` / `RelFactor` / `PickRoute` / 旧 `Openable`，无头测试**编译不过是预期的**。任务 3 把模拟层改完后才能整体跑。本任务只能先确认规则层自己能编译。

- [ ] **Step 1：写测试（整文件替换 `Tests/Sim/MeridianTests.cs`）**

```csharp
// 经脉规则测试：图、出生掷法、遗传、按容量的灵根串与效率、五行转化损耗、可冲、冲穴路线
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class MeridianTests
{
    static ulong M(params int[] idx) { ulong m = 0; foreach (var i in idx) m |= 1UL << i; return m; }
    static int[] None() => Enumerable.Repeat(-1, Meridians.N).ToArray();
    static Func<double> Rng(int seed) { var r = new Random(seed); return () => r.NextDouble(); }

    public static void Register()
    {
        T.Case("经脉图：36 穴 40 条边、无重复、邻接对称、全连通", () =>
        {
            T.Eq(36, Meridians.Names.Length, "穴名数");
            T.Eq(40, Meridians.Edges.Length, "边数");
            T.Eq(40, Meridians.Edges.Select(e => (Math.Min(e.a, e.b), Math.Max(e.a, e.b))).Distinct().Count(), "不重复的边");
            for (int i = 0; i < 36; i++) foreach (var j in Meridians.Adj[i]) T.True(Meridians.Adj[j].Contains(i), $"{i}-{j} 不对称");
            var seen = new bool[36]; var st = new Stack<int>(); st.Push(0); seen[0] = true; int n = 0;
            while (st.Count > 0) { int i = st.Pop(); n++; foreach (var j in Meridians.Adj[i]) if (!seen[j]) { seen[j] = true; st.Push(j); } }
            T.Eq(36, n, "从任一穴可达全部");
        });
        T.Case("第一代掷法：约八成多凡人；修士平均十一二个亲近窍穴；容量中位数约 8", () =>
        {
            var rng = Rng(1); int mortal = 0; var counts = new List<int>(); var caps = new List<float>();
            for (int k = 0; k < 10000; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.RollFirst(el, c0, rng);
                int n = Meridians.Affine(el);
                for (int i = 0; i < 36; i++) { T.True((el[i] >= 0) == (c0[i] > 0), "亲近才有容量"); if (el[i] >= 0) caps.Add(c0[i]); }
                if (n == 0) mortal++; else counts.Add(n);
            }
            T.True(mortal > 7800 && mortal < 8800, $"凡人 {mortal} / 10000");
            T.True(counts.Average() > 10 && counts.Average() < 14, $"修士平均亲近窍穴 {counts.Average():F1}");
            caps.Sort();
            T.True(caps[caps.Count / 2] > 7 && caps[caps.Count / 2] < 9, $"容量中位数 {caps[caps.Count / 2]:F1}");
        });
        T.Case("遗传：凡人父母生凡人；照搬父母为主，重掷的约占 μ×亲近比例", () =>
        {
            var rng = Rng(2);
            var none = None(); var zero = new float[36];
            for (int k = 0; k < 200; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.Inherit(none, zero, none, zero, el, c0, rng);
                T.Eq(0, Meridians.Affine(el), "凡人之子");
            }
            var wood = Enumerable.Repeat(1, 36).ToArray(); var ten = Enumerable.Repeat(10f, 36).ToArray();
            int rolled = 0, total = 0;
            for (int k = 0; k < 3000; k++)
            {
                var el = new int[36]; var c0 = new float[36];
                Meridians.Inherit(wood, ten, none, zero, el, c0, rng);
                for (int i = 0; i < 36; i++)
                {
                    total++;
                    T.True(el[i] == -1 || el[i] == 1, "属性只能来自父母");
                    if (el[i] == 1 && (c0[i] < 9 - 1e-3 || c0[i] > 11 + 1e-3)) rolled++;   // 不在父亲容量 ±10% 内 = 重掷来的
                }
            }
            double share = rolled / (double)total;   // 期望 ≈ μ × 0.5 × P(重掷容量落在 9–11 之外) ≈ 0.009
            T.True(share > 0.004 && share < 0.016, $"重掷比例 {share:F4}");
        });
        T.Case("灵根串按容量算：一串容量 150 效率为 1；拆成两串更低；不亲近的不算", () =>
        {
            var el = None(); var cap = new float[36];
            el[10] = 1; el[11] = 1; el[13] = 1; cap[10] = 50; cap[11] = 50; cap[13] = 50;
            var eff = new float[5];
            Meridians.Efficiency(el, M(10, 11, 13), cap, eff);
            T.Near(1, eff[1], 1e-5, "一串 150");
            Meridians.Efficiency(el, M(10, 13), cap, eff);   // 11 没开：10 和 13 不相连
            T.Near(2 * Math.Pow(50 / 150.0, 1.3), eff[1], 1e-5, "两串各 50");
            var ch = Meridians.Chains(el, M(10, 11, 13), null, cap);
            T.Eq(1, ch.Count, "一串"); T.Eq(3, ch[0].len, "长度"); T.Near(150, ch[0].cap, 1e-4, "容量合计");
            cap[10] = 100; Meridians.Efficiency(el, M(10, 11, 13), cap, eff);
            T.True(eff[1] > 1.3, "拓宽（容量变大）效率超线性变高");
        });
        T.Case("五行转化损耗：同 0、生 10%、被生 25%、克与被克 45%", () =>
        {
            T.Near(0, Meridians.ConvLoss(1, 1), 1e-6, "同");
            T.Near(0.10, Meridians.ConvLoss(1, 3), 1e-6, "木生火");
            T.Near(0.25, Meridians.ConvLoss(3, 1), 1e-6, "火被木生");
            T.Near(0.45, Meridians.ConvLoss(1, 4), 1e-6, "木克土");
            T.Near(0.45, Meridians.ConvLoss(4, 1), 1e-6, "土被木克");
        });
        T.Case("可冲：必须是未开的亲近窍穴，且身上已开过窍", () =>
        {
            var el = None(); el[10] = 1; el[11] = 2;
            T.True(!Meridians.Openable(el, 0, 11), "一窍未开：冲不得（只能引气入体）");
            T.True(Meridians.Openable(el, M(10), 11), "亲近、未开");
            T.True(!Meridians.Openable(el, M(10), 12), "不亲近");
            T.True(!Meridians.Openable(el, M(10, 11), 11), "已开");
        });
        T.Case("冲穴路线：路过未开的窍穴每个散 10%，再按五行转化", () =>
        {
            var el = None(); el[10] = 1; el[13] = 1;   // 10-11-13，11 不亲近
            var r = Meridians.BestRoute(el, M(10), 13);
            T.Eq(10, r.Src, "起点"); T.Eq(1, r.Hops, "路过一个"); T.Near(0.9, r.Keep, 1e-5, "同属性");
            el[13] = 3;   // 木生火
            T.Near(0.81, Meridians.BestRoute(el, M(10), 13).Keep, 1e-5, "路过一个再相生");
            el[11] = 1;
            T.Near(1, Meridians.BestRoute(el, M(10), 11).Keep, 1e-5, "相邻同属性：不损");
            T.Eq(-1, Meridians.BestRoute(el, 0, 11).Src, "没有已开的窍穴：无路");
        });
    }
}
```

- [ ] **Step 2：整文件替换 `Assets/Scripts/Rules/Meridians.cs`**

```csharp
// 经脉：36 个窍穴、40 条经脉
//   窍穴亲近：每个窍穴有概率天生与某属性灵气亲近，亲近的才能引入、存储灵气，容量各不相同；一个都没有就是凡人
//   灵根串：同属性、已开、经脉直连的一串窍穴；吸纳效率 = Σ 每串 (串容量合计 / C0)^1.3
//   冲穴：从已开窍穴沿经脉推灵气到未开的亲近窍穴；路过未开窍穴每个散失 10%，再按五行转化损耗
// 纯 C#，不依赖 Unity；玩家和 NPC 同一套
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public static class Meridians
    {
        public const int N = 36;
        public const int Qihai = 10;                       // 气海（内视画丹田位置用）
        public const ulong All = (1UL << N) - 1;
        // 物理参数（起调值，阶段 4 开天时再调）
        public const float C0 = 150f, ChainPow = 1.3f;     // 一条容量合计 150 的灵根效率为 1
        public const float CapMedian = 8f, CapSigma = 0.6f;// 天生容量：对数正态
        public const float Mu = 0.02f, Jitter = 0.10f;     // 遗传：变异概率、照搬时的浮动
        public const float HopLoss = 0.10f;                // 冲穴：每路过一个未开窍穴散失的比例

        public static readonly string[] Names =
        {
            "百会", "印堂", "玉枕", "天突", "大椎", "膻中", "夹脊", "中脘", "命门", "神阙", "气海", "关元", "尾闾", "会阴",
            "左肩井", "左极泉", "左曲池", "左内关", "左劳宫", "右肩井", "右极泉", "右曲池", "右内关", "右劳宫",
            "左环跳", "左风市", "左犊鼻", "左足三里", "左三阴交", "左涌泉", "右环跳", "右风市", "右犊鼻", "右足三里", "右三阴交", "右涌泉",
        };

        // 经脉（a → b 也是周天流光的方向）：小周天环 + 双臂 + 双腿，四肢各有两个接入点
        public static readonly (int a, int b)[] Edges =
        {
            (10, 11), (11, 13), (13, 12), (12, 8), (8, 6), (6, 4), (4, 2), (2, 0), (0, 1), (1, 3), (3, 5), (5, 7), (7, 9), (9, 10),
            (4, 14), (14, 15), (15, 16), (16, 17), (17, 18), (5, 15),
            (4, 19), (19, 20), (20, 21), (21, 22), (22, 23), (5, 20),
            (13, 24), (24, 25), (25, 26), (26, 27), (27, 28), (28, 29), (12, 24),
            (13, 30), (30, 31), (31, 32), (32, 33), (33, 34), (34, 35), (12, 30),
        };
        public static readonly int[][] Adj = BuildAdj();

        static int[][] BuildAdj()
        {
            var l = new List<int>[N];
            for (int i = 0; i < N; i++) l[i] = new List<int>();
            foreach (var (a, b) in Edges) { l[a].Add(b); l[b].Add(a); }
            var r = new int[N][];
            for (int i = 0; i < N; i++) r[i] = l[i].ToArray();
            return r;
        }

        public static bool Has(ulong mask, int i) => (mask >> i & 1UL) != 0;
        public static int Count(ulong mask) { int n = 0; while (mask != 0) { mask &= mask - 1; n++; } return n; }
        public static int Affine(int[] elem) { int n = 0; foreach (var e in elem) if (e >= 0) n++; return n; }

        // ---------- 出生 ----------
        // 天生容量：对数正态（多数小、少数大）
        public static float RollCap(Func<double> rng)
        {
            double u1 = Math.Max(1e-12, rng()), u2 = rng();
            double g = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
            return (float)(CapMedian * Math.Exp(CapSigma * g));
        }
        static int PickW(double[] w, Func<double> rng)
        {
            double s = 0; foreach (var x in w) s += x;
            double r = rng() * s;
            for (int e = 0; e < w.Length; e++) { r -= w[e]; if (r < 0) return e; }
            return w.Length - 1;
        }

        // 开天第一批人（初始条件）：先按人掷亲近倾向 t（八成人为 0，其余 5%–60%）和属性偏向，再逐穴掷
        public static void RollFirst(int[] elem, float[] cap0, Func<double> rng)
        {
            float t = rng() < 0.8 ? 0 : 0.05f + 0.55f * (float)rng();
            var w = new double[5];
            for (int e = 0; e < 5; e++) w[e] = Math.Pow(rng(), 3);
            for (int i = 0; i < N; i++)
            {
                if (t > 0 && rng() < t) { elem[i] = PickW(w, rng); cap0[i] = RollCap(rng); }
                else { elem[i] = -1; cap0[i] = 0; }
            }
        }

        // 遗传：每穴以 μ 变异（按父母亲近窍穴比例的平均值重掷，属性按父母的亲近属性比例抽），否则随机照搬父母一方 ±10%
        public static void Inherit(int[] ma, float[] ma0, int[] pa, float[] pa0, int[] elem, float[] cap0, Func<double> rng)
        {
            var w = new double[5]; int n = 0;
            for (int i = 0; i < N; i++) { if (ma[i] >= 0) { w[ma[i]]++; n++; } if (pa[i] >= 0) { w[pa[i]]++; n++; } }
            double p = n / (2.0 * N);
            for (int i = 0; i < N; i++)
            {
                if (rng() < Mu)
                {
                    if (n > 0 && rng() < p) { elem[i] = PickW(w, rng); cap0[i] = RollCap(rng); }
                    else { elem[i] = -1; cap0[i] = 0; }
                }
                else
                {
                    bool fromMa = rng() < 0.5;
                    int e = fromMa ? ma[i] : pa[i]; float c = fromMa ? ma0[i] : pa0[i];
                    elem[i] = e;
                    cap0[i] = e >= 0 ? c * (1 + Jitter * (2 * (float)rng() - 1)) : 0;
                }
            }
        }

        // ---------- 灵根串与吸纳效率 ----------
        // 同属性、经脉直连的已开亲近窍穴连成一串。comp[i] = 所在串的编号（未开为 -1）；返回每串的（属性, 窍穴数, 容量合计）
        public static List<(int e, int len, float cap)> Chains(int[] elem, ulong open, int[] comp = null, float[] cap = null)
        {
            comp ??= new int[N];
            for (int i = 0; i < N; i++) comp[i] = -1;
            var res = new List<(int, int, float)>();
            var stack = new Stack<int>();
            for (int s = 0; s < N; s++)
            {
                if (!Has(open, s) || comp[s] >= 0 || elem[s] < 0) continue;
                int id = res.Count, len = 0; float c = 0;
                comp[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); len++; if (cap != null) c += cap[i];
                    foreach (var j in Adj[i]) if (comp[j] < 0 && Has(open, j) && elem[j] == elem[s]) { comp[j] = id; stack.Push(j); }
                }
                res.Add((elem[s], len, c));
            }
            return res;
        }

        public static int Longest(int[] elem, ulong open, int e)
        {
            int best = 0;
            foreach (var c in Chains(elem, open)) if (c.e == e && c.len > best) best = c.len;
            return best;
        }

        // 吸纳效率 = Σ 该属性每串 (串容量合计 / C0)^1.3
        public static void Efficiency(int[] elem, ulong open, float[] cap, float[] eff)
        {
            for (int e = 0; e < 5; e++) eff[e] = 0;
            foreach (var c in Chains(elem, open, null, cap)) eff[c.e] += (float)Math.Pow(c.cap / C0, ChainPow);
        }

        // ---------- 冲穴 ----------
        // 五行转化损耗（from 属性的灵气变成 to 属性）：同 0、生 10%、被生 25%、克与被克 45%
        public static float ConvLoss(int from, int to)
        {
            var r = WuXing.Relation((Element)from, (Element)to);
            return r == WxRelation.Same ? 0 : r == WxRelation.Sheng ? 0.10f : r == WxRelation.BeiSheng ? 0.25f : 0.45f;
        }

        // 可冲：未开的亲近窍穴，且身上已有开了的窍穴（经脉全连通，有开就有路）
        public static bool Openable(int[] elem, ulong open, int t) => t >= 0 && t < N && elem[t] >= 0 && !Has(open, t) && open != 0;

        public struct Route { public int Src, Hops; public float Keep; }

        // 最省的路线：从某个已开窍穴出发，路过的未开窍穴越少、五行越顺越好。Keep = 推出去的灵气有多少能到
        public static Route BestRoute(int[] elem, ulong open, int t)
        {
            var best = new Route { Src = -1 };
            if (t < 0 || t >= N || open == 0) return best;
            var dist = new int[N];
            for (int i = 0; i < N; i++) dist[i] = int.MaxValue;
            dist[t] = 0;
            for (int pass = 0; pass < N; pass++)
            {
                bool changed = false;
                for (int u = 0; u < N; u++)
                {
                    if (dist[u] == int.MaxValue) continue;
                    if (u != t && Has(open, u)) continue;   // 到了已开的窍穴就是起点
                    int step = u == t ? 0 : 1;              // 路过一个未开的窍穴
                    foreach (var v in Adj[u]) if (dist[u] + step < dist[v]) { dist[v] = dist[u] + step; changed = true; }
                }
                if (!changed) break;
            }
            for (int j = 0; j < N; j++)
            {
                if (j == t || !Has(open, j) || dist[j] == int.MaxValue) continue;
                float keep = (float)Math.Pow(1 - HopLoss, dist[j]) * (1 - ConvLoss(elem[j], elem[t]));
                if (keep > best.Keep) best = new Route { Src = j, Hops = dist[j], Keep = keep };
            }
            return best;
        }

        // 已开窍穴的五行分布（斗法里「某属性有几窍」、内视用）
        public static int[] OpenCounts(int[] elem, ulong open)
        {
            var c = new int[5];
            for (int i = 0; i < N; i++) if (Has(open, i) && elem[i] >= 0) c[elem[i]]++;
            return c;
        }
    }
}
```

- [ ] **Step 3：只编译规则层确认语法**

```bash
cd ~/Documents/projects/xianxia-world/XianxiaUnity && E=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk; R=$(ls -d $E/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1); C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1); $E/dotnet $C -nologo -target:library -langversion:9.0 -out:/tmp/xx_rules.dll $(ls $R/*.dll | sed 's/^/-r:/') Assets/Scripts/Rules/*.cs; echo rc=$?
```
Expected：`rc=0`。（`Furnace.Take` 用到的 `LingGen` 接口本任务没动，规则层能独立编译。）

- [ ] **Step 4：检查点**——规则层编译通过即可；完整测试在任务 3 之后跑。

---

## 任务 2：灵根与服丹——用真实吸纳效率，删掉「1.5×效率+0.1」

**Files:**
- Modify: `Assets/Scripts/Rules/WuXing.cs:93-127`（`LingGen` 整类替换）
- Modify: `Assets/Scripts/Rules/Alchemy.cs:197-210`（`Furnace.Take`）
- Test: `Tests/Sim/RulesTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/RulesTests.cs`）**

```csharp
// 规则层：灵根由已开窍穴构造；服丹只吸得进自己吸纳效率那一份
using System;
using Xianxia.Rules;

public static class RulesTests
{
    public static void Register()
    {
        T.Case("灵根：已开窍穴数 + 吸纳效率；效率封顶 1；主属性看效率", () =>
        {
            var lg = new LingGen(new[] { 0, 4, 0, 2, 0 }, new[] { 0f, 0.4f, 0f, 1.7f, 0f });
            T.Eq(2, lg.KindCount, "两种");
            T.Eq(Element.Fire, lg.Dominant, "主属性按效率");
            T.Near(1, lg.Efficiency(Element.Fire), 1e-6, "封顶 1");
            T.Near(0.4, lg.Efficiency(Element.Wood), 1e-6, "木");
            T.Near(0, lg.Efficiency(Element.Metal), 1e-6, "没有的属性");
            T.True(lg.Label().Contains("双灵根"), lg.Label());
        });
        T.Case("服丹：每属性吸进 = 所含 × 吸纳效率；凡人吸不进", () =>
        {
            var p = new Pill { Count = 1, Imp = 0, Temp = 0 }; p.Q[1] = 40; p.Q[3] = 10;
            var lg = new LingGen(new[] { 0, 4, 0, 0, 0 }, new[] { 0f, 0.5f, 0f, 0f, 0f });
            T.Near(20, Furnace.Take(p, lg).Gained, 1e-4, "只吸木的一半");
            var mortal = new LingGen(new int[5], new float[5]);
            T.Near(0, Furnace.Take(p, mortal).Gained, 1e-6, "凡人");
        });
    }
}
```

- [ ] **Step 2：替换 `LingGen`（`WuXing.cs` 第 93 行 `// 灵根：36 窍穴的五行分布` 到文件末尾倒数第二个 `}` 为止的整个类）**

```csharp
    // 灵根：各属性已开窍穴数 + 吸纳效率（效率由窍穴容量连成的串算出，见 Meridians.Efficiency）
    public sealed class LingGen
    {
        public const int Xue = 36;
        public readonly int[] Counts = new int[WuXing.Count];   // 各属性已开窍穴数
        public readonly float[] Eff = new float[WuXing.Count];  // 各属性吸纳效率

        public LingGen(int[] counts, float[] eff)
        {
            for (int i = 0; i < WuXing.Count; i++) { Counts[i] = i < counts.Length ? counts[i] : 0; Eff[i] = i < eff.Length ? eff[i] : 0; }
        }
        // 3D 独立场景（没接入世界）用：只知道各属性窍穴数时，按每穴容量 8 估效率
        public LingGen(params int[] counts)
        {
            for (int i = 0; i < WuXing.Count && i < counts.Length; i++) { Counts[i] = counts[i]; Eff[i] = (float)System.Math.Pow(counts[i] * 8 / (double)Meridians.C0, Meridians.ChainPow); }
        }

        public bool Has(Element e) => Counts[(int)e] > 0;
        public int KindCount { get { int k = 0; foreach (var c in Counts) if (c > 0) k++; return k; } }

        public Element Dominant
        {
            get { int b = 0; for (int e = 1; e < WuXing.Count; e++) if (Eff[e] > Eff[b] || (Eff[e] == Eff[b] && Counts[e] > Counts[b])) b = e; return (Element)b; }
        }

        // 服下的东西里，该属性的灵气能吸进几成（= 吸纳效率，封顶 1）
        public float Efficiency(Element e) => System.Math.Min(1f, Eff[(int)e]);

        public string Label()
        {
            if (KindCount == 0) return "未开窍";
            var parts = new System.Collections.Generic.List<string>();
            for (int e = 0; e < WuXing.Count; e++) if (Counts[e] > 0) parts.Add(WuXing.Names[e] + Counts[e]);
            string[] kinds = { "单", "双", "三", "四", "五" };
            return kinds[KindCount - 1] + "灵根（" + string.Join(" ", parts) + "）";
        }

        public static LingGen FivePresetBalanced() => new LingGen(8, 7, 7, 7, 7);
    }
```

- [ ] **Step 3：改 `Furnace.Take`（`Alchemy.cs`）**

把
```csharp
                float v = Math.Min(1f, 1.5f * lg.Efficiency((Element)e) + 0.1f);
```
换成
```csharp
                float v = lg.Efficiency((Element)e);   // 只吸得进自己吸纳效率那一份
```
并把文件头第 8 条注释改成 `//   8. 服丹：每属性只吸得进自己吸纳效率那一份；杂质成丹毒；寒热过度伤经脉（火窍多耐热、水窍多耐寒）`。

- [ ] **Step 4：编译规则层**（同任务 1 Step 3 的命令），Expected：`rc=0`。

- [ ] **Step 5：检查点**——同任务 1，完整测试等任务 3。

---
## 任务 3：数据迁移——人身上的窍穴、五份灵气存量、吸纳、引气入体、冲穴、引导、死亡散灵

一次改完模拟层，让 `Tests/Sim/run.sh` 重新跑起来。删掉的东西（设计稿 1.1、1.2、1.5、5.1、5.4）：
- `Agent` 的 `Counts` / `K` / `Opened` 字段（改成由窍穴算出的只读属性）、`Mana`、`Qi` 字段（改成五份存量之和）、`Foundation`、`Ceiling`、`KFactor`、`InnateEff`；
- `WorldSim` 的 `MakeTalent`、`SetTalent`、`ManaCap`、`RefillMana`、`Advance`、`QiCap`、`MasterBonus`、`SpawnBirths`、`PreOpen`、`TryOpen`、`OpenCost`、`PickTarget`、`ManaDiv`、`OpenBase`；
- 开天时预设的高境界人物；
- `HerbValueFor`（1.5 × 天生效率 + 0.1）。

**Files:**
- Modify: `Assets/Scripts/Sim/Agent.cs`（整文件替换）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（整文件替换）
- Modify: `Assets/Scripts/Sim/WorldSim.Xue.cs`（整文件替换）
- Create: `Assets/Scripts/Sim/WorldSim.Body.cs`
- Modify: `Assets/Scripts/Sim/WorldSim.Items.cs`、`WorldSim.Crafts.cs`、`WorldSim.Combat.cs`、`WorldSim.Social.cs`（逐处替换，见 Step 7）
- Create: `Tests/Sim/TH.cs`
- Modify: `Tests/Sim/XueSimTests.cs`（整文件替换）、`Tests/Sim/SocialTests.cs`（整文件替换）

- [ ] **Step 1：新建测试工具 `Tests/Sim/TH.cs`**

```csharp
// 测试工具：造世界、造人、算灵气总量
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class TH
{
    public static WorldSim Sim(int seed = 5) { var f = new WorldField { Seed = seed }; f.Init(); return new WorldSim(f); }
    public static double FieldSum(WorldSim s) { double t = 0; foreach (var arr in s.Field.Field) foreach (var v in arr) t += v; return t; }
    // 天地 + 所有人体内的灵气总量（任务 7 起再加上万物所含）
    public static double Total(WorldSim s) { double t = FieldSum(s); foreach (var a in s.Agents) t += WorldSim.BodyQi(a); return t; }
    public static int[] None() => Enumerable.Repeat(-1, 36).ToArray();
    // 造一个指定窍穴亲近的人：elem[i] = -1 表示不亲近；亲近的容量统一为 cap
    public static Agent Person(WorldSim s, float x, float y, float age, int[] elem, float cap)
        => s.NewAgent(x, y, age, elem, elem.Select(e => e >= 0 ? cap : 0f).ToArray());
    // 全身窍穴都亲近属性 e、每穴容量 cap；开了 open 里的窍穴（默认 10、11、13 连成一串），存量灌满
    public static Agent Cultivator(WorldSim s, float x, float y, int e = 1, float cap = 10, params int[] open)
    {
        var a = Person(s, x, y, 25, Enumerable.Repeat(e, 36).ToArray(), cap);
        foreach (var i in open.Length > 0 ? open : new[] { 10, 11, 13 }) s.OpenXue(a, i);
        for (int k = 0; k < 5; k++) a.QiE[k] = a.CapOf(k);
        return a;
    }
    // 找一处某属性灵气最浓的格子（灵脉所在）
    public static (float x, float y) VeinOf(WorldSim s, Element e) { var v = s.Field.Veins.First(v => v.E == e); return (v.X + 0.5f, v.Y + 0.5f); }
}
```

- [ ] **Step 2：写测试（整文件替换 `Tests/Sim/XueSimTests.cs`）**

```csharp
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
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Wood);
            var m = TH.Person(s, vx, vy, 20, TH.None(), 0);
            T.Near(0, s.Cultivate(m), 1e-9, "凡人");
            var a = TH.Cultivator(s, vx, vy); for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            double worst = 0;
            for (int k = 0; k < 3000 && a.QiE[1] < a.CapOf(1) - 1e-3; k++)
            {
                s.Field.Step();                                   // 灵脉持续涌出（这一步本身不守恒，不计入）
                double t0 = TH.Total(s); s.Cultivate(a);
                worst = Math.Max(worst, Math.Abs(TH.Total(s) - t0));
            }
            T.Near(a.CapOf(1), a.QiE[1], 1e-3, "木存满");
            T.True(a.QiE[0] + a.QiE[2] + a.QiE[3] + a.QiE[4] == 0, "别的属性一点不进");
            T.Near(0, s.Cultivate(a), 1e-9, "存满后吸不进");
            T.True(worst < 1e-2, $"打坐每一步守恒（最大偏差 {worst}）");
        });
        T.Case("引气入体：灵气灌进未开的亲近窍穴，灌满天生容量开第一个窍；守恒", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Wood);
            var el = TH.None(); el[10] = 1; el[20] = 1; el[5] = 3;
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
            T.Eq(1, a.XueElem[i], "灵脉是木：开的是木窍");
            T.Near(5, a.XueCap[i], 1e-5, "容量 = 天生容量");
            T.True(a.QiE[1] >= 5 - 1e-3, "灌进去的成了存量");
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
```

- [ ] **Step 3：整文件替换 `Tests/Sim/SocialTests.cs`**（只换造人的方式和灵气断言；死亡归属的用例到任务 11 再改）

```csharp
// 人与人之间：灵气是自身的，抢不走、买不来、给不了；交易、抢夺、杀人只动身外之物
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SocialTests
{
    static HerbItem Herb(Element e, float p) { var h = new HerbItem { M = 1, Age = p / 3, Sp = "qingling" }; h.Q[(int)e] = p; return h; }
    static Pill PillOf(Element e, float q) { var p = new Pill { Count = 1, Imp = 0.5f, Temp = 0 }; p.Q[(int)e] = q; return p; }

    public static void Register()
    {
        T.Case("杀人：凶手不得死者灵气，死者一身修为全散回天地", () =>
        {
            var s = TH.Sim();
            var dead = TH.Cultivator(s, 30, 30); var killer = TH.Cultivator(s, 31, 30);
            float kq = killer.Qi;
            double before = TH.FieldSum(s) + WorldSim.BodyQi(dead);
            s.Die(dead, "killed", killer);
            T.Near(kq, killer.Qi, 1e-6, "凶手灵气不变");
            T.Near(before, TH.FieldSum(s), 1e-2, "死者灵气全部回到灵气场");
        });
        T.Case("抢夺：双方灵气都不变；夺走对胜者最值钱的身外之物", () =>
        {
            var s = TH.Sim();
            var loser = TH.Cultivator(s, 30, 30); var winner = TH.Cultivator(s, 31, 30);
            winner.Traits.Greed = 0.2f;   // 不贪：只拿一件
            float lq = loser.Qi, wq = winner.Qi;
            var cheap = Herb(Element.Wood, 10); var dear = Herb(Element.Wood, 200);
            loser.Bag.Add(cheap); loser.Bag.Add(dear);
            string took = s.Rob(loser, winner);
            T.Near(lq, loser.Qi, 1e-6, "败者灵气不变"); T.Near(wq, winner.Qi, 1e-6, "胜者灵气不变");
            T.True(winner.Bag.Contains(dear) && !loser.Bag.Contains(dear), "最值钱的那株被夺走");
            T.True(loser.Bag.Contains(cheap), "只拿一件");
            T.True(took != null && took.Contains("灵药"), $"返回夺走了什么：{took}");
            var poor = TH.Cultivator(s, 32, 30);
            T.True(s.Rob(poor, winner) == null, "身无长物：什么也抢不到");
        });
        T.Case("旁人眼中的身家只算身外之物", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            a.Dantian = 300; a.Body = 50;
            T.Near(0, s.Carried(a), 1e-6, "空手：灵气再多也不算身家");
            a.Bag.Add(Herb(Element.Wood, 100));
            T.True(s.Carried(a) > 0, "带着灵药就有身家");
        });
        T.Case("灵气是自身的：徒弟修炼不会让师父的灵气变多", () =>
        {
            var s = TH.Sim();
            var m = TH.Cultivator(s, 30, 30); m.Realm = 1;
            var d = TH.Cultivator(s, 30, 31); for (int e = 0; e < 5; e++) d.QiE[e] = 0;
            s.Apprentice(d, m);
            float mq = m.Qi;
            for (int k = 0; k < 6; k++) s.Cultivate(d);
            T.Near(mq, m.Qi, 1e-6, "师父灵气不因徒弟修炼而增加");
        });
        T.Case("以物易物：只动身外之物、不动灵气；分量不够不换，白送照收", () =>
        {
            var s = TH.Sim();
            var npc = TH.Cultivator(s, 30, 30); var pl = TH.Cultivator(s, 31, 30); pl.IsPlayer = true;
            float nq = npc.Qi, pq = pl.Qi;
            var mine = Herb(Element.Wood, 150); var mine2 = Herb(Element.Wood, 5); var pill = PillOf(Element.Wood, 40);
            var his = Herb(Element.Wood, 60);
            pl.Bag.Add(mine); pl.Bag.Add(mine2); pl.Pills.Add(pill); npc.Bag.Add(his);
            var none = new List<HerbItem>(); var noP = new List<Pill>();
            T.True(!s.WouldSwap(npc, pl, new List<HerbItem> { mine2 }, noP, new List<HerbItem> { his }, noP, out _, out _), "拿小的换大的：不换");
            T.True(s.WouldSwap(npc, pl, new List<HerbItem> { mine }, noP, new List<HerbItem> { his }, noP, out float g, out float l), $"拿大的换小的：换（得 {g:F0} 失 {l:F0}）");
            T.True(s.WouldSwap(npc, pl, none, new List<Pill> { pill }, none, noP, out _, out _), "白送丹药：收下");
            T.True(!s.WouldSwap(npc, pl, none, noP, new List<HerbItem> { his }, noP, out _, out _), "白要：不给");
            T.True(s.DoSwap(pl, npc, new List<HerbItem> { mine }, noP, new List<HerbItem> { his }, noP), "交换成功");
            T.True(npc.Bag.Contains(mine) && pl.Bag.Contains(his) && !pl.Bag.Contains(mine) && !npc.Bag.Contains(his), "东西换了手");
            T.Near(nq, npc.Qi, 1e-6, "他的灵气不变"); T.Near(pq, pl.Qi, 1e-6, "你的灵气不变");
            T.True(!s.DoSwap(pl, npc, new List<HerbItem> { mine }, noP, none, noP), "已经不在身上的东西给不出去");
        });
    }
}
```

- [ ] **Step 4：跑测试，确认编译失败**

Run: `Tests/Sim/run.sh`
Expected: 编译错误（`TH.Person` 调用的 `NewAgent(x, y, age, elem, cap0)` 不存在、`Agent.QiE` 不存在、`WorldSim.BodyQi` 不存在等）。

- [ ] **Step 5：整文件替换 `Assets/Scripts/Sim/Agent.cs`**

```csharp
// 世界模拟 · 数据：人、随身物品、功法、丹方、器方
// 纯 C#，不依赖 Unity。坐标单位是灵气场的格子（1 格 = 10 米），时间单位是月。
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class Traits { public float Aggr, Social, Greed, Caution; }   // 剧本式行为用，阶段 3 删

    // 一株草木（野生或随身）：所含灵气按属性分；药种（丹房 12 种之一）决定它亲近哪些属性
    public sealed class HerbItem
    {
        public int Id;
        public int X, Y;          // 所在格（野生时）
        public float Fx, Fy;      // 格内偏移 0–1（3D 摆放用）
        public float[] Q = new float[5];   // 所含灵气
        public float M = 0.5f;    // 质量（份，入丹炉折几份药材）
        public float Age;         // 年份
        public float Held;        // 随身多少年
        public string Sp;         // 药种
        public float P { get { float s = 0; foreach (var v in Q) s += v; return s; } }   // 药力 = 所含灵气
        public Element E { get { int b = 0; for (int e = 1; e < 5; e++) if (Q[e] > Q[b]) b = e; return Q[b] > 0 ? (Element)b : Rules.Herbs.Get(Sp).Main; } }
    }

    // 地上的一处矿材；随身的一摞矿材。所含灵气从所在格的灵气场沾染来（任务 7）
    public sealed class OreSpot { public int Id, X, Y; public float Fx, Fy; public string MatId; public int N; public float[] Q = new float[5]; }
    public sealed class OreStack { public string Id; public int N; public float[] Q = new float[5]; }

    // 功法（抽象版）：类型、属性、品质
    public enum TechType { Strike, Combo, Body }
    public sealed class Tech { public int Id; public string Name; public TechType Type; public Element E; public float Q; public string Creator; public int Year; }
    public sealed class KnownTech { public int Id; public float Mastery; public string From; }

    // 丹方：药材 + 两段火候
    public sealed class Recipe
    {
        public List<(string sp, int n)> Herbs = new List<(string, int)>();
        public int Fire1, T1, Fire2, Tc;
        public string Key, Origin, From;
        public float Score;
        public Recipe Clone() => new Recipe { Herbs = new List<(string, int)>(Herbs), Fire1 = Fire1, T1 = T1, Fire2 = Fire2, Tc = Tc, Key = Key, Origin = Origin, From = From, Score = Score };
    }

    // 法宝模板：储灵器 / 远攻器（按键释放剑气）/ 遁器（按键推力）/ 守地阵（方墩定时释放）
    public enum ArtTemplate { None, Emit, Force, Formation }
    public sealed class Design
    {
        public List<(string id, int n)> Parts = new List<(string, int)>();
        public ShapeKind Shape; public ArtTemplate Template; public int Power;
        public string Key, Origin; public float Score;
        public Design Clone() => new Design { Parts = new List<(string, int)>(Parts), Shape = Shape, Template = Template, Power = Power, Key = Key, Origin = Origin, Score = Score };
    }
    public sealed class ArtItem
    {
        public Artifact Art;
        public ArtTemplate Template;
        public int OwnerId; public string Maker; public int Year;
        public float Stored; public Element StoredE; public bool HasStoredE;
        public string ValKey; public float Val;
        public string Label => $"{ArtNames.Of(Template)}·{Art.Name}";
    }
    public static class ArtNames
    {
        public static string Of(ArtTemplate t) => t switch { ArtTemplate.Emit => "远攻器", ArtTemplate.Force => "遁器", ArtTemplate.Formation => "守地阵", _ => "储灵器" };
    }
    public sealed class FormationSite { public float X, Y, Value; public ArtItem Item; }

    public sealed class Agent
    {
        public int Id; public string Name;
        public float X, Y, Tx, Ty; public int Retarget;
        public float PX, PY;              // 上个月的位置（3D 层平滑移动用）
        public float Age, Life;
        public int Realm;                 // 0 练气（没开窍时是凡人） 1 筑基 2 金丹 3 元婴

        // ---------- 窍穴（规则见 Rules/Meridians） ----------
        public int[] XueElem = new int[36];           // 亲近的属性，-1 不亲近（出生定）
        public float[] XueCap0 = new float[36];       // 天生容量（不亲近为 0）
        public float[] XueCap = new float[36];        // 现在容量（已开的才有；拓宽会变大）
        public float[] XueFill = new float[36];       // 未开的亲近窍穴里已经灌进的灵气
        public ulong XueOpen;                         // 已开（位图）
        public int XueTarget = -1;                    // 正在冲的窍穴
        public long[] XueHurtUntil = new long[36];    // 经脉受损到哪个月
        public bool IsOpen(int i) => Meridians.Has(XueOpen, i);
        public int Opened => Meridians.Count(XueOpen);

        // ---------- 灵气：已炼化、存在已开窍穴里，按属性分五份（可调度的资源） ----------
        public float[] QiE = new float[5];
        public float Qi { get { float s = 0; foreach (var v in QiE) s += v; return s; } }

        // ---------- 身体开发（修炼进度的本质） ----------
        public float[] Eff = new float[5];   // 各属性吸纳效率（由已开窍穴的灵根串算出）
        public float Body;                   // 淬体打进肉身的灵气
        public float Rho => Body / WorldSim.BodyMass;   // 肉身灵气浓度
        public float Dantian, Core;          // 丹田凝聚的灵气；金丹大小
        public int Xinmo;                    // 心魔数（违誓所致）

        // ---------- 由窍穴算出的只读量 ----------
        public int[] Counts => Meridians.OpenCounts(XueElem, XueOpen);   // 各属性已开窍穴数
        public float CapOf(int e) { float s = 0; for (int i = 0; i < 36; i++) if (XueElem[i] == e && IsOpen(i)) s += XueCap[i]; return s; }
        public float CapSum { get { float s = 0; for (int i = 0; i < 36; i++) if (IsOpen(i)) s += XueCap[i]; return s; } }
        public float InnateCap(int e) { float s = 0; for (int i = 0; i < 36; i++) if (XueElem[i] == e) s += XueCap0[i]; return s; }
        public bool Mortal => Meridians.Affine(XueElem) == 0;           // 一个亲近窍穴都没有
        public int K { get { int k = 0; for (int e = 0; e < 5; e++) if (InnateCap(e) > 0) k++; return k; } }
        public int Dominant { get { int b = 0; for (int e = 1; e < 5; e++) if (CapOf(e) > CapOf(b) || (CapOf(e) == CapOf(b) && InnateCap(e) > InnateCap(b))) b = e; return b; } }
        public float Shenshi => CapSum <= 0 ? 0 : 40 + 6 * (float)System.Math.Sqrt(CapSum) + 20 * Rho;   // 调度灵气的本事
        public LingGen LG => new LingGen(Counts, Eff);
        public string RealmName => Realm == 0 && Opened == 0 ? "凡人" : WorldSim.RealmNames[Realm];
        public string TalentLabel
        {
            get
            {
                if (Mortal) return "无灵根";
                var parts = new List<(float c, int e, int n)>();
                for (int e = 0; e < 5; e++) { int n = 0; for (int i = 0; i < 36; i++) if (XueElem[i] == e) n++; if (n > 0) parts.Add((InnateCap(e), e, n)); }
                parts.Sort((a, b) => b.c.CompareTo(a.c));
                string[] names = { "单", "双", "三", "四", "五" };
                var s = new System.Text.StringBuilder(names[parts.Count - 1] + "灵根（");
                for (int i = 0; i < parts.Count; i++) s.Append((i > 0 ? " " : "") + WuXing.Names[parts[i].e] + parts[i].n + "窍");
                return s.Append("）").ToString();
            }
        }

        public Traits Traits = new Traits();
        public Dictionary<int, float> Trust = new Dictionary<int, float>();
        public int Master;
        public bool Alive = true; public string Cause = ""; public long BornTick, DeathTick; public int Kills; public float LastGain;
        public bool IsPlayer;
        // 随身
        public List<HerbItem> Bag = new List<HerbItem>();
        public List<OreStack> Ores = new List<OreStack>();
        public List<Pill> Pills = new List<Pill>();
        public List<KnownTech> Techs = new List<KnownTech>();
        public List<Recipe> Recipes = new List<Recipe>();
        public List<Design> Designs = new List<Design>();
        public List<ArtItem> Arts = new List<ArtItem>();
        public FormationSite Formation;
        public float Tolerance, Toxin;
        public int Trades;
        // 3D 层用：本月是否在打坐（玩家）、是否正在与玩家实时斗法
        public bool Meditating, InRealtimeDuel;
        // 本月所为
        public Act Doing; public long DoingTick = -1; public int DoingWith; public string DoingNote; public int DoingElem = -1;
    }

    // 这个月在做什么（3D 层据此摆姿势、出道具和光效）；同一个月里重要的事覆盖次要的
    public enum Act { None, Travel, Cultivate, Harvest, Mine, Trade, Apprentice, Teach, Insight, Alchemy, Forge, Fight, Breakthrough }

    public sealed class WorldEvent { public long Tick; public string Text; public bool Important; public int AgentId; }
}
```

- [ ] **Step 6：新建 `Assets/Scripts/Sim/WorldSim.Body.cs`（灵气进出体内的工具函数）**

```csharp
// 世界模拟 · 身体：灵气进出体内的工具函数、身死散灵
// （淬体、凝丹见任务 4；饥饱见任务 9；生育见任务 10，都加在本文件）
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float BodyMass = 60;   // 肉身浓度 ρ = Body / BodyMass

        // 按存量比例从五份灵气里取出 q；返回各属性取出多少
        public float[] DrawQi(Agent a, float q)
        {
            var d = new float[5];
            float tot = a.Qi;
            if (tot <= 0 || q <= 0) return d;
            float f = Math.Min(1, q / tot);
            for (int e = 0; e < 5; e++) { d[e] = a.QiE[e] * f; a.QiE[e] -= d[e]; }
            return d;
        }
        // 一份分属性的灵气散回此人脚下
        public void Deposit(Agent a, float[] q) { int cx = (int)a.X, cy = (int)a.Y; for (int e = 0; e < 5; e++) Field.Deposit(cx, cy, (Element)e, q[e]); }
        // 五份存量各散掉 frac，回到脚下
        public void LoseQi(Agent a, float frac) => Deposit(a, DrawQi(a, a.Qi * frac));
        // 存进某属性，最多存到该属性已开容量；返回存不下的
        public float AddQi(Agent a, int e, float q)
        {
            float put = Math.Min(Math.Max(0, a.CapOf(e) - a.QiE[e]), Math.Max(0, q));
            a.QiE[e] += put;
            return q - put;
        }
        // 服下所含灵气（设计稿 1.8）：每属性吸进 = 所含 × 吸纳效率（封顶 1）× mult，且不超过存量空位；吸不进的散回脚下。返回吸进的总量
        public float Ingest(Agent a, float[] q, float mult = 1)
        {
            int cx = (int)a.X, cy = (int)a.Y; float got = 0;
            for (int e = 0; e < 5; e++)
            {
                float want = q[e] * Math.Min(1f, a.Eff[e]) * mult;
                float take = Math.Max(0, Math.Min(want, a.CapOf(e) - a.QiE[e]));
                a.QiE[e] += take; got += take;
                Field.Deposit(cx, cy, (Element)e, q[e] - take);
            }
            return got;
        }
        // 体内所有灵气：存量 + 未开窍穴里灌进的 + 肉身 + 丹田 + 金丹
        public static float BodyQi(Agent a)
        {
            float s = a.Qi + a.Body + a.Dantian + a.Core;
            foreach (var v in a.XueFill) s += v;
            return s;
        }
        // 不分属性的灵气（肉身、丹田、金丹、法宝里的）散回脚下：按已开容量的属性比例分；没开过窍按天生容量；凡人五行均分
        public void DepositSpread(Agent a, float amount)
        {
            if (amount <= 0) return;
            int cx = (int)a.X, cy = (int)a.Y;
            var w = new float[5]; float ws = 0;
            for (int e = 0; e < 5; e++) { w[e] = a.CapOf(e); ws += w[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { w[e] = a.InnateCap(e); ws += w[e]; }
            if (ws <= 0) for (int e = 0; e < 5; e++) { w[e] = 1; ws += 1; }
            for (int e = 0; e < 5; e++) Field.Deposit(cx, cy, (Element)e, amount * w[e] / ws);
        }
        // 身死：一身灵气散回天地
        void ReleaseBody(Agent a)
        {
            int cx = (int)a.X, cy = (int)a.Y;
            for (int e = 0; e < 5; e++) { Field.Deposit(cx, cy, (Element)e, a.QiE[e]); a.QiE[e] = 0; }
            for (int i = 0; i < Xue; i++) if (a.XueFill[i] > 0) { if (a.XueElem[i] >= 0) Field.Deposit(cx, cy, (Element)a.XueElem[i], a.XueFill[i]); a.XueFill[i] = 0; }
            DepositSpread(a, a.Body + a.Dantian + a.Core);
            a.Body = a.Dantian = a.Core = 0;
        }
    }
}
```

注意：`DepositSpread` 原来在 `WorldSim.Xue.cs` 里（按 `Counts`），Step 8 整文件替换 `Xue.cs` 时就没有了，不会重复定义。

- [ ] **Step 7：整文件替换 `Assets/Scripts/Sim/WorldSim.Xue.cs`**

```csharp
// 世界模拟 · 窍穴：出生、引气入体、冲穴、开穴、玩家亲手引导（加压 / 受损）
// 规则见 Rules/Meridians.cs。做不做、冲哪个、推多少，由人自己决定（阶段 3）；这里只管做了会怎样。
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float GuideLow = 0.45f;   // 引导加压：绿区下沿
        public const int HurtMonths = 6;       // 经脉受损后多少个月冲不得
        public const float InductK = 0.05f;    // 引气入体：每月从脚下灌进未开亲近窍穴 = 该属性浓度 × InductK

        // 玩家没选目标（或目标失效）时自动选了一个：3D 层据此提示
        public event Action<Agent, int> OnAutoTarget;

        // 引导加压的红线：神识越强越稳
        public static float Redline(Agent a) => 0.7f + 0.25f * Math.Min(1f, a.Shenshi / 220f);

        // 出生：窍穴全没开
        void InitXue(Agent a)
        {
            a.XueOpen = 0; a.XueTarget = -1;
            for (int i = 0; i < Xue; i++) { a.XueCap[i] = 0; a.XueFill[i] = 0; a.XueHurtUntil[i] = 0; }
            for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            RecalcEff(a);
        }

        public void RecalcEff(Agent a) => Meridians.Efficiency(a.XueElem, a.XueOpen, a.XueCap, a.Eff);
        public bool Hurt(Agent a, int i) => i >= 0 && i < Xue && a.XueHurtUntil[i] > Field.Tick;
        public bool CanTarget(Agent a, int i) => Meridians.Openable(a.XueElem, a.XueOpen, i) && !Hurt(a, i);
        public bool SetTarget(Agent a, int i) { if (!CanTarget(a, i)) return false; a.XueTarget = i; return true; }

        // 冲开 t 还要从体内推出多少灵气（路途散失和转化损耗都算上）；冲不得返回 0
        public float PushNeed(Agent a, int t)
        {
            if (!CanTarget(a, t)) return 0;
            var r = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
            return r.Keep > 0 ? Math.Max(0, a.XueCap0[t] - a.XueFill[t]) / r.Keep : 0;
        }

        // 最省灵气的可冲窍穴（给玩家自动选目标用，不是 NPC 的行为）
        public int CheapestTarget(Agent a)
        {
            int best = -1; float bn = float.MaxValue;
            for (int t = 0; t < Xue; t++) { if (!CanTarget(a, t)) continue; float n = PushNeed(a, t); if (n < bn) { bn = n; best = t; } }
            return best;
        }

        // 开穴：容量 = 天生容量，灌进去的灵气成为该属性的存量
        public void OpenXue(Agent a, int i)
        {
            if (a.IsOpen(i) || a.XueElem[i] < 0) return;
            bool first = a.XueOpen == 0;
            a.XueOpen |= 1UL << i;
            a.XueCap[i] = a.XueCap0[i];
            a.QiE[a.XueElem[i]] += a.XueFill[i];
            a.XueFill[i] = 0;
            RecalcEff(a);
            if (first && a.Realm == 0) a.Life = Math.Max(a.Life, RealmLife[0] * Rand(0.85f, 1.15f));   // 引气入体，踏入练气
            if (a.IsPlayer) Log($"你开辟了「{Meridians.Names[i]}」（第 {a.Opened} 个窍穴）", a);
        }

        // 引气入体：一窍未开时，脚下与未开亲近窍穴同属性的灵气慢慢灌进去，灌满天生容量就开了（只开第一个）
        void Induct(Agent a, float scale)
        {
            if (a.XueOpen != 0) return;
            int cx = (int)a.X, cy = (int)a.Y;
            for (int i = 0; i < Xue; i++)
            {
                int e = a.XueElem[i];
                if (e < 0) continue;
                float need = a.XueCap0[i] - a.XueFill[i];
                a.XueFill[i] += Field.Absorb(cx, cy, (Element)e, Math.Min(need, Field.At(cx, cy, (Element)e) * InductK * scale));
                if (a.XueFill[i] >= a.XueCap0[i] - 1e-4f) { OpenXue(a, i); return; }
            }
        }

        public struct PushResult { public float Drawn, Arrived; public bool Opened; }

        // 冲穴：从起点窍穴那一属性的存量里推出至多 amount，沿最省的路线灌进 t；路上散失、转化损耗散回脚下；灌满就开
        public PushResult Push(Agent a, int t, float amount)
        {
            var res = new PushResult();
            if (!CanTarget(a, t) || amount <= 0) return res;
            var rt = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
            if (rt.Src < 0 || rt.Keep <= 0) return res;
            int se = a.XueElem[rt.Src];
            float need = Math.Max(0, a.XueCap0[t] - a.XueFill[t]) / rt.Keep;
            float drawn = Math.Min(Math.Min(amount, need), a.QiE[se]);
            if (drawn <= 0) return res;
            a.QiE[se] -= drawn;
            float arrive = drawn * rt.Keep;
            a.XueFill[t] += arrive;
            Field.Deposit((int)a.X, (int)a.Y, (Element)se, drawn - arrive);
            res.Drawn = drawn; res.Arrived = arrive;
            if (a.XueFill[t] >= a.XueCap0[t] - 1e-4f) { OpenXue(a, t); res.Opened = true; }
            return res;
        }

        void EnsureTarget(Agent a)
        {
            if (CanTarget(a, a.XueTarget)) return;
            a.XueTarget = CheapestTarget(a);
            if (a.IsPlayer && a.XueTarget >= 0) OnAutoTarget?.Invoke(a, a.XueTarget);
        }

        public struct GuideResult { public float Added; public bool Hurt, Opened; }

        // 亲手引导（玩家打坐时在内视里按住左键）：pressure 0–1，monthsPerSec 当前光阴流速
        //   绿区 [0.45, 红线]：每秒推出 1.5 倍自动吸纳速度（至少每秒所需的 2%）
        //   超过红线：经脉受损——存量散三成、目标里灌进的散一半（都回脚下灵气场），这个窍穴半年冲不得，改选别的
        public GuideResult Guide(Agent a, float dt, float pressure, float monthsPerSec)
        {
            var r = new GuideResult();
            if (!a.Meditating) return r;
            EnsureTarget(a);
            if (!CanTarget(a, a.XueTarget)) return r;
            int t = a.XueTarget;
            if (pressure > Redline(a))
            {
                LoseQi(a, 0.3f);
                float spill = a.XueFill[t] * 0.5f;
                a.XueFill[t] -= spill;
                Field.Deposit((int)a.X, (int)a.Y, (Element)a.XueElem[t], spill);
                a.XueHurtUntil[t] = Field.Tick + HurtMonths;
                r.Hurt = true;
                if (a.IsPlayer) Log($"冲击「{Meridians.Names[t]}」用力过猛，经脉受损，半年内冲不得", a);
                EnsureTarget(a);
                return r;
            }
            if (pressure < GuideLow) return r;
            float rate = 1.5f * Math.Max(a.LastGain * monthsPerSec, PushNeed(a, t) * 0.02f) * dt;
            var p = Push(a, t, rate);
            r.Added = p.Drawn; r.Opened = p.Opened;
            return r;
        }
    }
}
```

- [ ] **Step 8：整文件替换 `Assets/Scripts/Sim/WorldSim.cs`**

```csharp
// 世界模拟 · 主体：天地 + 人
//   天道：灵气守恒；灵气炼化后才能用；窍穴亲近物理（Rules/Meridians）；真实世界的生理（吃饭、生育、寿数）
//   本文件：出生、开天人口、每月推进、吸纳、死亡；其余物理见各 partial 文件
//   「人什么时候做什么」不是天道：阶段 3 的决策层接管之前，NPC 照旧跑网页原型移植来的剧本（选地方、打坐、采药、斗法……）
// 纯 C#，不依赖 Unity。1 次 Step = 1 个月。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const int Xue = 36;
        public static readonly string[] RealmNames = { "练气", "筑基", "金丹", "元婴" };
        public static readonly float[] RealmLife = { 100, 180, 400, 900 };
        public static readonly float[] RealmMult = { 1, 4, 16, 64 };
        public static readonly float[] RealmSpeed = { 0.5f, 1, 2, 3.5f };   // 每月移动格数
        public static readonly float[] RealmVision = { 12, 16, 22, 30 };
        public static readonly float[] RealmAbsorb = { 1, 1.6f, 2.5f, 4 };
        public const float AbsorbK = 0.22f;
        public const float DanBase = 1600, YingBase = 9000;
        public const float MortalLifeMin = 55, MortalLifeMax = 85;

        public int TargetPop = 220;
        public float Aggression = 1;
        public bool WuxingOn = true;

        public readonly WorldField Field;
        public List<Agent> Agents = new List<Agent>();
        public readonly Dictionary<int, Agent> ById = new Dictionary<int, Agent>();
        int _nextId = 1;
        public readonly List<WorldEvent> Events = new List<WorldEvent>();
        public readonly Stats Stat = new Stats();
        public sealed class Stats { public int Old, Killed, Breakthrough, Fights, BigFights, Apprentices; }

        public long Tick => Field.Tick;
        public int Year => (int)(Field.Tick / 12);

        // ---------- 随机数（与灵气场共用一条，同一种子结果可复现） ----------
        double Rand() => Field.Rng.Next();
        float Rand(float a, float b) => a + (b - a) * (float)Field.Rng.Next();
        int RandInt(int a, int b) => (int)Math.Floor(a + (b + 1 - a) * Field.Rng.Next());
        public Func<double> RngFunc => () => Field.Rng.Next();

        public WorldSim(WorldField field) { Field = field; }

        // 3D 层可挂：有事发生时通知（大事记、提示）
        public event Action<WorldEvent> OnEvent;
        public void Log(string text, Agent a = null, bool important = false)
        {
            var ev = new WorldEvent { Tick = Field.Tick, Text = text, Important = important, AgentId = a?.Id ?? 0 };
            Events.Add(ev);
            if (Events.Count > 400) Events.RemoveAt(0);
            OnEvent?.Invoke(ev);
        }

        // ---------- 初始化与每月推进 ----------
        public void Init()
        {
            Agents.Clear(); ById.Clear(); _nextId = 1;
            InitAgents();
            InitItems();
        }

        public void Step()
        {
            Field.Step();
            Field.Tick++;
            StepAgents();
            StepItems();
            if (Field.Tick % 12 == 8) TeachTechs();
            if (Field.Tick % 12 == 6) TeachRecipes();
            if (Field.Tick % 12 == 7) TeachDesigns();
        }

        // ---------- 人 ----------
        static readonly string Surnames = "李王张刘陈杨赵黄周吴徐孙胡朱高林何郭马罗梁宋郑谢韩唐冯董萧程曹袁邓许傅沈曾彭吕苏卢蒋蔡贾丁魏薛叶阎余潘杜戴夏钟汪田任姜范方石姚谭廖邹熊陆郝孔白崔康毛邱秦江史顾侯邵孟龙段雷钱汤尹黎易常武乔贺赖龚文";
        static readonly string Given = "青云玄清明远尘风霄阳月星辰华灵寒松竹梅兰雪霜岳川海山逸凡若安宁静致修然墨羽琛瑶珩璃";
        string MakeName()
        {
            var s = Surnames[RandInt(0, Surnames.Length - 1)].ToString();
            int n = Rand() < 0.5 ? 1 : 2;
            for (int i = 0; i < n; i++) s += Given[RandInt(0, Given.Length - 1)];
            return s;
        }

        // 记下本月所为（同月里优先级高的覆盖低的）
        static int ActRank(Act a) => a switch { Act.Travel => 1, Act.Cultivate => 2, Act.Harvest => 3, Act.Mine => 3, Act.Trade => 4, Act.Apprentice => 5, Act.Teach => 5, Act.Insight => 6, Act.Alchemy => 7, Act.Forge => 7, Act.Fight => 8, Act.Breakthrough => 9, _ => 0 };
        public void Did(Agent a, Act act, Agent with = null, string note = null, int elem = -1)
        {
            if (a == null) return;
            if (a.DoingTick == Field.Tick && ActRank(act) < ActRank(a.Doing)) return;
            a.Doing = act; a.DoingTick = Field.Tick; a.DoingWith = with?.Id ?? 0; a.DoingNote = note; a.DoingElem = elem;
        }

        bool Did2(Agent student, Agent master, string sNote, string mNote) { Did(student, Act.Apprentice, master, sNote); Did(master, Act.Teach, student, mNote); return true; }

        // 一个人出生：elem / cap0 为空时按第一代掷法（开天的初始条件），否则照给定（遗传，见任务 10）
        public Agent NewAgent(float x, float y, float age, int[] elem = null, float[] cap0 = null)
        {
            var a = new Agent { Id = _nextId++, Name = MakeName(), X = x, Y = y, PX = x, PY = y, Tx = x, Ty = y, Retarget = RandInt(0, 5), Age = age, BornTick = Field.Tick };
            if (elem == null) Meridians.RollFirst(a.XueElem, a.XueCap0, RngFunc);
            else { Array.Copy(elem, a.XueElem, Xue); Array.Copy(cap0, a.XueCap0, Xue); }
            InitXue(a);
            a.Traits = new Traits { Aggr = Sq(Rand(0.05f, 1)), Social = Rand(0.2f, 1), Greed = Rand(0.1f, 1), Caution = Rand(0.2f, 1) };
            a.Life = Rand(MortalLifeMin, MortalLifeMax);
            Agents.Add(a); ById[a.Id] = a;
            return a;
        }
        static float Sq(float v) => v * v;

        // 旁人眼中的「强弱」（剧本式行为用，阶段 3 删）
        public float Power(Agent a)
        {
            float b = 10 + a.Opened + a.Qi * 0.5f + a.Body * 0.3f + a.Dantian * 0.5f + a.Core;
            return b * RealmMult[a.Realm] * (WuxingOn ? 1 : 1 + 0.08f * (a.K - 1));
        }

        // ---------- 空间索引 ----------
        const int Bucket = 4;
        static readonly int BW = (WorldField.GW + Bucket - 1) / Bucket, BH = (WorldField.GH + Bucket - 1) / Bucket;
        List<Agent>[] _buckets;
        void RebuildBuckets()
        {
            if (_buckets == null) { _buckets = new List<Agent>[BW * BH]; for (int i = 0; i < _buckets.Length; i++) _buckets[i] = new List<Agent>(); }
            foreach (var b in _buckets) b.Clear();
            foreach (var a in Agents)
            {
                int bx = Math.Min(BW - 1, Math.Max(0, (int)(a.X / Bucket))), by = Math.Min(BH - 1, Math.Max(0, (int)(a.Y / Bucket)));
                _buckets[by * BW + bx].Add(a);
            }
        }
        public void ForNear(float x, float y, float r, Action<Agent> fn)
        {
            if (_buckets == null) RebuildBuckets();
            int x0 = Math.Max(0, (int)Math.Floor((x - r) / Bucket)), x1 = Math.Min(BW - 1, (int)Math.Floor((x + r) / Bucket));
            int y0 = Math.Max(0, (int)Math.Floor((y - r) / Bucket)), y1 = Math.Min(BH - 1, (int)Math.Floor((y + r) / Bucket));
            for (int by = y0; by <= y1; by++)
                for (int bx = x0; bx <= x1; bx++)
                    foreach (var b in _buckets[by * BW + bx])
                        if (b.Alive && Hypot(b.X - x, b.Y - y) <= r) fn(b);
        }
        static float Hypot(float dx, float dy) => (float)Math.Sqrt(dx * dx + dy * dy);

        // ---------- 吸纳（打坐） ----------
        float AbsorbRateHint(Agent a, int x, int y)
        {
            float v = 0;
            for (int e = 0; e < 5; e++) if (a.Eff[e] > 0) v += a.Eff[e] * Field.At(x, y, (Element)e);
            return v;
        }
        float AbsorbFactor(Agent a) => 1 / (1 + a.Toxin / 40);

        // 打坐一个月（scale = 月数比例）：已开窍穴吸脚下一格同属性的灵气，存满为止；一窍未开时引气入体。返回吸进的量
        public float Cultivate(Agent a, float scale = 1)
        {
            int cx = (int)a.X, cy = (int)a.Y;
            float k = AbsorbK * RealmAbsorb[a.Realm] * AbsorbFactor(a) * scale;
            float got = 0;
            for (int e = 0; e < 5; e++)
            {
                if (a.Eff[e] <= 0) continue;
                float room = a.CapOf(e) - a.QiE[e];
                if (room <= 0) continue;
                float take = Field.Absorb(cx, cy, (Element)e, Math.Min(room, Field.At(cx, cy, (Element)e) * k * a.Eff[e]));
                a.QiE[e] += take; got += take;
            }
            Induct(a, scale);
            a.LastGain = got;
            return got;
        }

        void Breakthrough(Agent a, int realm)
        {
            float oldLife = RealmLife[a.Realm];
            a.Realm = realm;
            a.Life += RealmLife[realm] - oldLife;
            string[] words = { "", "筑基成功", "丹田灵气凝为实质，结成金丹", "金丹反哺周身，灵体初成，结婴成功" };
            Did(a, Act.Breakthrough, null, words[realm]);
            Log($"{a.Name}（{a.TalentLabel}，{(int)a.Age} 岁）{words[realm]}", a, realm >= 2 || a.IsPlayer);
        }

        // ---------- 选地方、移动（剧本式，阶段 3 换成决策） ----------
        int CrowdAt(Agent a, float x, float y) { int n = 0; ForNear(x, y, 2, b => { if (b != a) n++; }); return n; }
        float CellValue(Agent a, int x, int y)
        {
            int crowd = CrowdAt(a, x, y);
            return (AbsorbRateHint(a, x, y) / (1 + 0.35f * crowd) + HerbLure(a, x, y)) * SocialFactor(a, x, y) * MarketFactor(a, crowd);
        }

        void ChooseTarget(Agent a)
        {
            float vis = RealmVision[a.Realm];
            float bestX = a.Tx, bestY = a.Ty;
            float bestV = CellValue(a, (int)a.Tx, (int)a.Ty) * 1.15f;
            void TryCell(float x, float y)
            {
                int ix = Math.Max(0, Math.Min(WorldField.GW - 1, (int)Math.Round(x))), iy = Math.Max(0, Math.Min(WorldField.GH - 1, (int)Math.Round(y)));
                float v = CellValue(a, ix, iy);
                if (v > bestV) { bestV = v; bestX = ix; bestY = iy; }
            }
            for (int i = 0; i < 10; i++) { float ang = Rand(0, (float)Math.PI * 2), d = Rand(0, vis); TryCell(a.X + (float)Math.Cos(ang) * d, a.Y + (float)Math.Sin(ang) * d); }
            foreach (var v in Field.Veins)
            {
                if (a.Eff[(int)v.E] <= 0 || Hypot(v.X - a.X, v.Y - a.Y) > vis + 6) continue;
                TryCell(v.X + Rand(-3, 3), v.Y + Rand(-3, 3));
            }
            ExtraCandidates(a, TryCell);
            if (bestV < 0.05f)
            {
                float ang = Rand(0, (float)Math.PI * 2), d = Rand(vis, vis * 2.5f);
                bestX = Math.Max(0, Math.Min(WorldField.GW - 1, a.X + (float)Math.Cos(ang) * d));
                bestY = Math.Max(0, Math.Min(WorldField.GH - 1, a.Y + (float)Math.Sin(ang) * d));
            }
            a.Tx = bestX + 0.5f; a.Ty = bestY + 0.5f;
        }

        void Move(Agent a)
        {
            float dx = a.Tx - a.X, dy = a.Ty - a.Y, d = Hypot(dx, dy), sp = RealmSpeed[a.Realm];
            if (d <= sp) { a.X = a.Tx; a.Y = a.Ty; }
            else { a.X += dx / d * sp; a.Y += dy / d * sp; }
            a.X = Math.Max(0, Math.Min(WorldField.GW - 0.01f, a.X));
            a.Y = Math.Max(0, Math.Min(WorldField.GH - 0.01f, a.Y));
        }

        // ---------- 生死 ----------
        public event Action<Agent, Agent> OnDeath;   // (死者, 凶手)
        public void Die(Agent a, string cause, Agent killer = null)
        {
            if (!a.Alive) return;
            a.Alive = false; a.Cause = cause; a.DeathTick = Field.Tick;
            if (killer != null) { killer.Kills++; Stat.Killed++; }
            else if (cause == "breakthrough") Stat.Breakthrough++;
            else Stat.Old++;
            ReleaseBody(a);            // 一身灵气散回天地，谁也拿不走
            DeathItems(a, killer);     // 任务 11 换成「随身之物全落在原地」
            if (a.Opened > 0 || killer != null || a.IsPlayer)
            {
                string how = killer != null ? $"死于 {killer.Name} 之手" : cause == "breakthrough" ? $"冲击{(a.Realm == 1 ? "金丹" : "元婴")}失败，身死道消" : "寿元耗尽";
                Log($"{a.RealmName} {a.Name}（{(int)a.Age} 岁）{how}", a, a.Realm >= 2 || a.IsPlayer);
            }
            OnDeath?.Invoke(a, killer);
        }

        // 开天第一批人（初始条件，不是世界规则）：全是 16–40 岁、窍穴未开的人，落脚在几处聚落附近；之后「镇」不再有任何作用
        void InitAgents()
        {
            for (int i = 0; i < TargetPop; i++)
            {
                float x, y;
                if (Field.Towns.Count > 0) { var t = Field.Towns[RandInt(0, Field.Towns.Count - 1)]; x = t.X + Rand(-4, 4); y = t.Y + Rand(-4, 4); }
                else { x = Rand(2, WorldField.GW - 2); y = Rand(2, WorldField.GH - 2); }
                x = Math.Max(0, Math.Min(WorldField.GW - 0.01f, x)); y = Math.Max(0, Math.Min(WorldField.GH - 0.01f, y));
                NewAgent(x, y, Rand(16, 40));
            }
        }

        // 玩家每月由 3D 层决定是否打坐；其余规则照常
        public Func<Agent, bool> PlayerCultivates = a => a.Meditating;

        void StepAgents()
        {
            RebuildBuckets();
            foreach (var a in Agents.ToList())
            {
                if (!a.Alive) continue;
                a.Age += 1f / 12;
                if (a.Age >= a.Life) { Die(a, "old"); continue; }
                if (!a.IsPlayer)
                {
                    float ox = a.X, oy = a.Y;
                    if (!a.InRealtimeDuel)
                    {
                        if (--a.Retarget <= 0) { ChooseTarget(a); a.Retarget = RandInt(3, 6); }
                        Move(a);
                    }
                    Did(a, Hypot(a.X - ox, a.Y - oy) > 0.05f ? Act.Travel : Act.Cultivate);
                    Cultivate(a);
                }
                else if (PlayerCultivates(a)) Cultivate(a);
                if (!a.Alive) continue;
                AgentMonth(a);
            }
            StepSocial();
            Agents = Agents.Where(a => a.Alive).ToList();
            if (Field.Tick % 12 == 0)
                foreach (var id in ById.Where(kv => !kv.Value.Alive && Field.Tick - kv.Value.DeathTick > 600).Select(kv => kv.Key).ToList()) ById.Remove(id);
        }

        // 每人每月行动后（灵药、矿材、功法、炼丹、炼器、法宝灌注；剧本式，阶段 3 换成决策）
        void AgentMonth(Agent a)
        {
            a.Tolerance = Math.Max(0, a.Tolerance - TolDecay / 12);
            Harvest(a);
            if (!a.IsPlayer) ManageBag(a);
            Mine(a);
            TryInvent(a);
            Practice(a);
            a.Toxin = Math.Max(0, a.Toxin * 0.98f);
            TryAlchemy(a);
            if (!a.IsPlayer) EatPills(a);
            TryForge(a);
            if (!a.IsPlayer) ChargeArts(a);
        }

        public string Summary()
        {
            var byRealm = new int[4]; int mortal = 0;
            foreach (var a in Agents) { if (a.Opened == 0) mortal++; else byRealm[a.Realm]++; }
            float tot = 0;
            for (int e = 0; e < 5; e++) foreach (var v in Field.Field[e]) tot += v;
            return $"{Agents.Count} 人：凡人 {mortal}　{string.Join("　", RealmNames.Select((n, i) => $"{n} {byRealm[i]}"))}　｜　天地灵气 {tot:F0}　｜　累计：寿终 {Stat.Old}　被杀 {Stat.Killed}　突破身死 {Stat.Breakthrough}　斗法 {Stat.Fights}　拜师 {Stat.Apprentices}";
        }
    }
}
```

- [ ] **Step 9：其余模拟层文件逐处替换**

`Assets/Scripts/Sim/WorldSim.Items.cs`：
1. 第 43–45 行（`HerbValueFor` 和 `HerbWorth`）换成：
   ```csharp
        // 对某人而言，一株草木能吸进多少灵气（设计稿 1.8：每属性 × 自己的吸纳效率）
        public static float HerbWorth(Agent a, HerbItem h) { float s = 0; for (int e = 0; e < 5; e++) s += h.Q[e] * Math.Min(1f, a.Eff[e]); return s; }
        public static float HerbShare(Agent a, HerbItem h) => h.P > 0 ? HerbWorth(a, h) / h.P : 0;
   ```
2. `SpawnHerbs` 里的 `Herbs.Add(new HerbItem { ..., E = v.E, P = 1, Age = 0, Sp = PickSpecies(v.E) });` 换成：
   ```csharp
                var nh = new HerbItem { Id = _herbNextId++, X = x, Y = y, Fx = Rand(0.15f, 0.85f), Fy = Rand(0.15f, 0.85f), Age = 0, M = 0.5f, Sp = PickSpecies(v.E) };
                nh.Q[(int)v.E] = 1;
                Herbs.Add(nh);
   ```
3. `GrowHerbs` 里的 `if (h.P < HerbMaxP) h.P += Field.Absorb(h.X, h.Y, h.E, Field.At(h.X, h.Y, h.E) * HerbDraw);` 换成：
   ```csharp
                if (h.P < HerbMaxP) h.Q[(int)h.E] += Field.Absorb(h.X, h.Y, h.E, Field.At(h.X, h.Y, h.E) * HerbDraw);   // 任务 7 换成沾染物理
   ```
4. `InitItems` 里的 `foreach (var h in Herbs) h.P = Math.Min(HerbMaxP, h.Age * Rand(2, 8));` 换成：
   ```csharp
            foreach (var h in Herbs) h.Q[(int)h.E] = Math.Min(HerbMaxP, h.Age * Rand(2, 8));   // 任务 7 换成沾染物理
   ```
5. `Consume` 整个方法换成：
   ```csharp
        public float Consume(Agent a, HerbItem h)
        {
            float got = Ingest(a, h.Q, 1 / (1 + a.Tolerance));   // 耐药：药效打折；吸不进的散回天地
            a.Tolerance += 1;
            HerbsConsumed++;
            return got;
        }
   ```
6. `ManageBag` 里的 `float v = HerbValueFor(a, a.Bag[i].E);` 换成 `float v = HerbShare(a, a.Bag[i]);`。

`Assets/Scripts/Sim/WorldSim.Social.cs`：
1. 第 37 行 `ShareElement` 换成：
   ```csharp
        static bool ShareElement(Agent a, Agent b) { for (int e = 0; e < 5; e++) if (a.InnateCap(e) > 0 && b.InnateCap(e) > 0) return true; return false; }
   ```
2. 第 59 行 `HasSurplus` 换成：
   ```csharp
        bool HasSurplus(Agent a) => a.Bag.Any(h => HerbShare(a, h) < 0.3f);
   ```

`Assets/Scripts/Sim/WorldSim.Crafts.cs`：
1. `TryAlchemy` 里炸炉的 `a.Qi *= 0.85f;` 换成 `LoseQi(a, 0.15f);   // 反震：存量散一成五回天地`。
2. `EatPill` 整个方法换成：
   ```csharp
        public PillEffect EatPill(Agent a, Pill p)
        {
            var r = Furnace.Take(p, a.LG);
            float got = Ingest(a, p.Q, 1 / (1 + a.Tolerance));   // 吸不进的散回天地
            a.Toxin += r.Toxin;
            a.Life -= r.Harm * 0.1f;   // 寒热伤经脉，折损寿元
            a.Tolerance += 1;
            PillsEaten++;
            r.Gained = got;
            return r;
        }
   ```

`Assets/Scripts/Sim/WorldSim.Combat.cs`：
1. 文件头注释第 9–10 行改成：
   ```csharp
//   斗法用体内五份灵气存量（× 40 换成斗法单位）；斗法只耗灵气；用掉的灵气散回当地灵气场
//   神识由身体开发算出（Agent.Shenshi）；肉身 = 100 + 金丹 + 100 × 肉身浓度
   ```
2. `AgentFighter` 里的
   ```csharp
            float pool = Math.Max(0, a.Mana) * ManaToDuel;
            var f = new Fighter { Id = a, S = a.Shenshi, HpMax = 100 + a.Core, Aggr = a.Traits.Aggr, Caution = a.Traits.Caution, KillIntent = killIntent, WuxingOn = WuxingOn };
            Array.Copy(a.Counts, f.Counts, 5);
            for (int e = 0; e < 5; e++) f.Pools[e] = pool * a.Counts[e] / Xue;
   ```
   换成
   ```csharp
            var f = new Fighter { Id = a, S = a.Shenshi, HpMax = HpMax(a), Aggr = a.Traits.Aggr, Caution = a.Traits.Caution, KillIntent = killIntent, WuxingOn = WuxingOn };
            Array.Copy(a.Counts, f.Counts, 5);
            for (int e = 0; e < 5; e++) f.Pools[e] = Math.Max(0, a.QiE[e]) * ManaToDuel;
   ```
   并在 `AgentFighter` 前加一行：
   ```csharp
        // 肉身：底子 100 + 金丹 + 淬体（肉身浓度越高越扛打）
        public static float HpMax(Agent a) => 100 + a.Core + 100 * a.Rho;
   ```
3. `ApplyDuel` 里的 `a.Mana = Math.Max(0, a.Mana - spentWorld);` 换成 `Deposit(a, DrawQi(a, spentWorld));   // 用掉的灵气散回当地`；并把末尾
   ```csharp
                float back = spentWorld + artWorld;
                if (back > 0) { int cx = (int)a.X, cy = (int)a.Y; for (int e = 0; e < 5; e++) if (a.Counts[e] > 0) Field.Deposit(cx, cy, (Element)e, back * a.Counts[e] / Xue); }
   ```
   换成
   ```csharp
                DepositSpread(a, artWorld);   // 法宝里用掉的灵气也散回当地
   ```
4. `ChargeArt` 里的
   ```csharp
            float amt = Math.Min((cap - it.Stored) / ManaToDuel, a.Mana * maxFrac);
            a.Mana -= amt;
   ```
   换成
   ```csharp
            float amt = Math.Min((cap - it.Stored) / ManaToDuel, a.QiE[e] * maxFrac);
            a.QiE[e] -= amt;
   ```

- [ ] **Step 10：跑测试**

Run: `Tests/Sim/run.sh`
Expected：编译通过；`MeridianTests`、`RulesTests`、`XueSimTests`、`SocialTests` 全部 `ok`，末行 `全部通过（23）`（7 + 2 + 8 + 5 + 任务 1 图测试已含在 7 里；以实际输出的数字为准，关键是没有 `FAIL`）。

若有编译错误：多半是某处还在用 `a.Mana`、`a.Foundation`、`a.KFactor`、`a.InnateEff`、`HerbValueFor`、`OpenCost`、`Advance`。用 `grep -n 'Mana\b\|Foundation\|KFactor\|InnateEff\|HerbValueFor\|OpenCost\|Advance(' Assets/Scripts/Sim/*.cs` 找出来，按本任务的对应关系改。

- [ ] **Step 11：检查点**——无头测试全过。

---
## 任务 4：拓宽、淬体、凝丹（设计稿 1.6 第 3–5 条）

**Files:**
- Modify: `Assets/Scripts/Sim/WorldSim.Xue.cs`（加 `Widen`）
- Modify: `Assets/Scripts/Sim/WorldSim.Body.cs`（加 `Temper`、`Condense`）
- Test: `Tests/Sim/BodyTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/BodyTests.cs`）**

```csharp
// 身体开发：拓宽、淬体、凝丹；冲关（任务 5）；饥饱（任务 9）；生育（任务 10）
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class BodyTests
{
    public static void Register()
    {
        T.Case("拓宽：容量 + 投入×w，w = 0.5/(现容量/天生容量)；越撑越难；天生大的占便宜；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 5, 10); a.QiE[1] = 5;
            var b = TH.Cultivator(s, 31, 30, 1, 20, 10); b.QiE[1] = 20;
            double t0 = TH.Total(s); float eff0 = a.Eff[1];
            T.Near(2.5, s.Widen(a, 10, 5), 1e-4, "第一次 w = 0.5");
            T.Near(7.5, a.XueCap[10], 1e-4, "容量 5 → 7.5");
            T.Near(2.5, a.QiE[1], 1e-4, "撑出来的空间里留着 2.5，其余散回");
            T.True(a.Eff[1] > eff0, "效率跟着变高");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            a.QiE[1] = 5;
            T.Near(5 * 0.5 / 1.5, s.Widen(a, 10, 5), 1e-4, "撑大后 w 变小");
            T.Near(2.5, s.Widen(b, 10, 5), 1e-4, "天生 20 的人第一次同样 +2.5");
            b.QiE[1] = 20;
            T.True(s.Widen(b, 10, 5) > 5 * 0.5f / 1.5f, "但他的 w 降得慢");
            T.Eq(0f, s.Widen(a, 11, 5), "没开的窍穴撑不了");
        });
        T.Case("拓宽压过红线：经脉受损，存量散三成，这个窍穴半年动不得", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 10, 10, 11);
            float q0 = a.Qi; double t0 = TH.Total(s);
            T.Eq(0f, s.Widen(a, 10, 5, 0.99f), "没撑开");
            T.True(s.Hurt(a, 10), "受损");
            T.Near(q0 * 0.7, a.Qi, 1e-3, "散三成");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            T.Eq(0f, s.Widen(a, 10, 5), "受损期间撑不了");
        });
        T.Case("淬体：打进肉身的比例 = 1/(1+ρ)，越浓越难；其余散回；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11);
            double t0 = TH.Total(s);
            T.Near(60, s.Temper(a, 60), 1e-3, "ρ=0 时全进");
            T.Near(1, a.Rho, 1e-4, "ρ = 60/60");
            T.Near(30, s.Temper(a, 60), 1e-3, "ρ=1 时进一半");
            T.Near(200 - 120, a.Qi, 1e-3, "存量少了 120");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("凝丹：筑基前不行；筑基凝在丹田、结丹后长金丹；一成散回；守恒", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11);
            T.Eq(0f, s.Condense(a, 50), "练气不能凝丹");
            a.Realm = 1; double t0 = TH.Total(s);
            T.Near(45, s.Condense(a, 50), 1e-3, "九成凝住");
            T.Near(45, a.Dantian, 1e-3, "在丹田");
            a.Realm = 2; s.Condense(a, 50);
            T.Near(45, a.Core, 1e-3, "结丹以后长金丹");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误 `'WorldSim' does not contain a definition for 'Widen'`（以及 `Temper`、`Condense`）。

- [ ] **Step 3：在 `WorldSim.Xue.cs` 的 `Guide` 方法后面加**

```csharp
        public const float WidenK = 0.5f;
        // 拓宽效率：越撑越难（现容量 / 天生容量 越大，w 越小）
        public static float WidenW(Agent a, int i) => a.XueCap0[i] > 0 && a.XueCap[i] > 0 ? WidenK / (a.XueCap[i] / a.XueCap0[i]) : 0;

        // 拓宽：从该窍穴属性的存量里取 q 压进已开的窍穴 i，容量 + q×w（这份灵气留在撑出来的新空间里），其余散回脚下。
        // 压力过红线则经脉受损（同冲穴）。返回容量增量
        public float Widen(Agent a, int i, float q, float pressure = GuideLow)
        {
            if (i < 0 || i >= Xue || !a.IsOpen(i) || Hurt(a, i) || q <= 0) return 0;
            int e = a.XueElem[i];
            if (pressure > Redline(a))
            {
                LoseQi(a, 0.3f);
                a.XueHurtUntil[i] = Field.Tick + HurtMonths;
                if (a.IsPlayer) Log($"拓宽「{Meridians.Names[i]}」用力过猛，经脉受损", a);
                return 0;
            }
            q = Math.Min(q, a.QiE[e]);
            if (q <= 0) return 0;
            float dc = q * WidenW(a, i);
            a.QiE[e] -= q;
            a.XueCap[i] += dc;
            a.QiE[e] += dc;
            Field.Deposit((int)a.X, (int)a.Y, (Element)e, q - dc);
            RecalcEff(a);
            return dc;
        }
```

- [ ] **Step 4：在 `WorldSim.Body.cs` 的 `ReleaseBody` 后面加**

```csharp
        // ---------- 淬体、凝丹 ----------
        public const float DanLoss = 0.10f;

        // 淬体：按存量比例取 q 灵气打进肉身；进得去的比例 = 1/(1+ρ)（越浓越难，不设硬上限），其余散回脚下。返回打进去的量
        public float Temper(Agent a, float q)
        {
            var d = DrawQi(a, q);
            float tot = 0; foreach (var v in d) tot += v;
            float f = 1 / (1 + a.Rho), inb = tot * f;
            a.Body += inb;
            for (int e = 0; e < 5; e++) d[e] *= 1 - f;
            Deposit(a, d);
            return inb;
        }

        // 凝丹（筑基以后）：按存量比例取 q 灵气注入丹田；筑基期凝在丹田（Dantian），结丹以后金丹变大（Core）。只进不出，一成散回脚下。返回凝住的量
        public float Condense(Agent a, float q)
        {
            if (a.Realm < 1) return 0;
            var d = DrawQi(a, q);
            float tot = 0; foreach (var v in d) tot += v;
            float keep = tot * (1 - DanLoss);
            if (a.Realm == 1) a.Dantian += keep; else a.Core += keep;
            for (int e = 0; e < 5; e++) d[e] *= DanLoss;
            Deposit(a, d);
            return keep;
        }
```

- [ ] **Step 5：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`BodyTests` 四个用例 `ok`，没有 `FAIL`。

- [ ] **Step 6：检查点**——无头测试全过。

---

## 任务 5：冲关（设计稿 1.7）

**Files:**
- Modify: `Assets/Scripts/Sim/WorldSim.Body.cs`（加冲关）
- Test: `Tests/Sim/BodyTests.cs`（在 `Register()` 末尾追加用例）

- [ ] **Step 1：在 `BodyTests.Register()` 末尾追加**

```csharp
        T.Case("筑基：已开容量合计 ≥ 100 且存满才能冲；成功率 0.9；心魔每多一个减半；失败散一半回天地", () =>
        {
            var s = TH.Sim();
            int[] ten = { 10, 11, 13, 12, 8, 6, 4, 2, 0, 1 };
            var nine = TH.Cultivator(s, 30, 30, 1, 10, ten.Take(9).ToArray());
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(nine), "容量 90 不够");
            var notFull = TH.Cultivator(s, 30, 30, 1, 10, ten); notFull.QiE[1] -= 1;
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(notFull), "没存满");
            int ok = 0, okX = 0, n = 2000;
            for (int k = 0; k < n; k++)
            {
                var a = TH.Cultivator(s, 30, 30, 1, 10, ten);
                if (s.TryBreakthrough(a) == WorldSim.BreakResult.Success) { ok++; T.Eq(1, a.Realm, "筑基"); T.True(a.Life > 150, "寿元按筑基"); }
                var b = TH.Cultivator(s, 30, 30, 1, 10, ten); b.Xinmo = 1;
                if (s.TryBreakthrough(b) == WorldSim.BreakResult.Success) okX++;
            }
            T.True(ok > n * 0.87 && ok < n * 0.93, $"成功率 {ok / (float)n}");
            T.True(okX > n * 0.41 && okX < n * 0.49, $"一个心魔 {okX / (float)n}");
            for (int k = 0; k < 200; k++)
            {
                var c = TH.Cultivator(s, 30, 30, 1, 10, ten); c.Xinmo = 30;   // 几乎必败
                double t0 = TH.Total(s); float q0 = c.Qi;
                if (s.TryBreakthrough(c) != WorldSim.BreakResult.Failed) continue;
                T.Near(q0 * 0.5, c.Qi, 1e-3, "失败散一半"); T.Eq(0, c.Realm, "还是练气");
                T.Near(t0, TH.Total(s), 1e-2, "散去的回到天地");
                break;
            }
        });
        T.Case("结丹：丹田 ≥ DanBase 才能冲；成功率 (0.4+0.6×min(1,ρ/ρ₁))", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); a.Realm = 1; a.Dantian = WorldSim.DanBase - 1;
            T.Eq(WorldSim.BreakResult.NotReady, s.TryBreakthrough(a), "丹田不够");
            a.Dantian = WorldSim.DanBase;
            T.Near(0.4, s.BreakChance(a), 1e-5, "ρ = 0");
            a.Body = WorldSim.Rho1 * WorldSim.BodyMass;
            T.Near(1, s.BreakChance(a), 1e-5, "ρ 到 ρ₁ 就到顶");
            T.Eq(WorldSim.BreakResult.Success, s.TryBreakthrough(a), "必成");
            T.Eq(2, a.Realm, "金丹");
            var b = TH.Cultivator(s, 30, 30); b.Realm = 2; b.Core = WorldSim.YingBase;
            T.Near(0.3, s.BreakChance(b), 1e-5, "结婴 ρ = 0");
        });
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误 `'WorldSim' does not contain a definition for 'TryBreakthrough'`。

- [ ] **Step 3：在 `WorldSim.Body.cs` 的 `Condense` 后面加**

```csharp
        // ---------- 冲关：什么时候冲由人自己决定（阶段 3），这里只管冲了会怎样 ----------
        public const float Z = 100;                 // 筑基所需的已开窍穴容量合计
        public const float Rho1 = 2, Rho2 = 6;      // 结丹、结婴成功率到顶时的肉身浓度
        public enum BreakResult { NotReady, Success, Failed, Died }

        public bool BreakReady(Agent a) => a.Realm switch
        {
            0 => a.Opened > 0 && a.CapSum >= Z && a.Qi >= a.CapSum - 1e-3f,
            1 => a.Dantian >= DanBase,
            2 => a.Core >= YingBase,
            _ => false,
        };

        // 成功率（条件不够为 0）；心魔每多一个减半，永不消退
        public float BreakChance(Agent a)
        {
            if (!BreakReady(a)) return 0;
            float x = (float)Math.Pow(0.5, a.Xinmo);
            return a.Realm switch
            {
                0 => 0.9f * x,
                1 => (0.4f + 0.6f * Math.Min(1, a.Rho / Rho1)) * x,
                _ => (0.3f + 0.6f * Math.Min(1, a.Rho / Rho2)) * x,
            };
        }

        public BreakResult TryBreakthrough(Agent a)
        {
            if (!a.Alive || !BreakReady(a)) return BreakResult.NotReady;
            if (Rand() < BreakChance(a)) { Breakthrough(a, a.Realm + 1); return BreakResult.Success; }
            switch (a.Realm)
            {
                case 0:
                    LoseQi(a, 0.5f);
                    Log($"{a.Name} 冲击筑基失败，体内灵气散去一半", a, a.IsPlayer);
                    return BreakResult.Failed;
                case 1:
                {
                    if (Rand() < 0.25) { Die(a, "breakthrough"); return BreakResult.Died; }
                    float lost = a.Dantian * 0.5f; a.Dantian -= lost; DepositSpread(a, lost); a.Life -= 5;
                    Log($"{a.Name} 结丹失败，丹田灵气溃散一半，折寿五年", a, a.IsPlayer);
                    return BreakResult.Failed;
                }
                default:
                {
                    if (Rand() < 0.4) { Die(a, "breakthrough"); return BreakResult.Died; }
                    float lost = a.Core * 0.4f; a.Core -= lost; DepositSpread(a, lost); a.Life -= 20;
                    Log($"{a.Name} 冲击元婴失败，金丹受损，折寿二十年", a, a.IsPlayer);
                    return BreakResult.Failed;
                }
            }
        }
```

- [ ] **Step 4：跑测试**

Run: `Tests/Sim/run.sh`
Expected：两个冲关用例 `ok`，没有 `FAIL`。

- [ ] **Step 5：检查点**——无头测试全过。

---
## 任务 6：眼睛与神识（设计稿第 2 节）

**Files:**
- Create: `Assets/Scripts/Sim/WorldSim.Sense.cs`
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `Felt`）
- Test: `Tests/Sim/SenseTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/SenseTests.cs`）**

```csharp
// 感知：眼睛人人都有；神识 = 调度灵气探查，花灵气、压过护体才看得透、被探的人会察觉、探不到随身之物
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SenseTests
{
    public static void Register()
    {
        T.Case("眼睛：范围内看得见在做什么；太远看不见", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 20, TH.None(), 0); var b = TH.Person(s, 35, 30, 20, TH.None(), 0);
            s.Did(b, Act.Harvest, null, "采药");
            var v = s.Look(a, b);
            T.True(v != null && v.Doing == Act.Harvest && v.Note == "采药", "看见他在采药");
            var far = TH.Person(s, 30 + WorldSim.EyeRange + 1, 30, 20, TH.None(), 0);
            T.True(s.Look(a, far) == null, "太远");
        });
        T.Case("神识：凡人探不了；花灵气（散回天地）；力道压不过护体就探不透", () =>
        {
            var s = TH.Sim();
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30, 1, 10, 10);   // b：存量 10，护体 10
            T.True(s.Probe(m, b, 5) == null, "凡人没有神识");
            double t0 = TH.Total(s);
            var r = s.Probe(a, b, 5);
            T.Near(25, a.Qi, 1e-4, "花了 5");
            T.Near(t0, TH.Total(s), 1e-2, "花掉的散回天地");
            T.True(!r.Through, "力道 5×神识/100 ≈ 3.6 < 护体 10：探不透");
            r = s.Probe(a, b, 20);
            T.True(r.Through && r.Cultivator && Math.Abs(r.CapSum - 10) < 1e-3, "加大力道：看出他开了一窍、容量 10");
        });
        T.Case("神识：被探的人体内有灵气就察觉，知道是谁；凡人察觉不到；随身之物探不到", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30, 1, 10, 10);
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            s.Probe(a, b, 1); s.Probe(a, m, 1);
            T.True(b.Felt.Any(f => f.who == a.Id), "他察觉了");
            T.True(m.Felt.Count == 0, "凡人察觉不到");
            T.True(s.Probe(a, m, 1).Through && !s.Probe(a, m, 1).Cultivator, "看得出他是凡人");
            T.True(typeof(ProbeResult).GetFields().All(f => !f.FieldType.IsGenericType && !f.FieldType.IsArray), "探查结果里没有随身之物");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误 `'WorldSim' does not contain a definition for 'Look'`。

- [ ] **Step 3：`Agent.cs` 里 `public int Xinmo;` 那行后面加**

```csharp
        public List<(int who, long tick)> Felt = new List<(int, long)>();   // 察觉到被谁神识探查
```

- [ ] **Step 4：新建 `Assets/Scripts/Sim/WorldSim.Sense.cs`**

```csharp
// 世界模拟 · 感知（设计稿第 2 节）
//   眼睛：人人都有，范围内的人在哪、在做什么、大致年纪都看得见；修为、身家看不见
//   神识：调度灵气去探查。每次都要花灵气（用掉的散回天地），力道 = 投入 × 神识 / 100，随距离衰减；
//         压过对方护体（灵气存量 × (1 + 肉身浓度)）才看得出对方的身体开发程度；对方体内有灵气就会察觉。随身之物探不到。
// 什么时候看、探谁、花多少，由人自己决定（阶段 2、3）。
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class Sight { public int Id; public float X, Y; public Act Doing; public string Note; public int Age; }
    public sealed class ProbeResult { public bool Through; public bool Cultivator; public int Realm; public float CapSum, Rho; }

    public sealed partial class WorldSim
    {
        public const float EyeRange = 12;   // 格

        public Sight Look(Agent a, Agent b)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
            if (Hypot(a.X - b.X, a.Y - b.Y) > EyeRange) return null;
            bool now = b.DoingTick == Field.Tick;
            return new Sight { Id = b.Id, X = b.X, Y = b.Y, Doing = now ? b.Doing : Act.None, Note = now ? b.DoingNote : null, Age = (int)b.Age };
        }

        public static float Guard(Agent b) => b.Qi * (1 + b.Rho);

        public ProbeResult Probe(Agent a, Agent b, float q)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
            if (a.Shenshi <= 0 || a.Qi <= 0 || q <= 0) return null;
            float dm = Hypot(a.X - b.X, a.Y - b.Y) * WorldField.CellMeters;
            if (dm > QiRules.ShenshiMaxRange) return null;
            var d = DrawQi(a, q);
            float spent = 0; foreach (var v in d) spent += v;
            Deposit(a, d);
            float force = spent * a.Shenshi / 100f / QiRules.DistFactor(dm);
            if (b.Qi > 0) b.Felt.Add((a.Id, Field.Tick));
            var r = new ProbeResult { Through = force > Guard(b) };
            if (r.Through) { r.Cultivator = b.Opened > 0; r.Realm = b.Realm; r.CapSum = b.CapSum; r.Rho = b.Rho; }
            return r;
        }
    }
}
```

- [ ] **Step 5：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`SenseTests` 三个用例 `ok`，没有 `FAIL`。

- [ ] **Step 6：检查点**——无头测试全过。

---

## 任务 7：地力、四季与万物沾染灵气（设计稿 3、4.3；本计划 0.3 第 2–6 条）

**Files:**
- Create: `Assets/Scripts/Sim/WorldSim.Food.cs`（本任务只放地力与四季）
- Create: `Assets/Scripts/Sim/WorldSim.Spirit.cs`
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`Init`、`Step`）
- Modify: `Assets/Scripts/Sim/WorldSim.Items.cs`（草木生长、采矿带灵气）
- Modify: `Assets/Scripts/Sim/WorldSim.Crafts.cs`（丹炉守恒、炼器耗矿散灵）
- Modify: `Tests/Sim/TH.cs`（`Sim()` 生成地力；`Total()` 加上万物所含）
- Test: `Tests/Sim/SpiritTests.cs`（新建）

- [ ] **Step 1：改 `Tests/Sim/TH.cs`**

把 `Sim` 和 `Total` 两行换成：
```csharp
    public static WorldSim Sim(int seed = 5) { var f = new WorldField { Seed = seed }; f.Init(); var s = new WorldSim(f); s.InitFertility(); return s; }
    // 天地 + 所有人体内 + 万物所含（草木、矿、丹药、法宝、食物、地上的东西）的灵气总量
    public static double Total(WorldSim s) { double t = FieldSum(s) + s.ThingsQi(); foreach (var a in s.Agents) t += WorldSim.BodyQi(a); return t; }
```

- [ ] **Step 2：写测试（新建 `Tests/Sim/SpiritTests.cs`）**

```csharp
// 灵物：万物沾染所在格的灵气，趋向平衡、守恒；草木随地力生长；服用、丹炉、炼器、采矿都守恒
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SpiritTests
{
    static readonly float[] One = { 1, 1, 1, 1, 1 };
    public static void Register()
    {
        T.Case("四季与地力：1–3 月春 … 10–12 月冬；地力在 0–1 之间、有肥有瘦", () =>
        {
            var s = TH.Sim();
            T.Eq(1, s.Month, "开天是正月"); T.Eq(0, s.Season, "春");
            s.Field.Tick = 8; T.Eq(9, s.Month, "九月"); T.Eq(2, s.Season, "秋");
            T.True(s.Fertility.All(v => v >= 0 && v <= 1), "范围");
            T.True(s.Fertility.Max() - s.Fertility.Min() > 0.4f, "有肥有瘦");
        });
        T.Case("沾染：东西在灵气浓处吸、到稀处散；趋向 S×亲和×浓度×质量；每一步守恒", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Wood);
            int x = (int)vx, y = (int)vy; var q = new float[5];
            double worst = 0;
            for (int k = 0; k < 400; k++)
            {
                double t0 = TH.FieldSum(s) + q.Sum();
                s.Soak(x, y, q, One, 1, 3, 0.04f);
                worst = Math.Max(worst, Math.Abs(TH.FieldSum(s) + q.Sum() - t0));
            }
            T.True(worst < 1e-2, $"守恒（最大偏差 {worst}）");
            T.Near(3 * s.Field.At(x, y, Element.Wood), q[1], 3 * s.Field.At(x, y, Element.Wood) * 0.05, "趋向平衡含量");
            float rich = q[1];
            for (int k = 0; k < 400; k++) s.Soak(0, 0, q, One, 1, 3, 0.04f);
            T.True(q[1] < rich * 0.2f, "离开灵气浓处，慢慢散掉");
        });
        T.Case("草木按药种亲和沾染：青灵草只吸木气", () =>
        {
            var s = TH.Sim(); var (vx, vy) = TH.VeinOf(s, Element.Fire);
            var h = new HerbItem { Sp = "qingling", M = 2 };
            for (int k = 0; k < 200; k++) s.Soak((int)vx, (int)vy, h.Q, WorldSim.HerbAff(h.Sp), h.M, WorldSim.HerbS, WorldSim.HerbK);
            T.Near(0, h.Q[3], 1e-6, "火脉旁也不吸火气");
            T.True(h.Q[1] >= 0, "只可能吸木气");
        });
        T.Case("开天：草木随地力长，一格最多一株；矿点在灵脉附近；每月沾染守恒", () =>
        {
            var s = TH.Sim(); s.Init();
            T.True(s.Herbs.Count > 300, $"草木 {s.Herbs.Count} 株");
            T.Eq(s.Herbs.Count, s.Herbs.Select(h => h.Y * WorldField.GW + h.X).Distinct().Count(), "一格一株");
            float herbFert = s.Herbs.Average(h => s.FertAt(h.X, h.Y));
            T.True(herbFert > s.Fertility.Average(), $"长在肥处（{herbFert:F2} > {s.Fertility.Average():F2}）");
            T.True(s.Ores.Count > 0, "有矿点");
            double t0 = TH.Total(s);
            s.StepSpirit();
            T.Near(t0, TH.Total(s), 1e-1, "沾染一个月：守恒");
        });
        T.Case("服用：修士只吸进自己有已开窍穴的属性、按吸纳效率；凡人全吸不进；吸不进的散回", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30, 1, 100, 10, 11); for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            var m = TH.Person(s, 30, 30, 20, TH.None(), 0);
            var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = 50; h.Q[3] = 50;
            a.Bag.Add(h); double t0 = TH.Total(s); a.Bag.Remove(h);
            float got = s.Consume(a, h);
            T.Near(50 * Math.Min(1, a.Eff[1]), got, 1e-3, "只吸木、按效率");
            T.Near(0, a.QiE[3], 1e-9, "火的一点不进");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            var h2 = new HerbItem { Sp = "qingling", M = 1 }; h2.Q[1] = 50;
            T.Near(0, s.Consume(m, h2), 1e-9, "凡人吸不进");
        });
        T.Case("丹炉守恒：丹药所含 + 散回的 = 药材所含", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); a.Realm = 1;
            for (int k = 0; k < 3; k++) { var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = 30; a.Bag.Add(h); }
            var r = new Recipe { Fire1 = 260, T1 = 30, Fire2 = 120, Tc = 20 }; r.Herbs.Add(("qingling", 3));
            double t0 = TH.Total(s);
            var used = WorldSim.TakeHerbs(a, r.Herbs);
            T.Eq(3, used.Count, "取出三株");
            var p = WorldSim.Brew(a.Shenshi, r, out bool exploded);
            s.SettleBrew(a, used, WorldSim.TableQi(r.Herbs), exploded ? null : p);
            if (p != null && !exploded) for (int i = 0; i < p.Count; i++) a.Pills.Add(p);
            T.Near(t0, TH.Total(s), 1e-2, $"守恒（成丹 {p != null && !exploded}）");
        });
        T.Case("采矿带走矿点所含的灵气；炼器耗掉的矿料，所含灵气散回当地", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            var o = new OreSpot { Id = 1, X = 30, Y = 30, MatId = "lingyu", N = 2 }; o.Q[4] = 40; s.Ores.Add(o);
            double t0 = TH.Total(s);
            T.Eq(2, s.PickOre(a, o), "采到两份");
            T.Near(40, a.Ores[0].Q[4], 1e-4, "灵气跟着走");
            s.UseOres(a, new[] { ("lingyu", 1) });
            T.Near(20, a.Ores[0].Q[4], 1e-4, "用掉一份，剩一半");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
    }
}
```

- [ ] **Step 3：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`InitFertility`、`ThingsQi`、`Soak`、`Month` 等不存在）。

- [ ] **Step 4：新建 `Assets/Scripts/Sim/WorldSim.Food.cs`**

```csharp
// 世界模拟 · 地力、四季（任务 7）；野生谷果、采集、种植、腐坏（任务 8）
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public readonly float[] Fertility = new float[WorldField.GW * WorldField.GH];   // 地力 0–1
        public int Month => (int)(Field.Tick % 12) + 1;                                 // 1–12
        public int Season => (Month - 1) / 3;                                            // 0 春 1 夏 2 秋 3 冬
        public static readonly string[] SeasonNames = { "春", "夏", "秋", "冬" };
        public bool Growing => Month <= 6;                                               // 春夏生长
        public float FertAt(int x, int y) => WorldField.InMap(x, y) ? Fertility[WorldField.Idx(x, y)] : 0;

        // 开天：值噪声生成地力（两层：大块肥瘦 + 小块起伏）
        public void InitFertility()
        {
            int gw = WorldField.GW, gh = WorldField.GH;
            float[] Layer(int step)
            {
                int nx = gw / step + 2, ny = gh / step + 2;
                var g = new float[nx * ny];
                for (int i = 0; i < g.Length; i++) g[i] = (float)Rand();
                var o = new float[gw * gh];
                for (int y = 0; y < gh; y++)
                    for (int x = 0; x < gw; x++)
                    {
                        float fx = x / (float)step, fy = y / (float)step;
                        int ix = (int)fx, iy = (int)fy;
                        float tx = fx - ix, ty = fy - iy;
                        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                        float a = g[iy * nx + ix], b = g[iy * nx + ix + 1], c = g[(iy + 1) * nx + ix], d = g[(iy + 1) * nx + ix + 1];
                        o[y * gw + x] = (a + (b - a) * tx) + ((c + (d - c) * tx) - (a + (b - a) * tx)) * ty;
                    }
                return o;
            }
            var l1 = Layer(12); var l2 = Layer(4);
            for (int i = 0; i < Fertility.Length; i++) Fertility[i] = Math.Max(0, Math.Min(1, (0.7f * l1[i] + 0.3f * l2[i] - 0.5f) * 1.8f + 0.5f));
        }
    }
}
```

- [ ] **Step 5：新建 `Assets/Scripts/Sim/WorldSim.Spirit.cs`**

```csharp
// 世界模拟 · 灵物：万物沾染灵气（设计稿第 3 节）
//   东西所含灵气趋向平衡含量 = 浓缩倍数 S × 属性亲和 × 所在格该属性浓度 × 质量；少了从场里吸，多了散回场里，每月走差额的 k 倍。
//   灵气越浓的地方沾染得越快、越多，所以灵脉附近灵物多；离开灵气浓处，灵物慢慢减效。总量守恒。
//   「灵物」只是叫法：物理上就是「东西 + 含有多少灵气（按属性分）」。丹药、法宝、玉简不参与。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float HerbS = 3, HerbK = 0.04f;    // 草木（每份）
        public const float FoodS = 0.02f, FoodK = 0.02f; // 谷果（每斤）
        public const float OreS = 2, OreK = 0.01f;       // 矿（每份）
        public static readonly float[] AllAff = { 1, 1, 1, 1, 1 };

        public void Soak(int x, int y, float[] q, float[] aff, float mass, float S, float k)
        {
            if (!WorldField.InMap(x, y)) return;
            for (int e = 0; e < 5; e++)
            {
                float d = (S * aff[e] * Field.At(x, y, (Element)e) * mass - q[e]) * k;
                if (d > 0) q[e] += Field.Absorb(x, y, (Element)e, d);
                else if (d < 0) { Field.Deposit(x, y, (Element)e, -d); q[e] += d; }
            }
        }

        // 药种的属性亲和 = 药种表里的灵气配比按最大值归一；矿料用炼器表里的 Aff
        static readonly Dictionary<string, float[]> _herbAff = new Dictionary<string, float[]>();
        public static float[] HerbAff(string sp)
        {
            if (_herbAff.TryGetValue(sp, out var a)) return a;
            var q = Rules.Herbs.Get(sp).Q; float m = q.Max();
            a = q.Select(v => m > 0 ? v / m : 0).ToArray();
            _herbAff[sp] = a;
            return a;
        }
        public static float[] OreAff(string matId) => Materials.Get(matId).Aff;

        void SoakHerb(int x, int y, HerbItem h) => Soak(x, y, h.Q, HerbAff(h.Sp), h.M, HerbS, HerbK);
        void SoakOre(int x, int y, string mat, int n, float[] q) => Soak(x, y, q, OreAff(mat), n, OreS, OreK);

        // 每月：野生草木、地上矿点、人身上带的草木和矿料（食物、地上的东西见任务 8、11）
        public void StepSpirit()
        {
            foreach (var h in Herbs) SoakHerb(h.X, h.Y, h);
            foreach (var o in Ores) SoakOre(o.X, o.Y, o.MatId, o.N, o.Q);
            foreach (var a in Agents)
            {
                if (!a.Alive) continue;
                int cx = (int)a.X, cy = (int)a.Y;
                foreach (var h in a.Bag) SoakHerb(cx, cy, h);
                foreach (var o in a.Ores) SoakOre(cx, cy, o.Id, o.N, o.Q);
            }
        }

        // 万物所含的灵气（守恒核算用）：草木、矿、人身上的丹药与法宝（食物、地上的东西见任务 8、11）
        public double ThingsQi()
        {
            double t = 0;
            foreach (var h in Herbs) t += h.P;
            foreach (var o in Ores) t += o.Q.Sum();
            foreach (var a in Agents)
            {
                foreach (var h in a.Bag) t += h.P;
                foreach (var o in a.Ores) t += o.Q.Sum();
                foreach (var p in a.Pills) t += p.Total;
                foreach (var it in a.Arts) t += it.Stored / ManaToDuel;
                if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item)) t += a.Formation.Item.Stored / ManaToDuel;
            }
            return t;
        }
    }
}
```

- [ ] **Step 6：`WorldSim.cs` 接上**

1. `Init()` 里 `InitAgents();` 前面加一行 `InitFertility();`。
2. `Step()` 里 `StepItems();` 换成 `StepItems(); StepSpirit();`。

- [ ] **Step 7：`WorldSim.Items.cs` 改草木与矿**

1. 常量段 `const int HerbCap = 260;` 和 `const float HerbSpawn = 0.45f, HerbDraw = 0.04f, HerbMaxP = 300;` 两行换成：
   ```csharp
        const float HerbSpawnK = 0.003f, HerbLife = 60;   // 空格每个生长月长出一株的概率 = 地力 × 0.003；草木寿限 60 年
   ```
2. `SpawnHerbs`、`GrowHerbs` 整体换成：
   ```csharp
        // 生长月里，空格以「地力 × 0.003」的概率长出一株，药种随机；一格最多一株
        void SpawnHerbs(bool growing)
        {
            if (!growing) return;
            var has = new bool[WorldField.GW * WorldField.GH];
            foreach (var h in Herbs) has[WorldField.Idx(h.X, h.Y)] = true;
            for (int i = 0; i < has.Length; i++)
            {
                if (has[i] || Rand() >= Fertility[i] * HerbSpawnK) continue;
                var sp = Rules.Herbs.All[RandInt(0, Rules.Herbs.All.Length - 1)].Id;
                Herbs.Add(new HerbItem { Id = _herbNextId++, X = i % WorldField.GW, Y = i / WorldField.GW, Fx = Rand(0.15f, 0.85f), Fy = Rand(0.15f, 0.85f), M = 0.5f, Sp = sp });
            }
        }
        // 年份越久质量越大（所含灵气的平衡量跟着变大）；到寿限枯死，所含灵气散回当地
        void GrowHerbs()
        {
            for (int k = Herbs.Count - 1; k >= 0; k--)
            {
                var h = Herbs[k];
                h.Age += 1f / 12;
                h.M = Math.Min(4, 0.5f + 0.15f * h.Age);
                if (Rand() < 1.0 / (HerbLife * 12))
                {
                    for (int e = 0; e < 5; e++) Field.Deposit(h.X, h.Y, (Element)e, h.Q[e]);
                    Herbs.RemoveAt(k);
                }
            }
        }
   ```
3. `InitItems` 整体换成：
   ```csharp
        void InitItems()
        {
            BuildTables();
            Herbs.Clear(); Ores.Clear(); _herbNextId = 1; _oreNextId = 1;
            // 开天（初始条件）：先让草木、矿点自然长 20 年
            for (int m = 0; m < 240; m++)
            {
                SpawnHerbs(m % 12 < 6); GrowHerbs(); SpawnOres();
                foreach (var h in Herbs) SoakHerb(h.X, h.Y, h);
                foreach (var o in Ores) SoakOre(o.X, o.Y, o.MatId, o.N, o.Q);
            }
        }
        void StepItems() { SpawnHerbs(Growing); GrowHerbs(); SpawnOres(); }
   ```
   （原来的 `void StepItems() { SpawnHerbs(); GrowHerbs(); SpawnOres(); }` 删掉。）
4. `AddOre` 换成（带上灵气）：
   ```csharp
        public static void AddOre(Agent a, string id, int n, float[] q = null)
        {
            var have = a.Ores.FirstOrDefault(o => o.Id == id);
            if (have == null) { have = new OreStack { Id = id }; a.Ores.Add(have); }
            have.N += n;
            if (q != null) for (int e = 0; e < 5; e++) have.Q[e] += q[e];
        }
   ```
5. `TakeOre` 里 `AddOre(a, o.MatId, take);` 换成：
   ```csharp
            var q = new float[5]; float f = take / (float)o.N;
            for (int e = 0; e < 5; e++) { q[e] = o.Q[e] * f; o.Q[e] -= q[e]; }
            AddOre(a, o.MatId, take, q);
   ```
6. `HerbUnits` 换成按质量折份数（不再按药力）：
   ```csharp
        public static int HerbUnits(HerbItem h) => Math.Max(1, Math.Min(4, (int)Math.Round(h.M)));
   ```

- [ ] **Step 8：`WorldSim.Crafts.cs` 丹炉与炼器守恒**

1. `TakeHerbs` 换成返回取出的草木：
   ```csharp
        // 从随身草木里取出够数的药材（一株折合几份），返回取出的那些
        public static List<HerbItem> TakeHerbs(Agent a, IEnumerable<(string sp, int n)> herbs)
        {
            var used = new List<HerbItem>();
            foreach (var need in herbs)
            {
                int left = need.n;
                for (int i = a.Bag.Count - 1; i >= 0 && left > 0; i--)
                {
                    if (a.Bag[i].Sp != need.sp) continue;
                    left -= HerbUnits(a.Bag[i]);
                    used.Add(a.Bag[i]);
                    a.Bag.RemoveAt(i);
                }
            }
            return used;
        }
        // 药种表上这些份数的药材含多少灵气（丹炉物理按它算）
        public static float TableQi(IEnumerable<(string sp, int n)> herbs) { float s = 0; foreach (var h in herbs) s += h.n * Rules.Herbs.Get(h.sp).QTotal; return s; }
        // 出炉结算（本计划 0.3 第 3 条）：丹药灵气按药材实际所含折算，剩下的全部散回当地；p 为空（炸炉、废丹、弃炉）则全散
        public void SettleBrew(Agent a, List<HerbItem> used, float tableIn, Pill p)
        {
            var inQ = new float[5]; float inTot = 0;
            foreach (var h in used) for (int e = 0; e < 5; e++) { inQ[e] += h.Q[e]; inTot += h.Q[e]; }
            float pillTot = 0;
            if (p != null && tableIn > 0) { float sc = inTot / tableIn; for (int e = 0; e < 5; e++) p.Q[e] *= sc; pillTot = p.Total * p.Count; }
            float rem = Math.Max(0, inTot - pillTot);
            if (inTot > 0) for (int e = 0; e < 5; e++) Field.Deposit((int)a.X, (int)a.Y, (Element)e, rem * inQ[e] / inTot);
        }
   ```
   注意：原 `TakeHerbs` 的结尾大括号结构要保持；`HerbUnits` 用法不变。
2. `TryAlchemy` 里
   ```csharp
            TakeHerbs(a, r.Herbs);
            BrewAttempts++;
            var p = Brew(a.Shenshi, r, out bool exploded);
   ```
   换成
   ```csharp
            var used = TakeHerbs(a, r.Herbs);
            BrewAttempts++;
            var p = Brew(a.Shenshi, r, out bool exploded);
            SettleBrew(a, used, TableQi(r.Herbs), exploded ? null : p);
   ```
3. `UseOres` 改成实例方法，耗掉的矿料灵气散回当地：
   ```csharp
        public void UseOres(Agent a, IEnumerable<(string id, int n)> parts)
        {
            foreach (var p in parts)
            {
                var o = a.Ores.FirstOrDefault(x => x.Id == p.id);
                if (o == null || o.N <= 0) continue;
                int n = Math.Min(p.n, o.N); float f = n / (float)o.N;
                for (int e = 0; e < 5; e++) { float l = o.Q[e] * f; o.Q[e] -= l; Field.Deposit((int)a.X, (int)a.Y, (Element)e, l); }
                o.N -= n;
            }
            a.Ores.RemoveAll(o => o.N <= 0);
        }
   ```

- [ ] **Step 9：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`SpiritTests` 七个用例 `ok`，之前的用例仍全过。若「开天：草木 > 300 株」不过，先打印 `s.Herbs.Count` 和 `s.Fertility.Average()`：20 年 × 6 个生长月 × 6000 格 × 平均地力约 0.5 × 0.003 ≈ 1000 株再扣枯死，应在 500–1000 之间。

- [ ] **Step 10：检查点**——无头测试全过。

---
## 任务 8：野生谷果、采集、种植、腐坏（设计稿 4.2、4.4、4.5）

**Files:**
- Modify: `Assets/Scripts/Sim/WorldSim.Food.cs`（加食物类型与物理）
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `Foods`、`Gathered`）
- Modify: `Assets/Scripts/Sim/WorldSim.Spirit.cs`（`ThingsQi` 加食物）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`Step` 接 `StepFood`；`StepAgents` 每月清 `Gathered`）
- Test: `Tests/Sim/FoodTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/FoodTests.cs`）**

```csharp
// 食物：野生谷果按季生长、成熟才能采、采狠了来年少；种植按地力和照料出产；谷果按各自速率腐坏；守恒
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class FoodTests
{
    static int FertileCell(WorldSim s) { int best = 0; for (int i = 1; i < s.Fertility.Length; i++) if (s.Fertility[i] > s.Fertility[best]) best = i; return best; }
    static void NextMonth(WorldSim s, params Agent[] who) { s.Field.Tick++; foreach (var a in who) a.Gathered = 0; s.StepFood(); }

    public static void Register()
    {
        T.Case("野生谷：秋天成熟前采不到；成熟后能采；成人一月最多 90 斤、孩童 45", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0); var kid = TH.Person(s, x, y, 10, TH.None(), 0);
            while (s.Month != 8) NextMonth(s, a, kid);
            T.True(s.Gather(a, FoodKind.Grain, 50) == null, "八月：还没熟");
            NextMonth(s, a, kid);
            var g = s.Gather(a, FoodKind.Grain, 500);
            T.True(g != null && Math.Abs(g.Jin - 90) < 1e-3, $"成人一月最多 90 斤：{g?.Jin}");
            T.Near(45, s.Gather(kid, FoodKind.Grain, 500).Jin, 1e-3, "孩童减半");
            T.True(a.Foods.Contains(g), "采到的在身上");
        });
        T.Case("野生谷：采狠了，来年少", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            while (s.Month != 9) NextMonth(s, a);
            float ripe1 = s.WildRipe[0][c];
            T.True(ripe1 > 10, $"头一年成熟 {ripe1:F0} 斤");
            for (int k = 0; k < 100 && s.WildRipe[0][c] > 0.01f; k++) { a.Gathered = 0; s.Gather(a, FoodKind.Grain, 999); }
            for (int k = 0; k < 12; k++) NextMonth(s, a);
            T.True(s.WildRipe[0][c] < ripe1 * 0.3f, $"来年只剩 {s.WildRipe[0][c]:F0} 斤");
        });
        T.Case("种植：收成 = 种子 × 15 × 地力 × 照料系数；没人照料差很多；入冬没收就烂在地里", () =>
        {
            var s = TH.Sim(); int c = FertileCell(s); float x = c % WorldField.GW + 0.5f, y = c / WorldField.GW + 0.5f;
            var a = TH.Person(s, x, y, 30, TH.None(), 0);
            var seed = new Food { Kind = FoodKind.Grain, Jin = 20 }; a.Foods.Add(seed);
            var tended = s.Sow(a, seed, 10); var wild = s.Sow(a, seed, 10);
            T.True(tended != null && wild != null && !a.Foods.Contains(seed), "种子全撒下");
            while (s.Month != 9) { s.Tend(a, tended); NextMonth(s, a); }
            T.True(tended.Ripe && wild.Ripe, "秋天成熟");
            float f = s.FertAt(tended.X, tended.Y);
            T.Near(10 * 15 * f * 1.0, tended.Yield, 1e-2, "月月照料");
            T.Near(10 * 15 * f * 0.3, wild.Yield, 1e-2, "从不照料");
            var got = s.Reap(a, tended);
            T.True(got != null && got.Jin > 0, "收进手里");
            for (int k = 0; k < 4; k++) NextMonth(s, a);
            T.True(!s.Crops.Contains(wild), "入冬没收：烂了");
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
            var seed = new Food { Kind = FoodKind.Grain, Jin = 10 }; a.Foods.Add(seed); s.Sow(a, seed, 10);
            double worst = 0;
            for (int k = 0; k < 14; k++) { double t0 = TH.Total(s); NextMonth(s, a); worst = Math.Max(worst, Math.Abs(TH.Total(s) - t0)); }
            T.True(worst < 0.5, $"每月最大偏差 {worst}");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`FoodKind`、`Food`、`Gather`、`StepFood` 不存在）。

- [ ] **Step 3：`Agent.cs` 的 `Agent` 类里，`public List<ArtItem> Arts ...` 那行后面加**

```csharp
        public List<Food> Foods = new List<Food>();   // 随身食物
        public float Gathered;                         // 这个月已经采了多少斤
```

- [ ] **Step 4：`WorldSim.Food.cs` 的命名空间里（`WorldSim` 类前面）加类型**

```csharp
    public enum FoodKind { Grain, Fruit }   // 谷：能吃也能当种子，耐放；野果：只能吃，不耐放
    public sealed class Food { public FoodKind Kind; public float Jin; public float[] Q = new float[5]; }   // Q：所含灵气
    public sealed class Crop
    {
        public int Id, X, Y;
        public float Seed, Grown, Tended, Yield;   // 种子斤数、长了几个月、其中有人照料的月数、成熟时的收成
        public bool Ripe;
        public long TendTick = -1;
        public float[] Q = new float[5];
    }
```

- [ ] **Step 5：`WorldSim.Food.cs` 的 `WorldSim` 类里（`InitFertility` 后面）加物理**

```csharp
        // ---------- 物理参数（起调值） ----------
        public const float Reach = 1.5f;                              // 一格之内（含斜角）：捡、给、拿、喂、照料、传授、同房
        public const float WildGrainCap = 120, WildFruitCap = 80;     // 野生储量上限 = 地力 × 它（斤/格）
        public const float GrowR = 0.5f, SeedIn = 0.002f;             // 春夏 logistic 生长；周边飘来的种子
        public const int GrainRipe = 9, FruitRipe = 6;                // 野谷秋季、野果夏末成熟
        public const float GrainSpoil = 0.01f, FruitSpoil = 0.5f;     // 每月损耗
        public const float CropMult = 15;                             // 种植倍数
        public const float GatherAdult = 90, GatherChild = 45;        // 一个月最多采多少斤

        // 每格野生储量（[0] 谷 [1] 果）：植株量、当季成熟可采的、今年被采走的；成熟果实所含灵气按 [格×5+属性] 存
        public readonly float[][] WildS = new float[2][], WildRipe = new float[2][], WildTaken = new float[2][], WildQ = new float[2][];
        public readonly List<Crop> Crops = new List<Crop>();
        int _cropNextId = 1;

        void InitWild()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int k = 0; k < 2; k++)
            {
                WildS[k] = new float[n]; WildRipe[k] = new float[n]; WildTaken[k] = new float[n]; WildQ[k] = new float[n * 5];
                float cap = k == 0 ? WildGrainCap : WildFruitCap;
                for (int i = 0; i < n; i++) WildS[k][i] = Fertility[i] * cap * 0.8f;
            }
        }

        static float Spoil(FoodKind k) => k == FoodKind.Grain ? GrainSpoil : FruitSpoil;

        // 一堆食物在 (x, y)：腐坏（烂掉的灵气散回）+ 沾染
        void AgeFood(int x, int y, Food f)
        {
            float r = Spoil(f.Kind);
            for (int e = 0; e < 5; e++) { float l = f.Q[e] * r; f.Q[e] -= l; Field.Deposit(x, y, (Element)e, l); }
            f.Jin *= 1 - r;
            Soak(x, y, f.Q, AllAff, f.Jin, FoodS, FoodK);
        }
        void DropEmpty(List<Food> l, int x, int y)
        {
            for (int i = l.Count - 1; i >= 0; i--)
                if (l[i].Jin < 0.01f) { for (int e = 0; e < 5; e++) Field.Deposit(x, y, (Element)e, l[i].Q[e]); l.RemoveAt(i); }
        }

        // 每月：野生谷果、庄稼、随身食物
        public void StepFood()
        {
            int m = Month, n = WorldField.GW * WorldField.GH;
            for (int k = 0; k < 2; k++)
            {
                float cap = k == 0 ? WildGrainCap : WildFruitCap, spoil = k == 0 ? GrainSpoil : FruitSpoil;
                int ripeM = k == 0 ? GrainRipe : FruitRipe;
                var S = WildS[k]; var R = WildRipe[k]; var Tk = WildTaken[k]; var Q = WildQ[k];
                for (int i = 0; i < n; i++)
                {
                    float c = Fertility[i] * cap;
                    int x = i % WorldField.GW, y = i / WorldField.GW;
                    if (m <= 6) S[i] = Math.Min(c, S[i] + GrowR * S[i] * (1 - S[i] / Math.Max(1e-3f, c)) + SeedIn * c);
                    if (m == ripeM) { R[i] = S[i]; Tk[i] = 0; }
                    else if (R[i] > 0)
                    {
                        for (int e = 0; e < 5; e++) { float l = Q[i * 5 + e] * spoil; Q[i * 5 + e] -= l; Field.Deposit(x, y, (Element)e, l); }
                        R[i] *= 1 - spoil;
                    }
                    if (R[i] > 0)
                        for (int e = 0; e < 5; e++)
                        {
                            float d = (FoodS * Field.At(x, y, (Element)e) * R[i] - Q[i * 5 + e]) * FoodK;
                            if (d > 0) Q[i * 5 + e] += Field.Absorb(x, y, (Element)e, d);
                            else if (d < 0) { Field.Deposit(x, y, (Element)e, -d); Q[i * 5 + e] += d; }
                        }
                    if (m == 12)   // 入冬：没采的烂在地里、落地成种；采走多少，来年就少多少
                    {
                        S[i] = Math.Max(SeedIn * c, S[i] - Tk[i]);
                        for (int e = 0; e < 5; e++) { Field.Deposit(x, y, (Element)e, Q[i * 5 + e]); Q[i * 5 + e] = 0; }
                        R[i] = 0; Tk[i] = 0;
                    }
                }
            }
            StepCrops(m);
            foreach (var a in Agents)
            {
                if (!a.Alive) continue;
                int cx = (int)a.X, cy = (int)a.Y;
                foreach (var f in a.Foods) AgeFood(cx, cy, f);
                DropEmpty(a.Foods, cx, cy);
            }
        }

        void StepCrops(int m)
        {
            for (int k = Crops.Count - 1; k >= 0; k--)
            {
                var c = Crops[k];
                if (!c.Ripe && m <= 8) { c.Grown++; if (c.TendTick == Field.Tick) c.Tended++; }
                if (!c.Ripe && m == 9 && c.Grown >= 4)
                {
                    c.Ripe = true;
                    c.Yield = c.Seed * CropMult * FertAt(c.X, c.Y) * (0.3f + 0.7f * c.Tended / c.Grown);
                }
                Soak(c.X, c.Y, c.Q, AllAff, c.Ripe ? c.Yield : c.Seed * (1 + c.Grown), FoodS, FoodK);
                if (m == 12 && c.Ripe)   // 成熟后入冬还没收：烂在地里
                {
                    for (int e = 0; e < 5; e++) Field.Deposit(c.X, c.Y, (Element)e, c.Q[e]);
                    Crops.RemoveAt(k);
                }
            }
        }

        public float GatherCap(Agent a) => a.Age < 16 ? GatherChild : GatherAdult;

        // 采集（采不采、采多少由人决定）：在脚下这一格采成熟的野谷或野果，受这个月的力气限制；采到的带在身上
        public Food Gather(Agent a, FoodKind kind, float jin)
        {
            if (!a.Alive || a.Age < 2) return null;
            int cx = (int)a.X, cy = (int)a.Y;
            if (!WorldField.InMap(cx, cy)) return null;
            int i = WorldField.Idx(cx, cy), k = (int)kind;
            float take = Math.Min(Math.Min(jin, GatherCap(a) - a.Gathered), WildRipe[k][i]);
            if (take <= 0) return null;
            float f = take / WildRipe[k][i];
            var food = new Food { Kind = kind, Jin = take };
            for (int e = 0; e < 5; e++) { food.Q[e] = WildQ[k][i * 5 + e] * f; WildQ[k][i * 5 + e] -= food.Q[e]; }
            WildRipe[k][i] -= take; WildTaken[k][i] += take; a.Gathered += take;
            a.Foods.Add(food);
            return food;
        }

        // 撒种：把随身的谷撒在脚下这一格
        public Crop Sow(Agent a, Food seed, float jin)
        {
            if (!a.Alive || seed == null || seed.Kind != FoodKind.Grain || !a.Foods.Contains(seed)) return null;
            jin = Math.Min(jin, seed.Jin);
            if (jin <= 0) return null;
            float f = jin / seed.Jin;
            var c = new Crop { Id = _cropNextId++, X = (int)a.X, Y = (int)a.Y, Seed = jin };
            for (int e = 0; e < 5; e++) { c.Q[e] = seed.Q[e] * f; seed.Q[e] -= c.Q[e]; }
            seed.Jin -= jin;
            if (seed.Jin <= 1e-4f) a.Foods.Remove(seed);
            Crops.Add(c);
            return c;
        }

        // 照料：这个月在庄稼旁边伺候过
        public bool Tend(Agent a, Crop c)
        {
            if (!a.Alive || c == null || !Crops.Contains(c) || Hypot(a.X - (c.X + 0.5f), a.Y - (c.Y + 0.5f)) > Reach) return false;
            c.TendTick = Field.Tick;
            return true;
        }

        // 收割：成熟的庄稼，谁收就在谁手里（地和庄稼归谁不设规则）；受这个月的力气限制
        public Food Reap(Agent a, Crop c)
        {
            if (!a.Alive || c == null || !c.Ripe || !Crops.Contains(c) || Hypot(a.X - (c.X + 0.5f), a.Y - (c.Y + 0.5f)) > Reach) return null;
            float take = Math.Min(c.Yield, GatherCap(a) * 4 - a.Gathered);   // 收割比野采快：一月可收四倍
            if (take <= 0) return null;
            float f = take / c.Yield;
            var food = new Food { Kind = FoodKind.Grain, Jin = take };
            for (int e = 0; e < 5; e++) { food.Q[e] = c.Q[e] * f; c.Q[e] -= food.Q[e]; }
            c.Yield -= take; a.Gathered += take;
            if (c.Yield <= 1e-3f) { for (int e = 0; e < 5; e++) Field.Deposit(c.X, c.Y, (Element)e, c.Q[e]); Crops.Remove(c); }
            a.Foods.Add(food);
            return food;
        }
```

并在 `InitFertility()` 末尾（`for` 循环之后）加一行 `InitWild();`。`WorldSim.Food.cs` 顶部 `using` 加 `using System.Collections.Generic;`。

- [ ] **Step 6：`WorldSim.Spirit.cs` 的 `ThingsQi` 里，`foreach (var a in Agents)` 循环体内加一行**

```csharp
                foreach (var f in a.Foods) t += f.Q.Sum();
```
并在 `return t;` 前加：
```csharp
            for (int k = 0; k < 2; k++) if (WildQ[k] != null) foreach (var v in WildQ[k]) t += v;
            foreach (var c in Crops) t += c.Q.Sum();
```

- [ ] **Step 7：`WorldSim.cs` 接上**

1. `Step()` 里 `StepItems(); StepSpirit();` 换成 `StepItems(); StepSpirit(); StepFood();`。
2. `StepAgents()` 的 `foreach` 循环体第一行（`if (!a.Alive) continue;` 后面）加 `a.Gathered = 0;`。

- [ ] **Step 8：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`FoodTests` 五个用例 `ok`，之前的全过。

- [ ] **Step 9：检查点**——无头测试全过。

---

## 任务 9：饥饱、吃、喂、辟谷（设计稿 4.1、5.3）

**Files:**
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `Eaten`、`Reserve`、`Deficit`）
- Modify: `Assets/Scripts/Sim/WorldSim.Body.cs`（加饥饱物理）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`NewAgent` 给储备；`Cultivate`、`Move` 乘衰弱；`StepAgents` 每月代谢；`Die` 的死因文字）
- Test: `Tests/Sim/BodyTests.cs`（追加）

- [ ] **Step 1：在 `BodyTests.Register()` 末尾追加**

```csharp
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
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`Reserve`、`Eat`、`Feed`、`Weak` 不存在）。

- [ ] **Step 3：`Agent.cs` 里 `public float Gathered;` 后面加**

```csharp
        public float Eaten, Reserve, Deficit;          // 这个月吃了多少斤；体内储备；累计亏空
```

- [ ] **Step 4：`WorldSim.Body.cs` 的 `TryBreakthrough` 后面加**

```csharp
        // ---------- 饥饱（什么时候吃、吃多少由人决定） ----------
        public const float ReserveMonths = 1.5f;
        // 每月需要的食物（斤）：成人 30、孩童 15、两岁以下 10；筑基以后辟谷
        public static float Need(Agent a) => a.Realm >= 1 ? 0 : a.Age < 2 ? 10 : a.Age < 16 ? 15 : 30;
        // 亏空期间身体衰弱：走得慢、吸纳慢
        public float Weak(Agent a) => a.Deficit > 0 ? 0.5f : 1;

        // 自己吃：两岁以下的婴孩自己吃不了
        public float Eat(Agent a, Food f, float jin) => a.Age < 2 ? 0 : Into(a, a, f, jin);
        // 喂：把自己带的食物喂给一格之内的人
        public float Feed(Agent a, Agent b, Food f, float jin) => a == null || b == null || !a.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach ? 0 : Into(a, b, f, jin);

        // 食物从 from 身上进 to 的肚子；所含灵气按服用物理吸（凡人全散回）
        float Into(Agent from, Agent to, Food f, float jin)
        {
            if (f == null || !to.Alive || !from.Foods.Contains(f)) return 0;
            jin = Math.Min(jin, f.Jin);
            if (jin <= 0) return 0;
            float r = jin / f.Jin; var q = new float[5];
            for (int e = 0; e < 5; e++) { q[e] = f.Q[e] * r; f.Q[e] -= q[e]; }
            f.Jin -= jin;
            if (f.Jin <= 1e-4f) { from.Foods.Remove(f); Deposit(from, f.Q); }
            Ingest(to, q);
            to.Eaten += jin;
            return jin;
        }

        // 每月代谢：吃够了先还亏空再补储备；吃不够先动储备，耗尽后累计亏空；亏空满一个月的需要量就饿死
        void Metabolize(Agent a)
        {
            float need = Need(a), net = a.Eaten - need;
            a.Eaten = 0;
            if (need <= 0) { a.Deficit = 0; return; }
            if (net >= 0)
            {
                float pay = Math.Min(a.Deficit, net); a.Deficit -= pay; net -= pay;
                a.Reserve = Math.Min(ReserveMonths * need, a.Reserve + net);
            }
            else
            {
                float lack = -net, use = Math.Min(a.Reserve, lack);
                a.Reserve -= use; a.Deficit += lack - use;
                if (a.Deficit >= need) Die(a, "starve");
            }
        }
```

- [ ] **Step 5：`WorldSim.cs` 接上**

1. `NewAgent` 里 `a.Life = Rand(MortalLifeMin, MortalLifeMax);` 后面加 `a.Reserve = ReserveMonths * Need(a);`。
2. `Cultivate` 里 `float k = AbsorbK * RealmAbsorb[a.Realm] * AbsorbFactor(a) * scale;` 换成 `float k = AbsorbK * RealmAbsorb[a.Realm] * AbsorbFactor(a) * Weak(a) * scale;`。
3. `Move` 里 `sp = RealmSpeed[a.Realm];` 换成 `sp = RealmSpeed[a.Realm] * Weak(a);`。
4. `StepAgents` 里 `AgentMonth(a);` 换成：
   ```csharp
                AgentMonth(a);
                Metabolize(a);
   ```
5. `Die` 里 `how` 那一行换成：
   ```csharp
                string how = killer != null ? $"死于 {killer.Name} 之手" : cause == "breakthrough" ? $"冲击{(a.Realm == 1 ? "金丹" : "元婴")}失败，身死道消" : cause == "starve" ? "饿死" : cause == "childbirth" ? "死于分娩" : "寿元耗尽";
   ```
   并把它上面的条件 `if (a.Opened > 0 || killer != null || a.IsPlayer)` 保持不变（凡人饿死不进大事记，免得刷屏）。

- [ ] **Step 6：跑测试**

Run: `Tests/Sim/run.sh`
Expected：饥饱四个用例 `ok`，之前的全过。

- [ ] **Step 7：检查点**——无头测试全过。

---

## 任务 10：性别、生育、遗传、成长（设计稿 5.2、5.3）

**Files:**
- Modify: `Assets/Scripts/Sim/Agent.cs`（加性别、父母、怀孕、胎儿窍穴）
- Modify: `Assets/Scripts/Sim/WorldSim.Body.cs`（加 `Lie`、`Gestate`）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`NewAgent` 掷性别；`StepAgents` 婴孩不走动、每月推进怀孕）
- Modify: `Assets/Scripts/Sim/WorldSim.Combat.cs`（孩童肉身弱）
- Test: `Tests/Sim/BodyTests.cs`（追加）

- [ ] **Step 1：在 `BodyTests.Register()` 末尾追加**

```csharp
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
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`Female`、`Lie`、`PregnantAt`、`MotherId` 不存在）。

- [ ] **Step 3：`Agent.cs` 里 `public float Eaten, Reserve, Deficit;` 后面加**

```csharp
        public bool Female;
        public int MotherId, FatherId;
        public long PregnantAt = -1; public int PregFather;                 // 怀孕起始月、孩子的父亲
        public int[] FetusElem = new int[36]; public float[] FetusCap0 = new float[36];   // 胎儿的窍穴（受孕时由父母遗传定下）
```

- [ ] **Step 4：`WorldSim.Body.cs` 的 `Metabolize` 后面加**

```csharp
        // ---------- 生育（同不同房由人决定） ----------
        public const float ConceiveP = 0.2f, BirthRisk = 0.01f, FertileFrom = 15, FertileEnd = 0.6f;
        public const int Gestation = 10;

        // 女子生育年龄：15 岁到寿元上限 × 0.6（修士寿元长，能生育的年头也长）
        public bool Fertile(Agent w) => w.Female && w.Alive && w.Age >= FertileFrom && w.Age <= w.Life * FertileEnd && w.PregnantAt < 0;

        // 同房：一男一女在一格之内；女方能生育时以 20% 怀上，受孕时就按父母遗传定下孩子的窍穴。返回是否怀上
        public bool Lie(Agent a, Agent b)
        {
            if (a == null || b == null || a == b || !a.Alive || !b.Alive || a.Female == b.Female) return false;
            if (Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            var w = a.Female ? a : b; var m = a.Female ? b : a;
            if (!Fertile(w) || m.Age < FertileFrom) return false;
            if (Rand() >= ConceiveP) return false;
            w.PregnantAt = Field.Tick; w.PregFather = m.Id;
            Meridians.Inherit(w.XueElem, w.XueCap0, m.XueElem, m.XueCap0, w.FetusElem, w.FetusCap0, RngFunc);
            return true;
        }

        // 怀胎十月，在母亲所在的位置生下婴孩；分娩时母亲有 1% 的风险死亡
        void Gestate(Agent w)
        {
            if (w.PregnantAt < 0 || Field.Tick - w.PregnantAt < Gestation) return;
            w.PregnantAt = -1;
            var c = NewAgent(w.X, w.Y, 0, w.FetusElem, w.FetusCap0);
            c.MotherId = w.Id; c.FatherId = w.PregFather;
            if (w.IsPlayer) Log($"你生下了{(c.Female ? "女儿" : "儿子")} {c.Name}", w, true);
            if (Rand() < BirthRisk) Die(w, "childbirth");
        }
```

- [ ] **Step 5：`WorldSim.cs` 接上**

1. `NewAgent` 里 `a.Traits = ...` 那行后面加 `a.Female = Rand() < 0.5;`。
2. `StepAgents` 里 `if (!a.IsPlayer)` 换成 `if (!a.IsPlayer && a.Age >= 2)`（婴孩不会自己走动、打坐；剧本也不该驱动他们）。
3. `StepAgents` 里 `Metabolize(a);` 后面加：
   ```csharp
                if (a.Alive) Gestate(a);
   ```

- [ ] **Step 6：`WorldSim.Combat.cs` 的 `HpMax` 换成（孩童肉身弱）**

```csharp
        public static float HpMax(Agent a) => (100 + a.Core + 100 * a.Rho) * (a.Age < 16 ? 0.5f : 1);
```

- [ ] **Step 7：跑测试**

Run: `Tests/Sim/run.sh`
Expected：生育两个用例 `ok`，之前的全过。注意「十月分娩」用例里母亲有 1% 死于分娩，断言只检查孩子，不检查母亲存活。

- [ ] **Step 8：检查点**——无头测试全过。

---
## 任务 11：地上的东西、捡、给、拿、倒地（设计稿 6.1、6.2、6.3）

死后随身之物「全落在原地」；活人之间东西怎么易手只有物理：捡地上的、自己给、从倒地或不抵抗的人身上拿。删掉 `DeathItems` / `DeathKnowledge`（凶手自动得遗物、自动学功法都是规则，不是物理）。

**Files:**
- Create: `Assets/Scripts/Sim/WorldSim.Ground.cs`
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `DownUntil`、`Yielding`）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`Die` 改 `DropAll`；`StepAgents`、`Cultivate` 看 `CanAct`）
- Modify: `Assets/Scripts/Sim/WorldSim.Items.cs`（删 `DeathItems`）
- Modify: `Assets/Scripts/Sim/WorldSim.Combat.cs`（删 `DeathKnowledge`）
- Modify: `Assets/Scripts/Sim/WorldSim.Spirit.cs`（地上的东西沾染、计入 `ThingsQi`）
- Test: `Tests/Sim/GroundTests.cs`（新建）；`Tests/Sim/SocialTests.cs`（改用例 1）

- [ ] **Step 1：写测试（新建 `Tests/Sim/GroundTests.cs`）**

```csharp
// 地上的东西：死者随身之物落在原地；捡、给、拿只看距离和对方能不能抵抗
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class GroundTests
{
    static HerbItem Herb(float p) { var h = new HerbItem { Sp = "qingling", M = 1 }; h.Q[1] = p; return h; }

    public static void Register()
    {
        T.Case("死者随身之物全落在原地；凶手什么也不自动得到", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var k = TH.Cultivator(s, 31, 30);
            a.Bag.Add(Herb(5)); a.Foods.Add(new Food { Kind = FoodKind.Grain, Jin = 10 });
            double t0 = TH.Total(s);
            s.Die(a, "killed", k);
            T.Eq(0, a.Bag.Count + a.Foods.Count, "身上空了");
            T.Eq(0, k.Bag.Count, "凶手没自动得到");
            T.True(s.Ground.Count >= 2 && s.Ground.All(g => g.X == 30 && g.Y == 30), "落在原地");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
        });
        T.Case("捡：一格之内的地上东西谁都能捡", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30.5f, 30.5f, 30, TH.None(), 0);
            var g = s.Drop(30, 30, Herb(3));
            var far = TH.Person(s, 40, 30, 30, TH.None(), 0);
            T.True(!s.PickUp(far, g), "太远");
            T.True(s.PickUp(a, g) && a.Bag.Count == 1 && !s.Ground.Contains(g), "捡到");
        });
        T.Case("给：一格之内，自己的东西给别人", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            var h = Herb(2); a.Bag.Add(h);
            T.True(s.Give(a, b, h) && b.Bag.Contains(h) && !a.Bag.Contains(h), "给了");
            T.True(!s.Give(a, b, h), "已经不在手上");
        });
        T.Case("拿：对方能抵抗就拿不到；倒地或不抵抗就拿得到", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            var h = Herb(2); b.Bag.Add(h);
            T.True(!s.Take(a, b, h), "能抵抗");
            b.Yielding = true; T.True(s.Take(a, b, h) && a.Bag.Contains(h), "不抵抗");
            b.Yielding = false; var h2 = Herb(1); b.Bag.Add(h2);
            s.KnockDown(b);
            T.True(!s.CanAct(b), "倒地这个月动不了");
            T.True(s.Take(a, b, h2), "倒地");
            s.Field.Tick += 2;
            T.True(s.CanAct(b), "过了这个月爬起来");
        });
    }
}
```

- [ ] **Step 2：改 `SocialTests.cs` 用例 1**

把用例 1 里断言「凶手得到死者的药草」的那几行换成：

```csharp
            T.Eq(0, killer.Bag.Count, "凶手不会自动得到遗物");
            T.True(s.Ground.Any(g => g.Thing is HerbItem), "遗物落在地上");
```

（用例 1 的标题同步改成「死后遗物落在原地」。）

- [ ] **Step 3：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`Ground`、`Drop`、`PickUp`、`Give`、`Take`、`KnockDown` 不存在）。

- [ ] **Step 4：`Agent.cs` 里 `public long PregnantAt = -1; ...` 那行后面加**

```csharp
        public long DownUntil = -1;   // 倒地（斗法打到无力抵抗）到哪个月为止
        public bool Yielding;          // 此刻不抵抗（自己的选择）
```

- [ ] **Step 5：新建 `Assets/Scripts/Sim/WorldSim.Ground.cs`**

```csharp
// 地上的东西、捡、给、拿、倒地（设计稿 6.1–6.3）
// 只有物理：东西在哪、够不够得着、对方能不能抵抗。归谁、该不该拿，世界不管。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class GroundItem { public int Id, X, Y; public object Thing; }

    public partial class WorldSim
    {
        public readonly List<GroundItem> Ground = new List<GroundItem>();
        int _groundNextId = 1;

        // ---------- 倒地 ----------
        public bool IsDown(Agent a) => a.DownUntil >= Field.Tick;
        public void KnockDown(Agent a) { if (a.Alive) a.DownUntil = Field.Tick + 1; }
        public bool CanAct(Agent a) => a.Alive && !IsDown(a);

        // ---------- 随身的东西 ----------
        public bool Carries(Agent a, object t) => t switch
        {
            HerbItem h => a.Bag.Contains(h),
            OreStack o => a.Ores.Contains(o),
            Pill p => a.Pills.Contains(p),
            ArtItem it => a.Arts.Contains(it),
            Food f => a.Foods.Contains(f),
            _ => false,
        };
        bool TakeOff(Agent a, object t)
        {
            switch (t)
            {
                case HerbItem h: return a.Bag.Remove(h);
                case OreStack o: return a.Ores.Remove(o);
                case Pill p: return a.Pills.Remove(p);
                case ArtItem it: if (a.Formation?.Item == it) a.Formation = null; return a.Arts.Remove(it);
                case Food f: return a.Foods.Remove(f);
            }
            return false;
        }
        void PutOn(Agent a, object t)
        {
            switch (t)
            {
                case HerbItem h: h.Held = 0; a.Bag.Add(h); break;
                case OreStack o: a.Ores.Add(o); break;
                case Pill p: a.Pills.Add(p); break;
                case ArtItem it: it.OwnerId = a.Id; a.Arts.Add(it); break;
                case Food f: a.Foods.Add(f); break;
            }
        }

        // 放在地上
        public GroundItem Drop(int x, int y, object t)
        {
            var g = new GroundItem { Id = _groundNextId++, X = x, Y = y, Thing = t };
            Ground.Add(g);
            return g;
        }
        // 把自己身上的东西放在脚下
        public GroundItem Drop(Agent a, object t)
        {
            if (!CanAct(a) || !TakeOff(a, t)) return null;
            return Drop(Math.Max(0, Math.Min(WorldField.GW - 1, (int)a.X)), Math.Max(0, Math.Min(WorldField.GH - 1, (int)a.Y)), t);
        }
        static float DistTo(Agent a, GroundItem g) => Hypot(a.X - (g.X + 0.5f), a.Y - (g.Y + 0.5f));

        // 捡：一格之内地上的东西
        public bool PickUp(Agent a, GroundItem g)
        {
            if (!CanAct(a) || g == null || !Ground.Contains(g) || DistTo(a, g) > Reach) return false;
            Ground.Remove(g); PutOn(a, g.Thing);
            return true;
        }
        // 给：自己身上的东西，给一格之内的人
        public bool Give(Agent a, Agent b, object t)
        {
            if (!CanAct(a) || b == null || !b.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach || !TakeOff(a, t)) return false;
            PutOn(b, t);
            return true;
        }
        // 拿：从一格之内的人身上拿；对方倒地或不抵抗才拿得到（能抵抗的人，东西要打下来才拿得走）
        public bool Take(Agent a, Agent b, object t)
        {
            if (!CanAct(a) || b == null || !b.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            if (!IsDown(b) && !b.Yielding) return false;
            if (!TakeOff(b, t)) return false;
            PutOn(a, t);
            return true;
        }

        // 死了：随身之物全落在原地
        void DropAll(Agent a)
        {
            int x = Math.Max(0, Math.Min(WorldField.GW - 1, (int)a.X)), y = Math.Max(0, Math.Min(WorldField.GH - 1, (int)a.Y));
            foreach (var t in a.Bag.Cast<object>().Concat(a.Ores).Concat(a.Pills).Concat(a.Arts).Concat(a.Foods).Concat(a.Slips).ToList())
                Drop(x, y, t);
            if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item)) Drop(x, y, a.Formation.Item);
            a.Bag.Clear(); a.Ores.Clear(); a.Pills.Clear(); a.Arts.Clear(); a.Foods.Clear(); a.Slips.Clear();
            a.Formation = null;
        }

        // 地上的东西：沾染、腐坏（食物）
        void StepGround()
        {
            for (int i = Ground.Count - 1; i >= 0; i--)
            {
                var g = Ground[i];
                switch (g.Thing)
                {
                    case HerbItem h: SoakHerb(g.X, g.Y, h); break;
                    case OreStack o: SoakOre(g.X, g.Y, o.Id, o.N, o.Q); break;
                    case Food f:
                        AgeFood(g.X, g.Y, f);
                        if (f.Jin < 0.01f) { for (int e = 0; e < 5; e++) Field.Deposit(g.X, g.Y, (Element)e, f.Q[e]); Ground.RemoveAt(i); }
                        break;
                }
            }
        }
    }
}
```

注意：`a.Slips` 在任务 13 才加。本任务先把 `DropAll` 里的 `.Concat(a.Slips)` 和 `a.Slips.Clear();` 去掉，任务 13 Step 6 再加回来。
`SoakHerb` / `SoakOre` 的签名以任务 7 写的为准（`SoakHerb(int x, int y, HerbItem h)`、`SoakOre(int x, int y, string matId, int n, float[] q)`）；若任务 7 落地时签名不同，按实际签名调用。

- [ ] **Step 6：接上**

1. `WorldSim.cs` 的 `Die`：`DeathItems(a, killer);` 换成：
   ```csharp
            DropAll(a);                                   // 随身之物全落在原地
            a.Techs.Clear(); a.Recipes.Clear(); a.Designs.Clear();   // 记在脑子里的随人而去
   ```
2. `WorldSim.Items.cs`：删掉整个 `DeathItems` 方法。
3. `WorldSim.Combat.cs`：删掉 `// ---------- 死后 ...` 注释和整个 `DeathKnowledge` 方法。
4. `WorldSim.cs` 的 `Step()`：`StepFood();` 后面加 `StepGround();`。
5. `WorldSim.cs` 的 `StepAgents()`：`if (!a.IsPlayer && a.Age >= 2)` 换成 `if (!a.IsPlayer && a.Age >= 2 && CanAct(a))`；每月开头（`a.Gathered = 0;` 后）加 `a.Yielding = false;`。
6. `WorldSim.cs` 的 `Cultivate` 开头加 `if (!CanAct(a)) return 0;`。
7. `WorldSim.Spirit.cs` 的 `ThingsQi`：`return t;` 前加：
   ```csharp
            foreach (var g in Ground)
                t += g.Thing switch
                {
                    HerbItem h => h.P, OreStack o => o.Q.Sum(), Pill p => p.Total, Food f => f.Q.Sum(),
                    ArtItem it => it.Stored / ManaToDuel, _ => 0,
                };
   ```

- [ ] **Step 7：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`GroundTests` 四个用例 `ok`，`SocialTests` 用例 1 `ok`，之前的全过。

- [ ] **Step 8：`grep -rn "DeathItems\|DeathKnowledge" Assets/Scripts Tests` 应无结果。**

- [ ] **Step 9：检查点**——无头测试全过。

---

## 任务 12：斗法三种结局：死、倒地、逃（设计稿 6.2）

打到 0 血是「无力抵抗、倒地」，打到 −50% 血才死。倒地者身上的东西谁都拿得走、命也在别人手里——杀不杀是决策（阶段 3）。阶段 1 先用斗法里已有的 `KillIntent` 掷一次骰子过渡，标明「阶段 3 换成决策」。

**Files:**
- Modify: `Assets/Scripts/Rules/Duel.cs`
- Modify: `Assets/Scripts/Sim/WorldSim.Combat.cs`（`ResolveFight` 返回倒地）
- Modify: `Assets/Scripts/Sim/WorldSim.Social.cs`（`SettleFight`、`Rob`）
- Test: `Tests/Sim/DuelTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/DuelTests.cs`）**

```csharp
// 斗法结局：0 血倒地，−50% 血才死；倒地也算分出胜负
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class DuelTests
{
    static Fighter F(string id, float pool, float hp) { var f = new Fighter { Id = id, HpMax = hp, S = 60, KillIntent = 1 }; f.Counts[0] = 10; f.Pools[0] = pool; return f; }

    public static void Register()
    {
        T.Case("结局阈值：血 > 0 站着；0 到 −50% 倒地；再低才死", () =>
        {
            T.Eq(Duel.Fate.Up, Duel.FateOf(1, 100), "站着");
            T.Eq(Duel.Fate.Down, Duel.FateOf(0, 100), "0 血倒地");
            T.Eq(Duel.Fate.Down, Duel.FateOf(-49, 100), "−49 倒地");
            T.Eq(Duel.Fate.Dead, Duel.FateOf(-50, 100), "−50 死");
        });
        T.Case("强弱悬殊：弱者倒地或死，倒地的人有记录；死的人血一定低于 −50%", () =>
        {
            int down = 0, dead = 0;
            var rng = new Random(7);
            for (int k = 0; k < 40; k++)
            {
                var fb = F("B", 0, 100); fb.Caution = 0;   // 不想逃：看倒地/死
                var r = Duel.Run(new List<Fighter> { F("A", 2000, 100) }, new List<Fighter> { fb }, () => rng.NextDouble());
                T.Eq(0, r.Winner, "强者赢");
                var b = r.States[1];
                T.True(b.Down || b.Dead || r.LoserEscaped, "弱者倒地、死或逃");
                if (b.Dead) { dead++; T.True(b.Hp <= -0.5f * b.HpMax, $"死者血 {b.Hp}"); }
                if (b.Down) { down++; T.True(b.Hp <= 0 && b.Hp > -0.5f * b.HpMax, $"倒地血 {b.Hp}"); T.True(r.LoserDown, "结果标倒地"); }
            }
            T.True(down + dead > 0, $"倒地 {down}、死 {dead}");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`Duel.Fate`、`FateOf`、`Down`、`LoserDown` 不存在）。

- [ ] **Step 3：改 `Rules/Duel.cs`**

1. `FighterResult` 里 `public bool Dead;` 换成 `public bool Dead, Down;`。
2. `DuelResult` 里 `public bool LoserDied, LoserEscaped;` 换成 `public bool LoserDied, LoserDown, LoserEscaped;`。
3. `Duel` 类里（`sealed class St` 前面）加：
   ```csharp
        public enum Fate { Up, Down, Dead }
        public const float DeathAt = -0.5f;   // 血低于上限的 −50% 才死；0 到 −50% 之间无力抵抗、倒地
        public static Fate FateOf(float hp, float hpMax) => hp <= DeathAt * hpMax ? Fate.Dead : hp <= 0 ? Fate.Down : Fate.Up;
   ```
4. `St` 里 `public bool Fleeing, Escaped, Dead;` 换成 `public bool Fleeing, Escaped, Dead, Down;`；`Alive` 换成 `public bool Alive => !Dead && !Escaped && !Down;`。
5. 命中结算（第 205–206 行）`if (tgt.Hp <= 0) tgt.Dead = true;` 换成：
   ```csharp
                    var fate = FateOf(tgt.Hp, tgt.F.HpMax);
                    if (fate == Fate.Dead) { tgt.Dead = true; tgt.Down = false; }
                    else if (fate == Fate.Down) tgt.Down = true;
   ```
   注意：倒地后 `Alive` 为假，不再被选为目标；但已在飞的凝形仍可能命中（`!tgt.Alive` 会把它移出，所以不会补刀）——补不补刀是决策，交给 `SettleFight`。
6. 胜负判定：`if (A.Dead || A.Escaped) res.Winner = 1; else if (B.Dead || B.Escaped) res.Winner = 0;` 换成 `if (A.Dead || A.Escaped || A.Down) res.Winner = 1; else if (B.Dead || B.Escaped || B.Down) res.Winner = 0;`。
7. 结果：
   ```csharp
            res.LoserDied = loser.Dead;
            res.LoserDown = loser.Down;
            res.LoserEscaped = !loser.Dead && !loser.Down;
   ```
   `res.States.Add(...)` 里加 `Down = s.Down`。
8. 收回那两行的 `!st.Dead` / `!c.From.Dead` 不变（倒地的人凝形也收回体内——倒地是无力抵抗，不是死）。

- [ ] **Step 4：改 `WorldSim.Combat.cs` 的 `ResolveFight`**

```csharp
        (bool attWin, bool loserDied, bool loserDown, List<Agent> alliesDead, List<Agent> alliesDown) ResolveFight(List<Agent> A, List<Agent> D, float killA, float killD)
        {
            var fa = A.Select((c, i) => AgentFighter(c, i == 0 ? killA : 0.2f)).ToList();
            var fd = D.Select((c, i) => AgentFighter(c, i == 0 ? killD : 0.2f)).ToList();
            var res = Duel.Run(fa, fd, RngFunc);
            var all = fa.Concat(fd).ToList();
            ApplyDuel(res, all);
            bool attWin = res.Winner == 0;
            var lose = attWin ? fd : fa;
            if (res.LoserDied) DuelDeaths++; else DuelEscapes++;
            var alliesDead = new List<Agent>(); var alliesDown = new List<Agent>();
            for (int i = 0; i < res.States.Count; i++)
            {
                if (all[i] == lose[0]) continue;
                if (res.States[i].Dead) alliesDead.Add((Agent)all[i].Id);
                else if (res.States[i].Down) alliesDown.Add((Agent)all[i].Id);
            }
            return (attWin, res.LoserDied, res.LoserDown, alliesDead, alliesDown);
        }
```

- [ ] **Step 5：改 `WorldSim.Social.cs`**

1. 调用处（第 85–91 行附近）：`SettleFight(A, D, W, L, res.loserDied, res.alliesDead);` 换成 `SettleFight(A, D, W, L, res.loserDied, res.alliesDead, res.loserDown, res.alliesDown, killA);`；日志里 `{(res.loserDied ? "身死" : "败逃")}` 换成 `{(res.loserDied ? "身死" : res.loserDown ? "倒地" : "败逃")}`。
2. `SettleFight` 整个换成：
   ```csharp
        // 斗法之后：死的死，倒地的倒地。倒地者杀不杀、拿不拿东西是赢家的决策——
        // 阶段 1 过渡：按赢家的杀意掷一次骰子（阶段 3 换成决策层）。
        public void SettleFight(List<Agent> A, List<Agent> D, List<Agent> W, List<Agent> L, bool loserDied, List<Agent> alliesDead,
                                bool loserDown = false, List<Agent> alliesDown = null, float killIntent = 0.5f)
        {
            Agent winner = W[0], loser = L[0];
            SettleGrudges(A, D, W, L);
            if (alliesDead != null) foreach (var x in alliesDead) if (x.Alive && x != loser) Die(x, "killed", winner);
            if (alliesDown != null) foreach (var x in alliesDown) KnockDown(x);
            if (loserDied) { KillLoser(loser, winner); return; }
            if (loserDown)
            {
                KnockDown(loser);
                if (Rand() < killIntent) { KillLoser(loser, winner); return; }   // 阶段 3 换成决策
            }
            Rob(loser, winner, L);
        }
   ```
3. `Rob` 里删掉强制败者逃跑的四行（`float ang = ...` 到 `loser.Retarget = 12;`）；保留 `string took = OnRobbed(loser, winner); return took;`。逃不逃是败者自己的事。

- [ ] **Step 6：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`DuelTests` 两个用例 `ok`，之前的全过。若用例 2「倒地 0、死 0」全是逃，把 B 的 `Caution` 设为 0（不想逃）重跑；仍不行说明阈值判断没接上，查 Step 3 第 5 条。

- [ ] **Step 7：检查点**——无头测试全过。

---

## 任务 13：知识的传递：口授、玉简（设计稿 6.4）

功法、丹方、器方都在人脑子里。传给别人只有两条物理途径：当面口授（一格之内），或刻进玉简（耗一份灵玉）让别人读。删掉 `TeachTechs` / `TeachRecipes` / `TeachDesigns` 三个剧本（「师父每年自动传功」「信任 > 0.7 就教」都是规则）。

**Files:**
- Create: `Assets/Scripts/Sim/WorldSim.Knowledge.cs`
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `Slips`）
- Modify: `Assets/Scripts/Sim/WorldSim.Ground.cs`（玉简能放、捡、给、拿）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（删三个 Teach 调用）
- Modify: `Assets/Scripts/Sim/WorldSim.Combat.cs`、`WorldSim.Crafts.cs`（删 Teach 方法）
- Test: `Tests/Sim/KnowledgeTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/KnowledgeTests.cs`）**

```csharp
// 知识：口授要在一格之内；玉简耗一份灵玉，谁拿到谁能读
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class KnowledgeTests
{
    public static void Register()
    {
        T.Case("口授：一格之内能教；学的人从两成熟练起步", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30); var far = TH.Cultivator(s, 40, 30);
            a.Techs.Add(new KnownTech { Id = 1, Mastery = 0.9f });
            T.True(!s.Teach(a, far, KnowKind.Tech, 0), "太远");
            T.True(s.Teach(a, b, KnowKind.Tech, 0), "教了");
            var k = b.Techs.FirstOrDefault(t => t.Id == 1);
            T.True(k != null && Math.Abs(k.Mastery - WorldSim.LearnStart) < 1e-4, "两成熟练");
            T.Eq(1, a.Techs.Count, "教的人没少");
        });
        T.Case("玉简：耗一份灵玉；读的人学会；玉简是身外之物，能落地、能被捡走", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 30, 30);
            a.Techs.Add(new KnownTech { Id = 2, Mastery = 0.8f });
            T.True(s.Write(a, KnowKind.Tech, 0) == null, "没有灵玉写不了");
            a.Ores.Add(new OreStack { Id = "lingyu", N = 1 });
            double t0 = TH.Total(s);
            var slip = s.Write(a, KnowKind.Tech, 0);
            T.True(slip != null && a.Slips.Contains(slip) && a.Ores.Sum(o => o.N) == 0, "刻成、灵玉耗掉");
            T.Near(t0, TH.Total(s), 1e-2, "守恒");
            T.True(s.Give(a, b, slip) && s.Read(b, slip), "给了、读了");
            T.True(b.Techs.Any(t => t.Id == 2), "学会");
            s.Die(b, "old");
            T.True(s.Ground.Any(g => g.Thing == slip), "死后玉简落在地上");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`KnowKind`、`Teach`、`Write`、`Read`、`Slips` 不存在）。

- [ ] **Step 3：`Agent.cs` 里 `public bool Yielding;` 后面加**

```csharp
        public List<JadeSlip> Slips = new List<JadeSlip>();   // 随身玉简
```

- [ ] **Step 4：新建 `Assets/Scripts/Sim/WorldSim.Knowledge.cs`**

```csharp
// 知识的传递（设计稿 6.4）：知识在人脑子里；口授（一格之内）或刻进玉简。教不教、教给谁由人决定
using System;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public enum KnowKind { Tech, Recipe, Design }
    public sealed class JadeSlip { public KnowKind Kind; public int TechId; public Recipe Recipe; public Design Design; public string Writer; }

    public partial class WorldSim
    {
        public const float LearnStart = 0.2f;   // 刚学会：两成熟练（丹方、器方按原评分的两成）
        public const string SlipOre = "lingyu";

        // 把 a 会的第 index 门知识传给 b
        bool Learn(Agent b, KnowKind kind, KnownTech t, Recipe r, Design d, string from) => kind switch
        {
            KnowKind.Tech => t != null && LearnTech(b, t.Id, LearnStart, from),
            KnowKind.Recipe => r != null && LearnRecipe(b, r, r.Score * LearnStart, from),
            KnowKind.Design => d != null && LearnDesign(b, d, d.Score * LearnStart, from),
            _ => false,
        };
        static (KnownTech, Recipe, Design) Pick(Agent a, KnowKind kind, int index) => kind switch
        {
            KnowKind.Tech => (index >= 0 && index < a.Techs.Count ? a.Techs[index] : null, null, null),
            KnowKind.Recipe => (null, index >= 0 && index < a.Recipes.Count ? a.Recipes[index] : null, null),
            KnowKind.Design => (null, null, index >= 0 && index < a.Designs.Count ? a.Designs[index] : null),
            _ => (null, null, null),
        };

        // 口授：一格之内
        public bool Teach(Agent a, Agent b, KnowKind kind, int index)
        {
            if (!CanAct(a) || b == null || !b.Alive || a == b || Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            var (t, r, d) = Pick(a, kind, index);
            return Learn(b, kind, t, r, d, a.Name);
        }

        // 刻玉简：耗一份灵玉（灵玉所含灵气散回所在格）
        public JadeSlip Write(Agent a, KnowKind kind, int index)
        {
            if (!CanAct(a)) return null;
            var (t, r, d) = Pick(a, kind, index);
            if (t == null && r == null && d == null) return null;
            if (!UseOres(a, new[] { (SlipOre, 1) })) return null;
            var slip = new JadeSlip { Kind = kind, TechId = t?.Id ?? 0, Recipe = r?.Clone(), Design = d?.Clone(), Writer = a.Name };
            a.Slips.Add(slip);
            return slip;
        }

        // 读玉简：自己身上的
        public bool Read(Agent a, JadeSlip s)
        {
            if (!CanAct(a) || s == null || !a.Slips.Contains(s)) return false;
            var t = s.Kind == KnowKind.Tech ? new KnownTech { Id = s.TechId } : null;
            return Learn(a, s.Kind, t, s.Recipe, s.Design, s.Writer);
        }
    }
}
```

`UseOres` 的签名以任务 7 落地后的为准（任务 7 把它改成了实例方法、耗掉的矿材灵气散回）；若参数形式不同（比如 `List<(string, int)>`），这里按实际签名传。

- [ ] **Step 5：`WorldSim.Ground.cs` 的 `Carries` / `TakeOff` / `PutOn` 各加一个分支**

```csharp
            JadeSlip j => a.Slips.Contains(j),          // Carries
                case JadeSlip j: return a.Slips.Remove(j);   // TakeOff
                case JadeSlip j: a.Slips.Add(j); break;      // PutOn
```

- [ ] **Step 6：`WorldSim.Ground.cs` 的 `DropAll` 恢复 `.Concat(a.Slips)` 和 `a.Slips.Clear();`（任务 11 Step 5 说明里暂时去掉的）。**

- [ ] **Step 7：删剧本**

1. `WorldSim.cs` 的 `Step()` 删掉三行：`if (Field.Tick % 12 == 8) TeachTechs();`、`if (Field.Tick % 12 == 6) TeachRecipes();`、`if (Field.Tick % 12 == 7) TeachDesigns();`。
2. `WorldSim.Combat.cs` 删整个 `TeachTechs` 方法；`WorldSim.Crafts.cs` 删整个 `TeachRecipes`、`TeachDesigns` 方法。
3. `grep -rn "TeachTechs\|TeachRecipes\|TeachDesigns\|TechTaught" Assets/Scripts Tests`：`TechTaught` 若只剩统计字段和 `Summary` 引用就留着（值恒为 0，阶段 3 由决策层计数）；其余引用应无。

- [ ] **Step 8：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`KnowledgeTests` 两个用例 `ok`，之前的全过。

- [ ] **Step 9：检查点**——无头测试全过。

---

## 任务 14：心魔誓（设计稿第 7 节）

天道唯一管「人与人之间」的东西：发了心魔誓又违背，心魔加深（`Xinmo++`，冲关成功率 ×0.5^Xinmo，任务 5 已接）。誓言内容由人自己定；世界只记誓言条款、核对行为、违背就罚。

**Files:**
- Create: `Assets/Scripts/Sim/WorldSim.Oath.cs`
- Modify: `Assets/Scripts/Sim/Agent.cs`（加 `Oaths`）
- Modify: `Assets/Scripts/Sim/WorldSim.cs`（`StepAgents` 每月核对到期义务）
- Modify: `Assets/Scripts/Sim/WorldSim.Social.cs`（`SettleFight` 对攻击者核对 `NoAttack`）
- Modify: `Assets/Scripts/Sim/WorldSim.Ground.cs`、`WorldSim.Knowledge.cs`（给、教时核对 `Give`/`Teach` 义务为已履行）
- Test: `Tests/Sim/OathTests.cs`（新建）

- [ ] **Step 1：写测试（新建 `Tests/Sim/OathTests.cs`）**

```csharp
// 心魔誓：条款由人定；违背（做了不许做的、到期没做该做的）心魔加深
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class OathTests
{
    public static void Register()
    {
        T.Case("发誓不攻击某人，却攻击了：心魔 +1，誓言作废", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30);
            var o = s.Swear(a, new Clause { Kind = ClauseKind.NoAttack, Who = b.Id });
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id });
            T.Eq(1, a.Xinmo, "心魔");
            T.True(o.Broken, "作废");
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = b.Id });
            T.Eq(1, a.Xinmo, "作废的誓言不再罚");
        });
        T.Case("攻击别人不违誓", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30); var b = TH.Cultivator(s, 31, 30); var c = TH.Cultivator(s, 32, 30);
            s.Swear(a, new Clause { Kind = ClauseKind.NoAttack, Who = b.Id });
            s.CheckOath(a, new Deed { Kind = DeedKind.Attack, Target = c.Id });
            T.Eq(0, a.Xinmo, "没违誓");
        });
        T.Case("发誓三个月内给某人东西：给了就履行；到期没给心魔 +1", () =>
        {
            var s = TH.Sim();
            var a = TH.Person(s, 30, 30, 30, TH.None(), 0); var b = TH.Person(s, 31, 30, 30, TH.None(), 0);
            a.IsPlayer = b.IsPlayer = true;
            var o1 = s.Swear(a, new Clause { Kind = ClauseKind.Give, Who = b.Id, Due = s.Field.Tick + 3 });
            var g = new Food { Kind = FoodKind.Grain, Jin = 5 }; a.Foods.Add(g);
            s.Give(a, b, g);
            T.True(o1.Clauses[0].Done, "履行");
            var c = TH.Person(s, 32, 30, 30, TH.None(), 0); c.IsPlayer = true;
            s.Swear(a, new Clause { Kind = ClauseKind.Give, Who = c.Id, Due = s.Field.Tick + 3 });
            for (int k = 0; k < 4; k++) { foreach (var x in new[] { a, b, c }) x.Eaten = 30; s.Step(); }
            T.Eq(1, a.Xinmo, "到期没给");
        });
    }
}
```

- [ ] **Step 2：跑测试确认失败**

Run: `Tests/Sim/run.sh`
Expected：编译错误（`Swear`、`Clause`、`Deed` 不存在）。

- [ ] **Step 3：`Agent.cs` 里 `public List<JadeSlip> Slips ...` 后面加**

```csharp
        public List<Oath> Oaths = new List<Oath>();
```

- [ ] **Step 4：新建 `Assets/Scripts/Sim/WorldSim.Oath.cs`**

```csharp
// 心魔誓（设计稿第 7 节）：天道记下誓言；违背就心魔加深。发不发誓、誓什么、守不守由人决定
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Sim
{
    public enum ClauseKind { NoAttack, Give, Teach, Defend }   // 不许攻击某人；到期前给某人东西；到期前教某人；某人遇袭时相助
    public sealed class Clause { public ClauseKind Kind; public int Who; public long Due = -1; public string Thing; public bool Done; }
    public sealed class Oath { public int Id; public long At; public List<Clause> Clauses = new List<Clause>(); public bool Broken; }
    public enum DeedKind { Attack, Give, Teach, LeftUnaided }    // 实际做了什么（LeftUnaided：某人遇袭而自己在附近没出手）
    public sealed class Deed { public DeedKind Kind; public int Target; public string Thing; }

    public partial class WorldSim
    {
        int _oathNextId = 1;

        public Oath Swear(Agent a, params Clause[] clauses)
        {
            var o = new Oath { Id = _oathNextId++, At = Field.Tick };
            o.Clauses.AddRange(clauses);
            a.Oaths.Add(o);
            return o;
        }

        // 一件事做了：违背的誓言作废并罚；履行了的义务记下
        public void CheckOath(Agent a, Deed d)
        {
            foreach (var o in a.Oaths)
            {
                if (o.Broken) continue;
                foreach (var c in o.Clauses)
                {
                    if (c.Done || c.Who != d.Target) continue;
                    bool hit = string.IsNullOrEmpty(c.Thing) || c.Thing == d.Thing;
                    if (c.Kind == ClauseKind.NoAttack && d.Kind == DeedKind.Attack) { Break(a, o); break; }
                    if (c.Kind == ClauseKind.Defend && d.Kind == DeedKind.LeftUnaided) { Break(a, o); break; }
                    if (hit && c.Kind == ClauseKind.Give && d.Kind == DeedKind.Give) c.Done = true;
                    if (hit && c.Kind == ClauseKind.Teach && d.Kind == DeedKind.Teach) c.Done = true;
                }
            }
        }

        // 每月：到期没履行的义务
        void CheckOathsDue(Agent a)
        {
            foreach (var o in a.Oaths)
                if (!o.Broken && o.Clauses.Any(c => !c.Done && c.Due >= 0 && Field.Tick > c.Due && (c.Kind == ClauseKind.Give || c.Kind == ClauseKind.Teach)))
                    Break(a, o);
        }

        void Break(Agent a, Oath o)
        {
            o.Broken = true;
            a.Xinmo++;
            if (a.IsPlayer) Log("你违背了心魔誓，心魔又深一层", a, true);
        }
    }
}
```

- [ ] **Step 5：在行为发生处报给 `CheckOath`**

1. `WorldSim.Ground.cs` 的 `Give` 里 `PutOn(b, t);` 后面加 `CheckOath(a, new Deed { Kind = DeedKind.Give, Target = b.Id });`。
2. `WorldSim.Knowledge.cs` 的 `Teach` 改成先存结果：
   ```csharp
            bool ok = Learn(b, kind, t, r, d, a.Name);
            if (ok) CheckOath(a, new Deed { Kind = DeedKind.Teach, Target = b.Id });
            return ok;
   ```
3. `WorldSim.Social.cs`：斗法发起处（`var res = ResolveFight(A, D, killA, killD);` 前）加：
   ```csharp
            foreach (var x in A) foreach (var y in D) CheckOath(x, new Deed { Kind = DeedKind.Attack, Target = y.Id });
   ```
   以及：`D` 方的人遇袭时，周围 `RealmVision[a.Realm]` 范围内发过 `Defend` 誓而没进 `D` 的人，报 `LeftUnaided`：
   ```csharp
            ForNear(D[0].X, D[0].Y, 8, c => { if (!A.Contains(c) && !D.Contains(c) && c.Oaths.Count > 0) CheckOath(c, new Deed { Kind = DeedKind.LeftUnaided, Target = D[0].Id }); });
   ```
4. `WorldSim.cs` 的 `StepAgents`：`if (a.Alive) Gestate(a);` 后面加 `if (a.Alive && a.Oaths.Count > 0) CheckOathsDue(a);`。

- [ ] **Step 6：跑测试**

Run: `Tests/Sim/run.sh`
Expected：`OathTests` 三个用例 `ok`，之前的全过。

- [ ] **Step 7：检查点**——无头测试全过。

---
## 任务 15：3D 层跟上新数据（编译通过 + 显示正确）

3D 层（`Game/`、`Player/`、`DevTools/`）不在无头测试里，靠离线编译 `/tmp/xx_csc.rsp`（运行时）和 `/tmp/xx_csc_ed.rsp`（编辑器）验证。原则：3D 只是显示和输入，所有数值以 `Agent` 上的新字段为准；**玩家的分属性灵力池 = `QiE[e] × ManaToDuel`，上限 = `CapOf(e) × ManaToDuel`**。

**Files:**
- Modify: `Assets/Scripts/Player/QiCultivator.cs`
- Modify: `Assets/Scripts/Game/WorldRuntime.cs`
- Modify: `Assets/Scripts/Game/Combat.cs`
- Modify: `Assets/Scripts/Game/PlayerCraft.cs`
- Modify: `Assets/Scripts/Game/GameUI.cs`
- Modify: `Assets/Scripts/Game/QiFx.cs`
- Modify: `Assets/Scripts/Game/InnerView.cs`
- Modify: `Assets/Scripts/Game/NpcAvatars.cs`
- Modify: `Assets/Scripts/DevTools/AutoPlaytest.cs`（以及 `DevProbe`，如有引用）

- [ ] **Step 1：先跑离线编译，列出全部报错**

Run:
```bash
cd ~/Documents/projects/xianxia-world/XianxiaUnity && UDN=$(ls -d /Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/NetCoreRuntime 2>/dev/null); "$UDN/dotnet" "$(dirname "$UDN")/DotNetSdkRoslyn/csc.dll" @/tmp/xx_csc.rsp 2>&1 | grep -E "error" | sort | uniq | head -80
```
（与之前各阶段离线编译用的是同一条命令；若 rsp 不在 `/tmp`，按 `docs/` 里记下的方式重新生成。）
Expected：一串 `error CS0117 / CS1061`，集中在下面 Step 2–9 列的文件里。逐条按下面改，改完再跑，直到 0 error。

- [ ] **Step 2：`Player/QiCultivator.cs`：池子上限改为逐属性给定**

`SetLingGen`、`SetPoolTotal`、`PoolShare`、`PoolCap`、`CanHold`、`SetOpenCounts` 和字段 `_openCounts` 整段换成：

```csharp
        // 分属性灵力池上限（斗法单位），由世界按身体给定：caps[e] = 已开窍穴里亲近 e 的容量合计 × ManaToDuel
        float[] _caps = new float[5];
        // 接入世界 / 突破 / 开窍后调用：池上限换成身体的；装不下的（斗法单位）返回，由世界散回灵气场
        public float[] SetCaps(float[] caps, int[] lingGenCounts = null)
        {
            if (lingGenCounts != null) { lingGen = (int[])lingGenCounts.Clone(); LG = new LingGen(lingGen); }
            _caps = (float[])caps.Clone();
            if (Pool == null) Pool = new float[5];
            var spill = new float[5];
            for (int e = 0; e < 5; e++) if (Pool[e] > _caps[e]) { spill[e] = Pool[e] - _caps[e]; Pool[e] = _caps[e]; }
            FixElem();
            return spill;
        }
        // 世界那边的灵气直接写进池子（斗法单位）
        public void SetPools(float[] pools) { if (Pool == null) Pool = new float[5]; for (int e = 0; e < 5; e++) Pool[e] = Mathf.Clamp(pools[e], 0, _caps[e]); }
        public float PoolSum { get { float s = 0; if (Pool != null) foreach (var v in Pool) s += v; return s; } }
        public float CapSum { get { float s = 0; foreach (var v in _caps) s += v; return s; } }
        public float PoolShare(int e) { float t = CapSum; return t > 0 ? _caps[e] / t : 0; }
        public float PoolCap(int e) => _caps[e];
        public bool CanHold(int e) => _caps[e] > 0;
```

并且：
1. 删掉 `ScalePools`（世界那边按属性直接同步，不再按比例缩放）。
2. 第 91 行（`Awake`/`Start` 里没接世界时的默认池）`for (int e = 0; e < 5; e++) Pool[e] = PoolCap(e);` 前面加 `if (CapSum <= 0) for (int e = 0; e < 5; e++) _caps[e] = 100 * LG.Counts[e] / (float)LingGen.Xue;`（单独测试场景里还能玩）。
3. 第 256 行回气 `rate * PoolShare(e)` 不变（份额现在由容量算）。
4. `FixElem` 不变。

- [ ] **Step 3：`Game/WorldRuntime.cs`：玩家出生与每月同步**

1. `SpawnPlayer` 整个换成：
   ```csharp
        void SpawnPlayer(Vector3 at)
        {
            var (cx, cy) = ClampCell(WorldField.WorldToCell(at.x, at.z));
            // 过渡：玩家先重掷到有亲近窍穴的身子（凡人开局的玩法等阶段 3 决策层与生计做完再说，已告知用户）
            Agent a = null;
            for (int k = 0; k < 200; k++)
            {
                a = Sim.NewAgent(cx, cy, 16);
                if (!a.Mortal) break;
                Sim.Agents.Remove(a); Sim.ById.Remove(a.Id);
            }
            a.IsPlayer = true;
            Player = a;
            PlayerDead = false;
            SyncCaps();
            Qi.SetPools(PoolsOf(a));
            Qi.shenshiCap = a.Shenshi;
            Qi.regenSource = DrawQi;
            Qi.Meditating = false;
            QiFx.Register(a, PlayerT, true);
            Sim.Log($"{a.Name} 踏入仙途：{a.TalentLabel}，年方十六，寿元约 {(int)a.Life} 年", a, true);
        }
   ```
   （`Sim.ById` 若不是公开字段，就在 `WorldSim.cs` 里加一个 `public void Remove(Agent a)`，内容就是这两句；调用改成 `Sim.Remove(a)`。）
2. `MonthTick` 整个换成：
   ```csharp
        void MonthTick()
        {
            foreach (var a in Sim.Agents) { a.PX = a.X; a.PY = a.Y; }
            int realmBefore = 0, openedBefore = 0;
            if (!PlayerDead) { SyncManaToSim(); realmBefore = Player.Realm; openedBefore = Player.Opened; }
            Sim.Step();
            if (PlayerDead || !Player.Alive) return;
            if (Player.Opened != openedBefore || Player.Realm != realmBefore) SyncCaps();
            Qi.SetPools(PoolsOf(Player));
            Qi.shenshiCap = Player.Shenshi;
            if (Player.Realm != realmBefore) UI.Banner($"突破！{WorldSim.RealmNames[realmBefore]} → {Player.RealmName}");
        }
   ```
3. `SyncManaToSim`、`SyncManaFromSim`、`SyncOpenPools` 三个换成：
   ```csharp
        // 玩家的灵气：世界 QiE[e]（灵气场单位）↔ 3D 分属性灵力池（斗法单位）
        static float[] PoolsOf(Agent a) { var p = new float[5]; for (int e = 0; e < 5; e++) p[e] = a.QiE[e] * WorldSim.ManaToDuel; return p; }
        public void SyncManaToSim() { if (Player != null && Qi.Pool != null) for (int e = 0; e < 5; e++) Player.QiE[e] = Qi.Pool[e] / WorldSim.ManaToDuel; }
        public void SyncManaFromSim() { if (Player != null) Qi.SetPools(PoolsOf(Player)); }
        // 开窍、突破后：池上限换成身体的；装不下的散回脚下灵气场
        public void SyncCaps()
        {
            if (Player == null) return;
            var caps = new float[5]; for (int e = 0; e < 5; e++) caps[e] = Player.CapOf(e) * WorldSim.ManaToDuel;
            var spill = Qi.SetCaps(caps, Player.Counts);
            int cx = (int)Player.X, cy = (int)Player.Y;
            for (int e = 0; e < 5; e++) if (spill[e] > 0) { Field.Deposit(cx, cy, (Element)e, spill[e] / WorldSim.ManaToDuel); Player.QiE[e] = Mathf.Max(0, Player.QiE[e] - spill[e] / WorldSim.ManaToDuel); }
        }
   ```
4. 其他调用 `SyncManaFromSim(before)` 的地方改成 `SyncManaFromSim()`；调用 `SyncOpenPools()` 的地方改成 `SyncCaps()`。

- [ ] **Step 4：`Game/Combat.cs`：灵力走身体 API，倒地**

1. 第 131 行收回护体/蓄力：`f.A.Mana += (f.Shield + f.Charge) / WorldSim.ManaToDuel;` 换成 `ReturnQi(f.A, (f.Shield + f.Charge) / WorldSim.ManaToDuel);`，并在类里加：
   ```csharp
        // 收回的灵力按主属性存回身体（任务 3 的 AddQi：存到容量为止），存不下的散回脚下
        void ReturnQi(Agent a, float amt)
        {
            float rest = W.Sim.AddQi(a, a.Dominant, amt);
            if (rest > 0) { var q = new float[5]; q[a.Dominant] = rest; W.Sim.Deposit(a, q); }   // Deposit(Agent, float[]) = 散回脚下灵气场
        }
        // 从主属性存量里取出（取出的去了护体/蓄力，斗法结束收回或散掉，守恒）
        static void TakeQi(Agent a, float amt) { a.QiE[a.Dominant] = Mathf.Max(0, a.QiE[a.Dominant] - amt); }
   ```
2. 第 299 行 `pool = a.Mana * WorldSim.ManaToDuel` 换成 `pool = a.QiE[a.Dominant] * WorldSim.ManaToDuel`。
3. 第 330–331、347–348 行：`a.Mana * WorldSim.ManaToDuel` 换成 `a.QiE[a.Dominant] * WorldSim.ManaToDuel`；`a.Mana -= add / WorldSim.ManaToDuel;` 换成 `TakeQi(a, add / WorldSim.ManaToDuel);`。
4. 第 351 行：`a.Mana += f.Shield / WorldSim.ManaToDuel;` 换成 `ReturnQi(a, f.Shield / WorldSim.ManaToDuel);`。
5. 3D 斗法里 NPC 的受伤结算（搜 `Hp <= 0` / `Dead = true`）：用 `Duel.FateOf(hp, hpMax)`；`Fate.Down` 时 `W.Sim.KnockDown(a)` 并把这个 NPC 标成倒地（不再参与，但不死）；`Fate.Dead` 才 `Die`。
6. 玩家血量 ≤ 0：`Fate.Down` → `W.Sim.KnockDown(P)`，结束斗法，屏幕提示「你倒在地上，无力抵抗」；`Fate.Dead` → 原来的死亡流程。
7. 结束判定（`CheckEnd` 或同名逻辑）：把倒地的算作「出局」。
8. 第 466 行（玩家败）：`var lost = W2.Sim.Rob(P, killer);` 换成 `W2.Sim.SettleFight(new List<Agent> { killer }, new List<Agent> { P }, new List<Agent> { killer }, new List<Agent> { P }, false, null, W2.Sim.IsDown(P), null, killer.Traits.Greed);`，后面依赖 `lost` 的提示文字改成「你被击败」（被拿走什么由 `OnRobbed` 的日志说）。
   第 487 行（玩家胜）：`var got = W.Sim.Rob(principal.A, P);` 删掉——玩家赢了，拿不拿、拿什么是玩家自己按 F 去 `Take`（倒地的人身上的东西）。对倒地的 NPC，交互提示加一项「F　搜身」，调用 `W.Sim.Take(P, npc, 物品)`（一次拿一件，列表选）。
   （`Traits.Greed` 若阶段 1 已删 `Traits`，用 `0.5f`；这是过渡掷骰，阶段 3 换决策。）

- [ ] **Step 5：`Game/PlayerCraft.cs`**

1. 第 410 行 `WorldSim.UseOres(P, d.Parts);` 换成 `W.Sim.UseOres(P, d.Parts);`（任务 7 改成了实例方法）。
2. 丹炉收丹（`Collect`）、放弃（`Abandon`）、炸炉（`Boom` 或同名）三处：调 `W.Sim.SettleBrew(...)`（任务 7 写的「炉中灵气 = 投入药材灵气，成丹带走的之外全部散回」），参数按任务 7 的签名。
3. 炸炉伤人那里 `P.Mana -= ...` / `P.Qi -= ...` 换成 `W.Sim.LoseQi(P, 0.15f)`（任务 3 的 API：按比例损失并散回）。
4. 搜 `Mana` 剩余引用，按「读 → `P.Qi`，扣 → `DrawQi`，加 → `Deposit`」改。

- [ ] **Step 6：`Game/GameUI.cs`**

1. `WorldSim.HerbValueFor(P, h.E)`（第 157、231、462、619 行）换成 `WorldSim.HerbShare(P, h)`（任务 3：这个人吃这株能吸收的比例）。第 231 行 NPC 对话的判断同样换。
2. 第 386 行开窍进度：`{a.Qi:F0}/{S.OpenCost(a):F0}` 换成 `{a.Qi:F0}/{S.PushNeed(a):F0}`（`PushNeed`：冲开当前目标窍穴还需要的灵气，任务 3）；没有目标时显示 `a.Mortal ? "凡人，无亲近窍穴" : "未选窍穴"`。
3. 第 387–389、883–885 行「根基」整段换成：
   ```csharp
            if (a.Realm == 0) { /* 第 386 行已显示 */ }
            else if (a.Realm == 1) lines.Add($"肉身灵气浓度 ρ {a.Rho:F2}/{WorldSim.Rho1:F0}　丹田 {a.Dantian:F0}/{WorldSim.DanBase * a.K:F0}（结丹）");
            else if (a.Realm == 2) lines.Add($"ρ {a.Rho:F2}/{WorldSim.Rho2:F0}　金丹 {a.Core:F0}/{WorldSim.YingBase * a.K:F0}（结婴）");
            else lines.Add($"元婴已成　ρ {a.Rho:F2}");
   ```
   （883–885 行是 `GUILayout.Label(..., _small)` 形式，内容同上。）`a.KFactor` 改名 `a.K`（任务 3）。
4. 内视面板（第 843 行附近）：`float cost = S.OpenCost(a);` 换成 `float cost = S.PushNeed(a);`；面板顶上加一行 `容量合计 {a.CapSum:F0} / 筑基需 {WorldSim.Z:F0}`。
5. 悬停窍穴的标签（约第 897 行）`WuXing.Names[P.XueElem[i]]` 换成 `(P.XueElem[i] < 0 ? "不亲近灵气" : WuXing.Names[P.XueElem[i]] + $"·容量 {P.XueCap[i]:F1}")`。
6. 第 499–502 行灌注法宝：`W.SyncManaToSim(); float before = P.Mana;` → `W.SyncManaToSim(); float before = P.Qi;`；`(before - P.Mana)` → `(before - P.Qi)`；之后加 `W.SyncManaFromSim();`。

- [ ] **Step 7：`Game/QiFx.cs`**

1. 第 311、404、470 行 `S.OpenCost(a)` 换成 `S.PushNeed(a)`（≤0 时用 1 防除零）。
2. 窍穴光点颜色：`XueElem[i] < 0` 的画灰色 `new Color(0.45f, 0.45f, 0.45f, 0.35f)`、不发光；亲近的按属性色，亮度/大小乘 `Mathf.Clamp01(a.XueCap[i] / 16f)`（容量中位数 8 的两倍封顶），已开的再乘 `0.4f + 0.6f * a.XueFill[i]`。
3. 第 470 行 `MixColor(a.Counts)` 不变（`Counts` 仍是已开亲近窍穴数）。

- [ ] **Step 8：`Game/InnerView.cs`**

1. 第 202 行 `float before = P.Mana;` → `W.SyncManaToSim(); float before = P.Qi;`。
2. 第 213 行 `P.Mana <= 0.01f` → `P.Qi <= 0.01f`。
3. 第 214 行 `W.SyncOpenPools();` → `W.SyncCaps();`；推完之后（这一帧末）调 `W.SyncManaFromSim();`。
4. 选目标窍穴时，`XueElem[i] < 0` 的不可选，提示「此窍与灵气不亲近」。

- [ ] **Step 9：`Game/NpcAvatars.cs`、`DevTools/AutoPlaytest.cs`、`DevProbe`**

1. `NpcAvatars` 的 `PickElem`（2 处引用）：`a.Counts` 全 0（凡人）时用中性外观（不按属性着色）。
2. `AutoPlaytest` 第 227 行 `foe.Mana` → `foe.Qi`；其余 4 处同理。
3. `grep -rn "Mana\b" Assets/Scripts/DevTools`：剩余的按 Step 5 第 4 条的规则改。

- [ ] **Step 10：离线编译两套都 0 error**

Run（运行时 + 编辑器）：
```bash
cd ~/Documents/projects/xianxia-world/XianxiaUnity && UDN=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/NetCoreRuntime; for r in /tmp/xx_csc.rsp /tmp/xx_csc_ed.rsp; do "$UDN/dotnet" "$(dirname "$UDN")/DotNetSdkRoslyn/csc.dll" @$r 2>&1 | grep -c " error "; done
```
Expected：两行都是 `0`。

- [ ] **Step 11：`Tests/Sim/run.sh` 仍全过。**

- [ ] **Step 12：检查点**——两套离线编译 0 error、无头测试全过。不进 Unity 实测（用户定了「都做完再测试」）。

---

## 任务 16：收尾检查

- [ ] **Step 1：全量无头测试**

Run: `Tests/Sim/run.sh`
Expected：最后一行 `全部通过（N）`，N ≥ 阶段 1 前的用例数 + 本计划新增（Meridian 7、Rules、XueSim 8、Body 4+2+4+2、Sense 3、Spirit 7、Food 5、Ground 4、Duel 2、Knowledge 2、Oath 3）。

- [ ] **Step 2：被删的东西真的没了**

Run:
```bash
cd ~/Documents/projects/xianxia-world/XianxiaUnity && grep -rnE "ManaCap|OpenCost|HerbValueFor|\bFoundation\b|\bCeiling\b|KFactor|SpawnBirths|DeathItems|DeathKnowledge|TeachTechs|TeachRecipes|TeachDesigns|SyncOpenPools|SetLingGen|ScalePools|InnateShare|PickRoute|ChainLenIfOpened|RelFactor|\.Mana\b" Assets/Scripts Tests
```
Expected：无输出。有的话逐条按对应任务改掉。

- [ ] **Step 3：新文件里没有「什么时候做什么」的逻辑、没有社会规则**

逐个读：`WorldSim.Body.cs`、`WorldSim.Sense.cs`、`WorldSim.Food.cs`、`WorldSim.Spirit.cs`、`WorldSim.Ground.cs`、`WorldSim.Knowledge.cs`、`WorldSim.Oath.cs`。
检查标准（对照 `basic-rules-only`）：
- 只有「能不能」「会怎样」（距离、容量、守恒、成败概率、腐坏、生长），没有「该不该」「什么时候」（阈值触发的行为、按信任/关系的加减分、冷却、上限、身份门槛）。
- 唯一例外：任务 12 `SettleFight` 里那一行按杀意掷骰，有注释「阶段 3 换成决策」。
发现违反的，删掉或改成纯物理，记在汇报里。

- [ ] **Step 4：老剧本层仍能跑**

`WorldSim.Social.cs` / `Items.cs` / `Crafts.cs` 里原有的剧本式行为（遇见、抢、炼丹、交换……）阶段 1 不动，只保证编译通过、不崩。跑 `Tests/Sim/Pace.cs` 的长时模拟（`Tests/Sim/run.sh pace` 或 `run.sh` 里的 pace 开关，按现有用法）200 年：
Expected：不抛异常；人口不归零（有人吃饭、生孩子）；`Summary` 里凡人占多数；修士有人筑基。数值不对不算失败，记下来给阶段 2/3 调。

- [ ] **Step 5：离线编译两套 0 error（同任务 15 Step 10）。**

- [ ] **Step 6：给用户的汇报（中文、简短）**

列：做了哪些物理、删了哪些规则、哪些地方是过渡（玩家重掷到非凡人、斗法后掷骰杀不杀、老剧本层仍在跑）、Pace 200 年的几个数字（人口、凡人比例、各境界人数、饿死/老死/战死比例）、阶段 2 要接的东西。
