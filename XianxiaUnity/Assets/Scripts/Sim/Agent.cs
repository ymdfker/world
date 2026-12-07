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
        public List<(int who, long tick)> Felt = new List<(int, long)>();   // 察觉到被谁神识探查
        public int Xinmo;                    // 心魔数（违誓所致）

        // ---------- 由窍穴算出的只读量 ----------
        public int[] Counts => Meridians.OpenCounts(XueElem, XueOpen);   // 各属性已开窍穴数
        public float CapOf(int e) { float s = 0; for (int i = 0; i < 36; i++) if (XueElem[i] == e && IsOpen(i)) s += XueCap[i]; return s; }
        public float CapSum { get { float s = 0; for (int i = 0; i < 36; i++) if (IsOpen(i)) s += XueCap[i]; return s; } }
        public float InnateCap(int e) { float s = 0; for (int i = 0; i < 36; i++) if (XueElem[i] == e) s += XueCap0[i]; return s; }
        public bool Mortal => Meridians.Affine(XueElem) == 0;           // 一个亲近窍穴都没有
        public int K { get { int k = 0; for (int e = 0; e < 5; e++) if (InnateCap(e) > 0) k++; return k; } }
        public int Dominant
        {
            get
            {   // 各属性容量一趟算完（逐属性按窍穴序累加，与 CapOf / InnateCap 结果相同，只是不重复扫 36 窍）
                System.Span<float> cap = stackalloc float[5], inn = stackalloc float[5];
                for (int i = 0; i < 36; i++) { int e = XueElem[i]; if (e < 0 || e >= 5) continue; if (IsOpen(i)) cap[e] += XueCap[i]; inn[e] += XueCap0[i]; }
                int b = 0; for (int e = 1; e < 5; e++) if (cap[e] > cap[b] || (cap[e] == cap[b] && inn[e] > inn[b])) b = e; return b;
            }
        }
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
        public List<Food> Foods = new List<Food>();   // 随身食物
        public float Gathered;                         // 这个月已经采了多少斤
        public int TendedN;                            // 这个月已经照料了几格庄稼
        public Agent Carrying;                         // 这个月抱着 / 背着谁（走到哪带到哪）
        public bool Bigu; public float Eaten, Reserve, Deficit;          // 这个月吃了多少斤；体内储备；累计亏空
        public bool Female;
        public int MotherId, FatherId;
        public long PregnantAt = -1; public int PregFather;                 // 怀孕起始月、孩子的父亲
        public int[] FetusElem = new int[36]; public float[] FetusCap0 = new float[36];   // 胎儿的窍穴（受孕时由父母遗传定下）
        public long LactUntil = -1;   // 有奶到哪个月为止：生下孩子起有奶，月月喂就一直有，不喂就回奶
        public long DownUntil = -1;   // 倒地（斗法打到无力抵抗）到哪个月为止
        public bool Yielding;          // 此刻不抵抗（自己的选择）
        public List<Oath> Oaths = new List<Oath>();   // 心魔誓
        public List<JadeSlip> Slips = new List<JadeSlip>();   // 随身玉简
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
