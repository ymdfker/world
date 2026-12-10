// 天地：网格地图 + 五行灵气场 + 灵脉 + 凡人聚落（与网页原型 w-field.js 同一套，同一种子结果完全一致）
//   灵气分地上、地下两层，闭合循环：地下顺裂隙往上冒，地上按万物五行亲近沉回地下；五行各自守恒
//   被吸收的灵气从地上移除；用掉或死者体内的灵气散回地上（守恒）
// 纯 C#，不依赖 Unity。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    // 与网页版 mulberry32 完全一致的随机数
    public sealed class Mulberry32
    {
        uint _a;
        public Mulberry32(int seed) { _a = unchecked((uint)seed); }
        public uint State { get => _a; set => _a = value; }   // 存档用
        public double Next()
        {
            unchecked
            {
                _a += 0x6D2B79F5;
                uint t = (_a ^ (_a >> 15)) * (1u | _a);
                t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Range(double a, double b) => a + (b - a) * Next();
        public int RangeInt(int a, int b) => (int)Math.Floor(Range(a, b + 1));
    }

    public sealed class Vein { public int X, Y; public Element E; public float Seep; }   // Seep：每月冒出量（仅供显示）
    public sealed class Town { public int X, Y; public string Name; }

    public sealed class WorldField
    {
        // 世界尺寸（进程级配置）：测试用小世界，游戏用 1000 × 1000（10 km）
        public static int GW { get; private set; } = 200;
        public static int GH { get; private set; } = 120;
        public const float CellMeters = 10f;
        public const int ChunkCells = 16;                       // 区块 = 16 × 16 大格 = 160 m
        public static int CW => (GW + ChunkCells - 1) / ChunkCells;
        public static int CH => (GH + ChunkCells - 1) / ChunkCells;
        public static int ChunkOf(int x, int y) => (y / ChunkCells) * CW + x / ChunkCells;
        public static void Configure(int w, int h) { GW = w; GH = h; }

        public int Seed = 7;
        public float Diffusion = 0.2f;
        // ---------- 灵气循环参数（起调） ----------
        public const float Seep = 0.0005f, CrackBoost = 60f, Settle = 0.01f, AffHold = 4f, WindDrift = 0.03f;
        public const float UnderDiff = 0.1f;      // 地下灵气在岩土里慢慢渗流（四邻），把四周的地下灵气汇到裂隙口——灵脉才有源头、抽干后能回满
        public const float UnderPerCell = 50f;    // 开局每格地下灵气（五行合计，按岩层亲近分配）

        public readonly float[][] Field = new float[5][], Under = new float[5][], Aff = new float[5][];
        public readonly List<Vein> Veins = new List<Vein>();
        public readonly List<Town> Towns = new List<Town>();
        public Land Terrain;   // 类名 Land，避免和 UnityEngine.Terrain 重名
        public Climate Climate;
        public Water Water;
        public Matter Matter;
        public Xianxia.Life.Biota Biota;           // 1b-3 生物与养分（开天后为空，Populate 才铺物种）
        public Shape Shape;                        // 1b-2a 细格：开天之后的改动，不进开天存档
        public float[] Anomaly;                    // 今年的年际起伏（每年正月刷新）
        public Mulberry32 Rng;
        public long Tick;
        public float Hour = 12;                    // 2a：一天中的时刻（0–24）。月步进之下的时刻由调用方定（意志层接入前由测试设）
        public System.Func<int, (float x, float y)?> BodyAt;   // 身体 id → 位置（米）；由身体那一侧接上（BodyRules.Bind），东西在身上时据此推出位置
        public readonly Xianxia.Sense.Air Air = new Xianxia.Sense.Air();   // 2a：空气里飘着的气味（随风飘、散开、消退）
        public readonly Xianxia.Sense.Signals Signals = new Xianxia.Sense.Signals();   // 2a：物理变化发出的瞬时信号   // 1 tick = 1 个月（由 WorldSim 推进）
        public int Month => (int)(Tick % 12) + 1;
        public int Year => (int)(Tick / 12);

        public static int Idx(int x, int y) => y * GW + x;
        public static bool InMap(int x, int y) => x >= 0 && y >= 0 && x < GW && y < GH;

        // cachePath：开天结果存档（地形、气候、水、灵气空跑完的状态）；有且对得上就直接读，否则照常生成再存
        public bool LoadedFromCache { get; private set; }
        public void Init(string cachePath = null)
        {
            Rng = new Mulberry32(Seed); Tick = 0;
            int n = GW * GH;
            if (cachePath != null && FromSaved(() => WorldCache.TryLoad(this, cachePath))) return;
            Generate();
            if (cachePath != null) { try { WorldCache.Save(this, cachePath); } catch (Exception) { } }
            Finish();
        }

        // 先 new 好开天的几个对象，让 load 往里读；读成了就补完派生部分
        bool FromSaved(Func<bool> load)
        {
            int n = GW * GH;
            Terrain = new Land(Seed); Climate = new Climate(Seed, Terrain); Water = new Water(Terrain, Climate);
            for (int e = 0; e < 5; e++) { Field[e] = new float[n]; Under[e] = new float[n]; Aff[e] = new float[n]; }
            if (!load()) return false;
            Water.AnomalyField = Anomaly;
            InitActive(); SetAllActive(true);
            Finish();
            LoadedFromCache = true;
            return true;
        }
        void Finish() { BuildVeins(); PlaceTowns(); AttachShape(); }

        // 同进程内反复要同一种子的新世界（测试每例一份干净世界）：开天只跑一次，结果存在内存里，之后每次从内存读回一份全新的
        static readonly Dictionary<(int seed, int gw, int gh), byte[]> _mem = new Dictionary<(int, int, int), byte[]>();
        public static WorldField Fresh(int seed)
        {
            var w = new WorldField { Seed = seed };
            byte[] snap;
            lock (_mem) _mem.TryGetValue((seed, GW, GH), out snap);
            w.Rng = new Mulberry32(seed); w.Tick = 0;
            if (snap != null && w.FromSaved(() => WorldCache.TryLoad(w, new System.IO.MemoryStream(snap)))) return w;
            w.Generate();
            var ms = new System.IO.MemoryStream(); WorldCache.Save(w, ms);
            lock (_mem) _mem[(seed, GW, GH)] = ms.ToArray();
            return Fresh(seed);   // 头一份也从快照读：每份都一模一样
        }

        void Generate()
        {
            int n = GW * GH;
            LoadedFromCache = false;
            Terrain = new Land(Seed); Terrain.Build();
            Climate = new Climate(Seed, Terrain); Climate.Build();
            Water = new Water(Terrain, Climate); Water.Build();
            Anomaly = new float[n]; Water.AnomalyField = Anomaly;
            for (int e = 0; e < 5; e++) { Field[e] = new float[n]; Under[e] = new float[n]; Aff[e] = new float[n]; }
            for (int i = 0; i < n; i++)
            {
                var a = Land.RockAffinity(Terrain.Rock[i]); float s = 0;
                for (int e = 0; e < 5; e++) s += a[e] + 0.02f;
                for (int e = 0; e < 5; e++) Under[e][i] = UnderPerCell * (a[e] + 0.02f) / s;
            }
            InitActive();
            SpinUp();
        }

        // 往某大格的天地灵气里加（q 可为负）。动过的大格同时改细格：加的均摊，减的按量比例扣，保持「大格 = 细格之和」
        public void AddQi(int e, int i, float q)
        {
            if (q == 0) return;
            var p = Shape?.Get(i);
            if (p != null && p.Q != null)
            {
                var fq = p.Q[e];
                if (q > 0) { float d = q / Patch.NN; for (int k = 0; k < Patch.NN; k++) fq[k] += d; }
                else { float s = 0; foreach (var v in fq) s += v; float r = s > 0 ? Math.Min(1, -q / s) : 0; for (int k = 0; k < Patch.NN; k++) fq[k] -= fq[k] * r; }
            }
            Field[e][i] += q;
        }

        void AttachShape() { Shape = new Shape(Terrain, Climate, Water); Water.Fine = Shape; Matter = new Matter(this); Shape.QiField = Field; Shape.Matter = Matter; Shape.Signals = Signals; Biota = new Xianxia.Life.Biota(this); }

        static readonly float[][] RockAff = { Land.RockAffinity(RockKind.Stone), Land.RockAffinity(RockKind.Igneous), Land.RockAffinity(RockKind.Ore) };
        // 万物五行亲近：岩层 + 地表水 + 表土 + 热（1b-3 接上生物）
        void RefreshAffinity()
        {
            int n = GW * GH, m = Month;
            Par.For(0, n, i =>
            {
                var r = RockAff[(int)Terrain.Rock[i]];
                float wet = Math.Min(1, Water.Surf[i] / (0.5f * CellMeters * CellMeters));
                float cap = Water.GroundCap(i), aquifer = cap > 0 ? 0.5f * Math.Min(1, Water.Ground[i] / cap) : 0;   // 含水层：地下水越满越亲近水
                float soil = Terrain.Soil[i] / 3f;
                float heat = Math.Max(0, Climate.Temp(i, m, Anomaly[i]) - 15) / 20f;
                Aff[0][i] = r[0];
                Aff[1][i] = 0.02f;                       // 木：1b-3 由树木接上
                Aff[2][i] = Math.Max(Math.Max(r[2], wet), aquifer);
                Aff[3][i] = r[3] + heat;
                Aff[4][i] = Math.Max(r[4], 0.6f * soil);
            });
        }

        // 天道：地下灵气顺裂隙往上冒，地上灵气按亲近慢慢沉回地下；地上扩散、随风飘。五行各自守恒（地上 + 地下）
        public void Step()
        {
            int m = Month;
            Signals.Clear();                                   // 上个月的瞬时信号散尽
            Air.Clear();                                       // 一个月前的气味早已散尽（寿命以小时计）
            if (m == 1) { int yr = Year; Par.For(0, Anomaly.Length, i => Anomaly[i] = Climate.YearAnomaly(yr, i % GW, i / GW)); }
            if (Shape != null && Shape.RerouteDirty) { Water.Reroute(); Shape.RerouteDirty = false; }   // 有人改了地势：重算流向
            Water.Step(m, Year); Probe?.Invoke("水");
            Shape?.Step(m); Probe?.Invoke("形");
            Matter?.StepMonth(m); Probe?.Invoke("物");
            if (Shape != null) Xianxia.Sense.Traces.Month(this);   // 地面痕迹被雨、植被磨淡
            Biota?.StepMonth(m); Probe?.Invoke("生");
            RefreshAffinity();
            Shape?.EnsureQi();   // 并行前补齐细格灵气（先于 QiField 建的细格）
            Par.For(0, 5, StepElem); Probe?.Invoke("灵");
        }
        public System.Action<string> Probe;   // 测试：月步各段之间对账（同 World.Probe）

        readonly float[][] _vert5 = new float[5][], _horiz5 = new float[5][], _hb5 = new float[5][];   // 只在有细格时开
        readonly System.Collections.Generic.List<float[]> _scratch = new System.Collections.Generic.List<float[]>();
        // 公用草稿（每格一个 float）：内容不保留，用的一方先写后读。各步依次跑，互不重叠（灵气五行并行时各用第 e 张）
        public float[] Scratch(int k) { lock (_scratch) { while (_scratch.Count <= k) _scratch.Add(new float[GW * GH]); return _scratch[k]; } }
        // 四邻扩散（边界取自己；守恒）
        static void Diffuse(float[] a, float[] tmp, float k)
        {
            float k4 = k * 0.25f, k0 = 1 - k;
            Par.For(0, GH, y =>
            {
                int row = y * GW; bool top = y < GH - 1, bot = y > 0;
                for (int x = 0; x < GW; x += Math.Max(1, GW - 1))   // 左右两端：越界的邻居取自己
                {
                    int i = row + x; float c = a[i];
                    float l = x > 0 ? a[i - 1] : c, r = x < GW - 1 ? a[i + 1] : c, dn = bot ? a[i - GW] : c, up = top ? a[i + GW] : c;
                    tmp[i] = c * k0 + k4 * (l + r + dn + up);
                }
                if (top && bot)
                    for (int i = row + 1, end = row + GW - 1; i < end; i++) tmp[i] = a[i] * k0 + k4 * (a[i - 1] + a[i + 1] + a[i - GW] + a[i + GW]);
                else
                    for (int i = row + 1, end = row + GW - 1; i < end; i++)
                    {
                        float c = a[i];
                        tmp[i] = c * k0 + k4 * (a[i - 1] + a[i + 1] + (bot ? a[i - GW] : c) + (top ? a[i + GW] : c));
                    }
            });
            Array.Copy(tmp, a, a.Length);
        }
        float UpRate(int i) => Seep * (1 + CrackBoost * Terrain.Crack[i]);
        float DownRate(int e, int i) => Settle / (1 + AffHold * Aff[e][i]);

        void StepElem(int e)
        {
            var f = Field[e]; var u = Under[e];
            int n = GW * GH; var tmp = Scratch(e);
            bool fine = Shape != null && Shape.Patches.Count > 0;
            float[] vert = null, horiz = null, hb = null;
            if (fine) { vert = _vert5[e] ??= new float[n]; horiz = _horiz5[e] ??= new float[n]; hb = _hb5[e] ??= new float[n]; }
            // 0. 地下渗流：四周的地下灵气慢慢汇向裂隙口
            Diffuse(u, tmp, UnderDiff);
            // 1. 上下交换（区块不活跃时按粗算步长）
            for (int i = 0; i < n; i++)
            {
                int dt = StepsFor(i); if (dt == 0) continue;
                float up = Math.Min(u[i], u[i] * UpRate(i) * dt);
                float down = Math.Min(f[i], f[i] * DownRate(e, i) * dt);
                u[i] += down - up; f[i] += up - down;
                if (fine && Shape.Owned[i]) vert[i] += up - down;
            }
            if (fine) foreach (var b in Shape.Patches.Keys) hb[b] = f[b];
            // 2. 地上扩散
            Diffuse(f, tmp, Diffusion);
            // 3. 风把一小部分推到下风格（先按扩散后的值算好，再成对记账，守恒）
            var (wdx, wdy) = Climate.WindDir(Month);
            int sx = wdx > 0 ? 1 : -1, sy = wdy > 0 ? GW : -GW;
            var ws = (Month >= 4 && Month <= 9) ? Climate.WindSummer : Climate.WindWinter;
            for (int i = 0; i < n; i++) tmp[i] = f[i] * WindDrift * 0.5f * ws[i];   // 风大处飘得多，背风处几乎不飘
            for (int y = 1; y < GH - 1; y++)
                for (int x = 1; x < GW - 1; x++)
                {
                    int i = y * GW + x; float mv = tmp[i];
                    f[i] -= 2 * mv; f[i + sx] += mv; f[i + sy] += mv;
                }
            // 4. 动过的大格：这个月的增减分摊到细格，再在细格上松弛
            if (fine)
            {
                foreach (var b in Shape.Patches.Keys) horiz[b] = f[b] - hb[b];
                Shape.QiAfterCoarse(e, vert, horiz);
                Shape.QiRelaxElem(e);
            }
        }

        // 开天空跑的一大步（dt 个月）：上下交换用精确解（两池互换趋向平衡），扩散按 dt 折成多次
        void SpinElem(int e, int dt)
        {
            var f = Field[e]; var u = Under[e];
            int n = GW * GH; var tmp = Scratch(e);
            for (int k = 0, m = (int)Math.Ceiling(UnderDiff * dt / 0.8f); k < m; k++) Diffuse(u, tmp, UnderDiff * dt / m);
            for (int i = 0; i < n; i++)
            {
                float a = UpRate(i), b = DownRate(e, i), tot = u[i] + f[i];
                float eq = tot * a / (a + b);
                float fi = eq + (f[i] - eq) * MathF.Exp(-(a + b) * dt);
                f[i] = fi; u[i] = tot - fi;
            }
            for (int k = 0, m = (int)Math.Ceiling(Diffusion * dt / 0.8f); k < m; k++) Diffuse(f, tmp, Diffusion * dt / m);
        }

        void SpinUp()
        {
            SetAllActive(true);
            // 水先空跑 30 年
            for (int k = 0; k < 30 * 12; k++) Water.Step((k % 12) + 1, k / 12);
            // 灵气的上下循环（地下池子）要上千个月才平衡：大步长空跑约 300 年，再按月细跑 2 年
            for (int k = 0; k < SpinBigSteps; k++)
            {
                Tick = (k * 5) % 12; RefreshAffinity();
                Par.For(0, 5, e => SpinElem(e, SpinBigDt));
            }
            for (Tick = 0; Tick < 24; Tick++) Step();
            Tick = 0;
            // 结束时仍全活跃：没有 WorldSim 标记活跃度时（裸 WorldField）按全细算；WorldSim 每月自己清掉重标
        }
        const int SpinBigSteps = 60, SpinBigDt = 60;

        // ---------- 远处粗算（区块活跃度） ----------
        public const int CoarseEvery = 3;
        bool[] _active;
        void InitActive() { _active = new bool[CW * CH]; }
        public void SetAllActive(bool on) { for (int k = 0; k < _active.Length; k++) _active[k] = on; }
        public void MarkActive(int x, int y) { if (x >= 0 && y >= 0 && x < GW && y < GH) _active[ChunkOf(x, y)] = true; }
        public void ClearActive() => SetAllActive(false);
        // 这一格这个月算几步：活跃 1；不活跃的每 CoarseEvery 个月算一次、步长 CoarseEvery；其余 0
        //   各区块错开补算的月份（按区块号分相位），免得所有远处区块挤在同一个月补算
        public int ChunkSteps(int chunk) => _active[chunk] ? 1 : ((Tick + chunk) % CoarseEvery) == CoarseEvery - 1 ? CoarseEvery : 0;
        int StepsFor(int i) => ChunkSteps(ChunkOf(i % GW, i / GW));

        // 灵脉：派生出来的——裂隙最大的局部极大格，属性取该格地下灵气最多的一种
        void BuildVeins()
        {
            Veins.Clear();
            var cand = new List<int>();
            for (int y = 2; y < GH - 2; y++)
                for (int x = 2; x < GW - 2; x++)
                {
                    int i = y * GW + x; float c = Terrain.Crack[i];
                    if (c < 0.8f || Terrain.Height[i] <= 0) continue;
                    bool max = true;
                    for (int dy = -2; dy <= 2 && max; dy++) for (int dx = -2; dx <= 2; dx++) if (Terrain.Crack[i + dy * GW + dx] > c) { max = false; break; }
                    if (max) cand.Add(i);
                }
            cand.Sort((a, b) => Terrain.Crack[b].CompareTo(Terrain.Crack[a]));
            foreach (int i in cand)
            {
                if (Veins.Exists(v => Math.Abs(v.X - i % GW) + Math.Abs(v.Y - i / GW) < 20)) continue;
                int be = 0; for (int e = 1; e < 5; e++) if (Under[e][i] > Under[be][i]) be = e;
                Veins.Add(new Vein { X = i % GW, Y = i / GW, E = (Element)be, Seep = Under[be][i] * Seep * (1 + CrackBoost * Terrain.Crack[i]) });
                if (Veins.Count >= Math.Max(5, GW * GH / 20000)) break;
            }
        }

        void PlaceTowns()
        {
            string[] names = { "青石镇", "柳河村", "落霞集", "北山堡", "南溪寨", "云水渡", "松风岭", "白石口" };
            Towns.Clear();
            int want = Math.Clamp(GW * GH / 40000, 4, names.Length);
            int rim = Math.Min((int)Land.EdgeBand, Math.Min(GW, GH) / 4);   // 外圈是海，不必去那里找
            for (int k = 0; k < 4000 && Towns.Count < want; k++)
            {
                int x = Rng.RangeInt(rim, GW - 1 - rim), y = Rng.RangeInt(rim, GH - 1 - rim);
                int i = y * GW + x;
                if (Terrain.Height[i] <= 2 || Terrain.Slope[i] > 0.15f || Water.Surf[i] > 5) continue;   // 陆地、平、不在水里
                if (Towns.Exists(t => Math.Abs(t.X - x) + Math.Abs(t.Y - y) < GW / 6)) continue;
                Towns.Add(new Town { X = x, Y = y, Name = names[Towns.Count] });
            }
        }

        public float At(int x, int y, Element e) => InMap(x, y) ? Field[(int)e][Idx(x, y)] : 0;
        public float Total(int x, int y) { float s = 0; for (int e = 0; e < 5; e++) s += At(x, y, (Element)e); return s; }
        public float Absorb(int x, int y, Element e, float want)
        {
            if (!InMap(x, y) || want <= 0) return 0;
            var f = Field[(int)e]; int i = Idx(x, y);
            float got = Math.Min(f[i], want); f[i] -= got; return got;
        }
        public void Deposit(int x, int y, Element e, float amount) { if (InMap(x, y) && amount > 0) Field[(int)e][Idx(x, y)] += amount; }

        // 世界坐标（米，地图中心为原点）↔ 格子
        public static (float x, float z) CellToWorld(float cx, float cy) => (cx * CellMeters - GW * CellMeters / 2, cy * CellMeters - GH * CellMeters / 2);
        public static (float cx, float cy) WorldToCell(float x, float z) => ((x + GW * CellMeters / 2) / CellMeters, (z + GH * CellMeters / 2) / CellMeters);
    }
}
