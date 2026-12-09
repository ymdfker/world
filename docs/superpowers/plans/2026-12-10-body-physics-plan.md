# 身体·第 1 组：身体的物理量 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development（一个子代理按序做完全部任务）。步骤用 `- [ ]` 勾选。

**目标：** 按 `docs/2026-12-10-body-physics-design.md` 给身体补上缺的物理量：蛋白（营养两账）、核心体温（产热/散热/衣/屋/火/汗/抖）、含水（渴、喝）、伤口与失血（击压作用于身体）、腐烂按温度/含水/成分校准。死亡风险 `Vital` 与估值 `Value` 读新量；决策逻辑不改。

**架构：** `Comp.Protein` **追加在枚举末尾（下标 8）**，旧下标全不动，只把写死的 `1..3`/`1..4` 循环改成 `Comps.Organic`/`Comps.Fuel`。秒级过程（体温、失水、出血）放新文件 `Core/Body/BodyRules.Physio.cs`，由 `Stamina.Work`（一切时间推进的唯一出口）按小步指数解推进，环境 `Body.Env` 由 `Clock` 在每件事前后算；月级过程（蛋白账、伤愈、回血）进 `Metabolize`/`Month`。只对人（`Species < 0`）开秒级生理，动物下组再说。

**技术栈：** C# 9，Core 不依赖引擎；测试 `Tests/*.cs` 用 `T.Case`，新测试文件 `Tests/BodyPhysTests.cs`，用例名统一前缀「身体物理·」。

**流程（每个任务）：** 先写测试 → `bash Tests/run.sh only=<片段>` 看它失败 → 写实现 → `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj` 无错 → `bash Tests/run.sh only=<片段>` 通过 → 再跑受影响旧测试片段 → `git -c user.name=x -c user.email=x@local commit -am "<信息>"`（新文件先 `git add`）。最后全量 `bash Tests/run.sh`（约 1 分钟，并行）。注释简短中文，常数注明粗略来源。签名若与现有代码细节不符，以现有代码为准、改调用不改语义。只补物理量，不写任何「什么时候做什么」。

---

## 计划中定下的含糊处（自审结论）

1. **蛋白放哪**：`Comp.Protein` 追加为第 9 种（下标 8），`Comps.N = 9`。原「脂肉」`Fat` 改义为「脂」。追加而非插入：`C[0..7]`、序列化、测试里的写死下标全不动；写死的循环 `c = 1..3`（可烂/可吃）和 `k = 1..4`（可烧）改为数组 `Comps.Organic = {1,2,3,8}`、`Comps.Burnable = {1,2,3,4,8}`。任务 1 只做迁移，表里蛋白各项先取与脂相同的值，**行为零变化**，全量测试通过后再改行为。
2. **能量单位**：仍用「可消化物 kg」= 糖当量（16–17 MJ/kg）。脂每 kg 折 `FatK = 2.2`（37 vs 17 MJ/kg），蛋白折 1。消化率：淀粉（糖）生 0.5、熟 1（照旧）；脂、蛋白生 0.9、熟 1（生肉蛋白约 90 % 可消化）。`Thing.Digestible` = 总能（含蛋白），用于「看上去能吃多少」；`Into` 分两本账：`Eaten`（非蛋白能）、`EatenPro`（蛋白 kg）。
3. **兔饥饿的物理**：人用蛋白供能有上限——每月蛋白折能 ≤ `ProtEnergyMax = 0.35` × 当月能量需（肝合成尿素上限，Bilsborough & Mann 2006 约 35 % 能量）；超出的排掉（`ProtWaste`）。动物不设上限（食肉兽适应），且**动物本组不记蛋白账**（`ProtNeed = 0`），生态平衡不动；动物身体配比照改（脂/蛋白拆开，二者之和 = 旧「脂肉」，捕食者 `DigProtein = DigFat`，所以 `EnergyOf`、五行亲近都不变）。
4. **蛋白需要**：成人 0.8 g/kg/天（WHO/FAO 2007）× 60 kg × 30 天 = `ProtAdult = 1.44` kg/月；两岁内 ×0.3，未满 16 ×0.7（按饭量比例，人体重在代码里不随年龄变）；怀孕 +0.75（+25 g/天，IOM）；喂奶 +0.75；有伤 +0.9（+0.5 g/kg/天）。体内可动用蛋白储备 `ProtRes` 上限 1 个月需要（`ProtResMonths = 1`），出生满。缺的累计 `ProtDef`；后果：未满 16 岁每月 `Stunt += 0.1 × ProtDef/需`（上限 1，力气 ×(1 − 0.3·Stunt)）；怀孕中累计 `FetusLack`，生下孩子 `Stunt = min(1, 0.1·FetusLack)`；伤愈速度 ×`hf = clamp(1 − ProtDef/需, 0.3, 1)`。不直接致死；死亡风险里另记 `ProtLack`（见 9）。
5. **腐烂改函数**：`Comps.Rot` 改义为「20 °C、湿透时每天的速率（1/天）」，`Matter.RotFrac(t, c, ta, days) = 1 − e^{−Rot[c]·f·days}`，`f = 2^{(T−20)/10}`（Q10≈2；≤0 °C 取 0.02），含水因子 `clamp((含水 − 0.15)/0.35, 0, 1)`（含水 ≤ 15 % 几乎不烂：干肉、谷），密封 ×0.3。校准：蛋白 0.3/天（生肉 20 °C 两天多烂掉一半）、脂 0.05、糖 0.15、纤维 0.002（落叶一两年）。月步用 `days = 30`；`KeepOf` = 1/(30·有机物加权日速率) 月。
6. **秒级生理只走 `Stamina.Work`**：一切时间推进（歇、走、做事、被拉）都经它；加一行 `BodyRules.Physio(b, P, dt)`。环境 `Body.Env`（气温、风、衣热阻、火辐射、脚下有没有能喝的水）由 `Clock.Run` 开始时、每件事做完后用 `BodyRules.EnvOf` 重算；`Env.On = false`（没进 `Clock` 的身体、动物）时不推进。**月粒度的世界（`Biota`、`LearnTH` 多代搭架）不跑秒级生理**，等于假定人自会喝水避寒——喝水/取暖的决策属于第 3 组。
7. **体温参数**：体热容 3.5 kJ/kg/K；体表 `A = 0.11·M^{2/3}`（60 kg ≈ 1.7 m²，DuBois）；基础产热 1.2 W/kg（BMR ≈ 1500 kcal/天）；组织热阻 0.08 m²K/W（收缩血管）；空气表面换热 `h = 7.7 + 8.3√v` W/m²K（辐射≈4.7 + 自然对流 3 + 强迫对流）；风 = `3 m/s × Climate.WindSpeed`（屋里 0.1）；屋里气温 = `Shape.RoomTemp`。发抖 `= 基础 × clamp(3·(36.8 − Tc), 0, 4)`（最多约 5 倍 BMR，Haman 2004），耗能记 `Worked`；做功热 `P·(1/η − 1)`（η = 0.25，即做功的 75 %）。出汗 `0.5 kg/h/°C × (Tc − 37)`，上限 1.5 kg/h，失水过 5 % 体重减半；蒸发热 2.4 MJ/kg。体温 < 35 °C 记为冻伤（失温），≤ 28 °C 冻死，≥ 42 °C 中暑死。每小步 ≤ 300 s，发抖、出汗按步初定住，其余线性 → 精确指数解；热账按能量守恒反推散热，故账恒平。
8. **衣**：`Thing.Worn`（只对在身上的东西有意义；换手、放下、被夺即脱）。保温 `R = 厚度/k`，厚度 = `体积 × (1 + 9·(1 − Block))/A`（散料蓬松藏气），`k = 0.04 + 0.5·max(0, 含水 − 0.15)` W/mK（干皮毛 0.04；湿透约 5 倍，大打折扣）。多件相加。新动词 `Verb.Wear`、`Verb.Doff` **追加在枚举末尾**。火：燃烧的东西按 `σ·(4·V^{2/3})·(T⁴ − Ta⁴)` 向四周辐射（火焰面积约柴的 4 倍），身体迎火面 0.5 m²，按 `1/(4πd²)`，`d ≥ 0.5 m`，10 m 外不计。
9. **渴**：`Body.WaterLack`（缺的水 kg，0 = 足）。基线失水 2 L/天/60 kg（呼吸、尿、皮肤，IOM 约 2–2.5 L，代谢水忽略），出汗另计；失水 ≥ 5 % 体重衰弱（`Weak`），≥ 12 % 渴死（约三天半）。失的水归海（与蒸发同去处）；食物里的水先补缺，多的尿走归海。喝：手里盛水的东西（取其水分），或所在大格地表水 ≥ 10 m³（河、湖、泉）从 `Water.Surf` 取。每口 20 g/s（`SwallowSecPerKg`）。可多喝体重 1 %（尿走归海）。
10. **伤**：`Work.Hit` 照 `Strike` 的压强判据，对象是只读的「皮肉」（蛋白 0.25、脂 0.05、水 0.7、成块）：压强过皮肉强度 → 切口 `Wound += CutK·E·(1−σ/p)·准头`（kg 组织），出血率 `Bleed += 0.09/s × 切口 kg`，凝血按 τ = 600 s 指数减；否则挫伤 `Bruise += E·准头/200 J`；峰值力 > 3000 N 骨折 `Bruise += 1`。血量 = 7 % 体重，失 40 % 死（IV 级失血）。流出的血是地上的东西（水 0.8、蛋白 0.2）：水算进 `WaterLack`，蛋白从 `ProtRes` 扣（可转为 `ProtDef`），质量、水、蛋白都守恒。每月愈合：切口 ×(1 − 0.8·hf)，挫伤 ×(1 − 0.6·hf)，回血 0.04·体重·hf。伤 → 力气、风险同 `XueHurt` 一路（`BodyHurt = Bruise + 100·Wound + 2·失血比`）。
11. **死亡风险读新量（`Vital`）**：新增 `Pr`（蛋白储备 − 亏空）、`Pn`、`Wl`（缺水 / 体重）、`Tc`、`Bl`（失血比）、`Bd`（出血率）。蛋白按「不再吃」外推，同 `Starve`：`ProtLack = Hp·max(0, m − Pr/Pn)`，`Hp = 0.2`/月。渴、冷、热、失血**只按当下状态**算（每月率 × m），不外推「一直不喝」——否则人人随时紧急（三天半渴死远短于预测期），而喝水决策在第 3 组。`Haz` 加上这些项；`Starve` 不动。
12. **估值（`Value`）读蛋白**：`Lot` 加 `Pro`（可消化蛋白 kg；`Kg` 仍是总能含蛋白）。`Usable(v, lots, m)` 返回 `(E, P)`：照旧按能放多久先吃先烂，再把蛋白折能截到 `0.35·N·m`（`Pn > 0` 即人才截）。`Gain` = Δ(`Starve + ProtLack`)。`Others.Seen` 给人估 `Pn = ProtNeedOf(年纪)`、`Pr = Pn`（同「当他刚够一月」）。
13. **交易测试（3b·7）**：兔主男，6 只瘦兔肉（每只 1.5 kg）；谷主是**怀孕的女人**（蛋白需要 2.19 kg/月），20 袋谷各 4 kg（80 kg，够半年能量，蛋白只够约 1/3）。兔主缺能量（瘦肉折能封顶 + 两三天就烂），谷主缺蛋白；不再堆 120 只兔。若跑不出交换：打印双方对每件的 `GainAdd`，只允许在 [0.05, 0.5] 内调 `Hp` 或在 [4, 10] 内调兔数，不得恢复堆量，并在本节记一笔。
14. **LearnTH 搭架**：`Give` 由纯糖改为「熟的干粮」= 糖 0.8 + 蛋白 0.2（干物比；狩猎采集饮食蛋白约 20 %），否则全体缺蛋白、风险变了。「熟」仍需要（生淀粉只消化一半是物理，喂奶母亲胃装不下）——**熟谷的搭架不能去掉**；「晒干」也仍需要（含水 10 % < 15 % 才不烂）。`Eat` 的「吃够」判据改为 `Eaten + EatenPro`。
15. **饥饿判据门槛**：`Will.Choose` 里「要不要找吃的」由 `Starve > 0` 改为 `Starve + ProtLack > 0`（同一张风险表的读法，不是新规则）。

---

## 文件

| 文件 | 内容 |
|---|---|
| 改 `Core/Rules/Matter.cs` | `Comp.Protein`、表加一列、`Organic`/`Burnable`、`FatK`、`Digestible`/`Protein`、`Thing.Worn` |
| 改 `Core/Rules/Matter.Qi.cs` | `CompAff` 加蛋白行 |
| 改 `Core/Rules/Matter.Sense.cs`、`Matter.Month.cs`、`Matter.Hot.cs` | 循环换数组；`RotFrac` |
| 改 `Core/Life/Species.cs`、`Beast.cs`、`Biota.cs` | 蛋白字段、配比、尸体、干物账 |
| 改 `Core/Body/Body.cs` | 蛋白账、体温、含水、伤、`Env`、账本字段 |
| 改 `Core/Body/BodyRules.Life.cs` | `Into`、`Metabolize`、`Nurse`、`Gestate`、`Month`、`ProtNeed` |
| 建 `Core/Body/BodyRules.Physio.cs` | `Env`、`EnvOf`、`Physio`、`Drink`、`Flush`、`HealBody`、`BodyHurt` |
| 改 `Core/Body/BodyRules.Qi.cs` | `Born` 设 `ProtRes` |
| 改 `Core/Act/Act.cs`、`Verbs.cs`、`Stamina.cs`、`Clock.cs`、`Work.Force.cs` | `Wear/Doff`、`Drink`、`Physio` 钩子、`Env`、换手即脱 |
| 建 `Core/Act/Work.Hit.cs` | 击身体 |
| 改 `Core/Will/Vital.cs`、`Value.cs`、`Will.Decide.cs`、`Others.cs`、`Plan.cs` | 读新量 |
| 建 `Tests/BodyPhysTests.cs` | 7 个用例 |
| 改 `Tests/WillTH.cs`、`WillTests.cs`、`LearnTH.cs`、`MatterTests.cs`、`SenseTests.cs` | 新配比帮手；交易测试 |

---

### 任务 1：`Comp.Protein` 机械迁移（行为不变）

**Files:** Modify `Core/Rules/Matter.cs`, `Matter.Qi.cs`, `Matter.Sense.cs`, `Matter.Month.cs`, `Matter.Hot.cs`, `Core/Will/Value.cs`, `Core/Life/Biota.cs`, `Core/Life/Species.cs`

- [ ] **Step 1: 基线** `bash Tests/run.sh > /tmp/base.log; tail -5 /tmp/base.log`，记下通过数（应全过）。

- [ ] **Step 2: 改枚举与表**（`Matter.cs`）

```csharp
public enum Comp : byte { Water, Fiber, Sugar, Fat, Char, Mineral, Metal, Humus, Protein }   // 蛋白追加在末尾：旧下标不动

public static class Comps
{
    public const int N = 9;
    //                                      水     纤维   糖     脂     炭     矿物   金属   腐殖   蛋白
    public static readonly float[] Density = { 1000, 600, 1500, 950, 400, 2600, 7800, 1200, 1350 };
    public static readonly float[] Cp      = { 4.2f, 1.7f, 1.3f, 2.5f, 0.8f, 0.8f, 0.45f, 1.5f, 1.6f };
    public static readonly float[] Ignite  = { 1e9f, 300, 280, 250, 400, 1e9f, 1e9f, 1e9f, 250 };
    public static readonly float[] HeatMJ  = { 0, 17, 16, 30, 30, 0, 0, 0, 17 };
    public static readonly float[] Hard    = { 0, 2, 1, 0.5f, 1, 5, 7, 0.5f, 0.5f };
    public static readonly float[] Strong  = { 0, 40, 2, 5, 3, 30, 200, 1, 5 };
    public static readonly float[] Rot     = { 0, 0.02f, 0.5f, 0.6f, 0, 0, 0, 0, 0.6f };   // 任务 2 改义
    public static readonly float[] Absorb  = { 0, 0.6f, 0.6f, 0.6f, 0.3f, 0.15f, 0, 0.6f, 0.6f };
    public static readonly int[] Organic  = { 1, 2, 3, 8 };      // 会烂、能吃的
    public static readonly int[] Burnable = { 1, 2, 3, 4, 8 };   // 能烧的
    public static bool Fuel(int c) => Array.IndexOf(Burnable, c) >= 0;
    ...其余不变
}
```
`Thing`：`FuelMass` = `foreach c in Burnable` 求和；`IgniteAt` 遍历 `Burnable`；`Digestible => (C[2] + C[3] + C[8]) * (0.5f + 0.5f * Cook)`（任务 3 再改）。

- [ ] **Step 3: 换循环**
  - `Matter.Qi.cs` `CompAff` 末尾加 `new[] { 0f, 0.3f, 0.2f, 0.2f, 0f },   // 蛋白（同脂）`。
  - `Matter.Sense.cs:39`、`Matter.Month.cs:55`、`Value.cs:24,29`：`for (int c = 1; c <= 3; c++)` → `foreach (int c in Comps.Organic)`（`Value.DigOf` 的 `Edible((Comp)c)` 对 8 先返回同 `Fat`）。
  - `Value.Edible`：人 `c == Sugar || c == Fat || c == Protein ? 1 : 0`；动物 `Protein` 返回 `sp.DigProtein`。
  - `Matter.Hot.cs:67`：`for (int c = 1; c <= 4; c++)` → `foreach (int c in Comps.Burnable)`；`:97` 熟化条件加 `+ t.C[8]`。
  - `Biota.cs:88`：加 `+ th.C[(int)Comp.Protein]`。
  - `Species.cs`：加字段 `public float Protein, DigProtein = 0.9f, EdProtein;`（全 0，配比任务 3 改）；静态构造亲近式加 `+ sp.Protein * A[8][e]`。

- [ ] **Step 4:** build；`bash Tests/run.sh` 全量，通过数与基线相同。`grep -rn "c <= 3\|k <= 4\|c <= 4" Core` 应无可烂/可烧相关残留。
- [ ] **Step 5:** `git commit -am "身体1-1: Comp.Protein 追加（机械迁移，行为不变）"`

---

### 任务 2：腐烂按温度、含水、成分校准（测试 5）

**Files:** Modify `Core/Rules/Matter.cs`（`Rot` 表）、`Matter.Sense.cs`、`Matter.Month.cs`、`Core/Will/Value.cs`；Create `Tests/BodyPhysTests.cs`；Modify `Tests/WillTH.cs`

- [ ] **Step 1: 帮手**（`WillTH.cs` 加）

```csharp
// 瘦肉：兔肉约 水 74 %、蛋白 21 %、脂 3 %（USDA）；谷：水 12 %、糖 76 %、蛋白 10 %、纤维 2 %
public static Thing Meat(WorldField w, Body holder, float kg, float fat = 0.03f)
{
    var t = w.Matter.Make((int)(holder?.X ?? 0), (int)(holder?.Y ?? 0), (Comp.Protein, kg * 0.21f), (Comp.Fat, kg * fat), (Comp.Water, kg * (0.79f - fat)));
    if (holder != null) { t.At = Where.Body; t.Holder = holder.Id; }
    return t;
}
public static Thing Grain(WorldField w, Body holder, float kg, bool cooked = true)
{
    var t = w.Matter.Make((int)(holder?.X ?? 0), (int)(holder?.Y ?? 0), (Comp.Sugar, kg * 0.76f), (Comp.Protein, kg * 0.10f), (Comp.Fiber, kg * 0.02f), (Comp.Water, kg * 0.12f));
    t.Cook = cooked ? 1 : 0;
    if (holder != null) { t.At = Where.Body; t.Holder = holder.Id; }
    return t;
}
```

- [ ] **Step 2: 失败测试**（`Tests/BodyPhysTests.cs`）

```csharp
// 身体第 1 组：身体的物理量（营养、冷暖、渴、伤、腐烂、守恒）
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Act;
using static WTH;

public static class BodyPhysTests
{
    static float Org(Thing t) => Comps.Organic.Sum(c => t.C[c]);
    public static void Register()
    {
        T.Case("身体物理·5 生肉常温两三天坏；晒干放一年；冬天坏得慢；谷放得住", () =>
        {
            var w = BTH.W;
            var raw = Meat(w, null, 1); var dried = w.Matter.Make(0, 0, (Comp.Protein, 0.8f), (Comp.Fat, 0.08f), (Comp.Water, 0.12f));
            var grain = Grain(w, null, 1, false);
            float p = (int)Comp.Protein;
            float d1 = Matter.RotFrac(raw, (int)p, 20, 1), d3 = Matter.RotFrac(raw, (int)p, 20, 3);
            Console.WriteLine($"      生肉 20°C 1 天烂 {d1:P0}、3 天 {d3:P0}；干肉一年 {Matter.RotFrac(dried, (int)p, 20, 365):P1}；谷一年 {Matter.RotFrac(grain, (int)Comp.Sugar, 20, 365):P1}；生肉 −5°C 30 天 {Matter.RotFrac(raw, (int)p, -5, 30):P0}");
            T.True(d1 < 0.5f && d3 > 0.5f, "常温生肉两三天坏（过半）");
            T.True(Matter.RotFrac(dried, (int)p, 20, 365) < 0.05f, "晒干的肉放一年");
            T.True(Matter.RotFrac(grain, (int)Comp.Sugar, 20, 365) < 0.05f, "干谷放一年");
            T.True(Matter.RotFrac(raw, (int)p, -5, 30) < 0.3f, "冻着一月烂得少");
            T.True(Matter.RotFrac(raw, (int)p, 30, 1) > 1.5f * d1, "热天更快（Q10≈2）");
            // 月步走同一函数：放一月，地上生肉的有机物烂掉大半，干肉几乎不动（同处）
            var (fx, fy) = (500, 300); var m1 = w.Matter.Make(fx, fy, (Comp.Protein, 0.21f), (Comp.Fat, 0.03f), (Comp.Water, 0.76f));
            var m2 = w.Matter.Make(fx, fy, (Comp.Protein, 0.8f), (Comp.Fat, 0.08f), (Comp.Water, 0.12f));
            float o1 = Org(m1), o2 = Org(m2); m1.Sealed = m2.Sealed = true;   // 密封：不吸雨不晾，只看腐烂
            w.Matter.StepMonth(7);
            T.True(Org(m1) < 0.7f * o1, $"生肉一月烂得多：{o1:F3} → {Org(m1):F3}");
            T.True(Org(m2) > 0.97f * o2, $"干肉一月几乎不烂：{o2:F3} → {Org(m2):F3}");
            T.True(Xianxia.Volition.Will.KeepOfThing(raw) < 0.3f, "估值：生肉放不过几天");
            foreach (var t in new[] { raw, dried, grain, m1, m2 }) w.Matter.Remove(t);
        });
    }
}
```
（注：`StepMonth` 对 `All` 全量走一遍，其它测试留下的东西也会动；本用例用完即删自己的。若 `StepMonth(7)` 在 BTH 世界里副作用打扰别的类，改为新建 `new WorldField{Seed=5}`——与 `MatterTests` 同法。）

- [ ] **Step 3:** `bash Tests/run.sh only=身体物理·5` → 失败（`RotFrac`、`KeepOfThing` 不存在）。

- [ ] **Step 4: 实现**
  - `Matter.cs`：`Rot` 改为 `{ 0, 0.002f, 0.15f, 0.05f, 0, 0, 0, 0, 0.3f }   // 20 °C、湿透时每天烂的速率（1/天）：生肉两三天坏；落叶一两年`。
  - `Matter.Sense.cs`：

```csharp
// 腐烂快慢因子：温度 Q10≈2（≤0 °C 近乎停）；含水 ≤ 15 % 几乎不烂；密封 ×0.3
public static float RotF(Thing t, float ta)
{
    float tf = ta <= 0 ? 0.02f : (float)Math.Pow(2, (ta - 20) / 10);
    float wf = Math.Clamp((t.Moisture - 0.15f) / 0.35f, 0, 1);
    return tf * wf * (t.Sealed ? 0.3f : 1);
}
// 成分 c 在 ta 下放 days 天烂掉的比例
public static float RotFrac(Thing t, int c, float ta, float days) => 1 - MathF.Exp(-Comps.Rot[c] * RotF(t, ta) * days);
public static float RotRate(Thing t, float ta)   // 每月烂多少 kg（气味源强）
{ float s = 0; foreach (int c in Comps.Organic) s += t.C[c] * RotFrac(t, c, ta, 30); return s; }
```
  - `Matter.Month.cs` 腐坏循环：`float d = t.C[c] * RotFrac(t, c, ta, 30);`（删 `rf`）。
  - `Value.cs`：

```csharp
// 能放几个月：有机物加权日速率的倒数（e 倍衰减的时间）
public static float KeepOfThing(Thing t, float maxKeep = 6)
{
    float f = Matter.RotF(t, 20), k = 0, all = 0;
    foreach (int c in Comps.Organic) { k += t.C[c] * Comps.Rot[c] * f; all += t.C[c]; }
    return all <= 0 || k <= 0 ? maxKeep : Math.Min(maxKeep, all / (k * 30));
}
public float KeepOf(Thing t) => KeepOfThing(t, P.MaxKeep);
```
  `KeepOfComp` 不变（探针 1 kg 纯成分、含水 0 → 不烂 → `MaxKeep`；与旧行为同：旧式含水 0 也是 `wf = 0`）。

- [ ] **Step 5:** build；`only=身体物理·5` 过；`only=变化` `only=决策` `only=学` `only=感` 过（MatterTests 的「热处烂得快、密封慢、晒干慢、囊里也烂」方向不变）。若 `MatterTests` 用 `Comp.Fat` 当肉的断言因速率变化过不了：把其 `Meat` 帮手改成 `(Comp.Protein, 5·(1−wet)·0.85), (Comp.Fat, 5·(1−wet)·0.15), (Comp.Water, 5·wet)`，断言里 `C[Fat]` 改读 `Org(t)`（有机物总量），不改断言方向。
- [ ] **Step 6:** `git add Tests/BodyPhysTests.cs; git commit -am "身体1-2: 腐烂按温度/含水/成分校准（每天速率）"`

---

### 任务 3：营养两账——能量 + 蛋白（测试 1）

**Files:** Modify `Core/Rules/Matter.cs`, `Core/Life/Species.cs`, `Core/Life/Beast.cs`, `Core/Will/Plan.cs`, `Core/Body/Body.cs`, `Core/Body/BodyRules.Life.cs`, `Core/Body/BodyRules.Qi.cs`, `Core/Act/Stamina.cs`, `Tests/LearnTH.cs`, `Tests/BodyPhysTests.cs`

- [ ] **Step 1: 失败测试**（加进 `Register`）

```csharp
T.Case("身体物理·1 只吃谷的孕妇缺蛋白；只吃瘦肉能量不足；混合都够", () =>
{
    var w = BTH.W; var bs = new Bodies();
    // 按「看上去能吃多少」（Digestible）吃到月需的 1.25 倍；foods 轮着吃
    void Feed(Body b, Func<Thing>[] foods)
    {
        float want = 1.25f * BodyRules.Need(b) / foods.Length;
        foreach (var mk in foods) { var f = mk(); float per = f.Digestible / f.Mass; BodyRules.Eat(b, f, want / per, w); w.Matter.Remove(f); }
    }
    Body Make(bool female) { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Female = female; b.Reserve = 0; b.ProtRes = 0; return b; }
    var mom = Make(true); mom.PregnantAt = w.Tick; mom.PregFather = 0;   // 怀着（只看蛋白账，不等生）
    var lean = Make(false); var mix = Make(false);
    for (int k = 0; k < 3; k++)
    {
        Feed(mom, new Func<Thing>[] { () => Grain(w, mom, 1) });
        Feed(lean, new Func<Thing>[] { () => Meat(w, lean, 1) });
        Feed(mix, new Func<Thing>[] { () => Grain(w, mix, 1), () => Meat(w, mix, 1) });
        foreach (var b in new[] { mom, lean, mix }) BodyRules.Metabolize(b, w);
    }
    Console.WriteLine($"      孕妇 蛋白亏 {mom.ProtDef:F2} 能量亏 {mom.Deficit:F2}；瘦肉 能量亏 {lean.Deficit:F2} 蛋白亏 {lean.ProtDef:F2} 排掉 {lean.ProtWaste:F2}；混合 {mix.Deficit:F2}/{mix.ProtDef:F2}");
    T.True(mom.ProtDef > 0.3f, "只吃谷的孕妇缺蛋白");
    T.True(mom.Deficit <= 0, "她能量够");
    T.True(lean.Deficit > 0, "只吃瘦肉能量不足（兔饥饿）");
    T.True(lean.ProtDef <= 0 && lean.ProtWaste > 0, "瘦肉蛋白有余，多的排掉");
    T.True(mix.Deficit <= 0 && mix.ProtDef <= 0, "混合都够");
    // 缺蛋白的孩子长不好、伤好得慢
    var kid = Make(false); kid.Age = 8; kid.ProtDef = BodyRules.ProtNeed(kid); BodyRules.Metabolize(kid, w);
    T.True(kid.Stunt > 0, "缺蛋白的孩子发育差");
});
```

- [ ] **Step 2:** `only=身体物理·1` → 编译失败。

- [ ] **Step 3: 物质侧**（`Matter.cs`）

```csharp
public const float FatK = 2.2f;   // 每 kg 脂的能量折糖当量：37 / 17 MJ/kg
// Comps 里
// Thing：
public float Starch => C[2] * (0.5f + 0.5f * Cook);                       // 生淀粉只化一半
public float Protein => C[8] * (0.9f + 0.1f * Cook);                      // 生肉蛋白约 90 % 可消化
public float FatE => Comps.FatK * C[3] * (0.9f + 0.1f * Cook);
public float Digestible => Starch + FatE + Protein;                       // 看上去能吃多少（总能，含蛋白；糖当量 kg）
```

- [ ] **Step 4: 物种配比**（`Species.cs`；两者之和 = 旧 `Fat`，故 `EnergyOf`/亲近不变）
  - 鱼 `Fat = 0.2f, Protein = 0.6f`；兔 `Fat = 0.06f, Protein = 0.65f`（野兔很瘦）；鹿 `Fat = 0.15f, Protein = 0.56f`；狼 `Fat = 0.2f, Protein = 0.51f`；熊 `Fat = 0.35f, Protein = 0.36f`；草 `Fat = 0.03f`、`Protein = 0`（植株蛋白并在纤维/糖里，食草兽本组不记蛋白）；野谷 `EdProtein = 0.12f`。
  - `EnergyOf`：`float pr = seed ? 0 : prey.Protein; return fi*DigFiber + su*DigSugar + fa*DigFat + pr*DigProtein;`（`seed` 时把 `EdProtein` 并进 `su`，即 `su = 1 − EdFiber`，不变）。
  - `Beast.Corpse`：`Make(..., (Comp.Fat, dry*sp.Fat), (Comp.Protein, dry*sp.Protein), (Comp.Water, water))`。
  - `Plan.cs:101`：`+ ps.Protein * w.Edible(Comp.Protein)`。
  - `Value.Edible` 人：`c == Sugar || c == Protein ? 1 : c == Fat ? Comps.FatK : 0`；`DigOf` 人仍用 `t.Digestible`。

- [ ] **Step 5: 身体侧**（`Body.cs` 加；`BodyRules.Life.cs` 改）

```csharp
// ---------- 蛋白（身体第 1 组） ----------
public float EatenPro, ProtRes, ProtDef, Stunt, FetusLack;   // 本月吃进的蛋白 kg；可动用储备；累计亏；发育差 0..1；胎里亏
public float ProtUsed, ProtBurned, ProtWaste;                // 累计账：长身体/补损、折能、排掉
public float[] Ate = new float[Comps.N];                     // 累计吞下的各成分 kg（守恒对账）
```

```csharp
// 蛋白：0.8 g/kg/天（WHO/FAO 2007）≈ 1.44 kg/月；怀孕、喂奶各 +25 g/天；有伤 +0.5 g/kg/天
public const float ProtAdult = 1.44f, ProtPreg = 0.75f, ProtLact = 0.75f, ProtWound = 0.9f, ProtResMonths = 1;
public const float ProtEnergyMax = 0.35f;   // 蛋白折能 ≤ 当月能量需的 35 %（肝合成尿素上限）
public const float StuntK = 0.1f;
public static float ProtNeedOf(float age) => ProtAdult * (age < 2 ? 0.3f : age < 16 ? 0.7f : 1);
public static float ProtNeed(Body b)
{
    if (b.Species >= 0 || b.Bigu) return 0;   // 动物本组不记蛋白
    float n = ProtNeedOf(b.Age) * (1 - SelfSustain(b));
    if (b.PregnantAt >= 0) n += ProtPreg;
    if (b.LactUntil >= 0 && b.Female && b.LactUntil >= b.BornTick) n += 0;   // 喂奶的加在 Nurse 里（按实际出奶）
    if (b.Wound + b.Bruise > 0) n += ProtWound;   // 字段在任务 6 加；本任务先在 Body 里声明 Wound、Bruise（=0）
    return n;
}
```
（`Wound`、`Bruise` 本任务先作为 `float` 字段声明于 `Body.cs`「伤」段，任务 6 才写入。）

`Into` 改为：

```csharp
float r = kg / m; var q = new float[5];
for (int e = 0; e < 5; e++) { q[e] = f.Qi[e] * r; f.Qi[e] -= q[e]; }
float ne = (f.Starch + f.FatE) * r, pro = f.Protein * r, water = f.C[0] * r;
for (int k = 0; k < Comps.N; k++) { to.Ate[k] += f.C[k] * r; f.C[k] *= 1 - r; }   // 吃下去的物质离开世界账
...（清空、Ingest 照旧）
to.Eaten += ne; to.EatenPro += pro;
Hydrate(to, water, w);   // 任务 4 实现；本任务先写成 private static void Hydrate(Body b, float kg, WorldField w) { if (w?.Water != null) w.Water.Sea += kg / 1000; }
```
（**注意**：旧代码食物里的水「离开世界账」；现改为归海——水守恒反而更好。若某旧测试对水总量断言因此变化，按新口径更新对账式。）

`Nurse`：`b.Eaten += kg; w.Eaten -= kg;` 后加 `float p = 0.07f * kg; b.EatenPro += p; w.EatenPro -= p;   // 人奶约 7 % 能量来自蛋白`。

`Metabolize` 开头换成：

```csharp
public static void Metabolize(Body b, WorldField w)
{
    float need = Need(b) + b.Worked;
    float pe = ProteinMonth(b, need);   // 蛋白账：先满足需要、还亏、补储备，余下折能（人封顶）
    float net = b.Eaten + pe - need;
    b.Eaten = 0; b.EatenPro = 0; b.Gulped = 0; b.Worked = 0;
    ...（其余照旧）
}
static float ProteinMonth(Body b, float need)
{
    float pn = ProtNeed(b), avail = b.EatenPro, burn, used, waste = 0;
    if (pn <= 0) { burn = avail; b.ProtBurned += burn; return burn; }   // 动物/辟谷：全折能
    if (avail >= pn)
    {
        float rest = avail - pn; used = pn;
        float pay = Math.Min(b.ProtDef, rest); b.ProtDef -= pay; rest -= pay; used += pay;
        float store = Math.Clamp(ProtResMonths * pn - b.ProtRes, 0, rest); b.ProtRes += store; rest -= store;
        burn = Math.Min(rest, ProtEnergyMax * need); waste = rest - burn;
    }
    else
    {
        float lack = pn - avail, take = Math.Min(b.ProtRes, lack);
        b.ProtRes -= take; b.ProtDef += lack - take; used = avail + take; burn = 0;
    }
    b.ProtUsed += used; b.ProtBurned += burn; b.ProtWaste += waste;
    if (b.ProtDef > 0)
    {
        if (b.Age < 16) b.Stunt = Math.Min(1, b.Stunt + StuntK * b.ProtDef / pn);
        if (b.PregnantAt >= 0) b.FetusLack += b.ProtDef / pn;
    }
    return burn;
}
```
（账：`ΔProtUsed + ΔProtBurned + ΔProtWaste + ΔProtRes = EatenPro`，其中 `ProtUsed` 含从储备拿的那份、`ΔProtRes` 为负——守恒测试按此式。）

`Gestate`：`c.Stunt = Math.Min(1, 0.1f * w.FetusLack); w.FetusLack = 0;`。`Born`（`BodyRules.Qi.cs`）末尾：`b.ProtRes = ProtResMonths * ProtNeed(b);`。`Stamina.Fmax` 乘 `(1 - 0.3f * b.Stunt)`。

- [ ] **Step 6: LearnTH 搭架**（`Tests/LearnTH.cs`）

```csharp
public Thing Give(Body b, float dig)
{
    var old = _made.FirstOrDefault(x => x.Holder == b.Id && x.At == Where.Body && x.Mass > 1e-4f);
    // 熟的干粮：糖 0.8 + 蛋白 0.2（干物比），含水 10 %（晒干的不烂；生淀粉只化一半，故熟的）
    var t = W.Matter.Make((int)b.X, (int)b.Y, (Comp.Sugar, 0.8f), (Comp.Protein, 0.2f), (Comp.Water, 0.1f)); t.At = Where.Body; t.Holder = b.Id; t.Cook = 1;
    float k = dig / t.Digestible; for (int c = 0; c < t.C.Length; c++) t.C[c] *= k;
    if (old == null) { _made.Add(t); return t; }
    for (int c = 0; c < t.C.Length; c++) old.C[c] += t.C[c];
    W.Matter.Remove(t); return old;
}
```
`Eat` 里 `float lack = need - to.Eaten` → `need - (to.Eaten + to.EatenPro)`。

- [ ] **Step 7: 旧测试换配比**：`WillTests.cs:196` `Value = (int)Comp.Fat` → `(int)Comp.Protein`；`:217` `Comp.Fat` 的地上食物 → `Comp.Protein`；`:232` `Food(w, other, Comp.Fat, 1.5f)` → `Meat(w, other, 1.5f)`；`SenseTests.cs:78,97` 尸体 `(Comp.Fat, 8)` → `(Comp.Fat, 2), (Comp.Protein, 6)`。（3b·7 交易测试留到任务 7。）

- [ ] **Step 8:** build；`only=身体物理·1` 过；再跑 `only=决策`、`only=学`、`only=生态`（或 `only=Biota` 对应用例名片段）、`only=身体`。若 3c 多代断言跑不稳：只调搭架 `Yield` 常数（同 3c 计划第 13 条），不改 Core。
- [ ] **Step 9:** `git commit -am "身体1-3: 营养两账（能量+蛋白），兔饥饿，物种配比拆脂/蛋白"`

---

### 任务 4：秒级生理骨架 + 渴与喝（测试 3）

**Files:** Create `Core/Body/BodyRules.Physio.cs`; Modify `Core/Body/Body.cs`, `BodyRules.Life.cs`（删临时 `Hydrate`）, `Core/Act/Stamina.cs`, `Clock.cs`, `Verbs.cs`, `Act.cs`; Test `Tests/BodyPhysTests.cs`

- [ ] **Step 1: 失败测试**

```csharp
T.Case("身体物理·3 不喝几天死；喝就不死；出汗多喝得多", () =>
{
    var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w);
    Body Mk() { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 20, Wind = 1 }; return b; }
    const double Day = 86400;
    // 不喝：按天推，记死在第几天
    var dry = Mk(); int died = -1;
    for (int d = 1; d <= 8 && dry.Alive; d++) { Stamina.Idle(dry, Day); BodyRules.Flush(dry, w); if (!dry.Alive) died = d; }
    Console.WriteLine($"      不喝第 {died} 天死（{dry.Cause}）");
    T.True(died >= 3 && died <= 5 && dry.Cause == "thirst", "不喝三到五天渴死");
    // 喝：每天从葫芦里喝够
    var ok = Mk(); var gourd = w.Matter.Make(305, 305, (Comp.Water, 40)); gourd.At = Where.Body; gourd.Holder = ok.Id;
    for (int d = 0; d < 10; d++) { Stamina.Idle(ok, Day); BodyRules.Drink(ok, gourd, 5, w); BodyRules.Flush(ok, w); }
    T.True(ok.Alive && ok.WaterLack < 0.5f, "喝就不死");
    // 出汗多：重活两小时 vs 歇两小时（25 °C），丢的水更多
    var a = Mk(); var c = Mk(); a.Env.Ta = c.Env.Ta = 25;
    Stamina.Work(a, 150, 7200); Stamina.Idle(c, 7200);
    Console.WriteLine($"      两小时：重活缺水 {a.WaterLack:F2} kg、歇着 {c.WaterLack:F2} kg");
    T.True(a.WaterLack > c.WaterLack + 0.5f, "出汗多喝得多");
    // 水边能喝：所在大格地表水够多
    int river = Enumerable.Range(0, w.Water.Surf.Length).First(i => w.Water.Surf[i] > 50 && w.Terrain.Height[i] > 0);
    var r = Mk(); r.X = river % WorldField.GW + 0.5f; r.Y = river / WorldField.GW + 0.5f; r.WaterLack = 2;
    r.Env = BodyRules.EnvOf(r, w);
    T.True(r.Env.Water, "河边有能喝的水");
    double before = w.Water.TotalVolume();
    T.True(BodyRules.Drink(r, null, 2, w) > 1.9f, "河边喝到");
    T.Near(before - 0.002, w.Water.TotalVolume(), 1e-6, "喝的水从地表水来");
    w.Matter.Remove(gourd);
});
```

- [ ] **Step 2:** 跑 → 编译失败。

- [ ] **Step 3: `Body.cs` 加**

```csharp
// ---------- 秒级生理（身体第 1 组）：环境、体温、含水、伤 ----------
public Env Env;                                   // 所处环境（Clock 算；On = false 不推进）
public float Tc = 37;                             // 核心体温 °C
public float WaterLack, WaterOut;                 // 缺的水 kg；待归海的失水 kg（Flush 结清）
public float Drank;                               // 累计喝下 kg（对账）
public double HeatMade, HeatLost, HeatFire;       // 热账 J：产热、散失（含出汗）、受火
public float Wound, Bruise, Bleed, Bled, BloodOut, BledOut;   // 切口 kg、挫伤、出血率 kg/s、已失血 kg、待落地 kg、累计落地 kg
public string Doom;                               // 秒级过程判下的死因（Flush 执行）
```

- [ ] **Step 4: `Core/Body/BodyRules.Physio.cs`**

```csharp
// 身体规则 · 秒级生理：体温（产热、散热、衣、屋、火、汗、抖）、失水与喝、出血。
//   只在 Stamina.Work 里推进（一切时间都经它）；环境由 Clock 用 EnvOf 算好放 Body.Env。每小步发抖/出汗定住，其余线性 → 指数精确解
using System;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public struct Env { public bool On, Water; public float Ta, Wind, Rclo, Fire; }   // 气温 °C、风 m/s、衣热阻 m²K/W、受火 W；脚下能喝

    public static partial class BodyRules
    {
        public const float BodyCp = 3500, BasalW = 1.2f, Rtissue = 0.08f, WindBase = 3;   // J/kg/K；W/kg（BMR≈1500 kcal/天）；m²K/W；m/s
        public const float ShiverMax = 4, SweatPerDeg = 0.5f / 3600, SweatMax = 1.5f / 3600, Latent = 2.4e6f;   // ×基础；kg/s/°C；kg/s；J/kg
        public const float WaterBasal = 2.0f / 60 / 86400;   // kg/(kg·s)：呼吸、尿、皮肤约 2 L/天/60 kg（IOM）
        public const float LackWeak = 0.05f, LackDie = 0.12f, DrinkSlack = 0.01f, RiverM3 = 10;   // 失水 / 体重；河湖泉 m³
        public const float Frostbite = 35, ColdDeath = 28, HeatDeath = 42;
        public const float BloodK = 0.07f, BleedDie = 0.4f, ClotTau = 600;   // 血量 / 体重；失血致死比（IV 级）；凝血 s
        public const float Sigma = 5.67e-8f, FlameK = 4, FaceArea = 0.5f;
        const float Step = 300;

        public static float Area(float mass) => 0.11f * MathF.Pow(mass, 2f / 3);   // DuBois：60 kg ≈ 1.7 m²
        public static float BloodVol(Body b) => BloodK * b.Mass;

        // 衣：厚度 = 体积 ×（散料蓬松）/ 体表；干皮毛 k≈0.04 W/mK，湿了大打折扣
        public static float Insul(Thing t, float area)
        {
            float thick = t.Volume * (1 + 9 * (1 - t.Block)) / area, k = 0.04f + 0.5f * Math.Max(0, t.Moisture - 0.15f);
            return thick / k;
        }
        // 火的辐射：火焰面积约柴的 FlameK 倍，向四周均匀，身体迎火面 FaceArea
        public static float Radiant(Thing t, float d, float ta)
        {
            if (!t.Burning || d > 10) return 0;
            d = Math.Max(0.5f, d);
            float tk = t.Temp + 273, ak = ta + 273, P = Sigma * FlameK * MathF.Pow(Math.Max(1e-6f, t.Volume), 2f / 3) * (tk * tk * tk * tk - ak * ak * ak * ak);
            return Math.Max(0, P) / (4 * MathF.PI * d * d) * FaceArea;
        }

        public static Env EnvOf(Body b, WorldField w)
        {
            var e = new Env { On = b.Alive && b.Species < 0 && w?.Climate != null };
            if (!e.On) return e;
            int big = b.Cell, mo = w.Month;
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            int room = w.Shape != null ? w.Shape.RoomAt(fx, fy) : 0;
            float rt = room > 0 ? w.Shape.RoomTemp(room) : float.NaN;
            e.Ta = !float.IsNaN(rt) ? rt : w.Climate.Temp(big, mo, w.Anomaly != null ? w.Anomaly[big] : 0);
            e.Wind = room > 0 ? 0.1f : WindBase * w.Climate.WindSpeed(big, mo);   // 屋顶墙挡风
            float A = Area(b.Mass), mx = Mx(b), my = My(b);
            if (w.Matter != null) foreach (var t in w.Matter.All)
            {
                if (t.At == Where.Body && t.Holder == b.Id) { if (t.Worn) e.Rclo += Insul(t, A); }
                else if (t.Burning) { var (x, y) = w.Matter.Pos(t); e.Fire += Radiant(t, MathF.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), e.Ta); }
            }
            e.Water = w.Water != null && w.Water.Surf[big] >= RiverM3;
            return e;
        }

        // 推进 dt 秒；P = 机械功率 W（做功热 = P·(1/η − 1)）
        public static void Physio(Body b, float P, double dt)
        {
            if (!b.Env.On || !b.Alive || b.Species >= 0) return;
            var e = b.Env; float M = b.Mass, C = BodyCp * M, basal = BasalW * M;
            float G = Area(M) / (Rtissue + e.Rclo + 1 / (7.7f + 8.3f * MathF.Sqrt(Math.Max(0, e.Wind))));   // W/K
            float work = P * (1 / Xianxia.Act.Stamina.Eta - 1);
            for (double left = dt; left > 0 && b.Doom == null; left -= Step)
            {
                float h = (float)Math.Min(Step, left);
                float shiv = basal * Math.Clamp(3 * (36.8f - b.Tc), 0, ShiverMax);
                float sweat = Math.Clamp(SweatPerDeg * (b.Tc - 37), 0, SweatMax) * (b.WaterLack > LackWeak * M ? 0.5f : 1);
                float qin = basal + work + shiv + e.Fire - sweat * Latent;
                float teq = e.Ta + qin / G, t1 = teq + (b.Tc - teq) * MathF.Exp(-G * h / C);
                b.HeatMade += (basal + work + shiv) * h; b.HeatFire += e.Fire * h;
                b.HeatLost += qin * h - C * (t1 - b.Tc) + sweat * Latent * h;   // 散失 = 收入 − 存下（含出汗蒸发）
                b.Tc = t1;
                b.Worked += shiv * h / Xianxia.Act.Stamina.JPerKg;   // 发抖直接耗能（不经肌肉效率）
                float lost = (WaterBasal * M + sweat) * h; b.WaterLack += lost; b.WaterOut += lost;
                BleedFor(b, h);
                if (b.WaterLack >= LackDie * M) b.Doom = "thirst";
                else if (b.Tc <= ColdDeath) b.Doom = "cold";
                else if (b.Tc >= HeatDeath) b.Doom = "heat";
                else if (b.Bled >= BleedDie * BloodVol(b)) b.Doom = "bleed";
            }
        }
        static void BleedFor(Body b, float h) { }   // 任务 6 实现

        // 结清：失水归海、血落地、判死
        public static void Flush(Body b, WorldField w)
        {
            if (b.WaterOut > 0 && w?.Water != null) { w.Water.Sea += b.WaterOut / 1000; b.WaterOut = 0; }
            FlushBlood(b, w);
            if (b.Doom != null && b.Alive) { var d = b.Doom; b.Doom = null; Die(b, w, d); }
        }
        static void FlushBlood(Body b, WorldField w) { }   // 任务 6 实现

        // 进身体的水：先补缺，多的尿走归海
        static void Hydrate(Body b, float kg, WorldField w)
        {
            if (kg <= 0) return;
            float use = b.Species < 0 ? Math.Min(kg, b.WaterLack) : 0; b.WaterLack -= use;
            if (kg - use > 0 && w?.Water != null) w.Water.Sea += (kg - use) / 1000;
        }
        // 喝：手里盛水的东西，或水边（所在大格地表水够多）。返回喝下 kg
        public static float Drink(Body b, Thing src, float kg, WorldField w)
        {
            if (!b.Alive || kg <= 0) return 0;
            kg = Math.Min(kg, b.WaterLack + DrinkSlack * b.Mass);
            float take;
            if (src != null)
            {
                if (src.At != Where.Body || src.Holder != b.Id) return 0;
                take = Math.Min(kg, src.C[0]); src.C[0] -= take;
            }
            else
            {
                if (w?.Water == null || w.Water.Surf[b.Cell] < RiverM3) return 0;
                take = Math.Min(kg, w.Water.Surf[b.Cell] * 1000); w.Water.Surf[b.Cell] -= take / 1000;
            }
            b.Drank += take; Hydrate(b, take, w);
            return take;
        }
    }
}
```
删 `BodyRules.Life.cs` 里任务 3 的临时 `Hydrate`。`Weak(b)`：`b.Deficit > 0 || b.WaterLack > LackWeak * b.Mass ? 0.5f : 1`。

- [ ] **Step 5: 接线**
  - `Stamina.Work` 末尾：`BodyRules.Physio(b, P, dt);`
  - `Clock.Run` 开头 `foreach (var b in B.All) b.Env = BodyRules.EnvOf(b, W);`；循环里 `Verbs.Do` 之后：`b.Env = BodyRules.EnvOf(b, W); BodyRules.Flush(b, W);`；`Sync` 里 `Stamina.Idle` 后：`BodyRules.Flush(b, W);`。
  - `Act.cs`：`enum Verb` 末尾追加 `Wear, Doff`。
  - `Verbs.Once`：`case Verb.Eat: case Verb.Drink:` 拆开——`case Verb.Drink: if (b.Species < 0) BodyRules.Drink(b, a.Target, (float)(a.Sec / SwallowSecPerKg), w); else if (w?.Biota != null) Graze(b, w.Biota, a.Prey); break;`（动物的「喝」仍走原路，不改）。

- [ ] **Step 6:** build；`only=身体物理·3` 过；`only=动作`、`only=决策`、`only=身体` 过（`Clock` 里的人现在有体温和失水，但测试都只推进分钟级）。
- [ ] **Step 7:** `git add Core/Body/BodyRules.Physio.cs; git commit -am "身体1-4: 秒级生理骨架；含水、渴、喝"`

---

### 任务 5：冷暖——体温、衣、屋、火、汗、抖（测试 2）

**Files:** Modify `Core/Rules/Matter.cs`（`Thing.Worn`）、`Core/Act/Verbs.cs`、`Work.Force.cs`；Test `Tests/BodyPhysTests.cs`

- [ ] **Step 1: 失败测试**

```csharp
T.Case("身体物理·2 冬天不穿不火冻伤；皮衣、靠火不冻；重活发热出汗", () =>
{
    var w = BTH.W; long tk0 = w.Tick; w.Tick = tk0 - tk0 % 12;   // 正月
    var bs = new Bodies(); BodyRules.Bind(bs, w);
    int cell = Enumerable.Range(0, WorldField.GW * WorldField.GH).First(i => w.Terrain.Height[i] > 0 && w.Water.Surf[i] < 1 && w.Climate.Temp(i, 1, w.Anomaly != null ? w.Anomaly[i] : 0) is float t && t < -2 && t > -10);
    float cx = cell % WorldField.GW + 0.5f, cy = cell / WorldField.GW + 0.5f;
    Body Mk() => BTH.Person(bs, cx, cy, 25, BTH.None(), 0);
    double H6 = 6 * 3600;
    var naked = Mk(); naked.Env = BodyRules.EnvOf(naked, w);
    var furred = Mk(); var fur = w.Matter.Make(0, 0, (Comp.Protein, 2f), (Comp.Fat, 0.3f), (Comp.Water, 0.3f)); fur.Block = 0.2f; fur.At = Where.Body; fur.Holder = furred.Id; fur.Worn = true;
    furred.Env = BodyRules.EnvOf(furred, w);
    var byFire = Mk(); int fx = (int)(cx * Shape.N), fy = (int)(cy * Shape.N);
    var fire = w.Matter.Make(fx + 1, fy, (Comp.Fiber, 5f)); fire.Burning = true; fire.Temp = 800; byFire.X = (fx + 0.5f) / Shape.N - 0.05f; byFire.Y = (fy + 0.5f) / Shape.N;
    byFire.Env = BodyRules.EnvOf(byFire, w);
    Console.WriteLine($"      气温 {naked.Env.Ta:F1}°C 风 {naked.Env.Wind:F1}；皮衣热阻 {furred.Env.Rclo:F2}；火 {byFire.Env.Fire:F0} W");
    foreach (var b in new[] { naked, furred, byFire }) { Stamina.Idle(b, H6); BodyRules.Flush(b, w); }
    Console.WriteLine($"      六小时后体温：光身 {naked.Tc:F1}（{naked.Cause}），皮衣 {furred.Tc:F1}，靠火 {byFire.Tc:F1}");
    T.True(!naked.Alive || naked.Tc < BodyRules.Frostbite, "冬天不穿不靠火冻伤");
    T.True(furred.Alive && furred.Tc > BodyRules.Frostbite, "皮衣不冻");
    T.True(byFire.Alive && byFire.Tc > BodyRules.Frostbite, "靠火不冻");
    T.True(furred.Worked > 0, "冷了发抖多耗能");
    // 湿皮衣大打折扣
    fur.C[0] = 2f; T.True(BodyRules.Insul(fur, BodyRules.Area(60)) < 0.5f * furred.Env.Rclo, "湿衣保温大打折扣");
    // 屋里挡风：同处有屋时风降到 0.1（ShapeTests 已测屋的生成；此处只验 EnvOf 读屋）——若 BTH 世界无屋，跳过
    // 重活发热、出汗、丢水
    var hot = Mk(); hot.Env = new Env { On = true, Ta = 25, Wind = 1 }; var idle = Mk(); idle.Env = hot.Env;
    Stamina.Work(hot, 150, 7200); Stamina.Idle(idle, 7200);
    T.True(hot.Tc > 37.3f && hot.Tc > idle.Tc, $"重活发热：{hot.Tc:F2}");
    T.True(hot.WaterLack > idle.WaterLack + 0.5f, "出汗丢水");
    // 穿 / 脱是动作
    var c = new Clock(w, bs); var dresser = Mk(); var coat = w.Matter.Make(0, 0, (Comp.Protein, 2f)); coat.At = Where.Body; coat.Holder = dresser.Id;
    dresser.Queue.Add(new Act { Verb = Verb.Wear, Target = coat, Sec = 30 }); c.RunFine(60);
    T.True(coat.Worn && dresser.Env.Rclo > 0, "穿上");
    dresser.Queue.Add(new Act { Verb = Verb.Give, Target = coat, Other = furred, Sec = 2 }); c.RunFine(120);
    T.True(!coat.Worn, "给人即脱");
    foreach (var t in new[] { fur, fire, coat }) w.Matter.Remove(t);
    w.Tick = tk0;
});
```

- [ ] **Step 2:** 跑 → 失败。

- [ ] **Step 3: 实现**
  - `Thing`：`public bool Worn;   // 在身上时：穿着（保温）；换手、放下即脱`。
  - `Verbs.Once`：`Take/Put/Give/Place` 分支开头 `a.Target.Worn = false;`；加

```csharp
case Verb.Wear: case Verb.Doff:
    if (a.Target == null || a.Target.At != Where.Body || a.Target.Holder != b.Id) break;
    a.Target.Worn = a.Verb == Verb.Wear; a.Target.Stowed = false; J = a.Target.Mass * G * Lift;
    if (loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 25 + db, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = a.Target.Id, Prop = "Worn", To = a.Target.Worn ? 1 : 0 } });
    break;
```
  - `Work.Pull` 夺手成功处 `t.Worn = false;`。
  - 体温物理已在任务 4 的 `Physio` 里；本任务若测试数值不过，只在第 7 条所列常数的文献范围内调（组织热阻 0.03–0.1、`FlameK` 2–6），并把实测打印值写进本计划第 7 条。

- [ ] **Step 4:** build；`only=身体物理·2` 过；`only=身体物理`、`only=动作` 过。
- [ ] **Step 5:** `git commit -am "身体1-5: 冷暖（体温、衣、屋、火、汗、抖），穿脱动作"`

---

### 任务 6：打人的伤害——切口、挫伤、失血、愈合（测试 4）

**Files:** Create `Core/Act/Work.Hit.cs`; Modify `Core/Act/Verbs.cs`（`Apply`）、`Stamina.cs`（`Hurt`）、`Core/Body/BodyRules.Physio.cs`、`BodyRules.Life.cs`（`Month`）；Test

- [ ] **Step 1: 失败测试**

```csharp
T.Case("身体物理·4 石片划口流血、钝石挫伤；伤慢慢好，蛋白够的好得快；失血过多死", () =>
{
    var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w); var c = new Clock(w, bs);
    Body Mk() { var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 20, Wind = 1 }; return b; }
    var hitter = Mk();
    var flake = w.Matter.Make(0, 0, (Comp.Mineral, 0.2f)); flake.Block = 1; flake.Edge = 1e-5f;   // 锋利
    var rock = w.Matter.Make(0, 0, (Comp.Mineral, 1f)); rock.Block = 1;                            // 钝
    var cut = Mk(); var bruised = Mk();
    Work.Hit(hitter, flake, cut, new Push { Mode = Mode.Strike, N = 600 }, w, c);
    Work.Hit(hitter, rock, bruised, new Push { Mode = Mode.Strike, N = 600 }, w, c);
    Console.WriteLine($"      石片：切口 {cut.Wound * 1000:F1} g 出血率 {cut.Bleed * 1000:F2} g/s；钝石：挫伤 {bruised.Bruise:F2} 切口 {bruised.Wound:F4}");
    T.True(cut.Wound > 0 && cut.Bleed > 0, "石片划口流血");
    T.True(bruised.Bruise > 0 && bruised.Wound == 0, "钝石挫伤不出血");
    int things0 = w.Matter.All.Count;
    Stamina.Idle(cut, 3600); BodyRules.Flush(cut, w);
    T.True(cut.Bled > 0 && cut.Bleed < 0.01f * cut.Bled, "流了血、凝住了");
    T.True(w.Matter.All.Count == things0 + 1, "血落在地上");
    T.True(Stamina.Fmax(bruised) < Stamina.Fmax(Mk()), "伤了力气小");
    // 养伤：蛋白够的好得快
    var fed = Mk(); var starved = Mk(); fed.Wound = starved.Wound = 0.01f; starved.ProtRes = 0; starved.ProtDef = 2;
    for (int m = 0; m < 2; m++) foreach (var b in new[] { fed, starved }) { b.Eaten = BodyRules.Need(b); if (b == fed) b.EatenPro = BodyRules.ProtNeed(b) + 1; BodyRules.HealBody(b); BodyRules.Metabolize(b, w); }
    Console.WriteLine($"      两月后切口：蛋白够 {fed.Wound * 1000:F2} g、缺 {starved.Wound * 1000:F2} g");
    T.True(fed.Wound < starved.Wound, "蛋白够的好得快");
    T.True(starved.Wound < 0.01f, "缺也慢慢好");
    // 失血过多死：连划十几下
    var victim = Mk();
    for (int k = 0; k < 20 && victim.Alive; k++) { Work.Hit(hitter, flake, victim, new Push { Mode = Mode.Strike, N = 600 }, w, c); Stamina.Idle(victim, 30); BodyRules.Flush(victim, w); hitter.Fatigue = 0; }
    Stamina.Idle(victim, 3600); BodyRules.Flush(victim, w);
    Console.WriteLine($"      连划：失血 {victim.Bled:F2} kg / 血量 {BodyRules.BloodVol(victim):F2}，{(victim.Alive ? "活" : victim.Cause)}");
    T.True(!victim.Alive && victim.Cause == "bleed", "失血过多死");
    foreach (var t in w.Matter.All.Where(t => t.C[(int)Comp.Protein] > 0 && t.C[0] > 3 * t.C[(int)Comp.Protein] && t.At == Where.Ground).ToList()) w.Matter.Remove(t);
    w.Matter.Remove(flake); w.Matter.Remove(rock);
});
```

- [ ] **Step 2:** 跑 → 失败。

- [ ] **Step 3: `Core/Act/Work.Hit.cs`**

```csharp
// 击身体：同 Strike 的压强判据，对象是只读的「皮肉」。锋利（压强过皮肉强度）→ 切口出血；钝 → 挫伤；峰值力过骨 → 骨折
using System;
using Xianxia.Body;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Work
    {
        public const float BleedK = 0.09f;      // 出血率 kg/s 每 kg 切口组织（一刀约失 0.2 kg）
        public const float BruiseJ = 200;       // 每 200 J 落到实处 = 1 份挫伤
        public const float BoneN = 3000;        // 骨折峰值力 N（长骨约 3–4 kN）
        static readonly Thing Flesh = MakeFlesh();
        static Thing MakeFlesh() { var t = new Thing { Block = 1 }; t.C[(int)Comp.Protein] = 0.25f; t.C[(int)Comp.Fat] = 0.05f; t.C[0] = 0.7f; return t; }

        public static void Hit(B b, Thing tool, B target, Push p, WorldField w, Clock c, int loud = 1)
        {
            if (target == null || !target.Alive) return;
            double now = c?.Now ?? 0;
            float n = Math.Min(p.N, Stamina.Fmax(b)), aim = Stamina.Aim(b, Skill.Of(b, tool, Mode.Strike, Flesh, now));
            float E = n * Swing;
            Stamina.Spend(b, E * Skill.Save(b, tool, Mode.Strike, Flesh, now), c);
            Skill.Use(b, tool, Mode.Strike, Flesh, 1, now);
            Emit(b, w, p, loud, 50 + 10 * MathF.Log10(Math.Max(1, E)));
            float pr = n * ImpactK / (tool ?? Hand).Contact, sig = Flesh.Strength * 1e6f;
            if (pr > sig) { float kg = CutK * E * (1 - sig / pr) * aim; target.Wound += kg; target.Bleed += BleedK * kg; }
            else target.Bruise += E * aim / BruiseJ;
            if (n * ImpactK > BoneN) target.Bruise += 1;
        }
    }
}
```
`Verbs.Apply` 的 `Mode.Strike` 分支：

```csharp
if (a.Target == null)
{
    if (a.Other != null) { if (sec >= a.Sec) Work.Hit(b, a.Tool, a.Other, a.Push, w, c, loud); }
    else Stamina.Spend(b, Math.Min(a.Push.N, Stamina.Fmax(b)) * Work.Swing, c);
    return sec;
}
```

- [ ] **Step 4: 出血、愈合**（`BodyRules.Physio.cs` 替换两个空函数，并加）

```csharp
static void BleedFor(Body b, float h)
{
    if (b.Bleed <= 0) return;
    float k = MathF.Exp(-h / ClotTau), lost = b.Bleed * ClotTau * (1 - k);
    b.Bleed *= k; if (b.Bleed < 1e-7f) b.Bleed = 0;
    b.Bled += lost; b.BloodOut += lost;
    b.WaterLack += 0.8f * lost;                                   // 血里的水
    float p = 0.2f * lost, use = Math.Min(b.ProtRes, p); b.ProtRes -= use; b.ProtDef += p - use;   // 血里的蛋白
}
static void FlushBlood(Body b, WorldField w)
{
    if (b.BloodOut <= 1e-5f || w?.Matter == null) return;
    int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
    w.Matter.Make(fx, fy, (Comp.Water, 0.8f * b.BloodOut), (Comp.Protein, 0.2f * b.BloodOut));
    b.BledOut += b.BloodOut; b.BloodOut = 0;
}
// 每月：切口、挫伤愈合，回血；蛋白缺则慢
public static void HealBody(Body b)
{
    float pn = ProtNeed(b), hf = pn > 0 ? Math.Clamp(1 - b.ProtDef / pn, 0.3f, 1) : 1;
    b.Wound *= 1 - 0.8f * hf; if (b.Wound < 1e-6f) b.Wound = 0;
    b.Bruise *= 1 - 0.6f * hf; if (b.Bruise < 1e-3f) b.Bruise = 0;
    b.Bled = Math.Max(0, b.Bled - 0.04f * b.Mass * hf);
}
// 身上的伤折成与经脉伤同一量纲
public static float BodyHurt(Body b) => b.Bruise + 100 * b.Wound + 2 * b.Bled / Math.Max(1e-3f, BloodVol(b));
```
`BodyRules.Month`：`Heal(b);` 后加 `HealBody(b);`。`Stamina.Hurt`：`return 1 / (1 + s / BodyRules.HurtK + BodyRules.BodyHurt(b));`。

- [ ] **Step 5:** build；`only=身体物理·4` 过；`only=动作`、`only=决策`（抢、打的用例）过。若「失血过多死」20 下不够：只在 [0.05, 0.2] 内调 `BleedK`，并记实测。
- [ ] **Step 6:** `git add Core/Act/Work.Hit.cs; git commit -am "身体1-6: 击压作用于身体：切口、挫伤、失血、愈合"`

---

### 任务 7：`Vital`/`Value` 读新量；交易测试去掉 120 只兔（测试 6）

**Files:** Modify `Core/Will/Vital.cs`, `Value.cs`, `Will.Decide.cs`, `Others.cs`; `Tests/WillTests.cs`（3b·7）; `Tests/WillTH.cs`（`Man`）

- [ ] **Step 1: 改交易测试**（替换 `WillTests.cs` 的「决策·7」整段）

```csharp
T.Case("决策·7 兔主缺能量、谷主缺蛋白：提议交换被接受（交易出现）", () =>
{
    var w = BTH.W; var bs = new Bodies(); var ms = new Minds(); var ws = new Wills(ms, 3);
    var a = Man(bs, 30.5f, 30.5f, 25, 2); var b = Man(bs, 30.6f, 30.5f, 25, 2);
    b.Female = true; b.PregnantAt = w.Tick; b.ProtRes = 0;            // 怀着孩子：蛋白要得多
    // 兔主：几只瘦兔（能量封顶、两三天就烂）；谷主：一仓谷（能量够半年，蛋白只够三分之一）
    var rabbits = Enumerable.Range(0, 6).Select(_ => Meat(w, a, 1.5f)).ToList();
    var grain = Enumerable.Range(0, 20).Select(_ => Grain(w, b, 4f)).ToList();
    var ma = ms.Of(a); var mb = ms.Of(b); SeeBody(ma, b); SeeBody(mb, a);
    foreach (var t in grain) Saw(ma, t, M(b.X), M(b.Y));
    foreach (var t in rabbits) Saw(mb, t, M(a.X), M(a.Y));
    var wa = ws.Of(a); var wb = ws.Of(b); wa.Prep(Tk); wb.Prep(Tk);
    Console.WriteLine($"      兔主得一袋谷 {wa.GainAdd(wa.V0, wa.Stock, wa.LotOf(grain[0])):F4}、失一兔 {wa.Gain(wa.V0, wa.Stock.FindAll(x => x.Id != rabbits[0].Id), wa.Stock, 1):F4}；谷主得一兔 {wb.GainAdd(wb.V0, wb.Stock, wb.LotOf(rabbits[0])):F4}、失一袋 {wb.Gain(wb.V0, wb.Stock.FindAll(x => x.Id != grain[0].Id), wb.Stock, 6):F4}");
    var c = new Clock(w, bs);
    List<Percept> Sense(Body x)
    {
        var l = new List<Percept>();
        foreach (var o in bs.All) if (o != x && o.Queue.Count > 0 && o.Queue.Head.Verb == Verb.Speak && o.Queue.Head.Said != null)
            l.Add(new Percept { Tick = Tk, By = Channel.Sound, Who = o.Id, Said = o.Queue.Head.Said, SaidId = o.Queue.Head.GetHashCode(), SaidTick = Tk, Clarity = 20, Grade = Grade.Who });
        return l;
    }
    ws.Run(c, 600, 5, true, Sense);
    int ga = grain.Count(t => t.Holder == a.Id), rb = rabbits.Count(t => t.Holder == b.Id);
    Console.WriteLine($"      兔主得谷 {ga}，谷主得兔 {rb}");
    foreach (var t in rabbits.Concat(grain)) w.Matter.Remove(t);
    T.True(ga > 0, "兔主拿到谷");
    T.True(rb > 0, "谷主拿到兔");
});
```
（`new Minds()` 写错处以原测试为准：`new Minds()`。`wa.V0`、`wa.Stock` 是 `Speech.cs` 已在用的属性；若为非 public，打印行改用 `Vital.Of(a)`、`wa.MyStock()`。）
`WillTH.Man` 末尾加 `b.ProtRes = BodyRules.ProtResMonths * BodyRules.ProtNeed(b);`（`new Body` 不走 `Born`）。

- [ ] **Step 2:** `only=决策·7` → 失败（不交换或编译错）。

- [ ] **Step 3: `Vital.cs`**

```csharp
public float Pr, Pn, Wl, Tc, Bl, Bd;   // 蛋白储备−亏 kg、蛋白月需 kg、缺水/体重、体温、失血比、出血率 kg/s
public const float Hp = 0.2f;          // 缺蛋白：储备吃完后每月（营养不良致死率量级）
public const float Hnow = 30;          // 当下危象到致死边缘：每月（几天内）
public static Vital Of(B b)
{
    float h = 0; foreach (var x in b.XueHurt) h += x;
    float pn = BodyRules.ProtNeed(b);
    return new Vital { R = b.Reserve, N = NeedOf(b), H = h / BodyRules.HurtK + BodyRules.BodyHurt(b), F = Stamina.Fmax(b), A = b.Age, L = b.Life,
        Pr = b.ProtRes - b.ProtDef, Pn = pn, Wl = b.WaterLack / Math.Max(1, b.Mass), Tc = b.Tc, Bl = b.Bled / Math.Max(1e-3f, BodyRules.BloodVol(b)), Bd = b.Bleed / Math.Max(1e-3f, BodyRules.BloodVol(b)) };
}
public static float ProtLack(Vital v, float m) => v.Pn <= 0 ? 0 : Hp * Math.Max(0, m - v.Pr / v.Pn);
// 当下的危象（不外推：喝水、取暖的打算在第 3 组）：渴、冷、热、失血，每月率
public static float Now(Vital v)
{
    float thirst = Math.Max(0, (v.Wl - BodyRules.LackWeak) / (BodyRules.LackDie - BodyRules.LackWeak));
    float cold = v.Tc <= 0 ? 0 : Math.Max(0, (35.5f - v.Tc) / (35.5f - BodyRules.ColdDeath));
    float heat = Math.Max(0, (v.Tc - 39) / (BodyRules.HeatDeath - 39));
    float bleed = (v.Bl + v.Bd * BodyRules.ClotTau) / BodyRules.BleedDie;
    return Hnow * (thirst + cold + heat + bleed * bleed);
}
public static float Haz(Vital v, float m)
{
    float age = v.L > 0 && v.A >= v.L ? 10 : Ha * MathF.Exp((v.A - 30) / 10) * m;
    return Starve(v, m) + ProtLack(v, m) + Hh * v.H * m + age + v.Ext + Now(v) * m;
}
```
（`Tc` 默认 0 的 `Vital`（如 `Others.Seen` 造的）→ `cold` 判 `v.Tc <= 0` 为 0；`Seen` 里另设 `v.Tc = 37`。）

- [ ] **Step 4: `Value.cs`**

```csharp
public struct Lot { public float Kg, Keep, Pro; public int Id; }   // 总能 kg（含蛋白）、能放几个月、可消化蛋白 kg
public struct Use { public float E, P; }
public float ProOf(Thing t) => B.Species < 0 ? t.Protein : 0;
public Lot LotOf(Thing t) => new Lot { Kg = DigOf(t), Keep = KeepOf(t), Pro = ProOf(t), Id = t.Id };
public Lot LotOf(int id, int looks) { var t = Find(id); return t != null ? LotOf(t) : new Lot { Kg = 0.5f * Edible((Comp)looks), Keep = 1, Pro = B.Species < 0 && looks == (int)Comp.Protein ? 0.5f : 0, Id = id }; }

// 烂掉前吃得进的：先吃先烂的，每月吃 N；蛋白折能截到 ProtEnergyMax·N·m（人）
public static Use Usable(Vital v, List<Lot> lots, float m)
{
    if (lots.Count == 0) return default;
    var s = lots.ToArray(); Array.Sort(s, (a, b) => a.Keep.CompareTo(b.Keep));
    float e = 0, pro = 0, np = 0;
    foreach (var x in s)
    {
        float take = Math.Min(x.Kg, Math.Max(0, v.N * x.Keep - e)), f = x.Kg > 0 ? take / x.Kg : 0;
        e += take; pro += x.Pro * f; np += (x.Kg - x.Pro) * f;
    }
    float cap = v.Pn > 0 ? BodyRules.ProtEnergyMax * v.N * m : float.MaxValue;
    return new Use { E = np + Math.Min(e - np, cap), P = pro };
}
static float Hunger(Vital v, float m) => Vital.Starve(v, m) + Vital.ProtLack(v, m);
public float Gain(Vital v, List<Lot> before, List<Lot> after, float keep)
{
    float m = Math.Clamp(keep, P.Horizon, P.MaxKeep);
    var ub = Usable(v, before, m); var ua = Usable(v, after, m);
    var vb = v; vb.R += ub.E; vb.Pr += ub.P; var va = v; va.R += ua.E; va.Pr += ua.P;
    return Hunger(vb, m) - Hunger(va, m);
}
public float Effort(Vital v, List<Lot> stock, float kg)
{
    var vb = v; vb.R += Usable(v, stock, P.MaxKeep).E; var va = vb; va.R -= kg;
    return Vital.Starve(va, P.MaxKeep) - Vital.Starve(vb, P.MaxKeep);
}
```
（旧 `Usable(float n, List<Lot>)` 删除；`Usable` 用到 `BodyRules`，`Value.cs` 加 `using Xianxia.Body;`。）

- [ ] **Step 5: `Will.Decide.cs:70-74`**

```csharp
var u = Usable(v, stock, P.Horizon); var ve = v; ve.R += u.E; ve.Pr += u.P; ve.Ext = StayThreat();
...
if (Vital.Starve(ve, P.MaxKeep) + Vital.ProtLack(ve, P.MaxKeep) > 0) ps.AddRange(Chain.Plans(this, Goal.Eat, depth, P.Cands, tick));
```
`Others.Seen` 人分支末尾：`v.Pn = BodyRules.ProtNeedOf(age); v.Pr = v.Pn;`；两分支都 `v.Tc = 37;`。

- [ ] **Step 6:** build；`only=决策·7` 过；然后 `only=决策`、`only=学`、`only=身体物理` 全过。若决策·7 不过：读打印的四个得失，按含糊处第 13 条处理并记录。
- [ ] **Step 7:** `git commit -am "身体1-7: Vital/Value 读蛋白、渴、冷、失血；交易测试用自然量"`

---

### 任务 8：守恒对账（测试 7）+ 3b/3c 回归（测试 6 余项）+ 全量

**Files:** Test `Tests/BodyPhysTests.cs`

- [ ] **Step 1: 测试**

```csharp
T.Case("身体物理·7 守恒：水、热、营养、质量对账", () =>
{
    var w = BTH.W; var bs = new Bodies(); BodyRules.Bind(bs, w);
    var b = BTH.Person(bs, 30.5f, 30.5f, 25, BTH.None(), 0); b.Env = new Env { On = true, Ta = 5, Wind = 2, Fire = 80 };
    var gourd = w.Matter.Make(305, 305, (Comp.Water, 10)); gourd.At = Where.Body; gourd.Holder = b.Id;
    var meat = Meat(w, b, 3); var grain = Grain(w, b, 3);
    double Water() => w.Water.TotalVolume() * 1000 + w.Matter.All.Sum(t => (double)t.C[0]) - bs.All.Sum(x => (double)x.WaterLack);
    double Mass() => w.Matter.All.Sum(t => (double)t.Mass);
    double w0 = Water(), m0 = Mass(), tc0 = b.Tc, h0 = 0;
    float pro0 = b.ProtRes;
    // 吃、喝、干活、被划一刀、歇
    BodyRules.Eat(b, meat, 2, w); BodyRules.Eat(b, grain, 2, w); BodyRules.Drink(b, gourd, 1, w);
    Stamina.Work(b, 100, 3600);
    b.Wound += 0.003f; b.Bleed += 0.09f * 0.003f;
    Stamina.Idle(b, 4 * 3600); BodyRules.Flush(b, w);
    // 水：海 + 地表 + 东西里的 − 身体缺的 = 常数
    T.Near(w0, Water(), Math.Max(1e-3, w0 * 1e-7), "水守恒");
    // 质量：东西少了的 = 吞下的 + 喝下的（来自东西）− 落地的血
    T.Near(m0 - Mass(), b.Ate.Sum() + b.Drank - b.BledOut, 1e-3, "质量守恒");
    // 热：产热 + 受火 − 散失 = 体热容 × Δ体温
    T.Near(b.HeatMade + b.HeatFire - b.HeatLost, BodyRules.BodyCp * b.Mass * (b.Tc - tc0), 1e-3 * Math.Abs(b.HeatMade), "热守恒");
    // 营养：本月蛋白去向 = 吃进的蛋白（含储备变化）
    float ate = b.EatenPro, res0 = b.ProtRes, u0 = b.ProtUsed, bu0 = b.ProtBurned, wa0 = b.ProtWaste;
    BodyRules.Metabolize(b, w);
    T.Near(ate, (b.ProtUsed - u0) + (b.ProtBurned - bu0) + (b.ProtWaste - wa0) + (b.ProtRes - res0), 1e-4, "蛋白守恒");
    T.True(b.Ate[(int)Comp.Protein] > 0 && b.Ate[(int)Comp.Sugar] > 0, "吃进的成分都记了账");
    foreach (var t in new[] { gourd, meat, grain }) w.Matter.Remove(t);
    foreach (var t in w.Matter.All.Where(t => t.At == Where.Ground && t.Fx == (int)(b.X * Shape.N) && t.Fy == (int)(b.Y * Shape.N) && t.C[(int)Comp.Protein] > 0).ToList()) w.Matter.Remove(t);
});
```
（`Bleed`/`ProtRes` 扣减：`BleedFor` 从 `ProtRes` 拿血里的蛋白，不进 `EatenPro`，故营养对账前后一致；若 `Metabolize` 期间 `ProtRes` 因出血先降，账式仍成立——出血发生在 `Metabolize` 之前。）

- [ ] **Step 2:** `only=身体物理·7`；不平则查：①`Into` 食物水是否走 `Hydrate`；②`Physio` 失水是否进 `WaterOut` 且 `Flush` 归海；③血水是否同时 `WaterLack += 0.8·lost`；④`HeatLost` 是否用化简式。修实现，不改断言。
- [ ] **Step 3: 测试 6 回归**：`bash Tests/run.sh only=决策`、`only=学`、`only=动作`、`only=身体`、`only=变化`，全过。
- [ ] **Step 4: 全量** `bash Tests/run.sh`，全过（计时用例在串行段）。
- [ ] **Step 5: 自查**：`grep -rn "120\b" Tests/WillTests.cs` 无 120 只兔；`grep -rn "c <= 3\|k <= 4" Core` 无残留；Core 里无 `Godot`/`UnityEngine`。
- [ ] **Step 6:** 把任务 5/6/7 中若有调过的常数与实测打印写回本计划「含糊处」对应条目；`git commit -am "身体1-8: 守恒对账；全量通过"`

---

## 自审（对照设计）

| 设计条目 | 任务 |
|---|---|
| §1 蛋白成分、配比、能量+蛋白最低量、长身体/养伤/怀孕/喂奶更高、缺蛋白后果、兔饥饿 | 1、3、6（养伤加量） |
| §2 核心体温、产热（基础+做功 75 %）、散热随温差风速、穿着/拿着、湿衣打折、屋挡风、火辐射、出汗丢水、发抖耗能、冻伤冻死中暑 | 4、5 |
| §3 含水、固定失水、出汗、水边/带水喝、食物含水、几天死 | 4 |
| §4 击压作用于身体、锋利切口出血、钝挫伤骨折、伤口失血、失血死、歇与蛋白愈合、不分部位、`XueHurt` 不动 | 6 |
| §5 腐烂 f(温度 Q10、含水、成分)，常温肉两三天、干肉谷一年、冬天久放 | 2 |
| §6 代码落点；已有测试按新营养改配比；去掉 120 只兔 | 1、3、7 |
| §7 测试 1–7 | 3、5、4、6、2、7+8、8 |

占位扫描：无 TBD。类型一致：`Env`/`EnvOf`/`Physio`/`Flush`/`Drink`/`HealBody`/`BodyHurt`/`ProtNeed`/`ProtNeedOf`/`ProtResMonths`/`ProtEnergyMax`/`RotFrac`/`KeepOfThing`/`Usable(v, lots, m)`/`Lot.Pro`/`Vital.ProtLack`/`Vital.Now` 在定义任务之后才被引用（`ProtNeed` 引用的 `Wound/Bruise` 字段在任务 3 先声明）。

---

## 实施记录（实测与偏差）

- **蛋白账改口径（任务 3）**：原计划「先满足需要，余下才折能」会把维持需要那份蛋白当成不供能，按「看上去能吃多少」吃饭的人每月短 2 kg 能量、多代搭架全饿死。物理上蛋白周转后终归氧化供能，故改为：最低需要只是对吃进量的约束；吃进的蛋白（还亏、补储备之外）全部氧化，人折能封顶 0.35·需，超出排掉。账：`EatenPro = Δ折能 + Δ排掉 + ΔProtRes + Δ补回`（字段 `ProtRebuilt` 取代 `ProtUsed`）。
- **婴儿蛋白需要**：×0.3 → ×0.19（≈9 g/天，IOM AI；人奶约 7 % 能量即够），否则吃奶的婴儿全都缺蛋白。
- **测试 1 实测**：孕妇只吃谷三月蛋白亏 1.34 kg、能量不亏；只吃瘦肉能量亏 12.6 kg、蛋白排掉 20 kg；混合 0/0。
- **测试 5 实测**：生肉 20 °C 一天烂 26 %、三天 59 %；干肉、干谷一年 0 %；−5 °C 一月 16 %。
- **决策·6（3b）**：地上食物原为湿糖（含水 70 %），腐烂改日速率后几天就烂、不值得说，改为半干块根（糖 2.4 + 水 0.6，约放一个半月）。只改配比，断言不变。
- **学习·7（3c）**：饥荒每 4 年 5 个月 → 4 个月（3c 计划允许调搭架自然产出）。实测活命权重占比：荒处 0.400/0.418/0.412，平常 0.401/0.393/0.395（2/3 过，余量小）。**后记**：测试隔离后在干净世界里只 1/3 过——原先靠前面用例留下的状态。诊断：天性只按比例起作用，饥荒不选活命权重；学习·7 已改测荒月喂亲人（荒处约 50% 对平常 16–28%）与种法荒淡丰复（约 39 → 0.3 → 36）。
- **水边（任务 4）**：`RiverM3` 10 → 0.5 m³。BTH 世界陆地格地表积水最多约 1.8 m³（河水按月流过，不积存），10 m³ 的门槛下没有一处能喝。
- **动作·细粗一致（3a）**：一个月不喝会渴死，所以每人带 150 kg 水、每天喝一次（`Drink` 200 s）；质量对账加上 `−Σ WaterLack`。
- **测试 2 实测**（正月 −2.6 °C，风 0.6 m/s）：光身六小时体温 31.6 °C；皮衣热阻 0.26，体温 36.4；1 m 外火辐射 490 W，体温 37.3。25 °C 重活两小时体温 38.1 °C、缺水 1.17 kg（歇着 0.17）。常数没调。
- **测试 4 实测**：一刀切口 1.7 g、出血率 0.16 g/s；连划 20 下失血 1.72 kg（血量 4.2 kg）致死。蛋白够的人两月后切口 0.40 g，缺的 5.78 g。`BleedK` 没调。
- **缺的基本量（任务 7）**：做法只记「持:Sugar」和到手多少 kg，不记到手的东西里有多少蛋白。蛋白进了风险以后，3c 的人宁可去抢有蛋白的东西，也不照做法种「只有糖」的庄稼（学习·3 早期照做次数从 12 掉到 1）。补上 `Recipe.GotPro`（到手蛋白的滑动平均，同 `Got`），`Watch/Tried/Result` 多一个 `pro` 参数，`Chain` 给出的 `Lot.Pro` 读它。搭架用 `Pop.ProFrac = 0.2`。
- **`Usable` 加预测期 m**：只算 m 内吃得进的部分；`Gain` 用 m（原式下一仓谷在第一个月就补足了蛋白，看不出缺）。`Will.Choose` 判紧急仍按 `MaxKeep`，与旧式一样；用 `Horizon` 会让多代种群从 78 人涨到 408 人，耗时 25 s。
- **`Hp`**：取 0.2/月（区间内试过 0.05、0.1、0.2；修完上一条后 0.2 下全过）。
- **交易测试（3b·7）**：一袋谷对兔主值 0.199，失一兔对他是 0；一兔对谷主值 0.022，失一袋对她是 0。谷 20 袋时她的能量也不够半年，所以 20 → 24 袋（96 kg）。双方的提议原本都已说出，但测试搭架的感知片长 5 s 大于说一句话的 3 s，有些话听不到；改片长为 2 s（`ws.Run(c, 600, 2, …)`）。结果兔主得谷 3、谷主得兔 3，没有堆量。
- **熟谷搭架仍需要**：见含糊处第 14 条。
