# 内视 + 逐个开窍 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 窍穴带出生定下的五行、只能从气海向相邻处逐个开、同属性相连成灵根决定吸纳效率；玩家按 V 进 3D 内视，看清自己的窍穴经脉灵根，点穴改目标，打坐时按住左键引导冲穴。

**Architecture:** 规则放在纯 C# 的 `Rules/Meridians.cs`（经脉图、布局、灵根串、效率、生克系数、选路），模拟层 `Sim/WorldSim.Xue.cs` 管出生、开局人口、每月冲穴、引导与受损；3D 层 `QiFx` 改读真实窍穴数据并画内视光效，新的 `InnerView` 负责相机、隐去世界、墨影身体、悬停点选和压力，`GameUI` 加 `Win.Neishi` 面板。冲穴进度就是修士体内已炼化、积攒的灵气 `Qi`（不另设进度字段）。

**Tech Stack:** Unity 6000.6.12f1 / URP 17.6 / C# 9；模拟层测试用 Unity 自带的 dotnet 8 在命令行编译运行（`Tests/Sim/run.sh`），Unity 侧用 DevBridge 探针 + 截图验证。

**设计文档：** `docs/superpowers/specs/2026-12-06-neishi-kaiqiao-design.md`

**没有 git：** 项目目录不是 git 仓库，各任务末尾的「检查点」= 编译通过 + 测试通过，不提交。

---

## 常用命令（全部在 `XianxiaUnity/` 下运行）

- **模拟层测试**：`./Tests/Sim/run.sh`；节奏对比：`./Tests/Sim/run.sh pace`
- **运行时程序集离线编译**（新文件要先追加进 `/tmp/xx_csc.rsp`；`/tmp` 被清掉时照 Unity 的 `Library/Bee/artifacts/*/Assembly-CSharp.rsp` 重建）：
  ```bash
  E=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk; C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1); $E/dotnet $C @/tmp/xx_csc.rsp 2>&1 | grep -E "error|warning CS0(162|168|219)" | head -20; echo "exit ${PIPESTATUS[0]}"
  ```
- **编辑器程序集离线编译**：同上，把 `@/tmp/xx_csc.rsp` 换成 `@/tmp/xx_csc_ed.rsp`（它引用上一步生成的 `/tmp/xx_check.dll`，所以先编运行时）。
- **Unity 遥控**：写 `Temp/xx_bridge/cmd.tmp` 再 `mv` 成 `cmd.txt`；结果追加到 `Temp/xx_bridge/out.txt`。`refresh` 后等 out.txt 出现新的 `ready` 再发下一条；运行模式先发 `probe RunBg`。截图存到 `Logs/`。

## 文件一览

| 文件 | 动作 | 职责 |
|---|---|---|
| `Tests/Sim/run.sh` | 新建 | 无头编译并运行模拟层测试 |
| `Tests/Sim/T.cs` | 新建 | 极简断言与用例登记、入口 |
| `Tests/Sim/Pace.cs` | 新建 | 节奏对比：三种子各 100 年 |
| `Tests/Sim/MeridianTests.cs` | 新建 | 经脉规则测试 |
| `Tests/Sim/XueSimTests.cs` | 新建 | 模拟层窍穴测试 |
| `Assets/Scripts/Rules/Meridians.cs` | 新建 | 穴名、40 条经脉、布局、灵根串、效率、生克系数、可冲、选路、已开分布 |
| `Assets/Scripts/Rules/WuXing.cs` | 改 | `LingGen.Pow13`；删 `PoolMax` |
| `Assets/Scripts/Sim/Agent.cs` | 改 | 窍穴字段、`IsOpen`、`InnateEff` |
| `Assets/Scripts/Sim/WorldSim.Xue.cs` | 新建 | 出生布局、开局人口、冲穴、选路、引导、受损、散灵 |
| `Assets/Scripts/Sim/WorldSim.cs` | 改 | 接上 Xue：NewAgent、SetTalent、Cultivate、Advance、Die、InitAgents；删旧 OpenCost |
| `Assets/Scripts/Sim/WorldSim.Items.cs`、`WorldSim.Social.cs` | 改 | 灵药价值、同道判断改用天生效率 |
| `Assets/Scripts/Player/QiCultivator.cs` | 改 | 分属性灵力池按已开窍穴分 |
| `Assets/Scripts/Game/Combat.cs` | 改 | `ReturnToPool` 用新池上限 |
| `Assets/Scripts/Game/PlayerRig.cs` | 新建 | 定住玩家输入、接管镜头（炼丹炼器与内视共用） |
| `Assets/Scripts/Game/PlayerCraft.cs` | 改 | 改用 PlayerRig |
| `Assets/Scripts/Game/QiFx.cs` | 改 | 真实窍穴数据；内视光效（状态着色、灵根串、流光、冲穴、丹田随境界） |
| `Assets/Shaders/Guofeng/InkGhost.shader` | 新建 | 半透明淡墨虚影 |
| `Assets/Scripts/Game/InnerView.cs` | 新建 | 内视：相机、隐去世界、墨影、悬停点选、压力与引导 |
| `Assets/Scripts/Game/WorldRuntime.cs` | 改 | 挂 InnerView、自动选穴提示、已开池同步、打坐不被内视按键打断 |
| `Assets/Scripts/Game/GameUI.cs` | 改 | `Win.Neishi`、V 键、内视面板与悬停标签、HUD、帮助 |
| `Assets/Editor/DevProbe.cs` | 改 | 内视与开窍探针 |
| `/tmp/xx_nstest.sh` | 新建 | 内视截图测试脚本 |

---

### Task 1: 无头测试框架 + 节奏基准

**Files:**
- Create: `XianxiaUnity/Tests/Sim/run.sh`
- Create: `XianxiaUnity/Tests/Sim/T.cs`
- Create: `XianxiaUnity/Tests/Sim/Pace.cs`

（`Tests/` 在 `Assets/` 外，Unity 不会编译它。）

- [ ] **Step 1: 写 run.sh**

```bash
#!/bin/bash
# 无头跑模拟层测试（Rules + Sim 不依赖 Unity）：./Tests/Sim/run.sh [pace]
set -e
cd "$(dirname "$0")/../.."
E=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk
R=$(ls -d $E/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1)
C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1)
V=$(ls $E/shared/Microsoft.NETCore.App | head -1)
O=/tmp/xx_simtests; mkdir -p $O
$E/dotnet $C -nologo -target:exe -langversion:9.0 -nowarn:0169,0649,0414 -out:$O/t.dll \
  $(ls $R/*.dll | sed 's/^/-r:/') Assets/Scripts/Rules/*.cs Assets/Scripts/Sim/*.cs Tests/Sim/*.cs
echo "{\"runtimeOptions\":{\"tfm\":\"net8.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"$V\"}}}" > $O/t.runtimeconfig.json
$E/dotnet $O/t.dll "$@"
```

然后 `chmod +x Tests/Sim/run.sh`。

- [ ] **Step 2: 写 T.cs**

```csharp
// 模拟层无头测试：极简断言 + 用例登记。各测试类提供 public static void Register()，这里用反射自动收集
// 运行：Tests/Sim/run.sh　　节奏对比：Tests/Sim/run.sh pace
using System;
using System.Collections.Generic;
using System.Reflection;

public static class T
{
    static readonly List<(string name, Action fn)> _cases = new List<(string, Action)>();
    public static void Case(string name, Action fn) => _cases.Add((name, fn));
    public static void True(bool c, string msg) { if (!c) throw new Exception(msg); }
    public static void Eq<TV>(TV want, TV got, string msg) { if (!EqualityComparer<TV>.Default.Equals(want, got)) throw new Exception($"{msg}：期望 {want}，实际 {got}"); }
    public static void Near(double want, double got, double eps, string msg) { if (Math.Abs(want - got) > eps) throw new Exception($"{msg}：期望 {want:F5}，实际 {got:F5}"); }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "pace") { Pace.Run(); return 0; }
        foreach (var t in typeof(T).Assembly.GetTypes())
        {
            var m = t.GetMethod("Register", BindingFlags.Public | BindingFlags.Static);
            if (m != null && m.GetParameters().Length == 0) m.Invoke(null, null);
        }
        int fail = 0;
        foreach (var (name, fn) in _cases)
        {
            try { fn(); Console.WriteLine($"  ok  {name}"); }
            catch (Exception e) { fail++; Console.WriteLine($"FAIL  {name}：{e.Message}"); }
        }
        Console.WriteLine(fail == 0 ? $"全部通过（{_cases.Count}）" : $"{fail} / {_cases.Count} 失败");
        return fail == 0 ? 0 : 1;
    }
}
```

- [ ] **Step 3: 写 Pace.cs**

```csharp
// 节奏对比：三个种子各跑 100 年，看新出生的修士练气到筑基要多少个月、百年后筑基以上有多少人
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class Pace
{
    public static void Run()
    {
        var months = new List<long>(); int born = 0, high = 0;
        foreach (int seed in new[] { 7, 11, 23 })
        {
            var f = new WorldField { Seed = seed }; f.Init();
            var s = new WorldSim(f); s.Init();
            var seenBorn = new HashSet<int>(); var seenUp = new HashSet<int>();
            for (int m = 0; m < 1200; m++)
            {
                s.Step();
                foreach (var a in s.Agents)
                {
                    if (a.BornTick <= 0) continue;
                    if (seenBorn.Add(a.Id)) born++;
                    if (a.Realm >= 1 && seenUp.Add(a.Id)) months.Add(s.Tick - a.BornTick);
                }
            }
            high += s.Agents.Count(a => a.Realm >= 1);
            Console.WriteLine($"种子 {seed}：{s.Summary()}");
        }
        months.Sort();
        if (months.Count == 0) { Console.WriteLine($"新生 {born} 人，无人筑基"); return; }
        Console.WriteLine($"新生 {born} 人，其中筑基 {months.Count} 人；练气→筑基 中位 {months[months.Count / 2]} 月，平均 {months.Average():F0} 月；百年后筑基及以上合计 {high} 人");
    }
}
```

- [ ] **Step 4: 跑测试（还没有用例）**

Run: `cd XianxiaUnity && ./Tests/Sim/run.sh`
Expected: `全部通过（0）`

- [ ] **Step 5: 记录现行规则的节奏基准**

Run: `./Tests/Sim/run.sh pace`
Expected（2026-12-06 实测）：`新生 817 人，其中筑基 37 人；练气→筑基 中位 513 月，平均 555 月；百年后筑基及以上合计 197 人` 左右。把这一行原样记到本计划 Task 4 的「基准」处。

---

### Task 2: 经脉规则（Rules/Meridians.cs）

**Files:**
- Create: `XianxiaUnity/Tests/Sim/MeridianTests.cs`
- Create: `XianxiaUnity/Assets/Scripts/Rules/Meridians.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Rules/WuXing.cs`（LingGen）

- [ ] **Step 1: 写失败的测试 MeridianTests.cs**

```csharp
// 经脉规则测试：图、布局、灵根串、吸纳效率、生克系数、可冲、选路、已开分布
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class MeridianTests
{
    static ulong M(params int[] idx) { ulong m = 0; foreach (var i in idx) m |= 1UL << i; return m; }
    static int[] Fill(int e) => Enumerable.Repeat(e, Meridians.N).ToArray();
    static int[] RandomCounts(Random rnd)
    {
        int k = rnd.Next(1, 6);
        var es = Enumerable.Range(0, 5).OrderBy(_ => rnd.Next()).Take(k).ToArray();
        var c = new int[5]; foreach (var e in es) c[e] = 1;
        for (int i = k; i < 36; i++) c[es[rnd.Next(k)]]++;
        return c;
    }
    // 某属性的窍穴（不论开没开）在经脉上分成几块；最大一块多大
    static (int blocks, int biggest) Blocks(int[] elem, int e)
    {
        var seen = new bool[36]; int blocks = 0, biggest = 0;
        for (int s = 0; s < 36; s++)
        {
            if (elem[s] != e || seen[s]) continue;
            blocks++; int n = 0; var st = new Stack<int>(); st.Push(s); seen[s] = true;
            while (st.Count > 0) { int i = st.Pop(); n++; foreach (var j in Meridians.Adj[i]) if (!seen[j] && elem[j] == e) { seen[j] = true; st.Push(j); } }
            biggest = Math.Max(biggest, n);
        }
        return (blocks, biggest);
    }

    public static void Register()
    {
        T.Case("经脉图：36 穴 40 条边、无重复、邻接对称、从气海全连通", () =>
        {
            T.Eq(36, Meridians.Names.Length, "穴名数");
            T.Eq(40, Meridians.Edges.Length, "边数");
            T.Eq(40, Meridians.Edges.Select(e => (Math.Min(e.a, e.b), Math.Max(e.a, e.b))).Distinct().Count(), "不重复的边");
            for (int i = 0; i < 36; i++) foreach (var j in Meridians.Adj[i]) T.True(Meridians.Adj[j].Contains(i), $"{i}-{j} 不对称");
            var seen = new bool[36]; var st = new Stack<int>(); st.Push(Meridians.Qihai); seen[Meridians.Qihai] = true; int n = 0;
            while (st.Count > 0) { int i = st.Pop(); n++; foreach (var j in Meridians.Adj[i]) if (!seen[j]) { seen[j] = true; st.Push(j); } }
            T.Eq(36, n, "从气海能走到的穴数");
            T.Eq("气海", Meridians.Names[Meridians.Qihai], "气海编号");
        });
        T.Case("布局：2000 次随机配比，各属性数量与配比一致、36 穴全分配", () =>
        {
            var rnd = new Random(1);
            for (int k = 0; k < 2000; k++)
            {
                var counts = RandomCounts(rnd);
                var elem = Meridians.Layout(counts, rnd.NextDouble);
                for (int e = 0; e < 5; e++) T.Eq(counts[e], elem.Count(x => x == e), $"第 {k} 次属性 {e} 的数量");
                T.True(elem.All(x => x >= 0 && x < 5), $"第 {k} 次有没分配的穴");
            }
        });
        T.Case("布局：成簇——每种属性平均不超过 2.5 块，主属性最大一块平均占八成以上", () =>
        {
            var rnd = new Random(2); double blocks = 0, share = 0; int nb = 0, n = 1000;
            for (int k = 0; k < n; k++)
            {
                var counts = RandomCounts(rnd);
                var elem = Meridians.Layout(counts, rnd.NextDouble);
                int dom = 0; for (int e = 1; e < 5; e++) if (counts[e] > counts[dom]) dom = e;
                for (int e = 0; e < 5; e++) if (counts[e] > 0) { blocks += Blocks(elem, e).blocks; nb++; }
                share += Blocks(elem, dom).biggest / (double)counts[dom];
            }
            T.True(blocks / nb <= 2.5, $"平均块数 {blocks / nb:F2}");
            T.True(share / n >= 0.8, $"主属性最大块占比 {share / n:F2}");
        });
        T.Case("灵根串：相连同属性成一串，不相连各算一串", () =>
        {
            var elem = Fill(0);
            var ch = Meridians.Chains(elem, M(10, 11, 13));
            T.Eq(1, ch.Count, "气海-关元-会阴 串数"); T.Eq(3, ch[0].len, "串长");
            T.Eq(2, Meridians.Chains(elem, M(10, 13)).Count, "气海、会阴不直连");
            elem[11] = 1;
            T.Eq(3, Meridians.Chains(elem, M(10, 11, 13)).Count, "中间换成别的属性就断成三串");
            T.Eq(1, Meridians.Longest(elem, M(10, 11, 13), 0), "金的最长一串");
        });
        T.Case("吸纳效率：单灵根全开 = 1；全开且每种属性连成一串 = 旧公式", () =>
        {
            var eff = new float[5];
            Meridians.Efficiency(new[] { 36, 0, 0, 0, 0 }, Fill(0), Meridians.All, eff);
            T.Near(1, eff[0], 1e-5, "单灵根全开");
            var elem = Fill(1); for (int i = 14; i <= 18; i++) elem[i] = 0;   // 左臂 5 穴为金，其余 31 穴为木（经小周天连成一片）
            Meridians.Efficiency(new[] { 5, 31, 0, 0, 0 }, elem, Meridians.All, eff);
            T.Near(Math.Pow(5 / 36.0, 1.3), eff[0], 1e-5, "金");
            T.Near(Math.Pow(31 / 36.0, 1.3), eff[1], 1e-5, "木");
            T.Eq(0f, eff[2], "没有的属性");
        });
        T.Case("吸纳效率：只开气海时 = 天生份额×天生 + 其余×(1/36)^1.3", () =>
        {
            var eff = new float[5]; double s = Meridians.InnateShare;
            var elem = Fill(1); for (int i = 14; i <= 18; i++) elem[i] = 0;
            Meridians.Efficiency(new[] { 5, 31, 0, 0, 0 }, elem, M(10), eff);
            T.Near(s * Math.Pow(31 / 36.0, 1.3) + (1 - s) * Math.Pow(1 / 36.0, 1.3), eff[1], 1e-5, "木（气海是木）");
            T.Near(s * Math.Pow(5 / 36.0, 1.3), eff[0], 1e-5, "金（一个没开）");
        });
        T.Case("生克系数：相邻已开的生它 ×0.8，克它 ×1.3，都有取生，无关 ×1", () =>
        {
            var elem = Fill(1);                      // 目标关元(11)是木
            elem[10] = 2; T.Near(0.8, Meridians.RelFactor(elem, M(10), 11), 1e-6, "水生木");
            elem[10] = 0; T.Near(1.3, Meridians.RelFactor(elem, M(10), 11), 1e-6, "金克木");
            elem[10] = 3; T.Near(1.0, Meridians.RelFactor(elem, M(10), 11), 1e-6, "火与木无生克");
            elem[10] = 0; elem[13] = 2;              // 气海金（克）、会阴水（生）
            T.Near(0.8, Meridians.RelFactor(elem, M(10, 13), 11, out int src), 1e-6, "生克都有取生");
            T.Eq(13, src, "起作用的是会阴");
        });
        T.Case("可冲：未开且挨着已开的", () =>
        {
            T.Eq("9,11", string.Join(",", Enumerable.Range(0, 36).Where(i => Meridians.Openable(M(10), i))), "只开气海时可冲的穴");
            T.True(!Meridians.Openable(M(10), 10), "已开的不可冲");
        });
        T.Case("选路：接长同属性串优先；被挡住就选别的；全开返回 -1", () =>
        {
            var elem = Fill(1); elem[9] = 0; elem[10] = 0;   // 气海、神阙为金，关元为木；主属性木
            var rnd = new Random(3);
            for (int k = 0; k < 20; k++) T.Eq(9, Meridians.PickRoute(elem, M(10), 1, null, rnd.NextDouble), "接长金串");
            T.Eq(11, Meridians.PickRoute(elem, M(10), 1, i => i == 9, rnd.NextDouble), "神阙挡住时");
            T.Eq(-1, Meridians.PickRoute(elem, Meridians.All, 1, null, rnd.NextDouble), "全开");
        });
        T.Case("已开分布与位图计数", () =>
        {
            var elem = Fill(1); elem[10] = 0;
            T.Eq("1,1,0,0,0", string.Join(",", Meridians.OpenCounts(elem, M(10, 11))), "气海金、关元木");
            T.Eq(3, Meridians.Count(M(1, 5, 35)), "三个");
        });
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `./Tests/Sim/run.sh`
Expected: 编译失败，`error CS0103: The name 'Meridians' does not exist`

- [ ] **Step 3: LingGen 加 Pow13、删 PoolMax（WuXing.cs）**

把
```csharp
        // 某属性的吸收效率（窍穴占比越高越高效；单灵根该属性为 1）
        public float Efficiency(Element e) => Counts[(int)e] > 0 ? (float)System.Math.Pow(Counts[(int)e] / (double)Xue, 1.3) : 0f;

        // 分属性灵力池上限：某属性窍穴越多，该属性能存的灵力越多
        public float PoolMax(Element e, float poolTotal) => poolTotal * Counts[(int)e] / Xue;
```
换成
```csharp
        // 吸收效率的基本曲线：n 个窍穴占 36 的比例的 1.3 次方（单灵根全通为 1）
        public static double Pow13(int n) => n > 0 ? System.Math.Pow(n / (double)Xue, 1.3) : 0;

        // 天生的吸收效率（只看窍穴占比；实际效率还要看开了多少、连成几串，见 Meridians.Efficiency）
        public float Efficiency(Element e) => (float)Pow13(Counts[(int)e]);
```
（分属性灵力池改由 `QiCultivator.PoolCap` 按已开窍穴分，见 Task 5；删掉 `PoolMax` 让漏改的地方编译报错。）

- [ ] **Step 4: 写 Meridians.cs**

```csharp
// 经脉：36 个窍穴、40 条经脉；窍穴五行布局、灵根串（同属性、经脉直连的已开窍穴）、吸纳效率、冲穴开销系数、开窍选路
// 纯 C#，不依赖 Unity；玩家和修士同一套
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public static class Meridians
    {
        public const int N = 36;
        public const int Qihai = 10;                       // 气海：踏入仙途时自开
        public const ulong All = (1UL << N) - 1;
        public const float InnateShare = 0.3f;             // 吸纳效率里「天生底子」的比重，其余看已连成的灵根串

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

        // 窍穴五行布局（出生时定）：每种属性先撒一个种子，再按剩余数量加权轮流向相邻的空穴生长，长不动就另起一个种子
        // counts 之和应为 36；不足的空位归主属性，多出的忽略
        public static int[] Layout(int[] counts, Func<double> rng)
        {
            var elem = new int[N];
            for (int i = 0; i < N; i++) elem[i] = -1;
            var left = new int[5];
            int dom = 0;
            for (int e = 0; e < 5; e++) { left[e] = Math.Max(0, counts[e]); if (counts[e] > counts[dom]) dom = e; }
            var free = new List<int>();
            for (int i = 0; i < N; i++) free.Add(i);
            int Pick(List<int> l) => l[Math.Min(l.Count - 1, (int)(rng() * l.Count))];
            void Put(int i, int e) { elem[i] = e; left[e]--; free.Remove(i); }
            for (int e = 0; e < 5 && free.Count > 0; e++) if (left[e] > 0) Put(Pick(free), e);
            var cand = new List<int>();
            while (free.Count > 0)
            {
                int tot = 0; for (int e = 0; e < 5; e++) tot += left[e];
                if (tot <= 0) { foreach (var i in free) elem[i] = dom; break; }
                int r = Math.Min(tot - 1, (int)(rng() * tot)), k = 0;
                while (r >= left[k]) { r -= left[k]; k++; }
                cand.Clear();
                foreach (var i in free) foreach (var j in Adj[i]) if (elem[j] == k) { cand.Add(i); break; }
                Put(cand.Count > 0 ? Pick(cand) : Pick(free), k);
            }
            return elem;
        }

        // 灵根串：同属性、经脉直连的已开窍穴连成一串。comp[i] = 所在串的编号（未开为 -1）；返回每串的（属性, 长度）
        public static List<(int e, int len)> Chains(int[] elem, ulong open, int[] comp = null)
        {
            comp ??= new int[N];
            for (int i = 0; i < N; i++) comp[i] = -1;
            var res = new List<(int, int)>();
            var stack = new Stack<int>();
            for (int s = 0; s < N; s++)
            {
                if (!Has(open, s) || comp[s] >= 0) continue;
                int id = res.Count, len = 0;
                comp[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); len++;
                    foreach (var j in Adj[i]) if (comp[j] < 0 && Has(open, j) && elem[j] == elem[s]) { comp[j] = id; stack.Push(j); }
                }
                res.Add((elem[s], len));
            }
            return res;
        }

        public static int Longest(int[] elem, ulong open, int e)
        {
            int best = 0;
            foreach (var c in Chains(elem, open)) if (c.e == e && c.len > best) best = c.len;
            return best;
        }

        // 吸纳效率：天生底子（窍穴占比）+ 已连成的灵根串（串越长越高效）；全开且同属性连成一串时 = 窍穴占比^1.3
        public static void Efficiency(int[] counts, int[] elem, ulong open, float[] eff)
        {
            var chains = Chains(elem, open);
            for (int e = 0; e < 5; e++)
            {
                if (counts[e] <= 0) { eff[e] = 0; continue; }
                double v = InnateShare * LingGen.Pow13(counts[e]);
                foreach (var c in chains) if (c.e == e) v += (1 - InnateShare) * LingGen.Pow13(c.len);
                eff[e] = (float)v;
            }
        }

        // 可冲：未开，且经脉上挨着一个已开的窍穴
        public static bool Openable(ulong open, int t)
        {
            if (t < 0 || t >= N || Has(open, t)) return false;
            foreach (var j in Adj[t]) if (Has(open, j)) return true;
            return false;
        }

        // 冲穴开销系数：相邻已开的窍穴里有「生」它的 ×0.8；否则有「克」它的 ×1.3；否则 ×1。src = 起作用的那个窍穴（没有为 -1）
        public static float RelFactor(int[] elem, ulong open, int t, out int src)
        {
            src = -1; int ke = -1;
            foreach (var j in Adj[t])
            {
                if (!Has(open, j)) continue;
                var r = WuXing.Relation((Element)elem[j], (Element)elem[t]);
                if (r == WxRelation.Sheng) { src = j; return 0.8f; }
                if (r == WxRelation.Ke && ke < 0) ke = j;
            }
            src = ke;
            return ke >= 0 ? 1.3f : 1f;
        }
        public static float RelFactor(int[] elem, ulong open, int t) => RelFactor(elem, open, t, out _);

        // 开了 t 之后，它所在的同属性串有多长
        public static int ChainLenIfOpened(int[] elem, ulong open, int t)
        {
            var comp = new int[N];
            var chains = Chains(elem, open, comp);
            int len = 1; var seen = new HashSet<int>();
            foreach (var j in Adj[t]) if (comp[j] >= 0 && elem[j] == elem[t] && seen.Add(comp[j])) len += chains[comp[j]].len;
            return len;
        }

        // 开窍选路（修士用；玩家没选时也用它）：接长已有的同属性串 > 主属性 > 其他；被「生」的 +2，被「克」的 −2；
        // 主属性暂时连不上串、但挨着未开的主属性窍穴 +1（开个头）；同分随机。没有可冲的返回 -1
        public static int PickRoute(int[] elem, ulong open, int dominant, Func<int, bool> blocked, Func<double> rng)
        {
            var best = new List<int>(); int bestS = int.MinValue;
            for (int t = 0; t < N; t++)
            {
                if (!Openable(open, t) || (blocked != null && blocked(t))) continue;
                bool joins = false, domNear = false;
                foreach (var j in Adj[t])
                {
                    if (Has(open, j) && elem[j] == elem[t]) joins = true;
                    if (!Has(open, j) && elem[j] == dominant) domNear = true;
                }
                int s = joins ? 10 + ChainLenIfOpened(elem, open, t) : elem[t] == dominant ? 5 : 0;
                float rf = RelFactor(elem, open, t);
                if (rf < 1) s += 2; else if (rf > 1) s -= 2;
                if (!joins && elem[t] == dominant && domNear) s += 1;
                if (s > bestS) { bestS = s; best.Clear(); }
                if (s == bestS) best.Add(t);
            }
            return best.Count == 0 ? -1 : best[Math.Min(best.Count - 1, (int)(rng() * best.Count))];
        }

        // 已开窍穴的五行分布（分属性灵力池按它分）
        public static int[] OpenCounts(int[] elem, ulong open)
        {
            var c = new int[5];
            for (int i = 0; i < N; i++) if (Has(open, i)) c[elem[i]]++;
            return c;
        }
    }
}
```

- [ ] **Step 5: 跑测试确认通过**

Run: `./Tests/Sim/run.sh`
Expected: `全部通过（10）`。（删掉的 `PoolMax` 还在 QiCultivator、Combat 里用着，Task 5 才改；所以 Task 2–5 之间不要让 Unity refresh。）

- [ ] **Step 6: 检查点**：测试全过。

---

### Task 3: 模拟层接上窍穴（Agent + WorldSim.Xue）

**Files:**
- Create: `XianxiaUnity/Tests/Sim/XueSimTests.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Sim/Agent.cs`
- Create: `XianxiaUnity/Assets/Scripts/Sim/WorldSim.Xue.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Sim/WorldSim.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Sim/WorldSim.Items.cs:44`
- Modify: `XianxiaUnity/Assets/Scripts/Sim/WorldSim.Social.cs:36`

- [ ] **Step 1: 写失败的测试 XueSimTests.cs**

```csharp
// 模拟层窍穴测试：出生、开局人口、每月冲穴只开相邻的、开销、改目标、引导加压与受损、灵气守恒
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class XueSimTests
{
    static WorldSim NewSim(int seed = 5) { var f = new WorldField { Seed = seed }; f.Init(); return new WorldSim(f); }
    // 已开的穴都能经已开的穴走回气海
    static bool Connected(Agent a)
    {
        var seen = new bool[36]; var st = new Stack<int>(); st.Push(Meridians.Qihai); seen[Meridians.Qihai] = true;
        while (st.Count > 0) { int i = st.Pop(); foreach (var j in Meridians.Adj[i]) if (!seen[j] && a.IsOpen(j)) { seen[j] = true; st.Push(j); } }
        for (int i = 0; i < 36; i++) if (a.IsOpen(i) && !seen[i]) return false;
        return true;
    }
    static double Total(WorldSim s, Agent a) { double t = a.Qi + a.Mana; foreach (var arr in s.Field.Field) foreach (var v in arr) t += v; return t; }

    public static void Register()
    {
        T.Case("出生：布局与灵根配比一致，只开气海，效率按已开算", () =>
        {
            var s = NewSim();
            for (int k = 0; k < 50; k++)
            {
                var a = s.NewAgent(30, 30, 16);
                for (int e = 0; e < 5; e++) T.Eq(a.Counts[e], a.XueElem.Count(x => x == e), "属性数量");
                T.Eq(1, a.Opened, "开窍数"); T.Eq(1UL << Meridians.Qihai, a.XueOpen, "已开位图");
                var want = new float[5]; Meridians.Efficiency(a.Counts, a.XueElem, a.XueOpen, want);
                for (int e = 0; e < 5; e++) T.Near(want[e], a.Eff[e], 1e-6, "效率");
            }
        });
        T.Case("开局人口：已开集合连通且含气海、个数对得上；筑基以上全开", () =>
        {
            var s = NewSim(); s.Init();
            foreach (var a in s.Agents)
            {
                T.Eq(Meridians.Count(a.XueOpen), a.Opened, $"{a.Name} 开窍数与位图");
                T.True(a.IsOpen(Meridians.Qihai) && Connected(a), $"{a.Name} 已开窍穴不连通");
                if (a.Realm >= 1) T.Eq(Meridians.All, a.XueOpen, $"{a.Name} 筑基以上应全开");
            }
        });
        T.Case("每月冲穴：只开挨着已开的，开到 36 窍筑基", () =>
        {
            var s = NewSim(); var a = s.NewAgent(30, 30, 16);
            for (int m = 0; m < 400 && a.Realm == 0; m++)
            {
                a.Qi += 30; s.Advance(a);
                T.True(Connected(a), $"第 {m} 月已开窍穴不连通");
                T.Eq(Meridians.Count(a.XueOpen), a.Opened, "开窍数与位图");
            }
            T.Eq(1, a.Realm, "应已筑基"); T.Eq(Meridians.All, a.XueOpen, "全开");
        });
        T.Case("冲穴开销：带生克系数；灵气不够不开、够了开目标", () =>
        {
            var s = NewSim(); var a = s.NewAgent(30, 30, 16);
            s.Advance(a);
            int t = a.XueTarget; T.True(t >= 0, "应自动选出目标");
            float cost = s.OpenCost(a, t);
            T.Near(WorldSim.OpenBase * a.KFactor * (1 + a.Opened * 0.04f) * Meridians.RelFactor(a.XueElem, a.XueOpen, t), cost, 1e-4, "开销公式");
            a.Qi = cost * 0.9f; s.Advance(a); T.Eq(1, a.Opened, "不够不开");
            a.Qi = cost; s.Advance(a); T.Eq(2, a.Opened, "够了就开"); T.True(a.IsOpen(t), "开的是目标");
        });
        T.Case("改目标：只能选可冲的，不损失灵气", () =>
        {
            var s = NewSim(); var a = s.NewAgent(30, 30, 16);
            a.Qi = 1;
            T.True(!s.SetTarget(a, 0), "百会不挨着气海");
            T.True(s.SetTarget(a, 9) && a.XueTarget == 9, "神阙可冲");
            T.True(s.SetTarget(a, 11) && a.XueTarget == 11, "关元可冲");
            T.Near(1, a.Qi, 1e-6, "灵气不变");
        });
        T.Case("引导：绿区从灵力转灵气；红线以上受损（灵气散半、灵力散三成、半年冲不得、改选）；总量守恒；没打坐不行", () =>
        {
            var s = NewSim(); var a = s.NewAgent(30, 30, 16);
            a.Meditating = true; a.Mana = 10; a.LastGain = 0.5f;
            s.Advance(a); int t = a.XueTarget;
            double before = Total(s, a);
            var r = s.Guide(a, 0.1f, 0.5f, 3);
            T.Near(1.5 * Math.Max(0.5 * 3, s.OpenCost(a, t) * 0.02) * 0.1, r.Added, 1e-4, "绿区转入量");
            T.Near(before, Total(s, a), 1e-3, "转入后守恒");
            T.Eq(0f, s.Guide(a, 0.1f, 0.3f, 3).Added, "压力不够不转");
            a.Qi = 2; float mana = a.Mana; double before2 = Total(s, a);
            r = s.Guide(a, 0.1f, 0.99f, 3);
            T.True(r.Hurt, "应受损");
            T.Near(1, a.Qi, 1e-5, "灵气散一半"); T.Near(mana * 0.7, a.Mana, 1e-4, "灵力散三成");
            T.True(s.Hurt(a, t) && !s.CanTarget(a, t), "受损的穴冲不得");
            T.True(a.XueTarget != t && a.XueTarget >= 0, "已改选别的穴");
            T.Near(before2, Total(s, a), 1e-3, "受损后守恒");
            a.Meditating = false; a.Mana = 10;
            T.Eq(0f, s.Guide(a, 0.1f, 0.5f, 3).Added, "没打坐不能引导");
        });
        T.Case("引导够了立刻开穴", () =>
        {
            var s = NewSim(); var a = s.NewAgent(30, 30, 16);
            a.Meditating = true; a.Mana = 100; a.LastGain = 1;   // 一帧转入 0.45，只够开这一个
            s.Advance(a); int t = a.XueTarget;
            a.Qi = s.OpenCost(a, t) - 0.01f;
            var r = s.Guide(a, 0.1f, 0.5f, 3);
            T.True(r.Opened && a.IsOpen(t) && a.Opened == 2, "应已开");
        });
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `./Tests/Sim/run.sh`
Expected: 编译失败，`'Agent' does not contain a definition for 'XueElem'` 等

- [ ] **Step 3: Agent 加字段（Agent.cs）**

在 `public int Opened;                // 已开窍穴` 下一行插入：
```csharp
        // 窍穴（规则见 Rules/Meridians）：每穴的五行（出生定）、已开（位图，Opened = 位数）、正在冲的目标、经脉受损到哪个月
        public int[] XueElem = new int[36];
        public ulong XueOpen;
        public int XueTarget = -1;
        public long[] XueHurtUntil = new long[36];
        public bool IsOpen(int i) => Meridians.Has(XueOpen, i);
        public float InnateEff(int e) => (float)LingGen.Pow13(Counts[e]);   // 天生效率（全开且连成一串时的效率）
```

- [ ] **Step 4: 写 WorldSim.Xue.cs**

```csharp
// 世界模拟 · 窍穴：出生布局、开局人口的已开窍穴、每月冲穴、选路、玩家亲手引导（加压 / 受损）
// 规则见 Rules/Meridians.cs。冲穴进度就是修士体内已炼化、积攒的灵气 Qi（练气期炼化的灵气全部用来冲穴，不另设进度）
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float GuideLow = 0.45f;   // 引导加压：绿区下沿
        public const int HurtMonths = 6;       // 经脉受损后多少个月冲不得

        // 玩家没选目标（或目标失效）时自动选了一个：3D 层据此提示
        public event Action<Agent, int> OnAutoTarget;

        // 引导加压的红线：神识越强越稳
        public static float Redline(Agent a) => 0.7f + 0.25f * Math.Min(1f, a.Shenshi / 220f);

        // 出生：按灵根配比生成窍穴布局，气海自开
        void InitXue(Agent a)
        {
            a.XueElem = Meridians.Layout(a.Counts, RngFunc);
            a.XueOpen = 1UL << Meridians.Qihai;
            a.Opened = 1;
            a.XueTarget = -1;
            Array.Clear(a.XueHurtUntil, 0, a.XueHurtUntil.Length);
        }

        // 开局人口：练气的人按选路连开到 n 个；n ≥ 36（筑基及以上）全开
        void PreOpen(Agent a, int n)
        {
            if (n >= Xue) { a.XueOpen = Meridians.All; a.Opened = Xue; RecalcEff(a); return; }
            while (a.Opened < n) { int t = PickTarget(a); if (t < 0) break; OpenXue(a, t); }
        }

        public void RecalcEff(Agent a) => Meridians.Efficiency(a.Counts, a.XueElem, a.XueOpen, a.Eff);
        public bool Hurt(Agent a, int i) => i >= 0 && i < Xue && a.XueHurtUntil[i] > Field.Tick;
        public bool CanTarget(Agent a, int i) => a.Realm == 0 && Meridians.Openable(a.XueOpen, i) && !Hurt(a, i);
        public int PickTarget(Agent a) => Meridians.PickRoute(a.XueElem, a.XueOpen, a.Dominant, i => Hurt(a, i), RngFunc);
        public bool SetTarget(Agent a, int i) { if (!CanTarget(a, i)) return false; a.XueTarget = i; return true; }

        // 冲某个窍穴要多少灵气（t 无效时不算生克）
        public float OpenCost(Agent a, int t) => OpenBase * a.KFactor * (1 + a.Opened * 0.04f) * (t >= 0 && t < Xue ? Meridians.RelFactor(a.XueElem, a.XueOpen, t) : 1);
        public float OpenCost(Agent a) => OpenCost(a, a.XueTarget);

        public void OpenXue(Agent a, int i)
        {
            a.XueOpen |= 1UL << i; a.Opened++;
            RecalcEff(a);
            if (a.IsPlayer) Log($"你开辟了「{Meridians.Names[i]}」（第 {a.Opened} 个窍穴）", a);
        }

        void EnsureTarget(Agent a)
        {
            if (CanTarget(a, a.XueTarget)) return;
            a.XueTarget = PickTarget(a);
            if (a.IsPlayer && a.XueTarget >= 0) OnAutoTarget?.Invoke(a, a.XueTarget);
        }

        // 练气：积攒的灵气够了就开目标窍穴，剩下的接着冲下一个；36 窍全开即筑基
        void TryOpen(Agent a)
        {
            for (int guard = 0; guard < Xue && a.Realm == 0 && a.Opened < Xue; guard++)
            {
                EnsureTarget(a);
                if (a.XueTarget < 0) return;
                float cost = OpenCost(a, a.XueTarget);
                if (a.Qi < cost) return;
                a.Qi -= cost;
                OpenXue(a, a.XueTarget);
                if (a.Opened >= Xue) Breakthrough(a, 1);
            }
        }

        public struct GuideResult { public float Added; public bool Hurt, Opened; }

        // 亲手引导（玩家打坐时在内视里按住左键）：pressure 0–1，monthsPerSec 当前光阴流速
        //   绿区 [0.45, 红线]：每秒从灵力转入灵气 1.5 倍自动速度（至少每秒开销的 2%）；灵力不够就按剩下的；够了立刻开穴
        //   超过红线：经脉受损——积攒的灵气散掉一半、灵力散掉三成（都回脚下灵气场），这个窍穴半年冲不得，改选别的
        public GuideResult Guide(Agent a, float dt, float pressure, float monthsPerSec)
        {
            var r = new GuideResult();
            if (!a.Meditating || !CanTarget(a, a.XueTarget)) return r;
            int t = a.XueTarget;
            if (pressure > Redline(a))
            {
                float lost = a.Qi * 0.5f + a.Mana * 0.3f;
                a.Qi *= 0.5f; a.Mana *= 0.7f;
                DepositSpread(a, lost);
                a.XueHurtUntil[t] = Field.Tick + HurtMonths;
                r.Hurt = true;
                if (a.IsPlayer) Log($"冲击「{Meridians.Names[t]}」用力过猛，经脉受损，半年内冲不得", a);
                EnsureTarget(a);
                return r;
            }
            if (pressure < GuideLow) return r;
            float cost = OpenCost(a, t);
            float add = Math.Min(1.5f * Math.Max(a.LastGain * monthsPerSec, cost * 0.02f) * dt, a.Mana);
            if (add <= 0) return r;
            a.Mana -= add; a.Qi += add; r.Added = add;
            int before = a.Opened;
            TryOpen(a);
            r.Opened = a.Opened > before;
            return r;
        }

        // 修士身上的灵气散回脚下灵气场（按灵根配比分到五行）
        void DepositSpread(Agent a, float amount)
        {
            if (amount <= 0) return;
            int cx = (int)a.X, cy = (int)a.Y;
            for (int e = 0; e < 5; e++) if (a.Counts[e] > 0) Field.Deposit(cx, cy, (Element)e, amount * a.Counts[e] / Xue);
        }
    }
}
```

- [ ] **Step 5: 改 WorldSim.cs**

5a. `NewAgent`：把
```csharp
            Array.Copy(counts, a.Counts, 5);
            SetTalent(a);
```
换成
```csharp
            Array.Copy(counts, a.Counts, 5);
            InitXue(a);
            SetTalent(a);
```

5b. `SetTalent`：把
```csharp
            for (int e = 0; e < 5; e++) a.Eff[e] = a.Counts[e] > 0 ? (float)Math.Pow(a.Counts[e] / (double)Xue, 1.3) : 0;
```
换成
```csharp
            RecalcEff(a);
```

5c. `Cultivate`：把
```csharp
            float openFrac = a.Realm == 0 ? 0.4f + 0.6f * (a.Opened / (float)Xue) : 1;
            float k = AbsorbK * RealmAbsorb[a.Realm] * openFrac * MasterBonus(a) * AbsorbFactor(a) * scale;
```
换成
```csharp
            float k = AbsorbK * RealmAbsorb[a.Realm] * MasterBonus(a) * AbsorbFactor(a) * scale;   // 开窍程度已算在 Eff 里
```

5d. `Advance` 的练气分支：把
```csharp
            if (a.Realm == 0)
            {
                float cap = 20 + a.Opened * 2;
                a.Qi = Math.Min(a.Qi, cap * 3);
                float cost = OpenCost(a);
                while (a.Qi >= cost && a.Opened < Xue)
                {
                    a.Qi -= cost; a.Opened++;
                    if (a.IsPlayer) Log($"你开辟了第 {a.Opened} 个窍穴", a);
                    if (a.Opened >= Xue) { Breakthrough(a, 1); break; }
                    cost = OpenCost(a);
                }
                return;
            }
```
换成
```csharp
            if (a.Realm == 0)
            {
                a.Qi = Math.Min(a.Qi, QiCap(a));
                TryOpen(a);
                return;
            }
```

5e. 删掉旧的一行（已移到 WorldSim.Xue.cs）：
```csharp
        public float OpenCost(Agent a) => OpenBase * a.KFactor * (1 + a.Opened * 0.04f);
```

5f. `Die`：把
```csharp
            int cx = (int)a.X, cy = (int)a.Y;
            for (int e = 0; e < 5; e++) if (a.Counts[e] > 0) Field.Deposit(cx, cy, (Element)e, rest * a.Counts[e] / Xue);
```
换成
```csharp
            DepositSpread(a, rest);
```

5g. `InitAgents`：把
```csharp
                if (realm == 0) a.Opened = RandInt(0, 30);
                else
                {
                    a.Opened = Xue;
```
换成
```csharp
                if (realm == 0) PreOpen(a, RandInt(1, 30));
                else
                {
                    PreOpen(a, Xue);
```

- [ ] **Step 6: 灵药价值、同道判断改用天生效率**

`WorldSim.Items.cs:44`：
```csharp
        public static float HerbValueFor(Agent a, Element e) => Math.Min(1, 1.5f * a.InnateEff((int)e) + 0.1f);
```
`WorldSim.Social.cs:36`：
```csharp
        static bool ShareElement(Agent a, Agent b) { for (int e = 0; e < 5; e++) if (a.InnateEff(e) > 0.05f && b.InnateEff(e) > 0.05f) return true; return false; }
```

- [ ] **Step 7: 跑测试确认通过**

Run: `./Tests/Sim/run.sh`
Expected: `全部通过（17）`

- [ ] **Step 8: 检查点**：测试全过。

---

### Task 4: 节奏对比与调参

**Files:**
- Modify（视结果）: `XianxiaUnity/Assets/Scripts/Rules/Meridians.cs`（`InnateShare`）

基准（Task 1 Step 5 记下的那一行）：`中位 513 月，平均 555 月；筑基 37 人；百年后筑基及以上 197 人`。

- [ ] **Step 1: 跑新规则的节奏**

Run: `./Tests/Sim/run.sh pace`
记下：中位月数 M、筑基人数、百年后筑基及以上人数。

- [ ] **Step 2: 判断**

- 若 M 在 [411, 616]（基准 513 的 ±20%）且百年后筑基及以上在 [158, 236]：不调，跳到 Step 4。
- 若 M > 616 或人数偏少（太慢）：`InnateShare` 依次试 0.4、0.5、0.6。
- 若 M < 411 或人数偏多（太快）：`InnateShare` 依次试 0.2、0.1。

每改一次 `Meridians.cs` 里的 `public const float InnateShare = …;`，就重跑 Step 1；取第一个落进区间的值。

- [ ] **Step 3: 若到 0.6 / 0.1 仍不在区间**：停下，把三组数字报给用户再定（不动别的常数）。

- [ ] **Step 4: 跑全部测试**（`InnateShare` 改动后，效率测试用的是常量本身，应仍通过）

Run: `./Tests/Sim/run.sh`
Expected: `全部通过（17）`

- [ ] **Step 5: 检查点**：在本任务下记下最终 `InnateShare` 和对应的节奏数字。

**结果（2026-12-06）：** 0.3 → 中位 661 月（太慢）；0.4 → 687；0.5 → 中位 581 月、平均 590、筑基 44 人、百年后筑基及以上 208 人 ✓。取 `InnateShare = 0.5`。

---

### Task 5: 玩家灵力池按已开窍穴分（QiCultivator、Combat、WorldRuntime）

**Files:**
- Modify: `XianxiaUnity/Assets/Scripts/Player/QiCultivator.cs`（约 91、109–117、125、133、150、233–234、485 行）
- Modify: `XianxiaUnity/Assets/Scripts/Game/Combat.cs:200`
- Modify: `XianxiaUnity/Assets/Scripts/Game/WorldRuntime.cs`

- [ ] **Step 1: QiCultivator 加分池方法**

在 `public void ScalePools(float f) { … }` 这一行后面插入：
```csharp
        // 分属性灵力池：按已开窍穴的五行分布分（开了才能存）；没接入世界时按灵根配比
        int[] _openCounts;
        public float PoolShare(int e)
        {
            if (_openCounts == null) return LG.Counts[e] / (float)LingGen.Xue;
            int s = 0; foreach (var c in _openCounts) s += c;
            return s > 0 ? _openCounts[e] / (float)s : 0;
        }
        public float PoolCap(int e) => poolTotal * PoolShare(e);
        public bool CanHold(int e) => PoolShare(e) > 0;
        // 开了新窍穴：改分池上限；装不下的灵力（斗法单位）交给世界散回灵气场
        public float[] SetOpenCounts(int[] openCounts)
        {
            _openCounts = (int[])openCounts.Clone();
            var spill = new float[5];
            for (int e = 0; e < 5; e++) { float cap = PoolCap(e); if (Pool[e] > cap) { spill[e] = Pool[e] - cap; Pool[e] = cap; } }
            FixElem();
            return spill;
        }
        void FixElem() { if (CanHold(CurElem)) return; for (int e = 0; e < 5; e++) if (CanHold(e)) { CurElem = e; return; } }
```

- [ ] **Step 2: QiCultivator 改调用处**

- `Init()` 里：`for (int e = 0; e < 5; e++) Pool[e] = LG.PoolMax((Element)e, poolTotal);` → `for (int e = 0; e < 5; e++) Pool[e] = PoolCap(e);`
- `SetLingGen` 整个换成：
```csharp
        // 换灵根 / 改池子大小（转世、突破时由世界调用）；fill：池子充满的比例；openCounts：已开窍穴的五行分布
        public void SetLingGen(int[] counts, float total, float fill = 1, int[] openCounts = null)
        {
            lingGen = (int[])counts.Clone();
            LG = new LingGen(lingGen);
            poolTotal = total;
            _openCounts = openCounts != null ? (int[])openCounts.Clone() : null;
            Pool = new float[5];
            for (int e = 0; e < 5; e++) Pool[e] = PoolCap(e) * fill;
            CurElem = (int)LG.Dominant;
            FixElem();
        }
```
- `SetElem`：`if (LG.Has((Element)e)) CurElem = e;` → `if (CanHold(e)) CurElem = e;`
- T 键循环：`if (LG.Has((Element)n)) break;` → `if (CanHold(n)) break;`
- `Regen` 里：
```csharp
                if (!LG.Has((Element)e)) continue;
                float cap = LG.PoolMax((Element)e, poolTotal), want = Mathf.Min(cap - Pool[e], rate * LG.Counts[e] / LingGen.Xue);
```
换成
```csharp
                if (!CanHold(e)) continue;
                float cap = PoolCap(e), want = Mathf.Min(cap - Pool[e], rate * PoolShare(e));
```
- `OnGUI` 里：`for (int e = 0; e < 5; e++) if (LG.Has((Element)e)) pools.Add($"{WuXing.Names[e]}{Pool[e]:F0}/{LG.PoolMax((Element)e, poolTotal):F0}");` → `for (int e = 0; e < 5; e++) if (CanHold(e)) pools.Add($"{WuXing.Names[e]}{Pool[e]:F0}/{PoolCap(e):F0}");`

- [ ] **Step 3: Combat.cs:200**

`float cap = Qi.LG.PoolMax((Element)e, Qi.poolTotal);` → `float cap = Qi.PoolCap(e);`

- [ ] **Step 4: WorldRuntime 同步已开分布**

4a. `SpawnPlayer`：`Qi.SetLingGen(a.Counts, Sim.ManaCap(a) * WorldSim.ManaToDuel);` → `Qi.SetLingGen(a.Counts, Sim.ManaCap(a) * WorldSim.ManaToDuel, 1, Meridians.OpenCounts(a.XueElem, a.XueOpen));`

4b. `MonthTick`：在 `Qi.shenshiCap = Player.Shenshi;` 后面加一行：
```csharp
            if (Player.Opened != openedBefore) SyncOpenPools();
```

4c. 在 `SyncManaFromSim` 方法后面加：
```csharp
        // 开了新窍穴：分属性灵力池按已开窍穴重新分，装不下的散回脚下灵气场
        public void SyncOpenPools()
        {
            if (Player == null) return;
            var spill = Qi.SetOpenCounts(Meridians.OpenCounts(Player.XueElem, Player.XueOpen));
            int cx = (int)Player.X, cy = (int)Player.Y;
            for (int e = 0; e < 5; e++) Field.Deposit(cx, cy, (Element)e, spill[e] / WorldSim.ManaToDuel);
        }
        // 当前光阴流速（月/秒）
        public float MonthsPerSec => 1f / secondsPerMonth * (Player != null && Player.Meditating ? meditateSpeedup : 1);
```

- [ ] **Step 5: 离线编译运行时程序集**

先把新文件追加进 rsp：
```bash
printf ' "Assets/Scripts/Rules/Meridians.cs" "Assets/Scripts/Sim/WorldSim.Xue.cs"' >> /tmp/xx_csc.rsp
```
Run: 常用命令里的运行时编译。
Expected: `exit 0`（此时 QiFx 还是旧逻辑，但它不依赖被删的 API）。若报 `PoolMax`，说明还有漏改处，按报错行改成 `PoolCap(e)`。

- [ ] **Step 6: 检查点**：运行时编译 `exit 0`，`./Tests/Sim/run.sh` 全过。

---

### Task 6: PlayerRig（炼丹炼器与内视共用的「定住身形、接管镜头」）

**Files:**
- Create: `XianxiaUnity/Assets/Scripts/Game/PlayerRig.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Game/PlayerCraft.cs:64,141-157,654-668`

- [ ] **Step 1: 写 PlayerRig.cs**

```csharp
// 接管玩家操控：炼丹炼器、内视时定住身形（停掉入门资源的输入组件、清空残留输入），接管镜头（停掉 Cinemachine 大脑）
// 入门资源的组件按类型名找（不直接引用它们的程序集）
using System.Linq;
using UnityEngine;

namespace Xianxia.Game
{
    public static class PlayerRig
    {
        static Transform _owner; static Behaviour _pin; static Component _sai;

        static void Find(Transform p)
        {
            if (_owner == p && _pin != null) return;
            _owner = p;
            _pin = p.GetComponents<Behaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "PlayerInput");
            _sai = p.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "StarterAssetsInputs");
        }

        // 定住 / 放开
        public static void LockInput(Transform player, bool on)
        {
            Find(player);
            if (_pin != null) _pin.enabled = !on;
            ZeroInput(player);
        }

        // 清空残留的移动、转镜头、跳、跑（定住期间每帧调用）
        public static void ZeroInput(Transform player)
        {
            Find(player);
            if (_sai == null) return;
            var t = _sai.GetType();
            t.GetField("move")?.SetValue(_sai, Vector2.zero);
            t.GetField("look")?.SetValue(_sai, Vector2.zero);
            t.GetField("jump")?.SetValue(_sai, false);
            t.GetField("sprint")?.SetValue(_sai, false);
        }

        // 接管 / 交还镜头
        public static void TakeCamera(bool take)
        {
            var cam = Camera.main; if (cam == null) return;
            var brain = cam.GetComponents<Behaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "CinemachineBrain");
            if (brain != null) brain.enabled = !take;
        }
    }
}
```

- [ ] **Step 2: PlayerCraft 改用 PlayerRig**

- 第 64 行 `Behaviour _brain, _pinput; Component _sai;` 删掉。
- `Lock` 与 `ZeroInput` 两个方法整体换成：
```csharp
        // 定住身形：停掉入门资源的输入组件（不再走、不再跳），我们自己读键盘
        void Lock(bool on) => PlayerRig.LockInput(W.PlayerT, on);
        void ZeroInput() => PlayerRig.ZeroInput(W.PlayerT);
```
- `TakeCamera` 里的
```csharp
            _brain = cam.GetComponents<Behaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "CinemachineBrain");
            if (_brain != null) _brain.enabled = false;
```
换成 `PlayerRig.TakeCamera(true);`
- `ReleaseCamera` 里的 `if (_brain != null) _brain.enabled = true;` 换成 `PlayerRig.TakeCamera(false);`

- [ ] **Step 3: 离线编译**

```bash
printf ' "Assets/Scripts/Game/PlayerRig.cs"' >> /tmp/xx_csc.rsp
```
Run: 运行时编译。Expected: `exit 0`（若 `System.Linq` 在 PlayerCraft 里不再用到，不影响编译）。

- [ ] **Step 4: 检查点**：编译通过。（炼丹炼器的回归在 Task 10 一起跑。）

---

### Task 7: QiFx 改读真实窍穴，画内视光效

**Files:**
- Modify: `XianxiaUnity/Assets/Scripts/Game/QiFx.cs`

- [ ] **Step 1: 文件头注释、穴名、内视状态**

1a. 第 1–6 行注释里「窍穴内视（已开的亮、未开的暗、正在开的随进度变大闪烁）；督脉上行、任脉下行的小周天」改为「窍穴（按真实属性着色：已开亮、可冲呼吸、目标套光环、受损暗红）；灵气沿已开经脉流动；正在冲的窍穴有灵气涌入」，并在末尾加一行：
```csharp
// 内视（InnerView 打开时）：玩家身上画全套窍穴、经脉、灵根串、冲穴流光和随境界变化的丹田，光点放在内视层透过身体可见
```

1b. 删掉 `public static readonly string[] Names;` 和静态构造 `static QiFx() { Names = …; }`，改为：
```csharp
        public static string PointName(int i) => Points[i].Name;   // 与 Meridians.Names 一致（DevProbe.XueCheck 核对）
```

1c. 第 26 行注释 `// 两根骨骼之间按比例取点，再沿身体朝向偏移（米）；depth 越小越先开（从丹田往外）` 改成 `// 两根骨骼之间按比例取点，再沿身体朝向偏移（米）；顺序与 Rules/Meridians 的编号一致`。

1d. 删掉 `static readonly int[] Zhoutian = …;` 和它上面那行注释、`static readonly int[][] Chains = …;`、`void Meridians(Body b) {…}`、`Vector3 AlongPath(Body b, float u) {…}`、`static int PickElem(int[] counts, int seed) {…}`。

1e. 在 `public float npcRange = 70;` 下面加：
```csharp
        // 内视（InnerView 每帧设置）
        [System.NonSerialized] public bool Neishi;
        [System.NonSerialized] public int Hover = -1;
        [System.NonSerialized] public bool Guiding;
```

- [ ] **Step 2: Body 与登记**

`Body` 类里：
- 删 `public readonly int[] Elem = …;` 和 `public readonly int[] Rank = …;`
- `public int LastOpened = -1, LastRealm = -1;` → `public ulong LastOpen; public int LastRealm = -1;`

`Register` 里：
```csharp
            AssignXue(b);
            b.LastOpened = a.Opened; b.LastRealm = a.Realm;
```
→
```csharp
            b.LastOpen = a.XueOpen; b.LastRealm = a.Realm;
```
删掉 `AssignXue`、`IsOpen`、`NextToOpen` 三个方法（连同上面的注释）。

`MakePs` 里 `var go = new GameObject(name);` 下一行加：
```csharp
            if (inner) go.layer = InnerView.Layer;   // 内视时相机只看这一层
```

- [ ] **Step 3: UpdateBody 后半段**

从 `// 开窍、突破` 到方法结尾 `DantianGlow(b, now, true);\n        }` 整段换成：
```csharp
            // 开窍、突破
            if (b.Full && a.Realm == 0 && a.XueOpen != b.LastOpen)
                for (int i = 0; i < Points.Length; i++) if (a.IsOpen(i) && !Xianxia.Rules.Meridians.Has(b.LastOpen, i)) BurstAt(b, i, 26);
            if (b.LastRealm >= 0 && a.Realm > b.LastRealm) Breakthrough(b);
            b.LastOpen = a.XueOpen; b.LastRealm = a.Realm;

            float vis = b.Full && Neishi ? 1 : b.Show;   // 内视时不论打坐与否都看得见
            if (vis <= 0.01f) return;

            // 吸纳光点
            float perSec = b.Full ? Mathf.Min(playerMax, playerBase + playerK * Mathf.Sqrt(b.Rate))
                                  : Mathf.Min(npcMax, npcBase + npcK * Mathf.Sqrt(b.Rate));
            b.EmitAcc += perSec * b.Show * dt;
            while (b.EmitAcc >= 1) { b.EmitAcc -= 1; SpawnAbsorb(W, b); }

            if (!b.Full) { DantianGlow(b, now, false); return; }
            DrawInner(W, b, now, vis);
        }

        // ---------- 玩家身上：窍穴、经脉、灵根串、周天流光、冲穴流光、丹田 ----------
        static Color Dim(Color c) { var d = Color.Lerp(c, new Color(0.55f, 0.57f, 0.65f), 0.55f); d.a = 0.45f; return d; }

        void DrawInner(WorldRuntime W, Body b, float now, float vis)
        {
            var a = b.A; var S = W.Sim;
            int tgt = a.Realm == 0 ? a.XueTarget : -1;
            float prog = tgt >= 0 ? Mathf.Clamp01(a.Qi / Mathf.Max(1e-3f, S.OpenCost(a))) : 0;
            for (int i = 0; i < Points.Length; i++)
            {
                if (i == Dantian) continue;
                var ec = Fx.ElemColor(a.XueElem[i]);
                bool open = a.IsOpen(i), hurt = !open && S.Hurt(a, i);
                Color c; float s;
                if (open) { c = ec; c.a = 1; s = 0.11f * (0.85f + 0.15f * Mathf.Sin(now * 3 + i)); }
                else if (hurt) { c = new Color(0.75f, 0.12f, 0.1f, 0.6f + 0.4f * Mathf.Sin(now * 14)); s = 0.08f; }
                else if (i == tgt) { c = Color.Lerp(Dim(ec), ec, prog); c.a = 0.75f + 0.25f * prog; s = (0.07f + 0.08f * prog) * (0.75f + 0.25f * Mathf.Sin(now * 9)); }
                else if (Neishi && a.Realm == 0 && Xianxia.Rules.Meridians.Openable(a.XueOpen, i)) { c = ec; c.a = 0.45f + 0.35f * (0.5f + 0.5f * Mathf.Sin(now * 4 + i)); s = 0.075f; }
                else { c = Dim(ec); s = 0.06f; }
                if (Neishi && i == Hover) s *= 1.6f;
                c.a *= vis;
                Put(true, b.P[i], s, c);
            }
            if (tgt >= 0) Ring(b.P[tgt], 0.09f, now, Fx.ElemColor(a.XueElem[tgt]), vis);
            Channels(b, S, vis);
            Flow(b, now, vis);
            if (tgt >= 0) Inflow(b, tgt, prog, now, vis);
            if (Neishi) DantianInner(b, now); else DantianGlow(b, now, true);
        }

        // 目标窍穴外一圈缓慢旋转的光环（朝着镜头）
        void Ring(Vector3 p, float r, float now, Color c, float vis)
        {
            var cam = Camera.main; if (cam == null) return;
            var right = cam.transform.right; var up = cam.transform.up;
            c.a = 0.8f * vis;
            for (int k = 0; k < 12; k++)
            {
                float th = k / 12f * Mathf.PI * 2 + now * 1.2f;
                Put(true, p + (right * Mathf.Cos(th) + up * Mathf.Sin(th)) * r, 0.025f, c);
            }
        }

        // 经脉：40 条细点线。两端都开的亮（同属性相连的是灵根串，更粗更亮），一端开的暗，都没开的极暗，挨着受损窍穴的暗红
        void Channels(Body b, WorldSim S, float vis)
        {
            var a = b.A;
            foreach (var (i0, i1) in Xianxia.Rules.Meridians.Edges)
            {
                bool o0 = a.IsOpen(i0), o1 = a.IsOpen(i1);
                bool hurt = (!o0 && S.Hurt(a, i0)) || (!o1 && S.Hurt(a, i1));
                Color c; float s, step;
                if (o0 && o1)
                {
                    bool root = a.XueElem[i0] == a.XueElem[i1];
                    c = Color.Lerp(Fx.ElemColor(a.XueElem[i0]), Fx.ElemColor(a.XueElem[i1]), 0.5f);
                    c.a = root ? 0.75f : 0.45f; s = root ? 0.04f : 0.028f; step = root ? 0.028f : 0.035f;
                }
                else if (hurt) { c = new Color(0.6f, 0.1f, 0.08f, 0.5f); s = 0.026f; step = 0.035f; }
                else if (o0 || o1) { c = new Color(0.7f, 0.72f, 0.8f, 0.22f); s = 0.024f; step = 0.04f; }
                else { c = new Color(0.6f, 0.62f, 0.7f, 0.1f); s = 0.02f; step = 0.05f; }
                c.a *= vis;
                var p0 = b.P[i0]; var p1 = b.P[i1];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(p0, p1) / step));
                for (int k = 1; k < n; k++) Put(true, Vector3.Lerp(p0, p1, k / (float)n), s, c);
            }
        }

        // 周天：灵气光点沿已开的经脉流动（方向即 Edges 的 a → b），吸纳越快越密越快
        void Flow(Body b, float now, float vis)
        {
            var a = b.A; var edges = Xianxia.Rules.Meridians.Edges;
            float speed = 0.25f + Mathf.Min(1.2f, Mathf.Sqrt(b.Rate) * 0.3f);
            int per = 1 + Mathf.Min(3, Mathf.RoundToInt(Mathf.Sqrt(b.Rate)));
            for (int e = 0; e < edges.Length; e++)
            {
                var (i0, i1) = edges[e];
                if (!a.IsOpen(i0) || !a.IsOpen(i1)) continue;
                var p0 = b.P[i0]; var p1 = b.P[i1];
                float len = Mathf.Max(0.05f, Vector3.Distance(p0, p1));
                for (int k = 0; k < per; k++)
                {
                    float u = Mathf.Repeat(now * speed / len + k / (float)per + e * 0.37f, 1);
                    var c = Fx.ElemColor(u < 0.5f ? a.XueElem[i0] : a.XueElem[i1]); c.a = 0.85f * vis;
                    Put(true, Vector3.Lerp(p0, p1, u), 0.06f, c);
                }
            }
        }

        // 冲穴：灵气从相邻已开的窍穴沿经脉涌向目标，进度越高越密；引导加压时更快更亮
        void Inflow(Body b, int t, float prog, float now, float vis)
        {
            var a = b.A;
            int n = 2 + Mathf.RoundToInt(6 * prog) + (Guiding ? 6 : 0);
            float speed = Guiding ? 2.2f : 0.8f;
            foreach (var j in Xianxia.Rules.Meridians.Adj[t])
            {
                if (!a.IsOpen(j)) continue;
                var p0 = b.P[j]; var p1 = b.P[t];
                for (int k = 0; k < n; k++)
                {
                    float u = Mathf.Repeat(now * speed + k / (float)n, 1);
                    var c = Color.Lerp(Fx.ElemColor(a.XueElem[j]), Color.white, Guiding ? 0.35f : 0.1f);
                    c.a = (Guiding ? 1f : 0.7f) * vis * Mathf.Sin(Mathf.PI * u);
                    Put(true, Vector3.Lerp(p0, p1, u), Guiding ? 0.07f : 0.05f, c);
                }
            }
        }

        // 内视里的丹田：练气一团雾（随积蓄变浓），筑基下方多一圈光台，金丹一颗金球，元婴一个发光小人
        void DantianInner(Body b, float now)
        {
            var a = b.A; var S = WorldRuntime.I.Sim; var p = b.P[Dantian];
            var mix = MixColor(a.Counts);
            float fill = a.Realm == 0 ? Mathf.Clamp01(a.Qi / Mathf.Max(1e-3f, S.OpenCost(a))) : 1;
            for (int k = 0; k < 14; k++)
            {
                float th = k * 2.39996f + now * (0.6f + 0.05f * k), r = 0.035f + 0.03f * Mathf.Sin(k * 1.7f + now * 0.9f);
                var c = mix; c.a = 0.25f + 0.35f * fill;
                Put(true, p + new Vector3(Mathf.Cos(th) * r, 0.02f * Mathf.Sin(now * 1.3f + k), Mathf.Sin(th) * r), 0.05f, c);
            }
            if (a.Realm >= 1)
            {
                float dan = a.Realm == 1 ? Mathf.Clamp01(a.Dantian / (WorldSim.DanBase * a.KFactor)) : 1;
                var c = Color.Lerp(mix, new Color(1f, 0.92f, 0.7f), 0.5f); c.a = 0.4f + 0.5f * dan;
                for (int k = 0; k < 20; k++)
                {
                    float th = k / 20f * Mathf.PI * 2 + now * 0.4f;
                    Put(true, p + new Vector3(Mathf.Cos(th) * 0.11f, -0.05f, Mathf.Sin(th) * 0.11f), 0.03f, c);
                }
            }
            if (a.Realm == 2) Put(true, p, 0.16f + 0.02f * Mathf.Sin(now * 2.2f), new Color(1f, 0.82f, 0.32f, 1));
            if (a.Realm >= 3)
            {
                var c = new Color(0.82f, 0.55f, 1f, 1);
                Put(true, p + Vector3.up * 0.02f, 0.1f, c);              // 身
                Put(true, p + Vector3.up * 0.09f, 0.065f, c);            // 头
                Put(true, p, 0.22f, new Color(1f, 0.85f, 0.5f, 0.35f));  // 周身金光
            }
        }
```

- [ ] **Step 4: 其余小改**

4a. `DantianGlow` 的 `case 0:` 改用冲穴进度：
```csharp
                case 0: fill = Mathf.Clamp01(a.Qi / Mathf.Max(1e-3f, S.OpenCost(a))); c = Color.Lerp(new Color(0.85f, 0.88f, 0.95f), MixColor(a.Counts), 0.6f); break;
```

4b. `BurstAt` 换成带可选颜色的版本，并加受损爆光：
```csharp
        void BurstAt(Body b, int i, int n, Color? col = null)
        {
            var c = col ?? Fx.ElemColor(b.A.XueElem[i]);
            for (int k = 0; k < n; k++)
                _motes.Add(new Mote { Kind = K.Burst, B = b, Dur = Random.Range(0.5f, 0.9f), Size = Random.Range(0.04f, 0.08f), C = c, Inner = true, Pos = b.P[i], Vel = Random.onUnitSphere * Random.Range(0.8f, 2.2f), Drag = 3 });
        }
        // 经脉受损：那个窍穴迸出一团暗红
        public void HurtAt(Agent a, int i)
        {
            var b = BodyOf(a);
            if (b != null && i >= 0) BurstAt(b, i, 40, new Color(0.9f, 0.15f, 0.1f));
        }
```

4c. `StepMotes` 里吸纳光点那行 `Put(false, AbsorbPos(m, uj), m.Size * (1 - 0.22f * j), cj);` → `Put(Neishi && m.B.Full, AbsorbPos(m, uj), m.Size * (1 - 0.22f * j), cj);`（内视时玩家吸进来的光点也画在内视层）

- [ ] **Step 5: 离线编译**

Run: 运行时编译。
Expected: 报 `InnerView` 不存在（`InnerView.Layer`）——Task 9 会补上。其余应无错。若有别的错，按报错修。

---

### Task 8: InkGhost 着色器

**Files:**
- Create: `XianxiaUnity/Assets/Shaders/Guofeng/InkGhost.shader`

- [ ] **Step 1: 写着色器**

```hlsl
// 内视时的身体：中心几乎透明、边缘一圈淡墨（菲涅尔），不写深度，不挡后面的窍穴光点
Shader "Xianxia/InkGhost"
{
    Properties
    {
        _Color ("墨色", Color) = (0.62, 0.68, 0.8, 1)
        _Rim ("边缘浓度", Range(0, 1)) = 0.55
        _Core ("中心浓度", Range(0, 1)) = 0.04
        _Power ("边缘收紧", Range(0.5, 6)) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Rim, _Core, _Power;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.pos.xyz);
                o.pos = p.positionCS;
                o.n = TransformObjectToWorldNormal(i.n);
                o.v = GetWorldSpaceViewDir(p.positionWS);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half f = 1 - saturate(dot(normalize(i.n), normalize(i.v)));
                return half4(_Color.rgb, lerp(_Core, _Rim, pow(f, _Power)));
            }
            ENDHLSL
        }
    }
}
```

（着色器只能在 Unity 里编译；Task 10 refresh 后查 `Logs/Editor.log` 里有没有 `Shader error in 'Xianxia/InkGhost'`。）

---

### Task 9: InnerView + 接线（WorldRuntime、GameUI）

**Files:**
- Create: `XianxiaUnity/Assets/Scripts/Game/InnerView.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Game/WorldRuntime.cs`
- Modify: `XianxiaUnity/Assets/Scripts/Game/GameUI.cs`

- [ ] **Step 1: 写 InnerView.cs**

```csharp
// 内视：闭目内观自身——周围世界隐去，身体成淡墨虚影，36 窍穴、经脉、灵根串、丹田历历在目
//   V 进出（站着也能看、点选目标）；打坐时按住左键引导冲穴（压力进绿区加速，越过红线经脉受损）
//   右键拖动绕身体转（可转到背后），滚轮推拉；R 打坐 / 起身
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class InnerView : MonoBehaviour
    {
        public const int Layer = 30;                  // 内视时相机只看这一层：玩家身体 + 内视光点
        public const float PanelRight = 440;          // 左侧面板右沿（像素）：鼠标在面板上时不转镜头、不点穴
        public bool inkOff = true;                    // 内视时关掉全屏水墨（它会把深色背景洗成纸色）

        public bool On { get; private set; }
        public int Hover { get; private set; } = -1;
        public float Pressure { get; private set; }
        public bool Guiding { get; private set; }     // 这一帧压力在绿区、正在加速
        public string Msg { get; private set; }
        [System.NonSerialized] public float Yaw;      // 镜头绕身体的角度（0 = 正面）
        // 探针用：强制悬停某穴、强制按住左键、强制压力
        [System.NonSerialized] public int ForceHover = -1;
        [System.NonSerialized] public bool ForcePress;
        [System.NonSerialized] public float ForcePressure = -1;

        WorldRuntime W => WorldRuntime.I;
        Agent P => W.Player;

        float _pitch = 8, _dist = 2.2f, _shake;
        Vector3 _camVel;
        bool _pressArmed, _wasForce;                  // 这次按下是不是加压（按在别的可冲穴上是改目标，不加压）
        int _mask; CameraClearFlags _clear; Color _bg; bool _fog;   // 进来前的现场
        readonly List<(Renderer r, Material[] m, int layer)> _saved = new List<(Renderer, Material[], int)>();
        Material _ghost;
        UnityEngine.Rendering.Universal.FullScreenPassRendererFeature _ink; bool _inkWas;

        void Start()
        {
            var cam = Camera.main;
            if (cam != null) cam.cullingMask |= 1 << Layer;
        }

        public bool Enter(out string why)
        {
            why = null;
            if (W == null || W.PlayerDead) { why = "人已不在"; return false; }
            if (W.Combat.Active) { why = "斗法正酣，无暇内视"; return false; }
            if (W.Qi.Current != Xianxia.Player.QiCultivator.Mode.Ground) { why = "须落到地上才能内视"; return false; }
            var cam = Camera.main; if (cam == null) { why = "没有镜头"; return false; }
            if (On) return true;
            On = true; Msg = null; Pressure = 0; Yaw = 0; _pitch = 8; _camVel = Vector3.zero; _pressArmed = false;
            PlayerRig.LockInput(W.PlayerT, true);
            PlayerRig.TakeCamera(true);
            _mask = cam.cullingMask; _clear = cam.clearFlags; _bg = cam.backgroundColor; _fog = RenderSettings.fog;
            cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f); RenderSettings.fog = false;
            Ghost(true);
            Ink(false);
            _dist = FitDist(cam);
            W.QiFx.Neishi = true;
            // 还没选过目标（刚入仙途、没打坐过）：先按选路给一个，面板上才有东西可看
            if (P.Realm == 0 && !W.Sim.CanTarget(P, P.XueTarget)) W.Sim.SetTarget(P, W.Sim.PickTarget(P));
            return true;
        }

        public void Exit()
        {
            if (!On) return;
            On = false; Pressure = 0; Guiding = false; Hover = -1; ForcePress = false; ForceHover = -1; ForcePressure = -1;
            var cam = Camera.main;
            if (cam != null) { cam.cullingMask = _mask; cam.clearFlags = _clear; cam.backgroundColor = _bg; }
            RenderSettings.fog = _fog;
            Ghost(false);
            Ink(true);
            if (W != null)
            {
                PlayerRig.LockInput(W.PlayerT, false);
                if (W.QiFx != null) { W.QiFx.Neishi = false; W.QiFx.Hover = -1; W.QiFx.Guiding = false; }
            }
            PlayerRig.TakeCamera(false);
        }
        void OnDisable() => Exit();

        // 身体换成淡墨虚影，并挪到内视层；出去时换回原材质、原层
        void Ghost(bool on)
        {
            if (on)
            {
                if (_ghost == null) { var sh = Shader.Find("Xianxia/InkGhost"); _ghost = new Material(sh != null ? sh : Shader.Find("Sprites/Default")); }
                _saved.Clear();
                foreach (var r in W.PlayerT.GetComponentsInChildren<Renderer>())
                {
                    if (r is ParticleSystemRenderer) continue;
                    _saved.Add((r, r.sharedMaterials, r.gameObject.layer));
                    var ms = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < ms.Length; i++) ms[i] = _ghost;
                    r.sharedMaterials = ms;
                    r.gameObject.layer = Layer;
                }
            }
            else
            {
                foreach (var (r, m, layer) in _saved) if (r != null) { r.sharedMaterials = m; r.gameObject.layer = layer; }
                _saved.Clear();
            }
        }

        // 全屏水墨：进来时关、出去时还原
        void Ink(bool restore)
        {
            if (!inkOff) return;
            if (!restore)
            {
                _ink = null;
                foreach (var f in Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.FullScreenPassRendererFeature>())
                    if (f.name == "InkWash") _ink = f;
                if (_ink != null) { _inkWas = _ink.isActive; _ink.SetActive(false); }
            }
            else if (_ink != null) { _ink.SetActive(_inkWas); _ink = null; }
        }

        // 窍穴的上下跨度（世界坐标 y）
        (float lo, float hi) Span()
        {
            var b = W.QiFx.BodyOf(P);
            if (b == null) { float y = W.PlayerT.position.y; return (y, y + 1.6f); }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in b.P) { lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); }
            return (lo, hi);
        }
        // 让整个身体装进画面
        float FitDist(Camera cam)
        {
            var (lo, hi) = Span();
            return Mathf.Clamp(Mathf.Max(0.6f, hi - lo) * 0.62f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), 1.2f, 4f);
        }
        Vector3 Focus() { var (lo, hi) = Span(); var c = W.PlayerT.position; c.y = (lo + hi) * 0.5f; return c; }

        void Update()
        {
            if (!On) return;
            if (W.PlayerDead || W.Combat.Active) { W.UI.CloseNeishi(); return; }
            var kb = Keyboard.current; var m = Mouse.current;
            if (kb != null && kb.rKey.wasPressedThisFrame) W.SetMeditating(!P.Meditating);
            PlayerRig.ZeroInput(W.PlayerT);
            UpdateHover(m);
            UpdatePress(m, Time.deltaTime);
            var fx = W.QiFx; fx.Hover = Hover; fx.Guiding = Guiding;
        }

        // 悬停：鼠标 18 像素内最近的窍穴
        void UpdateHover(Mouse m)
        {
            Hover = -1;
            if (ForceHover >= 0) { Hover = ForceHover; return; }
            if (ForcePress) return;
            var cam = Camera.main; var b = W.QiFx.BodyOf(P);
            if (m == null || cam == null || b == null) return;
            var mp = m.position.ReadValue();
            if (mp.x < PanelRight) return;
            float best = 18 * 18;
            for (int i = 0; i < Meridians.N; i++)
            {
                var sp = cam.WorldToScreenPoint(b.P[i]);
                if (sp.z <= 0) continue;
                float d = ((Vector2)sp - mp).sqrMagnitude;
                if (d < best) { best = d; Hover = i; }
            }
        }

        // 点穴改目标；按住加压（0.6/秒上升，松开 0.8/秒回落），绿区里从灵力引导冲穴，过红线受损
        void UpdatePress(Mouse m, float dt)
        {
            Guiding = false;
            bool inView = m != null && m.position.ReadValue().x >= PanelRight;
            bool down = ForcePress || (inView && m.leftButton.isPressed);
            bool pressed = ForcePress ? !_wasForce : inView && m.leftButton.wasPressedThisFrame;
            _wasForce = ForcePress;
            if (pressed)
            {
                _pressArmed = true;
                if (Hover >= 0 && Hover != P.XueTarget)
                {
                    _pressArmed = false;
                    Msg = W.Sim.SetTarget(P, Hover) ? $"改冲「{Meridians.Names[Hover]}」" : WhyNot(Hover);
                }
            }
            if (!down) _pressArmed = false;
            bool push = down && _pressArmed;
            if (push && P.Realm != 0) { Msg = "窍穴已尽开"; push = false; }
            else if (push && !P.Meditating) { Msg = "打坐后才能引导冲穴（R 打坐）"; push = false; }
            Pressure = push && ForcePressure >= 0 ? ForcePressure : Mathf.Clamp01(Pressure + (push ? 0.6f : -0.8f) * dt);
            if (!push) return;
            int t = P.XueTarget;
            W.SyncManaToSim();
            float before = P.Mana;
            var r = W.Sim.Guide(P, dt, Pressure, W.MonthsPerSec);
            W.SyncManaFromSim(before);
            if (r.Hurt)
            {
                Pressure = 0; _pressArmed = false; _shake = 0.5f;
                Msg = $"用力过猛，「{Meridians.Names[t]}」经脉受损！积攒的灵气散了一半";
                W.QiFx.HurtAt(P, t);
                return;
            }
            if (r.Added > 0) Guiding = true;
            else if (Pressure >= WorldSim.GuideLow && P.Mana <= 0.01f) Msg = "灵力耗尽，推不动了";
            if (r.Opened) { W.SyncOpenPools(); Msg = $"开辟「{Meridians.Names[t]}」！"; }
        }

        string WhyNot(int i)
        {
            if (P.Realm != 0 || P.IsOpen(i)) return $"「{Meridians.Names[i]}」已开";
            if (W.Sim.Hurt(P, i)) return $"「{Meridians.Names[i]}」经脉受损，还要 {P.XueHurtUntil[i] - W.Sim.Tick} 个月";
            return $"「{Meridians.Names[i]}」不挨着已开的窍穴，冲不过去";
        }

        void LateUpdate()
        {
            if (!On) return;
            var cam = Camera.main; if (cam == null) return;
            var m = Mouse.current;
            if (m != null && m.position.ReadValue().x >= PanelRight)
            {
                if (m.rightButton.isPressed) { var d = m.delta.ReadValue(); Yaw += d.x * 0.3f; _pitch = Mathf.Clamp(_pitch - d.y * 0.2f, -30, 60); }
                float sc = m.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) _dist = Mathf.Clamp(_dist * (sc > 0 ? 0.9f : 1.1f), 1.2f, 4f);
            }
            var c = Focus();
            var f0 = W.PlayerT.forward; f0.y = 0; f0 = f0.sqrMagnitude > 1e-4f ? f0.normalized : Vector3.forward;
            var h = Quaternion.Euler(0, Yaw, 0) * f0;
            var pos = c + (h * Mathf.Cos(_pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(_pitch * Mathf.Deg2Rad)) * _dist;
            var rgt = Vector3.Cross(Vector3.up, (c - pos).normalized).normalized;
            var look = c - rgt * _dist * 0.12f;   // 左边是面板：把人往画面右边挪
            if (_shake > 0) { _shake -= Time.deltaTime; pos += Random.insideUnitSphere * 0.03f * _shake; }
            var t = cam.transform;
            t.position = Vector3.SmoothDamp(t.position, pos, ref _camVel, 0.25f);
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(look - pos), 1 - Mathf.Exp(-Time.deltaTime * 8));
        }
    }
}
```

- [ ] **Step 2: WorldRuntime 接线**

2a. 属性区 `public PlayerCraft Craft { get; private set; }` 下加：`public InnerView Neishi { get; private set; }`

2b. `Start` 里 `Craft = gameObject.AddComponent<PlayerCraft>();` 下加：`Neishi = gameObject.AddComponent<InnerView>();`

2c. `Start` 里 `Sim.OnDeath += OnDeath;` 下加：
```csharp
            Sim.OnAutoTarget += (a, t) => { if (a == Player) UI.Banner($"冲穴目标：「{Meridians.Names[t]}」（V 内视可改）", 2.5f); };
```

2d. `Update` 里打坐被移动键打断那行，加上「内视中不算」：
```csharp
                if (Player.Meditating && !Neishi.On && kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed || kb.spaceKey.isPressed || kb.eKey.isPressed))
```

- [ ] **Step 3: GameUI 接线**

3a. 第 2 行注释末尾加「　V 内视」；`enum Win { …, Death }` → `enum Win { None, Bag, Npc, Trade, Alchemy, Forge, Chronicle, Help, Death, Neishi }`

3b. `Open` 换成：
```csharp
        void Open(Win w)
        {
            var old = _win;
            bool craftOld = old == Win.Alchemy || old == Win.Forge, craftNew = w == Win.Alchemy || w == Win.Forge;
            if (craftOld && w != old) W.Craft.Exit();
            if (old == Win.Neishi && w != old) W.Neishi.Exit();
            if (craftNew && w != old && !W.Craft.Enter(w == Win.Alchemy ? PlayerCraft.Kind.Alchemy : PlayerCraft.Kind.Forge, out var why))
            {
                Banner(why, 2.5f);
                w = Win.None;
            }
            if (w == Win.Neishi && w != old && !W.Neishi.Enter(out var why2))
            {
                Banner(why2, 2.5f);
                w = Win.None;
            }
            _win = w; _scroll = Vector2.zero;
        }
```
并在 `CloseCraft` 下面加：
```csharp
        public void OpenNeishi() => Open(Win.Neishi);
        public void CloseNeishi() { if (_win == Win.Neishi) Open(Win.None); }
```

3c. `Update` 里 `if (kb.hKey.wasPressedThisFrame) Toggle(Win.Help);` 下加：`if (kb.vKey.wasPressedThisFrame) Toggle(Win.Neishi);`

3d. `OnGUI` 里：
```csharp
                NameTags();
                Hud();
```
→
```csharp
                if (_win != Win.Neishi) { NameTags(); Hud(); }
                else NeishiHover();
```
`switch (_win)` 里加：`case Win.Neishi: SidePanel("内视（V 退出）", NeishiHead, NeishiWin); break;`

3e. `Hud` 里练气那行换成：
```csharp
            if (a.Realm == 0) lines.Add(a.XueTarget >= 0 ? $"开窍 {a.Opened}/36　冲「{Meridians.Names[a.XueTarget]}」 {a.Qi:F0}/{S.OpenCost(a):F0}" : $"开窍 {a.Opened}/36　灵气 {a.Qi:F0}（打坐后自动选穴）");
```
操作提示行 `R 打坐　F 交互　…` → `R 打坐　V 内视　F 交互　Tab 储物袋　K 炼丹　L 炼器　M 大事记　H 帮助`

3f. `HelpWin` 里：
- `R 打坐（定住身形，…一动就出定）` 那行后面加一行：`V 内视：看自己的 36 窍穴、经脉、灵根；点窍穴改冲穴目标；打坐时按住左键引导冲穴（压力停在绿线和红线之间，越过红线经脉受损）`
- `· 36 个窍穴各有五行，同属性的窍穴连成灵根。练气期把 36 窍全部开辟即筑基；…` 换成：`· 36 个窍穴各有五行（出生就定了），由 40 条经脉相连。从气海起，只能开挨着已开窍穴的那个；同属性、经脉相连的已开窍穴连成一条灵根，串越长吸纳越快。挨着「生」它的窍穴好开，挨着「克」它的难开。36 窍全开即筑基；灵根种类越多开窍越费灵气，但能用的属性也越多。`

3g. 在 `DeathWin` 前面加内视面板：
```csharp
        // ---------- 内视面板 ----------
        void NeishiHead()
        {
            var a = P; var nv = W.Neishi;
            if (a.Realm == 0 && a.XueTarget >= 0)
            {
                int t = a.XueTarget;
                float cost = S.OpenCost(a);
                float rf = Meridians.RelFactor(a.XueElem, a.XueOpen, t, out int src);
                GUILayout.Label($"冲穴目标：「{Meridians.Names[t]}」·{WuXing.Names[a.XueElem[t]]}", _lbl);
                Bar(GUILayoutUtility.GetRect(380, 18), a.Qi, cost, Fx.ElemColor(a.XueElem[t]), $"灌入 {a.Qi:F1} / {cost:F1}");
                GUILayout.Label(src < 0 ? "相邻已开的窍穴与它无生克" : $"相邻「{Meridians.Names[src]}」{WuXing.Names[a.XueElem[src]]}{(rf < 1 ? "生" : "克")}{WuXing.Names[a.XueElem[t]]}，开销 ×{rf:F1}", _small);
                var pr = GUILayoutUtility.GetRect(380, 16);
                float red = WorldSim.Redline(a);
                var pc = nv.Guiding ? new Color(0.45f, 0.9f, 0.5f) : nv.Pressure > red ? new Color(1, 0.35f, 0.3f) : new Color(0.8f, 0.8f, 0.85f);
                Bar(pr, nv.Pressure, 1, pc, $"压力 {nv.Pressure * 100:F0}%");
                Mark(pr, WorldSim.GuideLow, new Color(0.45f, 0.9f, 0.5f));
                Mark(pr, red, new Color(1, 0.3f, 0.25f));
            }
            else if (a.Realm == 0) GUILayout.Label("眼下没有可冲的窍穴（受损的经脉养好之前冲不得）", _lbl);
            else GUILayout.Label("36 窍穴已尽开", _lbl);
            if (!string.IsNullOrEmpty(nv.Msg)) GUILayout.Label(nv.Msg, _red);
            GUILayout.Label(a.Meditating ? "按住左键引导冲穴：压力停在绿线和红线之间加速，越过红线经脉受损" : "R 打坐后才能引导冲穴", _small);
            GUILayout.Label("<size=12>点呼吸闪烁的窍穴改目标　右键拖动转身　滚轮推拉　V 退出</size>", _small);
        }
        void Mark(Rect r, float f, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(r.x + 2 + (r.width - 4) * f - 1, r.y - 2, 2, r.height + 4), Texture2D.whiteTexture);
            GUI.color = old;
        }
        void NeishiWin()
        {
            var a = P;
            GUILayout.Label($"{a.RealmName}　开窍 {a.Opened}/36　神识 {a.Shenshi:F0}　灵力 {W.Qi.PoolSum:F0}/{W.Qi.poolTotal:F0}", _lbl);
            GUILayout.Space(4);
            GUILayout.Label("<b>五行灵根</b>（天生几窍 · 已开 · 最长一串 · 当前效率 / 全通效率）", _small);
            var oc = Meridians.OpenCounts(a.XueElem, a.XueOpen);
            for (int e = 0; e < 5; e++)
            {
                if (a.Counts[e] <= 0) continue;
                GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(Fx.ElemColor(e))}>■</color> {WuXing.Names[e]}　天生 {a.Counts[e]}　已开 {oc[e]}　最长一串 {Meridians.Longest(a.XueElem, a.XueOpen, e)}　效率 {a.Eff[e]:F2} / {a.InnateEff(e):F2}", _small);
            }
            GUILayout.Space(4);
            if (a.Realm == 1) GUILayout.Label($"根基 {a.Foundation:F0}/{a.Ceiling:F0}　丹田 {a.Dantian:F0}/{WorldSim.DanBase * a.KFactor:F0}（结丹）", _small);
            else if (a.Realm == 2) GUILayout.Label($"根基 {a.Foundation:F0}　金丹 {a.Core:F0}/{WorldSim.YingBase * a.KFactor:F0}（结婴）", _small);
            else if (a.Realm == 3) GUILayout.Label($"元婴已成　根基 {a.Foundation:F0}", _small);
            GUILayout.Label("同属性的已开窍穴在经脉上相连，就是一条灵根：串越长吸纳越快。挨着「生」它的窍穴开销小，挨着「克」它的开销大。", _small);
        }
        // 悬停窍穴的小标签：穴名 · 属性 · 状态
        void NeishiHover()
        {
            int i = W.Neishi.Hover; var cam = Camera.main; var b = W.QiFx.BodyOf(P);
            if (i < 0 || cam == null || b == null) return;
            var sp = cam.WorldToScreenPoint(b.P[i]); if (sp.z <= 0) return;
            string st = P.IsOpen(i) ? "已开" : S.Hurt(P, i) ? "经脉受损" : i == P.XueTarget ? "冲穴中" : Meridians.Openable(P.XueOpen, i) ? "可冲（点击改目标）" : "未开";
            var r = new Rect(sp.x + 14, Screen.height - sp.y - 12, 280, 22);
            var sh = new GUIStyle(_small); sh.normal.textColor = new Color(0, 0, 0, 0.85f);
            string s = $"{Meridians.Names[i]} · {WuXing.Names[P.XueElem[i]]} · {st}";
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, sh);
            GUI.Label(r, s, _small);
        }
```

- [ ] **Step 4: 离线编译**

```bash
printf ' "Assets/Scripts/Game/InnerView.cs"' >> /tmp/xx_csc.rsp
```
Run: 运行时编译。Expected: `exit 0`。有错按报错修（常见：`GameUI` 缺 `using Xianxia.Rules;`——它已有；`InnerView` 里 `W.Combat` 的类型名与命名空间——同在 `Xianxia.Game`）。

- [ ] **Step 5: 检查点**：运行时编译 `exit 0`，`./Tests/Sim/run.sh` 全过。

---

### Task 10: 探针、截图验证、调光效

**Files:**
- Modify: `XianxiaUnity/Assets/Editor/DevProbe.cs`（文件末尾 `}` 前）
- Create: `/tmp/xx_nstest.sh`

- [ ] **Step 1: 加探针**

```csharp
        // ---------- 内视 + 开窍（/tmp/xx_nstest.sh 用） ----------
        static Xianxia.Game.WorldRuntime Wr => Xianxia.Game.WorldRuntime.I;
        static Xianxia.Game.InnerView Nv => Wr.Neishi;
        static Xianxia.Sim.Agent Me => Wr.Player;
        public static string XueCheck()
        {
            var w = Wr; if (w == null) return "没在运行";
            for (int i = 0; i < Xianxia.Rules.Meridians.N; i++)
                if (Xianxia.Game.QiFx.PointName(i) != Xianxia.Rules.Meridians.Names[i]) return $"穴名不一致：{i} {Xianxia.Game.QiFx.PointName(i)} ≠ {Xianxia.Rules.Meridians.Names[i]}";
            int bad = w.Sim.Agents.Count(a => Xianxia.Rules.Meridians.Count(a.XueOpen) != a.Opened);
            return $"穴名一致；开窍数与位图不符 {bad} 人；玩家 开窍 {Me.Opened} 目标 {Me.XueTarget} 分池上限 {string.Join(",", Enumerable.Range(0, 5).Select(e => w.Qi.PoolCap(e).ToString("F0")))}";
        }
        public static string NsMed() { Wr.SetMeditating(true); return "打坐"; }
        public static string NsMana() { for (int e = 0; e < 5; e++) Wr.Qi.Pool[e] = Wr.Qi.PoolCap(e); Wr.SyncManaToSim(); return NsState(); }
        public static string NsOn() { Wr.UI.OpenNeishi(); return NsState(); }
        public static string NsOff() { Wr.UI.CloseNeishi(); return "内视关"; }
        public static string NsBack() { Nv.Yaw = 180; return "转到背面"; }
        public static string NsFront() { Nv.Yaw = 0; return "转到正面"; }
        public static string NsHover()
        {
            Nv.ForceHover = Enumerable.Range(0, 36).Where(i => i != Me.XueTarget && Xianxia.Rules.Meridians.Openable(Me.XueOpen, i) && !Wr.Sim.Hurt(Me, i)).DefaultIfEmpty(-1).First();
            return $"悬停 {Nv.ForceHover}";
        }
        public static string NsClick() { Nv.ForcePress = true; return "按下"; }
        public static string NsRelease() { Nv.ForcePress = false; Nv.ForceHover = -1; Nv.ForcePressure = -1; return NsState(); }
        public static string NsPush() { Nv.ForceHover = -1; Nv.ForcePressure = 0.6f; Nv.ForcePress = true; return "加压到 0.6"; }
        public static string NsHurt() { Nv.ForceHover = -1; Nv.ForcePressure = 0.99f; Nv.ForcePress = true; return "加压到 0.99"; }
        public static string NsNearOpen() { Me.Qi = Wr.Sim.OpenCost(Me) * 0.995f; return NsState(); }
        public static string NsRealm1() => SetRealm(1);
        public static string NsRealm2() => SetRealm(2);
        public static string NsRealm3() => SetRealm(3);
        static string SetRealm(int r)
        {
            var a = Me; a.Realm = r; a.XueOpen = Xianxia.Rules.Meridians.All; a.Opened = 36; Wr.Sim.RecalcEff(a);
            a.Dantian = Xianxia.Sim.WorldSim.DanBase * a.KFactor * 0.6f; Wr.SyncOpenPools();
            return NsState();
        }
        public static string NsState()
        {
            var a = Me; var nv = Nv; int t = a.XueTarget;
            int hurt = Enumerable.Range(0, 36).Count(i => Wr.Sim.Hurt(a, i));
            return $"内视 {nv.On} 打坐 {a.Meditating} 境界 {a.RealmName} 开窍 {a.Opened} 目标 {(t >= 0 ? Xianxia.Rules.Meridians.Names[t] : "无")} 灵气 {a.Qi:F2}/{Wr.Sim.OpenCost(a):F2} 压力 {nv.Pressure:F2} 引导 {nv.Guiding} 灵力 {a.Mana:F2} 受损 {hurt} 提示 {nv.Msg}";
        }
        public static string NsCheck()
        {
            var w = Wr; var cam = Camera.main;
            var brain = cam.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "CinemachineBrain");
            var pin = w.PlayerT.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "PlayerInput");
            int ghost = w.PlayerT.GetComponentsInChildren<Renderer>().Count(r => r.sharedMaterials.Any(m => m != null && m.shader.name == "Xianxia/InkGhost"));
            int onLayer = w.PlayerT.GetComponentsInChildren<Renderer>().Count(r => r.gameObject.layer == Xianxia.Game.InnerView.Layer);
            return $"内视 {Nv.On} 相机层 {cam.cullingMask} 清屏 {cam.clearFlags} 雾 {RenderSettings.fog} 大脑 {brain?.enabled} 输入 {pin?.enabled} 墨影材质 {ghost} 留在内视层 {onLayer} 光标 {Cursor.lockState}";
        }
```

- [ ] **Step 2: 离线编译编辑器程序集**

Run: 先运行时编译，再 `@/tmp/xx_csc_ed.rsp` 编辑器编译。Expected: 两个都 `exit 0`。

- [ ] **Step 3: 写 /tmp/xx_nstest.sh**

```bash
#!/bin/bash
# 内视截图测试：xx_nstest.sh 前缀   （NOREFRESH=1 跳过重启）
cd ~/Documents/projects/xianxia-world/XianxiaUnity
B=Temp/xx_bridge
cmd() { echo "$1" > $B/cmd.tmp; mv $B/cmd.tmp $B/cmd.txt; for i in $(seq 1 180); do sleep 0.25; [ -f $B/cmd.txt ] || break; done; }
waitready() { for i in $(seq 1 150); do sleep 1; [ $(grep -c ready $B/out.txt) -gt $1 ] && break; done; sleep 3; }
if [ -z "$NOREFRESH" ]; then
  cmd stop; sleep 4
  n0=$(grep -c ready $B/out.txt); cmd refresh; waitready $n0
  cmd play; sleep 12; cmd "probe RunBg"; sleep 3
fi
n1=$(wc -l < $B/out.txt)
P=$1
cmd "probe XueCheck"
cmd "probe NsMed"; sleep 3; cmd "probe NsMana"
cmd "probe NsOn"; sleep 2; cmd "shot ${P}_front.png"; cmd "probe NsState"
cmd "probe NsBack"; sleep 2; cmd "shot ${P}_back.png"; cmd "probe NsFront"; sleep 1.5
cmd "probe NsHover"; sleep 0.6; cmd "shot ${P}_hover.png"
cmd "probe NsClick"; sleep 0.6; cmd "probe NsRelease"; sleep 0.4; cmd "shot ${P}_target.png"
cmd "probe NsPush"; sleep 0.8; cmd "shot ${P}_push.png"; cmd "probe NsState"; cmd "probe NsRelease"
cmd "probe NsHurt"; sleep 0.4; cmd "shot ${P}_hurt.png"; cmd "probe NsRelease"
cmd "probe NsNearOpen"; cmd "probe NsPush"; sleep 0.4; cmd "shot ${P}_open.png"; cmd "probe NsRelease"
cmd "probe NsRealm1"; sleep 1.5; cmd "shot ${P}_zhuji.png"
cmd "probe NsRealm2"; sleep 1; cmd "shot ${P}_jindan.png"
cmd "probe NsRealm3"; sleep 1; cmd "shot ${P}_yuanying.png"
cmd "probe NsOff"; sleep 2; cmd "shot ${P}_after.png"; cmd "probe NsCheck"
tail -n +$((n1+1)) $B/out.txt | cut -c1-400
```
`chmod +x /tmp/xx_nstest.sh`

- [ ] **Step 4: 跑截图测试**

Run: `/tmp/xx_nstest.sh ns1`（约 2 分钟）
Expected（文字部分）：
- `XueCheck`：`穴名一致；开窍数与位图不符 0 人`
- `NsOn` 后：`内视 True 打坐 True`
- `NsClick/NsRelease` 后：目标变成了另一个穴，提示 `改冲「…」`
- `NsPush` 期间：`引导 True`，灵力下降、灵气上升
- `NsHurt` 后：`受损 1`，提示含「经脉受损」，目标已换
- `NsNearOpen + NsPush` 后：开窍数 +1，提示 `开辟「…」！`
- `NsCheck`：`内视 False`，相机层恢复为进来前的值（不是 1073741824），`清屏 Skybox`，`大脑 True 输入 True 墨影材质 0 留在内视层 0 光标 Locked`

同时查 `Logs/Editor.log` 末尾没有 `Shader error` / `NullReferenceException`：
```bash
grep -n "Shader error\|NullReferenceException\|Exception" Logs/Editor.log | tail -5
```

- [ ] **Step 5: 看截图**（`Logs/ns1_*.png`，逐张 Read）并对照：
- front / back：深墨底色，身体是淡墨虚影，窍穴按五行着色，已开的亮、可冲的呼吸、目标有光环；经脉点线可见，灵根串明显更亮；左侧面板完整（目标、两条进度条、五行灵根表）
- hover：被悬停的穴变大，旁边有「穴名 · 属性 · 可冲（点击改目标）」
- push：目标处涌入的流光明显更密更亮，压力条为绿色
- hurt：目标处暗红迸散，面板红字提示
- open：新开的窍穴迸出一圈光点
- zhuji / jindan / yuanying：丹田下方光台、金球、发光小人依次出现
- after：世界、天空、角色原材质、正常镜头都回来了

- [ ] **Step 6: 按截图调参**（只调这些数字，每次改完 `NOREFRESH=` 留空重跑 Step 4）
- 身体太浓 / 太淡：`InkGhost` 的 `_Rim`（0.35–0.75）、`_Core`（0–0.08）
- 背景被洗成纸色或发灰：确认 `inkOff = true` 生效；仍不对就把 `backgroundColor` 调暗
- 窍穴太小 / 太大：`DrawInner` 里 0.11 / 0.075 / 0.06 三个尺寸同比例缩放
- 人太靠左 / 被面板挡：`InnerView.LateUpdate` 里 `_dist * 0.12f` 的 0.12（0.08–0.2）
- 身体出画：`FitDist` 的 0.62（0.55–0.8）

- [ ] **Step 7: 炼丹炼器回归**（PlayerRig 重构后）

Run: `NOREFRESH=1 /tmp/xx_crafttest.sh rg all`
Expected：与之前一致——炼丹能收丹、炸炉正常；炼器四种结局「炼成青锋 / 寒金环 / 熔点焚毁 / 纹路太繁复」；末尾 `CraftCheck` 显示输入、镜头大脑都已恢复。

- [ ] **Step 8: 检查点**：文字断言全对、截图逐项核对过、炼丹炼器回归通过、Editor.log 无新异常。

---

### Task 11: 收尾

- [ ] **Step 1: 全部测试再跑一遍**

Run: `./Tests/Sim/run.sh && ./Tests/Sim/run.sh pace`
Expected: `全部通过（17）`；节奏落在 Task 4 记下的区间。

- [ ] **Step 2: 更新记忆** `unity-dev-bridge.md`：加一条「模拟层可无头测试：`XianxiaUnity/Tests/Sim/run.sh`（`pace` 参数跑节奏对比）；内视探针 XueCheck/Ns*，脚本 /tmp/xx_nstest.sh」。

- [ ] **Step 3: 向用户汇报**：附 3–4 张关键截图路径（正面、引导中、受损、筑基丹田），说明哪些需要他亲手试（真实鼠标的悬停点选、右键转身、滚轮、按住左键的手感），以及 Task 4 的节奏结果。
