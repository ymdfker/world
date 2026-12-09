# 阶段 3a：动作与时辰体力 · 实现计划

> **给实现者：** 必须按 superpowers:subagent-driven-development（推荐）或 superpowers:executing-plans 逐任务执行。步骤用 `- [ ]` 勾选。

**目标：** 身体对世界施力的动作层（`Core/Act`）：每身体行动队列 + 世界事件表、细算/粗算同一规则两种算法、能量/疲劳/困倦三样体力、按「工具材料 × 用力方式 × 对象材料」的熟练；结果全由物质规律算。

**设计：** `docs/2026-12-09-stage3a-action-design.md`（已批）。

**架构：** 动作 = 动词 + 对象 + 工具 + 用力（`Push`：方式、牛顿、速度、秒）。每个身体一条 `Queue<Act>`；`Clock` 用一张按时刻排序的事件表推进（秒，自本月初起）。每个动作的物理在 `Work.*` 里写成「给定时长 dt 的解析解」：细算把动作切成事件逐个推进（快过程——摩擦升温、火——按小步长），粗算把一串相同动作合成一笔、直接代解析解。所以两者同一套公式，守恒按构造对得上。体力是三个一阶指数过程，有解析解。

**技术栈：** C# 9（`Tests/run.sh` 用 csc -langversion:9.0，.NET 8，`PriorityQueue` 可用），Core 不依赖引擎。

## 实现者守则
- 每个任务：先写测试 → `bash Tests/run.sh only=<片段>` 看它失败 → 实现 → 同一命令看它过 → `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj` 编过 → 提交。**不要**每个任务跑全量测试；全量 `bash Tests/run.sh` 只在任务 9 跑一次。
- 提交：`git -c user.name=x -c user.email=x@local commit -m "..."`。
- 现有测试必须继续过。本机有 4 个计时测试受负载影响（偶发超时）：全量时若只有它们失败，单独重跑确认即可，不要改它们的阈值。
- 原则：只写基本物理，不写特例、不打补丁，不出现标签（贼/抢/技能名等）；注释中文、简短，照现有文件头注释风格。单位：秒、米、牛、焦、kg、°C。
- 新代码放 `Core/Act/`，命名空间 `Xianxia.Act`。测试放 `Tests/ActTests.cs`（`public static class ActTests { public static void Register() { ... } }`，用 `T.Case/T.True/T.Near`）。测试名统一以「动作·」开头，便于 `only=动作`。

## 计划中定下的含糊处（自审结论）
1. **时间单位**：世界 `Tick` 仍是月；动作层用 `double` 秒，`Clock.Now` 自本月月初起，`Clock.Month = Air.SecPerMonth`（2.628e6 s）。一时辰 = 7200 s。
2. **能量同账**：`Reserve` 单位是 kg 可消化物。动作做功 W（J）按肌肉效率 η = 0.25 折成代谢能 W/η，按 16 MJ/kg（`Comps.HeatMJ[Sugar]`）折成 kg，记入新字段 `Body.Worked`；`BodyRules.Metabolize` 把 `Worked` 并入当月需要（`need = Need(b) + Worked`）。现有 `NeedAdult` 视为含日常轻活的基础量，`Worked` 只记动作层额外做功。代谢能里非机械部分（1−η）是体热，记入 `Clock.BodyHeat` 账。
3. **疲劳**：F ∈ [0,1]，dF/dt = P/(Pcap·Tf)（做功时）− F/Tr（任何时候）。Pcap = 100 W·(Mass/60)，Tf = 7200 s，Tr = 1800 s。力气打折 ×(1−F)；F ≥ 0.98 动作中止、排在后面的等歇够再做（队列自己插一个「歇」直到 F ≤ 0.5）。
4. **困倦**：S ∈ [0,1]，醒着 dS/dt = 1/(16 h)，睡着 dS/dt = −1/(8 h)，只有睡消。影响：`Organs.Gain` 乘 (1 − 0.5S)（感知迟钝）；准头 `Aim = (0.5+0.5·熟练)·(1 − 0.6S)`。S = 0 时与现有行为完全一致。
5. **力气与伤**：最大肌力 `Fmax = 600 N·(Mass/60)^(2/3)·Weak(b)·(1−F)·Hurt`，Hurt = 1/(1 + ΣXueHurt/HurtK)（沿用现有伤势，不另造伤字段）。握力 = 0.9·Fmax·(0.7+0.3·熟练)（系数见任务 4 的推算）。
6. **锋利**：`Thing` 加 `Edge`（接触面积 m²，0 = 按体积估 `Volume^(2/3)`）。击：峰值力 = 用力 × ImpactK(3)；压强 p = 峰值力 / 接触面；p ≤ 强度·1e6（`Comps.Strong` 视作 MPa）则不削；否则每下削下 `CutK·E·(1−σ/p)·Aim` kg（E = 每下做功 = F·0.3 m），硬度规则沿用 `Matter.Cut` 的「工具更软则磨工具」。缺口累计 `Thing.Notch` ≥ NotchFrac(0.3)·原干料 → 断成两段（`Matter.Split`）。压：静力 p 同判，超强度才压入/压断（压断沿用 `Matter.Breaks`）。
7. **磨着火**：功率 P = μ·F·v（μ=0.5）。接触区 = 接触面 × 深 5 cm 的料，两面各一份，热平分。升温解析：T(t) = Ta + (P/2k)(1−e^{−t/τ})，k = KLoss·A（KLoss = 800 W/m²K），τ = C/k。含水 > `Comps.WetMax`：接触区温度封顶 100 °C，多出的热蒸掉水（2.26 MJ/kg，蒸掉的水进 `W.Sea`，与下雨同账）。接触区到某面 `IgniteAt` → 那面 `Burning = true`、`Temp` 抬到燃点，之后交给现有 `HotStep`。「石头磨热量够也着」解释为：石对干木，木那一面着；石对石只发热不着（无燃料）。
8. **挖**：每秒出土体积 = DigK·P·Aim / (H·Soft(m))，H = 该格表层料按 `Matter.FromMat(mat,1)` 算的硬度，Soft(m) = max(0.2, 1 + 8m − 16m²)（m 为含水，0.25 最好挖，干硬、泥泞都慢——连续函数，不分档）。产出走现有 `Matter.Dig(fx,fy,depth)`（细格 1 m²，depth = 体积）。若 `Shape` 无现成查询，加 `Shape.Top(fx,fy) → (Mat, float moisture)` 一个查询函数（只读现有数据）。
9. **熟练**：`Body.Skill: Dictionary<int,(float n, double at)>`，键 = (工具主成分+1)·64 + 方式·8 + 对象主成分（空手主成分记 −1 → 0）。熟练 p = 1 − e^{−n/N0}（N0 = 200 次，越练涨越慢）；不练 n 按 e^{−Δt/Tforget}（Tforget = 1 年）衰减，读写时惰性折算。效果：准头见 4；能耗 ×(1 − 0.4p)。主成分是物理成分（`Comp`），不是技能名。
10. **做法的物理量**：`Recipe.Act` 仍是字符串（`Mind.Take` 以 `$"{Prop}={To}"` 生成），但内容改为物理量：动作信号 `Change{Of=Body, Prop="Push", To=push.Sig}`，`Push.Sig` = 方式 + 力、速度按 2 的幂取整（如 `"Rub F32 v1"`），故相近用力归为同一做法。祖先做法改为 `"Push=Rub F32 v1"`、`"Push=Press F128 v0"`（挖埋）、`"Push=Press F16 v0"`（裹）。
11. **动物**：`Body.Species ≥ 0` 一样排队、一样体力；Pcap、Fmax 按体重同式。`Beast.Forage` 不动（3c 拆），只在队列里加 `Verb.Eat` 对动物调用 `Forage` 的一层皮，耗时按胃量估。
12. **立誓**调用现有 `BodyRules.Swear`；**写刻**= 用工具对物/细格压或击并留 `Mark`（现有 `Matter.Marks`）；**读** = 只耗时，内容由 2a 感知看到。**点火** = 磨（同 7）或把烧着的东西压到燃料上（热交换走现有 `HotStep`）。
13. **性能上限**（任务 8 定）：粗算 1000 身体 × 一月满队列 ≤ 3 s；细算 1 身体 × 1 天（含 2 h 钻木）≤ 0.5 s。测试断言放宽 3 倍以抗本机负载，并打印实测数。
    实测（任务 8，负载均值约 6–10）：粗算 1000 人一月 0.7 s；细算一人一天（2 h 湿木钻木 + 2000 段走 + 睡）35 ms。细粗一个月：储备、疲劳、困倦、木屑、出土、着火、做功与体热账逐位相同；质量差 3e-3 kg（float 舍入）。

## 文件结构
| 文件 | 职责 |
|---|---|
| `Core/Act/Act.cs` | `Verb`、`Mode`、`Push`、`Act` 数据 |
| `Core/Act/Clock.cs` | 事件表、细算 `RunFine`、粗算 `RunCoarse`、多身体同钟 `Sync` |
| `Core/Act/Stamina.cs` | 能量记账、疲劳、困倦、睡、力气、握力 |
| `Core/Act/Work.Force.cs` | 击、压、拉（夺物） |
| `Core/Act/Work.Rub.cs` | 磨：摩擦生热、着火、湿吃热 |
| `Core/Act/Work.Dig.cs` | 挖 |
| `Core/Act/Skill.cs` | 熟练 |
| `Core/Act/Verbs.cs` | 动词 → 动作（走、拿、放、给、说、吃喝喂、立誓、写刻读、点火、睡、加工） |
| 改 `Core/Body/Body.cs` | 加 `Fatigue, Sleepy, Worked, Skill, Queue` |
| 改 `Core/Body/BodyRules.Life.cs` | `Metabolize` 并入 `Worked` |
| 改 `Core/Sense/Organs.cs` | `Gain` 乘困倦 |
| 改 `Core/Rules/Matter.cs` / `Matter.Force.cs` | `Thing.Edge, Notch`；`Matter.Split` |
| 改 `Core/Mind/Recipe.cs`、`Tests/MindTests.cs` | 祖先做法用物理量 |
| 新 `Tests/ActTests.cs` | 全部 3a 测试 |

---

## 任务 1：动作数据、事件表、细/粗步进骨架

**文件：** 新 `Core/Act/Act.cs`、`Core/Act/Clock.cs`；改 `Core/Body/Body.cs`；新 `Tests/ActTests.cs`

- [ ] **1. 写测试**（`Tests/ActTests.cs`）

```csharp
// 动作（阶段 3a）：行动队列、事件表、细算粗算、体力、用力结果、熟练
using System;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Act;

public static class ActTests
{
    static Body Man(Bodies bs, float x = 30.5f, float y = 30.5f) { var b = bs.Add(new Body { X = x, Y = y, Age = 25, Life = 70 }); b.Reserve = 18; return b; }

    public static void Register()
    {
        T.Case("动作·时间：队列按耗时依次做，事件表按时刻推进；细算粗算走到同一时刻", () =>
        {
            var bs = new Bodies(); var a = Man(bs); var b = Man(bs);
            Act.Wait(a, 100); Act.Wait(a, 50); Act.Wait(b, 120);
            var c = new Clock(null, bs);
            c.RunFine(110);
            T.Near(100, a.Queue.Done, 1e-6, "a 做完第一件的时刻");
            T.Eq(1, a.Queue.Count, "a 还剩一件"); T.Eq(1, b.Queue.Count, "b 还在做");
            c.RunFine(200);
            T.Eq(0, a.Queue.Count + b.Queue.Count, "都做完"); T.Near(200, c.Now, 1e-6, "钟");
            var bs2 = new Bodies(); var a2 = Man(bs2); for (int i = 0; i < 10; i++) Act.Wait(a2, 30);
            var c2 = new Clock(null, bs2); c2.RunCoarse(1000);
            T.Eq(0, a2.Queue.Count, "粗算一笔做完 10 件"); T.Near(300, a2.Queue.Done, 1e-6, "粗算完成时刻");
        });
    }
}
```

- [ ] **2. 跑** `bash Tests/run.sh only=动作·时间` → 编译失败（类型不存在）。

- [ ] **3. 实现**

`Core/Act/Act.cs`：
```csharp
// 动作（阶段 3a）：身体对世界施力。动作 = 动词 + 对象 + 工具 + 用力；结果全由物质规律算（Work.*）。
//   无意志：做什么由调用方排进队列（决策在 3b）。时间单位：秒。
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Act
{
    public enum Verb : byte { Wait, Walk, Take, Put, Give, Force, Dig, Pile, Place, Eat, Drink, Feed, Speak, Swear, Write, Read, Sleep }
    public enum Mode : byte { None, Strike, Press, Rub, Pull }

    // 用力：方式、大小（N）、速度（m/s，磨、拉的相对速度）、时长（s）
    public struct Push
    {
        public Mode Mode; public float N, V, Sec;
        public static Push Rub(float n, float v, float sec = 1) => new Push { Mode = Mode.Rub, N = n, V = v, Sec = sec };
        public static Push Strike(float n) => new Push { Mode = Mode.Strike, N = n, Sec = 1 };
        public static Push Press(float n, float sec = 1) => new Push { Mode = Mode.Press, N = n, Sec = sec };
        public static Push Pull(float n, float sec = 1) => new Push { Mode = Mode.Pull, N = n, Sec = sec };
        static int P2(float x) => x <= 0 ? 0 : 1 << System.Math.Max(0, (int)System.MathF.Round(System.MathF.Log2(x)));
        // 物理量的粗写：力、速度按 2 的幂取整，相近的用力归为同一做法
        public string Sig => $"{Mode} F{P2(N)} v{P2(V)}";
        public bool Same(Push o) => Mode == o.Mode && N == o.N && V == o.V && Sec == o.Sec;
    }

    public sealed class Act
    {
        public Verb Verb; public Push Push;
        public Thing Target, Tool; public Xianxia.Body.Body Other; public int Fx, Fy; public float X, Y;
        public object Said; public float Db = 60;
        public double Sec;                 // 这一件要多久（排队时由 Work 按物理估；中止时截短）
        public bool Same(Act o) => Verb == o.Verb && Target == o.Target && Tool == o.Tool && Other == o.Other && Fx == o.Fx && Fy == o.Fy && Push.Same(o.Push) && Sec == o.Sec;

        public static Act Wait(Xianxia.Body.Body b, double sec) => b.Queue.Add(new Act { Verb = Verb.Wait, Sec = sec });
    }

    // 一个身体的行动队列：做完一件才轮下一件
    public sealed class Queue
    {
        readonly LinkedList<Act> _q = new LinkedList<Act>();
        public double Done;                 // 当前这件开始的时刻 = 上一件做完的时刻
        public int Count => _q.Count;
        public Act Head => _q.First?.Value;
        public Act Add(Act a) { _q.AddLast(a); return a; }
        public void Front(Act a) => _q.AddFirst(a);
        public Act Pop() { var a = _q.First.Value; _q.RemoveFirst(); return a; }
        // 队首起连续相同的件数（粗算合并用）
        public int Run() { int n = 0; Act h = Head; foreach (var a in _q) { if (!a.Same(h)) break; n++; } return n; }
        public void Drop(int n) { for (int i = 0; i < n; i++) _q.RemoveFirst(); }
    }
}
```

`Core/Act/Clock.cs`：
```csharp
// 动作之时间：世界一张事件表（按时刻排），每个身体做完一件进表一次。
//   细算：逐个事件推进，快过程（磨的升温、火）在有人处按小步长算。粗算：一串相同动作合成一笔，代同一解析解。
//   流速不进规则：玩家附近细算、快进或没人看粗算，由调用方选。
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Rules;

namespace Xianxia.Act
{
    public sealed partial class Clock
    {
        public const double Month = Xianxia.Sense.Air.SecPerMonth, Shichen = 7200;
        public const double FineDt = 1;     // 快过程小步长（秒）
        public readonly WorldField W; public readonly Bodies B;
        public double Now;                  // 自本月月初的秒
        public double BodyHeat, WorkDone;   // 账：体热（J）、机械功（J）
        public Clock(WorldField w, Bodies b) { W = w; B = b; }

        public void RunFine(double until) => Run(until, false);
        public void RunCoarse(double until) => Run(until, true);

        void Run(double until, bool coarse)
        {
            var pq = new PriorityQueue<Body, double>();
            foreach (var b in B.All) if (b.Alive && b.Queue.Count > 0) pq.Enqueue(b, Math.Max(Now, b.Queue.Done) + b.Queue.Head.Sec);
            while (pq.TryPeek(out var b, out double t) && t <= until)
            {
                pq.Dequeue();
                double t0 = Math.Max(Now, b.Queue.Done);
                int n = coarse ? b.Queue.Run() : 1;
                var a = b.Queue.Head;
                // 粗算：n 件一笔；细算：一件（快过程在 Work 里按 FineDt 小步）
                double used = Do(b, a, n, t0, coarse);
                b.Queue.Drop(n); b.Queue.Done = t0 + used;
                Stamina.Idle(b, 0);   // 占位：任务 2 换成空闲期间的体力推进
                if (b.Alive && b.Queue.Count > 0) pq.Enqueue(b, b.Queue.Done + b.Queue.Head.Sec);
            }
            Now = until;
        }

        // 做 n 件相同的 a（从 t0 起），返回实际用了多少秒（中止时短于 n·Sec）
        double Do(Body b, Act a, int n, double t0, bool coarse) => Verbs.Do(this, b, a, n, t0, coarse);
    }
}
```
`Verbs.Do` 本任务只写 `Verb.Wait`（返回 `n * a.Sec`），其余动词由后续任务补；`Stamina.Idle` 写空函数占位。`Body.cs` 加：
```csharp
        // ---------- 动作与体力（3a） ----------
        public Xianxia.Act.Queue Queue = new Xianxia.Act.Queue();   // 行动队列（做什么由调用方排）
        public float Fatigue, Sleepy;                 // 疲劳、困倦（0..1）
        public float Worked;                          // 本月动作额外做功折成的可消化物 kg（Metabolize 并入当月需要）
        public Dictionary<int, (float n, double at)> Skill = new Dictionary<int, (float, double)>();   // 熟练：键见 Act.Skill.Key
```
`Run` 里事件入表时刻用 `Done + Sec` —— 注意 `Done` 是当前件**开始**的时刻，入表时刻是它**结束**的时刻（测试 `a.Queue.Done == 100` 指第一件做完）。

- [ ] **4. 跑** `bash Tests/run.sh only=动作·时间` → 过；`dotnet build XianxiaGodot.csproj` 过。
- [ ] **5. 提交** `3a-1: 行动队列与事件表`

---

## 任务 2：体力——能量、疲劳、困倦、睡

**文件：** 新 `Core/Act/Stamina.cs`；改 `Core/Body/BodyRules.Life.cs`（`Metabolize`）、`Core/Sense/Organs.cs`（`Gain`）、`Core/Act/Clock.cs`、`Core/Act/Verbs.cs`（`Sleep`）

- [ ] **1. 写测试**（追加到 `Register`）

```csharp
        T.Case("动作·体力：连干累到动不了、歇着恢复；不睡越来越困、准头降，睡后恢复；重活储备掉得快", () =>
        {
            var bs = new Bodies(); var a = Man(bs); var c = new Clock(null, bs);
            float f0 = Stamina.Fmax(a);
            for (int i = 0; i < 4 * 3600; i++) a.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(Stamina.Fmax(a) * 0.9f), Sec = 1 });   // 满力推一块不动的东西
            c.RunFine(4 * 3600);
            T.True(a.Fatigue >= 0.98f || a.Queue.Count > 0, $"累到动不了：疲劳 {a.Fatigue}");
            T.True(Stamina.Fmax(a) < 0.1f * f0, "力气打折");
            a.Queue = new Queue(); Act.Wait(a, 3 * 3600); c.RunFine(c.Now + 3 * 3600);
            T.True(a.Fatigue < 0.05f, $"歇三个时辰恢复：{a.Fatigue}");
            // 困倦：醒 20 小时
            float aim0 = Stamina.Aim(a, 0); Act.Wait(a, 20 * 3600); c.RunFine(c.Now + 20 * 3600);
            T.True(a.Sleepy >= 0.99f && Stamina.Aim(a, 0) < 0.6f * aim0, $"困：{a.Sleepy}");
            T.True(Xianxia.Sense.Organs.Gain(a) < 0.6f, "感知迟钝");
            a.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 }); c.RunFine(c.Now + 4 * 3600);
            T.True(a.Asleep, "睡着接 2a 的醒睡标记");
            c.RunFine(c.Now + 4 * 3600);
            T.True(!a.Asleep && a.Sleepy < 0.01f, $"睡后恢复：{a.Sleepy}");
            // 储备：同一个月，一人重活一人歇
            var h = Man(bs); var r = Man(bs); var c2 = new Clock(null, bs);
            for (int d = 0; d < 30; d++) { h.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(300), Sec = 1, }); }
            Stamina.Spend(h, 30 * 8 * 3600 * 150);    // 30 天 × 8 小时 × 150 W 机械功
            h.Eaten = r.Eaten = BodyRules.Need(h);
            BodyRules.Metabolize(h, null); BodyRules.Metabolize(r, null);
            T.True(h.Reserve < r.Reserve - 5, $"重活储备掉得快：{h.Reserve} vs {r.Reserve}");
        });
```

- [ ] **2. 跑** `only=动作·体力` → 失败。
- [ ] **3. 实现** `Core/Act/Stamina.cs`：

```csharp
// 体力：能量（做功从储备扣，与代谢同账）、疲劳（用力涨、歇着回落）、困倦（醒着涨、只有睡消）。
//   三样都是一阶过程，给定时长有解析解：细算、粗算用同一公式。修士以灵气顶疲劳留给修仙层。
using System;
using Xianxia.Body;

namespace Xianxia.Act
{
    public static class Stamina
    {
        public const float Eta = 0.25f;               // 肌肉效率：机械功 / 代谢能
        public const float JPerKg = 16e6f;            // 可消化物每 kg 的能（同 Comps.HeatMJ[Sugar]）
        public const float PcapPerKg = 100f / 60;     // 能持续的机械功率 W / kg 体重
        public const float Tf = 7200, Tr = 1800;      // 满功率累垮的时长；歇着回落的时间常数（秒）
        public const float Wake = 16 * 3600, Rest = 8 * 3600;   // 醒多久困满；睡多久困消
        public const float F0 = 600;                  // 60 kg 成人最大肌力 N
        public const float Stuck = 0.98f;             // 疲劳到此动不了

        public static float Pcap(Body b) => PcapPerKg * b.Mass;
        public static float Hurt(Body b) { float s = 0; foreach (var h in b.XueHurt) s += h; return 1 / (1 + s / BodyRules.HurtK); }
        public static float Fmax(Body b) => F0 * MathF.Pow(b.Mass / 60, 2f / 3) * BodyRules.Weak(b) * (1 - b.Fatigue) * Hurt(b);
        public static float Grip(Body b, float skill) => GripK * Fmax(b) * (0.7f + 0.3f * skill);
        public const float GripK = 0.9f;               // 握力 / 肌力（任务 4 推算）
        // 准头：力用到点上的比例
        public static float Aim(Body b, float skill) => (0.5f + 0.5f * skill) * (1 - 0.6f * b.Sleepy);

        // 机械功 J 记账：代谢能 J/η，从储备那本账走（Worked，月末 Metabolize 并入需要）
        public static void Spend(Body b, double joules, Clock c = null)
        {
            b.Worked += (float)(joules / Eta / JPerKg);
            if (c != null) { c.WorkDone += joules; c.BodyHeat += joules * (1 / Eta - 1); }
        }

        // 用功率 P（W）干 dt 秒：疲劳解析解 F' = P/(Pcap·Tf) − F/Tr ⇒ F(t) = F∞ + (F0 − F∞)e^{−t/Tr}
        public static void Work(Body b, float P, double dt)
        {
            double fInf = P / (Pcap(b) * Tf) * Tr;
            b.Fatigue = (float)Math.Min(1, fInf + (b.Fatigue - fInf) * Math.Exp(-dt / Tr));
            Awake(b, dt);
        }
        public static void Idle(Body b, double dt) => Work(b, 0, dt);
        static void Awake(Body b, double dt)
        {
            if (b.Asleep) b.Sleepy = (float)Math.Max(0, b.Sleepy - dt / Rest);
            else b.Sleepy = (float)Math.Min(1, b.Sleepy + dt / Wake);
        }
        // 疲劳到 F 之前还能以功率 P 干多久（秒；∞ 表示干不垮）
        public static double Until(Body b, float P, float F)
        {
            double fInf = P / (Pcap(b) * Tf) * Tr; if (fInf <= F) return double.PositiveInfinity;
            return -Tr * Math.Log((fInf - F) / (fInf - b.Fatigue));
        }
    }
}
```
- `Fatigue` 在 `Work(P=0)` 时也是解析回落。
- `Verb.Sleep`：`Verbs.Do` 里置 `b.Asleep = true`，按 dt 调 `Idle`；若中途 `Asleep` 被 2a 惊醒置 false（细算时每 `FineDt·60` 秒查一次），提前结束并返回实际时长；做完置 `Asleep = false`。
- `Verb.Force` 的推不动（对象为 null / 地）：功率按 P = F·0.1 m/s（肌肉等长收缩的代谢折算），`Stamina.Work(b,P,dt)` + `Spend`；若 `Until(b,P,Stuck) < dt` 则只做到那一刻，并在队首插 `Wait` 直到 F 回落到 0.5（`Tr·ln(Stuck/0.5)` 秒）。
- `Clock.Run` 把占位换成：每件开始前 `Stamina.Idle(b, t0 − 上一件结束)` 补空档；`Run` 结束时对每个身体补到 `until`。
- `BodyRules.Metabolize`：开头 `float need = Need(b) + b.Worked, ...; b.Worked = 0;` 并把 `if (need <= 0)` 判断保持用新 need。
- `Organs.Gain`：末尾乘 `(1 - 0.5f * b.Sleepy)`。

- [ ] **4. 跑** `only=动作·体力` 过；再跑 `only=感知` 和 `only=身体` 确认没碰坏（它们 Sleepy=0、Worked=0）；build。
- [ ] **5. 提交** `3a-2: 能量疲劳困倦与睡`

---

## 任务 3：击与压——压强对强度，锋利 = 接触面小

**文件：** 新 `Core/Act/Work.Force.cs`；改 `Core/Rules/Matter.cs`（`Thing.Edge, Notch`，`CopyState` 不带 Notch）、`Core/Rules/Matter.Force.cs`（`Split`）

- [ ] **1. 测试**

```csharp
        T.Case("动作·砸砍：钝石砸木慢、锋利石片快；力不够砍不断；工具软则磨工具", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 40.5f, 40.5f);
            Thing Log() => w.Matter.Make(1215, 1215, (Comp.Fiber, 3), (Comp.Water, 0.3f));   // 一截 3 kg 的干木（Block 由实现者设 1）
            Thing Stone(float edge) { var s = w.Matter.Make(1215, 1215, (Comp.Mineral, 1)); s.Block = 1; s.Edge = edge; s.At = Where.Body; s.Holder = a.Id; return s; }
            int Blows(Thing tool, float n) { var log = Log(); log.Block = 1; int k = 0; int pieces = w.Matter.All.Count;
                while (k < 3000 && w.Matter.All.Count(t => t.C[1] > 0.5f && t.Block > 0.5f) < 2 + (pieces - pieces)) { Work.Strike(a, tool, log, Push.Strike(n), w, null); a.Fatigue = 0; k++; }
                return k; }
            int blunt = Blows(Stone(2e-5f), 500), sharp = Blows(Stone(2e-6f), 500);
            T.True(sharp < blunt && blunt < 3000, $"钝 {blunt} 下、锋 {sharp} 下");
            T.Eq(3000, Blows(Stone(2e-5f), 100), "力不够砍不断");
            var reed = w.Matter.Make(1215, 1215, (Comp.Sugar, 0.2f)); reed.Block = 1; reed.Edge = 2e-6f; reed.At = Where.Body; reed.Holder = a.Id;
            float d0 = reed.Dry; var rock = w.Matter.Make(1215, 1215, (Comp.Mineral, 5)); rock.Block = 1;
            Work.Strike(a, reed, rock, Push.Strike(500), w, null);
            T.True(reed.Dry < d0 && rock.Dry == 5, "工具软则磨工具");
        });
```
（实现者可把 `Blows` 改写得更清楚：每次新建木头，数到 `Notch ≥ NotchFrac·原干料` 断成两段为止。）

- [ ] **2. 跑** `only=动作·砸砍` 失败。
- [ ] **3. 实现**

`Matter.cs` 的 `Thing`：
```csharp
        public float Edge;                         // 着力处接触面积 m²；0 = 按体积估（钝）。锋利 = 接触面小
        public float Notch, Dry0;                  // 缺口累计削去 kg；开缺口时的干料（断的判据）
        public float Contact => Edge > 0 ? Edge : 0.1f * MathF.Pow(Math.Max(1e-6f, Volume), 2f / 3);
```
`Matter.Force.cs`：
```csharp
        public const float NotchFrac = 0.3f;         // 缺口削去这么多干料就断
        // 断成两段：按质量对半分（成分、灵气、状态都分），守恒
        public Thing Split(Thing t) { var h = t.CopyState(); for (int k = 0; k < Comps.N; k++) { h.C[k] = t.C[k] / 2; t.C[k] -= h.C[k]; } for (int e = 0; e < 5; e++) { h.Qi[e] = t.Qi[e] / 2; t.Qi[e] -= h.Qi[e]; } t.Notch = 0; return Add(h); }
```
`Core/Act/Work.Force.cs`：
```csharp
// 用力之击、压、拉：压强 = 力 ÷ 接触面，超过对象强度才削得进；削多少按每下的功；缺口够深就断。
//   工具比对象软则磨的是工具（沿用 Matter.Cut 的硬度规则）。
using System;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float ImpactK = 3;     // 击打峰值力 / 肌力
        public const float Swing = 0.3f;    // 一下挥动的行程 m（每下功 = F·Swing）
        public const float CutK = 2e-5f;    // kg / J：功全用到点上、远超强度时每焦削下多少

        // 击一下：返回削下的 kg
        public static float Strike(B b, Thing tool, Thing target, Push p, WorldField w, Clock c)
        {
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Strike, target, c?.Now ?? 0));
            float E = n * Swing;
            Stamina.Spend(b, E * Skill.Save(b, tool, Mode.Strike, target), c);
            Skill.Use(b, tool, Mode.Strike, target, 1, c?.Now ?? 0);
            float pr = n * ImpactK / (tool?.Contact ?? HandArea), sig = target.Strength * 1e6f;
            Emit(b, w, target, p, 50 + 10 * MathF.Log10(Math.Max(1, E)));
            if (pr <= sig) return 0;
            float want = CutK * E * (1 - sig / pr) * aim;
            float kg = w.Matter.Cut(tool ?? Hand, target, 1, 0, want);   // 见下：Cut 增加按 kg 直接削的重载
            if (kg > 0) { if (target.Notch == 0) target.Dry0 = target.Dry + kg; target.Notch += kg; if (target.Notch >= Matter.NotchFrac * target.Dry0) w.Matter.Split(target); }
            return kg;
        }
        // 压：静力的压强超强度才压入；整体受力超 Matter.Breaks 则断
        public static bool Press(B b, Thing tool, Thing target, Push p, WorldField w, Clock c) { /* 同上：n = min(p.N, Fmax)；功 = n·0.1 m/s·Sec；pr = n/Contact；Breaks(target, n) → Split；超 sig 且有 tool → 留 Mark（写刻用） */ throw null; }
        public const float HandArea = 1e-3f;   // 空手着力面
    }
}
```
- `Matter.Cut` 加一个重载 `public float CutKg(Thing tool, Thing target, float kg)`：沿用原 `Cut` 的硬度判断——工具更软则 `Shave(tool, 0.1f*kg)` 返回 0，否则 `Shave(target, kg)`；原 `Cut` 不动。上面代码里的 `Cut(...)` 改调 `CutKg(tool, target, want)`。
- 空手 `Hand`：`static readonly Thing Hand`，成分 Fat 0.5 kg（肉），只用于读硬度/接触面，不进 `Matter.All`。
- `Emit`（本文件私有）：`BodyRules.Emit(b, w, new Signal { Sound = db, Show = 0.5f, What = new Change { Of = Subject.Body, Id = b.Id, Prop = "Push", To = p.Sig } })` —— 这一条信号就是 2b 做法的「动作」。
- `Skill.*` 本任务先写返回 0 / 1 的桩（`Of`→0、`Save`→1、`Use` 空），任务 6 填。

- [ ] **4. 跑** `only=动作·砸砍` 过；`only=物质` 确认 Cut 未变；build。
- [ ] **5. 提交** `3a-3: 击压按压强削断`

---

## 任务 4：磨——摩擦生热着火，湿则热被水吃掉；挖；拉夺

**文件：** 新 `Core/Act/Work.Rub.cs`、`Core/Act/Work.Dig.cs`；`Work.Force.cs` 加 `Pull`

- [ ] **1. 测试**

```csharp
        T.Case("动作·磨火：干木对干木磨半个时辰着火；湿木不着；石磨干木够热也着；力小不着", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 42.5f, 40.5f);
            (Thing tool, Thing bed) Pair(Comp tc, float wet) {
                var t = w.Matter.Make(1275, 1215, (tc, 0.3f), (Comp.Water, 0.3f * wet)); t.Block = 1; t.Edge = 1e-4f; t.At = Where.Body; t.Holder = a.Id;
                var d = w.Matter.Make(1275, 1215, (Comp.Fiber, 1), (Comp.Water, wet)); d.Block = 1; return (t, d); }
            bool Fire(Comp tc, float wet, float n) { var (t, d) = Pair(tc, wet); var c = new Clock(w, bs); a.Fatigue = 0;
                a.Queue.Add(new Act { Verb = Verb.Force, Tool = t, Target = d, Push = Push.Rub(n, 1), Sec = Clock.Shichen / 2 });
                c.RunFine(Clock.Shichen / 2); return d.Burning || t.Burning; }
            T.True(Fire(Comp.Fiber, 0.05f, 60), "干木着");
            T.True(!Fire(Comp.Fiber, 0.5f, 60), "湿木不着");
            T.True(Fire(Comp.Mineral, 0.05f, 60), "石磨干木着");
            T.True(!Fire(Comp.Fiber, 0.05f, 5), "力小不着");
            double sea0 = w.Sea; Fire(Comp.Fiber, 0.5f, 60); T.True(w.Sea > sea0, "蒸掉的水回到水账");
        });
        T.Case("动作·挖与拉：湿土好挖、干硬慢；拉夺力大不累者赢，累了伤了脱手", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 44.5f, 40.5f);
            // 挖：同功率同时长，出土量随含水先升后降（Soft 连续函数）
            T.True(Work.DigRate(a, 1, 0.25f, 100) > Work.DigRate(a, 1, 0.05f, 100), "湿土比干土好挖");
            T.True(Work.DigRate(a, 1, 0.25f, 100) > Work.DigRate(a, 1, 0.6f, 100), "泥泞也慢");
            int n0 = w.Matter.All.Count; Work.Dig(a, null, 1335, 1215, 100, 600, w, null); T.True(w.Matter.All.Count > n0, "挖出土来");
            // 拉
            var big = Man(bs, 44.5f, 40.5f); big.Mass = 80; var small = Man(bs, 44.5f, 40.5f); small.Mass = 50;
            var stick = w.Matter.Make(1335, 1215, (Comp.Fiber, 1)); stick.At = Where.Body; stick.Holder = small.Id;
            Work.Pull(big, small, stick, w, null); T.Eq(big.Id, stick.Holder, "力大的夺到");
            Work.Pull(small, big, stick, w, null); T.Eq(big.Id, stick.Holder, "力大不累者守得住");
            big.Fatigue = 0.5f; Work.Pull(small, big, stick, w, null); T.Eq(small.Id, stick.Holder, "累了脱手");
            big.Fatigue = 0; stick.Holder = big.Id; big.XueHurt[0] = 40; Work.Pull(small, big, stick, w, null); T.Eq(small.Id, stick.Holder, "伤了脱手");
        });
```
- [ ] **2. 跑** `only=动作·磨火`、`only=动作·挖与拉` 失败。
- [ ] **3. 实现**

`Work.Rub.cs`：
```csharp
// 用力之磨：摩擦功率 P = μ·F·v，两面接触区（接触面 × 深 Depth）各吃一半。接触区温度解析解：
//   T(t) = Ta + (P/2k)(1 − e^{−t/τ})，k = KLoss·A，τ = C/k。到燃点则着（交给 Matter.HotStep）。
//   含水超 WetMax：接触区封顶 100 °C，余热蒸水（进水账）。粗算一笔代解析解；细算按 Clock.FineDt 小步（同式），着火时刻一致。
namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float Mu = 0.5f, Depth = 0.05f, KLoss = 800, Latent = 2.26e6f;

        public struct Zone { public float C, K, T; }   // 热容 J/K、散热 W/K、当前温度
        public static Zone ZoneOf(Thing t, float A, float Ta) { float m = A * Depth * MassDensity(t); return new Zone { C = m * t.HeatCap / Math.Max(1e-6f, t.Mass) * 1000, K = KLoss * A, T = Ta }; }
        // 一面在功率 q 下走 dt 秒；返回蒸掉的水 kg（湿则封顶 100 °C）
        public static float Heat(ref Zone z, Thing t, float q, float Ta, double dt)
        {
            float inf = Ta + q / z.K, tau = z.C / z.K;
            float T1 = (float)(inf + (z.T - inf) * Math.Exp(-dt / tau));
            if (t.Moisture > Comps.WetMax && T1 > 100) { float over = (float)((q - z.K * (100 - Ta)) * dt); z.T = 100; return Math.Max(0, over) / Latent; }
            z.T = T1; return 0;
        }
        // 磨 sec 秒（细算 step = Clock.FineDt；粗算 step = sec），返回用掉的秒（着火即停）
        public static double Rub(B b, Thing tool, Thing target, Push p, double sec, double step, WorldField w, Clock c) { /* 见下 */ throw null; }
    }
}
```
`Rub` 步骤：n = min(p.N, Fmax)；P = Mu·n·p.V·Aim；A = min(tool.Contact, target.Contact)；两面 `Zone`（`Ta` = `w.Matter.AirTemp(target, w.Month)`）；循环 `dt = min(step, 剩余)`：`Heat` 两面各 q = P/2 → 蒸水从该物 `C[Water]` 减、`w.Sea += kg/1000`；`Stamina.Work(b, n·p.V, dt)`、`Spend(b, n·p.V·dt·Save)`；任一面 `z.T ≥ t.IgniteAt` → `t.Burning = true; t.Temp = Math.Max(t.Temp, t.IgniteAt)`，发光信号 `new Signal { Show = 0.3f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Burning", From = false, To = true } }`（`w.Matter` 的 `Emit` 或 `w.Signals.Emit`）并返回已用时长；累计「进接触区的热 − 留在区里的热」记 `Matter.ToAir`（热账守恒）。粗算为求同一着火时刻：解析解求到达燃点的时刻 `t* = −τ·ln(1 − (Tig − Ta)/(q/k))`（若 q/k ≤ Tig−Ta 则不着），一步走到 `min(sec, t*)`——细算的小步用的是精确指数，所以两者着火时刻一致到浮点误差。磨也调 `Emit(..., Sound = 35)`。

`Work.Dig.cs`：
```csharp
// 用力之挖：每秒出土 m³ = DigK·P·准头 / (硬度·Soft(含水))；Soft 在含水 0.25 处最好挖、干硬泥泞都慢（连续）。产出走 Matter.Dig。
        public const float DigK = 2e-6f;
        public static float Soft(float m) => Math.Max(0.2f, 1 + 8 * m - 16 * m * m);
        public static float DigRate(B b, float hard, float moist, float P) => DigK * P * Stamina.Aim(b, 0) * Soft(moist) / Math.Max(0.1f, hard);
        public static float Dig(B b, Thing tool, int fx, int fy, float n, double sec, WorldField w, Clock c) { /* (mat, m) = w.Shape.Top(fx,fy)；hard = Matter.FromMat(mat,1).Hardness；P = min(n,Fmax)·0.3 m/s；vol = DigRate·sec（乘熟练准头）；w.Matter.Dig(fx, fy, vol)；体力、熟练、信号同击 */ throw null; }
```
`DigRate` 的第一个参数是「硬度」；测试里固定为 1 只比含水。

`Pull`（`Work.Force.cs`）：
```csharp
        // 拉：夺物时拉力对握力；握力由力气、疲劳、伤、熟练定（Stamina.Grip）；输者脱手。
        //   两人拉扯时调用方把双方拉到同一细钟（Clock.Sync）逐秒调本函数，疲劳随之涨，谁先握不住谁脱手。
        public static bool Pull(B puller, B holder, Thing t, WorldField w, Clock c)
        {
            float pull = Stamina.Fmax(puller), grip = Stamina.Grip(holder, Skill.Of(holder, null, Mode.Pull, t, c?.Now ?? 0));
            Stamina.Work(puller, pull * 0.1f, 1); Stamina.Work(holder, grip * 0.1f, 1);
            Stamina.Spend(puller, pull * 0.1f, c); Stamina.Spend(holder, grip * 0.1f, c);
            if (pull <= grip) return false;
            int from = t.Holder; t.Holder = puller.Id; t.Stowed = false;
            Xianxia.Body.BodyRules.Emit(puller, w, new Signal { Sound = 40, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from, To = puller.Id } });
            return true;
        }
```
（握力系数推算：若 GripK = 0.6，大个子握力 0.6·727·0.7 ≈ 305 N < 小个子拉力 478 N，力大者也守不住，与「力大不累者赢」冲突——故**定 GripK = 0.9**，判据 `pull > grip`：大握 654 > 小拉 478（守住）；小握 301 < 大拉 727（被夺）；大累到 F=0.5 时握 327 < 478（脱手）；伤 ΣXueHurt = 40、HurtK = 10 → ×0.2 → 握 131（脱手）。`Stamina.Grip` 用 0.9。测试按此写四条：大守住、小被夺、大累脱手、大伤脱手。）

`Clock.Sync(params Body[] who)`：把这些身体当前在做的件截到 `Now`，之后由调用方逐 `FineDt` 推进，结束时把它们的 `Queue.Done` 设为 `Now` 放回事件表。只是钟的对齐，不含任何拉扯特判。

- [ ] **4. 跑** 两条 `only=` 过；`only=物质` 过（热账）；build。
- [ ] **5. 提交** `3a-4: 磨火、挖、拉夺`

---

## 任务 5：熟练——按「工具材料 × 方式 × 对象材料」

**文件：** 新 `Core/Act/Skill.cs`（替换任务 3 的桩）

- [ ] **1. 测试**

```csharp
        T.Case("动作·熟练：同一用法练多了更快更省、越练涨越慢；换材料基本不带过去；不练慢慢退", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var a = Man(bs, 46.5f, 40.5f);
            var flake = w.Matter.Make(1395, 1215, (Comp.Mineral, 0.3f)); flake.Block = 1; flake.Edge = 2e-6f;
            var wood = w.Matter.Make(1395, 1215, (Comp.Fiber, 50)); wood.Block = 1;
            var bone = w.Matter.Make(1395, 1215, (Comp.Fat, 1), (Comp.Mineral, 4)); bone.Block = 1;
            float p0 = Skill.Of(a, flake, Mode.Strike, wood, 0), s0 = Skill.Save(a, flake, Mode.Strike, wood);
            Skill.Use(a, flake, Mode.Strike, wood, 200, 0); float p1 = Skill.Of(a, flake, Mode.Strike, wood, 0);
            Skill.Use(a, flake, Mode.Strike, wood, 200, 0); float p2 = Skill.Of(a, flake, Mode.Strike, wood, 0);
            T.True(p1 > p0 && p2 - p1 < p1 - p0, $"越练涨越慢 {p0} {p1} {p2}");
            T.True(Skill.Save(a, flake, Mode.Strike, wood) < s0 && Stamina.Aim(a, p2) > Stamina.Aim(a, p0), "更省更准");
            T.True(Skill.Of(a, flake, Mode.Strike, bone, 0) < 0.05f, "换对象材料不带过去");
            T.True(Skill.Of(a, flake, Mode.Rub, wood, 0) < 0.05f, "换方式不带过去");
            T.True(Skill.Of(a, flake, Mode.Strike, wood, 2 * Skill.Tforget) < 0.5f * p2, "不练慢慢退");
        });
```
- [ ] **2. 跑** `only=动作·熟练` 失败。
- [ ] **3. 实现**

```csharp
// 熟练：按「工具主成分 × 用力方式 × 对象主成分」记次数，不按技能名。熟练 = 1 − e^{−n/N0}（越练涨越慢）；
//   不练 n 按 e^{−Δt/Tforget} 退（读写时惰性折算）。效果：准头（Stamina.Aim）、省力（Save）。
using System;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static class Skill
    {
        public const float N0 = 200;                      // 练这么多次到 63%
        public const double Tforget = 365 * 86400.0;      // 一年不练退到 1/e
        public const float SaveMax = 0.4f;                // 最熟时少耗四成
        public static int Main(Thing t)
        {
            if (t == null) return -1;                     // 空手
            int k = -1; float m = 0; for (int c = 1; c < Comps.N; c++) if (t.C[c] > m) { m = t.C[c]; k = c; } return k;
        }
        public static int Key(Thing tool, Mode mode, Thing target) => (Main(tool) + 1) * 64 + (int)mode * 8 + Math.Max(0, Main(target));
        static float N(B b, int k, double now) => b.Skill.TryGetValue(k, out var s) ? s.n * (float)Math.Exp(-Math.Max(0, now - s.at) / Tforget) : 0;
        public static float Of(B b, Thing tool, Mode mode, Thing target, double now) => 1 - MathF.Exp(-N(b, Key(tool, mode, target), now) / N0);
        public static void Use(B b, Thing tool, Mode mode, Thing target, float times, double now) { int k = Key(tool, mode, target); b.Skill[k] = (N(b, k, now) + times, now); }
        public static float Save(B b, Thing tool, Mode mode, Thing target) => 1 - SaveMax * Of(b, tool, mode, target, b.Skill.TryGetValue(Key(tool, mode, target), out var s) ? s.at : 0);
    }
}
```
（`Main` 是物理成分下标，`Key` 不含任何名字。注：`Save` 用上次使用时刻读，是「当下」的熟练；调用方有钟时改传 `c.Now`——实现者把 `Save` 也加 `double now` 参数更一致，同步改任务 3、4 的调用。）

- [ ] **4. 跑** `only=动作` 全部过（击、磨现在带熟练）；build。
- [ ] **5. 提交** `3a-5: 按材料×方式记熟练`

---

## 任务 6：动词落到动作；走、说并入队列；信号

**文件：** `Core/Act/Verbs.cs`（补全）

- [ ] **1. 测试**

```csharp
        T.Case("动作·动词：走、说进队列按耗时做；用力有声、着火有光，被 2a 感知收到", () =>
        {
            var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w);
            var a = Man(bs, 48.5f, 40.5f); var o = Man(bs, 48.6f, 40.5f);
            var c = new Clock(w, bs); w.Signals.Clear();
            a.Queue.Add(Verbs.Walk(a, 48.55f, 40.5f));              // 走 1.5 m（大格 30 m）
            a.Queue.Add(new Act { Verb = Verb.Speak, Said = "x", Sec = 2 });
            var (t, d) = (w.Matter.Make(1456, 1215, (Comp.Fiber, 0.3f)), w.Matter.Make(1456, 1215, (Comp.Fiber, 1)));
            t.Block = d.Block = 1; t.Edge = 1e-4f; t.At = Where.Body; t.Holder = a.Id;
            a.Queue.Add(new Act { Verb = Verb.Force, Tool = t, Target = d, Push = Push.Rub(60, 1), Sec = 1800 });
            c.RunFine(1900);
            T.True(a.X > 48.5f && d.Burning, "走到、磨着");
            var ps = Xianxia.Sense.Perception.Of(new Xianxia.Sense.Scene(w, bs.All), o);
            T.True(ps.Any(p => p.By == Xianxia.Sense.Channel.Sound), "听到用力、脚步、说话");
            T.True(ps.Any(p => p.By == Xianxia.Sense.Channel.Sight), "看到着火");
        });
```
（`Percept.By`、`Channel` 的确切名字以 `Core/Sense/Percept.cs` 为准，实现者对齐；参考 `Tests/SenseTests.cs` 里的用法。）

- [ ] **2. 跑** `only=动作·动词` 失败。
- [ ] **3. 实现** `Verbs.Do(Clock c, Body b, Act a, int n, double t0, bool coarse)` 一个 `switch`，每个动词只调物理函数：

| 动词 | 做什么 | 耗时 / 功 |
|---|---|---|
| Wait | `Stamina.Idle` | `n·Sec` |
| Walk | `Verbs.Walk(b,x,y)` 造 Act：`Sec = d / (1.3 m/s · Matter.SpeedFactor(负重, Capacity(力气)))`；做完调 `BodyRules.Walk`（脚印、脚步声沿用） | 功 = 0.5 J/(kg·m)·体重·d（机械当量，`Spend`），功率入疲劳 |
| Take / Put / Give | 改 `Thing.At/Holder/Stowed`，`Emit` Holder 变化 | 2 s；功 = m·g·0.5 m |
| Force | 按 `Push.Mode` 调 `Work.Strike/Press/Rub`、对身体调 `Pull`；`Target == null` 视作推不动的东西（任务 2） | `n·Sec`（磨可提前结束） |
| Dig | `Work.Dig` | `Sec` |
| Pile / Place | `Matter.PileBack` / 置 `Fx,Fy` | 搬运功同 Take |
| Eat / Drink / Feed | `BodyRules.Eat / Feed`；动物 `Beast.Forage`（剧本留 3c，这里只是排进队列的一层皮） | 按 kg：60 s/kg |
| Speak | `BodyRules.Speak(b, w, Said, Db)` | `Sec`（默认 2 s） |
| Swear | `BodyRules.Swear(...)`，条款在 `Said`（`Clause[]`） | 10 s |
| Write | `Force` 的 `Press`，且 `Work.Press` 在压强超强度时留 `Mark`（现有 `Matter.Marks`） | `Sec` |
| Read | 只耗时；看到什么由 2a 感知定 | `Sec` |
| Sleep | 任务 2 | `Sec` |

粗算（`coarse && n > 1`）：
- Wait/Sleep/Walk 等无快过程的：一次调用、时长与功 ×n；信号只发一条，声级 `+10·log10(n)`（同一处 n 次能量叠加）。
- Strike：逐下调 `Work.Strike`（每下只是几次乘法，粗算主要省的是事件表和信号）——但信号合成一条、`Skill.Use` 一次记 n 次。为此 `Work.Strike` 加参数 `bool emit`。
- Rub、Dig：`step = sec·n` 一步解析。

**走、说并入**：`BodyRules.Walk/Speak` 保留为物理原语（瞬时、旧测试直接调用不变）；队列里的 `Verb.Walk/Speak` 是唯一带耗时与体力的入口。文件头注释写明。

- [ ] **4. 跑** `only=动作` 过、`only=感知` 过；build。
- [ ] **5. 提交** `3a-6: 动词落到动作，走说入队`

---

## 任务 7：做法改为物理量；动物同一套

**文件：** 改 `Core/Mind/Recipe.cs`（`Ancestors.Lore`、注释）、`Tests/MindTests.cs`（139–159 行的 `"Hands=rub"` 与 `Prop = "Hands"`）；`Tests/ActTests.cs`

- [ ] **1. 测试**

```csharp
        T.Case("动作·做法与动物：动作信号的物理量就是做法的动作；祖先做法用物理量；兔子同样会累", () =>
        {
            T.True(Xianxia.Cognition.Ancestors.Lore.All(l => l.act.StartsWith("Push=")), "祖先做法写物理量");
            T.Eq("Rub F32 v1", Push.Rub(40, 1.2f).Sig, "相近用力归一");
            T.Eq(Push.Rub(30, 1).Sig, Push.Rub(36, 0.9f).Sig, "同一做法");
            var w = BTH.W; var L = w.Biota; var bs = new Bodies();
            var r = Xianxia.Life.Beast.Spawn(L, Xianxia.Life.Species.Rabbit, 50.5f, 40.5f, 2, BTH.Rng(5));
            for (int i = 0; i < 3600; i++) r.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(Stamina.Fmax(r)), Sec = 1 });
            new Clock(w, new Bodies { }).RunFine(0);   // 兔子不在 bs 里：直接用 Verbs.Do 推
            Verbs.Do(new Clock(w, bs), r, r.Queue.Head, 3600, 0, true);
            T.True(r.Fatigue > 0.5f && r.Worked > 0, $"兔子同样累、同样耗储备：{r.Fatigue}");
        });
```
（`Spawn` 的签名以 `Core/Life/Beast.cs:30` 为准；若它返回的身体未登记到某个 `Bodies`，按上面直接调 `Verbs.Do`；去掉那行多余的 `RunFine(0)`。）

- [ ] **2. 跑** `only=动作·做法` 失败。
- [ ] **3. 实现**
  - `Recipe.cs`：`Act` 字段注释改为 `// 动作：身体发出的用力（物理量粗写，"Push=Rub F32 v1"，见 Act.Push.Sig）`；`Lore`：
    ```csharp
            ("Push=Rub F32 v1",    "Burning=True", new[] { "持:Fiber", "旁:干" }, 30),           // 生火：干木相搓（约 40 N、1 m/s）
            ("Push=Press F128 v0", "Biota=谷",     new[] { "持:Sugar", "旁:土湿", "旁:春" }, 30),  // 种谷：春天把谷粒压进湿土
            ("Push=Press F16 v0",  "Warm=True",    new[] { "持:Fat", "持:Fiber", "旁:冷" }, 30),   // 做皮衣：带脂兽皮裹紧身上
    ```
    `Cognition` 不引用 `Xianxia.Act`（保持 Mind 不依赖动作层）：字符串写死即可，任务 7 测试校验它与 `Push.Sig` 一致：再加一条 `T.Eq("Push=" + Push.Rub(32, 1).Sig, Ancestors.Lore[0].act, ...)`。
  - `MindTests.cs`：`Prop = "Hands", To = "rub"` → `Prop = "Push", To = Push.Rub(32, 1).Sig`（加 `using Xianxia.Act;`）；`"Hands=rub"` 全换成 `"Push=" + Push.Rub(32, 1).Sig`。
  - 动物：`Stamina` 全按 `Mass` 算，已对动物成立；`Verbs` 的 Eat 对 `Species >= 0` 调 `Beast.Forage(b, w.Biota, (int)a.Push.N)`（猎物物种下标暂借 `Act.Fx` 更清楚——实现者加 `public int Prey` 字段到 `Act`），`Beast.Forage` 本身不改。
- [ ] **4. 跑** `only=动作`、`only=认知` 过（含「认知·无标签」）；build。
- [ ] **5. 提交** `3a-7: 做法写物理量，动物同一套体力`

---

## 任务 8：细算与粗算一个月对得上；性能上限

**文件：** `Tests/ActTests.cs`

- [ ] **1. 测试**

```csharp
        static (double reserve, double fat, double sleepy, double cut, double dug, double fires, double mass, double work) Month(bool coarse)
        {
            WorldField.Configure(200, 120); var w = new WorldField(); w.Generate(7);   // 与 BTH.W 同法另起一个世界（实现者按 BTH.W 的构造照抄）
            var bs = new Bodies(); var rng = new Random(11); double fires = 0;
            for (int i = 0; i < 6; i++)
            {
                var b = Man(bs, 60.5f + i, 50.5f);
                int fx = (int)(b.X * WorldField.CellMeters), fy = (int)(b.Y * WorldField.CellMeters);
                var tool = w.Matter.Make(fx, fy, (Comp.Mineral, 0.3f)); tool.Block = 1; tool.Edge = 2e-6f; tool.At = Where.Body; tool.Holder = b.Id;
                for (int d = 0; d < 30; d++)
                {
                    var log = w.Matter.Make(fx, fy, (Comp.Fiber, 5)); log.Block = 1;
                    for (int k = 0; k < 600; k++) b.Queue.Add(new Act { Verb = Verb.Force, Tool = tool, Target = log, Push = Push.Strike(400), Sec = 2 });
                    b.Queue.Add(new Act { Verb = Verb.Dig, Fx = fx + 1, Fy = fy, Push = Push.Press(300), Sec = 3600 });
                    var st = w.Matter.Make(fx, fy, (Comp.Fiber, 0.3f)); st.Block = 1; st.Edge = 1e-4f; st.At = Where.Body; st.Holder = b.Id;
                    var bed = w.Matter.Make(fx, fy, (Comp.Fiber, 1)); bed.Block = 1;
                    b.Queue.Add(new Act { Verb = Verb.Force, Tool = st, Target = bed, Push = Push.Rub(60, 1), Sec = 1800 });
                    b.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 });
                    Act.Wait(b, 86400 - 600 * 2 - 3600 - 1800 - 8 * 3600);
                }
            }
            double m0 = w.Matter.All.Sum(t => (double)t.Mass) + w.Shape.SoilMass();   // 实现者：Shape 加只读 SoilMass()（或用现有总量函数）
            var c = new Clock(w, bs); if (coarse) c.RunCoarse(Clock.Month); else c.RunFine(Clock.Month);
            fires = w.Matter.All.Count(t => t.Burning || t.C[(int)Comp.Char] > 0);
            double m1 = w.Matter.All.Sum(t => (double)t.Mass) + w.Shape.SoilMass() + w.Matter.Burned;   // 烧掉进空气的质量（Matter 已有账则用之）
            foreach (var b in bs.All) { b.Eaten = BodyRules.Need(b); BodyRules.Metabolize(b, w); }
            return (bs.All.Average(b => b.Reserve), bs.All.Average(b => b.Fatigue), bs.All.Average(b => b.Sleepy),
                    w.Matter.All.Count(t => t.C[1] > 0 && t.Block == 0), w.Matter.All.Count(t => t.Block == 0 && t.C[(int)Comp.Humus] + t.C[(int)Comp.Mineral] > 0), fires, m1 - m0, c.WorkDone);
        }

        T.Case("动作·细粗一致：同场景各跑一个月，体力、产出、守恒对得上", () =>
        {
            var f = Month(false); var k = Month(true);
            T.Near(f.reserve, k.reserve, 0.02 * Math.Abs(f.reserve) + 1e-3, "储备");
            T.Near(f.fat, k.fat, 0.02, "疲劳"); T.Near(f.sleepy, k.sleepy, 0.02, "困倦");
            T.Near(f.cut, k.cut, 0.05 * f.cut + 1, "削下的木屑份数"); T.Near(f.dug, k.dug, 0.05 * f.dug + 1, "挖出的土");
            T.Near(f.fires, k.fires, 0.05 * f.fires + 1, "着火"); T.Near(f.work, k.work, 1e-3 * f.work, "做功账");
            T.Near(0, f.mass, 1e-2, "细算质量守恒"); T.Near(0, k.mass, 1e-2, "粗算质量守恒");
        });
        T.Case("动作·性能：1000 人排满一个月粗算 ≤ 3 s；一人一天细算 ≤ 0.5 s（断言放宽 3 倍）", () =>
        {
            var bs = new Bodies();
            for (int i = 0; i < 1000; i++) { var b = Man(bs, 30.5f + i % 40, 30.5f + i / 40); for (int d = 0; d < 30; d++) { for (int k = 0; k < 6; k++) b.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Press(200), Sec = 3600 }); b.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 }); Act.Wait(b, 10 * 3600); } }
            var sw = System.Diagnostics.Stopwatch.StartNew(); new Clock(null, bs).RunCoarse(Clock.Month); double coarse = sw.Elapsed.TotalSeconds;
            var w = BTH.W; var one = new Bodies(); var a = Man(one, 52.5f, 40.5f);
            var st = w.Matter.Make(1575, 1215, (Comp.Fiber, 0.3f)); st.Block = 1; st.Edge = 1e-4f; st.At = Where.Body; st.Holder = a.Id;
            var bed = w.Matter.Make(1575, 1215, (Comp.Fiber, 1), (Comp.Water, 0.5f)); bed.Block = 1;   // 湿：磨满两小时不着，最坏情形
            a.Queue.Add(new Act { Verb = Verb.Force, Tool = st, Target = bed, Push = Push.Rub(60, 1), Sec = 7200 });
            for (int k = 0; k < 2000; k++) a.Queue.Add(new Act { Verb = Verb.Walk, X = 52.5f + (k % 2) * 0.05f, Y = 40.5f, Sec = 1.2 });
            a.Queue.Add(new Act { Verb = Verb.Sleep, Sec = 8 * 3600 });
            sw.Restart(); new Clock(w, one).RunFine(86400); double fine = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"      粗算 1000 人一月 {coarse:F2} s；细算一人一天 {fine:F3} s");
            T.True(coarse < 9, $"粗算 {coarse}"); T.True(fine < 1.5, $"细算 {fine}");
        });
```
（`Month` 里用到的世界构造、`SoilMass`、烧掉的质量账：实现者照 `Tests/BodyTH.cs` 的 `BTH.W` 和 `Matter.Hot.cs` 已有的账（`Released/ToAir`，质量用 `Change` 的出入）对齐；没有现成质量账就在 `Matter.Change` 处加 `public double Burned` 累计，**不**改燃烧规则。`Verb.Walk` 由 `X/Y` 字段在 `Verbs.Do` 里算 `Sec`，排队时给的 `Sec` 只是估值、以物理重算为准——因此 `Act.Same` 比较里 Walk 相同去向才合并。）

- [ ] **2. 跑** `only=动作·细粗`、`only=动作·性能`。若细粗不一致，**查是哪条过程细粗不同式**（原则：同一解析解），不要加修正系数。性能不够先剖析：粗算应 O(批数)，事件表每身体每批进出一次。
- [ ] **3. 在本计划「含糊处 13」下补写实测数**（一行），一起提交。
- [ ] **4. 提交** `3a-8: 细粗一个月一致与性能上限`

---

## 任务 9：全量回归与收尾

- [ ] `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj` 无错。
- [ ] 全量一次 `bash Tests/run.sh`。只允许那 4 个负载敏感的计时测试偶发失败——单独 `only=` 重跑它们确认过；别的失败按 superpowers:systematic-debugging 查根因。
- [ ] `Body.cs` 文件头、`Signal.cs` 文件头里「时辰级时间接入（阶段 3）前」等过时说明改成现状（一两句）。`Body.Asleep` 注释去掉「待接入」。
- [ ] 提交 `3a: 收尾，全量通过`。

---

## 自审：设计覆盖表
| 设计条目 | 任务 |
|---|---|
| 1 行动队列、事件表、细/粗、流速旋钮 | 1、6、8 |
| 1 多人对抗同一细钟 | 4（`Clock.Sync`、`Pull`） |
| 2 能量与代谢同账、疲劳、困倦、睡接醒睡标记 | 2 |
| 3 表示：动词+对象+工具+用力；动词表 | 1（`Act/Push`）、6 |
| 3 击压（压强、锋利=接触面小） | 3 |
| 3 磨（摩擦生热、着火、湿吃热） | 4 |
| 3 挖（力、硬度、湿度） | 4 |
| 3 拉（拉力对握力：力气、疲劳、伤、熟练） | 4 |
| 3 信号 | 3、4、6 |
| 3 耗时能量疲劳按做功 | 2–4 |
| 4 熟练（材料×方式×材料、更准更省、越练越慢、不练退） | 5 |
| 5 Core/Act、Recipe 物理量、Lore、Walk/Speak 入队、Body 字段、动物同套、Forage 保留 | 1、6、7 |
| 6 测试 1–9 | 1→4（磨火）、2→3、3→4、4/5→2、6→5、7→8、8→6、9→8 |
