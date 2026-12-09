# 阶段 3b：决策 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development（一个子代理按序做完全部任务）。步骤用 `- [ ]` 勾选。

**目标：** 给每个身体一个「意」（`Core/Will`）：看四样天性哪样亏 → 从自己记忆倒推候选方案 → 用自己的记忆、印象、本体感预测 → 打分取高（小概率试别的）→ 排进 3a 行动队列。说话、交易、抢、逃都由同一打分涌现，不写任何行为规则。

**架构：** `Core/Will` 只读 `Core/Mind`（事实、印象、做法、信度）与身体本体感量，往 `Body.Queue` 排 `Act`。驱动 `Wills.Run` 把「感知 → 记 → 是否重想 → 决定 → 钟推进」按时间片交替；有对抗时片长缩到 `Clock.FineDt`（每小步双方重选）。

**技术栈：** C# 9，Core 不依赖引擎；测试 `Tests/*.cs` 用 `T.Case`。

**流程（每个任务）：** 先写测试 → `bash Tests/run.sh only=<片段>` 看它失败 → 写实现 → `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj` 无错 → `bash Tests/run.sh only=<片段>` 通过 → `git -c user.name=x -c user.email=x@local commit -am "<信息>"`（新文件先 `git add`）。最后全量 `bash Tests/run.sh`（约 1.5 分钟，并行）。注释：简短中文；不出现「小偷」「好人」「交易规则」之类标签。签名若与现有代码细节不符，以现有代码为准、改调用不改语义。

---

## 计划中定下的含糊处（自审结论）

1. **命名**：命名空间 `Xianxia.Volition`（避免 `Will.Will`）；类 `Will`（一人一个）、`Wills`（全体，按 Id 外挂，同 `Minds`）、`WillParams`（个人参数）。
2. **死亡风险怎么算（便宜、只读身体已有量）**：`Vital` 是 6 个 float 的值类型（储备 R kg、月需 N kg、伤 H = ΣXueHurt/HurtK、力 Fmax、年纪 A、寿元 L）。预测期 m 月内死亡概率
   `Risk = 1 − exp(−(Hs·max(0, m − R/N) + Hh·H·m + Ha·e^{(A−30)/10}·m + Ext))`，Hs = 0.5/月（储备吃完后每月），Hh = 0.3/月，Ha = 5e-4/月，Ext = 预测到的外来伤害（他人、野兽，见 6）。
   **渴、冷**：身体现在没有含水、体温量，`Vital` 留 `Thirst`、`Cold` 两槽恒 0，等身体有了量再接——不造假量。
3. **四样天性的折算**（同一单位：「死亡概率当量」）：活命 = Risk(不做) − E[Risk(做)]；血脉 = Σ 记得的血亲 ΔRisk × 亲缘 r（父母子女同胞 1/2，孙、祖 1/4；只认 `Mind.Kin` 与记得的 MotherId/FatherId 链两层）；寿元 = ΔLife / Life；变强 = Δ熟练 p + ΔFmax/F0。总分 = Σ Wt[i]·项 × Disc^(耗时/月) × P(成)。人 `Wt = {1, 1, 0.3, 0.2}`、`Disc = 0.5`；动物 `Wt = {1, 1, 0, 0}`。
4. **成功把握 P**：来自记忆的方案 P = `Mind.Cur(f)`(截到 1) × `Mind.Belief(f)`（亲见 Via 空 = 1；听说 × 信度）；做法 P = `Recipe.Hits+1 / Tries+2` × 强度；夺物 P = 拉力对握力的胜率 `Win(a,b) = a²/(a²+b²)`（a、b 用自己的 Fmax 与按看到的年纪/体重估的对方 Fmax）。
5. **倒推**：目标是字符串状态，与做法 `Conds` 同写法：`"持:Sugar"`、`"Burning=True"`。来源三类：①记得的地上东西（`Looks` 事实 + `Holder`=0 事实）→ 走、拿、吃；②记得的持有人（`Holder`=他）→ 拉 / 提议 / 求；③做法（`Outcome` = 目标）→ 前提 `持:X` 不满足的当小目标递归。深度 `Depth`（人 3、动物 1；死亡风险 > `Urgent` 时只 1），每层候选 `Cands`（人 12、动物 4），按「近 × P」先截。**食物识别**：吃得进的成分 = `Comps` 里可消化的（Sugar、Fat、Fiber 按现有消化系数）；记忆里东西的成分靠新事实 `Prop="Looks", Value=(int)Comp`——任务 2 让 `Mind.Take` 在 `p.Looks ≥ 0` 时记下（现在只用于做法前提，没落事实）。坐标：事实 X,Y 是米，身体 X,Y 是大格，换算用 `WorldField.CellMeters`。
6. **预测别人（深 1，不无限递归）**：`Others.Expect(me, who, e, ctx)`：熟人（印象机会数 n）与「替他算」按 k = n/(n+Known)（Known = 4）混合：`k·Mind.Predict + (1−k)·Sim`。`Sim` = 把对方当自己：用我看到的他（年纪 → 力、我记得他持什么、他饿不饿＝看得到的瘦）列他的 2–3 个回应（让 / 攥紧 / 反手打），**用我的权重**和同一 Risk 公式给他打分，软取最大得概率；Sim 里他**不再**替我算（我被当作不动），故深度恒为 1。**物种级印象**：`Mind` 的印象表另存键 `KindKey(kind) = −(kind+2)`，见到某物种的身体伤人时同记一笔；生人先看物种印象作先验（狼咬过人，人见狼就怕；兔不怕草）。
7. **旁人**：抢的代价里每个旁人一份「名声损失」= 我自己的印象公式推出的他对我伤害预测上升量 Δp = 1/(n_w + PriorN + 1) × HarmCost × 预测期——来自「我自己就是这样记人的」，不是规则。另加旁人是苦主血亲时按 6 替他算会不会出手。
8. **东西对持有者值多少**：边际：能在烂掉前吃进去的那份才值。烂掉时间用现有 `Comps.Rot` 与 `Matter.RotF`（20 °C 湿透每月烂比例）：可用 kg = min(持有, 月需 × 保存月数, 胃量)；超出部分边际值≈0。这让「我多兔缺谷、他多谷缺兔」有物理理由：兔（Fat、湿）几天就烂，多的不值钱；谷（Sugar、干）放得住。
9. **说话**：候选 = 真话（我记得的事实原样 `Mind.Tell`）、假话（同事实换坐标为我记得的空处）、不说、提议（`Offer{Give=物, Want="持:X", Kg}`）、许诺（`Clause[]`，经 `Verb.Swear` 才落誓；不立誓的许诺就是一句话）。按「听者信了会怎么做」打分：听者的反应用 6 的 Expect/Sim 算（信度 = 他记的我的 Trust，我不知道，用先验 2/3 × 我记得他验证过我的次数修正）。假话代价 = P(被对证)（他会去那儿 ≈ 他信了且去的概率）× 他降低信度后我未来从他那得的值（`LieCost`，0.01 死亡当量/人）。
10. **交易**：提议是一句话（`Verb.Speak, Said = Offer`），之后提议方排 `Wait`（等回话，60 s）。收方听见 Offer 是一次打断，他用同一打分比「给 Give 换 Want」与「不理」，接受则排 `Verb.Give`（把 Want 给对方）。提议方见东西到手（本体感 Holder 变）→ 打断 → 打分：给不给自己那件（不给 = 抢到手，但旁人/对方都看见，名声代价按 7）——接不接、守不守约都是打分。
11. **何时决定**：①队列空；②`Mind.Peak`（本次 `Take` 记下的事实最大要紧度，新加一字段）≥ `Interrupt`（人 2.0，动物 1.5）；③当前动作已做满 `Review`（人 1 时辰，动物 600 s）；④对抗中：`Will.Fight` 非空（被拉、被打、拉人、打人 30 s 内）→ 驱动把片长缩到 1 s 且每片重选。重想 = 算新方案，新方案分高于「接着做剩下的」+ `Stick`（0.002，防抖）才清队重排。
12. **探索**：以 `Explore`（人 0.05、动物 0.02）的概率从非最优候选里均匀挑一个；随机源 = 每个 Will 自带 `Random(seed ^ Id)`，结果可复现。软取最大温度 `Temp = 0.01`（死亡当量），抢/逃等「概率高」由它出。
13. **动物**：同一 `Will`，`WillParams.Beast`（不说话、浅、权重只两项）。`Beast.Forage` 不动：动物的「吃」仍排 3a 的 `Verb.Eat{Prey}` 皮；捕活物 = 走近 + `Force Strike Other`。
14. **性能上限**（任务 8 定）：1000 人、每人约 60 条事实、一个月粗算、片长 1 时辰（360 片），决策总耗时 ≤ 4 s；测试断言 ≤ 12 s（3 倍余量）并打印实测。每人每片只在触发时决策；单次决策只扫按 Prop 建的索引（`Mind.With(prop)`），不扫全表。
    **实测（任务 8）**：决策 1.26 s（16 核，负载 ~3）；连粗算共 ~15 s，大头是走路逐步留脚印（2a `Traces.Leave`，每人一月走约 8 km）。断言只管决策耗时。

---

## 文件

| 文件 | 内容 |
|---|---|
| `Core/Will/Params.cs` | `WillParams`（人/动物两套） |
| `Core/Will/Vital.cs` | `Vital`、`Risk`、四样天性折算 |
| `Core/Will/Plan.cs` | `Plan`、`Goal`、倒推 `Chain` |
| `Core/Will/Predict.cs` | 方案预测与打分、软取最大、探索 |
| `Core/Will/Others.cs` | 预测别人（熟人印象 / 生人深 1 替算）、`Win` |
| `Core/Will/Speech.cs` | 说话候选、`Offer`、收方应答 |
| `Core/Will/Will.cs` | `Will`（一人）：`Look`、`Decide`、`Fight` |
| `Core/Will/Wills.cs` | `Wills`：外挂表 + 驱动 `Run` |
| 改 `Core/Mind/Mind.cs` | `Peak`、按 Prop 索引 `With(prop)` |
| 改 `Core/Mind/Mind.Take.cs` | `Looks` 事实；物种级印象 |
| 改 `Core/Act/Work.Force.cs`、`Core/Body/Body.cs`、`Core/Sense/Perception.cs` | 被拉：`Body.Tug` → 本体感 `"Tug"` |
| `Tests/WillTH.cs` | 测试搭架 |
| `Tests/WillTests.cs` | 10 条设计测试 + 单元 |

---

## 任务 1：参数、本体感量、死亡风险与四样天性

**文件：** 建 `Core/Will/Params.cs`、`Core/Will/Vital.cs`、`Tests/WillTH.cs`、`Tests/WillTests.cs`。

- [ ] **1. 测试搭架 `Tests/WillTH.cs`**

```csharp
// 3b 决策测试搭架：人、心、意、记忆注入（感知另有测试，这里直接往心里记事实）
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Volition;
using Xianxia.Act;

public static class WTH
{
    public const long Tk = 100;
    public static float M(float cell) => cell * WorldField.CellMeters;   // 大格 → 米
    public static Body Man(Bodies bs, float x, float y, float age = 25, float reserve = 18)
    { var b = bs.Add(new Body { X = x, Y = y, Age = age, Life = 70 }); b.Reserve = reserve; return b; }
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
}
```

- [ ] **2. 写测试（会失败）`Tests/WillTests.cs`**

```csharp
// 决策（阶段 3b）：倒推 + 预测 + 打分；只有趋利避害一条，不写行为规则
using System;
using System.Linq;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Sense;
using Xianxia.Volition;
using Xianxia.Act;
using static WTH;

public static class WillTests
{
    public static void Register()
    {
        T.Case("决策·死亡风险：饿、伤、老都抬风险；储备够预测期则饿项为 0", () =>
        {
            var bs = new Bodies(); var a = Man(bs, 30, 30, 25, 18); var v = Vital.Of(a);
            T.Near(0, Vital.Starve(v, 1), 1e-6, "储备够一月");
            var hungry = v; hungry.R = 2; T.True(Vital.Risk(hungry, 1) > Vital.Risk(v, 1) + 0.1f, "饿");
            var hurt = v; hurt.H = 1; T.True(Vital.Risk(hurt, 1) > Vital.Risk(v, 1), "伤");
            var old = v; old.A = 80; T.True(Vital.Risk(old, 1) > Vital.Risk(v, 1), "老");
        });
        T.Case("决策·2 不缺就歇，不乱跑", () =>
        {
            var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
            var a = Man(bs, 30.5f, 30.5f, 25, 30);
            var g = Ground(w, 330, 330, Comp.Sugar, 2); Saw(ms.Of(a), g, M(33), M(33));
            var c = new Clock(w, bs); ws.Run(c, 2 * Clock.Shichen, Clock.Shichen, true);
            T.Near(30.5, a.X, 1e-3, "没走"); T.True(g.Holder == 0, "没去拿");
            T.True(a.Queue.Count == 0 || a.Queue.Head.Verb == Verb.Wait || a.Queue.Head.Verb == Verb.Sleep, "歇着");
        });
    }
}
```

- [ ] **3. `Core/Will/Params.cs`**

```csharp
// 决策之个人参数：人人相同（3c 再按经历调）；动物想得浅
namespace Xianxia.Volition
{
    public sealed class WillParams
    {
        public int Depth = 3, Cands = 12;         // 倒推深度、每层候选上限
        public float Urgent = 0.05f;              // 死亡风险高于此只想一层
        public float[] Wt = { 1, 1, 0.3f, 0.2f }; // 活命、血脉、寿元、变强
        public float Disc = 0.5f;                 // 每月折现
        public float Horizon = 1;                 // 预测期（月）
        public float Explore = 0.05f, Temp = 0.01f, Stick = 0.002f;
        public float Interrupt = 2f;              // 要紧度过此重想
        public double Review = 7200;              // 长事回看（秒）
        public bool Speaks = true;
        public float LieCost = 0.01f, HarmCost = 0.3f;   // 失信、挨打（死亡当量）
        public static readonly WillParams Human = new WillParams();
        public static readonly WillParams Beast = new WillParams { Depth = 1, Cands = 4, Wt = new float[] { 1, 1, 0, 0 }, Explore = 0.02f, Interrupt = 1.5f, Review = 600, Speaks = false };
    }
}
```

- [ ] **4. `Core/Will/Vital.cs`**

```csharp
// 本体感量与死亡风险：只读身体已有量（储备、月需、伤、力、年纪、寿元）。渴、冷待身体有量再接
using System;
using Xianxia.Act;
using Xianxia.Body;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public struct Vital
    {
        public float R, N, H, F, A, L;            // 储备 kg、月需 kg、伤、力 N、岁、寿元
        public float Ext;                         // 预测到的外来伤害（每预测期）
        public const float Hs = 0.5f, Hh = 0.3f, Ha = 5e-4f;
        public static Vital Of(B b)
        {
            float h = 0; foreach (var x in b.XueHurt) h += x;
            float need = b.Species >= 0 ? Xianxia.Life.Beast.NeedOf(Xianxia.Life.Species.All[b.Species], b, 20) : BodyRules.Need(b);
            return new Vital { R = b.Reserve, N = need, H = h / BodyRules.HurtK, F = Stamina.Fmax(b), A = b.Age, L = b.Life };
        }
        public static float Starve(Vital v, float m) => v.N <= 0 ? 0 : Hs * Math.Max(0, m - v.R / v.N);
        public static float Risk(Vital v, float m)
        {
            float age = v.A >= v.L ? 10 : Ha * MathF.Exp((v.A - 30) / 10) * m;
            return 1 - MathF.Exp(-(Starve(v, m) + Hh * v.H * m + age + v.Ext));
        }
        public static float Relate(int gens) => gens == 1 ? 0.5f : gens == 2 ? 0.25f : 0;
    }
}
```
（`Species.All` / `NeedOf` 名字以 `Core/Life` 现有为准。）

- [ ] **5. 空壳让 2 号测试能编译**：`Wills`（`Run` 先只调 `c.RunFine/RunCoarse`）、`Will`（空）。2 号此时可能已过——那是对的（不排就不动）；任务 3 后它要继续过。
- [ ] **6. build + `only=决策·` → 提交** `3b-1: 意的参数、死亡风险`

---

## 任务 2：记忆索引、`Looks` 事实、目标与倒推

**文件：** 改 `Core/Mind/Mind.cs`、`Core/Mind/Mind.Take.cs`；建 `Core/Will/Plan.cs`。

- [ ] **1. 测试（加到 WillTests）**

```csharp
T.Case("决策·倒推：饿 → 从记忆找地上的吃的；没有则找做法、找持有人；深度、候选有上限", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var a = Man(bs, 30.5f, 30.5f, 25, 1);
    var m = ms.Of(a); var g = Ground(w, 320, 320, Comp.Sugar, 2); Saw(m, g, M(32), M(32));
    var other = Man(bs, 31, 31); var held = Food(w, other, Comp.Fat, 1.5f); Saw(m, held, M(31), M(31));
    var wl = new Will(a, m, WillParams.Human, 1);
    var ps = Chain.Plans(wl, Goal.Eat, WillParams.Human.Depth, WillParams.Human.Cands, Tk);
    T.True(ps.Any(p => p.Acts.Any(x => x.Verb == Verb.Take && x.Target == g)), "地上的");
    T.True(ps.Any(p => p.Other == other.Id), "持有人");
    T.True(ps.Count <= WillParams.Human.Cands, "候选上限");
    var shallow = Chain.Plans(wl, new Goal("Burning=True"), 0, 4, Tk);
    T.True(shallow.All(p => p.Depth == 0), "深度 0 不往回推");
});
```

- [ ] **2. Mind 改动**：`public float Peak;`（`Take` 开头清零，`Note` 时 `Peak = max(Peak, f.Weight)`）；按 Prop 的索引 `Dictionary<string, List<Fact>> _byProp`，`Note` 新建时加、`Month` 删时去；`public IReadOnlyList<Fact> With(string prop)`。`Mind.Take`：`p.Looks ≥ 0 && c.Of == Subject.Thing` 时另记 `Fact{Prop="Looks", Value=p.Looks}`。物种级印象：`public static int KindKey(int kind) => -(kind + 2);`，`Take` 里看到某 Body 的 Kind ≥ 0 时把它的 Chance/Saw 同记到 `KindKey`（Percept.Kind 已有；`who` 表加 kind）。
- [ ] **3. `Core/Will/Plan.cs`**

```csharp
// 方案与倒推：目标是一个状态（与做法前提同写法："持:Sugar"、"Burning=True"）；从记忆找能带来它的地点、做法、持有人
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public readonly struct Goal
    {
        public readonly string Want;
        public Goal(string want) { Want = want; }
        public static readonly Goal Eat = new Goal("吃");      // 任一可消化成分进肚
        public bool Food => Want == "吃";
    }

    public sealed class Plan
    {
        public readonly List<Act> Acts = new List<Act>();
        public double Sec; public float Joules;     // 预测耗时、做功
        public float P = 1;                        // 成功把握
        public float Kg;                           // 成了进肚 / 到手的可消化物
        public Thing Thing; public int Other;      // 牵涉的东西、人
        public int Depth; public float Score;
        public Fact From;                          // 依据的记忆（亲见 / 听说）
    }

    public static class Chain
    {
        public static float Edible(Comp c) => c == Comp.Sugar || c == Comp.Fat ? 1 : c == Comp.Fiber ? 0.2f : 0;
        // 列方案：先地上的、再持有人、再做法；按「近 × 把握」截到 cands
        public static List<Plan> Plans(Will w, Goal g, int depth, int cands, long tick)
        {
            var all = new List<Plan>();
            var m = w.M; float mx = w.B.X * WorldField.CellMeters, my = w.B.Y * WorldField.CellMeters;
            foreach (var f in m.With("Looks"))
            {
                if (!(f.Value is int c) || !Want(g, (Comp)c)) continue;
                float p = Math.Min(1, m.Cur(f, tick)) * m.Belief(f);
                var h = m.Get(Subject.Thing, f.Id, "Holder");
                int holder = h?.Value is int hv ? hv : 0;
                var t = w.Find(f.Id);                     // 世界里的这件（只为排动作引用；拿不到 = 已没了，照记忆排，做时失败）
                if (holder == 0) all.Add(Take(w, t, f, p, g));
                else if (holder != w.B.Id) { all.Add(Pull(w, t, f, holder, p)); if (w.P.Speaks) all.Add(Speech.OfferPlan(w, t, f, holder, p)); }
            }
            if (depth > 0)
                foreach (var r in m.Recipes)
                {
                    if (r.Outcome != g.Want) continue;
                    var sub = new List<Plan>();
                    foreach (var kv in r.Conds) if (kv.Key.StartsWith("持:") && !w.Holds(kv.Key)) sub.AddRange(Plans(w, new Goal(kv.Key), depth - 1, 2, tick));
                    all.Add(Make(w, r, sub, depth));
                }
            all.Sort((a, b) => (b.P / (1 + (float)b.Sec / 3600)).CompareTo(a.P / (1 + (float)a.Sec / 3600)));
            if (all.Count > cands) all.RemoveRange(cands, all.Count - cands);
            return all;
        }
        static bool Want(Goal g, Comp c) => g.Food ? Edible(c) > 0 : g.Want == "持:" + c;
        // Take / Pull / Make 的正文：
        //   Take：Verbs.Walk 到事实坐标（米→大格），Act{Take,Target}；食物再加 Act{Eat,Target,Sec=按 Verbs 吞咽式}；Kg = 可消化干料 × Edible
        //   Pull：走近 + Act{Force, Push=Push.Pull(Fmax), Other=持有人, Target}；P ×= Others.Win(本人力, 估他力)
        //   Make：子方案的 Acts 依次接上，再加 Act{Force, Push=Push.Parse(r.Act 去掉 "Push=")}；P = 子方案 P 之积 × (Hits+1)/(Tries+2) × min(1, 强度/10)；Depth = depth
    }
}
```
`Push.Parse(string sig)` 若 3a 没有，在 `Core/Act/Act.cs` 补（`Sig` 的逆：方式 + `F{n}` + `v{v}`）。`Will.Find(id)` 查 `WorldField.Matter`（无世界时返回 null）；`Will.Holds("持:X")` 查身上持有物的 `Matter.Looks`。

- [ ] **4. build + `only=决策·倒推` → 提交** `3b-2: 目标与倒推`

---

## 任务 3：预测、打分、探索；队列空时决定（测试 1）

**文件：** 建 `Core/Will/Predict.cs`、填 `Core/Will/Will.cs`、`Core/Will/Wills.cs`。

- [ ] **1. 测试**

```csharp
T.Case("决策·1 饿了走去记得有吃的地方；同等条件下亲见的优先于听说的", () =>
{
    var w = BTH.W; var seenN = 0;
    for (int s = 0; s < 40; s++)
    {
        var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
        var a = Man(bs, 30.5f, 30.5f, 25, 1); var teller = Man(bs, 60, 60); var m = ms.Of(a);
        var east = Ground(w, 335, 305, Comp.Sugar, 2); var west = Ground(w, 275, 305, Comp.Sugar, 2);   // 同远
        bool eastSeen = s % 2 == 0;
        Saw(m, east, M(33.5f), M(30.5f), eastSeen ? new int[0] : new[] { teller.Id });
        Saw(m, west, M(27.5f), M(30.5f), eastSeen ? new[] { teller.Id } : new int[0]);
        var c = new Clock(w, bs); ws.Run(c, 600, 600, true);
        var walk = a.Queue.Count > 0 ? a.Queue.Head : null;
        T.True(walk != null || a.X != 30.5f, $"饿了动身（种子 {s}）");
        float tx = walk != null && walk.Verb == Verb.Walk ? walk.X : a.X;
        if ((tx > 30.5f) == eastSeen) seenN++;
        a.Queue = new Queue(); w.Matter.Remove(east); w.Matter.Remove(west);
    }
    T.True(seenN >= 32, $"亲见的多选：{seenN}/40");
});
```

- [ ] **2. `Core/Will/Predict.cs`**

```csharp
// 预测与打分：每个方案折成「死亡当量」的四样天性增量，按耗时折现、按把握打折；软取最大，小概率试别的
using System;
using System.Collections.Generic;
using Xianxia.Act;

namespace Xianxia.Volition
{
    public static class Predict
    {
        // 做成后的本体感：储备加进肚的；做功按 3a 同式折 kg（W/η/16MJ）
        public static Vital After(Vital v, Plan p, bool ok)
        { var a = v; if (ok) a.R += p.Kg; a.R -= p.Joules / 0.25f / 16e6f; return a; }

        public static float Score(Will w, Plan p, Vital now, long tick)
        {
            var P = w.P; float m = P.Horizon;
            float base0 = Vital.Risk(now, m);
            float live = base0 - (p.P * Vital.Risk(After(now, p, true), m) + (1 - p.P) * Vital.Risk(After(now, p, false), m));
            float kin = Others.KinGain(w, p, tick);                 // 血亲风险下降 × 亲缘（方案若给血亲吃、告诉血亲）
            float life = 0, strong = p.Depth > 0 ? 0.001f * p.Depth : 0;   // 做法练手：熟练增量的粗估
            float s = P.Wt[0] * live + P.Wt[1] * kin + P.Wt[2] * life + P.Wt[3] * strong;
            s -= P.Wt[0] * Others.Danger(w, p, now, tick);          // 他人、野兽可能的伤害（见 Others）
            return s * MathF.Pow(P.Disc, (float)(p.Sec / Clock.Month));
        }

        // 软取最大；以 Explore 概率均匀挑一个非最优的
        public static Plan Pick(Will w, List<Plan> ps)
        {
            if (ps.Count == 0) return null;
            int best = 0; for (int i = 1; i < ps.Count; i++) if (ps[i].Score > ps[best].Score) best = i;
            if (ps.Count > 1 && w.Rng.NextDouble() < w.P.Explore) { int j = w.Rng.Next(ps.Count - 1); return ps[j >= best ? j + 1 : j]; }
            double z = 0; foreach (var p in ps) z += Math.Exp((p.Score - ps[best].Score) / w.P.Temp);
            double r = w.Rng.NextDouble() * z;
            foreach (var p in ps) { r -= Math.Exp((p.Score - ps[best].Score) / w.P.Temp); if (r <= 0) return p; }
            return ps[best];
        }
    }
}
```

- [ ] **3. `Core/Will/Will.cs`**

```csharp
// 意（一人一个）：看哪样亏 → 倒推 → 预测打分 → 排进行动队列。只读自己的心与本体感
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        public readonly B B; public readonly Mind M; public readonly WillParams P; public readonly Random Rng;
        public WorldField World; public Xianxia.Body.Bodies All;
        public double Started;                 // 当前方案开始的时刻（回看用）
        public double Fight = -1;              // 最近一次对抗的时刻（30 s 内算在对抗中）
        public bool Rethink;                   // 被打断待重想
        public readonly List<Percept> Heard = new List<Percept>();   // 本片听到对我说的（提议等）
        public Will(B b, Mind m, WillParams p, int seed) { B = b; M = m; P = p; Rng = new Random(seed ^ b.Id * 7919); }

        // 本片：要不要重想
        public bool Due(double now) => B.Queue.Count == 0 || Rethink || now - Started >= P.Review || (Fight >= 0 && now - Fight < 30);

        // 决定：候选 = 倒推出的方案 + 歇 +（会说话）说话方案 + 应答；新方案明显更好才清队
        public void Decide(double now, long tick)
        {
            var v = Vital.Of(B); float risk = Vital.Risk(v, P.Horizon);
            int depth = risk > P.Urgent ? 1 : P.Depth;
            var ps = new List<Plan> { Rest(now) };
            if (Vital.Starve(v, P.Horizon) > 0) ps.AddRange(Chain.Plans(this, Goal.Eat, depth, P.Cands, tick));
            ps.AddRange(Threats(tick));            // 任务 5：逃 / 拿家伙 / 攥紧 / 松手 / 反手
            if (P.Speaks) ps.AddRange(Speech.Plans(this, tick));   // 任务 6
            foreach (var p in ps) p.Score = Predict.Score(this, p, v, tick);
            var pick = Predict.Pick(this, ps);
            if (pick == null) return;
            if (B.Queue.Count > 0 && !Rethink && pick.Score < Current + P.Stick) { Started = now; return; }
            B.Queue = new Queue(); foreach (var a in pick.Acts) B.Queue.Add(a);
            Current = pick.Score; Started = now; Rethink = false; Heard.Clear();
        }
        public float Current;
        // 歇：不做事等一片（缺啥都不缺时它就是最高分：耗时 0 体力 0 风险 0）
        Plan Rest(double now) { var p = new Plan(); p.Acts.Add(new Act { Verb = Verb.Wait, Sec = P.Review }); p.Sec = 0; return p; }
        public Thing Find(int id) { if (World == null) return null; foreach (var t in World.Matter.All) if (t.Id == id) return t; return null; }
        public bool Holds(string cond) { /* 身上持有物 Matter.Looks == cond 的成分 */ return false; }
    }
}
```
`Find` 线性查会慢：任务 8 若成瓶颈，给 `Matter` 加 `Dictionary<int,Thing>` 索引。`Threats`、`Speech.Plans` 先返回空表。

- [ ] **4. `Core/Will/Wills.cs`（驱动）**

```csharp
// 全体的意 + 驱动：按片交替「感知 → 记 → 要不要重想 → 决定 → 钟推进」；有对抗时片长缩到 1 s
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public sealed class Wills
    {
        public readonly Minds Ms; readonly int _seed;
        readonly Dictionary<int, Will> _w = new Dictionary<int, Will>();
        public Wills(Minds ms, int seed = 1) { Ms = ms; _seed = seed; }
        public Will Of(B b) { if (!_w.TryGetValue(b.Id, out var w)) _w[b.Id] = w = new Will(b, Ms.Of(b), b.Species < 0 ? WillParams.Human : WillParams.Beast, _seed); return w; }

        // sense：给每个身体本片的感知（null = 不感知，只靠已有记忆）；fine：细算 / 粗算
        public void Run(Clock c, double until, double slice, bool fine, Func<B, List<Percept>> sense = null)
        {
            long tick = c.W?.Tick ?? 0;
            while (c.Now < until - 1e-9)
            {
                bool fight = false;
                foreach (var b in c.B.All)
                {
                    if (!b.Alive) continue;
                    var w = Of(b); w.World = c.W; w.All = c.B;
                    var ps = sense?.Invoke(b);
                    if (ps != null && ps.Count > 0) w.Look(ps, c.Now, tick);
                    if (w.Due(c.Now)) w.Decide(c.Now, tick);
                    fight |= w.Fight >= 0 && c.Now - w.Fight < 30;
                }
                double step = Math.Min(until, c.Now + (fight ? Clock.FineDt : slice));
                if (fine || fight) c.RunFine(step); else c.RunCoarse(step);
            }
        }
    }
}
```
`Will.Look(ps, now, tick)`（同文件 partial）：`M.Take(ps, mx, my, age, tick)`；`M.Peak ≥ P.Interrupt` → `Rethink = true`；`Said is Offer` 且对我说的 → 进 `Heard` 并 `Rethink`；本体感 `Tug`/伤增 → `Fight = now`。

- [ ] **5. build + `only=决策·` → 1、2 号都过 → 提交** `3b-3: 预测打分与队列空时决定`

---

## 任务 4：预测别人（熟人印象 / 生人深 1 替算）；抢与不抢（测试 3、8）

**文件：** 建 `Core/Will/Others.cs`。

- [ ] **1. 测试**

```csharp
T.Case("决策·3 对方壮且有旁人不抢；对方弱、无人看见，抢的概率高", () =>
{
    var w = BTH.W; int robStrong = 0, robWeak = 0, N = 60;
    for (int s = 0; s < N; s++)
        foreach (bool strong in new[] { true, false })
        {
            var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
            var a = Man(bs, 30.5f, 30.5f, 25, 0.5f);
            var h = strong ? Man(bs, 31, 30.5f, 28) : Man(bs, 31, 30.5f, 70);
            if (!strong) { h.Mass = 45; h.XueHurt[0] = BodyRules.HurtK; }
            var m = ms.Of(a); SeeBody(m, h); m.Note(new Fact { Of = Subject.Body, Id = h.Id, Prop = "Age", Value = (int)h.Age, Tick = Tk, Clarity = 20 }, Tk);
            var f = Food(w, h, Comp.Sugar, 3); Saw(m, f, M(31), M(30.5f));
            if (strong) for (int k = 0; k < 3; k++) { var by = Man(bs, 30.8f, 30.9f + 0.1f * k); SeeBody(m, by); }
            var wl = ws.Of(a); wl.World = w; wl.All = bs; wl.Decide(0, Tk);
            bool rob = a.Queue.Count > 0 && System.Linq.Enumerable.Any(a.Queue.Items, x => x.Verb == Verb.Force && x.Push.Mode == Mode.Pull);
            if (rob) { if (strong) robStrong++; else robWeak++; }
            w.Matter.Remove(f);
        }
    T.True(robWeak > 2 * robStrong + 5, $"抢弱者 {robWeak}/{N}，抢壮者有旁人 {robStrong}/{N}");
    T.True(robStrong <= N / 5, "壮且有旁人：少抢");
});
T.Case("决策·8 对生人起初猜错，交往后预测变准", () =>
{
    var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
    var a = Man(bs, 30, 30); var s = Man(bs, 31, 30, 25); var m = ms.Of(a); SeeBody(m, s);
    var wl = ws.Of(a); wl.All = bs;
    int sit = Impression.SitOf(false, false);
    float guess0 = Others.Expect(wl, s.Id, Effect.Harm, false, false, Tk);   // 生人：替他算（我不碰他，他没理由伤我）
    float truth = 0.8f;                                                      // 实际他八成会伤人
    float err0 = Math.Abs(guess0 - truth);
    for (int i = 0; i < 20; i++) { m.Chance(s.Id, sit, 1); if (i % 5 != 0) m.Saw(s.Id, Effect.Harm, sit, 1); }
    float guess1 = Others.Expect(wl, s.Id, Effect.Harm, false, false, Tk);
    T.True(err0 > 0.4f, $"起初猜错：{guess0}");
    T.True(Math.Abs(guess1 - truth) < 0.15f, $"交往后变准：{guess1}");
});
```
（`Queue.Items`：若 `Queue` 无可枚举口，加 `public IEnumerable<Act> Items => _q;`。）

- [ ] **2. `Core/Will/Others.cs`**

```csharp
// 预测别人：熟人看印象里他在相似情境的频率；生人当他也趋利避害、用我看得到的他替他算一遍。
//   深 1：替他算时他不再替我算（我当作不动），故不递归
using System;
using Xianxia.Act;
using Xianxia.Cognition;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public static class Others
    {
        public const float Known = 4;              // 机会数到此，印象与替算各半
        public static float Win(float a, float b) => a + b <= 0 ? 0.5f : a * a / (a * a + b * b);

        // 我看到的他：年纪（事实 Age）、伤、瘦 → 估他的 Vital；没看到的取同龄壮年
        public static Vital Seen(Will me, int who, long tick)
        {
            var v = Vital.Of(me.B); v.R = v.N;                        // 不知他饿不饿：当他刚够一月
            if (me.M.Get(Subject.Body, who, "Age")?.Value is int age) { v.A = age; v.F *= age < 14 || age > 60 ? 0.5f : 1; }
            if (me.M.Get(Subject.Body, who, "Hurt")?.Value is float h) { v.H = h; v.F /= 1 + h; }
            if (me.M.Get(Subject.Body, who, "Mass")?.Value is float ms) v.F *= MathF.Pow(ms / me.B.Mass, 2f / 3);
            return v;
        }

        // who 对我做 e 的概率。provoke：我在夺他的东西（kg）；0 = 我不碰他
        public static float Expect(Will me, int who, Effect e, bool others, bool meWeaker, long tick, float provoke = 0)
        {
            var imp = me.M.Of(who) ?? me.M.Of(Mind.KindKey(me.KindOf(who)));
            float n = 0; if (imp != null) foreach (var c in imp.Chances) n += c;
            float k = n / (n + Known);
            float sim = e == Effect.Harm ? SimHarm(me, who, others, provoke, tick) : Mind.PriorP;
            return k * me.M.Predict(imp == me.M.Of(who) ? who : Mind.KindKey(me.KindOf(who)), e, others, meWeaker) + (1 - k) * sim;
        }

        // 替他算：他的回应 {让, 反手打}；用我的权重、同一 Risk 式；软取最大得「打」的概率
        static float SimHarm(Will me, int who, bool others, float provoke, long tick)
        {
            if (provoke <= 0) return 0.02f;                           // 我不碰他：他打我得不到什么，只担风险
            var his = Seen(me, who, tick); var mine = Vital.Of(me.B);
            float m = me.P.Horizon, pw = Win(his.F, mine.F);
            var lose = his; lose.R = Math.Max(0, lose.R - provoke);
            float yield = -Vital.Risk(lose, m);
            float fight = -(pw * Vital.Risk(his, m) + (1 - pw) * Vital.Risk(lose, m)) - (1 - pw) * me.P.HarmCost;
            float t = me.P.Temp * 4;
            return 1 / (1 + MathF.Exp((yield - fight) / t));
        }

        // 方案的外来伤害（死亡当量）：夺物 → 苦主反手 × 我打不过的概率；旁人各一份名声损失
        public static float Danger(Will me, Plan p, Vital now, long tick)
        {
            float d = 0;
            if (p.Other != 0 && p.Acts.Exists(a => a.Verb == Verb.Force && a.Push.Mode == Mode.Pull))
            {
                var his = Seen(me, p.Other, tick); int seen = me.Witnesses(p.Other, tick);
                float hit = Expect(me, p.Other, Effect.Harm, seen > 0, Win(now.F, his.F) < 0.5f, tick, p.Kg);
                d += hit * (1 - Win(now.F, his.F)) * me.P.HarmCost;
                d += seen * me.P.HarmCost * me.P.Horizon / (1 + Mind.PriorN + 1);   // 见证者对我的伤害预测上升（按我自己记人的式）
            }
            d += me.ThreatRisk(p, tick);                              // 任务 5：方案期间附近野兽 / 敌人的伤害
            return d;
        }

        // 血亲：方案若让血亲吃上（喂、告诉）→ 他 ΔRisk × 亲缘
        public static float KinGain(Will me, Plan p, long tick) => p.KinGain;
    }
}
```
补：`Plan.KinGain`（默认 0，说话 / 喂的方案填）；`Will.KindOf(who)`（记忆里的 `Kind` 事实，人 = −1）；`Will.Witnesses(victim, tick)` = 记忆里本片位置在苦主 `OthersM` 内、非我非苦主的身体数（读 `X,Y` 事实，时刻近 `Tk`）。`Plan.Pull` 时 `Kg` = 那件东西对**苦主**的边际值（含糊处 8）。

- [ ] **3. build + `only=决策·` → 提交** `3b-4: 预测别人，抢不抢由打分出`

---

## 任务 5：打断、回看、对抗每小步重选（测试 4、5）

**文件：** 改 `Core/Body/Body.cs`（`public (int by, int thing, double at) Tug = (0, 0, -1);`）、`Core/Act/Work.Force.cs`（`Pull` 开头 `holder.Tug = (puller.Id, t.Id, now)`）、`Core/Sense/Perception.cs`（本体感：`Tug.at` 在本片内 → `St("Tug", Tug.by)`，Who = 拉的人）；`Core/Will/Will.cs` 加 `Threats`、`ThreatRisk`。

- [ ] **1. 测试**

```csharp
T.Case("决策·4 被拉东西：打得过攥紧，打不过松手", () =>
{
    var w = BTH.W;
    foreach (bool iStrong in new[] { true, false })
    {
        var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
        var me = Man(bs, 30.5f, 30.5f, iStrong ? 25 : 70); var pu = Man(bs, 30.6f, 30.5f, iStrong ? 70 : 25);
        if (!iStrong) me.XueHurt[0] = 2 * BodyRules.HurtK; else pu.XueHurt[0] = 2 * BodyRules.HurtK;
        var f = Food(w, me, Comp.Sugar, 2);
        var m = ms.Of(me); SeeBody(m, pu); m.Note(new Fact { Of = Subject.Body, Id = pu.Id, Prop = "Age", Value = (int)pu.Age, Tick = Tk, Clarity = 20 }, Tk);
        pu.Queue.Add(new Act { Verb = Verb.Force, Push = Push.Pull(Stamina.Fmax(pu)), Other = me, Target = f, Sec = 1 });
        var c = new Clock(w, bs);
        List<Percept> Sense(Body b) => b == me && me.Tug.at >= c.Now - 1
            ? new List<Percept> { new Percept { Tick = Tk, By = Channel.Self, Who = pu.Id, Clarity = 20, Grade = Grade.Who,
                What = new Change { Of = Subject.Body, Id = me.Id, Prop = "Tug", To = pu.Id } } } : null;
        ws.Run(c, 5, 1, true, Sense);
        var h = me.Queue.Count > 0 ? me.Queue.Head : null;
        if (iStrong) T.True(f.Holder == me.Id && (h == null || h.Verb != Verb.Give), "打得过：攥紧");
        else T.True(f.Holder == pu.Id || (h != null && h.Verb == Verb.Give && h.Other == pu), "打不过：松手");
        T.True(ws.Of(me).Fight >= 0, "对抗中按细钟每小步重选");
        w.Matter.Remove(f);
    }
});
T.Case("决策·5 看见狼：打断手上事，逃开或拿石头应对", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
    var a = Man(bs, 30.5f, 30.5f); int wolfSp = 0;   // 物种下标以 Species 表里狼为准
    var wolf = Beast(bs, wolfSp, 31.5f, 30.5f, 40);
    var m = ms.Of(a); int key = Mind.KindKey(wolfSp), sit = Impression.SitOf(false, false);
    for (int i = 0; i < 6; i++) { m.Chance(key, sit, 1); m.Saw(key, Effect.Harm, sit, 1); }   // 见过狼伤人
    var stone = Ground(w, 305, 306, Comp.Mineral, 1);
    a.Queue.Add(new Act { Verb = Verb.Dig, Fx = 305, Fy = 305, Push = Push.Press(200), Sec = 3600 });
    var wl = ws.Of(a); wl.Started = 0; wl.Current = 0.01f;
    var c = new Clock(w, bs);
    List<Percept> Sense(Body b) => b == a ? new List<Percept> { new Percept { Tick = Tk, By = Channel.Light, Body = true, Who = wolf.Id, Kind = wolfSp,
        X = M(wolf.X), Y = M(wolf.Y), Clarity = 20, Grade = Grade.Who, Age = 3 } } : null;
    ws.Run(c, 10, 1, true, Sense);
    var h = a.Queue.Count > 0 ? a.Queue.Head : null;
    T.True(h != null && h.Verb != Verb.Dig, "打断挖");
    bool flee = h.Verb == Verb.Walk && Math.Abs(h.X - wolf.X) > Math.Abs(a.X - wolf.X) + 0.5f;
    bool arm = h.Verb == Verb.Take && h.Target == stone || h.Verb == Verb.Force && h.Push.Mode == Mode.Strike;
    T.True(flee || arm || a.X < 30.4f, $"逃或拿石头：{h.Verb}");
});
```

- [ ] **2. 实现要点**
  - `Will.Look`：本体感 `Tug`、伤增（`Hurt*` 变大）→ `Fight = now; Rethink = true`；看见身体 → 记忆已有（`Take`）、`Peak` 触发 `Rethink`。看见的身体若其物种 / 本人印象 `Expect(Harm) > 0.1` 也 `Rethink`（要紧度对动物身体通常低，单靠 Peak 不够）。
  - `Threats(tick)` 生成：
    - 被拉（`Tug` 近 30 s）：`Hold`（Act Wait 1 s——握力是 Pull 里的物理，不需动作；P 留住 = Win(我握力, 他拉力)，Danger = Expect(他 Harm, provoke=物值) × (1−Win(我力, 他力)) × HarmCost）、`Let`（Act Give 给他；损物值，无危险）、`Hit`（Act Force Strike Other=他；P = Win(我力, 他力)，失败挨打）。
    - 附近有 `Expect(Harm) > 0.05` 的身体（人或兽，距离 < 30 m）：`Flee`（Walk 反方向 50 m；P 逃 = d/(d + 10 m)）、`Arm`（记得近处的硬东西 Mineral/Metal/Fiber 块 → Take + 后续 Strike；拿到后我力 × 1.5 用于 Win）、留着（现方案照做，Danger 加满）。
  - `ThreatRisk(p, tick)`：方案期间（Sec）附近威胁的伤害：Σ Expect(Harm) × (1−Win) × HarmCost × min(1, Sec/600)；`Flee` 方案按 P 逃打折。
  - 对抗：`Wills.Run` 已在 `Fight` 30 s 内用 1 s 片 + 细算；每片 `Due` 为真即重选——攥紧 / 松手 / 反手打每秒重算，结果由 `Work.Pull` 物理定。
- [ ] **3. build + `only=决策·` → 提交** `3b-5: 打断、回看、对抗每小步重选`

---

## 任务 6：说话与交易（测试 6、7）

**文件：** 建 `Core/Will/Speech.cs`。

- [ ] **1. 测试**

```csharp
T.Case("决策·6 知道吃的在哪，告诉血亲；对竞争者可能撒谎", () =>
{
    var w = BTH.W; int kinTruth = 0, rivTruth = 0, rivLie = 0, N = 40;
    for (int s = 0; s < N; s++)
    {
        var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, s);
        var a = Man(bs, 30.5f, 30.5f, 40, 30); var kid = Man(bs, 30.6f, 30.5f, 14, 1); var riv = Man(bs, 30.4f, 30.5f, 30, 1);
        var m = ms.Of(a); Parent(m, kid, a); SeeBody(m, kid); SeeBody(m, riv);
        var g = Ground(w, 340, 340, Comp.Sugar, 3); var key = new Key(Subject.Thing, g.Id, "Holder");
        Saw(m, g, M(34), M(34));
        foreach (var (lis, isKin) in new[] { (kid, true), (riv, false) })
        {
            var wl = ws.Of(a); wl.World = w; wl.All = bs;
            var say = Speech.Best(wl, lis, Tk);                         // 对此人最好的一句（或不说）
            bool truth = say?.Said is Fact f && f.Id == g.Id && Math.Abs(f.X - M(34)) < 1;
            bool lie = say?.Said is Fact f2 && f2.Id == g.Id && Math.Abs(f2.X - M(34)) >= 1;
            if (isKin) { if (truth) kinTruth++; } else { if (truth) rivTruth++; if (lie) rivLie++; }
        }
        w.Matter.Remove(g);
    }
    T.True(kinTruth >= N * 0.85, $"告诉血亲：{kinTruth}/{N}");
    T.True(rivTruth < kinTruth / 2, $"对竞争者少说真话：{rivTruth}");
    T.True(rivLie > 0, $"可能撒谎：{rivLie}");
});
T.Case("决策·7 我多兔缺谷、他多谷缺兔：提议交换被接受（交易出现）", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, 3);
    var a = Man(bs, 30.5f, 30.5f, 25, 2); var b = Man(bs, 30.6f, 30.5f, 25, 2);
    var rabbits = Enumerable.Range(0, 4).Select(_ => Food(w, a, Comp.Fat, 1.5f)).ToList();   // 湿肉，几天就烂
    var grain = Enumerable.Range(0, 4).Select(_ => { var t = w.Matter.Make(306, 305, (Comp.Sugar, 2f), (Comp.Water, 0.2f)); t.At = Where.Body; t.Holder = b.Id; return t; }).ToList();
    var ma = ms.Of(a); var mb = ms.Of(b); SeeBody(ma, b); SeeBody(mb, a);
    foreach (var t in grain) Saw(ma, t, M(b.X), M(b.Y));
    foreach (var t in rabbits) Saw(mb, t, M(a.X), M(a.Y));
    var c = new Clock(w, bs);
    // 话经感知送到：谁 Speak 了 Offer，听者本片收到（2a 的声传播另有测试）
    var said = new List<(Body from, object what)>();
    List<Percept> Sense(Body x)
    {
        var l = new List<Percept>();
        foreach (var o in bs.All) if (o != x && o.Queue.Count > 0 && o.Queue.Head.Verb == Verb.Speak && o.Queue.Head.Said != null)
            l.Add(new Percept { Tick = Tk, By = Channel.Sound, Who = o.Id, Said = o.Queue.Head.Said, SaidId = o.Queue.Head.GetHashCode(), SaidTick = Tk, Clarity = 20, Grade = Grade.Who });
        return l;
    }
    ws.Run(c, 600, 5, true, Sense);
    T.True(grain.Any(t => t.Holder == a.Id), "兔主拿到谷");
    T.True(rabbits.Any(t => t.Holder == b.Id), "谷主拿到兔");
});
```

- [ ] **2. `Core/Will/Speech.cs`**

```csharp
// 说话：真话 / 假话 / 不说 / 提议 / 许诺，按「他信了会怎么做」打分。交易 = 提议 + 给，接不接由他自己打分
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Volition
{
    public sealed class Offer { public int Give; public string Want; public float Kg; public int From; }   // 我给 Give 这件，要你 Want 成分的 Kg

    public static class Speech
    {
        // 对附近每个认得的人，每条「吃的在哪」的记忆：真 / 假 / 不说；加提议（我多的换我缺的）；加对 Heard 里提议的应答
        public static List<Plan> Plans(Will w, long tick) { /* 见下 */ return new List<Plan>(); }

        // 测试用：对 lis 最好的那句（null = 不说）
        public static Act Best(Will w, B lis, long tick) { /* 只列对 lis 的候选、打分、Pick；返回首个 Speak 动作 */ return null; }

        // 他信了的反应：他饿 → 去那儿吃 → 血亲则我得 ΔRisk(他)×r；对竞争者，那处的量被分走 → 我丢掉的边际值
        static float TellGain(Will w, int lis, Fact food, bool truth, long tick)
        {
            float trust = 2f / 3;                              // 他对我的信度：我不知，取先验
            var his = Others.Seen(w, lis, tick); float kg = w.KgOf(food);
            float goP = trust * (Vital.Starve(his, w.P.Horizon) > 0 ? 1 : 0.3f);
            float r = w.Relate(lis);                           // 亲缘（记忆两层）
            if (truth)
            {
                var fed = his; fed.R += kg;
                float kin = r * (Vital.Risk(his, w.P.Horizon) - Vital.Risk(fed, w.P.Horizon));
                float mine = w.ValueOf(food, kg) - w.ValueOf(food, Math.Max(0, kg - kg * goP));   // 他吃掉的那份对我的边际值
                return goP * kin - goP * mine;
            }
            return -goP * w.P.LieCost;                          // 假话：他去了扑空会对证，我的信度掉
        }
        // 提议：挑我身上边际值最低的一件 x、他身上我边际值最高的成分 y；成交 P = 用 Others.Seen + 同一 ValueOf 替他算接不接
        // 收方应答（Heard 里的 Offer）：Accept 方案 = Act{Give, Target=我身上 Want 成分的一件, Other=提议人}；分 = 我得 Give 那件的边际值 − 失 Want 那件的边际值
        // 收到东西后（本体感 Holder→我）：给 / 不给 两方案；不给 = 留住两件，Danger 加 Others.Danger 式的名声损失（他与旁人都见了）
    }
}
```
`Will.ValueOf(thing/fact, kg)`（含糊处 8）：边际值 = Risk(没这 kg) − Risk(有这 kg)，可用 kg = min(kg, 月需 × 保存月数, 胃量)，保存月数 = 1/(Comps.Rot 加权 × `Matter.RotF`)；`Will.KgOf(fact)` 取 `Find` 的干料 × Edible（找不到按 1 kg）；`Will.Relate(id)` 走 `Mind.Kin` 与 MotherId/FatherId 两层得 0.5/0.25/0。提议、应答、给、说都进 `Decide` 的同一候选表（`Speech.Plans`）。

- [ ] **3. build + `only=决策·` → 提交** `3b-6: 说话与交易`

---

## 任务 7：动物同一套（测试 9）

- [ ] **1. 测试**

```csharp
T.Case("决策·9 狼追兔、兔逃，同一套决策", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
    int wolfSp = 0, hareSp = 1;   // 以 Species 表为准：吃肉的一种、吃草的一种
    var wolf = Beast(bs, wolfSp, 30.5f, 30.5f, 40); wolf.Reserve = 0;
    var hare = Beast(bs, hareSp, 31.5f, 30.5f, 2);
    var mw = ms.Of(wolf); var mh = ms.Of(hare);
    int sit = Impression.SitOf(false, true);
    for (int i = 0; i < 6; i++) { mh.Chance(Mind.KindKey(wolfSp), sit, 1); mh.Saw(Mind.KindKey(wolfSp), Effect.Harm, sit, 1); }   // 兔见过狼咬
    mw.Note(new Fact { Of = Subject.Body, Id = hare.Id, Prop = "Looks", Value = (int)Comp.Fat, Tick = Tk, X = M(hare.X), Y = M(hare.Y), Clarity = 20 }, Tk);   // 狼记得兔是肉
    List<Percept> Sense(Body b)
    {
        var o = b == wolf ? hare : wolf;
        return new List<Percept> { new Percept { Tick = Tk, By = Channel.Scent, Body = true, Who = o.Id, Kind = o.Species, X = M(o.X), Y = M(o.Y), Clarity = 20, Grade = Grade.Who } };
    }
    float d0 = Math.Abs(hare.X - wolf.X);
    var c = new Clock(w, bs); ws.Run(c, 5, 1, true, Sense);
    T.True(wolf.Queue.Count > 0 && (wolf.Queue.Head.Verb == Verb.Walk && wolf.Queue.Head.X > wolf.X || wolf.Queue.Head.Verb == Verb.Force), "狼追");
    T.True(hare.Queue.Count > 0 && hare.Queue.Head.Verb == Verb.Walk && hare.Queue.Head.X > hare.X, "兔逃（背着狼）");
    T.True(ws.Of(wolf).P == WillParams.Beast && !ws.Of(hare).P.Speaks, "动物：浅、不说话");
});
```

- [ ] **2. 实现**：`Chain.Plans` 的来源①扩到「记忆里 `Looks` 是活身体（Subject.Body）」：方案 = 走近 + `Force Strike Other`（P = Win × 追上概率 d/(d+10)；Kg = 估的体重 × 0.5 × Edible）。人同样能用（打猎）——不分人兽。动物吃地上植物仍排 3a `Verb.Eat{Prey}` 皮，`Beast.Forage` 不动。`Will.Look` 用 `Percept.Kind` 补记 `Kind` 事实（`KindOf` 读它）。
- [ ] **3. build + `only=决策·` → 提交** `3b-7: 动物同一套`

---

## 任务 8：性能上限（测试 10）

- [ ] **1. 测试**

```csharp
T.Case("决策·10 性能：1000 人一个月决策耗时上限", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms);
    var rng = new Random(7); var foods = new List<Thing>();
    for (int i = 0; i < 1000; i++)
    {
        var b = Man(bs, 10 + (float)rng.NextDouble() * 100, 10 + (float)rng.NextDouble() * 80, 20 + rng.Next(40), (float)rng.NextDouble() * 20);
        var m = ms.Of(b);
        for (int k = 0; k < 20; k++)   // 每人约 60 条事实：20 样东西 × (Looks, Holder) + 20 个身体
        {
            var g = Ground(w, rng.Next(100, 1100), rng.Next(100, 900), k % 2 == 0 ? Comp.Sugar : Comp.Fat, 1); foods.Add(g);
            Saw(m, g, g.Fx + 0.5f, g.Fy + 0.5f);
        }
    }
    foreach (var b in bs.All) { var m = ms.Of(b); for (int k = 0; k < 20; k++) SeeBody(m, bs.All[rng.Next(1000)]); }
    var c = new Clock(w, bs); var sw = System.Diagnostics.Stopwatch.StartNew();
    ws.Run(c, Clock.Month, Clock.Shichen, false);
    sw.Stop(); Console.WriteLine($"    1000 人一月决策+粗算：{sw.Elapsed.TotalSeconds:F2} s（上限 4 s，断言 12 s）");
    T.True(sw.Elapsed.TotalSeconds <= 12, $"上限：{sw.Elapsed.TotalSeconds:F2} s");
    foreach (var g in foods) w.Matter.Remove(g);
});
```
（名字含「性能」「上限」，按 `T.Timed` 串行跑。）

- [ ] **2. 若超**：先 profile（`Stopwatch` 分段打印：Chain / Score / Clock），常见瓶颈与对策：`Will.Find` 线性 → `Matter` 加 Id 索引；`Witnesses` 扫全部 `X,Y` 事实 → 只看 `With("X,Y")` 且 `Tick` 近的；`Wills.Run` 外层循环可 `Par.For`（每人 Rng 独立、只写自己的队列；`Clock` 推进仍串行）。
- [ ] **3. 在本计划「含糊处 14」补一行实测数**，一起提交 `3b-8: 性能上限`

---

## 任务 9：全量回归与收尾

- [ ] build 无错；全量 `bash Tests/run.sh`。只允许负载敏感的计时测试偶发失败（`only=` 单独重跑确认）；其余失败按 superpowers:systematic-debugging 查根因。
- [ ] 自查：`grep -rn "Rob\|Thief\|Trade\|Share\|Steal" Core/Will` 应为空（不准出现行为标签；`Offer` 是一句话的内容，不是规则）。
- [ ] `Body.cs` 中 `Queue` 注释「做什么由调用方排」改为「由 `Core/Will` 排（3b）」。
- [ ] 提交 `3b: 收尾，全量通过`。

---

## 自审：设计覆盖表

| 设计条目 | 任务 |
|---|---|
| 1.1 四样天性亏 → 目标 | 3（`Decide`：Starve>0 → Goal.Eat；威胁 → 5） |
| 1.2–1.3 地点 / 做法 / 持有人；缺前提往回推 | 2 |
| 1.4 预测耗时、体力、风险、把握 | 3（`Predict`），4（他人风险） |
| 1.5 打分取最高 + 小概率试别的 | 3（`Pick`） |
| 深度 / 候选上限、紧急浅 | 2、3（`Urgent`） |
| 2 四样折算、个人权重、折现、把握打折 | 1、3；含糊处 3、4 |
| 3 队列空 / 打断 / 长事回看 / 对抗每小步 | 3、5 |
| 4 熟人印象 / 生人替算 | 4（测试 8）；含糊处 6 |
| 5 真 / 假 / 不说 / 提议 / 许诺；交易；谎言代价 | 6（测试 6、7）；含糊处 9、10 |
| 6 动物同一套、浅、不说话；Forage 不动 | 7（测试 9） |
| 7 新代码 Core/Will；读 Mind、排 Act；打断接 Sense | 全部；5 接本体感 |
| 8 十条测试 | 1→2、3→1、4→3、8、5→4、5、6→6、7、7→9、8→10 |

许诺：`Speech.Plans` 里作为提议的附加句（`Clause[]`，可选经 `Verb.Swear` 立誓）；本阶段无专门测试，设计第 8 节也未列——实现到「候选里有、打分同式」即可。
