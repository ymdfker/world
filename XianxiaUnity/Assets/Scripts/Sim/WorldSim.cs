// 世界模拟 · 主体：天地 + 人
//   天道：灵气守恒；灵气炼化后才能用；窍穴亲近物理（Rules/Meridians）；真实世界的生理（吃饭、生育、寿数）
//   本文件：出生、开天人口、每月推进、吸纳、死亡；其余物理见各 partial 文件
//   「人什么时候做什么」不是天道：阶段 3 的决策层接管之前，NPC 照旧跑网页原型移植来的剧本（选地方、打坐、采药、斗法……）
// 纯 C#，不依赖 Unity。1 次 Step = 1 个月。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const int Xue = 36;
        public static readonly string[] RealmNames = { "练气", "筑基", "金丹", "元婴" };
        public static readonly float[] RealmLife = { 100, 180, 400, 900 };
        public static readonly float[] RealmMult = { 1, 4, 16, 64 };
        public static readonly float[] RealmSpeed = { 100, 120, 150, 200 };   // 每月移动格数：凡人一天走 20–30 km，一个月走遍这 1 km 见方的地图绰绰有余（地图尺度上已饱和，修士只是更快）
        public static readonly float[] RealmVision = { 12, 16, 22, 30 };
        public static readonly float[] RealmAbsorb = { 1, 1.6f, 2.5f, 4 };
        public const float AbsorbK = 0.22f;
        public const float DanBase = 1600, YingBase = 9000;
        public const float MortalLifeMin = 55, MortalLifeMax = 85;

        public int TargetPop = 220;
        public float Aggression = 1;
        public bool WuxingOn = true;

        public readonly WorldField Field;
        public List<Agent> Agents = new List<Agent>();
        public readonly Dictionary<int, Agent> ById = new Dictionary<int, Agent>();
        int _nextId = 1;
        public readonly List<WorldEvent> Events = new List<WorldEvent>();
        public readonly Stats Stat = new Stats();
        public sealed class Stats { public int Old, Starve, Childbirth, Killed, Breakthrough, Fights, BigFights, Apprentices; }

        public long Tick => Field.Tick;
        public int Year => (int)(Field.Tick / 12);

        // ---------- 随机数（与灵气场共用一条，同一种子结果可复现） ----------
        double Rand() => Field.Rng.Next();
        float Rand(float a, float b) => a + (b - a) * (float)Field.Rng.Next();
        int RandInt(int a, int b) => (int)Math.Floor(a + (b + 1 - a) * Field.Rng.Next());
        public Func<double> RngFunc => () => Field.Rng.Next();

        public WorldSim(WorldField field) { Field = field; }

        // 3D 层可挂：有事发生时通知（大事记、提示）
        public event Action<WorldEvent> OnEvent;
        public void Log(string text, Agent a = null, bool important = false)
        {
            var ev = new WorldEvent { Tick = Field.Tick, Text = text, Important = important, AgentId = a?.Id ?? 0 };
            Events.Add(ev);
            if (Events.Count > 400) Events.RemoveAt(0);
            OnEvent?.Invoke(ev);
        }

        // ---------- 初始化与每月推进 ----------
        public void Init()
        {
            Agents.Clear(); ById.Clear(); _nextId = 1;
            InitFertility();
            InitAgents();
            InitItems();
        }

        public void Step()
        {
            StepBegin();
            Field.Step();
            StepAfterField();
            StepMid();
            StepEnd();
        }

        // 一个月拆成几段（3D 层把它们分到相邻几帧里做、天地一段放后台线程，免得一帧卡住；顺序与 Step 相同）
        public void StepBegin()
        {
            // 远处粗算：有活人、有庄稼的区块按月细算，其余区块粗算
            Field.ClearActive();
            foreach (var a in Agents) if (a.Alive) Field.MarkActive((int)a.X, (int)a.Y);
            foreach (var c in Crops) if (!c.Gone) Field.MarkActive(c.X, c.Y);
        }
        public void StepAfterField() { Field.Tick++; StepAgents(); }
        public void StepAgentsStart() { Field.Tick++; StepAgentsBegin(); }
        public void StepMid() { StepItems(); StepSpirit(); }
        public void StepEnd() { StepFood(); StepGround(); }

        // ---------- 人 ----------
        static readonly string Surnames = "李王张刘陈杨赵黄周吴徐孙胡朱高林何郭马罗梁宋郑谢韩唐冯董萧程曹袁邓许傅沈曾彭吕苏卢蒋蔡贾丁魏薛叶阎余潘杜戴夏钟汪田任姜范方石姚谭廖邹熊陆郝孔白崔康毛邱秦江史顾侯邵孟龙段雷钱汤尹黎易常武乔贺赖龚文";
        static readonly string Given = "青云玄清明远尘风霄阳月星辰华灵寒松竹梅兰雪霜岳川海山逸凡若安宁静致修然墨羽琛瑶珩璃";
        string MakeName()
        {
            var s = Surnames[RandInt(0, Surnames.Length - 1)].ToString();
            int n = Rand() < 0.5 ? 1 : 2;
            for (int i = 0; i < n; i++) s += Given[RandInt(0, Given.Length - 1)];
            return s;
        }

        // 记下本月所为（同月里优先级高的覆盖低的）
        static int ActRank(Act a) => a switch { Act.Travel => 1, Act.Cultivate => 2, Act.Harvest => 3, Act.Mine => 3, Act.Trade => 4, Act.Apprentice => 5, Act.Teach => 5, Act.Insight => 6, Act.Alchemy => 7, Act.Forge => 7, Act.Fight => 8, Act.Breakthrough => 9, _ => 0 };
        public void Did(Agent a, Act act, Agent with = null, string note = null, int elem = -1)
        {
            if (a == null) return;
            if (a.DoingTick == Field.Tick && ActRank(act) < ActRank(a.Doing)) return;
            a.Doing = act; a.DoingTick = Field.Tick; a.DoingWith = with?.Id ?? 0; a.DoingNote = note; a.DoingElem = elem;
        }

        bool Did2(Agent student, Agent master, string sNote, string mNote) { Did(student, Act.Apprentice, master, sNote); Did(master, Act.Teach, student, mNote); return true; }

        // 一个人出生：elem / cap0 为空时按第一代掷法（开天的初始条件），否则照给定（遗传，见任务 10）
        public Agent NewAgent(float x, float y, float age, int[] elem = null, float[] cap0 = null)
        {
            var a = new Agent { Id = _nextId++, Name = MakeName(), X = x, Y = y, PX = x, PY = y, Tx = x, Ty = y, Retarget = RandInt(0, 5), Age = age, BornTick = Field.Tick };
            if (elem == null) Meridians.RollFirst(a.XueElem, a.XueCap0, RngFunc);
            else { Array.Copy(elem, a.XueElem, Xue); Array.Copy(cap0, a.XueCap0, Xue); }
            InitXue(a);
            a.Traits = new Traits { Aggr = Sq(Rand(0.05f, 1)), Social = Rand(0.2f, 1), Greed = Rand(0.1f, 1), Caution = Rand(0.2f, 1) };
            a.Female = Rand() < 0.5;
            a.Life = Rand(MortalLifeMin, MortalLifeMax);
            a.Reserve = ReserveMonths * Need(a);
            Agents.Add(a); ById[a.Id] = a;
            return a;
        }
        static float Sq(float v) => v * v;

        // 旁人眼中的「强弱」（剧本式行为用，阶段 3 删）
        public float Power(Agent a)
        {
            float b = 10 + a.Opened + a.Qi * 0.5f + a.Body * 0.3f + a.Dantian * 0.5f + a.Core;
            return b * RealmMult[a.Realm] * (WuxingOn ? 1 : 1 + 0.08f * (a.K - 1));
        }

        // ---------- 空间索引 ----------
        const int Bucket = 4;
        static int BW => (WorldField.GW + Bucket - 1) / Bucket; static int BH => (WorldField.GH + Bucket - 1) / Bucket;
        List<Agent>[] _buckets;
        void RebuildBuckets()
        {
            if (_buckets == null) { _buckets = new List<Agent>[BW * BH]; for (int i = 0; i < _buckets.Length; i++) _buckets[i] = new List<Agent>(); }
            foreach (var b in _buckets) b.Clear();
            foreach (var a in Agents)
            {
                int bx = Math.Min(BW - 1, Math.Max(0, (int)(a.X / Bucket))), by = Math.Min(BH - 1, Math.Max(0, (int)(a.Y / Bucket)));
                _buckets[by * BW + bx].Add(a);
            }
        }
        public void ForNear(float x, float y, float r, Action<Agent> fn)
        {
            if (_buckets == null) RebuildBuckets();
            int x0 = Math.Max(0, (int)Math.Floor((x - r) / Bucket)), x1 = Math.Min(BW - 1, (int)Math.Floor((x + r) / Bucket));
            int y0 = Math.Max(0, (int)Math.Floor((y - r) / Bucket)), y1 = Math.Min(BH - 1, (int)Math.Floor((y + r) / Bucket));
            for (int by = y0; by <= y1; by++)
                for (int bx = x0; bx <= x1; bx++)
                    foreach (var b in _buckets[by * BW + bx])
                        if (b.Alive && Hypot(b.X - x, b.Y - y) <= r) fn(b);
        }
        static float Hypot(float dx, float dy) => (float)Math.Sqrt(dx * dx + dy * dy);

        // ---------- 吸纳（打坐） ----------
        float AbsorbRateHint(Agent a, int x, int y)
        {
            float v = 0;
            for (int e = 0; e < 5; e++) if (a.Eff[e] > 0) v += a.Eff[e] * Field.At(x, y, (Element)e);
            return v;
        }
        float AbsorbFactor(Agent a) => 1 / (1 + a.Toxin / 40);

        // 打坐一个月（scale = 月数比例）：已开窍穴吸脚下一格同属性的灵气，存满为止；一窍未开时引气入体。返回吸进的量
        public float Cultivate(Agent a, float scale = 1)
        {
            if (!CanAct(a)) return 0;   // 倒地动不了
            int cx = (int)a.X, cy = (int)a.Y;
            float k = AbsorbK * RealmAbsorb[a.Realm] * AbsorbFactor(a) * Weak(a) * scale;
            float got = 0;
            for (int e = 0; e < 5; e++)
            {
                if (a.Eff[e] <= 0) continue;
                float room = a.CapOf(e) - a.QiE[e];
                if (room <= 0) continue;
                float take = Field.Absorb(cx, cy, (Element)e, Math.Min(room, Field.At(cx, cy, (Element)e) * k * a.Eff[e]));
                a.QiE[e] += take; got += take;
            }
            Induct(a, scale);
            a.LastGain = got;
            return got;
        }

        void Breakthrough(Agent a, int realm)
        {
            float oldLife = RealmLife[a.Realm];
            a.Realm = realm;
            a.Life += RealmLife[realm] - oldLife;
            string[] words = { "", "筑基成功", "丹田灵气凝为实质，结成金丹", "金丹反哺周身，灵体初成，结婴成功" };
            Did(a, Act.Breakthrough, null, words[realm]);
            Log($"{a.Name}（{a.TalentLabel}，{(int)a.Age} 岁）{words[realm]}", a, realm >= 2 || a.IsPlayer);
        }

        // ---------- 选地方、移动（剧本式，阶段 3 换成决策） ----------
        int CrowdAt(Agent a, float x, float y) { int n = 0; ForNear(x, y, 2, b => { if (b != a) n++; }); return n; }
        float CellValue(Agent a, int x, int y)
        {
            int crowd = CrowdAt(a, x, y);
            return (AbsorbRateHint(a, x, y) / (1 + 0.35f * crowd) + HerbLure(a, x, y)) * SocialFactor(a, x, y) * MarketFactor(a, crowd);
        }

        void ChooseTarget(Agent a)
        {
            float vis = RealmVision[a.Realm];
            float bestX = a.Tx, bestY = a.Ty;
            float bestV = CellValue(a, (int)a.Tx, (int)a.Ty) * 1.15f;
            void TryCell(float x, float y)
            {
                int ix = Math.Max(0, Math.Min(WorldField.GW - 1, (int)Math.Round(x))), iy = Math.Max(0, Math.Min(WorldField.GH - 1, (int)Math.Round(y)));
                if (!OnLand(ix, iy)) return;
                float v = CellValue(a, ix, iy);
                if (v > bestV) { bestV = v; bestX = ix; bestY = iy; }
            }
            for (int i = 0; i < 10; i++) { float ang = Rand(0, (float)Math.PI * 2), d = Rand(0, vis); TryCell(a.X + (float)Math.Cos(ang) * d, a.Y + (float)Math.Sin(ang) * d); }
            foreach (var v in Field.Veins)
            {
                if (a.Eff[(int)v.E] <= 0 || Hypot(v.X - a.X, v.Y - a.Y) > vis + 6) continue;
                TryCell(v.X + Rand(-3, 3), v.Y + Rand(-3, 3));
            }
            ExtraCandidates(a, TryCell);
            if (bestV < 0.05f)
            {
                for (int k = 0; k < 8; k++)
                {
                    float ang = Rand(0, (float)Math.PI * 2), d = Rand(vis, vis * 2.5f);
                    float wx = Math.Max(0, Math.Min(WorldField.GW - 1, a.X + (float)Math.Cos(ang) * d));
                    float wy = Math.Max(0, Math.Min(WorldField.GH - 1, a.Y + (float)Math.Sin(ang) * d));
                    if (OnLand((int)wx, (int)wy)) { bestX = (int)wx; bestY = (int)wy; break; }
                }
            }
            a.Tx = bestX + 0.5f; a.Ty = bestY + 0.5f;
        }

        void Move(Agent a)
        {
            float dx = a.Tx - a.X, dy = a.Ty - a.Y, d = Hypot(dx, dy), sp = RealmSpeed[a.Realm] * Weak(a);
            if (d <= sp) { a.X = a.Tx; a.Y = a.Ty; }
            else { a.X += dx / d * sp; a.Y += dy / d * sp; }
            a.X = Math.Max(0, Math.Min(WorldField.GW - 0.01f, a.X));
            a.Y = Math.Max(0, Math.Min(WorldField.GH - 0.01f, a.Y));
            var c = a.Carrying;
            if (c != null && c.Alive) { c.X = a.X; c.Y = a.Y; c.Tx = a.X; c.Ty = a.Y; }   // 抱着的人跟着走
        }

        // 抱起 / 背上一格之内的婴孩（两岁以下）或倒地的人：这个月走到哪带到哪。抱不抱由人决定
        public bool Carry(Agent a, Agent b)
        {
            if (a == null || b == null || a == b || !CanAct(a) || !b.Alive || Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            if (!(b.Age < 2 || IsDown(b)) || b.Carrying != null) return false;
            a.Carrying = b;
            return true;
        }

        // ---------- 生死 ----------
        public event Action<Agent, Agent> OnDeath;   // (死者, 凶手)
        public void Die(Agent a, string cause, Agent killer = null)
        {
            if (!a.Alive) return;
            a.Alive = false; a.Cause = cause; a.DeathTick = Field.Tick;
            if (killer != null) { killer.Kills++; Stat.Killed++; }
            else if (cause == "breakthrough") Stat.Breakthrough++;
            else if (cause == "starve") Stat.Starve++;
            else if (cause == "childbirth") Stat.Childbirth++;
            else Stat.Old++;
            ReleaseBody(a);            // 一身灵气散回天地，谁也拿不走
            DropAll(a);                                   // 随身之物全落在原地
            a.Techs.Clear(); a.Recipes.Clear(); a.Designs.Clear();   // 记在脑子里的随人而去
            if (a.Opened > 0 || killer != null || a.IsPlayer)
            {
                string how = killer != null ? $"死于 {killer.Name} 之手" : cause == "breakthrough" ? $"冲击{(a.Realm == 1 ? "金丹" : "元婴")}失败，身死道消" : cause == "starve" ? "饿死" : cause == "childbirth" ? "死于分娩" : "寿元耗尽";
                Log($"{a.RealmName} {a.Name}（{(int)a.Age} 岁）{how}", a, a.Realm >= 2 || a.IsPlayer);
            }
            OnDeath?.Invoke(a, killer);
        }

        // 开天第一批人（初始条件，不是世界规则）：全是 16–40 岁、窍穴未开的人，落脚在几处聚落附近、各带一年口粮兼种子；之后「镇」不再有任何作用
        public const float StartGrain = 360;
        // 陆地：不是海（高度 > 0）
        bool OnLand(int x, int y) => WorldField.InMap(x, y) && Field.Terrain.Height[WorldField.Idx(x, y)] > 0;
        // 能落脚安家：陆地、不是湖、不太陡
        bool Habitable(float x, float y)
        {
            int ix = (int)x, iy = (int)y;
            if (!OnLand(ix, iy)) return false;
            int i = WorldField.Idx(ix, iy);
            return Field.Water.Surf[i] <= 50 && Field.Terrain.Slope[i] < 0.6f;
        }

        void InitAgents()
        {
            for (int i = 0; i < TargetPop; i++)
            {
                float x = 0, y = 0; bool ok = false;
                var town = Field.Towns.Count > 0 ? Field.Towns[RandInt(0, Field.Towns.Count - 1)] : null;
                for (int k = 0; k < 50 && !ok; k++)
                {
                    if (town != null) { x = town.X + Rand(-4, 4); y = town.Y + Rand(-4, 4); }
                    else { x = Rand(2, WorldField.GW - 2); y = Rand(2, WorldField.GH - 2); }
                    x = Math.Max(0, Math.Min(WorldField.GW - 0.01f, x)); y = Math.Max(0, Math.Min(WorldField.GH - 0.01f, y));
                    ok = Habitable(x, y);
                }
                if (!ok && town != null) { x = town.X + 0.5f; y = town.Y + 0.5f; }
                var a = NewAgent(x, y, Rand(16, 40));
                a.Foods.Add(new Food { Kind = FoodKind.Grain, Jin = StartGrain });   // 开天时随身的口粮兼种子（初始条件）
            }
        }

        // 玩家每月由 3D 层决定是否打坐；其余规则照常
        public Func<Agent, bool> PlayerCultivates = a => a.Meditating;

        void StepAgents()
        {
            StepAgentsBegin();
            while (!StepAgentsBatch(int.MaxValue)) { }
            StepAgentsEnd();
        }

        // 分批：3D 层每帧做一批人，免得一帧卡住；顺序与一次做完相同
        List<Agent> _batch; int _batchAt;
        public void StepAgentsBegin() { RebuildBuckets(); _batch = Agents.ToList(); _batchAt = 0; }
        public bool StepAgentsBatch(int count)
        {
            for (int end = Math.Min(_batch.Count, _batchAt + count); _batchAt < end; _batchAt++)
            {
                var a = _batch[_batchAt];
                if (!a.Alive) continue;
                StepOne(a);
            }
            return _batchAt >= _batch.Count;
        }
        void StepOne(Agent a)
        {
            {
                a.Gathered = 0; a.TendedN = 0; a.Carrying = null;
                a.Yielding = false;
                a.Age += 1f / 12;
                if (a.Age >= a.Life) { Die(a, "old"); return; }
                if (!a.IsPlayer && a.Age >= 2 && CanAct(a))
                {
                    float ox = a.X, oy = a.Y;
                    if (!a.InRealtimeDuel)
                    {
                        bool held = SurvivePlan(a);   // 临时求生剧本（阶段 3 删）
                        if (!held && --a.Retarget <= 0) { ChooseTarget(a); a.Retarget = RandInt(3, 6); }
                        Move(a);
                    }
                    Did(a, Hypot(a.X - ox, a.Y - oy) > 0.05f ? Act.Travel : Act.Cultivate);
                    Cultivate(a);
                }
                else if (PlayerCultivates(a)) Cultivate(a);
                if (!a.Alive) return;
                AgentMonth(a);
                SurviveMonth(a);              // 临时求生剧本（阶段 3 删）
                Metabolize(a);
                if (a.Alive) Gestate(a);
                if (a.Alive && a.Oaths.Count > 0) CheckOathsDue(a);
            }
        }
        public void StepAgentsEnd()
        {
            StepSocial();
            Agents = Agents.Where(a => a.Alive).ToList();
            if (Field.Tick % 12 == 0)
                foreach (var id in ById.Where(kv => !kv.Value.Alive && Field.Tick - kv.Value.DeathTick > 600).Select(kv => kv.Key).ToList()) ById.Remove(id);
        }

        // 每人每月行动后（灵药、矿材、功法、炼丹、炼器、法宝灌注；剧本式，阶段 3 换成决策）
        void AgentMonth(Agent a)
        {
            a.Tolerance = Math.Max(0, a.Tolerance - TolDecay / 12);
            Harvest(a);
            if (!a.IsPlayer) ManageBag(a);
            Mine(a);
            TryInvent(a);
            Practice(a);
            a.Toxin = Math.Max(0, a.Toxin * 0.98f);
            TryAlchemy(a);
            if (!a.IsPlayer) EatPills(a);
            TryForge(a);
            if (!a.IsPlayer) ChargeArts(a);
        }

        public string Summary()
        {
            var byRealm = new int[4]; int mortal = 0;
            foreach (var a in Agents) { if (a.Opened == 0) mortal++; else byRealm[a.Realm]++; }
            float tot = 0;
            for (int e = 0; e < 5; e++) foreach (var v in Field.Field[e]) tot += v;
            return $"{Agents.Count} 人：凡人 {mortal}　{string.Join("　", RealmNames.Select((n, i) => $"{n} {byRealm[i]}"))}　｜　天地灵气 {tot:F0}　｜　累计：寿终 {Stat.Old}　饿死 {Stat.Starve}　难产 {Stat.Childbirth}　被杀 {Stat.Killed}　突破身死 {Stat.Breakthrough}　斗法 {Stat.Fights}（死 {DuelDeaths} 倒 {DuelDowns} 逃 {DuelEscapes}）　拜师 {Stat.Apprentices}";
        }
    }
}
