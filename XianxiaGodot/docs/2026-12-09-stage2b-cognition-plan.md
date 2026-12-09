# 阶段 2b：认知（实施计划）

日期：2026-12-09　设计：`docs/2026-12-09-stage2b-cognition-design.md`　前置：2a 感知（`Core/Sense`）

## 决定（设计里没说死的）
- 命名空间 `Xianxia.Cognition`（`Xianxia.Mind` 会与类名 `Mind` 冲突），文件在 `Core/Mind`。
- 心按身体 Id 外挂（`Minds` 表），`Body` 不动，仍是纯数据。
- 事实 = (主体, Id, 属性) 索引；值、From（变化）、时刻、地点、来源链 `Via`（Via[0] 告诉我的人…；空 = 亲见；手数 = 长度）、清晰度、要紧度、强度。
- 强度 = min(1, 清晰度/10) × 要紧度 × 学习倍数；惰性按月衰减（人保留 0.8/月，阈值 0.05；动物 0.6、0.15、学习 0.5、不说话）；每月 `Month` 批量结算并删去低于阈值的。
- 要紧度：自己身体 5×变化量（死 = 10），自己所持东西（Holder 从我 / 到我 / 我记得是我的）3，血亲（记得的生养关系）2×变化量，生养关系牵涉自己 +2；新奇（没见过、值变了、是变化）0.5，再见同样的 0.2。听来的再乘信度。
- 听说：信度 = 来源链上各人可信度之积；可信度 = Beta 计数 (对+2)/(对+错+3)，没打过交道 = 2/3。亲见的不被听来的盖过；同一时候（相差 ≤ 1 月）的同一主体同一属性，听来的与亲见的比对 → 给直接说话人记对 / 错（先听后见、先见后听都算）。值相同：Id 要全等，量差 10% 内，位置 20 m 内。
- 印象：对每个人分 4 个情境（有无旁人 × 对方看上去是否比他弱〔老小对壮年〕）记「机会」（他身边 3 m 内有人）与三种变化次数：东西从别人到他（In）、从他到别人（Out）、他发出的变化让别人身体变坏（Harm）。预测 = 情境频率向总体频率、再向先验 5% 收缩。听说的换手按信度计入。每月 ×0.98。
- 做法：同一批感知里，某人身体有动作（他自己的属性变化，不含走动），他 3 m 内有东西的属性变了（与我记得的不同）→ 记「动作 → 结果」，条件 = 他手里看得见的东西的主要成分（`持:Fiber`）+ 调用方给的周围状态（`旁:干`；感知暂不出天气季节）。同一 (动作,结果) 再次成功：在场条件 +1、不在场 ×0.5、< 0.25 删去；失败整条 ×0.6。相似度 = 在场条件权重占比，≥ 0.6 才想得起。说出 / 听见做法同事实（来源链）。祖先做法是配置 `Ancestors.Lore`，来源记为已故先人（Id −1，先验信度）。
- 为此给感知补两样物理可见量：`Percept.Looks`（看得出东西主要是什么成分，int，非字符串）；`Gestate` 发出生产信号（婴孩的 MotherId 状态出现，声 60 dB）。`Speak` 的话可以是 `Fact` 或 `Recipe`。
- 写刻（痕迹传知识）本阶段不做；示范 = 对方感知到动作和结果（即做法观察）。

## 性能上限
1000 人 × 每人 2000 条：写入一次性；**每月淡忘 < 1000 ms**（并行）；**全体一次感知并记下 < 5000 ms**（含 2a 感知）；**内存 < 1.5 GB**。

## 任务

### 任务 1：感知补物理可见量（东西看上去是什么、生产信号、说话可带事实）

```diff
diff --git a/Core/Body/BodyRules.Life.cs b/Core/Body/BodyRules.Life.cs
index 6498f0b..89a3873 100644
--- a/Core/Body/BodyRules.Life.cs
+++ b/Core/Body/BodyRules.Life.cs
@@ -97,6 +97,8 @@ namespace Xianxia.Body
             w.PregnantAt = -1;
             var c = Born(all, w.X, w.Y, 0, f.Tick, rng, w.FetusElem, w.FetusCap0);
             c.MotherId = w.Id; c.FatherId = w.PregFather;
+            // 2b：生产是看得见、听得见的物理变化——婴孩从母亲身上出来（「孩子的 MotherId 是她」这一状态出现）
+            if (f.Signals != null) Emit(w, f, new Xianxia.Sense.Signal { Sound = 60, Show = Sense.Organs.Size(c), What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Body, Id = c.Id, Prop = "MotherId", To = w.Id } });
             w.LactUntil = f.Tick + 1;
             if (rng() < BirthRisk) Die(w, f, "childbirth");
             return c;
diff --git a/Core/Body/BodyRules.Move.cs b/Core/Body/BodyRules.Move.cs
index 63f908d..c89c046 100644
--- a/Core/Body/BodyRules.Move.cs
+++ b/Core/Body/BodyRules.Move.cs
@@ -49,7 +49,7 @@ namespace Xianxia.Body
                 What = new Change { Of = Subject.Body, Id = b.Id, Prop = "X,Y", From = from, To = (x, y) } });
         }
 
-        // 说话：words 是什么由说的人定（世界不解释）
+        // 说话：words 是什么由说的人定（世界不解释）。2b：可以是一条事实（Cognition.Fact，可为假）或一条做法（Cognition.Recipe）
         public static void Speak(Body b, WorldField w, object words, float db = 60)
         {
             if (!b.Alive) return;
diff --git a/Core/Rules/Matter.Sense.cs b/Core/Rules/Matter.Sense.cs
index 7dfd2ca..57c8c84 100644
--- a/Core/Rules/Matter.Sense.cs
+++ b/Core/Rules/Matter.Sense.cs
@@ -9,6 +9,8 @@ namespace Xianxia.Rules
     {
         public Signals Sig => _f?.Signals;
         public const float HandSize = 0.5f;   // 交接时手、臂在动：看得见的变化最少有手那么大
+        // 看上去主要是什么：干物质里最多的成分（全是水就是水）
+        public static int Looks(Thing t) { int best = 0; float m = -1; for (int k = 1; k < Comps.N; k++) if (t.C[k] > m) { m = t.C[k]; best = k; } return m > 0 ? best : 0; }
         public static float Size(Thing t) => Math.Max(0.05f, MathF.Cbrt(Math.Max(0, t.Volume)));
 
         void Emit(int fx, int fy, Signal s) { if (Sig == null) return; s.X = fx + 0.5f; s.Y = fy + 0.5f; s.Tick = _f.Tick; Sig.Emit(s); }
diff --git a/Core/Sense/Percept.cs b/Core/Sense/Percept.cs
index 2f42379..e90d33f 100644
--- a/Core/Sense/Percept.cs
+++ b/Core/Sense/Percept.cs
@@ -17,5 +17,6 @@ namespace Xianxia.Sense
         public object Said;                 // ≥ Kind：听清的话
         public Trace Trace;                 // 看见的地面痕迹（≥ Kind 才有内容；Who 才知道谁留的）
         public int Age = -1;                // ≥ Kind：看得出大致年纪
+        public int Looks = -1;              // ≥ Kind：看得出东西主要是什么（成分 Comp 下标）；-1 = 不是东西或看不清
     }
 }
diff --git a/Core/Sense/Perception.cs b/Core/Sense/Perception.cs
index 7d75742..3a8ff30 100644
--- a/Core/Sense/Perception.cs
+++ b/Core/Sense/Perception.cs
@@ -59,7 +59,7 @@ namespace Xianxia.Sense
                             float ct = c * Matter.Size(t) / Organs.Size(b); if (ct < 1) continue;
                             var gt = Organs.GradeOf(ct);
                             into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = BodyRules.Mx(b), Y = BodyRules.My(b), Level = lv, Clarity = ct, Grade = gt,
-                                What = State(new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", To = b.Id }, gt) });
+                                What = State(new Change { Of = Subject.Thing, Id = t.Id, Prop = "Holder", To = b.Id }, gt), Looks = gt >= Grade.Kind ? Matter.Looks(t) : -1 });
                         }
                 }
                 foreach (var f in sc.Fires)
@@ -69,7 +69,7 @@ namespace Xianxia.Sense
                     var p = sc.Path(mx, my, mz, fx, fy, sc.Ground(fx, fy) + 0.3f); if (p.Ground || p.Walls > 0) continue;
                     c *= MathF.Exp(-p.Leaf); if (c < 1) continue;
                     var g = Organs.GradeOf(c);
-                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = fx, Y = fy, Clarity = c, Grade = g, What = State(new Change { Of = Subject.Thing, Id = f.T.Id, Prop = "Burning", To = true }, g) });
+                    into.Add(new Percept { Tick = w.Tick, By = Channel.Light, X = fx, Y = fy, Clarity = c, Grade = g, What = State(new Change { Of = Subject.Thing, Id = f.T.Id, Prop = "Burning", To = true }, g), Looks = g >= Grade.Kind ? Matter.Looks(f.T) : -1 });
                 }
                 if (sc.S != null) SeeTraces(sc, me, eye, mx, my, mz, into);
             }
```

编译：`dotnet build XianxiaGodot.csproj`；提交。

### 任务 2：记忆核心——事实、强度、淡忘、听说对证、印象、做法、祖先配置

`Core/Mind/Fact.cs`

```csharp
// 认知（阶段 2b）之事实：记忆就是一条条事实。只存「某主体的某属性是什么 / 从什么变成什么」、何时何地、从哪来（亲见 / 谁说的、第几手）。
//   不存标签（贼、好人、抢）：属性名只用物理属性名（与感知的 Change.Prop 同一套）。
using System;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    // 索引：同一主体同一属性只留一条（新的覆盖旧值）
    public readonly struct Key : IEquatable<Key>
    {
        public readonly Subject Of; public readonly int Id; public readonly string Prop;
        public Key(Subject of, int id, string prop) { Of = of; Id = id; Prop = prop; }
        public bool Equals(Key o) => Of == o.Of && Id == o.Id && Prop == o.Prop;
        public override bool Equals(object o) => o is Key k && Equals(k);
        public override int GetHashCode() => HashCode.Combine((int)Of, Id, Prop);
        public override string ToString() => $"{Of}#{Id}.{Prop}";
    }

    public sealed class Fact
    {
        public static readonly int[] Seen = new int[0];
        public Subject Of; public int Id; public string Prop;
        public object From, Value;          // From 非空 = 一次变化；空 = 当时的状态
        public long Tick; public float X, Y;   // 何时（月）、何处（米）
        public int[] Via = Seen;            // 来源链：Via[0] 告诉我的人，Via[1] 告诉他的人……；空 = 亲见
        public float Clarity = Organs.WhoAt;
        // 记在谁心里之后才有的量
        public float Weight;                // 要紧度（最近一次）
        public float Strength; public long At;   // 强度、强度最后结算的时刻（之后按月指数衰减）
        public int Hand => Via.Length;
        public Key Key => new Key(Of, Id, Prop);
        public Fact Copy() { var f = (Fact)MemberwiseClone(); return f; }
    }

    // 记性参数：人与动物同一套，动物学得慢、忘得快、不说话
    public sealed class MindParams
    {
        public float Keep = 0.8f;       // 每月强度保留比例
        public float Forget = 0.05f;    // 低于此即忘
        public float Learn = 1;         // 学的快慢（强度增量倍数）
        public float New = 0.5f, Again = 0.2f;   // 新奇（没见过 / 变了）、再见同样的
        public float SelfK = 5, ThingK = 3, KinK = 2;   // 对自己身体、所持东西、血亲的直接影响
        public float Recall = 0.5f;     // 回想 / 转述一次加强（× 要紧度）
        public bool Speaks = true;
        public static readonly MindParams Human = new MindParams();
        public static readonly MindParams Beast = new MindParams { Keep = 0.6f, Forget = 0.15f, Learn = 0.5f, Speaks = false };
    }
}
```

`Core/Mind/Mind.cs`

```csharp
// 认知（阶段 2b）：一个身体的记忆。认知不是新规则：存下感知 + 推断；记忆强弱由「对自己的利害」定（趋利避害）。
//   强度 = 清晰度 × 要紧度，按月指数衰减（惰性结算），再见、回想加强，低于阈值即忘；不设条数上限。
//   要紧度 = 对自己身体、所持东西、血亲的直接影响量 + 新奇度。间接价值待阶段 3 意志。
//   无意志：说什么、做什么由调用方（测试）定。
using System;
using System.Collections.Generic;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public readonly int Me;
        public readonly MindParams P;
        readonly Dictionary<Key, Fact> _facts = new Dictionary<Key, Fact>();
        public Mind(int me, MindParams p = null) { Me = me; P = p ?? MindParams.Human; }

        public int Count => _facts.Count;
        public IEnumerable<Fact> Facts => _facts.Values;
        public Fact Get(Subject of, int id, string prop) => _facts.TryGetValue(new Key(of, id, prop), out var f) ? f : null;
        public Fact Get(Key k) => _facts.TryGetValue(k, out var f) ? f : null;
        public bool Knows(Key k, long tick) => _facts.TryGetValue(k, out var f) && Cur(f, tick) >= P.Forget;

        // 此刻的强度（惰性衰减）
        public float Cur(Fact f, long tick) => tick <= f.At ? f.Strength : f.Strength * MathF.Pow(P.Keep, tick - f.At);

        // 记下一条事实（亲见：Via 空；听说：Via 非空，由 Hear 进来）
        public Fact Note(Fact f, long tick)
        {
            var k = f.Key; _facts.TryGetValue(k, out var old);
            if (old != null && old.Hand > 0 && f.Hand == 0 && f.Tick - old.Tick <= 1 && old.Tick <= f.Tick + 1)
                Verify(old.Via[0], Same(old.Value, f.Value));            // 对证：听来的，亲眼见了
            if (old != null && old.Hand == 0 && f.Hand > 0)
            {   // 听来的不盖过亲见的；同一时候的事说得不一样 → 说话人错一次
                if (f.Tick - old.Tick <= 1 && old.Tick - f.Tick <= 1) Verify(f.Via[0], Same(old.Value, f.Value));
                Touch(old, P.Again, tick); return old;
            }
            float w = Relevance(f, old);
            if (f.Hand > 0) w *= Belief(f);
            float add = P.Learn * Math.Min(1, f.Clarity / Organs.WhoAt) * w;
            float s = old != null ? Cur(old, tick) : 0;
            f.Weight = w; f.Strength = s + add; f.At = tick;
            _facts[k] = f;
            return f;
        }
        void Touch(Fact f, float w, long tick) { f.Strength = Cur(f, tick) + P.Learn * w; f.At = tick; }

        // 回想（含转述）一次：加强
        public Fact Recall(Key k, long tick) { var f = Get(k); if (f != null) Touch(f, P.Recall * Math.Max(f.Weight, P.Again), tick); return f; }

        // 要紧度：对自己身体、所持东西、血亲的直接影响量 + 新奇度
        public float Relevance(Fact f, Fact old)
        {
            float r = 0;
            if (f.Of == Subject.Body && f.Id == Me) r += P.SelfK * Mag(f);
            else if (f.Of == Subject.Thing && f.Prop == "Holder" && (IsMe(f.From) || IsMe(f.Value) || Mine(f.Id))) r += P.ThingK;
            else if (f.Of == Subject.Body && Kin(f.Id)) r += P.KinK * (f.From != null ? Mag(f) : 1);
            if ((f.Prop == "MotherId" || f.Prop == "FatherId") && (f.Id == Me || IsMe(f.Value))) r += P.KinK;
            r += old == null || !Same(old.Value, f.Value) || f.From != null ? P.New : P.Again;
            return r;
        }
        bool IsMe(object v) => v is int i && i == Me && Me != 0;
        bool Mine(int thing) => Get(Subject.Thing, thing, "Holder") is Fact h && IsMe(h.Value);
        // 血亲：记得的生养关系（可认错、冒认：记的是自己信的）
        public bool Kin(int id)
        {
            if (id == 0 || id == Me) return false;
            if (Get(Subject.Body, Me, "MotherId")?.Value is int m && m == id) return true;
            if (Get(Subject.Body, Me, "FatherId")?.Value is int fa && fa == id) return true;
            return IsMe(Get(Subject.Body, id, "MotherId")?.Value) || IsMe(Get(Subject.Body, id, "FatherId")?.Value);
        }
        // 变化量：数值差；没了命最大；其余算 1
        static float Mag(Fact f)
        {
            if (f.Value is bool b && !b && f.Prop == "Alive") return 10;
            if (f.From != null && Num(f.From, out var a) && Num(f.Value, out var c)) return 1 + Math.Abs(c - a);
            return 1;
        }

        // 每月批量：淡忘（强度结算到此刻，低于阈值即删）；印象、做法同样淡
        public void Month(long tick)
        {
            List<Key> drop = null;
            foreach (var kv in _facts)
            {
                var f = kv.Value; f.Strength = Cur(f, tick); f.At = tick;
                if (f.Strength < P.Forget) (drop ??= new List<Key>()).Add(kv.Key);
            }
            if (drop != null) foreach (var k in drop) _facts.Remove(k);
            FadeImpressions(); FadeRecipes(tick);
        }

        // 两个值算不算一样（粗：量差 10% 内、位置 20 m 内；Id 要相同）
        public static bool Same(object a, object b)
        {
            if (a == null || b == null) return a == b;
            if (a is int i && b is int j) return i == j;   // 整数是身份（Id）、个数：要一样
            if (Num(a, out var x) && Num(b, out var y)) return Math.Abs(x - y) <= 0.1f * Math.Max(Math.Abs(x), Math.Abs(y)) + 1e-3f;
            if (a is ValueTuple<float, float> p && b is ValueTuple<float, float> q) { float dx = p.Item1 - q.Item1, dy = p.Item2 - q.Item2; return dx * dx + dy * dy <= 400; }
            return a.Equals(b);
        }
        static bool Num(object o, out float v)
        {
            switch (o) { case float f: v = f; return true; case int i: v = i; return true; case double d: v = (float)d; return true; }
            v = 0; return false;
        }
    }
}
```

`Core/Mind/Mind.Hear.cs`

```csharp
// 认知（阶段 2b）之听说与对证：听来的事实带来源和手数；以后亲见同一主体同一属性就比对，给说话人记对 / 错（Beta 计数）。
//   信度 = 来源链上各人可信度之积：手越多信越少。说什么（含假话）由调用方定。
using System;
using System.Collections.Generic;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public const float TrustA = 2, TrustB = 1;   // 先验：没打过交道的人，三分之二信
        readonly Dictionary<int, (float ok, float bad)> _cred = new Dictionary<int, (float, float)>();

        public float Trust(int who)
        {
            if (who == Me) return 1;
            _cred.TryGetValue(who, out var c);
            return (c.ok + TrustA) / (c.ok + c.bad + TrustA + TrustB);
        }
        public (float ok, float bad) Record(int who) { _cred.TryGetValue(who, out var c); return c; }
        public void Verify(int who, bool right)
        {
            if (who == 0 || who == Me) return;
            _cred.TryGetValue(who, out var c);
            _cred[who] = right ? (c.ok + 1, c.bad) : (c.ok, c.bad + 1);
        }
        public float Belief(Fact f) { float b = 1; foreach (var v in f.Via) b *= Trust(v); return b; }
        public float Belief(int[] via) { float b = 1; foreach (var v in via) b *= Trust(v); return b; }

        static int[] Prepend(int who, int[] via) { var r = new int[via.Length + 1]; r[0] = who; Array.Copy(via, 0, r, 1, via.Length); return r; }

        // 听见 speaker 说了一条事实（原样是说话人给出的那份；这里复制）
        public Fact Hear(Fact said, int speaker, long tick)
        {
            if (!P.Speaks || said == null || speaker == 0 || speaker == Me) return null;
            var f = said.Copy(); f.Via = Prepend(speaker, said.Via ?? Fact.Seen); f.Weight = 0; f.Strength = 0;
            var r = Note(f, tick);
            if (r == f && f.Of == Xianxia.Sense.Subject.Thing && f.Prop == "Holder") HeardMove(f);
            return r;
        }

        // 要说出口的一份：自己记得的（转述加强记忆）；说假话由调用方自己造一条 Fact
        public Fact Tell(Key k, long tick)
        {
            var f = Recall(k, tick); if (f == null || Cur(f, tick) < P.Forget) return null;
            var s = f.Copy(); s.Weight = 0; s.Strength = 0; return s;
        }
    }
}
```

`Core/Mind/Mind.Impression.cs`

```csharp
// 认知（阶段 2b）之印象：对每个见过的人，统计他造成的别人身体、东西的变化（东西从别人到他、从他到别人、别人身体变坏），
//   按情境粗分（对方是否比他弱、有无旁人）。印象 = 用这些频率预测「他会怎样对我」；亲见权重 1，听说按信度打折。
//   不存「贼」「好人」：只存变化的次数和机会的次数。
using System;
using System.Collections.Generic;

namespace Xianxia.Cognition
{
    public enum Effect : byte { In, Out, Harm }   // 东西从别人到他 / 从他到别人 / 别人身体变坏（在他发出的变化里）

    public sealed class Impression
    {
        public const int Sit = 4;                 // 情境：(有旁人 ? 2 : 0) + (对方比他弱 ? 1 : 0)
        public readonly float[] Chances = new float[Sit];
        public readonly float[][] Did = { new float[Sit], new float[Sit], new float[Sit] };
        public static int SitOf(bool others, bool weaker) => (others ? 2 : 0) + (weaker ? 1 : 0);
    }

    public sealed partial class Mind
    {
        public const float ImpKeep = 0.98f;       // 印象每月淡一点（经历久了权重降）
        public const float PriorN = 2, PriorP = 0.05f;
        readonly Dictionary<int, Impression> _imp = new Dictionary<int, Impression>();
        public Impression Of(int who) => _imp.TryGetValue(who, out var i) ? i : null;
        Impression Imp(int who) { if (!_imp.TryGetValue(who, out var i)) _imp[who] = i = new Impression(); return i; }

        public void Chance(int who, int sit, float w) { if (who != 0 && who != Me) Imp(who).Chances[sit] += w; }
        public void Saw(int who, Effect e, int sit, float w) { if (who != 0 && who != Me) Imp(who).Did[(int)e][sit] += w; }

        // 预测 who 在此情境下对一个人做出 e 的概率（先按情境算，样本少时向总体、再向先验收缩）
        public float Predict(int who, Effect e, bool others, bool meWeaker)
        {
            var i = Of(who); if (i == null) return PriorP;
            int s = Impression.SitOf(others, meWeaker);
            float k = 0, n = 0; for (int j = 0; j < Impression.Sit; j++) { k += i.Did[(int)e][j]; n += i.Chances[j]; }
            float pool = (k + PriorN * PriorP) / (n + PriorN);
            return Math.Clamp((i.Did[(int)e][s] + PriorN * pool) / (i.Chances[s] + PriorN), 0, 1);
        }

        // 听说的「东西从 A 到 B」也算一次（按信度打折）；情境不知，记在「有旁人、不弱」
        void HeardMove(Fact f)
        {
            if (!(f.From is int a) || !(f.Value is int b) || a == 0 || b == 0) return;
            float w = Belief(f); int s = Impression.SitOf(true, false);
            Chance(b, s, w); Saw(b, Effect.In, s, w); Chance(a, s, w); Saw(a, Effect.Out, s, w);
        }

        void FadeImpressions()
        {
            foreach (var i in _imp.Values)
                for (int s = 0; s < Impression.Sit; s++) { i.Chances[s] *= ImpKeep; foreach (var d in i.Did) d[s] *= ImpKeep; }
        }
    }
}
```

`Core/Mind/Recipe.cs`

```csharp
// 认知（阶段 2b）之做法：粗糙可算的归纳。「动作 + 当时持物 + 周围若干状态 → 结果」整条记下，不分析关键因素；
//   条件相似再试；成了：在场的条件加强、不在场的条件减弱，低于阈值就从做法里去掉（对不上的条件随淡忘被排除）；没成：整条做法减弱。
//   发明（偶然记下）、迷信（多余条件一直在场就一直留着）、失传（没人用没人说就淡忘）由此涌现。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Cognition
{
    public sealed class Recipe
    {
        public string Act;                       // 动作：身体的哪个属性变成什么（"Hands=rub"）
        public string Outcome;                   // 结果：东西的哪个属性变成什么（"Burning=True"）
        public Dictionary<string, float> Conds = new Dictionary<string, float>();   // "持:Fiber"（手里东西的主要成分）、"旁:干"（周围状态）→ 各自强弱
        public int[] Via = Fact.Seen;            // 来源链（同事实）
        public float Strength; public long At;
        public int Tries, Hits;
        public string Key => Act + "→" + Outcome;
        public Recipe Copy() { var r = (Recipe)MemberwiseClone(); r.Conds = new Dictionary<string, float>(Conds); return r; }
        // 条件相似度：在场条件的强弱占全部条件强弱之比
        public float Match(ICollection<string> present) { float a = 0, s = 0; foreach (var kv in Conds) { s += kv.Value; if (present.Contains(kv.Key)) a += kv.Value; } return s <= 0 ? 1 : a / s; }
    }

    public sealed partial class Mind
    {
        public const float Similar = 0.6f, CondUp = 1, CondFade = 0.5f, CondGone = 0.25f, FailK = 0.6f, RecipeK = 3;
        readonly Dictionary<string, Recipe> _recipes = new Dictionary<string, Recipe>();
        public IEnumerable<Recipe> Recipes => _recipes.Values;
        public Recipe RecipeOf(string act, string outcome) => _recipes.TryGetValue(act + "→" + outcome, out var r) ? r : null;
        float CurR(Recipe r, long tick) => tick <= r.At ? r.Strength : r.Strength * MathF.Pow(P.Keep, tick - r.At);

        // 看见（或自己做出）一次：动作 + 在场条件 → 结果
        public Recipe Watch(string act, string outcome, IEnumerable<string> present, long tick)
        {
            var set = new HashSet<string>(present);
            var r = RecipeOf(act, outcome);
            if (r == null)
            {
                r = new Recipe { Act = act, Outcome = outcome, At = tick, Strength = P.Learn * RecipeK, Hits = 1, Tries = 1 };
                foreach (var c in set) r.Conds[c] = 1;
                _recipes[r.Key] = r; return r;
            }
            return Tried(r, set, true, tick);
        }

        // 照着做了一次（由调用方做、调用方告诉成没成）
        public Recipe Tried(Recipe r, ICollection<string> present, bool worked, long tick)
        {
            r.Strength = CurR(r, tick); r.At = tick; r.Tries++;
            if (worked)
            {
                r.Hits++; r.Strength += P.Learn * RecipeK;
                foreach (var c in r.Conds.Keys.ToList())
                {
                    float v = present.Contains(c) ? r.Conds[c] + CondUp : r.Conds[c] * CondFade;
                    if (v < CondGone) r.Conds.Remove(c); else r.Conds[c] = v;
                }
            }
            else r.Strength *= FailK;
            return r;
        }

        // 条件相似的做法（够强、够像），按 像 × 强 × 信 排
        public List<Recipe> Suggest(ICollection<string> present, long tick)
            => _recipes.Values.Where(r => CurR(r, tick) >= P.Forget && r.Match(present) >= Similar)
                .OrderByDescending(r => r.Match(present) * CurR(r, tick) * Belief(r.Via)).ToList();

        public Recipe TellRecipe(string key, long tick)
        {
            if (!_recipes.TryGetValue(key, out var r) || CurR(r, tick) < P.Forget) return null;
            r.Strength = CurR(r, tick) + P.Learn * P.Recall; r.At = tick;
            var s = r.Copy(); s.Strength = 0; return s;
        }
        public Recipe HearRecipe(Recipe said, int speaker, long tick)
        {
            if (!P.Speaks || said == null || speaker == 0 || speaker == Me) return null;
            var via = Prepend(speaker, said.Via ?? Fact.Seen);
            float add = P.Learn * RecipeK * Belief(via);
            if (_recipes.TryGetValue(said.Key, out var r)) { r.Strength = CurR(r, tick) + add * 0.5f; r.At = tick; return r; }
            r = said.Copy(); r.Via = via; r.Strength = add; r.At = tick; r.Tries = 0; r.Hits = 0;
            _recipes[r.Key] = r; return r;
        }
        // 开局给的（祖先传下的）：当作很早就从一个不在世的人那里听来
        public void Inherit(Recipe r, long tick) { var c = r.Copy(); c.At = tick; _recipes[c.Key] = c; }

        void FadeRecipes(long tick)
        {
            List<string> drop = null;
            foreach (var r in _recipes.Values) { r.Strength = CurR(r, tick); r.At = tick; if (r.Strength < P.Forget) (drop ??= new List<string>()).Add(r.Key); }
            if (drop != null) foreach (var k in drop) _recipes.Remove(k);
        }
    }

    // 祖先初始记忆（配置）：开局直接给。条件只写物理可见的东西（手里东西的主要成分、周围状态），结果写东西的属性变化
    public static class Ancestors
    {
        public const int Elder = -1;   // 来源：不在世的先人（信度按先验）
        public static readonly (string act, string outcome, string[] conds, float strength)[] Lore =
        {
            ("Hands=rub",  "Burning=True",   new[] { "持:Fiber", "旁:干" }, 30),          // 生火：干木相搓
            ("Hands=dig",  "Biota=谷",       new[] { "持:Sugar", "旁:土湿", "旁:春" }, 30), // 种谷：春天湿土里埋谷粒
            ("Hands=wrap", "Warm=True",      new[] { "持:Fat", "持:Fiber", "旁:冷" }, 30),  // 做皮衣：带脂的兽皮裹身
        };
        public static void Give(Mind m, long tick)
        {
            foreach (var (act, outcome, conds, s) in Lore)
            {
                var r = new Recipe { Act = act, Outcome = outcome, Via = new[] { Elder }, Strength = s };
                foreach (var c in conds) r.Conds[c] = 2;
                m.Inherit(r, tick);
            }
        }
    }
}
```

编译；提交。

### 任务 3：感知接入记忆（`Mind.Take`）与全体心表（`Minds`）

`Core/Mind/Mind.Take.cs`

```csharp
// 认知（阶段 2b）之接入感知：一次感知（同一时刻的一批 Percept）记进记忆。
//   认出是谁（≥ Who）的才记成事实（主体有 Id）；只认出哪类、只知有东西的不记（无从索引）。
//   同一批里：某人身边有别人 = 一次机会；东西从别人到他 / 从他到别人、他发出的变化让别人身体变坏 = 印象；
//   他身体动了（动作）且身边的东西变了（与我记得的不同）= 一条做法（动作 + 他手里东西的主要成分 + 周围状态 → 结果）。
//   听清的话：是事实或做法就按听说记下（来源 = 说话人）。
using System;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public const float NearM = 3, OthersM = 20;   // 够得着（机会、动作与结果相连）；旁人范围

        // around：周围状态（"旁:干" 等），由调用方按此人所处给；感知暂不出天气、季节
        public void Take(List<Percept> ps, float myX, float myY, int myAge, long tick, IEnumerable<string> around = null)
        {
            var who = new Dictionary<int, (float x, float y, int age)>();
            Dictionary<int, List<string>> held = null, acts = null;
            List<(float x, float y, string o)> outs = null;
            List<(int a, int v, Effect e)> deeds = null;
            if (Me != 0) who[Me] = (myX, myY, myAge);
            foreach (var p in ps)
            {
                if (p.Body && p.Who != 0)
                {
                    who[p.Who] = (p.X, p.Y, p.Age);
                    Note(new Fact { Of = Subject.Body, Id = p.Who, Prop = "X,Y", Value = (p.X, p.Y), Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                    continue;
                }
                if (p.Said != null && p.Who != 0)
                {
                    if (p.Said is Fact sf) Hear(sf, p.Who, tick);
                    else if (p.Said is Recipe sr) HearRecipe(sr, p.Who, tick);
                }
                var c = p.What; if (c == null || c.Id == 0) continue;
                var old = Get(c.Of, c.Id, c.Prop);
                bool changed = c.From != null || old == null || !Same(old.Value, c.To);
                Note(new Fact { Of = c.Of, Id = c.Id, Prop = c.Prop, From = c.From, Value = c.To, Tick = tick, X = p.X, Y = p.Y, Clarity = p.Clarity }, tick);
                if (c.Of == Subject.Thing && c.Prop == "Holder")
                {
                    if (c.From == null && c.To is int h && h != 0 && p.Looks >= 0) Add(ref held, h, "持:" + (Comp)p.Looks);
                    if (c.From is int a && c.To is int b && a != 0 && b != 0) { Add(ref deeds, (b, a, Effect.In)); Add(ref deeds, (a, b, Effect.Out)); }
                }
                else if (c.Of == Subject.Body && p.Who != 0 && c.Id == p.Who) { if (c.Prop != "X,Y") Add(ref acts, p.Who, $"{c.Prop}={c.To}"); }
                else if (c.Of == Subject.Body && p.Who != 0 && c.Id != p.Who && Worse(c)) Add(ref deeds, (p.Who, c.Id, Effect.Harm));
                else if (c.Of == Subject.Thing && changed && c.To != null) (outs ??= new List<(float, float, string)>()).Add((p.X, p.Y, $"{c.Prop}={c.To}"));
            }

            // 机会：每个认得的人身边（够得着）有一个人，算一次
            foreach (var kv in who)
                foreach (var kv2 in who)
                    if (kv.Key != kv2.Key && kv.Key != Me && D(kv.Value, kv2.Value) <= NearM) Chance(kv.Key, Situ(who, kv.Key, kv2.Key), 1);
            if (deeds != null)
                foreach (var (a, v, e) in deeds) Saw(a, e, who.ContainsKey(a) && who.ContainsKey(v) ? Situ(who, a, v) : Impression.SitOf(true, false), 1);

            // 做法：动作者身边的东西变了
            if (outs != null && acts != null)
                foreach (var (ox, oy, o) in outs)
                    foreach (var kv in acts)
                    {
                        if (!who.TryGetValue(kv.Key, out var pa) || D(pa, (ox, oy, 0)) > NearM) continue;
                        var present = new List<string>();
                        if (held != null && held.TryGetValue(kv.Key, out var hl)) present.AddRange(hl);
                        if (around != null) present.AddRange(around);
                        foreach (var act in kv.Value) Watch(act, o, present, tick);
                    }
        }

        static float D((float x, float y, int age) a, (float x, float y, int age) b) { float dx = a.x - b.x, dy = a.y - b.y; return MathF.Sqrt(dx * dx + dy * dy); }
        // 情境：除了 a、v 还有没有旁人（我自己是看的人也算）；v 是否比 a 弱（看得出的年纪：老小对壮年）
        int Situ(Dictionary<int, (float x, float y, int age)> who, int a, int v)
        {
            bool others = false;
            foreach (var kv in who) if (kv.Key != a && kv.Key != v && D(kv.Value, who[a]) <= OthersM) { others = true; break; }
            return Impression.SitOf(others, Weak(who[v].age) && !Weak(who[a].age));
        }
        static bool Weak(int age) => age >= 0 && (age < 14 || age > 60);
        static bool Worse(Change c)
        {
            if (c.Prop == "Alive") return c.To is bool b && !b;
            if (c.From is float f && c.To is float t) return c.Prop.Contains("Hurt") ? t > f : t < f;
            return false;
        }
        static void Add<TK, TV>(ref Dictionary<TK, List<TV>> d, TK k, TV v) { d ??= new Dictionary<TK, List<TV>>(); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<TV>(); l.Add(v); }
        static void Add<TV>(ref List<TV> l, TV v) { (l ??= new List<TV>()).Add(v); }
    }

    // 所有心：按身体 Id 外挂（身体仍是纯数据）。人用 Human 参数，动物用 Beast
    public sealed class Minds
    {
        readonly Dictionary<int, Mind> _m = new Dictionary<int, Mind>();
        public int Count => _m.Count;
        public Mind Of(Xianxia.Body.Body b)
        {
            lock (_m) { if (!_m.TryGetValue(b.Id, out var m)) _m[b.Id] = m = new Mind(b.Id, b.Species < 0 ? MindParams.Human : MindParams.Beast); return m; }
        }
        public Mind Get(int id) { lock (_m) return _m.TryGetValue(id, out var m) ? m : null; }
        public IEnumerable<Mind> All => _m.Values;
        // 同一时刻：全体感知并记下（并行；每颗心只改自己）
        public void Sense(Scene sc, IList<Xianxia.Body.Body> who, Func<Xianxia.Body.Body, IEnumerable<string>> around = null)
        {
            var ms = new Mind[who.Count]; for (int i = 0; i < who.Count; i++) ms[i] = Of(who[i]);
            var ps = Perception.All(sc, who);
            Par.For(0, who.Count, i => { var b = who[i]; ms[i].Take(ps[i], Xianxia.Body.BodyRules.Mx(b), Xianxia.Body.BodyRules.My(b), (int)b.Age, sc.W.Tick, around?.Invoke(b)); });
        }
        // 每月：全体淡忘（并行）
        public void Month(long tick) { var l = new List<Mind>(_m.Values); Par.For(0, l.Count, i => l[i].Month(tick)); }
    }
}
```

编译；提交。

### 任务 4：无头测试 1–8

`Tests/MindTests.cs`

```csharp
// 阶段 2b 认知：无头测试（谁说什么、做什么由测试直接定；意志在阶段 3）
using System;
using System.Collections.Generic;
using System.Linq;
using Stopwatch = System.Diagnostics.Stopwatch;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Sense;
using Xianxia.Cognition;

public static class MindTests
{
    static WorldField _w;
    static WorldField W
    {
        get
        {
            if (_w != null) return _w;
            _w = new WorldField { Seed = 6 }; _w.Init(); BodyRules.Bind(Bs, _w);
            for (int y = 55; y <= 65; y++) for (int x = 60; x <= 140; x++) { _w.Terrain.SetHeight(x, y, 100); _w.Terrain.Soil[WorldField.Idx(x, y)] = 1; }
            _w.Hour = 12;
            return _w;
        }
    }
    static readonly Bodies Bs = new Bodies();
    static readonly Minds Ms = new Minds();
    static Body At(float mx, float my, float age = 25) => BTH.Person(Bs, mx / 10, my / 10, age, BTH.None(), 0);
    static void Take(Body me, IEnumerable<string> around = null)
        => Ms.Of(me).Take(Perception.Of(new Scene(W, Bs.All), me), BodyRules.Mx(me), BodyRules.My(me), (int)me.Age, W.Tick, around);
    static Thing Stick(Body holder, float kg = 10)
    {
        var t = new Thing { At = Where.Body, Holder = holder.Id }; t.C[(int)Comp.Fiber] = kg; t.C[(int)Comp.Water] = 0.5f;
        return W.Matter.Add(t);
    }
    static void Gone(params Body[] bs) { foreach (var b in bs) b.Alive = false; }
    static readonly Key TreeK = new Key(Subject.Cell, 7001, "Biota:松");
    static List<Percept> Tree(long t) => new List<Percept> { new Percept { Tick = t, By = Channel.Light, Clarity = 20, Grade = Grade.Who, X = 700, Y = 600,
        What = new Change { Of = Subject.Cell, Id = 7001, Prop = "Biota:松", To = 800f } } };

    public static void Register()
    {
        T.Case("认知·记忆：被打的事记得久，看见树很快忘；反复看见的不忘", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 1000; w.Tick = t0;
            var a = At(800.5f, 600.5f); var v = At(804.5f, 600.5f); var r = At(820.5f, 600.5f);
            BodyRules.Emit(a, w, new Signal { Sound = 50, Show = 1, What = new Change { Of = Subject.Body, Id = v.Id, Prop = "XueHurt", From = 0f, To = 3f } });
            Take(v);
            var mv = Ms.Of(v); var mr = Ms.Of(r); var hit = new Key(Subject.Body, v.Id, "XueHurt");
            T.True(mv.Knows(hit, t0), "记下被打");
            mv.Take(Tree(t0), 804.5f, 600.5f, 25, t0); mr.Take(Tree(t0), 820.5f, 600.5f, 25, t0);
            T.True(mv.Get(hit).Strength > 10 * mv.Get(TreeK).Strength, $"被打远比看见树要紧：{mv.Get(hit).Strength:F2} vs {mv.Get(TreeK).Strength:F2}");
            for (long k = 1; k <= 12; k++) { long t = t0 + k; mr.Take(Tree(t), 820.5f, 600.5f, 25, t); mv.Month(t); mr.Month(t); }
            T.True(mv.Knows(hit, t0 + 12), "一年后还记得被打");
            T.True(mv.Get(TreeK) == null, "一年后忘了只看过一眼的树");
            T.True(mr.Knows(TreeK, t0 + 12), "天天看见的树不忘");
            T.True(mv.Of(a.Id) != null && mv.Of(a.Id).Did[(int)Effect.Harm].Sum() > 0.5f, "记下他让我身体变坏（印象）");
            Gone(a, v, r); w.Signals.Clear();
        });

        T.Case("认知·听说：听来的事实带来源和手数；手越多信越少", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 2000; w.Tick = t0;
            var a = At(700.5f, 620.5f); var b = At(704.5f, 620.5f); var c = At(900.5f, 620.5f);
            var k = new Key(Subject.Cell, 7002, "Biota:谷");
            Ms.Of(a).Note(new Fact { Of = Subject.Cell, Id = 7002, Prop = "Biota:谷", Value = 500f, Tick = t0, X = 1000, Y = 600 }, t0);
            BodyRules.Speak(a, w, Ms.Of(a).Tell(k, t0), 60);
            Take(b); Take(c);
            var fb = Ms.Of(b).Get(k);
            T.True(fb != null && fb.Hand == 1 && fb.Via[0] == a.Id && Mind.Same(500f, fb.Value), "b 听见：来源 a、一手");
            T.True(Ms.Of(c).Get(k) == null, "远处的 c 没听清");
            w.Signals.Clear(); b.X = 89.6f;   // b 走到 c 旁
            BodyRules.Speak(b, w, Ms.Of(b).Tell(k, t0), 60);
            Take(c);
            var fc = Ms.Of(c).Get(k);
            T.True(fc != null && fc.Hand == 2 && fc.Via[0] == b.Id && fc.Via[1] == a.Id, $"c 听 b 转述：两手，链 b←a（{fc?.Hand}）");
            float bb = Ms.Of(b).Belief(fb), bc = Ms.Of(c).Belief(fc);
            T.True(bc < bb && bb < 1, $"手越多信越少：{bb:F2} > {bc:F2}");
            T.True(Ms.Of(c).Get(k).Strength < Ms.Of(b).Get(k).Strength, "信得少，记得也浅");
            Gone(a, b, c); w.Signals.Clear();
        });

        T.Case("认知·对证：说假话的人被对证几次后不再被信；说真话的可信度上升", () =>
        {
            var w = W; long t0 = 3000;
            var liar = At(720.5f, 640.5f); var honest = At(722.5f, 640.5f); var e = At(724.5f, 640.5f); var k = At(726.5f, 640.5f);
            var me = Ms.Of(e); float prior = me.Trust(liar.Id);
            for (int i = 0; i < 3; i++)
            {
                w.Signals.Clear(); w.Tick = t0 + i;
                var t = Stick(k);   // k 手里拿着一根木头（看得见）
                BodyRules.Speak(liar, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = liar.Id, Tick = w.Tick }, 60);
                BodyRules.Speak(honest, w, new Fact { Of = Subject.Thing, Id = t.Id, Prop = "Holder", Value = k.Id, Tick = w.Tick }, 60);
                Take(e);
                T.True(me.Get(Subject.Thing, t.Id, "Holder") is Fact f && f.Hand == 0 && (int)f.Value == k.Id, "亲见的不被听来的盖过");
            }
            T.True(me.Record(liar.Id).bad == 3 && me.Record(honest.Id).ok == 3, $"对证计数：假 {me.Record(liar.Id)}、真 {me.Record(honest.Id)}");
            T.True(me.Trust(liar.Id) < 0.4f && me.Trust(liar.Id) < prior, $"说假话的不再被信：{me.Trust(liar.Id):F2}（先验 {prior:F2}）");
            T.True(me.Trust(honest.Id) > prior, $"说真话的可信度上升：{me.Trust(honest.Id):F2}");
            // 两人各说一件 e 看不见的事：信说真话的多
            w.Signals.Clear(); w.Tick = t0 + 5;
            BodyRules.Speak(liar, w, new Fact { Of = Subject.Cell, Id = 7003, Prop = "Water", Value = 1f, Tick = w.Tick }, 60);
            BodyRules.Speak(honest, w, new Fact { Of = Subject.Cell, Id = 7004, Prop = "Water", Value = 1f, Tick = w.Tick }, 60);
            Take(e);
            float bl = me.Belief(me.Get(Subject.Cell, 7003, "Water")), bh = me.Belief(me.Get(Subject.Cell, 7004, "Water"));
            T.True(bl < 0.5f && bh > 0.7f, $"新话：假话者 {bl:F2}，真话者 {bh:F2}");
            foreach (var th in w.Matter.All.Where(x => x.Holder == k.Id).ToList()) w.Matter.Remove(th);
            Gone(liar, honest, e, k); w.Signals.Clear();
        });

        T.Case("认知·印象：多次见某人把别人的东西拿到自己身上 → 预测他拿我东西的概率升高", () =>
        {
            var w = W; long t0 = 4000;
            var a = At(740.5f, 600.5f); var o = At(742.5f, 602.5f); var c = At(760.5f, 600.5f);
            var mo = Ms.Of(o);
            float p0 = mo.Predict(a.Id, Effect.In, true, false);
            for (int i = 0; i < 5; i++)
            {
                w.Signals.Clear(); w.Tick = t0 + i;
                var v = At(742.5f, 600.5f); var t = Stick(v);
                var d = At(762.5f, 600.5f);   // c 身边也有人，c 不拿
                w.Matter.Hand(t, Where.Body, a.Id, 741, 600);
                Take(o);
                w.Matter.Remove(t); Gone(v, d);
            }
            float pa = mo.Predict(a.Id, Effect.In, true, false), pc = mo.Predict(c.Id, Effect.In, true, false);
            T.True(pa > 0.3f && pa > 3 * p0, $"他拿我东西的概率升高：{p0:F2} → {pa:F2}");
            T.True(pc < 0.1f, $"只在别人身边、不拿的人：{pc:F2}");
            T.True(mo.Of(c.Id) != null && mo.Of(c.Id).Chances.Sum() >= 5, "c 的机会也记了");
            Gone(a, o, c); w.Signals.Clear();
        });

        T.Case("认知·做法：看人生火 → 记下做法（动作 + 持物 + 周围 → 结果）；转述到第三人仍在；对不上的条件被排除", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 5000; w.Tick = t0;
            var f = At(780.5f, 620.5f); var o = At(782.5f, 620.5f);
            var s1 = Stick(f, 2); var s2 = Stick(f, 2);
            var dry = new[] { "旁:干" };
            Take(o, dry);
            BodyRules.Emit(f, w, new Signal { Show = 0.5f, Sound = 20, What = new Change { Of = Subject.Body, Id = f.Id, Prop = "Hands", To = "rub" } });
            var tinder = w.Matter.Make(781, 620, (Comp.Fiber, 1)); tinder.Burning = true;
            Take(o, dry);
            var mo = Ms.Of(o); var r = mo.RecipeOf("Hands=rub", "Burning=True");
            T.True(r != null && r.Via.Length == 0 && r.Conds.ContainsKey("持:Fiber") && r.Conds.ContainsKey("旁:干"), $"记下做法：{(r == null ? "无" : string.Join(",", r.Conds.Keys))}");
            T.True(mo.Suggest(new[] { "持:Fiber", "旁:干" }, t0).Contains(r), "条件相似时想得起");
            T.True(!mo.Suggest(new[] { "持:Mineral" }, t0).Contains(r), "条件不像时想不起");
            Gone(f); w.Matter.Remove(tinder); w.Matter.Remove(s1); w.Matter.Remove(s2); w.Signals.Clear();
            // 转述：o → x → y
            var x = At(784.5f, 620.5f);
            BodyRules.Speak(o, w, mo.TellRecipe(r.Key, t0), 60); Take(x); w.Signals.Clear();
            var y = At(786.5f, 620.5f); o.Alive = false;
            BodyRules.Speak(x, w, Ms.Of(x).TellRecipe(r.Key, t0), 60); Take(y);
            var ry = Ms.Of(y).RecipeOf("Hands=rub", "Burning=True");
            T.True(ry != null && ry.Via.Length == 2 && ry.Via[0] == x.Id && ry.Via[1] == o.Id && ry.Conds.ContainsKey("持:Fiber"), "第三人仍记得（两手）");
            // 照做三次都成、都不在干处：「旁:干」被排除
            for (int i = 0; i < 3; i++) mo.Tried(r, new[] { "持:Fiber", "旁:湿" }, true, t0);
            T.True(!r.Conds.ContainsKey("旁:干") && r.Conds.ContainsKey("持:Fiber"), "对不上的条件淡出，留下持物");
            // 祖先初始记忆
            var z = Ms.Of(At(788.5f, 620.5f)); Ancestors.Give(z, t0);
            T.True(z.RecipeOf("Hands=rub", "Burning=True") != null && z.Recipes.Count() == Ancestors.Lore.Length, "开局给的祖先做法");
            Gone(x, y); w.Signals.Clear();
        });

        T.Case("认知·血亲：亲见生产 → 认得血亲；只听说的可被骗", () =>
        {
            var w = W; w.Signals.Clear(); long t0 = 6000; w.Tick = t0;
            var m = At(800.5f, 640.5f); m.Female = true; var o = At(803.5f, 640.5f); var liar = At(830.5f, 640.5f);
            m.PregnantAt = t0 - BodyRules.Gestation; m.PregFather = o.Id;
            var c = BodyRules.Gestate(m, Bs, w, () => 0.5);
            T.True(c != null, "生下");
            Take(o);
            var k = new Key(Subject.Body, c.Id, "MotherId");
            T.True(Ms.Of(o).Get(k) is Fact f && f.Hand == 0 && (int)f.Value == m.Id, "亲见生产：知道谁生的");
            w.Signals.Clear(); w.Tick = t0 + 12 * 10; c.Age = 10;
            // 十年后，liar 对孩子说「我是你母亲」；o 也在旁听见
            liar.X = 80.25f; o.X = 80.15f; c.X = 80.2f; c.Y = 64.05f; o.Y = 64.05f; liar.Y = 64.05f;
            BodyRules.Speak(liar, w, new Fact { Of = Subject.Body, Id = c.Id, Prop = "MotherId", Value = liar.Id, Tick = t0 }, 60);
            Take(c); Take(o);
            var mc = Ms.Of(c);
            T.True(mc.Kin(liar.Id) && !mc.Kin(m.Id), "只听说的孩子被冒认");
            T.True(Ms.Of(o).Get(k).Hand == 0 && (int)Ms.Of(o).Get(k).Value == m.Id, "亲见的不被骗");
            T.True(Ms.Of(o).Record(liar.Id).bad == 1, $"亲见者记下说话人错一次：{Ms.Of(o).Record(liar.Id)}");
            Gone(m, o, liar, c); w.Signals.Clear();
        });

        T.Case("认知·无标签：感知与认知里只有物理属性与变化，没有贼、好人、抢之类", () =>
        {
            string[] bad = { "thief", "rob", "steal", "theft", "good", "evil", "enemy", "friend", "liar", "cheat", "贼", "偷", "抢", "好人", "坏人", "骗", "恩", "仇" };
            bool Clean(string s) => s == null || !bad.Any(b => s.ToLowerInvariant().Contains(b));
            foreach (var ty in new[] { typeof(Percept), typeof(Change), typeof(Fact), typeof(Impression), typeof(Recipe), typeof(Mind), typeof(Effect) })
            {
                foreach (var m in ty.GetMembers()) T.True(Clean(m.Name), $"{ty.Name}.{m.Name}");
            }
            T.True(typeof(Percept).GetFields().All(f => f.FieldType != typeof(string)), "感知结果里没有字符串（标签）字段");
            int n = 0;
            foreach (var m in Ms.All)
            {
                foreach (var f in m.Facts) { n++; T.True(Clean(f.Prop) && Clean(f.Value as string) && Clean(f.From as string), $"事实 {f.Key}"); }
                foreach (var r in m.Recipes) T.True(Clean(r.Act) && Clean(r.Outcome) && r.Conds.Keys.All(Clean), $"做法 {r.Key}");
            }
            T.True(n > 0, "前面的测试留下了记忆");
            var props = Ms.All.SelectMany(m => m.Facts).Select(f => f.Prop).Distinct().ToList();
            Console.WriteLine($"      记忆里的属性：{string.Join(" ", props)}");
        });

        T.Case("认知·性能：1000 人 × 每人 2000 条，每月淡忘、全体一次感知并记下在上限内", () =>
        {
            const int N = 1000, F = 2000; long t0 = 7000;
            var ms = new Minds(); var bs = new Bodies();
            var rng = new Random(5);
            var land = new List<int>(); for (int i = 0; i < WorldField.GW * WorldField.GH; i++) if (W.Terrain.Height[i] > 0) land.Add(i);
            for (int i = 0; i < N; i++) { int c = land[rng.Next(land.Count)]; BTH.Person(bs, c % WorldField.GW + (float)rng.NextDouble(), c / WorldField.GW + (float)rng.NextDouble(), 25, BTH.None(), 0); }
            long mem0 = GC.GetTotalMemory(true);
            var sw = Stopwatch.StartNew();
            Par.For(0, N, i =>
            {
                var m = ms.Of(bs.All[i]); var r = new Random(i);
                for (int j = 0; j < F; j++)
                    m.Note(new Fact { Of = Subject.Cell, Id = j + 1, Prop = "Biota", Value = (float)r.Next(1000), Tick = t0, Clarity = 1 + 30 * (float)r.NextDouble() }, t0 - r.Next(12));
            });
            sw.Stop(); long fill = sw.ElapsedMilliseconds;
            long mem = GC.GetTotalMemory(true) - mem0;
            sw.Restart(); ms.Month(t0 + 1); sw.Stop(); long month = sw.ElapsedMilliseconds;
            int left = ms.All.Sum(m => m.Count);
            var w = W; w.Signals.Clear(); w.Tick = t0 + 1;
            foreach (var p in bs.All) BodyRules.Speak(p, w, null, 60);
            sw.Restart(); ms.Sense(new Scene(w, bs.All), bs.All); sw.Stop(); long sense = sw.ElapsedMilliseconds;
            w.Signals.Clear();
            Console.WriteLine($"      写入 {N}×{F}：{fill} ms；内存约 {mem / 1048576} MB；月淡忘：{month} ms（剩 {left} 条）；全体感知并记下：{sense} ms");
            T.True(month < 1000, $"月淡忘 < 1000 ms：{month}");
            T.True(sense < 5000, $"全体感知并记下 < 5000 ms：{sense}");
            T.True(mem < 1500L * 1048576, $"内存 < 1.5 GB：{mem / 1048576} MB");
        });
    }
}
```

`bash Tests/run.sh`：原 100 条 + 新 8 条全过；提交。
