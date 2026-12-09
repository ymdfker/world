# 身体·第 3 组：意志补丁 实施计划

> 一个代理按序做完全部任务。设计：`docs/2026-12-10-will-patches-design.md`。

**目标：** 只补决策 / 记忆里缺的量（不加行为规则）：吃的值按「自己吃或给血亲」取大；喂奶、喂饭是「给」；婴儿哭是自己的决定（发声）；配对 = 提议 + 同意；做法记到手时的含水、放处温度与后来放了多久；看人失败要等过 2 倍学到的「动手→出结果」时长。删多代搭架的代喂、随机配对。

**流程（每任务）：** 写/改测试 → 实现 → `/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj` → `bash Tests/run.sh only=<片段>` → `git -c user.name=x -c user.email=x@local commit`。末了全量 `bash Tests/run.sh`。

## 定下的含糊处

1. **一份吃的值多少**：`Predict.Score` 里到手的 `p.Get` 改按 `KeepValue(lot)`（已有：`max(Wt0·自己 GainAdd, Wt1·亲缘·血亲 GainAdd)`），乘把握，放在权重外加。`Choose` 只在自己饿时倒推吃的 → 改为自己或记得的血亲（按 `Others.Seen`）在 MaxKeep 内会缺。
2. **给血亲**：候选 `Will.Feeds`：对记得的血亲 k（近处）——(a) 我在哺乳：`Verb.Feed`、`Target = null` = 喂奶，量 `min(MilkMax, 他月需)`，`KinGain = 亲缘 × Gain(他, +奶)`，`Gain = −Effort(奶 kg)`；(b) 我身上能吃的：`Verb.Feed` 喂一月需的量，`KinGain` 同式，`Gain = −(我少了这份)`。身体补一个量：`Body.Milked`（本月已出奶，月末清），`Nurse` 一月最多 `MilkMax`。
3. **哭**：候选 `Will.Cries`：发声（`Verb.Speak`、`Said = null`、70 dB）；值 = 记得的近处血亲各「给我的概率（`Others.Expect(Out)`，先验 PriorP）× 我得他能给的（他哺乳 = 奶，否则他身上最好的一件）」取大。人人可用，婴儿只有它。信号带 `Change{Body, 我, "Cry", true}`；`Others.Seen` 读到本月他在哭 → 当他储备已空（R = 0）。
4. **求偶**：`Offer.Want = "同房"`；`Speech.Court`（提议）与 `Answer`（同意 = `Verb.Mate`，物理即 `Conceive`）同一式：`KinGain = ½ × 怀上把握 × 对方过得好（Esteem）`，`Gain = −Effort(怀上把握 × 养孩子摊到我的 kg = ½·NeedInfant·MaxKeep)`。怀上把握按本体感 / 记忆：我是女且 `Fertile`、他够年纪；我是男，她够年纪、没记得她有两岁内的孩子 → `ConceiveP`，否则 0。性别靠记得的 `Female` 事实。
5. **做法记储藏**：`Recipe.Wet`（到手时含水，滑动平均）、`Store`（放处温度）、`Kept`（亲历的放了多久没坏，月；−1 = 不知）。`Will.Result(..., thing, store)` 记下这件东西；之后每月本体感看它：腐殖 / 干料 < ½ 算没坏 → `Kept = max(Kept, 月数)`；坏了 → 估 `最后没坏 + ½`。`Make` 的到手能放多久 = `Kept ≥ 0 ? Kept : 按 (Wet, Store) 的探针`。条件里有「持:同成分」的做法 = 把手上一件变成同量另一态：`Gain = Gain(去掉那件、加上新态)`。
6. **等待**：`Recipe.Lag`（动手到出结果的秒，成的才学；滑动平均）。`Mind.Take(..., now)`：看到动作先挂起（首见、末见、位置、在场条件）；之后近处出结果 → `Watch(lag = now − 首见)`；`now > 首见 + 2·max(Lag, 末见 − 首见)` 仍无 → `SawFail`。`now` 缺省 = `tick·月秒`。自己试：`Judge` 传 `lag = now − 开工`。
7. **搭架**（`Tests/LearnTH.cs`）：删「未成年吃爹娘的」、「随机配对」。每月每人（全年龄、按年纪从小到大）最多选 3 回：快事（喂、给、哭、提议、同意）照做后再选；一条做法一月只做一回（搭架的产出表按月）。`Show` 加性别、看见近处所有人、哭。产出表、代晒（`Sun`）、代烂（`Temp` 下按 `Matter.RotFrac`，腐殖留在东西里）是自然的代行，标明。

## 任务

| # | 内容 | 文件 |
|---|---|---|
| 1 | 吃的值含血亲；喂奶 / 喂饭；哭；`Milked`；搭架去代喂、多选 | `Core/Will/Predict.cs`、`Will.Decide.cs`、建 `Will.Kin.cs`、`Others.cs`、`Core/Body/Body.cs`、`BodyRules.Life.cs`、`Core/Act/Verbs.cs`、`Tests/LearnTH.cs`、`Tests/WillPatchTests.cs`（测试 1、2） |
| 2 | 求偶：提议 + 同意、`Verb.Mate`；搭架去随机配对 | `Core/Will/Speech.cs`、`Will.Kin.cs`、`Core/Act/Act.cs`、`Verbs.cs`、`Tests/LearnTH.cs`（测试 3、4） |
| 3 | 做法记储藏 | `Core/Mind/Recipe.cs`、`Core/Will/Will.Owe.cs`、`Plan.cs`、`Value.cs`、`Tests/LearnTH.cs`（测试 5） |
| 4 | 看人失败的等待 | `Core/Mind/Recipe.cs`、`Mind.Take.cs`、`Core/Will/Will.Decide.cs`、`Will.Owe.cs`（测试 6） |
| 5 | 全量回归；计划写回实测 | 本文件 |

## 实测与偏差（任务 1–5 写回）

全量 `bash Tests/run.sh` 通过（158 条，约 76 s，机器负载 20+）。设计测试：
1. 父母人均干活 24.0 月 / 无孩子 9.0 月（两年）；人均收 960 / 360 kg；孩子 12/12 活（半大孩子多半看爹娘学会自己种，喂的只 66 kg）。
2. 婴儿 12 个月都哭、哭的月里都吃上奶；远处的孤儿饿死。补丁 6：刚出生的人带对同类的先验印象（`Mind.Innate`，只记在「我比他弱」的情境：同类大人约一半肯给，当作见过 2 回），之后照常被经历改写；近处记不得血亲时，哭的值 = 弱多少（`1 − 我的力 / 寻常大人的力`，连续，无年纪线）× 该印象 × 得的。为此补了身量随年纪长（`BodyRules.Grown`：初生 3.5 kg、16 岁长成，只对人），力随身量；伤、饿弱也自然落进来。孤儿哭了 2 回后饿死，原断言恢复。生理测试「婴孩要人喂」随之改为：半岁婴孩胃只装得下一两 kg 干食，活命靠奶（原来每月喂 7 kg 谷，按新身量吞不下）。
3. 五回里怀上 4 回、父亲全是壮而有粮的；她不看重血脉时他提了、她不应、没怀；五年里有余的群生 15、仅够吃的（产出 12 = 月需）生 0。
4. 40 年：活 91，生 144，孙辈及以下 78。
5. 晒的人亲历晒干的放了 8 个月没坏；不晒的人亲历湿收的约 0.5 月坏；四年后 9/11 学会晒，一年照做 62 回。
6. 祖传做法（未成过）按看到的动手时长等；停手后 75 s 着了记成，学到 Lag≈75 s；之后未过 2 倍不记，过了记一次没成。

实现时补的量 / 偏差：
- **初生底子**：`BodyRules.NewbornReserve = 0.1`（新生儿只有几天的储备）。原来按 1.5 个月，婴儿头一月不饿不哭、母亲不喂、哺乳就断了（`LactUntil` 只续一月），婴儿第二月饿死。
- **婴儿吃不了干的**：`Will.Edible/DigOf` 在两岁内为 0（身体本就 `Eat` 返回 0），否则婴儿去「拉」娘的口粮而不哭。
- **一月出奶有限**：`Body.Milked`，`Nurse` 一月合计 ≤ MilkMax（原来每调一次给一次）。
- **奶的能放多久**取 1 月（当下喝，算一月内吃得进）；取 0 时 `Usable` 算成吃不进。
- **记得喂过多少**：喂了记事实 `Ate`（本月），`Others.Seen` 加上；否则父母每轮都当孩子还饿、喂到胃满。**记得问过谁、正在哭**：`Will.Asked`、`Will.Cried`（同 `_owe` 一类的「我刚做的事」），否则同一提议、哭每轮重来。
- **储藏**：`Recipe.Kept`（亲历放了这么久还没坏，下界）与 `Spoil`（亲历几月坏，滑动平均）分开；只有下界时取「下界与按含水、温度的探针估」之大——只用下界会把干粮低估成一月，学习·5 两群饿光。`Recipe.Reuse`（结果是手上那件变了）标出「晒」这类做法，按换前换后估值；搭架里由代晒的动作给出（看人时看得见是手上那件变干）。
- **搭架**：每月按轮——人人同时想（并行），再依次做；最多四轮。一月一条做法（产出表按月），代晒另算。⓪ 看见近处所有人（含手里的）；哭声按 `See` 传给近处的人（事实 `Cry`）。
- **性能**：人群不再塌（旧搭架 50 年剩 26 人，现 ~500 人），总人·月约 30 万。学习·9 改为按每人·月计：目标 ≤ 100 µs、断言 ≤ 300 µs，实测约 50 µs（50 年总 14–16 s）。为此：`run.sh` 开服务器 GC（并行想事分配多，工作站 GC 把并行拖成串行：24 s → 10 s 量级）；意层每回想事缓存「谁拿着什么」「我看到的他」「近处血亲」「爹娘子女」；`Chain` 别人身上的东西先按「把握 × 量」挑前 3 件（`Chain.HeldCands`）再细算拉 / 提议 / 许诺。
- 测试名不能以「失败」结尾（`run.sh` 用 `失败$` 判分片失败）。
- 偏脆的：学习·5 权重漂开 0.007（断言 ≥ 0.005）；学习·7 三种子 2/3 刚过。

## 测试代码（`Tests/WillPatchTests.cs`，以实际文件为准）

```csharp
// 身体·第 3 组：意志补丁（喂养、求偶、做法记储藏、看人失败的等待）。不写行为规则：只补决策 / 记忆里缺的量
using System;
using System.Linq;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Sense;
using Xianxia.Volition;
using Xianxia.Act;

public static class WillPatchTests
{
    const string Farm = "Push=Press F128 v0";
    public static void Register()
    {
        T.Case("意志补丁·1 有饿孩子的父母比无孩子者干活多、存得多，并把吃的给孩子", () =>
        {
            using (var p = new Pop(31))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0;
                var par = new List<Body>(); var lone = new List<Body>(); var kids = new List<Body>();
                for (int h = 0; h < 6; h++)
                {
                    float x = 20 + h * 6;
                    var mo = p.Add(0, x, 20, 28, true, (Farm, "持:Sugar", 20)); var da = p.Add(0, x, 20, 30, false, (Farm, "持:Sugar", 20));
                    kids.Add(p.Kid(mo, da, 5)); kids.Add(p.Kid(mo, da, 8));            // 两个半大孩子（自己不会做）
                    par.Add(mo); par.Add(da);
                    lone.Add(p.Add(0, x + 3, 20, 29, h % 2 == 0, (Farm, "持:Sugar", 20)));
                }
                p.NoBirth = true;                                                     // 只看喂养：不生新的
                int wp = 0, wl = 0; float gp = 0, gl = 0;
                for (int k = 0; k < 24; k++)
                {
                    p.Step();
                    foreach (var b in par) if (p.Did.TryGetValue(b.Id, out var d) && d.ok) { wp++; gp += d.kg; }
                    foreach (var b in lone) if (p.Did.TryGetValue(b.Id, out var d) && d.ok) { wl++; gl += d.kg; }
                }
                float rp = wp / (float)par.Count, rl = wl / (float)lone.Count;
                float fed = p.Fed.Where(f => kids.Any(c => c.Id == f.to)).Sum(f => f.kg);
                Console.WriteLine($"      两年里人均干活月数：父母 {rp:F1}，无孩子 {rl:F1}；人均收 {gp / par.Count:F0} / {gl / lone.Count:F0} kg；喂孩子 {fed:F0} kg，孩子活 {kids.Count(c => c.Alive)}/{kids.Count}");
                T.True(rp >= 1.3f * rl, "父母干活多");
                T.True(gp / par.Count >= 1.3f * gl / lone.Count, "父母存（收）得多");
                T.True(fed > 0 && kids.Count(c => c.Alive) >= 10, "把吃的给孩子，孩子活着");
            }
        });
        T.Case("意志补丁·2 婴儿哭时母亲喂奶；无人喂的婴儿饿死", () =>
        {
            using (var p = new Pop(32))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0; p.NoBirth = true;
                var mo = p.Add(0, 20, 20, 25, true, (Farm, "持:Sugar", 20)); var da = p.Add(0, 20, 20, 27, false, (Farm, "持:Sugar", 20));
                var baby = p.Kid(mo, da, 0);
                var lost = p.Add(0, 60, 20, 25, true); var orphan = p.Kid(lost, null, 0); lost.Alive = false;   // 远处、娘已死
                int cried = 0, milk = 0, cryMilk = 0;
                for (int k = 0; k < 12; k++)
                {
                    p.Step();
                    bool c = p.Cried.Contains(baby.Id), m = p.Fed.Any(f => f.to == baby.Id && f.milk);
                    if (c) cried++; if (m) milk++; if (c && m) cryMilk++;
                }
                Console.WriteLine($"      一年：婴儿哭 {cried} 月，吃奶 {milk} 月（哭的月里喂 {cryMilk}）；孤儿 {(orphan.Alive ? "活" : "死")}，哭过 {p.CryCount(orphan.Id)} 回");
                T.True(baby.Alive && milk >= 10, "母亲喂奶，婴儿活");
                T.True(cried > 0 && cryMilk >= cried * 0.8f, "哭了就喂");
                T.True(!orphan.Alive, "无人喂的婴儿饿死（近处没人，哭也白哭：不哭）");
            }
        });
        T.Case("意志补丁·3 挑壮、能养的配对；双方同意才成；养不起时少生", () =>
        {
            int strong = 0, n = 0;
            for (int s = 0; s < 5; s++)
                using (var p = new Pop(330 + s))
                {
                    p.Yield = (a, g, mo) => 0;
                    var her = p.Add(0, 20, 20, 22, true); p.Give(her, 80);
                    var big = p.Add(0, 20.5f, 20, 24, false); big.Mass = 80; for (int k = 0; k < 4; k++) p.Give(big, 30);   // 壮、有存粮
                    var thin = p.Add(0, 19.5f, 20, 24, false); thin.Mass = 45; p.Give(thin, 15);
                    for (int k = 0; k < 12 && her.PregnantAt < 0; k++) p.Step();
                    if (her.PregnantAt >= 0) { n++; if (her.PregFather == big.Id) strong++; }
                }
            Console.WriteLine($"      五回里怀上 {n} 回，其中壮而有粮的父亲 {strong} 回");
            T.True(n >= 4 && strong >= n - 1, "挑壮、能养的");

            using (var p = new Pop(340))
            {
                var her = p.Add(0, 20, 20, 22, true); her.Drive = new[] { 1f, 0, 0.3f, 0.2f };   // 她不看重血脉
                var him = p.Add(0, 20, 20, 24, false); p.Give(him, 60); p.Give(her, 60);
                for (int k = 0; k < 12; k++) p.Step();
                Console.WriteLine($"      她不愿：他提了 {p.Asked(him.Id)} 回，她怀上 {(her.PregnantAt >= 0 ? "是" : "否")}");
                T.True(p.Asked(him.Id) > 0 && her.PregnantAt < 0 && p.Births == 0, "一方不同意不成");
            }

            int rich = 0, poor = 0;
            using (var p = new Pop(341))
            {
                p.Yield = (a, g, mo) => a != Farm ? 0 : g == 0 ? 40 : 12;            // 1 群收得仅够自己吃
                for (int g = 0; g < 2; g++)
                    for (int i = 0; i < 16; i++) p.Add(g, 20 + 100 * g + (i % 4) * 0.5f, 20 + (i / 4) * 0.5f, 18 + i % 8, i % 2 == 0, (Farm, "持:Sugar", 20));
                p.Years(5);
                rich = p.Bs.All.Count(b => b.MotherId != 0 && p.Group[b.Id] == 0); poor = p.Bs.All.Count(b => b.MotherId != 0 && p.Group[b.Id] == 1);
            }
            Console.WriteLine($"      五年生：有余的群 {rich}，仅够吃的群 {poor}");
            T.True(rich >= 4 && poor <= 0.6f * rich, "养不起时少生");
        });
        T.Case("意志补丁·4 多代：不代喂、不代配，人群照样延续", () =>
        {
            using (var p = new Pop(34))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0;
                for (int i = 0; i < 20; i++) p.Add(0, 20 + (i % 5) * 0.5f, 20 + (i / 5) * 0.5f, 16 + i % 12, i % 2 == 0, (Farm, "持:Sugar", 20));
                var first = p.Bs.All.Select(b => b.Id).ToHashSet();
                p.Years(40);
                int alive = p.Alive.Count(), g2 = p.Bs.All.Count(b => b.MotherId != 0 && !first.Contains(b.MotherId));
                Console.WriteLine($"      40 年：活 {alive} 人，生 {p.Births}，孙辈及以下 {g2}，开头的还活 {p.Alive.Count(b => first.Contains(b.Id))}");
                T.True(alive >= 15, "人群还在");
                T.True(g2 >= 3, "有孙辈");
            }
        });
        T.Case("意志补丁·5 晒过东西的人记得晒干放得久；晒干做法被学去、传开", () =>
        {
            using (var p = new Pop(35))
            {
                const string sun = "Push=Press F8 v0";
                p.Yield = (a, g, mo) => a == Farm ? (mo % 12 < 3 ? 60 : 14) : 0;     // 一年收三个月的大头，余月仅够吃
                p.Wet = 0.6f; p.Merge = false; p.Sun = sun;                           // 收的是湿谷，各收各一份；晒 = 搭架代晒干
                var dryer = p.Add(0, 20, 20, 30, false, (Farm, "持:Sugar", 20), (sun, "持:Sugar", 20));
                p.Ms.Of(dryer).RecipeOf(sun, "持:Sugar").Reuse = true;                // 他晒过：知道晒是让手上那份变干
                var folk = new List<Body>();
                for (int i = 0; i < 11; i++) folk.Add(p.Add(0, 20 + (i % 4) * 0.4f, 20.4f + (i / 4) * 0.4f, 22 + i, i % 2 == 0, (Farm, "持:Sugar", 20)));
                p.NoBirth = true;
                p.Years(1);
                var dr = p.Ms.Of(dryer).RecipeOf(sun, "持:Sugar"); var wr = p.Ms.Of(folk[0]).RecipeOf(Farm, "持:Sugar");   // 不晒的人
                Console.WriteLine($"      一年后：晒的人记得晒干的放 {dr.Kept:F1} 月（含水 {dr.Wet:F2}）；不晒的人见湿收的 {wr.Spoil:F1} 月就坏（含水 {wr.Wet:F2}）");
                T.True(dr.Kept >= 3 && dr.Spoil < 0 && wr.Spoil >= 0 && wr.Spoil < 1, "晒干的放得久、湿的放不住（经验）");
                p.Years(3);
                int know = folk.Count(b => b.Alive && p.Ms.Of(b).RecipeOf(sun, "持:Sugar") != null);
                int use = 0; for (int k = 0; k < 12; k++) { p.Step(); use += p.Done.Count(d => d.r.Act == sun && folk.Any(f => f.Id == d.id)); }
                Console.WriteLine($"      四年后：{know}/11 人学会晒，一年里照做 {use} 回");
                T.True(know >= 6 && use >= 6, "晒干做法传开");
            }
        });
        T.Case("意志补丁·6 看人生火：等到着才记成，没马上着不算没成", () =>
        {
            var m = new Mind(1); long tk = 100; const int who = 2;
            string act = "Push=" + Push.Rub(32, 1).Sig; var dry = new[] { "旁:干" };
            m.Esteem = _ => 1;
            List<Percept> Saw(bool rub, int fire)
            {
                var l = new List<Percept> { new Percept { By = Channel.Light, Body = true, Who = who, X = 1, Y = 0, Clarity = 20, Kind = -1, Age = 30 } };
                if (rub) l.Add(new Percept { By = Channel.Light, Who = who, X = 1, Y = 0, Clarity = 20, What = new Change { Of = Subject.Body, Id = who, Prop = "Push", To = Push.Rub(32, 1).Sig } });
                if (fire > 0) l.Add(new Percept { By = Channel.Light, Who = 0, X = 1.5f, Y = 0, Clarity = 20, What = new Change { Of = Subject.Thing, Id = fire, Prop = "Burning", From = false, To = true } });
                return l;
            }
            // 从未成过（祖传）：按看到的动作时长等
            var r = new Recipe { Act = act, Outcome = "Burning=True", Strength = 20, Via = new[] { Ancestors.Elder } }; r.Conds["旁:干"] = 2; m.Inherit(r, tk); r = m.RecipeOf(act, "Burning=True");
            int t0 = r.Tries;
            for (int s = 0; s <= 40; s += 5) m.Take(Saw(true, 0), 0, 0, 30, tk, dry, s);
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 60);
            T.True(r.Tries == t0, "磨着、刚停：不记失败");
            m.Take(Saw(false, 900), 0, 0, 30, tk, dry, 75);
            T.True(r.Tries == t0 + 1 && r.Hits >= 1 && r.Lag > 60, $"停手后不久着了：记成，学到动手到出结果约 {r.Lag:F0} s");
            // 成过的：超过 2 倍学到的时长才记失败
            int t1 = r.Tries; float s1 = r.Strength;
            for (int s = 1000; s <= 1020; s += 5) m.Take(Saw(true, 0), 0, 0, 30, tk, dry, s);
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 1000 + 1.5f * r.Lag);
            T.True(r.Tries == t1, "未过 2 倍：还在等");
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 1000 + 2.2f * r.Lag);
            T.True(r.Tries == t1 + 1 && r.Strength < s1, "过了 2 倍没着：记一次没成");
        });
    }
}
```
