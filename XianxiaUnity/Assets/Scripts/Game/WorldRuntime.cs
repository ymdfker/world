// 世界运行：把世界模拟（Xianxia.Sim）接进 3D 场景
//   每 2 秒 = 1 个月；打坐时光阴加速 6 倍（闭关）
//   玩家也是世界里的一个修士：灵根随机，开窍、筑基、结丹、寿元都按同一套规则；回灵从脚下灵气场里吸
//   模拟的格子（10 米一格）↔ 地形上的位置
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Player;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class WorldRuntime : MonoBehaviour
    {
        public static WorldRuntime I { get; private set; }

        public GameObject npcPrefab, herbPrefab, orePrefab;
        public float secondsPerMonth = 2f, meditateSpeedup = 6f;
        public int seed = 7;
        public bool peaceful;        // 自动试玩时打开：没人会袭击玩家

        public WorldField Field { get; private set; }
        public WorldSim Sim { get; private set; }
        public Agent Player { get; private set; }
        public QiCultivator Qi { get; private set; }
        public Transform PlayerT { get; private set; }
        public float TickFrac { get; private set; }
        public bool PlayerDead { get; private set; }
        public int Lives { get; private set; } = 1;

        public NpcAvatars Avatars { get; private set; }
        public PlayerCraft Craft { get; private set; }
        public InnerView Neishi { get; private set; }
        public ItemMarkers Markers { get; private set; }
        public GameUI UI { get; private set; }
        public Combat Combat { get; private set; }
        public QiFx QiFx { get; private set; }

        public TerrainStreamer Streamer { get; private set; }
        float _acc, _worstDt, _perfT, _worstStageMs; int _worstStage, _slowFrames, _gc0;

        void Awake() { I = this; }

        [Tooltip("松杉类树（空则在编辑器里自动取 Settings/Guofeng/Props 里的国风树）")] public GameObject[] pineTrees;
        [Tooltip("阔叶、枫类树（同上）")] public GameObject[] broadTrees;
        static GameObject[] LoadProps(GameObject[] given, params string[] names)
        {
            if (given != null && given.Length > 0) return given;
            var list = new System.Collections.Generic.List<GameObject>();
#if UNITY_EDITOR
            foreach (var n in names) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Settings/Guofeng/Props/{n}.prefab"); if (g != null) list.Add(g); }
#endif
            return list.ToArray();
        }

        // 开天存档路径：种子、尺寸、规则代码指纹进文件名——规则一改就换新档，不会读到旧世界
        //   天地档只看 Rules 的代码；草木矿点档再加上 Sim 的代码（人、地力、草木规则变了都换档）
        string CachePath(string kind = "world", params string[] dirs)
        {
            if (dirs.Length == 0) dirs = new[] { "Scripts/Rules" };
            string ver = Application.version;
#if UNITY_EDITOR
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var sb = new System.Text.StringBuilder();
                foreach (var d in dirs)
                    foreach (var f in System.Linq.Enumerable.OrderBy(System.IO.Directory.GetFiles(System.IO.Path.Combine(Application.dataPath, d), "*.cs"), x => x, System.StringComparer.Ordinal))
                        sb.Append(System.IO.File.ReadAllText(f));
                ver = System.BitConverter.ToString(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").Substring(0, 12);
            }
            string dir = System.IO.Path.Combine(Application.dataPath, "../Library/XianxiaWorldCache");
#else
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "WorldCache");
#endif
            return System.IO.Path.Combine(dir, $"{kind}_s{seed}_{WorldField.GW}x{WorldField.GH}_{ver}.bin");
        }

        void Start()
        {
            WorldField.Configure(1000, 1000);
            Field = new WorldField { Seed = seed };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string wPath = CachePath(); float tHash = (float)sw.Elapsed.TotalSeconds;
            Field.Init(wPath);
            float tField = (float)sw.Elapsed.TotalSeconds; sw.Restart();
            Sim = new WorldSim(Field) { ItemsCachePath = CachePath("items", "Scripts/Rules", "Scripts/Sim") };
            Sim.Init();
            Debug.Log($"[Xianxia] 开天：天地 {tField:F1} 秒（{(Field.LoadedFromCache ? "读存档" : "现生成，已存档")}），人与万物 {sw.Elapsed.TotalSeconds:F1} 秒（含代码指纹 {tHash:F2} 秒；草木矿点{(Sim.ItemsFromCache ? "读存档" : "现长，已存档")}）");
            Par.Opt.MaxDegreeOfParallelism = Mathf.Max(1, System.Environment.ProcessorCount / 2);   // 开天后后台演算只用一半的核，给画面留余地
            var sw2 = System.Diagnostics.Stopwatch.StartNew();
            Streamer = gameObject.AddComponent<TerrainStreamer>();
            Streamer.Init(Field);
            float tStream = (float)sw2.Elapsed.TotalSeconds; sw2.Restart();
            Qi = FindAnyObjectByType<QiCultivator>();
            if (Qi == null) { Debug.LogError("[Xianxia] 场景里没有挂 QiCultivator 的角色，世界模拟无法接入玩家"); enabled = false; return; }
            PlayerT = Qi.transform;

            QiFx = gameObject.AddComponent<QiFx>();
            gameObject.AddComponent<NpcActs>();
            gameObject.AddComponent<WorldMap>().W = this;
            var trees = gameObject.AddComponent<TreeScatter>(); trees.W = this;
            trees.Pines = LoadProps(pineTrees, "黄山松A", "黄山松B", "杉"); trees.Broads = LoadProps(broadTrees, "阔叶树A", "阔叶树B", "枫树");
            Craft = gameObject.AddComponent<PlayerCraft>();
            Neishi = gameObject.AddComponent<InnerView>();
            Avatars = gameObject.AddComponent<NpcAvatars>();
            Markers = gameObject.AddComponent<ItemMarkers>();
            Combat = gameObject.AddComponent<Combat>();
            UI = gameObject.AddComponent<GameUI>();

            Sim.OnEvent += ev => UI.OnEvent(ev);
            Sim.OnDeath += OnDeath;
            Sim.OnAutoTarget += (a, t) => { if (a == Player && !Neishi.On) UI.Banner($"冲穴目标：「{Meridians.Names[t]}」（V 内视可改）", 2.5f); };
            Sim.OnApprenticeRequest += (s, t) => UI.AskTakeDisciple(s);
            Sim.OnAttackPlayer = (a, p) => !peaceful && !PlayerDead && Combat.BeginAmbush(a);

            var start = PlayerT.position;
            if (Field.Towns.Count > 0)
            {
                var t0 = Field.Towns[0];
                start = CellToWorld(t0.X + 0.5f, t0.Y + 0.5f) + Vector3.up * 1.0f;
                Streamer.BuildNearNow(start);
                var cc0 = PlayerT.GetComponent<CharacterController>();
                if (cc0 != null) cc0.enabled = false;
                PlayerT.position = start;
                if (cc0 != null) cc0.enabled = true;
            }
            SpawnPlayer(start);
            Debug.Log($"[Xianxia] 开局其余：远景地形 {tStream:F1} 秒，组件与近景 {sw2.Elapsed.TotalSeconds:F1} 秒");
            Debug.Log($"[Xianxia] 世界模拟已接入：修士 {Sim.Agents.Count} 人，野生灵药 {Sim.Herbs.Count} 株，矿材 {Sim.Ores.Count} 处");
        }

        // ---------- 玩家 ----------
        void SpawnPlayer(Vector3 at)
        {
            var (cx, cy) = ClampCell(WorldField.WorldToCell(at.x, at.z));
            // 过渡：玩家先重掷到有亲近窍穴的身子（凡人开局的玩法等阶段 3 决策层与生计做完再说）
            Agent a = null;
            for (int k = 0; k < 200; k++)
            {
                a = Sim.NewAgent(cx, cy, 16);
                if (!a.Mortal) break;
                Sim.Agents.Remove(a); Sim.ById.Remove(a.Id);
            }
            a.IsPlayer = true; a.Bigu = true;   // 玩家暂默认已辟谷
            a.Foods.Add(new Food { Kind = FoodKind.Grain, Jin = WorldSim.StartGrain });   // 和开天时人人一样的随身口粮（初始条件）
            Player = a;
            PlayerDead = false;
            SyncCaps();
            Qi.shenshiCap = a.Shenshi;
            Qi.regenSource = DrawQi;
            Qi.Meditating = false;
            QiFx.Register(a, PlayerT, true);
            Sim.Log($"{a.Name} 踏入仙途：{a.TalentLabel}，年方十六，寿元约 {(int)a.Life} 年", a, true);
        }

        public void Reincarnate()
        {
            if (!PlayerDead) return;
            Lives++;
            var t = Field.Towns[Random.Range(0, Field.Towns.Count)];
            var p = CellToWorld(t.X + 0.5f, t.Y + 3.5f) + Vector3.up * 0.3f;
            var cc = PlayerT.GetComponent<CharacterController>();
            Streamer.BuildNearNow(p);
            if (cc != null) cc.enabled = false;
            PlayerT.position = p;
            if (cc != null) cc.enabled = true;
            SpawnPlayer(p);
            Combat.ResetPlayer();
        }

        void OnDeath(Agent dead, Agent killer)
        {
            if (dead == Player)
            {
                PlayerDead = true;
                Qi.Meditating = false;
                UI.ShowDeath(dead, killer);
            }
            else Avatars.OnAgentDeath(dead);
        }

        // 回灵：从玩家周身 5×5 格的灵气场里吸（灵脉旁快、荒地慢、打坐时光阴加速也吸得多）
        float DrawQi(int e, float wantDuel)
        {
            if (Player == null || PlayerDead || FieldBusy) return 0;   // 天地正在后台演算，这一瞬先不吸
            float want = wantDuel / WorldSim.ManaToDuel, got = 0;
            float k = WorldSim.AbsorbK * WorldSim.RealmAbsorb[Player.Realm] * Player.Eff[e] * Time.deltaTime / secondsPerMonth * (Player.Meditating ? meditateSpeedup : 1);
            int cx = (int)Player.X, cy = (int)Player.Y;
            for (int dy = -2; dy <= 2 && got < want; dy++)
                for (int dx = -2; dx <= 2 && got < want; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (!WorldField.InMap(x, y)) continue;
                    got += Field.Absorb(x, y, (Element)e, Mathf.Min(want - got, Field.At(x, y, (Element)e) * k));
                }
            _drawn += got;
            return got * WorldSim.ManaToDuel;
        }
        float _drawn;
        // 灵气可视化用：上次取走以来回灵吸了多少（灵气场单位/秒）
        public float TakeDrawn(float dt) { float r = dt > 0 ? _drawn / dt : 0; _drawn = 0; return r; }

        // ---------- 每帧 ----------
        void Update()
        {
            if (Sim == null) return;
#if UNITY_EDITOR
            // 卡顿体检：每 10 秒在控制台记一次这段时间里最长的一帧
            _worstDt = Mathf.Max(_worstDt, Time.unscaledDeltaTime); if (Time.unscaledDeltaTime > 0.05f) _slowFrames++;
            if (Time.unscaledTime - _perfT > 10) { Debug.Log($"[Xianxia] 帧时：近 10 秒最长一帧 {_worstDt * 1000:F0} ms，当前 {1 / Mathf.Max(1e-4f, Time.unscaledDeltaTime):F0} 帧/秒；模拟最长一段 {_worstStageMs:F0} ms（阶段 {_worstStage}）；地形 {Streamer.DebugStats()}；超 50 ms 的帧 {_slowFrames} 个；内存回收 {System.GC.CollectionCount(0) - _gc0} 次；各段最慢：{Perf.Take()}"); _worstDt = 0; _worstStageMs = 0; _slowFrames = 0; _gc0 = System.GC.CollectionCount(0); _perfT = Time.unscaledTime; }
#endif
            var kb = Keyboard.current;
            if (!PlayerDead)
            {
                var (cx, cy) = ClampCell(WorldField.WorldToCell(PlayerT.position.x, PlayerT.position.z));
                Player.X = Player.Tx = cx; Player.Y = Player.Ty = cy;
                // 打坐（R）：只能在地上；一动就出定
                if (kb != null && !UI.AnyWindow && kb.rKey.wasPressedThisFrame && Qi.Current == QiCultivator.Mode.Ground && !Combat.Active)
                    SetMeditating(!Player.Meditating);
                if (Player.Meditating && !Neishi.On && kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed || kb.spaceKey.isPressed || kb.eKey.isPressed))
                    SetMeditating(false);
                if (Combat.Active && Player.Meditating) SetMeditating(false);
            }

            float speed = !PlayerDead && Player.Meditating ? meditateSpeedup : 1;
            _acc += Time.deltaTime * speed / secondsPerMonth;
#if UNITY_EDITOR
            var sw = System.Diagnostics.Stopwatch.StartNew(); int st0 = _stage;
#endif
            if (_stage == 0 && _acc >= 1) { _acc -= 1; MonthBegin(); }
            else if (_stage > 0) MonthContinue();
#if UNITY_EDITOR
            float ms = (float)sw.Elapsed.TotalMilliseconds;
            if (ms > _worstStageMs) { _worstStageMs = ms; _worstStage = st0; }
#endif
            if (_acc > 1) _acc = 1;
            TickFrac = Mathf.Clamp01(_acc);
        }

        public void SetMeditating(bool on)
        {
            if (Player == null) return;
            Player.Meditating = on;
            Qi.Meditating = on;
            var sit = PlayerT.GetComponent<SitPose>();
            if (sit == null) sit = PlayerT.gameObject.AddComponent<SitPose>();
            sit.sitting = on;
        }

        // 饿了就吃身上的东西；玩家暂按已辟谷（Need=0）不会进到这里，留给以后
        void EatMeals(Agent p)
        {
            float want = WorldSim.Need(p) - p.Eaten + p.Deficit;
            if (want <= 0.01f) return;
            foreach (var f in p.Foods.OrderBy(f => f.Kind == FoodKind.Fruit ? 0 : f.Kind == FoodKind.Root ? 1 : 2).ToList())
            {
                if (want <= 0.01f) break;
                want -= Sim.Eat(p, f, want);
            }
        }

        // 一个月分几帧做：天地（灵气、水）和野食逐格（最重）放后台线程，人、物、野食各占一帧，免得每月卡一下
        int _stage; System.Threading.Tasks.Task _fieldTask;
        bool _alive0; int _realm0, _opened0; float _cap0;
        const int AgentsPerFrame = 40;
        public bool FieldBusy => _fieldTask != null && !_fieldTask.IsCompleted;
        void MonthBegin()
        {
            foreach (var a in Sim.Agents) { a.PX = a.X; a.PY = a.Y; }
            Sim.StepBegin();
            int nextM = (int)((Field.Tick + 1) % 12) + 1;
            var herbs = Sim.Herbs.ToArray();
            _fieldTask = System.Threading.Tasks.Task.Run(() => { Field.Step(); Sim.StepWildAhead(nextM); Sim.StepHerbsAhead(herbs); });   // 天地 + 野食逐格，都只碰格子数据
            _stage = 1;
        }
        void MonthContinue()
        {
            switch (_stage)
            {
                case 1:
                    if (FieldBusy) return;
                    if (_fieldTask.IsFaulted) Debug.LogException(_fieldTask.Exception);
                    _fieldTask = null;
                    _alive0 = !PlayerDead && Player.Alive;
                    if (_alive0) { SyncManaToSim(); _realm0 = Player.Realm; _opened0 = Player.Opened; _cap0 = Player.CapSum; EatMeals(Player); }
                    Sim.StepAgentsStart();
                    _stage = 10; break;
                case 10:   // 每帧一批人
                    if (_alive0) SyncManaToSim();
                    bool done = Sim.StepAgentsBatch(AgentsPerFrame);
                    if (done) Sim.StepAgentsEnd();
                    if (_alive0 && Player.Alive)
                    {
                        if (Player.Opened != _opened0 || Player.Realm != _realm0 || Player.CapSum != _cap0) { SyncCaps(); _opened0 = Player.Opened; _cap0 = Player.CapSum; }
                        else SyncManaFromSim();
                        Qi.shenshiCap = Player.Shenshi;
                        if (Player.Realm != _realm0) { UI.Banner($"突破！{WorldSim.RealmNames[_realm0]} → {Player.RealmName}"); _realm0 = Player.Realm; }
                    }
                    if (done) _stage = 2;
                    break;
                case 2: Sim.StepItems(); _stage = 3; break;
                case 3: Sim.StepSpirit(); _stage = 4; break;
                default: Sim.StepEnd(); _stage = 0; break;
            }
        }

        // 玩家的灵气：世界 QiE[e]（灵气场单位）是本体，3D 分属性灵力池（斗法单位）是它的镜像。
        //   池子比世界多出的，是回灵从灵气场吸来的（DrawQi 已从场里扣过）；
        //   池子比世界少的，是御风、神行、出手花掉的——散回玩家脚下，不凭空消失。
        //   规则：调用会改动玩家 QiE 的模拟函数前先 SyncManaToSim，调完 SyncManaFromSim。
        static float[] PoolsOf(Agent a) { var p = new float[5]; for (int e = 0; e < 5; e++) p[e] = a.QiE[e] * WorldSim.ManaToDuel; return p; }
        public void SyncManaToSim()
        {
            if (Player == null || PlayerDead || Qi.Pool == null) return;
            var spent = new float[5];
            for (int e = 0; e < 5; e++)
            {
                float q = Mathf.Max(0, Qi.Pool[e] / WorldSim.ManaToDuel);
                if (q < Player.QiE[e]) spent[e] = Player.QiE[e] - q;
                Player.QiE[e] = q;
            }
            Sim.Deposit(Player, spent);
        }
        public void SyncManaFromSim() { if (Player != null) Qi.SetPools(PoolsOf(Player)); }
        // 开窍、拓宽、突破后：池上限换成身体的（以世界的 QiE 为准）；万一存量超过容量，多出的散回脚下灵气场
        public void SyncCaps()
        {
            if (Player == null) return;
            var caps = new float[5];
            var spill = new float[5];
            for (int e = 0; e < 5; e++)
            {
                float cap = Player.CapOf(e);
                caps[e] = cap * WorldSim.ManaToDuel;
                if (Player.QiE[e] > cap) { spill[e] = Player.QiE[e] - cap; Player.QiE[e] = cap; }
            }
            Qi.SetCaps(caps, Player.Counts);
            Sim.Deposit(Player, spill);
            Qi.SetPools(PoolsOf(Player));
        }
        // 当前光阴流速（月/秒）
        public float MonthsPerSec => 1f / secondsPerMonth * (Player != null && Player.Meditating ? meditateSpeedup : 1);

        // ---------- 坐标 ----------
        public static (float, float) ClampCell((float cx, float cy) c) => (Mathf.Clamp(c.cx, 0, WorldField.GW - 0.01f), Mathf.Clamp(c.cy, 0, WorldField.GH - 0.01f));
        // 地面高度：取模拟层地势的双线性插值（与 TerrainStreamer 的网格同源）
        public float GroundY(float x, float z) => Field != null && Field.Terrain != null ? TerrainStreamer.SampleHeight(Field, x, z) : 0;
        public Vector3 CellToWorld(float cx, float cy)
        {
            var (x, z) = WorldField.CellToWorld(cx, cy);
            return new Vector3(x, GroundY(x, z), z);
        }
        public float DistToPlayer(Agent a)
        {
            var p = CellToWorld(a.X, a.Y);
            return Vector2.Distance(new Vector2(p.x, p.z), new Vector2(PlayerT.position.x, PlayerT.position.z));
        }
        // 方位描述（东南西北 + 距离）
        public string Direction(float fromX, float fromY, float toX, float toY)
        {
            float dx = toX - fromX, dy = toY - fromY;
            float d = Mathf.Sqrt(dx * dx + dy * dy) * WorldField.CellMeters;
            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;   // 格子 y 增大 = 世界 z 增大 = 北
            string[] dirs = { "东", "东北", "北", "西北", "西", "西南", "南", "东南" };
            int i = Mathf.RoundToInt(((ang % 360) + 360) % 360 / 45) % 8;
            return $"{dirs[i]}方约 {d:F0} 米";
        }
    }
}
