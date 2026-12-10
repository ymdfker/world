// 身体（纯数据 + 由数据算出的只读量）：窍穴、五份灵气、肉身浓度、丹田金丹、境界、寿元、饥饱、生育、心魔誓。
// 不含任何「人什么时候做什么」：那是决策层的事。规则函数见 BodyRules.*.cs。坐标单位 = 灵气场大格，时间单位 = 月（动作层的体力、队列按秒，见 Core/Act）。
using System;
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Body
{
    public sealed class Body
    {
        public const int Xue = Meridians.N;
        public int Id;
        public float X, Y;                // 所在大格（连续坐标）
        public bool Female;
        public float Age, Life;           // 岁；寿元上限
        public int Realm;                 // 0 练气（一窍未开即凡人） 1 筑基 2 金丹 3 元婴：身体开发到某程度的叫法
        public bool Alive = true; public string Cause = ""; public long BornTick, DeathTick;
        public int MotherId, FatherId;
        public int Species = -1;          // 物种（Xianxia.Life.Species.Of 查表：−1 = 人那一行，其余 All 的下标）；身体规则只读物种数据，不分人兽

        // ---------- 窍穴 ----------
        public int[] XueElem = new int[Xue];          // 亲近的属性，-1 不亲近（出生定）
        public float[] XueCap0 = new float[Xue];      // 天生容量
        public float[] XueCap = new float[Xue];       // 现在容量（已开的才有；拓宽变大，不遗传）
        public float[] XueFill = new float[Xue];      // 未开亲近窍穴里已灌进的灵气
        public ulong XueOpen;                         // 已开位图
        public float[] XueHurt = new float[Xue];      // 经脉伤势（0 = 完好；每月自愈一点，见 BodyRules.Heal）
        public bool IsOpen(int i) => Meridians.Has(XueOpen, i);
        public int Opened => Meridians.Count(XueOpen);

        // ---------- 灵气与身体开发 ----------
        public float[] QiE = new float[5];            // 已炼化、存在已开窍穴里，按属性分
        public float Qi { get { float s = 0; foreach (var v in QiE) s += v; return s; } }
        public float[] Eff = new float[5];            // 各属性吸纳效率（由已开窍穴的灵根串算出）
        public float Mass = QiRules.BodyMass;         // 肉身质量
        public float Tempered;                        // 淬体打进肉身的灵气
        public float Rho => Tempered / Mass;          // 肉身灵气浓度 ρ
        public float Dantian, Core;                   // 丹田凝聚的灵气；金丹大小
        public float LastGain;                        // 上次被动吸纳所得（只读给表现层）

        // ---------- 饥饱、生育 ----------
        public bool Bigu;                             // 玩家强制辟谷；否则饭量按身体自养份额算（见 BodyRules.Need）
        public float GutK = 0.5f;                     // 肠胃：每 kg 体重每月最多过多少 kg 干食（胃容量 × 排空次数）
        public float Gulped;                          // 本月已吞下的干食 kg（月末清零）
        public float Eaten, Reserve, Deficit;         // 本月吃进的可消化物 kg；体内储备；累计亏空
        public long PregnantAt = -1; public int PregFather;
        public float[] Drive, FetusDrive;   // 四样天性权重（遗传，一生不变）；胎儿的
        public int[] FetusElem = new int[Xue]; public float[] FetusCap0 = new float[Xue];
        public long LactUntil = -1;
        public float Milked;                          // 本月已出的奶 kg（月末清零）

        // ---------- 蛋白（身体第 1 组） ----------
        public float EatenPro, ProtRes, ProtDef, Stunt, FetusLack;   // 本月吃进的蛋白 kg；可动用储备；累计亏；发育差 0..1；胎里亏
        public float ProtRebuilt, ProtBurned, ProtWaste;             // 累计账：还亏重建、折能、排掉
        public float[] Ate = new float[Comps.N];                     // 累计吞下的各成分 kg（守恒对账）

        // ---------- 秒级生理：环境、体温、含水、伤 ----------
        public Env Env;                                   // 所处环境（Clock 算；On = false 不推进）
        public float Tc = 37;                             // 核心体温 °C
        public float WaterLack, WaterOut, Drank;          // 缺的水 kg；待归海的失水 kg（Flush 结清）；累计喝下 kg
        public double HeatMade, HeatLost, HeatFire;       // 热账 J：产热、散失（含出汗）、受火
        public float MetMade, MetOut;   // 本月代谢生的水 kg、其中补不进身体（不缺水）随尿走的 kg
        public float Wound, Bruise, Bleed, Bled, BloodOut, BledOut;   // 切口 kg、挫伤、出血率 kg/s、已失血 kg、待落地 kg、累计落地 kg
        public string Doom;                               // 秒级过程判下的死因（Flush 执行）

        // ---------- 感知、誓 ----------
        public bool Asleep;                           // 睡着时感官几乎关闭；由动作层 Verb.Sleep 置、睡完清
        public float EyeK = 1, EarK = 1, NoseK = 1;   // 2a：眼、耳、鼻灵敏度倍数（人 = 1；动物按物种）
        public List<(int who, long tick)> Felt = new List<(int, long)>();   // 察觉到被谁神识探查
        public int Xinmo;
        public List<Oath> Oaths = new List<Oath>();

        // ---------- 动作与体力（3a） ----------
        public Xianxia.Act.Queue Queue = new Xianxia.Act.Queue();   // 行动队列（由 Core/Will 排，3b）
        public float Shivered;                        // 诊断：累计发抖耗的 kg（不清零）
        public float Fatigue, Sleepy;                 // 疲劳（0..1）、困倦（醒 16 小时为 1，欠睡可超过 1）
        public (int by, int thing, double at) Tug = (0, 0, -1);   // 最近一次被拉：谁、拉哪件、何时（秒）
        public double TugFelt = -1;                   // 本体感已报到哪次
        public float Worked;                          // 本月动作额外做功折成的可消化物 kg（Metabolize 并入当月需要）
        public Dictionary<int, (float n, double at)> Skill = new Dictionary<int, (float, double)>();   // 熟练：键见 Act.Skill.Key

        // ---------- 由窍穴算出的只读量 ----------
        public int[] Counts => Meridians.OpenCounts(XueElem, XueOpen);
        public float CapOf(int e) { float s = 0; for (int i = 0; i < Xue; i++) if (XueElem[i] == e && IsOpen(i)) s += XueCap[i]; return s; }
        public float CapSum { get { float s = 0; for (int i = 0; i < Xue; i++) if (IsOpen(i)) s += XueCap[i]; return s; } }
        public float InnateCap(int e) { float s = 0; for (int i = 0; i < Xue; i++) if (XueElem[i] == e) s += XueCap0[i]; return s; }
        public bool Mortal => Meridians.Affine(XueElem) == 0;
        public float Shenshi => CapSum <= 0 ? 0 : 40 + 6 * (float)Math.Sqrt(CapSum) + 20 * Rho;   // 调度灵气的本事
        public LingGen LG => new LingGen(Counts, Eff);
        public int Cell => WorldField.Idx(Math.Clamp((int)X, 0, WorldField.GW - 1), Math.Clamp((int)Y, 0, WorldField.GH - 1));

        // 体内所有灵气：存量 + 未开窍穴里灌进的 + 肉身 + 丹田 + 金丹（守恒对账用）
        public float AllQi { get { float s = Qi + Tempered + Dantian + Core; foreach (var v in XueFill) s += v; return s; } }
    }

    // 心魔誓：条款由人定（Thing 用调用方约定的写法，空 = 不限）
    public enum ClauseKind { NoAttack, Give, Teach, Defend }
    public sealed class Clause { public ClauseKind Kind; public int Who; public long Due = -1; public string Thing; public bool Done; }
    public sealed class Oath { public int Id; public long At; public List<Clause> Clauses = new List<Clause>(); public bool Broken; }
    public enum DeedKind { Attack, Give, Teach, LeftUnaided }
    public sealed class Deed { public DeedKind Kind; public int Target; public string Thing; }

    // 世上所有身体的容器：只登记，不含行为
    public sealed class Bodies
    {
        public readonly List<Body> All = new List<Body>();
        readonly Dictionary<int, Body> _byId = new Dictionary<int, Body>();
        int _next = 1;
        public int NextOath = 1;                      // 誓的编号（每个世界各自计数）
        public Body Add(Body b) { b.Id = _next++; All.Add(b); _byId[b.Id] = b; return b; }
        public Body Get(int id) => _byId.TryGetValue(id, out var b) ? b : null;
        public void Remove(Body b) { if (_byId.Remove(b.Id)) All.Remove(b); }   // 并回群里（成群小动物离开感知后）：身体不再单列
        public double Qi() { double t = 0; foreach (var b in All) t += b.AllQi; return t; }
    }
}
