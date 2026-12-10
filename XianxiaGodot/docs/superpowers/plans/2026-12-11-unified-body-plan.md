# 统一身体：实施计划

上位：`specs/2026-12-11-unified-body-design.md`。规则：代码不分人兽，物种差只进数据（带出处）。

| # | 任务 | 主要文件 |
|---|---|---|
| 1 | 物种表加「人」一行（不进 All，按 `Species.Of(b)` 查表，下标 −1+1）与新字段：有手、能吃干食的年龄、出生重、孕期、窝数、发情季、泌乳与奶量（×基础代谢）、奶蛋白比、走跑转换速度与跑耗、蛋白折能上限、身体成分（人含矿物） | Life/Species.cs |
| 2 | 一本营养账：需要量一律 Kleiber；蛋白最低量按 M^0.75（Smuts 1935 内源氮 ∝ 基础代谢）；折能上限按物种；可吃成分 = 物种消化率；断奶年龄按物种；删 NeedOverride、GutKHuman、人兽两套 Need | Body/BodyRules.Life.cs, Body.cs, Will/Value.cs, Will/Vital.cs, Life/Beast.cs |
| 3 | 冷热与水：EnvOf 对所有身体（衣 + 长在身上的毛）；Physio 一路（Kleiber 基础、发抖、出汗/喘按物种上限、失水按 M^0.82）；喝对所有身体；啃食带水；失血、尸体按实重一式 | Body/BodyRules.Physio.cs, Act/Verbs*.cs, Life/Beast.cs, World/World.cs |
| 4 | 生长与繁殖：同一生长曲线（出生重→成体重，靠余能长、记账）；受孕看发情季、成熟年龄；孕期、窝数、母体出崽重；奶量按物种；删 Beast.Breed 与自动长大；同房提议不看物种、不受「会说话」所限；喂奶、喝水候选不分物种；Predict.Drift 对全体；Others.See 按物种数据 | Body/BodyRules.Life.cs, Life/Beast.cs, World/World.cs, Will/Will.Kin.cs, Will/Speech.cs, Will/Will.Decide.cs, Will/Predict.cs, Will/Others.cs |
| 5 | 删多代搭架「不记水」 | BodyRules.Life.cs（Nurse）、测试搭架 |
| 6 | 兔、鱼按群：每格 年龄段×性别 只数、均重、储备均值与离散、缺水、怀孕/哺乳只数；每月用同一身体式算均值（唯一近似：储备分布饿死下尾）；有身体感知到该格时抽成个体、离开并回；守恒、确定 | Life/Herd.cs（新）, Life/Biota*.cs, World/World.cs, Act/Work.Catch.cs |
| 7 | 顺带修：湿衣热阻按实测；决策·7 根因；Shape.Touch 越界 | Body/BodyRules.Physio.cs, Will/*, Rules/Shape.cs |
| 8 | 验证：每物种同组身体测试；群与个体对比；守恒；确定；全套测试；生态 10 年大图；人 1 年；耗时 | Tests/UnifiedBodyTests.cs（新） |

每步提交；进度记 `docs/unified-body-progress.md`。
