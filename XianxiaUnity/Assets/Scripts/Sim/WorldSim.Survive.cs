// 临时求生剧本（过渡）：阶段 3 由决策层取代，整文件删除
//
// 世界只有物理；这里替还没有决策层的 NPC 做「吃什么、去哪儿采、种不种、喂不喂孩子、同不同房」的决定，免得人口饿光。
// 只调用物理函数（Gather / Eat / Feed / Give / Sow / Tend / Reap / Lie / Carry，移动只设 Tx/Ty 交给 Move），不造食物、不改物理字段。
// 人人同一套规矩，不看性格。WorldSim.cs 里的挂钩：StepAgents 移动前 SurvivePlan、代谢前 SurviveMonth。
// 不设任何人口管控：要不要孩子只看自家的粮（存粮、去年收成）；地多人少处去安家、地薄了搬家都是趋利避害。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        // ---------- 剧本参数 ----------
        const int SvSearchR = 30;            // 安家、觅食时在这么远内挑地方（凡人一月走得遍全图，这只是图省算力）
        const float SvSowMargin = 2.0f;      // 撒种按一年口粮的这么多倍算（防坏年景、攒粮养孩子）；地不够就有多少种多少
        const float SvExpect = 0.85f;        // 估收成时打的折扣（年景、照料不到）
        const float SvMinFert = 0.2f;        // 地力太低的格不种（收成不到种子的 2.5 倍）
        const float SvStoreMonths = 13;      // 秋收时囤够这么多个月的口粮
        const int SvPairR = 60;              // 找伴的范围（一月走得遍全图，方圆六百米的人都认得）
        const float SvDowryYears = 4;        // 成年后几年内还能从爹娘那儿领粮
        const float SvFreeMonths = 8;        // 有灵根的人存粮够回家路上吃、再余这么多个月，就照旧剧本去打坐
        const float SvPairAge = 12;          // 找伴的年纪差上限
        const float SvLieStoreMonths = 12;    // 家里存粮够全家这么多个月才要孩子（只看自家粮够不够）
        const float SvLieHarvest = 1.1f;      // 且去年收进手里的粮 ≥ 添一口后全家一年口粮的这么多倍
        // 一个成人一年要种多少「地力·格」：12 × 30 × 2 /(25 × 0.85) ≈ 34
        static float SvFertPerAdult => 12 * 30 * SvSowMargin / (CropYield * SvExpect);

        readonly Dictionary<int, int> _svHome = new Dictionary<int, int>();          // 人 → 家（格子下标）
        readonly Dictionary<int, int> _svPartner = new Dictionary<int, int>();       // 人 → 伴
        readonly Dictionary<int, List<Crop>> _svCrops = new Dictionary<int, List<Crop>>();   // 人 → 自己种下的庄稼
        readonly Dictionary<int, List<Agent>> _svKids = new Dictionary<int, List<Agent>>();  // 父/母 → 孩子
        readonly HashSet<int> _svKnown = new HashSet<int>();
        readonly Dictionary<int, float> _svGot = new Dictionary<int, float>(), _svLast = new Dictionary<int, float>();   // 今年 / 去年收采进手里的粮
        long _svYearTick = -1;
        float SvLastYear(Agent a)
        {
            if (Month == 1 && _svYearTick != Field.Tick) { _svYearTick = Field.Tick; _svLast.Clear(); foreach (var kv in _svGot) _svLast[kv.Key] = kv.Value; _svGot.Clear(); }
            return _svLast.TryGetValue(a.Id, out var v) ? v : 12 * Need(a) * SvSowMargin;   // 开天头一年没有去年：当作够
        }
        float SvHouseNeed(Agent a) { var p = SvPartnerOf(a); return Need(a) + SvDepNeed(a) + (p != null ? Need(p) + SvDepNeed(p) : 0); }
        float[] _svHomeEq; long _svCountTick = -1;
        // 前缀和（盒子求和 O(1)）：地力、在此安家的口数（按成人折算）、成熟野谷、成熟野果
        double[] _satFert, _satHome, _satGrain, _satFruit, _satRoot, _satPeople; long _satRipeTick = -1;

        static float SvStore(Agent a) { float s = 0; foreach (var f in a.Foods) s += f.Jin; return s; }
        static float SvOf(Agent a, FoodKind k) { float s = 0; foreach (var f in a.Foods) if (f.Kind == k) s += f.Jin; return s; }
        static (float x, float y) SvCenter(int cell) => (cell % WorldField.GW + 0.5f, cell / WorldField.GW + 0.5f);
        static int SvCell(Agent a) => WorldField.Idx(Math.Min(WorldField.GW - 1, (int)a.X), Math.Min(WorldField.GH - 1, (int)a.Y));

        bool SvActive(Agent a) => !a.IsPlayer && a.Alive && Need(a) > 0;
        Agent SvGet(int id) => id != 0 && ById.TryGetValue(id, out var b) && b.Alive ? b : null;
        Agent SvPartnerOf(Agent a) => _svPartner.TryGetValue(a.Id, out var p) ? SvGet(p) : null;

        static double[] Sat(Func<int, float> v, double[] o)
        {
            int W = WorldField.GW + 1, H = WorldField.GH + 1;
            if (o == null) o = new double[W * H];
            // 两遍并行：先各行求前缀和，再按列分块往下累加（结果与逐格串行相同）
            Par.For(1, H, y =>
            {
                double row = 0;
                for (int x = 1; x < W; x++) { row += v(WorldField.Idx(x - 1, y - 1)); o[y * W + x] = row; }
            });
            const int CB = 256;
            Par.For(0, (W + CB - 1) / CB, b =>
            {
                int x0 = Math.Max(1, b * CB), x1 = Math.Min(W, (b + 1) * CB);
                for (int y = 2; y < H; y++)
                    for (int x = x0; x < x1; x++) o[y * W + x] += o[(y - 1) * W + x];
            });
            return o;
        }
        static double Box(double[] s, int cx, int cy, int r)
        {
            int W = WorldField.GW + 1;
            int x0 = Math.Max(0, cx - r), y0 = Math.Max(0, cy - r), x1 = Math.Min(WorldField.GW, cx + r + 1), y1 = Math.Min(WorldField.GH, cy + r + 1);
            return s[y1 * W + x1] - s[y0 * W + x1] - s[y1 * W + x0] + s[y0 * W + x0];
        }
        void SvRipeSat()
        {
            if (_satRipeTick == Field.Tick) return;
            _satRipeTick = Field.Tick;
            _satGrain = Sat(i => WildRipe[0][i], _satGrain); _satFruit = Sat(i => WildRipe[1][i], _satFruit); _satRoot = Sat(i => WildRipe[2][i], _satRoot);
            var ppl = new float[WorldField.GW * WorldField.GH];   // 眼下各处有多少能采的人（看得见的）
            foreach (var b in Agents) if (b.Alive && b.Age >= 2) ppl[SvCell(b)] += GatherCap(b) / GatherAdult;
            _satPeople = Sat(i => ppl[i], _satPeople);
        }

        // 新生儿登记到父母名下
        void SvRegister(Agent a)
        {
            if (!_svKnown.Add(a.Id)) return;
            foreach (var pid in new[] { a.MotherId, a.FatherId })
            {
                if (pid == 0) continue;
                if (!_svKids.TryGetValue(pid, out var l)) _svKids[pid] = l = new List<Agent>();
                l.Add(a);
            }
        }
        List<Agent> SvKidsOf(Agent a)
        {
            if (!_svKids.TryGetValue(a.Id, out var l)) return null;
            l.RemoveAll(k => !k.Alive || k.Age >= 16);
            return l;
        }
        Agent SvInfant(Agent a)
        {
            var l = SvKidsOf(a); if (l == null) return null;
            Agent y = null;
            foreach (var k in l) if (k.Age < 2 && (y == null || k.Age < y.Age)) y = k;
            return y;
        }
        // 本人每月要替孩子们担的口粮（父母俩分担）
        float SvDepNeed(Agent a)
        {
            var l = SvKidsOf(a); if (l == null) return 0;
            float s = 0;
            foreach (var k in l)
            {
                int parents = (SvGet(k.MotherId) != null ? 1 : 0) + (SvGet(k.FatherId) != null ? 1 : 0);
                s += Need(k) / Math.Max(1, parents);
            }
            return s;
        }
        // 本人一年要备的种子：按家附近一般地力估要种几格
        float SvSeedNeed(Agent a) => a.Age < 16 ? 0 : SeedSat * 12 * (Need(a) + SvDepNeed(a)) * SvSowMargin / (CropYield * SvExpect * 0.6f);
        float SvTarget(Agent a) => SvStoreMonths * (Need(a) + SvDepNeed(a)) * 1.08f + SvSeedNeed(a);

        void SvCountHomes(bool force = false)
        {
            if (_svCountTick == Field.Tick && !force) return;
            _svCountTick = Field.Tick;
            if (_svHomeEq == null) _svHomeEq = new float[WorldField.GW * WorldField.GH];
            Array.Clear(_svHomeEq, 0, _svHomeEq.Length);
            var dead = new List<int>();
            foreach (var kv in _svHome) { var b = SvGet(kv.Key); if (b == null) dead.Add(kv.Key); else _svHomeEq[kv.Value] += Need(b) / 30f; }
            foreach (var id in dead) { _svHome.Remove(id); _svPartner.Remove(id); _svCrops.Remove(id); _svKids.Remove(id); _svKnown.Remove(id); _svGot.Remove(id); }
            _satHome = Sat(i => _svHomeEq[i], _satHome);
            _satFert = Sat(i => Fertility[i] >= SvMinFert ? Fertility[i] : 0, _satFert);
        }

        // 安家：方圆 SvSearchR 内，挑「身边能种的地力 − 已在此安家的人要吃掉的地力」最多的地方（趋利避害：去地多人少处）
        int SvChooseHome(Agent a)
        {
            SvCountHomes();
            int cx = (int)a.X, cy = (int)a.Y, best = SvCell(a), r = (int)WorkR;
            // 身边有自己的吃奶孩子（挪不动）：就在孩子这儿安家
            Agent baby = null;
            ForNear(a.X, a.Y, 2 * Reach, b => { if (b.Age < 2 && (b.MotherId == a.Id || b.FatherId == a.Id)) baby = b; });
            int sr = baby != null ? 0 : SvSearchR;
            if (baby != null) { cx = (int)baby.X; cy = (int)baby.Y; best = SvCell(baby); }
            double bestV = double.MinValue;
            for (int dy = -sr; dy <= sr; dy += 2)
                for (int dx = -sr; dx <= sr; dx += 2)
                {
                    int x = cx + dx, y = cy + dy;
                    if (!WorldField.InMap(x, y) || dx * dx + dy * dy > sr * sr) continue;
                    double v = Box(_satFert, x, y, r) - SvFertPerAdult * Box(_satHome, x, y, r) - 0.05 * Hypot(dx, dy);
                    if (v > bestV) { bestV = v; best = WorldField.Idx(x, y); }
                }
            _svHomeEq[best] += Need(a) / 30f;
            var mate = SvPartnerOf(a); if (mate != null) _svHomeEq[best] += Need(mate) / 30f;   // 伴随行
            _satHome = Sat(i => _svHomeEq[i], _satHome);
            return best;
        }
        int SvHomeOf(Agent a)
        {
            if (a.Age < 16) { var m = SvGet(a.MotherId) ?? SvGet(a.FatherId); if (m != null && _svHome.TryGetValue(m.Id, out var mh)) return _svHome[a.Id] = mh; }   // 孩子跟着爹娘
            if (_svHome.TryGetValue(a.Id, out var h)) return h;
            return _svHome[a.Id] = SvChooseHome(a);
        }

        bool SvRelated(Agent a, Agent b) =>
            a.MotherId == b.Id || a.FatherId == b.Id || b.MotherId == a.Id || b.FatherId == a.Id
            || (a.MotherId != 0 && a.MotherId == b.MotherId) || (a.FatherId != 0 && a.FatherId == b.FatherId);

        // 找伴：附近最近的、没伴的、年纪相仿的异性成人；成了家女方搬去男方家
        void SvPair(Agent a)
        {
            if (a.Age < 16 || SvPartnerOf(a) != null) return;
            Agent best = null; float bd = float.MaxValue;
            ForNear(a.X, a.Y, SvPairR, b =>
            {
                if (b == a || b.Female == a.Female || b.Age < 16 || Math.Abs(b.Age - a.Age) > SvPairAge || !SvActive(b) || SvPartnerOf(b) != null || SvRelated(a, b)) return;
                float d = Hypot(a.X - b.X, a.Y - b.Y);
                if (d < bd) { bd = d; best = b; }
            });
            if (best == null) return;
            _svPartner[a.Id] = best.Id; _svPartner[best.Id] = a.Id;
            var man = a.Female ? best : a; var wife = a.Female ? a : best;
            _svHome[wife.Id] = SvHomeOf(man);
        }

        static bool SvCropAlive(Crop c) => !c.Gone;
        List<Crop> SvCropsOf(Agent a) => a != null && _svCrops.TryGetValue(a.Id, out var l) ? l : null;
        bool SvHasLiveCrops(Agent a)
        {
            var l = SvCropsOf(a); if (l == null) return false;
            l.RemoveAll(c => c.Gone);
            return l.Count > 0;
        }

        // ---------- 移动前：去哪儿（返回 true 表示求生压过旧剧本的去向） ----------
        bool SurvivePlan(Agent a)
        {
            if (!SvActive(a) || a.Age < 2) return false;
            SvRegister(a);
            if (a.Age >= 16 && _svHome.TryGetValue(a.Id, out var hh) && SvPartnerOf(a) == null)
            {   // 长大成人还住在爹娘家：自立门户
                var mo = SvGet(a.MotherId);
                if (mo != null && _svHome.TryGetValue(mo.Id, out var mh) && mh == hh) { SvDowry(a); _svHome.Remove(a.Id); }   // 走之前领一份口粮兼种子
            }
            SvPair(a);
            if (a.Age >= 16 && Month == 1 && _svHome.ContainsKey(a.Id) && !(a.Female && SvPartnerOf(a) != null)
                && SvLastYear(a) + (SvPartnerOf(a) is Agent w0 ? SvLastYear(w0) : 0) < 0.8f * 12 * SvHouseNeed(a)
                && SvStore(a) + (SvPartnerOf(a) is Agent w2 ? SvStore(w2) : 0) < 12 * SvHouseNeed(a))
            {   // 去年收成不够一家吃、存粮也撑不过一年（地被占了、地力薄了）：开春前另找地多人少处安家，伴随行
                _svHome.Remove(a.Id);
                var pw = SvPartnerOf(a); if (pw != null) _svHome.Remove(pw.Id);
                SvCountHomes(true);
                int nh = SvHomeOf(a);
                if (pw != null) _svHome[pw.Id] = nh;
            }
            int home = SvHomeOf(a);
            var (ax, ay) = SvCenter(home);
            var inf = SvInfant(a);
            // 婴孩自己挪不动：娘抱着走（娘不在了爹抱）；离得远就先过去
            if (inf != null && (a.Female || SvGet(inf.MotherId) == null) && !Carry(a, inf)) { ax = inf.X; ay = inf.Y; }
            else if (a.Age < 16 && (SvGet(a.MotherId) ?? SvGet(a.FatherId)) is Agent par) { ax = par.Tx; ay = par.Ty; }   // 孩子跟着爹娘（爹娘先定了去向就跟去）
            int m = Month;
            bool pregnant = a.PregnantAt >= 0;
            var pa = SvPartnerOf(a);
            bool crops = SvHasLiveCrops(a) || (pa != null && SvHasLiveCrops(pa));   // 地里有庄稼（要照料、要收）就守着家
            float store = SvStore(a), target = SvTarget(a);
            // 一家人的粮一起算（夫妻同吃）；孩子跟着爹娘，不自己跑远
            bool hungry = store + (pa != null ? SvStore(pa) : 0) < target + (pa != null ? SvTarget(pa) : 0);
            bool child = a.Age < 16 && (SvGet(a.MotherId) ?? SvGet(a.FatherId)) != null;
            // 有灵根的人粮够走个来回时，照旧剧本去找灵气（凡人感应不到灵气，没有理由乱走）
            var (hx0, hy0) = SvCenter(home);
            float back = Hypot(a.X - hx0, a.Y - hy0) / (RealmSpeed[a.Realm] * 0.5f);   // 回家要几个月（按衰弱时的脚程）
            bool free = !a.Mortal && a.Age >= 16 && inf == null && !pregnant && store >= (SvFreeMonths + back) * (Need(a) + SvDepNeed(a));
            if (free) return false;

            float tx = ax, ty = ay;
            if (hungry && m >= 7 && !crops && !child && (inf == null || a.Carrying == inf))   // 春夏要种地守家（块根就在家边挖）；吃奶的孩子没抱在手上不走远
            {   // 缺粮、地里没活：去方圆 SvSearchR 内能采能挖最多、去采的人少的一片（一个月来回都走得到）
                SvRipeSat();
                bool fruit = m <= 9;
                int R = (int)ForageR, cx = (int)ax, cy = (int)ay;
                double Val(int x, int y) => Box(_satGrain, x, y, R) + (fruit ? Box(_satFruit, x, y, R) : 0) + Box(_satRoot, x, y, R) - GatherAdult * Box(_satPeople, x, y, R);
                double bestV = Val(cx, cy) * 1.2 + 1; int bx = -1, by = -1;
                for (int dy = -SvSearchR; dy <= SvSearchR; dy += 3)
                    for (int dx = -SvSearchR; dx <= SvSearchR; dx += 3)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (!OnLand(x, y) || dx * dx + dy * dy > SvSearchR * SvSearchR) continue;
                        double v = Val(x, y);
                        if (v > bestV) { bestV = v; bx = x; by = y; }
                    }
                if (bx >= 0) { tx = bx + 0.5f; ty = by + 0.5f; }
            }
            a.Tx = tx; a.Ty = ty;
            return true;
        }

        // ---------- 代谢前：采、收、吃、喂、种、照料、同房 ----------
        void SurviveMonth(Agent a)
        {
            if (!SvActive(a)) return;
            SvRegister(a);
            if (a.Age < 2) { SvFeedFromParents(a); return; }
            if (!CanAct(a)) { SvFeedFromParents(a); return; }
            int m = Month;
            float need = Need(a), dep = SvDepNeed(a);

            // 收割：自己种的；伴种的只在入冬前最后一个月、伴顾不上时帮着收
            var mate = SvPartnerOf(a);
            foreach (var owner in new[] { a, mate })
            {
                var l = owner == null ? null : SvCropsOf(owner);
                if (l == null || (owner != a && m != 12 && CanAct(owner))) continue;
                foreach (var c in l.ToArray()) if (c.Ripe && SvCropAlive(c)) Reap(a, c);
            }

            // 采：果子当月吃（烂得快），谷囤到来年
            float target = SvTarget(a);
            float fruitWant = Math.Max(0, 2 * (need + dep) - SvOf(a, FoodKind.Fruit));
            float grainWant = Math.Max(0, target - SvStore(a));
            if (m >= 10) { if (grainWant > 0) Gather(a, FoodKind.Grain, grainWant); if (fruitWant > 0) Gather(a, FoodKind.Fruit, fruitWant); }
            else { if (fruitWant > 0) Gather(a, FoodKind.Fruit, fruitWant); if (grainWant > 0) Gather(a, FoodKind.Grain, grainWant); }
            // 块根四季能挖但放不久：存粮还不够时，挖够两个月吃的
            float rootWant = Math.Min(target - SvStore(a), 2 * (need + dep) - SvOf(a, FoodKind.Root));
            if (rootWant > 0) Gather(a, FoodKind.Root, rootWant);

            // 吃：先果后谷；果子多余的、或粮够时，顺便补体内储备和亏空
            float gap = Math.Max(0, need - a.Eaten), extra = a.Deficit + Math.Max(0, ReserveMonths * need - a.Reserve);
            bool plenty = SvStore(a) > target;
            foreach (var kind in new[] { FoodKind.Fruit, FoodKind.Root, FoodKind.Grain })
                foreach (var f in a.Foods.ToArray())
                {
                    if (f.Kind != kind) continue;
                    float want = gap + ((kind != FoodKind.Grain || plenty) ? extra : a.Deficit);
                    if (want <= 0) break;
                    float got = Eat(a, f, want);
                    float g1 = Math.Min(gap, got); gap -= g1; got -= g1;
                    extra = Math.Max(0, extra - got);
                }

            // 种：春天（2–5 月，再晚长不够四个月）在家身边 WorkR 内挑空着的、地力最高的格子，一格撒满饱和量；
            //     撒够一年口粮 × SvSowMargin 的地（地力低就多种几格），留够到秋收的口粮，照料不过来的不种
            int home = SvHomeOf(a);
            var (hx, hy) = SvCenter(home);
            if (a.Age >= 16 && m >= 2 && m <= 5 && Hypot(a.X - hx, a.Y - hy) <= WorkR)
            {
                var mine = SvCropsOf(a);
                bool sown = mine != null && mine.Exists(c => !c.Gone && !c.Ripe);
                // 到收割（九月熟、十月收）一家要吃的口粮，夫妻按各自手里的粮分摊着留
                var pm = SvPartnerOf(a);
                float grain = SvOf(a, FoodKind.Grain), grainH = grain + (pm != null ? SvOf(pm, FoodKind.Grain) : 0);
                float keepH = (10 - m) * (need + dep + (pm != null ? Need(pm) + SvDepNeed(pm) : 0)) * 1.1f;
                float keep = grainH > 0 ? keepH * grain / grainH : 0;
                float seedHave = Math.Max(grain - keep, 0.2f * grain);   // 粮不够也撒一点：一格 2 斤种能收二十来斤
                if (!sown && seedHave >= SeedSat)
                {
                    var cand = new List<(float f, int i)>();
                    int r = (int)WorkR;
                    for (int y = (int)hy - r; y <= (int)hy + r; y++)
                        for (int x = (int)hx - r; x <= (int)hx + r; x++)
                        {
                            if (!WorldField.InMap(x, y) || Hypot(x + 0.5f - a.X, y + 0.5f - a.Y) > WorkR) continue;
                            int i = WorldField.Idx(x, y);
                            if (Fertility[i] >= SvMinFert && CellSeed[i] <= 1e-3f) cand.Add((Fertility[i], i));
                        }
                    cand.Sort((p, q) => q.f.CompareTo(p.f));
                    // 要种出的量 = 一年口粮 × SvSowMargin（存粮再多也照种：地今年不种，就被别人种了）
                    float want = 12 * (need + dep) * SvSowMargin, exp = 0;
                    int cells = 0;
                    foreach (var (fv, i) in cand)
                    {
                        if (exp >= want || seedHave < SeedSat || cells >= TendCap(a)) break;
                        float left = SeedSat;
                        foreach (var f in a.Foods.ToArray())
                        {
                            if (f.Kind != FoodKind.Grain || left <= 1e-4f) continue;
                            float put = Math.Min(left, f.Jin);
                            var c = Sow(a, f, put, i % WorldField.GW, i / WorldField.GW);
                            if (c != null) { if (mine == null) _svCrops[a.Id] = mine = new List<Crop>(); mine.Add(c); }
                            left -= put;
                        }
                        seedHave -= SeedSat; cells++;
                        exp += CropYield * SvExpect * fv;
                    }
                }
            }
            // 照料：自家的庄稼
            foreach (var owner in new[] { a, SvPartnerOf(a) })
            {
                var l = owner == null ? null : SvCropsOf(owner);
                if (l == null) continue;
                foreach (var c in l) if (!c.Ripe) Tend(a, c);
            }

            _svGot[a.Id] = _svGot.GetValueOrDefault(a.Id) + a.Gathered;   // 记下本月收、采进手里的（只看自家）
            if (a.Age < 16) SvFeedFromParents(a);
            else
            {
                if (mate != null) SvFeedFrom(a, mate);   // 自己的吃完了：伴分一口
                SvDowry(a);
                if (a.Female) SvTryLie(a);
            }
        }

        // 孩子没吃够：身边的爹娘从自己带的食物里喂
        void SvFeedFromParents(Agent kid) => SvFeedFrom(kid, SvGet(kid.MotherId), SvGet(kid.FatherId));
        void SvFeedFrom(Agent kid, params Agent[] givers)
        {
            float gap = Need(kid) - kid.Eaten + (kid.Deficit > 0 ? kid.Deficit : 0);
            if (gap <= 0) return;
            if (kid.Age < 2) foreach (var p in givers) if (p != null && !p.IsPlayer && CanAct(p)) gap -= Nurse(p, kid, gap);   // 吃奶的孩子：娘先喂奶
            if (gap <= 0) return;
            foreach (var p in givers)
            {
                if (p == null || p.IsPlayer || !CanAct(p)) continue;
                foreach (var kind in new[] { FoodKind.Fruit, FoodKind.Root, FoodKind.Grain })
                    foreach (var f in p.Foods.ToArray())
                    {
                        if (gap <= 0) return;
                        if (f.Kind == kind) gap -= Feed(p, kid, f, gap);
                    }
            }
        }

        // 刚成年、手里没粮：身边的爹娘有余粮就整袋给一袋（成年时孩子手里通常是空的，要靠这一袋撒种过第一年）
        void SvDowry(Agent a)
        {
            if (a.Age >= 16 + SvDowryYears || SvStore(a) >= 6 * Need(a)) return;
            float want = SvTarget(a) - SvStore(a);
            foreach (var p in new[] { SvGet(a.MotherId), SvGet(a.FatherId) })
            {
                if (p == null || p.IsPlayer || !CanAct(p) || Hypot(a.X - p.X, a.Y - p.Y) > Reach) continue;
                float spare = SvStore(p) - SvTarget(p) * 0.6f;
                foreach (var f in p.Foods.ToArray())   // 一袋一袋地给（收割时一块地一袋），给到够一年口粮兼种子或爹娘没余粮为止
                {
                    if (want <= 0 || spare <= 0) return;
                    if (f.Kind != FoodKind.Grain || f.Jin > spare) continue;
                    float j = f.Jin;
                    if (Give(p, a, f)) { want -= j; spare -= j; }
                }
            }
        }

        // 同房：伴在身边、能生育（哺乳期不能）、自家存粮够全家吃 SvLieStoreMonths 个月（只看自家粮，不看外人多少）
        void SvTryLie(Agent w)
        {
            var man = SvPartnerOf(w);
            if (man == null || !CanAct(man) || !Fertile(w) || man.Age < FertileFrom) return;
            if (Hypot(w.X - man.X, w.Y - man.Y) > Reach) return;
            float house = Need(w) + Need(man) + SvDepNeed(w) + SvDepNeed(man);
            if (SvStore(w) + SvStore(man) < SvLieStoreMonths * house) return;
            if (SvLastYear(w) + SvLastYear(man) < SvLieHarvest * 12 * (house + 15)) return;   // 去年的收成养得起再添一口
            Lie(w, man);
        }
    }
}
