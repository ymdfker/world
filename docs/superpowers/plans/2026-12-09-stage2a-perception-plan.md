# 阶段 2a：感知（实施计划）

上位：`2026-12-09-stage2a-perception-design.md`。新代码在 `Core/Sense`（命名空间 `Xianxia.Sense`）。

## 定下的取舍（设计里没写死的）
- **时间**：世界按月步进，没有时辰。`WorldField.Hour`（0–24）由调用方设；瞬时信号（声、动静、灵气扰动）留到下一次 `Signals.Clear()`，世界每月步进开头清。意志层（阶段 3）接时辰后改为每时辰清。
- **分桶**：设计写「按大格分桶」；10 m 大格太细（听 1 km 要查上万桶），改按区块（16 大格 = 160 m）分桶，信号、身体、气味源同一桶法。
- **气味不是信号**：气味源是持续的世界状态（活物按体重、腐烂按 `Matter.RotRate`、烟按燃料），感知时按当月风向成羽流现算；墙、密封挡。
- **光不是信号**：天光（`Hour`）× 树冠透光（与 Biota 遮光同一叶量）× 屋顶 + 附近火光，现算。
- **辨认层次统一一条**：清晰度 = 收到的 / 刚能察觉的；≥1 有东西、≥3 认得出哪类（`Kind`、变化的属性名）、≥10 认得出是谁（`Who`、哪样东西、从谁到谁）。看、听、闻、神识、痕迹都走这一条。
- **变化内容**：`Change { Of, Id, Prop, From, To }`，Prop 只用物理属性名（`Holder`、`At`、`X,Y`、`Alive`、`Parts`、`Open`、`Dug`、`C`、`Burning`）；感知结果里没有任何字符串标签字段。
- **地面痕迹**：设计写「挂细格」；为不因留脚印就建细格（Patch 很重），按大格存在 `Shape.Traces`，每条带细格坐标。消退只一条规则：深浅每月被雨冲 `RainK × 雨量`、被植被盖 `GrowK × 本格新长干物质`、被再踩磨 `TrampleK`；脚印浅（2 cm）、挖土深（挖多深就多深），寿命差别自然出来。
- **睡**：`Body.Asleep`；睡着闭眼、耳阈 +30 dB、鼻 ×0.1、神识 ×0.1；听到（过了抬高的耳阈）就醒——身体反射，不是意志。
- **修士五感**：灵敏度 × `1 + 0.5 log2(1 + ρ/ρ₁)`（与吸力同形）。
- **神识感灵气扰动**：用已有 `QiRules.DistFactor`、`ShenshiMaxRange`；实心构件、地势按 `Shape.WallPerm`（与灵气的形状一致）。
- **Look 并入**：`BodyRules.Look(a, b, w)` 走 `Perception.SeeBody`，认得出哪类才返回（含年纪），认得出是谁才有 Id；`EyeRange` 删掉。`Probe` 不变，它花的灵气经 `Deposit` 发灵气扰动信号，旁人神识也能感到。
- **身上的东西的位置**：东西在身上时 `Fx, Fy` 是交接处；身体走动不改它（阶段 3 再说）。

## 性能上限
- 1000 个感知者、2000 个瞬时信号、20 处火，同一时刻全体感知（建场景 + 并行感知）< 3 s（本机实测约 2 s，人均约 120 条）。
- 视线、声路：动过的大格里 0.5 m 一步查构件，别处 5 m 一步，地势至多查约 64 处。
- 找候选：看按「眼力 × 最亮处 × 最大身体」，听按 1.2 km，神识按 60 m，闻按最大源强算出的羽流长度（≤ 3 km）。

## 任务
1. 信号总线、感官参数、地面痕迹存储与消退（`Core/Sense/Signal.cs`、`Organs.cs`、`Traces.cs`；`Body`、`Species`、`Beast`、`Shape`、`WorldField` 接线）。
2. 物理函数改世界时发信号、留痕迹（`BodyRules.Move.cs`：走、说话；身死、吸纳、引气、散回灵气；`Matter.Sense.cs`：换手、腐坏速率、削的声音；挖、构件、门、烧剩的灰）。
3. 场景与感知规则（`Scene.cs`、`Percept.cs`、`Perception.cs`）；`Look` 并入。
4. 测试 1–8（`Tests/SenseTests.cs`）；性能调整（路径粗细两档走、候选范围按场景实际最大值）。

每个任务只编译：`/usr/local/share/dotnet/dotnet build XianxiaGodot.csproj`；全部完成后跑一次 `bash Tests/run.sh`。

## 完整代码（按任务的提交差异）

### 2a 感知：信号总线、感官参数、地面痕迹存储与消退
```diff
diff --git a/Core/Body/Body.cs b/Core/Body/Body.cs
index ebfe5d9..cc22941 100644
--- a/Core/Body/Body.cs
+++ b/Core/Body/Body.cs
@@ -47,6 +47,8 @@ namespace Xianxia.Body
         public long LactUntil = -1;
 
         // ---------- 感知、誓 ----------
+        public bool Asleep;                           // 2a：睡着时感官几乎关闭（待「时辰体力」接入）
+        public float EyeK = 1, EarK = 1, NoseK = 1;   // 2a：眼、耳、鼻灵敏度倍数（人 = 1；动物按物种）
         public List<(int who, long tick)> Felt = new List<(int, long)>();   // 察觉到被谁神识探查
         public int Xinmo;
         public List<Oath> Oaths = new List<Oath>();
diff --git a/Core/Life/Beast.cs b/Core/Life/Beast.cs
index 699890b..7197ca4 100644
--- a/Core/Life/Beast.cs
+++ b/Core/Life/Beast.cs
@@ -21,7 +21,7 @@ namespace Xianxia.Life
         {
             var sp = Species.All[s];
             var b = BodyRules.Born(L.Beasts, x, y, age, L.F.Tick, rng, elem ?? NoXue, cap0 ?? new float[Body.Xue]);
-            b.Species = s; b.Life = sp.LifeYr * (0.8f + 0.4f * (float)rng()); b.Mass = mass;
+            b.Species = s; b.EyeK = sp.EyeK; b.EarK = sp.EarK; b.NoseK = sp.NoseK; b.Life = sp.LifeYr * (0.8f + 0.4f * (float)rng()); b.Mass = mass;
             b.NeedOverride = NeedOf(sp, b, Climate.MeanTemp);
             b.Reserve = BodyRules.ReserveMonths * BodyRules.Need(b);
             return b;
diff --git a/Core/Life/Species.cs b/Core/Life/Species.cs
index 4d8e39c..b998adf 100644
--- a/Core/Life/Species.cs
+++ b/Core/Life/Species.cs
@@ -21,6 +21,7 @@ namespace Xianxia.Life
         public float TOpt, TWidth, WetOpt = 0.5f;
         public float EdibleFrac, EdFiber = 0.2f;        // 植株能被啃的比例；种子/果/块根干料里纤维占比（其余是糖）
         public bool Big, Aquatic;
+        public float EyeK = 1, EarK = 1, NoseK = 1;    // 2a：感官灵敏度（人 = 1）
         public int[] Eats = Array.Empty<int>(); public float Attack, Handle; public int Range = 5;   // 饱和捕食；大动物够得着的半径（格）
         public int Elem; public float Aff;              // 主属性与亲近（静态构造里算）
         public float DryFrac => 1 / (1 + WaterRatio);
@@ -44,10 +45,10 @@ namespace Xianxia.Life
             new Species { Name = "松",     Feed = Feed.Photo, Fiber = 0.95f, Sugar = 0.03f, Fat = 0.02f, WaterRatio = 0.7f, Height = 15f,  LeafK = 1.5f, MaintK = 0.01f, Adult = 800,   LifeYr = 200, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 8,  TWidth = 14, WetOpt = 0.35f, EdibleFrac = 0.01f },
             new Species { Name = "阔叶树", Feed = Feed.Photo, Fiber = 0.96f, Sugar = 0.03f, Fat = 0.01f, WaterRatio = 0.8f, Height = 20f,  LeafK = 2f,   MaintK = 0.01f, Adult = 1000,  LifeYr = 150, Repro = 0.05f, Disperse = 0.05f, SeasonFrom = 9, SeasonTo = 10, TOpt = 16, TWidth = 10, WetOpt = 0.55f, EdibleFrac = 0.01f },
             new Species { Name = "鱼",     Feed = Feed.Plankton, Fiber = 0.1f, Sugar = 0.1f, Fat = 0.8f, WaterRatio = 3f,  MaintK = 0.5f, Adult = 1,  LifeYr = 4,  Disperse = 0.1f, TOpt = 15, TWidth = 10, Aquatic = true },
-            new Species { Name = "兔",     Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 2,  LifeYr = 3,  Disperse = 0.1f, TOpt = 12, TWidth = 15, DigFiber = 0.4f, Eats = new[] { Grass, Grain, Tuber, Shrub }, Attack = 0.25f, Handle = 0.05f },
-            new Species { Name = "鹿",     Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 2.3f, MaintK = 0.5f, Adult = 80, LifeYr = 15, MatureYr = 2, SeasonFrom = 5, SeasonTo = 5, TOpt = 10, TWidth = 18, DigFiber = 0.5f, Big = true, Eats = new[] { Grass, Shrub, Fruit, Broad }, Attack = 0.05f, Handle = 0.02f },
-            new Species { Name = "狼",     Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 40, LifeYr = 12, MatureYr = 2, SeasonFrom = 4, SeasonTo = 4, Litter = 4, TOpt = 5, TWidth = 25, Big = true, Eats = new[] { Rabbit }, Attack = 0.1f, Handle = 0.1f },
-            new Species { Name = "熊",     Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 250, LifeYr = 25, MatureYr = 4, SeasonFrom = 2, SeasonTo = 2, Litter = 2, TOpt = 5, TWidth = 25, DigFiber = 0.2f, Big = true, Eats = new[] { Fruit, Tuber, Fish, Rabbit }, Attack = 0.05f, Handle = 0.05f, Range = 6 },
+            new Species { Name = "兔", EarK = 3, NoseK = 10,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 2,  LifeYr = 3,  Disperse = 0.1f, TOpt = 12, TWidth = 15, DigFiber = 0.4f, Eats = new[] { Grass, Grain, Tuber, Shrub }, Attack = 0.25f, Handle = 0.05f },
+            new Species { Name = "鹿", EarK = 3, NoseK = 20,      Feed = Feed.Graze, Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 2.3f, MaintK = 0.5f, Adult = 80, LifeYr = 15, MatureYr = 2, SeasonFrom = 5, SeasonTo = 5, TOpt = 10, TWidth = 18, DigFiber = 0.5f, Big = true, Eats = new[] { Grass, Shrub, Fruit, Broad }, Attack = 0.05f, Handle = 0.02f },
+            new Species { Name = "狼", EarK = 2, NoseK = 40,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 40, LifeYr = 12, MatureYr = 2, SeasonFrom = 4, SeasonTo = 4, Litter = 4, TOpt = 5, TWidth = 25, Big = true, Eats = new[] { Rabbit }, Attack = 0.1f, Handle = 0.1f },
+            new Species { Name = "熊", EyeK = 0.5f, NoseK = 60,      Feed = Feed.Hunt,  Fiber = 0.23f, Sugar = 0.06f, Fat = 0.71f, WaterRatio = 1.9f, MaintK = 0.5f, Adult = 250, LifeYr = 25, MatureYr = 4, SeasonFrom = 2, SeasonTo = 2, Litter = 2, TOpt = 5, TWidth = 25, DigFiber = 0.2f, Big = true, Eats = new[] { Fruit, Tuber, Fish, Rabbit }, Attack = 0.05f, Handle = 0.05f, Range = 6 },
         };
 
         static Species()
diff --git a/Core/Rules/Shape.cs b/Core/Rules/Shape.cs
index 491e625..d7275bd 100644
--- a/Core/Rules/Shape.cs
+++ b/Core/Rules/Shape.cs
@@ -41,6 +41,9 @@ namespace Xianxia.Rules
         public bool RerouteDirty;
         public float[][] QiField;                     // 大格天地灵气（WorldField.Field），细格之和 = 它
         public Matter Matter;
+        public Xianxia.Sense.Signals Signals;         // 2a：改世界时发信号（可空）
+        public Climate Climate => _c; public Land Land => _t;
+        public readonly Dictionary<int, List<Xianxia.Sense.Trace>> Traces = new Dictionary<int, List<Xianxia.Sense.Trace>>();   // 2a：地面痕迹，按大格存（不为留痕建细格）
 
         public Shape(Land t, Climate c, Water w) { _t = t; _c = c; _w = w; Owned = new bool[WorldField.GW * WorldField.GH]; }
 
diff --git a/Core/Rules/WorldField.cs b/Core/Rules/WorldField.cs
index 13d4452..e247faa 100644
--- a/Core/Rules/WorldField.cs
+++ b/Core/Rules/WorldField.cs
@@ -60,7 +60,9 @@ namespace Xianxia.Rules
         public Shape Shape;                        // 1b-2a 细格：开天之后的改动，不进开天存档
         public float[] Anomaly;                    // 今年的年际起伏（每年正月刷新）
         public Mulberry32 Rng;
-        public long Tick;   // 1 tick = 1 个月（由 WorldSim 推进）
+        public long Tick;
+        public float Hour = 12;                    // 2a：一天中的时刻（0–24）。月步进之下的时刻由调用方定（意志层接入前由测试设）
+        public readonly Xianxia.Sense.Signals Signals = new Xianxia.Sense.Signals();   // 2a：物理变化发出的瞬时信号   // 1 tick = 1 个月（由 WorldSim 推进）
         public int Month => (int)(Tick % 12) + 1;
         public int Year => (int)(Tick / 12);
 
@@ -121,7 +123,7 @@ namespace Xianxia.Rules
             Field[e][i] += q;
         }
 
-        void AttachShape() { Shape = new Shape(Terrain, Climate, Water); Water.Fine = Shape; Matter = new Matter(this); Shape.QiField = Field; Shape.Matter = Matter; Biota = new Xianxia.Life.Biota(this); }
+        void AttachShape() { Shape = new Shape(Terrain, Climate, Water); Water.Fine = Shape; Matter = new Matter(this); Shape.QiField = Field; Shape.Matter = Matter; Shape.Signals = Signals; Biota = new Xianxia.Life.Biota(this); }
 
         static readonly float[][] RockAff = { Land.RockAffinity(RockKind.Stone), Land.RockAffinity(RockKind.Igneous), Land.RockAffinity(RockKind.Ore) };
         // 万物五行亲近：岩层 + 地表水 + 表土 + 热（1b-3 接上生物）
@@ -147,11 +149,13 @@ namespace Xianxia.Rules
         public void Step()
         {
             int m = Month;
+            Signals.Clear();                                   // 上个月的瞬时信号散尽
             if (m == 1) { int yr = Year; Par.For(0, Anomaly.Length, i => Anomaly[i] = Climate.YearAnomaly(yr, i % GW, i / GW)); }
             if (Shape != null && Shape.RerouteDirty) { Water.Reroute(); Shape.RerouteDirty = false; }   // 有人改了地势：重算流向
             Water.Step(m, Year);
             Shape?.Step(m);
             Matter?.StepMonth(m);
+            if (Shape != null) Xianxia.Sense.Traces.Month(this);   // 地面痕迹被雨、植被磨淡
             Biota?.StepMonth(m);
             RefreshAffinity();
             Shape?.EnsureQi();   // 并行前补齐细格灵气（先于 QiField 建的细格）
diff --git a/Core/Sense/Organs.cs b/Core/Sense/Organs.cs
new file mode 100644
index 0000000..784ddc4
--- /dev/null
+++ b/Core/Sense/Organs.cs
@@ -0,0 +1,36 @@
+// 感知（阶段 2a）之感官：眼、耳、鼻、神识各有灵敏度。人是基准；动物按物种倍数；修士五感随肉身开发（ρ）变强；睡着时感官几乎关闭。
+//   清晰度 = 收到的信号 / 刚好能察觉的量。清晰度定辨认层次：≥ 1 有东西，≥ 3 认出是哪类（一个人），≥ 10 认出是谁。
+using System;
+using Xianxia.Rules;
+using Xianxia.Body;
+
+namespace Xianxia.Sense
+{
+    using Body = Xianxia.Body.Body;
+    public enum Grade : byte { None, Something, Kind, Who }
+
+    public static class Organs
+    {
+        // ---------- 物理参数（起调） ----------
+        public const float Acuity = 200;      // 眼：满光下看 1 m 大的东西，200 m 处刚好察觉（1.7 m 的人 34 m 认得出是谁）
+        public const float EarFloor = 20;     // 耳：野外底噪下刚能听见的声级 dB
+        public const float SleepEar = 30;     // 睡着耳朵再钝这么多 dB
+        public const float SleepNose = 0.1f;  // 睡着鼻子的倍数
+        public const float NoseFloor = 1.5e-3f;   // 鼻：刚能闻到的气味浓度（kg/月 ÷ (m/s · m²)）
+        public const float QiFloor = 0.01f;   // 神识：刚能察觉的灵气扰动（量 × 神识 / 100 ÷ 距离衰减）
+        public const float KindAt = 3, WhoAt = 10;
+
+        public static Grade GradeOf(float c) => c >= WhoAt ? Grade.Who : c >= KindAt ? Grade.Kind : c >= 1 ? Grade.Something : Grade.None;
+
+        // 修士五感随肉身灵气浓度变强（对数，与吸力同形）
+        public static float Gain(Body b) => 1 + 0.5f * MathF.Log2(1 + b.Rho / BodyRules.Rho1);
+        public static float Eye(Body b) => b.Asleep ? 0 : Acuity * b.EyeK * Gain(b);
+        public static float Ear(Body b) => EarFloor - 20 * MathF.Log10(Math.Max(1e-3f, b.EarK * Gain(b))) + (b.Asleep ? SleepEar : 0);
+        public static float Nose(Body b) => b.NoseK * Gain(b) * (b.Asleep ? SleepNose : 1);
+        public static float Shen(Body b) => b.Shenshi * (b.Asleep ? 0.1f : 1);
+
+        // 身体看上去多大（米）：按体重的立方根，60 kg 的人 1.7 m
+        public static float Size(Body b) => 1.7f * MathF.Pow(Math.Max(0.01f, b.Mass) / QiRules.BodyMass, 1 / 3f);
+        public static float EyeHeight(Body b) => 0.9f * Size(b);
+    }
+}
diff --git a/Core/Sense/Signal.cs b/Core/Sense/Signal.cs
new file mode 100644
index 0000000..acb391d
--- /dev/null
+++ b/Core/Sense/Signal.cs
@@ -0,0 +1,58 @@
+// 感知（阶段 2a）之信号：物理函数改世界时顺手发出的「这里发生了一个物理变化」。
+//   信号只带物理量：位置（米）、响度（1 m 处 dB）、显眼度（看得见的大小，米）、扰动的灵气量、来源身体、变化内容（某样东西的某个属性从什么变成什么）。
+//   不带事件标签：「给 / 偷 / 抢」不是信号，只有「物 X 的 Holder 从 A 变成 B」。
+//   瞬时信号（声、动静、灵气波动）留到下一次 Clear：世界每月步进开头清；时辰级的时间接入（阶段 3）前，由调用方在同一时刻发、同一时刻感知。
+//   按 160 m 见方（一个区块）分桶，感知只查附近桶。
+using System;
+using System.Collections.Generic;
+
+namespace Xianxia.Sense
+{
+    public enum Subject : byte { None, Body, Thing, Cell }
+
+    // 状态或变化：Of 的第 Id 个的 Prop 属性从 From 变成 To（From 为空 = 只是当前状态）。Prop 只用物理属性名（字段名），不用事件名
+    public sealed class Change
+    {
+        public Subject Of; public int Id; public string Prop; public object From, To;
+        public Change Blur() => new Change { Of = Of, Prop = Prop };   // 认不出是谁时：只知道某类东西的某个属性在变
+    }
+
+    public sealed class Signal
+    {
+        public long Tick;
+        public float X, Y;          // 米（细格坐标）
+        public float Sound;         // 1 m 处的声级 dB；0 = 没声
+        public float Show;          // 看得见的变化有多大（米）；0 = 看不见
+        public float Qi;            // 扰动的灵气量
+        public int Src;             // 发出它的身体 Id；0 = 不是身体发的
+        public int SrcKind = int.MinValue;   // 发出它的身体的物种（-1 人）
+        public Change What;         // 变化内容
+        public object Said;         // 说出的话（声音带着）
+    }
+
+    public sealed class Signals
+    {
+        public const float Bucket = 160f;
+        readonly Dictionary<long, List<Signal>> _b = new Dictionary<long, List<Signal>>();
+        public int Count { get; private set; }
+        public static long Key(int bx, int by) => ((long)by << 32) | (uint)bx;
+
+        public void Emit(Signal s)
+        {
+            long k = Key((int)Math.Floor(s.X / Bucket), (int)Math.Floor(s.Y / Bucket));
+            lock (_b) { if (!_b.TryGetValue(k, out var l)) _b[k] = l = new List<Signal>(); l.Add(s); Count++; }
+        }
+        public void Clear() { lock (_b) { _b.Clear(); Count = 0; } }
+
+        // 以 (x, y) 为中心、半径 r 米内的桶里的信号（粗筛，调用方再按距离算）
+        public void Near(float x, float y, float r, List<Signal> into)
+        {
+            int x0 = (int)Math.Floor((x - r) / Bucket), x1 = (int)Math.Floor((x + r) / Bucket);
+            int y0 = (int)Math.Floor((y - r) / Bucket), y1 = (int)Math.Floor((y + r) / Bucket);
+            for (int by = y0; by <= y1; by++)
+                for (int bx = x0; bx <= x1; bx++)
+                    if (_b.TryGetValue(Key(bx, by), out var l)) into.AddRange(l);
+        }
+        public IEnumerable<Signal> All() { foreach (var l in _b.Values) foreach (var s in l) yield return s; }
+    }
+}
diff --git a/Core/Sense/Traces.cs b/Core/Sense/Traces.cs
new file mode 100644
index 0000000..f257c97
--- /dev/null
+++ b/Core/Sense/Traces.cs
@@ -0,0 +1,78 @@
+// 感知（阶段 2a）之地面痕迹：力、东西落在地面细格上留下的形——压痕（脚印）、血、灰、翻动过的土。
+//   世界只记「哪格、什么料、多深、多大、谁的身体留的、朝哪」；什么意思由看的人认。
+//   消退只一条：痕迹的深浅每月被雨冲掉 RainK × 雨量、被植被长没 GrowK × 本格新长的干物质；再被踩一脚磨掉 TrampleK。到 0 删除。
+//   脚印浅（几厘米），挖过的土深（挖多深就多深），所以自然一个几个月没、一个几年才平。屋里不淋雨。
+using System;
+using System.Collections.Generic;
+using Xianxia.Rules;
+
+namespace Xianxia.Sense
+{
+    public enum Stuff : byte { Print, Blood, Ash, Loose }   // 压痕、血、灰、翻动的土
+
+    public sealed class Trace
+    {
+        public int Fx, Fy; public Stuff Is;
+        public float Depth;          // 米
+        public float Size;           // 看得见的大小（米）
+        public int Src;              // 留下它的身体（脚印、血）；0 = 不是身体
+        public int SrcKind = int.MinValue;
+        public float Dx, Dy;         // 朝向（脚印）
+        public long Tick;
+    }
+
+    public static class Traces
+    {
+        // ---------- 物理参数（起调） ----------
+        public const float RainK = 1e-4f;      // 每 mm 雨冲掉的深浅（米）：一个月 100 mm 冲掉 1 cm
+        public const float GrowK = 2e-4f;      // 每 kg/格 新长的干物质盖掉的深浅（米）
+        public const float TrampleK = 0.005f;  // 再踩一脚磨掉的深浅（米）
+        public const float PrintK = 0.02f;     // 60 kg 的身体在土上踩出的深浅（米）
+
+        public static void Leave(Shape s, Trace t)
+        {
+            if (s == null || t.Depth <= 0 || !Shape.InFine(t.Fx, t.Fy)) return;
+            int big = Shape.BigOf(t.Fx, t.Fy);
+            lock (s.Traces)
+            {
+                if (!s.Traces.TryGetValue(big, out var l)) s.Traces[big] = l = new List<Trace>();
+                if (t.Is == Stuff.Print)   // 踩在旧痕迹上：旧的磨掉一些
+                    for (int i = l.Count - 1; i >= 0; i--)
+                        if (l[i].Fx == t.Fx && l[i].Fy == t.Fy && (l[i].Depth -= TrampleK) <= 0) l.RemoveAt(i);
+                l.Add(t);
+            }
+        }
+
+        public static IEnumerable<Trace> At(Shape s, int big) => s.Traces.TryGetValue(big, out var l) ? l : (IEnumerable<Trace>)Array.Empty<Trace>();
+
+        // 这一格的地面软不软：还有土（天然土没挖穿，或上面堆了不是石头的料）才踩得出印
+        public static bool Soft(Shape s, int fx, int fy)
+        {
+            int big = Shape.BigOf(fx, fy); var p = s.Get(big);
+            if (p != null) { var pile = p.Pile[Shape.LocalOf(fx, fy)]; if (pile.Count > 0) { var m = pile[pile.Count - 1].m; return m != Mat.Stone && m != Mat.Igneous && m != Mat.Ore; } }
+            float dug = p != null ? p.Dug[Shape.LocalOf(fx, fy)] : 0;
+            return s.Land != null && s.Land.Soil[big] - dug > 0.01f;
+        }
+
+        public static void Month(WorldField w)
+        {
+            var s = w.Shape; if (s == null || s.Traces.Count == 0) return;
+            int month = w.Month; var dead = new List<int>();
+            foreach (var kv in s.Traces)
+            {
+                int big = kv.Key; float an = w.Anomaly != null ? w.Anomaly[big] : 0;
+                float rain = s.Climate != null ? s.Climate.Rain(big, month, an) : 0;
+                float grow = w.Biota != null ? w.Biota.Prod[big] : 0;
+                var l = kv.Value;
+                for (int i = l.Count - 1; i >= 0; i--)
+                {
+                    var t = l[i]; bool roofed = s.RoomAt(t.Fx, t.Fy) > 0;
+                    t.Depth -= (roofed ? 0 : RainK * rain) + GrowK * grow;
+                    if (t.Depth <= 0) l.RemoveAt(i);
+                }
+                if (l.Count == 0) dead.Add(big);
+            }
+            foreach (var b in dead) s.Traces.Remove(b);
+        }
+    }
+}
```

### 2a 感知：物理函数改世界时发信号、留痕迹（走、说话、身死、灵气进出、换手、挖、削、构件、烧剩的灰）
```diff
diff --git a/Core/Body/BodyRules.Move.cs b/Core/Body/BodyRules.Move.cs
new file mode 100644
index 0000000..1ab5ef4
--- /dev/null
+++ b/Core/Body/BodyRules.Move.cs
@@ -0,0 +1,60 @@
+// 身体规则 · 动与发声（阶段 2a）：身体移动、说话、身死、灵气进出，都是物理变化，顺手发信号、留痕迹。
+//   走：从原处到新处，每一步（0.75 m）在软地上踩一个脚印（深浅 ∝ 体重），落脚处发出脚步声（响度 ∝ 体重），身形在动看得见。
+//   说话：声音带着话；响度由说的人定（小声 40、说话 60、喊 85 dB）。
+//   灵气进出身体（吸纳、引气、散回）扰动周围灵气，扰动量 = 进出的量。
+using System;
+using Xianxia.Rules;
+using Xianxia.Sense;
+
+namespace Xianxia.Body
+{
+    public static partial class BodyRules
+    {
+        public const float Stride = 0.75f;          // 米
+        public const float StepDb = 45;             // 60 kg 的人走路，1 m 处 dB
+
+        public static float Mx(Body b) => b.X * WorldField.CellMeters;
+        public static float My(Body b) => b.Y * WorldField.CellMeters;
+
+        public static void Emit(Body b, WorldField w, Signal s)
+        {
+            if (w == null) return;
+            s.Tick = w.Tick; s.Src = b.Id; s.SrcKind = b.Species;
+            if (s.X == 0 && s.Y == 0) { s.X = Mx(b); s.Y = My(b); }
+            w.Signals.Emit(s);
+        }
+
+        // 走到 (x, y)（大格连续坐标）。往哪走、走多快由调用方定
+        public static void Walk(Body b, WorldField w, float x, float y)
+        {
+            if (!b.Alive) return;
+            float x0 = Mx(b), y0 = My(b), x1 = x * WorldField.CellMeters, y1 = y * WorldField.CellMeters;
+            float dx = x1 - x0, dy = y1 - y0, d = MathF.Sqrt(dx * dx + dy * dy);
+            var s = w?.Shape;
+            if (s != null && d > 0)
+            {
+                float ux = dx / d, uy = dy / d, depth = Traces.PrintK * b.Mass / QiRules.BodyMass;
+                for (float t = Stride; t <= d + 1e-3f; t += Stride)
+                {
+                    int fx = (int)MathF.Floor(x0 + ux * t), fy = (int)MathF.Floor(y0 + uy * t);
+                    if (Shape.InFine(fx, fy) && Traces.Soft(s, fx, fy))
+                        Traces.Leave(s, new Trace { Fx = fx, Fy = fy, Is = Stuff.Print, Depth = depth, Size = 0.3f * Sense.Organs.Size(b) / 1.7f, Src = b.Id, SrcKind = b.Species, Dx = ux, Dy = uy, Tick = w.Tick });
+                }
+            }
+            var from = (b.X, b.Y);
+            b.X = x; b.Y = y;
+            if (d > 0) Emit(b, w, new Signal { X = x1, Y = y1, Sound = StepDb + 10 * MathF.Log10(Math.Max(0.01f, b.Mass / QiRules.BodyMass)), Show = Sense.Organs.Size(b),
+                What = new Change { Of = Subject.Body, Id = b.Id, Prop = "X,Y", From = from, To = (x, y) } });
+        }
+
+        // 说话：words 是什么由说的人定（世界不解释）
+        public static void Speak(Body b, WorldField w, object words, float db = 60)
+        {
+            if (!b.Alive) return;
+            Emit(b, w, new Signal { Sound = db, Said = words });
+        }
+
+        // 灵气进出身体扰动周围灵气
+        static void Stir(Body b, WorldField w, float q) { if (q > 0) Emit(b, w, new Signal { Qi = q }); }
+    }
+}
diff --git a/Core/Body/BodyRules.Qi.cs b/Core/Body/BodyRules.Qi.cs
index 30bf4f5..2e784a1 100644
--- a/Core/Body/BodyRules.Qi.cs
+++ b/Core/Body/BodyRules.Qi.cs
@@ -2,6 +2,7 @@
 // 全部只描述「做了会怎样」；做不做、做多少由决策层定。每个函数都保持灵气守恒（天地 + 东西 + 身体）。
 using System;
 using Xianxia.Rules;
+using Xianxia.Sense;
 
 namespace Xianxia.Body
 {
@@ -54,7 +55,7 @@ namespace Xianxia.Body
             for (int e = 0; e < 5; e++) { d[e] = b.QiE[e] * f; b.QiE[e] -= d[e]; }
             return d;
         }
-        public static void Deposit(Body b, WorldField w, float[] q) { int c = b.Cell; for (int e = 0; e < 5; e++) if (q[e] > 0) w.AddQi(e, c, q[e]); }
+        public static void Deposit(Body b, WorldField w, float[] q) { int c = b.Cell; float s = 0; for (int e = 0; e < 5; e++) if (q[e] > 0) { w.AddQi(e, c, q[e]); s += q[e]; } Stir(b, w, s); }
         public static void Lose(Body b, WorldField w, float frac) => Deposit(b, w, Draw(b, b.Qi * frac));
         // 不分属性的灵气（肉身、丹田、金丹）散回：按已开容量的属性比例；没开过按天生容量；凡人均分
         public static void DepositSpread(Body b, WorldField w, float amount)
@@ -96,6 +97,7 @@ namespace Xianxia.Body
                 float take = Math.Min(f[c], Math.Min(room, f[c] * k * b.Eff[e]));
                 w.AddQi(e, c, -take); b.QiE[e] += take; got += take;
             }
+            Stir(b, w, got);
             Induct(b, w, months * focus, rng);
             b.LastGain = got;
             return got;
@@ -173,6 +175,7 @@ namespace Xianxia.Body
         {
             if (!b.Alive) return;
             b.Alive = false; b.Cause = cause; b.DeathTick = tick >= 0 ? tick : w.Tick;
+            Emit(b, w, new Signal { Sound = 50, Show = Sense.Organs.Size(b), What = new Change { Of = Subject.Body, Id = b.Id, Prop = "Alive", From = true, To = false } });
             int c = b.Cell;
             for (int e = 0; e < 5; e++) { w.AddQi(e, c, b.QiE[e]); b.QiE[e] = 0; }
             float stray = 0;
diff --git a/Core/Body/BodyRules.Xue.cs b/Core/Body/BodyRules.Xue.cs
index a2ceda1..74bdc88 100644
--- a/Core/Body/BodyRules.Xue.cs
+++ b/Core/Body/BodyRules.Xue.cs
@@ -46,7 +46,7 @@ namespace Xianxia.Body
                 int e = b.XueElem[i]; if (e < 0) continue;
                 var f = w.Field[e];
                 float take = Math.Min(f[c], Math.Min(b.XueCap0[i] - b.XueFill[i], f[c] * InductK * scale));
-                if (take > 0) { w.AddQi(e, c, -take); b.XueFill[i] += take; }
+                if (take > 0) { w.AddQi(e, c, -take); b.XueFill[i] += take; Stir(b, w, take); }
                 if (b.XueFill[i] >= b.XueCap0[i] - 1e-4f) { OpenXue(b, i, rng); return; }
             }
         }
diff --git a/Core/Rules/Matter.Force.cs b/Core/Rules/Matter.Force.cs
index 2ca50fb..9be6b50 100644
--- a/Core/Rules/Matter.Force.cs
+++ b/Core/Rules/Matter.Force.cs
@@ -22,6 +22,7 @@ namespace Xianxia.Rules
                 return 0;
             }
             float kg = Math.Min(target.Dry, CutRate * d * force * minutes);
+            CutSound(target, force);
             Shave(target, kg);
             return kg;
         }
diff --git a/Core/Rules/Matter.Hot.cs b/Core/Rules/Matter.Hot.cs
index 22a6a9c..0fbe5d2 100644
--- a/Core/Rules/Matter.Hot.cs
+++ b/Core/Rules/Matter.Hot.cs
@@ -55,7 +55,12 @@ namespace Xianxia.Rules
                 // 燃烧
                 if (t.Burning)
                 {
-                    if (t.FuelMass < 1e-3f || t.Moisture > Comps.WetOut) t.Burning = false;
+                    if (t.FuelMass < 1e-3f || t.Moisture > Comps.WetOut)
+                    {
+                        t.Burning = false;
+                        if (t.At == Where.Ground && t.C[(int)Comp.Mineral] + t.C[(int)Comp.Char] > 0)   // 烧剩的灰、炭摊在地上
+                            Xianxia.Sense.Traces.Leave(S, new Xianxia.Sense.Trace { Fx = t.Fx, Fy = t.Fy, Is = Xianxia.Sense.Stuff.Ash, Depth = Math.Min(0.05f, (t.C[(int)Comp.Mineral] + t.C[(int)Comp.Char]) / 300f + 0.005f), Size = Math.Max(0.3f, Size(t) * 2), Tick = _f.Tick });
+                    }
                     else
                     {
                         float fuel = t.FuelMass, dm = Math.Min(fuel, (BurnFrac * fuel + BurnMin) * air), q = 0, gone = 0, dry0 = t.Dry;
diff --git a/Core/Rules/Matter.Month.cs b/Core/Rules/Matter.Month.cs
index 16f5057..881ca0f 100644
--- a/Core/Rules/Matter.Month.cs
+++ b/Core/Rules/Matter.Month.cs
@@ -47,12 +47,10 @@ namespace Xianxia.Rules
                 }
                 // 腐坏
                 float dryBefore = t.Dry;
-                float tf = ta <= 0 ? 0.02f : (float)Math.Pow(2, (ta - 20) / 10);
-                float wf = Math.Clamp((t.Moisture - 0.1f) / 0.4f, 0, 1);
-                float sf = t.Sealed ? 0.3f : 1;
+                float rf = RotF(t, ta);
                 for (int c = 1; c <= 3; c++)
                 {
-                    float d = t.C[c] * Math.Min(1, Comps.Rot[c] * tf * wf * sf);
+                    float d = t.C[c] * Math.Min(1, Comps.Rot[c] * rf);
                     if (d <= 0) continue;
                     t.C[c] -= d; t.C[(int)Comp.Humus] += d;
                 }
diff --git a/Core/Rules/Matter.Sense.cs b/Core/Rules/Matter.Sense.cs
new file mode 100644
index 0000000..c6abe11
--- /dev/null
+++ b/Core/Rules/Matter.Sense.cs
@@ -0,0 +1,48 @@
+// 物质（阶段 2a）：东西改变时发的信号、留的地面痕迹；腐坏速率（气味的来源）。
+//   换手：东西的持有者从 A 变成 B——世界只记这个状态变化，是「给」还是「抢」由看的人判断。
+using System;
+using Xianxia.Sense;
+
+namespace Xianxia.Rules
+{
+    public sealed partial class Matter
+    {
+        public Signals Sig => _f?.Signals;
+        public static float Size(Thing t) => Math.Max(0.05f, MathF.Cbrt(Math.Max(0, t.Volume)));
+
+        void Emit(int fx, int fy, Signal s) { if (Sig == null) return; s.X = fx + 0.5f; s.Y = fy + 0.5f; s.Tick = _f.Tick; Sig.Emit(s); }
+
+        // 东西换地方：到地上 (fx, fy)，或到身体 holder 身上（fx, fy = 交接处）。发出「Holder / At 从什么变成什么」
+        public void Hand(Thing t, Where at, int holder, int fx, int fy)
+        {
+            var from = (t.At, t.Holder);
+            t.At = at; t.Holder = at == Where.Ground ? 0 : holder; t.Fx = fx; t.Fy = fy;
+            if (at == Where.Ground && S != null) S.Touch(Shape.BigOf(fx, fy));
+            if (from.Holder != t.Holder) Emit(fx, fy, new Signal { Show = Size(t), Sound = 30, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from.Holder, To = t.Holder } });
+            if (from.At != t.At) Emit(fx, fy, new Signal { Show = Size(t), What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "At", From = from.At, To = t.At } });
+        }
+
+        // 腐坏的温湿度因子（StepMonth 与气味共用）
+        public static float RotF(Thing t, float ta)
+        {
+            float tf = ta <= 0 ? 0.02f : (float)Math.Pow(2, (ta - 20) / 10);
+            float wf = Math.Clamp((t.Moisture - 0.1f) / 0.4f, 0, 1);
+            return tf * wf * (t.Sealed ? 0.3f : 1);
+        }
+        // 每月烂掉多少 kg（气味的源强）
+        public static float RotRate(Thing t, float ta)
+        {
+            float f = RotF(t, ta), s = 0;
+            for (int c = 1; c <= 3; c++) s += t.C[c] * Math.Min(1, Comps.Rot[c] * f);
+            return s;
+        }
+
+        // 用力削、刻发出的声音：硬对硬响（每 kg 料、每分钟用力）
+        void CutSound(Thing target, float force)
+        {
+            if (target.At != Where.Ground) return;
+            Emit(target.Fx, target.Fy, new Signal { Sound = 55 + 5 * Math.Min(8, target.Hardness) + 10 * MathF.Log10(Math.Max(0.1f, force)), Show = 0.5f,
+                What = new Change { Of = Subject.Thing, Id = target.Id, Prop = "C" } });
+        }
+    }
+}
diff --git a/Core/Rules/Matter.cs b/Core/Rules/Matter.cs
index cb443dc..fe0229c 100644
--- a/Core/Rules/Matter.cs
+++ b/Core/Rules/Matter.cs
@@ -4,6 +4,7 @@
 using System;
 using System.Collections.Generic;
 using System.Linq;
+using Xianxia.Sense;
 
 namespace Xianxia.Rules
 {
@@ -130,6 +131,11 @@ namespace Xianxia.Rules
                 t.Temp = AirTemp(t, 1);
                 got.Add(Add(t));
             }
+            if (got.Count > 0)
+            {
+                Traces.Leave(S, new Trace { Fx = fx, Fy = fy, Is = Stuff.Loose, Depth = depth, Size = 1, Tick = _f.Tick });   // 翻动过的土：挖多深就多深
+                Emit(fx, fy, new Signal { Sound = 65, Show = 1, What = new Change { Of = Subject.Cell, Id = fy * Shape.FW + fx, Prop = "Dug" } });
+            }
             return got;
         }
 
diff --git a/Core/Rules/Shape.Parts.cs b/Core/Rules/Shape.Parts.cs
index 593cedb..8475e2d 100644
--- a/Core/Rules/Shape.Parts.cs
+++ b/Core/Rules/Shape.Parts.cs
@@ -34,6 +34,7 @@ namespace Xianxia.Rules
             var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
             if (p.Parts[k].Kind != PartKind.None) return false;
             p.Parts[k] = new Part { Kind = kind, M = m, Vol = VolumeOf(kind) };
+            PartSignal(fx, fy, PartKind.None, kind, 60);
             if (Solid(p.Parts[k])) PushWaterOut(p, k);
             AfterPartsChanged(fx, fy);
             return true;
@@ -57,6 +58,7 @@ namespace Xianxia.Rules
             var p = Get(BigOf(fx, fy)); if (p == null) return got;
             int k = LocalOf(fx, fy); var part = p.Parts[k]; if (part.Kind == PartKind.None) return got;
             p.Parts[k] = default;
+            PartSignal(fx, fy, part.Kind, PartKind.None, 60);
             Add(got, part.M, part.Vol * Salvage);
             PileRaw(p, k, part.M, part.Vol * (1 - Salvage));
             SyncBig(p);
@@ -69,7 +71,7 @@ namespace Xianxia.Rules
         {
             var part = PartAt(fx, fy);
             if (part.Kind == PartKind.None || force < Strength(part.Kind, part.M)) return false;
-            Break(fx, fy); AfterPartsChanged(fx, fy);
+            Break(fx, fy); PartSignal(fx, fy, part.Kind, PartKind.None, 85); AfterPartsChanged(fx, fy);
             return true;
         }
 
@@ -78,6 +80,7 @@ namespace Xianxia.Rules
             var p = Get(BigOf(fx, fy)); if (p == null) return;
             int k = LocalOf(fx, fy); if (p.Parts[k].Kind != PartKind.Door || p.Parts[k].Open == open) return;
             p.Parts[k].Open = open;
+            Signals?.Emit(new Xianxia.Sense.Signal { X = fx + 0.5f, Y = fy + 0.5f, Sound = 45, Show = 1, What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Cell, Id = fy * FW + fx, Prop = "Open", From = !open, To = open } });
             if (!open) PushWaterOut(p, k);
             AfterPartsChanged(fx, fy);
         }
@@ -210,6 +213,16 @@ namespace Xianxia.Rules
             }
         }
 
+        // 2a：构件变了发信号（声音、看得见的变化）
+        void PartSignal(int fx, int fy, PartKind from, PartKind to, float db)
+        {
+            if (Signals == null) return;
+            Signals.Emit(new Xianxia.Sense.Signal { X = fx + 0.5f, Y = fy + 0.5f, Sound = db, Show = 1.5f,
+                What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Cell, Id = fy * FW + fx, Prop = "Parts", From = from, To = to } });
+        }
+        // 2a：声音、灵气、气味穿过一格实心构件衰减多少：墙材料定（dB）；灵气、气味走空气，同 WallPerm
+        public static float WallDb(Part p) => !Solid(p) ? 0 : p.Kind == PartKind.Door ? 20 : p.M switch { Mat.Stone => 45, Mat.Igneous => 45, Mat.Ore => 45, Mat.Soil => 35, Mat.Gravel => 35, Mat.Wood => 25, Mat.Thatch => 12, _ => 30 };
+
         // 两点之间有没有被实心格挡住（不算两端），给阶段 2 的视线、声音用
         public bool LineBlocked(int ax, int ay, int bx, int by)
         {
```

### 2a 感知：场景（光、树冠、视线、声路）、感知规则（看、听、闻、神识）、Look 并入
```diff
diff --git a/Core/Body/BodyRules.Mind.cs b/Core/Body/BodyRules.Mind.cs
index 9843b56..585872f 100644
--- a/Core/Body/BodyRules.Mind.cs
+++ b/Core/Body/BodyRules.Mind.cs
@@ -1,5 +1,5 @@
 // 身体规则 · 神识与心魔誓
-//   眼睛：范围内看得见人在哪、大致年纪（在做什么由表现层另记）；修为看不见。
+//   眼睛（2a 并入感知）：按 Sense.Perception 的视线、光、清晰度看；认得出是哪类才看得出大致年纪，认得出是谁才有 Id；修为看不见。
 //   神识：花灵气（散回天地）探查，力道 = 投入 × 神识 / 100 ÷ 距离衰减；压过护体（存量 × (1+ρ)）才看得透；对方体内有灵气就察觉。随身之物探不到。
 //   心魔誓：天道记下誓言；违背就心魔 +1（冲关成功率减半，永不消退）。发不发、守不守由人定。
 using System;
@@ -8,17 +8,19 @@ using Xianxia.Rules;
 
 namespace Xianxia.Body
 {
-    public sealed class Sight { public int Id; public float X, Y; public int Age; }
+    public sealed class Sight { public int Id; public float X, Y; public int Age; public Xianxia.Sense.Grade Grade; public float Clarity; }
     public sealed class ProbeResult { public bool Through; public bool Cultivator; public int Realm; public float CapSum, Rho; }
 
     public static partial class BodyRules
     {
-        public const float EyeRange = 12;   // 格
-
-        public static Sight Look(Body a, Body b)
+        // 看一个人：认得出是哪类（一个人）才返回；scene 可复用（同一时刻看多人时）
+        public static Sight Look(Body a, Body b, WorldField w, Xianxia.Sense.Scene scene = null)
         {
-            if (a == null || b == null || a == b || !a.Alive || !b.Alive || Dist(a, b) > EyeRange) return null;
-            return new Sight { Id = b.Id, X = b.X, Y = b.Y, Age = (int)b.Age };
+            if (a == null || b == null || a == b || !a.Alive || !b.Alive) return null;
+            float c = Xianxia.Sense.Perception.SeeBody(scene ?? new Xianxia.Sense.Scene(w), a, b, out _);
+            var g = Xianxia.Sense.Organs.GradeOf(c);
+            if (g < Xianxia.Sense.Grade.Kind) return null;
+            return new Sight { Id = g >= Xianxia.Sense.Grade.Who ? b.Id : 0, X = b.X, Y = b.Y, Age = (int)b.Age, Grade = g, Clarity = c };
         }
 
         public static float Guard(Body b) => b.Qi * (1 + b.Rho);
diff --git a/Core/Sense/Percept.cs b/Core/Sense/Percept.cs
new file mode 100644
index 0000000..2f42379
--- /dev/null
+++ b/Core/Sense/Percept.cs
@@ -0,0 +1,21 @@
+// 感知（阶段 2a）之结果：某时、某处、哪个感官、收到的是什么状态或变化、多清楚。
+//   辨认层次由清晰度定：Something 只知那里有东西（在动 / 有声 / 有味 / 有灵气扰动）；Kind 知道是哪类（一个人、一只狼）和哪种属性在变；Who 才知道是谁、哪样东西。
+//   没有事件标签；没有想法、知识、包里的东西。
+namespace Xianxia.Sense
+{
+    public enum Channel : byte { Light, Sound, Scent, Qi }
+
+    public sealed class Percept
+    {
+        public long Tick; public Channel By;
+        public float X, Y;                  // 米
+        public float Level, Clarity; public Grade Grade;
+        public bool Body;                   // 看见 / 闻到的是一个活着的身体本身（状态），不是变化
+        public int Kind = int.MinValue;     // ≥ Kind：身体的物种（-1 人）
+        public int Who;                     // ≥ Who：身体 Id
+        public Change What;                 // ≥ Kind：变化的属性；≥ Who：连同哪样、从什么变成什么
+        public object Said;                 // ≥ Kind：听清的话
+        public Trace Trace;                 // 看见的地面痕迹（≥ Kind 才有内容；Who 才知道谁留的）
+        public int Age = -1;                // ≥ Kind：看得出大致年纪
+    }
+}
diff --git a/Core/Sense/Perception.cs b/Core/Sense/Perception.cs
new file mode 100644
index 0000000..6435e28
--- /dev/null
+++ b/Core/Sense/Perception.cs
@@ -0,0 +1,187 @@
+// 感知（阶段 2a）之规则：信号传到感官，过阈值就收到。
+//   光：看见 = 眼力 × 目标处的光 × 目标大小 / 距离 × 树叶透光；地势或实心构件挡住就看不见。
+//   声：收到的声级 = 1 m 处声级 − 20 lg 距离 − AirDb × 距离 − 墙（按材料 dB）− 地势绕射；清晰度 = 超出听阈的振幅比。睡着的人听到了就醒（惊醒）。
+//   味：顺风成羽流——下风处浓度 = 源强 /（风速 × σ²）× 横向高斯，σ = 1 + 0.25 × 顺风距离；上风只剩几米内的扩散；墙按空气透过率 WallPerm。
+//   灵气扰动：只有神识收得到；强度 = 扰动量 × 神识 / 100 ÷ 距离衰减（与神识探查同一衰减）；实心构件、地势按 WallPerm 挡（与灵气的形状一致）。
+using System;
+using System.Collections.Generic;
+using Xianxia.Rules;
+using Xianxia.Body;
+
+namespace Xianxia.Sense
+{
+    using Body = Xianxia.Body.Body;
+
+    public static class Perception
+    {
+        public const float MaxSize = 3;        // 找看得见的身体时按最大 3 m 估范围
+        public const float TraceDepthSeen = 0.01f;   // 痕迹深过 1 cm 就和地面一样显眼；浅的按比例淡
+
+        static float Mz(Scene sc, Body b) => sc.Ground(BodyRules.Mx(b), BodyRules.My(b)) + Organs.EyeHeight(b);
+
+        // 看一个身体：返回清晰度（0 = 看不见）
+        public static float SeeBody(Scene sc, Body me, Body b, out float level)
+        {
+            level = 0;
+            if (me == b || !b.Alive || !me.Alive) return 0;
+            float eye = Organs.Eye(me); if (eye <= 0) return 0;
+            float mx = BodyRules.Mx(me), my = BodyRules.My(me), bx = BodyRules.Mx(b), by = BodyRules.My(b);
+            float d = Math.Max(0.5f, Dist(mx, my, bx, by)), size = Organs.Size(b);
+            level = sc.LightAt(bx, by);
+            float c = eye * level * size / d; if (c < 1) return 0;
+            var p = sc.Path(mx, my, Mz(sc, me), bx, by, sc.Ground(bx, by) + size / 2);
+            if (p.Ground || p.Walls > 0) return 0;
+            return c * MathF.Exp(-p.Leaf);
+        }
+
+        public static List<Percept> Of(Scene sc, Body me)
+        {
+            var into = new List<Percept>();
+            if (me == null || !me.Alive) return into;
+            var w = sc.W; float mx = BodyRules.Mx(me), my = BodyRules.My(me), mz = Mz(sc, me);
+            float eye = Organs.Eye(me), floor = Organs.Ear(me), nose = Organs.Nose(me), shen = Organs.Shen(me);
+
+            // ---------- 看：身体、火、地面痕迹 ----------
+            if (eye > 0)
+            {
+                float range = eye * sc.MaxLight * MaxSize;
+                var near = new List<Body>(); sc.BodiesNear(mx, my, range, near);
+                foreach (var b in near)
+                {
+                    float c = SeeBody(sc, me, b, out float lv); if (c < 1) continue;
+                    var g = Organs.GradeOf(c);
+                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = BodyRules.Mx(b), Y = BodyRules.My(b), Level = lv, Clarity = c, Grade = g, Body = true,
+                        Kind = g >= Grade.Kind ? b.Species : int.MinValue, Age = g >= Grade.Kind ? (int)b.Age : -1, Who = g >= Grade.Who ? b.Id : 0 });
+                }
+                foreach (var f in sc.Fires)
+                {
+                    float fx = f.Fx + 0.5f, fy = f.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, fx, fy));
+                    float c = eye * sc.LightAt(fx, fy) * Matter.Size(f) / d; if (c < 1) continue;
+                    var p = sc.Path(mx, my, mz, fx, fy, sc.Ground(fx, fy) + 0.3f); if (p.Ground || p.Walls > 0) continue;
+                    c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
+                    var g = Organs.GradeOf(c);
+                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = fx, Y = fy, Clarity = c, Grade = g, What = State(new Change { Of = Subject.Thing, Id = f.Id, Prop = "Burning", To = true }, g) });
+                }
+                if (sc.S != null) SeeTraces(sc, me, eye, mx, my, mz, into);
+            }
+
+            // ---------- 信号：声、看得见的变化、灵气扰动 ----------
+            float reach = Math.Max(Math.Max(1200, eye * sc.MaxLight * MaxSize), QiRules.ShenshiMaxRange);
+            var sigs = new List<Signal>(); w.Signals.Near(mx, my, reach, sigs);
+            foreach (var s in sigs)
+            {
+                if (s.Src == me.Id && s.Src != 0) continue;
+                float d = Math.Max(1, Dist(mx, my, s.X, s.Y)), sz = sc.Ground(s.X, s.Y) + 1;
+                PathInfo? path = null;
+                PathInfo P() => path ??= sc.Path(mx, my, mz, s.X, s.Y, sz);
+                if (s.Sound > 0)
+                {
+                    float r0 = s.Sound - 20 * MathF.Log10(d) - Scene.AirDb * d;
+                    if (r0 >= floor)
+                    {
+                        var p = P(); float r = r0 - p.WallDb - (p.Ground ? Scene.GroundDb : 0);
+                        float c = MathF.Pow(10, (r - floor) / 20);
+                        if (c >= 1)
+                        {
+                            into.Add(FromSignal(s, Channel.Sound, r, c, w.Tick, true));
+                            if (me.Asleep) me.Asleep = false;   // 惊醒：身体的反射，不是意志
+                        }
+                    }
+                }
+                if (s.Show > 0 && eye > 0)
+                {
+                    float c = eye * sc.LightAt(s.X, s.Y) * s.Show / d;
+                    if (c >= 1) { var p = P(); if (!p.Ground && p.Walls == 0) { c *= MathF.Exp(-p.Leaf); if (c >= 1) into.Add(FromSignal(s, Channel.Light, c, c, w.Tick, false)); } }
+                }
+                if (s.Qi > 0 && shen > 0 && d <= QiRules.ShenshiMaxRange)
+                {
+                    float r0 = s.Qi * shen / 100f / QiRules.DistFactor(d), c = r0 / Organs.QiFloor;
+                    if (c >= 1)
+                    {
+                        var p = P(); float perm = MathF.Pow(Shape.WallPerm, p.Walls + (p.Ground ? 1 : 0));
+                        c *= perm; if (c >= 1) into.Add(FromSignal(s, Channel.Qi, r0 * perm, c, w.Tick, false));
+                    }
+                }
+            }
+
+            // ---------- 闻 ----------
+            if (nose > 0 && sc.MaxSmell > 0)
+            {
+                float u = Scene.WindMs * Math.Max(0.1f, w.Climate != null && Shape.InFine((int)mx, (int)my) ? w.Climate.WindSpeed(Shape.BigOf((int)mx, (int)my), sc.Month) : 1);
+                float sig = MathF.Sqrt(sc.MaxSmell * nose / (u * Organs.NoseFloor)), r = Math.Min(3000, (sig - 1) / 0.25f + 10);
+                var sm = new List<Smell>(); sc.SmellsNear(mx, my, r, sm);
+                foreach (var s in sm)
+                {
+                    if (s.Body == me) continue;
+                    float conc = Plume(s.Q, s.X, s.Y, mx, my, sc.WindDir, u), c = conc * nose / Organs.NoseFloor;
+                    if (c < 1) continue;
+                    var p = sc.Path(mx, my, mz, s.X, s.Y, sc.Ground(s.X, s.Y) + 0.5f);
+                    c *= MathF.Pow(Shape.WallPerm, p.Walls); if (c < 1) continue;
+                    var g = Organs.GradeOf(c);
+                    var pc = new Percept { Tick = w.Tick, By = Channel.Scent, X = s.X, Y = s.Y, Level = conc, Clarity = c, Grade = g };
+                    if (s.Body != null) { pc.Body = true; if (g >= Grade.Kind) pc.Kind = s.Body.Species; if (g >= Grade.Who) pc.Who = s.Body.Id; }
+                    else pc.What = State(new Change { Of = Subject.Thing, Id = s.Thing.Id, Prop = s.Prop }, g);
+                    into.Add(pc);
+                }
+            }
+            return into;
+        }
+
+        // 一群感知者在同一时刻各自感知（并行；每人只改自己的醒睡）
+        public static List<Percept>[] All(Scene sc, IList<Body> who)
+        {
+            var r = new List<Percept>[who.Count];
+            Par.For(0, who.Count, i => r[i] = Of(sc, who[i]));
+            return r;
+        }
+
+        // 下风处的浓度（源强 kg/月；风向是风吹去的方向）
+        public static float Plume(float q, float sx, float sy, float x, float y, (float dx, float dy) wind, float u)
+        {
+            float rx = x - sx, ry = y - sy, along = rx * wind.dx + ry * wind.dy, d = MathF.Sqrt(rx * rx + ry * ry);
+            if (along > 0)
+            {
+                float cross2 = Math.Max(0, d * d - along * along), sg = 1 + 0.25f * along;
+                return q / (u * sg * sg) * MathF.Exp(-cross2 / (2 * sg * sg));
+            }
+            return q / u * MathF.Exp(-d / 2);   // 上风：只有几米内的扩散
+        }
+
+        static Percept FromSignal(Signal s, Channel by, float level, float c, long tick, bool sound)
+        {
+            var g = Organs.GradeOf(c);
+            var p = new Percept { Tick = tick, By = by, X = s.X, Y = s.Y, Level = level, Clarity = c, Grade = g, What = State(s.What, g) };
+            if (s.Src != 0 && g >= Grade.Kind) p.Kind = s.SrcKind;
+            if (s.Src != 0 && g >= Grade.Who) p.Who = s.Src;
+            if (sound && g >= Grade.Kind) p.Said = s.Said;
+            return p;
+        }
+        static Change State(Change ch, Grade g) => ch == null || g < Grade.Kind ? null : g >= Grade.Who ? ch : ch.Blur();
+
+        static void SeeTraces(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
+        {
+            float maxL = sc.MaxLight, r = eye * maxL * 1.5f;   // 最大的痕迹按 1.5 m 估
+            int bx0 = Math.Max(0, (int)((mx - r) / WorldField.CellMeters)), bx1 = Math.Min(WorldField.GW - 1, (int)((mx + r) / WorldField.CellMeters));
+            int by0 = Math.Max(0, (int)((my - r) / WorldField.CellMeters)), by1 = Math.Min(WorldField.GH - 1, (int)((my + r) / WorldField.CellMeters));
+            if (sc.S.Traces.Count == 0) return;
+            for (int by = by0; by <= by1; by++)
+                for (int bx = bx0; bx <= bx1; bx++)
+                {
+                    if (!sc.S.Traces.TryGetValue(WorldField.Idx(bx, by), out var l)) continue;
+                    foreach (var t in l)
+                    {
+                        float tx = t.Fx + 0.5f, ty = t.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, tx, ty));
+                        float c = eye * sc.LightAt(tx, ty) * t.Size * Math.Min(1, t.Depth / TraceDepthSeen) / d; if (c < 1) continue;
+                        var p = sc.Path(mx, my, mz, tx, ty, sc.Ground(tx, ty) + 0.05f); if (p.Ground || p.Walls > 0) continue;
+                        c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
+                        var g = Organs.GradeOf(c);
+                        Trace seen = null;
+                        if (g >= Grade.Kind) seen = new Trace { Fx = t.Fx, Fy = t.Fy, Is = t.Is, Depth = t.Depth, Size = t.Size, Dx = t.Dx, Dy = t.Dy, Tick = t.Tick, SrcKind = t.SrcKind, Src = g >= Grade.Who ? t.Src : 0 };
+                        into.Add(new Percept { Tick = sc.W.Tick, By = Channel.Light, X = tx, Y = ty, Clarity = c, Grade = g, Trace = seen });
+                    }
+                }
+        }
+
+        static float Dist(float ax, float ay, float bx, float by) { float dx = bx - ax, dy = by - ay; return MathF.Sqrt(dx * dx + dy * dy); }
+    }
+}
diff --git a/Core/Sense/Scene.cs b/Core/Sense/Scene.cs
new file mode 100644
index 0000000..f2a4c1a
--- /dev/null
+++ b/Core/Sense/Scene.cs
@@ -0,0 +1,142 @@
+// 感知（阶段 2a）之场景：一次感知（某一时刻）要读的世界状态——身体、火、气味源按 160 m 分桶；光照、树冠、视线、声路。
+//   只读世界；建一次，给许多感知者并行用。
+using System;
+using System.Collections.Generic;
+using Xianxia.Rules;
+using Xianxia.Body;
+
+namespace Xianxia.Sense
+{
+    using Body = Xianxia.Body.Body;
+
+    public struct Smell { public float X, Y, Q; public Body Body; public Thing Thing; public string Prop; }
+
+    // 两点之间的路上有什么
+    public struct PathInfo { public bool Ground; public int Walls; public float WallDb; public float Leaf; }
+
+    public sealed class Scene
+    {
+        // ---------- 物理参数（起调） ----------
+        public const float RoofK = 0.1f;        // 屋顶下的天光比例
+        public const float FireK = 1.5f;        // 火光：FireK × 可燃料 kg^(2/3) / (距离² + 1)
+        public const float ScentBody = 0.002f;  // 活物每 kg 体重的气味源强（每月）
+        public const float SmokeK = 0.5f;       // 烟：每 kg^(2/3) 燃料的源强
+        public const float AirDb = 0.01f;       // 声音在空气、地面上每米额外衰减 dB
+        public const float GroundDb = 15;       // 地势挡住：绕射损失 dB
+        public const float WindMs = 3;          // 风速倍数 1 = 3 m/s
+        public const float TallPlant = 1.5f;    // 比这高的植物挡视线
+
+        public readonly WorldField W; public readonly Shape S;
+        public readonly float SkyLight; public readonly int Month;
+        public readonly (float dx, float dy) WindDir;
+        public readonly List<Thing> Fires = new List<Thing>();
+        public float MaxSmell;
+        readonly Dictionary<long, List<Body>> _bodies = new Dictionary<long, List<Body>>();
+        readonly Dictionary<long, List<Smell>> _smells = new Dictionary<long, List<Smell>>();
+        readonly float[] _leaf;
+
+        public Scene(WorldField w, IEnumerable<Body> bodies = null)
+        {
+            W = w; S = w.Shape; Month = w.Month; SkyLight = Sky(w.Hour); WindDir = Climate.WindDir(Month);
+            _leaf = new float[WorldField.GW * WorldField.GH]; Array.Fill(_leaf, float.NaN);
+            if (bodies != null)
+                foreach (var b in bodies)
+                {
+                    if (!b.Alive) continue;
+                    float x = BodyRules.Mx(b), y = BodyRules.My(b);
+                    Put(_bodies, x, y, b);
+                    AddSmell(new Smell { X = x, Y = y, Q = ScentBody * b.Mass, Body = b });
+                }
+            if (w.Matter != null)
+                foreach (var t in w.Matter.All)
+                {
+                    if (t.At != Where.Ground || t.Sealed) continue;
+                    float x = t.Fx + 0.5f, y = t.Fy + 0.5f;
+                    if (t.Burning) { Fires.Add(t); AddSmell(new Smell { X = x, Y = y, Q = SmokeK * MathF.Pow(t.FuelMass, 2 / 3f), Thing = t, Prop = "Burning" }); }
+                    float rot = Matter.RotRate(t, w.Matter.AirTemp(t, Month));
+                    if (rot > 1e-4f) AddSmell(new Smell { X = x, Y = y, Q = rot, Thing = t, Prop = "C" });
+                }
+        }
+
+        void AddSmell(Smell s) { Put(_smells, s.X, s.Y, s); if (s.Q > MaxSmell) MaxSmell = s.Q; }
+        static void Put<TV>(Dictionary<long, List<TV>> d, float x, float y, TV v)
+        {
+            long k = Signals.Key((int)MathF.Floor(x / Signals.Bucket), (int)MathF.Floor(y / Signals.Bucket));
+            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<TV>(); l.Add(v);
+        }
+        static void Near<TV>(Dictionary<long, List<TV>> d, float x, float y, float r, List<TV> into)
+        {
+            int x0 = (int)MathF.Floor((x - r) / Signals.Bucket), x1 = (int)MathF.Floor((x + r) / Signals.Bucket);
+            int y0 = (int)MathF.Floor((y - r) / Signals.Bucket), y1 = (int)MathF.Floor((y + r) / Signals.Bucket);
+            for (int by = y0; by <= y1; by++) for (int bx = x0; bx <= x1; bx++) if (d.TryGetValue(Signals.Key(bx, by), out var l)) into.AddRange(l);
+        }
+        public void BodiesNear(float x, float y, float r, List<Body> into) => Near(_bodies, x, y, r, into);
+        public void SmellsNear(float x, float y, float r, List<Smell> into) => Near(_smells, x, y, r, into);
+
+        // ---------- 光 ----------
+        // 天光：太阳在地平线上按高度角，下去了剩星月光
+        public static float Sky(float hour)
+        {
+            float s = MathF.Sin(MathF.PI * (hour - 6) / 12);
+            return s > 0 ? Math.Min(1, 0.02f + 3 * s) : 0.01f;
+        }
+        // (x, y) 米处的光：天光 × 树冠透光 × 屋顶 + 附近的火光
+        public float LightAt(float x, float y)
+        {
+            int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
+            float l = SkyLight;
+            if (Shape.InFine(fx, fy))
+            {
+                l *= MathF.Exp(-Canopy(Shape.BigOf(fx, fy)));
+                if (S != null && S.RoomAt(fx, fy) > 0) l *= RoofK;
+            }
+            foreach (var f in Fires)
+            {
+                float dx = f.Fx + 0.5f - x, dy = f.Fy + 0.5f - y;
+                l += FireK * MathF.Pow(f.FuelMass, 2 / 3f) / (dx * dx + dy * dy + 1);
+            }
+            return l;
+        }
+        public float MaxLight { get { float l = SkyLight; foreach (var f in Fires) l += FireK * MathF.Pow(f.FuelMass, 2 / 3f); return l; } }
+
+        // 高过人眼的植物的叶量（Biota 遮光同一算法 LeafK × 干重 / 面积）
+        float Leaf(int big)
+        {
+            float v = _leaf[big]; if (!float.IsNaN(v)) return v;
+            float k = 0; var L = W.Biota;
+            if (L != null) for (int s = 0; s < Xianxia.Life.Biota.NS; s++) { var sp = Xianxia.Life.Biota.Sp[s]; if (sp.Plant && sp.Height > TallPlant) k += sp.LeafK * L.Mass[s][big] / Xianxia.Life.Biota.Area; }
+            _leaf[big] = k; return k;
+        }
+        public float Canopy(int big) => Leaf(big);
+
+        public float Ground(float x, float y) => S != null ? S.SurfaceAt(Math.Clamp((int)MathF.Floor(x), 0, Shape.FW - 1), Math.Clamp((int)MathF.Floor(y), 0, Shape.FH - 1)) : 0;
+
+        // 从 (ax, ay, az) 到 (bx, by, bz)（米，z 为绝对高度）：地势挡没挡、穿过几格实心构件、累计多少 dB、穿过多少树叶（叶量 × 格数）
+        public PathInfo Path(float ax, float ay, float az, float bx, float by, float bz)
+        {
+            var r = new PathInfo();
+            float dx = bx - ax, dy = by - ay, d = MathF.Sqrt(dx * dx + dy * dy);
+            if (d < 1e-3f) return r;
+            int n = (int)MathF.Ceiling(d / 0.5f); float step = d / n;
+            int sx = (int)MathF.Floor(ax), sy = (int)MathF.Floor(ay), ex = (int)MathF.Floor(bx), ey = (int)MathF.Floor(by);
+            int lx = sx, ly = sy; int gEvery = Math.Max(1, n / 64);
+            for (int i = 1; i < n; i++)
+            {
+                float f = (float)i / n, x = ax + dx * f, y = ay + dy * f;
+                int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
+                if (!Shape.InFine(fx, fy)) continue;
+                int big = Shape.BigOf(fx, fy);
+                r.Leaf += Leaf(big) * step / WorldField.CellMeters;
+                bool newCell = fx != lx || fy != ly; lx = fx; ly = fy;
+                bool end = (fx == sx && fy == sy) || (fx == ex && fy == ey);
+                if (newCell && !end && S != null && S.Owned[big])
+                {
+                    var p = S.PartAt(fx, fy);
+                    if (Shape.Solid(p)) { r.Walls++; r.WallDb += Shape.WallDb(p); }
+                }
+                if (!r.Ground && i % gEvery == 0 && !end && Ground(x, y) > az + (bz - az) * f) r.Ground = true;
+            }
+            return r;
+        }
+    }
+}
diff --git a/Tests/LifeTests.cs b/Tests/LifeTests.cs
index a2a2e5f..ed66d3a 100644
--- a/Tests/LifeTests.cs
+++ b/Tests/LifeTests.cs
@@ -123,8 +123,8 @@ public static class LifeTests
         {
             var w = BTH.W; var bs = new Bodies();
             var m = BTH.Person(bs, 30, 30, 20, BTH.None(), 0);
-            T.True(BodyRules.Look(m, BTH.Person(bs, 35, 30, 20, BTH.None(), 0)) != null, "看得见");
-            T.True(BodyRules.Look(m, BTH.Person(bs, 30 + BodyRules.EyeRange + 1, 30, 20, BTH.None(), 0)) == null, "太远");
+            T.True(BodyRules.Look(m, BTH.Person(bs, 33, 30, 20, BTH.None(), 0), w) != null, "看得见");
+            T.True(BodyRules.Look(m, BTH.Person(bs, 30 + 13, 30, 20, BTH.None(), 0), w) == null, "太远");
             var a = BTH.Cultivator(bs, 30, 30); var b = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
             T.True(BodyRules.Probe(m, b, 5, w) == null, "凡人没神识");
             double t0 = BTH.Total(w, bs);
```

### 2a 感知：无头测试 1–8；路径按动过的大格细走、别处粗走；Look 测试改在平地上
```diff
diff --git a/Core/Rules/Matter.Sense.cs b/Core/Rules/Matter.Sense.cs
index c6abe11..4467a24 100644
--- a/Core/Rules/Matter.Sense.cs
+++ b/Core/Rules/Matter.Sense.cs
@@ -8,6 +8,7 @@ namespace Xianxia.Rules
     public sealed partial class Matter
     {
         public Signals Sig => _f?.Signals;
+        public const float HandSize = 0.5f;   // 交接时手、臂在动：看得见的变化最少有手那么大
         public static float Size(Thing t) => Math.Max(0.05f, MathF.Cbrt(Math.Max(0, t.Volume)));
 
         void Emit(int fx, int fy, Signal s) { if (Sig == null) return; s.X = fx + 0.5f; s.Y = fy + 0.5f; s.Tick = _f.Tick; Sig.Emit(s); }
@@ -18,7 +19,7 @@ namespace Xianxia.Rules
             var from = (t.At, t.Holder);
             t.At = at; t.Holder = at == Where.Ground ? 0 : holder; t.Fx = fx; t.Fy = fy;
             if (at == Where.Ground && S != null) S.Touch(Shape.BigOf(fx, fy));
-            if (from.Holder != t.Holder) Emit(fx, fy, new Signal { Show = Size(t), Sound = 30, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from.Holder, To = t.Holder } });
+            if (from.Holder != t.Holder) Emit(fx, fy, new Signal { Show = Math.Max(Size(t), HandSize), Sound = 30, What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", From = from.Holder, To = t.Holder } });
             if (from.At != t.At) Emit(fx, fy, new Signal { Show = Size(t), What = new Change { Of = Subject.Thing, Id = t.Id, Prop = "At", From = from.At, To = t.At } });
         }
 
diff --git a/Core/Sense/Perception.cs b/Core/Sense/Perception.cs
index 6435e28..9e67fd9 100644
--- a/Core/Sense/Perception.cs
+++ b/Core/Sense/Perception.cs
@@ -14,7 +14,6 @@ namespace Xianxia.Sense
 
     public static class Perception
     {
-        public const float MaxSize = 3;        // 找看得见的身体时按最大 3 m 估范围
         public const float TraceDepthSeen = 0.01f;   // 痕迹深过 1 cm 就和地面一样显眼；浅的按比例淡
 
         static float Mz(Scene sc, Body b) => sc.Ground(BodyRules.Mx(b), BodyRules.My(b)) + Organs.EyeHeight(b);
@@ -44,7 +43,7 @@ namespace Xianxia.Sense
             // ---------- 看：身体、火、地面痕迹 ----------
             if (eye > 0)
             {
-                float range = eye * sc.MaxLight * MaxSize;
+                float range = eye * sc.MaxLight * sc.MaxBody;
                 var near = new List<Body>(); sc.BodiesNear(mx, my, range, near);
                 foreach (var b in near)
                 {
@@ -66,7 +65,7 @@ namespace Xianxia.Sense
             }
 
             // ---------- 信号：声、看得见的变化、灵气扰动 ----------
-            float reach = Math.Max(Math.Max(1200, eye * sc.MaxLight * MaxSize), QiRules.ShenshiMaxRange);
+            float reach = Math.Max(Math.Max(1200, eye * sc.MaxLight * 2), QiRules.ShenshiMaxRange);
             var sigs = new List<Signal>(); w.Signals.Near(mx, my, reach, sigs);
             foreach (var s in sigs)
             {
@@ -160,14 +159,28 @@ namespace Xianxia.Sense
 
         static void SeeTraces(Scene sc, Body me, float eye, float mx, float my, float mz, List<Percept> into)
         {
-            float maxL = sc.MaxLight, r = eye * maxL * 1.5f;   // 最大的痕迹按 1.5 m 估
+            float r = eye * sc.MaxLight * Traces.MaxSize;
+            if (sc.S.Traces.Count == 0) return;
+            if (sc.S.Traces.Count < (2 * r / WorldField.CellMeters + 1) * (2 * r / WorldField.CellMeters + 1))
+            {   // 痕迹稀：直接过一遍有痕迹的大格
+                foreach (var kv in sc.S.Traces)
+                {
+                    float cx = (kv.Key % WorldField.GW + 0.5f) * WorldField.CellMeters, cy = (kv.Key / WorldField.GW + 0.5f) * WorldField.CellMeters;
+                    if (Math.Abs(cx - mx) > r + 10 || Math.Abs(cy - my) > r + 10) continue;
+                    SeeTraceList(sc, eye, mx, my, mz, kv.Value, into);
+                }
+                return;
+            }
             int bx0 = Math.Max(0, (int)((mx - r) / WorldField.CellMeters)), bx1 = Math.Min(WorldField.GW - 1, (int)((mx + r) / WorldField.CellMeters));
             int by0 = Math.Max(0, (int)((my - r) / WorldField.CellMeters)), by1 = Math.Min(WorldField.GH - 1, (int)((my + r) / WorldField.CellMeters));
-            if (sc.S.Traces.Count == 0) return;
             for (int by = by0; by <= by1; by++)
                 for (int bx = bx0; bx <= bx1; bx++)
                 {
-                    if (!sc.S.Traces.TryGetValue(WorldField.Idx(bx, by), out var l)) continue;
+                    if (sc.S.Traces.TryGetValue(WorldField.Idx(bx, by), out var l)) SeeTraceList(sc, eye, mx, my, mz, l, into);
+                }
+        }
+        static void SeeTraceList(Scene sc, float eye, float mx, float my, float mz, List<Trace> l, List<Percept> into)
+        {
                     foreach (var t in l)
                     {
                         float tx = t.Fx + 0.5f, ty = t.Fy + 0.5f, d = Math.Max(0.5f, Dist(mx, my, tx, ty));
@@ -179,7 +192,6 @@ namespace Xianxia.Sense
                         if (g >= Grade.Kind) seen = new Trace { Fx = t.Fx, Fy = t.Fy, Is = t.Is, Depth = t.Depth, Size = t.Size, Dx = t.Dx, Dy = t.Dy, Tick = t.Tick, SrcKind = t.SrcKind, Src = g >= Grade.Who ? t.Src : 0 };
                         into.Add(new Percept { Tick = sc.W.Tick, By = Channel.Light, X = tx, Y = ty, Clarity = c, Grade = g, Trace = seen });
                     }
-                }
         }
 
         static float Dist(float ax, float ay, float bx, float by) { float dx = bx - ax, dy = by - ay; return MathF.Sqrt(dx * dx + dy * dy); }
diff --git a/Core/Sense/Scene.cs b/Core/Sense/Scene.cs
index f2a4c1a..50e7732 100644
--- a/Core/Sense/Scene.cs
+++ b/Core/Sense/Scene.cs
@@ -44,7 +44,7 @@ namespace Xianxia.Sense
                 {
                     if (!b.Alive) continue;
                     float x = BodyRules.Mx(b), y = BodyRules.My(b);
-                    Put(_bodies, x, y, b);
+                    Put(_bodies, x, y, b); MaxBody = Math.Max(MaxBody, Organs.Size(b));
                     AddSmell(new Smell { X = x, Y = y, Q = ScentBody * b.Mass, Body = b });
                 }
             if (w.Matter != null)
@@ -97,7 +97,9 @@ namespace Xianxia.Sense
             }
             return l;
         }
-        public float MaxLight { get { float l = SkyLight; foreach (var f in Fires) l += FireK * MathF.Pow(f.FuelMass, 2 / 3f); return l; } }
+        // 找候选用的最亮处估计：天光 + 最旺的一处火在 1 m 外的光（火堆之间互相叠加的少见情形不计）
+        public float MaxLight { get { float m = 0; foreach (var f in Fires) m = Math.Max(m, FireK * MathF.Pow(f.FuelMass, 2 / 3f) / 2); return SkyLight + m; } }
+        public float MaxBody = 0.1f;   // 场景里最大的身体（米），定找候选的范围
 
         // 高过人眼的植物的叶量（Biota 遮光同一算法 LeafK × 干重 / 面积）
         float Leaf(int big)
@@ -117,12 +119,17 @@ namespace Xianxia.Sense
             var r = new PathInfo();
             float dx = bx - ax, dy = by - ay, d = MathF.Sqrt(dx * dx + dy * dy);
             if (d < 1e-3f) return r;
-            int n = (int)MathF.Ceiling(d / 0.5f); float step = d / n;
+            // 走一遍：动过的大格里 0.5 m 一步（查构件），别处 5 m 一步（地势、树叶都按大格变）；地势至多查约 64 处
             int sx = (int)MathF.Floor(ax), sy = (int)MathF.Floor(ay), ex = (int)MathF.Floor(bx), ey = (int)MathF.Floor(by);
-            int lx = sx, ly = sy; int gEvery = Math.Max(1, n / 64);
-            for (int i = 1; i < n; i++)
+            int lx = sx, ly = sy; float gStep = Math.Max(1, d / 64), nextG = gStep, t = 0;
+            while (true)
             {
-                float f = (float)i / n, x = ax + dx * f, y = ay + dy * f;
+                float x0 = ax + dx * t / d, y0 = ay + dy * t / d;
+                int cx = (int)MathF.Floor(x0), cy = (int)MathF.Floor(y0);
+                bool owned = S != null && Shape.InFine(cx, cy) && S.Owned[Shape.BigOf(cx, cy)];
+                float step = owned ? 0.5f : 5f;
+                t += step; if (t >= d) break;
+                float f = t / d, x = ax + dx * f, y = ay + dy * f;
                 int fx = (int)MathF.Floor(x), fy = (int)MathF.Floor(y);
                 if (!Shape.InFine(fx, fy)) continue;
                 int big = Shape.BigOf(fx, fy);
@@ -134,7 +141,7 @@ namespace Xianxia.Sense
                     var p = S.PartAt(fx, fy);
                     if (Shape.Solid(p)) { r.Walls++; r.WallDb += Shape.WallDb(p); }
                 }
-                if (!r.Ground && i % gEvery == 0 && !end && Ground(x, y) > az + (bz - az) * f) r.Ground = true;
+                if (!r.Ground && t >= nextG && !end) { nextG += gStep; if (Ground(x, y) > az + (bz - az) * f) r.Ground = true; }
             }
             return r;
         }
diff --git a/Core/Sense/Traces.cs b/Core/Sense/Traces.cs
index f257c97..e28d68c 100644
--- a/Core/Sense/Traces.cs
+++ b/Core/Sense/Traces.cs
@@ -27,12 +27,14 @@ namespace Xianxia.Sense
         public const float RainK = 1e-4f;      // 每 mm 雨冲掉的深浅（米）：一个月 100 mm 冲掉 1 cm
         public const float GrowK = 2e-4f;      // 每 kg/格 新长的干物质盖掉的深浅（米）
         public const float TrampleK = 0.005f;  // 再踩一脚磨掉的深浅（米）
-        public const float PrintK = 0.02f;     // 60 kg 的身体在土上踩出的深浅（米）
+        public const float PrintK = 0.02f;
+        public static float MaxSize = 1;       // 世上最大的痕迹（米），定找痕迹的范围；留痕时更新     // 60 kg 的身体在土上踩出的深浅（米）
 
         public static void Leave(Shape s, Trace t)
         {
             if (s == null || t.Depth <= 0 || !Shape.InFine(t.Fx, t.Fy)) return;
             int big = Shape.BigOf(t.Fx, t.Fy);
+            if (t.Size > MaxSize) MaxSize = t.Size;
             lock (s.Traces)
             {
                 if (!s.Traces.TryGetValue(big, out var l)) s.Traces[big] = l = new List<Trace>();
diff --git a/Tests/LifeTests.cs b/Tests/LifeTests.cs
index ed66d3a..8c627f7 100644
--- a/Tests/LifeTests.cs
+++ b/Tests/LifeTests.cs
@@ -123,8 +123,9 @@ public static class LifeTests
         {
             var w = BTH.W; var bs = new Bodies();
             var m = BTH.Person(bs, 30, 30, 20, BTH.None(), 0);
-            T.True(BodyRules.Look(m, BTH.Person(bs, 33, 30, 20, BTH.None(), 0), w) != null, "看得见");
-            T.True(BodyRules.Look(m, BTH.Person(bs, 30 + 13, 30, 20, BTH.None(), 0), w) == null, "太远");
+            var lm = BTH.Person(bs, 65, 57, 20, BTH.None(), 0);   // 2a：眼睛并入感知，在整平的平地上看（视线不被地势挡）
+            T.True(BodyRules.Look(lm, BTH.Person(bs, 68, 57, 20, BTH.None(), 0), SenseTests.W) != null, "看得见");
+            T.True(BodyRules.Look(lm, BTH.Person(bs, 65 + 13, 57, 20, BTH.None(), 0), SenseTests.W) == null, "太远");
             var a = BTH.Cultivator(bs, 30, 30); var b = BTH.Cultivator(bs, 30, 30, 1, 10, 10);
             T.True(BodyRules.Probe(m, b, 5, w) == null, "凡人没神识");
             double t0 = BTH.Total(w, bs);
diff --git a/Tests/SenseTests.cs b/Tests/SenseTests.cs
new file mode 100644
index 0000000..67e96b9
--- /dev/null
+++ b/Tests/SenseTests.cs
@@ -0,0 +1,180 @@
+// 阶段 2a 感知：无头测试（感知者由测试直接调用，意志在阶段 3）
+using System;
+using System.Collections.Generic;
+using Stopwatch = System.Diagnostics.Stopwatch;
+using System.Linq;
+using Xianxia.Rules;
+using Xianxia.Body;
+using Xianxia.Sense;
+
+public static class SenseTests
+{
+    static WorldField _w;
+    // 自己的世界：把 (60..140, 55..65) 大格整平成 100 m 高、1 m 厚土的平地（开局状态），视线只受测试摆的东西影响
+    public static WorldField W
+    {
+        get
+        {
+            if (_w != null) return _w;
+            _w = new WorldField { Seed = 6 }; _w.Init();
+            for (int y = 55; y <= 65; y++) for (int x = 60; x <= 140; x++) { _w.Terrain.SetHeight(x, y, 100); _w.Terrain.Soil[WorldField.Idx(x, y)] = 1; }
+            return _w;
+        }
+    }
+    static readonly Bodies Bs = new Bodies();
+    static Body At(float mx, float my) => BTH.Person(Bs, mx / 10, my / 10, 25, BTH.None(), 0);
+    static List<Percept> Sense(Body me, IEnumerable<Body> all = null) => Perception.Of(new Scene(W, all ?? Bs.All), me);
+
+    public static void Register()
+    {
+        T.Case("感知·墙与光：墙后看不见但听得见；夜里看不清，火光处看得见", () =>
+        {
+            var w = W; w.Hour = 12; w.Signals.Clear();
+            var a = At(800.5f, 600.5f); var b = At(806.5f, 600.5f);
+            T.True(Perception.SeeBody(new Scene(w, Bs.All), a, b, out _) >= Organs.WhoAt, "没墙时看得清");
+            for (int y = 595; y <= 605; y++) T.True(w.Shape.Place(803, y, PartKind.Wall, Mat.Wood), "砌墙");
+            T.Eq(0f, Perception.SeeBody(new Scene(w, Bs.All), a, b, out _), "墙后看不见");
+            w.Signals.Clear();   // 砌墙的声音散了
+            BodyRules.Speak(b, w, "喂", 80);
+            var heard = Sense(a).Where(p => p.By == Channel.Sound).ToList();
+            T.True(heard.Count == 1 && heard[0].Clarity >= 1, $"墙后听得见（{heard.Count}）");
+            T.True(Sense(a).All(p => !(p.By == Channel.Light && p.Body && p.X == BodyRules.Mx(b))), "看的结果里没有墙后的人");
+
+            var c = At(800.5f, 630.5f); var d = At(810.5f, 630.5f);
+            w.Hour = 0;
+            float night = Perception.SeeBody(new Scene(w, Bs.All), c, d, out _);
+            T.True(night < 1, $"夜里 10 m 看不见：{night:F2}");
+            var fire = w.Matter.Make(809, 630, (Comp.Fiber, 5)); fire.Burning = true;
+            float lit = Perception.SeeBody(new Scene(w, Bs.All), c, d, out _);
+            T.True(lit >= Organs.KindAt, $"火光旁看得出是个人：{lit:F2}");
+            T.True(Sense(c).Any(p => p.By == Channel.Light && p.What != null && p.What.Prop == "Burning"), "看见火");
+            w.Matter.Remove(fire); w.Hour = 12;
+        });
+
+        T.Case("感知·距离：越远越模糊——认出是谁、只辨「一个人」、只知有东西、看不见；树林挡视线", () =>
+        {
+            var w = W; w.Hour = 12;
+            var a = At(650.5f, 640.5f);
+            Grade G(float dist) { var b = At(650.5f + dist, 640.5f); var g = Organs.GradeOf(Perception.SeeBody(new Scene(w, Bs.All), a, b, out _)); b.Alive = false; return g; }
+            T.Eq(Grade.Who, G(10), "10 m");
+            T.Eq(Grade.Kind, G(60), "60 m");
+            T.Eq(Grade.Something, G(200), "200 m");
+            T.Eq(Grade.None, G(600), "600 m");
+            int pine = Array.FindIndex(Xianxia.Life.Species.All, s => s.Name == "松"), cell = WorldField.Idx(68, 64);
+            w.Biota.Mass[pine][cell] = 800;
+            T.Eq(Grade.None, G(60), "隔着一格松林");
+            w.Biota.Mass[pine][cell] = 0;
+            var near = At(655.5f, 640.5f); var s = Sense(a).FirstOrDefault(p => p.Body && p.By == Channel.Light && p.X == BodyRules.Mx(near));
+            T.True(s != null && s.Who == near.Id && s.Kind == -1, "认出是谁才有 Id");
+            near.Alive = false;
+        });
+
+        T.Case("感知·气味：顺风闻得到、逆风闻不到；尸体气味先浓后淡", () =>
+        {
+            var w = W; w.Tick = 5; w.Hour = 12;   // 6 月：东南风，吹向西北
+            var (wx, wy) = Climate.WindDir(w.Month);
+            var corpse = w.Matter.Make(900, 600, (Comp.Fat, 8), (Comp.Sugar, 2), (Comp.Fiber, 10), (Comp.Water, 50));
+            var down = At(900.5f + 30 * wx, 600.5f + 30 * wy); var up = At(900.5f - 30 * wx, 600.5f - 30 * wy);
+            float C(Body me) => Sense(me).Where(p => p.By == Channel.Scent && p.What != null || (p.By == Channel.Scent && !p.Body && p.X == 900.5f)).Select(p => p.Clarity).DefaultIfEmpty(0).Max();
+            float c0 = C(down);
+            T.True(c0 >= 1, $"下风 30 m 闻得到：{c0:F2}");
+            T.Eq(0f, C(up), "上风 30 m 闻不到");
+            float q0 = Matter.RotRate(corpse, w.Matter.AirTemp(corpse, w.Month));
+            for (int k = 0; k < 4; k++) { w.Matter.StepMonth(w.Month); w.Tick++; }
+            float q4 = w.Matter.All.Contains(corpse) ? Matter.RotRate(corpse, w.Matter.AirTemp(corpse, w.Month)) : 0;
+            w.Tick = 5; float c4 = C(down);
+            T.True(q4 < 0.3f * q0 && c4 < 0.5f * c0, $"四个月后淡了：源强 {q0:F2}→{q4:F2}，清晰度 {c0:F1}→{c4:F1}");
+            w.Matter.Remove(corpse); down.Alive = false; up.Alive = false;
+        });
+
+        T.Case("感知·痕迹：脚印看得见、下雨就淡、数月消失；挖土痕迹比脚印久", () =>
+        {
+            var w = W; w.Tick = 4; w.Hour = 12;
+            var b = At(700.5f, 620.5f); BodyRules.Walk(b, w, 72.05f, 62.05f);
+            w.Matter.Dig(705, 625, 0.3f);
+            List<Trace> Tr() => Enumerable.Range(0, 3).SelectMany(dx => Traces.At(w.Shape, WorldField.Idx(70 + dx, 62))).ToList();
+            var prints = Tr().Where(t => t.Is == Stuff.Print).ToList();
+            T.True(prints.Count >= 20, $"走 20 m 留下脚印：{prints.Count}");
+            T.True(Tr().Any(t => t.Is == Stuff.Loose && Math.Abs(t.Depth - 0.3f) < 1e-4), "挖过的土");
+            var obs = At(700.5f, 615.5f);
+            var seen = Sense(obs).Where(p => p.Trace != null && p.Trace.Is == Stuff.Print).ToList();
+            T.True(seen.Count > 0 && seen.All(p => p.Trace.SrcKind == -1), $"看见脚印、认得出是人的：{seen.Count}");
+            float d0 = prints[0].Depth, rain = w.Climate.Rain(WorldField.Idx(70, 62), w.Month, w.Anomaly[WorldField.Idx(70, 62)]);
+            Traces.Month(w); w.Tick++;
+            T.True(prints[0].Depth < d0, $"下一个月雨 {rain:F0} mm，脚印淡了");
+            int gone = -1;
+            for (int m = 1; m <= 24; m++) { Traces.Month(w); w.Tick++; if (gone < 0 && !Tr().Any(t => t.Is == Stuff.Print)) gone = m + 1; }
+            T.True(gone > 0 && gone <= 12, $"脚印 {gone} 个月消失");
+            T.True(Tr().Any(t => t.Is == Stuff.Loose), "两年后挖过的土还在");
+            b.Alive = false; obs.Alive = false; w.Tick = 5;
+        });
+
+        T.Case("感知·睡：睡着的人听不到小声，大声惊醒", () =>
+        {
+            var w = W; w.Signals.Clear();
+            var a = At(650.5f, 600.5f); var b = At(652.5f, 600.5f); a.Asleep = true;
+            T.True(Organs.Eye(a) == 0, "闭着眼");
+            BodyRules.Speak(b, w, "小声", 50);
+            T.True(!Sense(a).Any(p => p.By == Channel.Sound), "小声听不到");
+            T.True(a.Asleep, "还睡着");
+            a.Asleep = false; T.True(Sense(a).Any(p => p.By == Channel.Sound), "醒着能听到同样的小声"); a.Asleep = true;
+            w.Signals.Clear();
+            BodyRules.Speak(b, w, "大声", 90);
+            T.True(Sense(a).Any(p => p.By == Channel.Sound), "大声听到");
+            T.True(!a.Asleep, "惊醒");
+            a.Alive = false; b.Alive = false;
+        });
+
+        T.Case("感知·换手：东西换手只产生状态变化（Holder A→B），没有事件标签；远了只知某样东西的持有者在变", () =>
+        {
+            var w = W; w.Signals.Clear();
+            var a = At(660.5f, 610.5f); var b = At(661.5f, 610.5f); var c = At(663.5f, 610.5f); var far = At(690.5f, 610.5f);
+            var t = BTH.Grain(Bs, a, 1); w.Matter.Add(t);
+            w.Matter.Hand(t, Where.Body, b.Id, 661, 610);
+            var ps = Sense(c).Where(p => p.What != null && p.What.Prop == "Holder").ToList();
+            T.True(ps.Count == 1 && (int)ps[0].What.From == a.Id && (int)ps[0].What.To == b.Id && ps[0].What.Id == t.Id, "近处看清：物 X 的持有者 A→B");
+            T.True(typeof(Thing).GetField("Holder") != null, "Prop 是东西的物理属性");
+            T.True(typeof(Percept).GetFields().All(f => f.FieldType != typeof(string)), "感知结果里没有标签字段");
+            var pf = Sense(far).Where(p => p.What != null && p.What.Prop == "Holder").ToList();
+            T.True(pf.All(p => p.What.From == null && p.What.To == null && p.What.Id == 0), "远处只知持有者在变，不知谁给谁");
+            foreach (var x in new[] { a, b, c, far }) x.Alive = false; w.Matter.Remove(t);
+        });
+
+        T.Case("感知·神识：修士神识感到隔墙有人引气，凡人感不到", () =>
+        {
+            var w = W; w.Signals.Clear();
+            for (int x = 683; x <= 688; x++) { w.Shape.Place(x, 598, PartKind.Wall, Mat.Stone); w.Shape.Place(x, 603, PartKind.Wall, Mat.Stone); }
+            for (int y = 599; y <= 602; y++) { w.Shape.Place(683, y, PartKind.Wall, Mat.Stone); w.Shape.Place(688, y, PartKind.Wall, Mat.Stone); }
+            var a = BTH.Cultivator(Bs, 68.05f, 60.05f); var m = At(680.5f, 601.5f);
+            var b = BTH.Cultivator(Bs, 68.55f, 60.05f); for (int e = 0; e < 5; e++) b.QiE[e] = 0;
+            w.AddQi(1, b.Cell, 50);
+            T.Eq(0f, Perception.SeeBody(new Scene(w, Bs.All), a, b, out _), "隔墙看不见");
+            float got = BodyRules.Absorb(b, w);
+            T.True(got > 0, "引气");
+            var qa = Sense(a).Where(p => p.By == Channel.Qi).ToList();
+            T.True(qa.Count > 0, $"修士感到（吸 {got:F2}）");
+            T.True(!Sense(m).Any(p => p.By == Channel.Qi), "凡人感不到");
+            foreach (var x in new[] { a, m, b }) x.Alive = false;
+        });
+
+        T.Case("感知·性能：1000 个感知者、2000 个瞬时信号、20 处火，同一时刻全体感知在上限内", () =>
+        {
+            var w = W; w.Signals.Clear(); w.Hour = 12;
+            var bs = new Bodies(); var rng = new Random(3); var land = new List<int>();
+            for (int i = 0; i < WorldField.GW * WorldField.GH; i++) if (w.Terrain.Height[i] > 0) land.Add(i);
+            for (int k = 0; k < 1000; k++) { int i = land[rng.Next(land.Count)]; BTH.Person(bs, i % WorldField.GW + (float)rng.NextDouble(), i / WorldField.GW + (float)rng.NextDouble(), 25, BTH.None(), 0); }
+            var fires = new List<Thing>();
+            for (int k = 0; k < 20; k++) { var p = bs.All[k * 37]; var f = w.Matter.Make((int)BodyRules.Mx(p) + 2, (int)BodyRules.My(p), (Comp.Fiber, 5)); f.Burning = true; fires.Add(f); }
+            foreach (var p in bs.All) { BodyRules.Walk(p, w, p.X + 0.1f, p.Y); BodyRules.Speak(p, w, null, 60); }
+            var sw = Stopwatch.StartNew();
+            var sc = new Scene(w, bs.All);
+            var all = Perception.All(sc, bs.All);
+            sw.Stop();
+            int n = all.Sum(l => l.Count);
+            Console.WriteLine($"      感知：1000 人、{w.Signals.Count} 个信号、20 处火：{sw.ElapsedMilliseconds} ms，共 {n} 条（人均 {n / 1000.0:F1}）");
+            foreach (var f in fires) w.Matter.Remove(f);
+            w.Signals.Clear();
+            T.True(sw.ElapsedMilliseconds < 3000, $"< 3000 ms：{sw.ElapsedMilliseconds}");
+        });
+    }
+}
```
