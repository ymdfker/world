// 世界模拟 · 灵药与矿材（与网页原型 w-herb.js / w-ore.js 同一套规则）
// 灵药：
//   灵脉周围灵气足够处会长出该属性灵药；生长时从所在格吸收灵气（与修士争资源），年份越久药力越强
//   谁走到跟前谁能采：贪心者见了就采；不贪心者愿意等它长成——但附近有外人时怕被抢先，会提前采
//   服用：只有与自己灵根同属性的部分能吸收，其余散回天地 → 同一株灵药对不同灵根的人价值不同
//   耐药：短时间内连服，药效递减；耐药随时间消退 → 灵药不宜连吃，于是会攒着
// 矿材：灵脉附近凝出与灵脉属性相合的矿材（炼器台的 10 种材料），越珍贵越少见；随身最多 8 份
// 被杀时随身之物归凶手，坐化时掉在原地
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        const float HerbSpawnK = 0.003f, HerbLife = 60;   // 空格每个生长月长出一株的概率 = 地力 × 0.003；草木寿限 60 年
        const float TolDecay = 0.6f;
        const int OreCap = 70;
        const float OreSpawn = 0.06f;

        public readonly List<HerbItem> Herbs = new List<HerbItem>();
        public readonly List<OreSpot> Ores = new List<OreSpot>();
        int _herbNextId = 1, _oreNextId = 1;
        public int HerbsHarvested, HerbsConsumed, OresMined;

        // 野生草木的格子索引（一格最多一株 → 按格直接查）。只为加速，不改结果：
        //   Herbs 只在末尾追加、Id 递增，所以「列表顺序」= Id 升序；按格查出的几株再按 Id 排回列表顺序
        //   有人绕过这里改了 Herbs（数目对不上）就重建；万一一格出现两株，退回逐株扫描
        HerbItem[] _herbAt; int _herbAtCount = -1; bool _herbGridOk;
        bool HerbGrid()
        {
            if (_herbAt != null && _herbAtCount == Herbs.Count) return _herbGridOk;
            _herbAt ??= new HerbItem[WorldField.GW * WorldField.GH];
            Array.Clear(_herbAt, 0, _herbAt.Length);
            _herbGridOk = true; int lastId = int.MinValue;
            foreach (var h in Herbs)
            {
                if (!WorldField.InMap(h.X, h.Y) || h.Id <= lastId) { _herbGridOk = false; break; }
                ref var c = ref _herbAt[WorldField.Idx(h.X, h.Y)];
                if (c != null) { _herbGridOk = false; break; }
                c = h; lastId = h.Id;
            }
            _herbAtCount = Herbs.Count;
            return _herbGridOk;
        }
        void HerbGridRemoved(HerbItem h)
        {
            if (_herbAt != null && _herbGridOk && _herbAtCount == Herbs.Count + 1 && WorldField.InMap(h.X, h.Y) && _herbAt[WorldField.Idx(h.X, h.Y)] == h)
            { _herbAt[WorldField.Idx(h.X, h.Y)] = null; _herbAtCount = Herbs.Count; }
        }
        // 格子 [x0,x1]×[y0,y1] 里的草木，按列表顺序（Id 升序）放进 buf，返回株数
        int HerbsIn(int x0, int x1, int y0, int y1, HerbItem[] buf)
        {
            int n = 0;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(WorldField.GW - 1, x1); y1 = Math.Min(WorldField.GH - 1, y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var h = _herbAt[WorldField.Idx(x, y)];
                    if (h == null) continue;
                    int j = n++;
                    while (j > 0 && buf[j - 1].Id > h.Id) { buf[j] = buf[j - 1]; j--; }
                    buf[j] = h;
                }
            return n;
        }
        // 3D 层取身边的灵药：按格子只看方圆 r 格（格表对不上时退回逐株扫）
        public void HerbsNear(float cx, float cy, float r, List<HerbItem> into)
        {
            into.Clear();
            if (HerbGrid())
            {
                int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(WorldField.GW - 1, (int)(cx + r)), y0 = Math.Max(0, (int)(cy - r)), y1 = Math.Min(WorldField.GH - 1, (int)(cy + r));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++) { var h = _herbAt[WorldField.Idx(x, y)]; if (h != null) into.Add(h); }
            }
            else foreach (var h in Herbs) if (Math.Abs(h.X - cx) <= r && Math.Abs(h.Y - cy) <= r) into.Add(h);
        }
        readonly HerbItem[] _herbBuf = new HerbItem[32];
        readonly List<HerbItem> _herbHits = new List<HerbItem>();
        static readonly Comparison<HerbItem> _byId = (p, q) => p.Id.CompareTo(q.Id);

        static List<string>[] _speciesByElem, _oresByElem;
        static void BuildTables()
        {
            if (_speciesByElem != null) return;
            _speciesByElem = new List<string>[5]; _oresByElem = new List<string>[5];
            for (int e = 0; e < 5; e++)
            {
                _speciesByElem[e] = Rules.Herbs.All.Where(h => (int)h.Main == e).Select(h => h.Id).ToList();
                _oresByElem[e] = Materials.All.Where(m => m.Aff.Max() > 0 && Array.IndexOf(m.Aff, m.Aff.Max()) == e).Select(m => m.Id).ToList();
            }
        }

        // 对某人而言，一株草木能吸进多少灵气（设计稿 1.8：每属性 × 自己的吸纳效率）
        public static float HerbWorth(Agent a, HerbItem h) { float s = 0; for (int e = 0; e < 5; e++) s += h.Q[e] * Math.Min(1f, a.Eff[e]); return s; }
        public static float HerbShare(Agent a, HerbItem h) => h.P > 0 ? HerbWorth(a, h) / h.P : 0;
        // 一株草木折合丹房里的几份药（按质量）
        public static int HerbUnits(HerbItem h) => Math.Max(1, Math.Min(4, (int)Math.Round(h.M)));
        public static Element OreElem(string matId) { var m = Materials.Get(matId); return (Element)Array.IndexOf(m.Aff, m.Aff.Max()); }

        string PickSpecies(Element e) { var l = _speciesByElem[(int)e]; return l.Count > 0 ? l[RandInt(0, l.Count - 1)] : Rules.Herbs.All[0].Id; }
        string PickOre(Element e)
        {
            var l = _oresByElem[(int)e];
            if (l.Count == 0) return Materials.All[0].Id;
            float tot = l.Sum(id => 1 / Materials.Get(id).Cap), r = (float)Rand() * tot;
            foreach (var id in l) { r -= 1 / Materials.Get(id).Cap; if (r <= 0) return id; }
            return l[l.Count - 1];
        }

        // 生长月里，空格以「地力 × 0.003」的概率长出一株，药种随机；一格最多一株
        void SpawnHerbs(bool growing)
        {
            if (!growing) return;
            if (_hasHerb == null || _hasHerb.Length != WorldField.GW * WorldField.GH) _hasHerb = new bool[WorldField.GW * WorldField.GH];
            var has = _hasHerb; Array.Clear(has, 0, has.Length);
            foreach (var h in Herbs) has[WorldField.Idx(h.X, h.Y)] = true;
            bool grid = HerbGrid();
            for (int i = 0; i < has.Length; i++)
            {
                if (has[i] || Rand() >= Fertility[i] * HerbSpawnK) continue;
                var sp = Rules.Herbs.All[RandInt(0, Rules.Herbs.All.Length - 1)].Id;
                var nh = new HerbItem { Id = _herbNextId++, X = i % WorldField.GW, Y = i / WorldField.GW, Fx = Rand(0.15f, 0.85f), Fy = Rand(0.15f, 0.85f), M = 0.5f, Sp = sp };
                Herbs.Add(nh);
                if (grid && _herbAtCount == Herbs.Count - 1) { _herbAt[i] = nh; _herbAtCount = Herbs.Count; }
            }
        }
        // 年份越久质量越大（所含灵气的平衡量跟着变大）；到寿限枯死，所含灵气散回当地
        bool[] _hasHerb; readonly HashSet<HerbItem> _herbDead = new HashSet<HerbItem>();
        void GrowHerbs()
        {
            _herbDead.Clear();
            for (int k = Herbs.Count - 1; k >= 0; k--)
            {
                var h = Herbs[k];
                h.Age += 1f / 12;
                h.M = Math.Min(4, 0.5f + 0.15f * h.Age);
                if (Rand() < 1.0 / (HerbLife * 12))
                {
                    for (int e = 0; e < 5; e++) Field.Deposit(h.X, h.Y, (Element)e, h.Q[e]);
                    _herbDead.Add(h);
                }
            }
            if (_herbDead.Count == 0) return;
            bool gridInSync = _herbAt != null && _herbGridOk && _herbAtCount == Herbs.Count;
            Herbs.RemoveAll(_herbDead.Contains);   // 一次删完（逐株 RemoveAt 在十几万株的列表上太慢）
            if (gridInSync)
            {
                foreach (var h in _herbDead)
                    if (WorldField.InMap(h.X, h.Y) && _herbAt[WorldField.Idx(h.X, h.Y)] == h) _herbAt[WorldField.Idx(h.X, h.Y)] = null;
                _herbAtCount = Herbs.Count;
            }
        }
        void SpawnOres()
        {
            if (Ores.Count >= OreCap) return;
            foreach (var v in Field.Veins)
            {
                if (Rand() > OreSpawn) continue;
                float ang = Rand(0, (float)Math.PI * 2), d = Rand(2, 9);
                int x = (int)Math.Round(v.X + Math.Cos(ang) * d), y = (int)Math.Round(v.Y + Math.Sin(ang) * d);
                if (!OnLand(x, y) || Ores.Any(o => o.X == x && o.Y == y)) continue;
                Ores.Add(new OreSpot { Id = _oreNextId++, X = x, Y = y, Fx = Rand(0.2f, 0.8f), Fy = Rand(0.2f, 0.8f), MatId = PickOre(v.E), N = RandInt(1, 3) });
            }
        }

        // 开天草木矿点存档：开局空长 20 年的结果（草木、矿点、它们从灵气场吸走后的灵气场、随机数状态）。
        //   存档里记下空长前的随机数状态和灵气总量，对不上（人、地力、天地任何一样变了）就不读，照常空长再存。
        public string ItemsCachePath;
        public bool ItemsFromCache { get; private set; }
        void InitItems()
        {
            uint rng0 = Field.Rng.State; double q0 = FieldQiSum();
            if (ItemsCachePath != null && LoadItems(ItemsCachePath, rng0, q0)) { ItemsFromCache = true; _herbAtCount = -1; BuildTables(); return; }
            ItemsFromCache = false;
            InitItemsRun();
            if (ItemsCachePath != null) { try { SaveItems(ItemsCachePath, rng0, q0); } catch (Exception) { } }
        }
        double FieldQiSum() { double t = 0; for (int e = 0; e < 5; e++) { var f = Field.Field[e]; for (int i = 0; i < f.Length; i++) t += f[i]; } return t; }

        void SaveItems(string path, uint rng0, double q0)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            using (var w = new System.IO.BinaryWriter(System.IO.File.Create(path + ".tmp")))
            {
                w.Write(0x58584954); w.Write(rng0); w.Write(q0); w.Write(WorldField.GW); w.Write(WorldField.GH);
                w.Write(Herbs.Count);
                foreach (var h in Herbs) { w.Write(h.Id); w.Write(h.X); w.Write(h.Y); w.Write(h.Fx); w.Write(h.Fy); w.Write(h.M); w.Write(h.Age); w.Write(h.Held); w.Write(h.Sp ?? ""); foreach (var v in h.Q) w.Write(v); }
                w.Write(Ores.Count);
                foreach (var o in Ores) { w.Write(o.Id); w.Write(o.X); w.Write(o.Y); w.Write(o.Fx); w.Write(o.Fy); w.Write(o.MatId ?? ""); w.Write(o.N); foreach (var v in o.Q) w.Write(v); }
                w.Write(_herbNextId); w.Write(_oreNextId); w.Write(Field.Rng.State);
                for (int e = 0; e < 5; e++) { var f = Field.Field[e]; var b = new byte[f.Length * 4]; Buffer.BlockCopy(f, 0, b, 0, b.Length); w.Write(b); }
            }
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            System.IO.File.Move(path + ".tmp", path);
        }

        bool LoadItems(string path, uint rng0, double q0)
        {
            if (!System.IO.File.Exists(path)) return false;
            try
            {
                using var r = new System.IO.BinaryReader(System.IO.File.OpenRead(path));
                if (r.ReadInt32() != 0x58584954 || r.ReadUInt32() != rng0 || r.ReadDouble() != q0 || r.ReadInt32() != WorldField.GW || r.ReadInt32() != WorldField.GH) return false;
                var hs = new List<HerbItem>(); int n = r.ReadInt32();
                for (int k = 0; k < n; k++)
                {
                    var h = new HerbItem { Id = r.ReadInt32(), X = r.ReadInt32(), Y = r.ReadInt32(), Fx = r.ReadSingle(), Fy = r.ReadSingle(), M = r.ReadSingle(), Age = r.ReadSingle(), Held = r.ReadSingle(), Sp = r.ReadString() };
                    for (int e = 0; e < 5; e++) h.Q[e] = r.ReadSingle();
                    hs.Add(h);
                }
                var os = new List<OreSpot>(); n = r.ReadInt32();
                for (int k = 0; k < n; k++)
                {
                    var o = new OreSpot { Id = r.ReadInt32(), X = r.ReadInt32(), Y = r.ReadInt32(), Fx = r.ReadSingle(), Fy = r.ReadSingle(), MatId = r.ReadString(), N = r.ReadInt32() };
                    for (int e = 0; e < 5; e++) o.Q[e] = r.ReadSingle();
                    os.Add(o);
                }
                int hn = r.ReadInt32(), on = r.ReadInt32(); uint rs = r.ReadUInt32();
                var fs = new float[5][];
                for (int e = 0; e < 5; e++) { int len = Field.Field[e].Length; fs[e] = new float[len]; Buffer.BlockCopy(r.ReadBytes(len * 4), 0, fs[e], 0, len * 4); }
                Herbs.Clear(); Herbs.AddRange(hs); Ores.Clear(); Ores.AddRange(os);
                _herbNextId = hn; _oreNextId = on; Field.Rng.State = rs;
                for (int e = 0; e < 5; e++) Array.Copy(fs[e], Field.Field[e], fs[e].Length);
                return true;
            }
            catch (Exception) { return false; }
        }

        void InitItemsRun()
        {
            BuildTables();
            Herbs.Clear(); Ores.Clear(); _herbNextId = 1; _oreNextId = 1; _herbAtCount = -1;
            // 开天（初始条件）：先让草木、矿点自然长 20 年
            for (int m = 0; m < 240; m++)
            {
                SpawnHerbs(m % 12 < 6); GrowHerbs(); SpawnOres();
                foreach (var h in Herbs) SoakHerb(h.X, h.Y, h);
                foreach (var o in Ores) SoakOre(o.X, o.Y, o.MatId, o.N, o.Q);
            }
        }
        public void StepItems() { BuildTables(); SpawnHerbs(Growing); GrowHerbs(); SpawnOres(); }

        // ---------- 采摘 ----------
        bool StrangerNear(Agent a, float r)
        {
            bool found = false;
            ForNear(a.X, a.Y, r, c =>
            {
                if (found || c == a) return;
                if (GetTrust(a, c) < 0.3f && LiveMaster(a) != c && LiveMaster(c) != a) found = true;
            });
            return found;
        }

        void Harvest(Agent a)
        {
            if (a.IsPlayer) return;   // 玩家亲手采（3D 层按 F）
            if (HerbGrid())
            {
                // 够得着的格子（下面照原条件再判一次）；按列表倒序处理，与逐株扫描同序
                int n = HerbsIn((int)Math.Floor(a.X - 2), (int)Math.Ceiling(a.X + 1), (int)Math.Floor(a.Y - 2), (int)Math.Ceiling(a.Y + 1), _herbBuf);
                for (int k = n - 1; k >= 0; k--) HarvestOne(a, _herbBuf[k], -1);
                return;
            }
            for (int i = Herbs.Count - 1; i >= 0; i--) HarvestOne(a, Herbs[i], i);
        }
        void HarvestOne(Agent a, HerbItem h, int i)
        {
            if (Math.Abs(h.X + 0.5f - a.X) > 1.2f || Math.Abs(h.Y + 0.5f - a.Y) > 1.2f) return;
            float patience = 1 + (1 - a.Traits.Greed) * 12;   // 愿意等几年
            if (h.Age < 1 || (h.Age < patience && !StrangerNear(a, 5))) return;
            if (i >= 0) Herbs.RemoveAt(i); else Herbs.Remove(h);
            HerbGridRemoved(h);
            a.Bag.Add(h);
            HerbsHarvested++;
            Did(a, Act.Harvest, null, $"{(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药", (int)h.E);
            if (h.Age >= 30) Log($"{a.Name} 采得 {(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药（药力 {h.P:F0}）", a, h.Age >= 60);
        }
        // 玩家采药
        public bool PickHerb(Agent a, HerbItem h)
        {
            if (!Herbs.Remove(h)) return false;
            HerbGridRemoved(h);
            h.Held = 0; a.Bag.Add(h); HerbsHarvested++;
            return true;
        }

        // ---------- 服用 ----------
        public float Consume(Agent a, HerbItem h)
        {
            float got = Ingest(a, h.Q, 1 / (1 + a.Tolerance));   // 耐药：药效打折；吸不进的散回天地
            a.Tolerance += 1;
            HerbsConsumed++;
            return got;
        }

        void ManageBag(Agent a)
        {
            if (a.Bag.Count == 0) return;
            foreach (var h in a.Bag) h.Held += 1f / 12;
            // 耐药基本消退后，才服用一株对自己最有用的（价值比例 ≥ 0.3）
            if (a.Tolerance > 0.3f) return;
            int best = -1; float bv = 0.3f;
            for (int i = 0; i < a.Bag.Count; i++) { float v = HerbShare(a, a.Bag[i]); if (v >= bv) { bv = v; best = i; } }
            if (best >= 0) { var h = a.Bag[best]; a.Bag.RemoveAt(best); Consume(a, h); }
            // 用不上的拿了太久（10 年）或包满了：自己勉强服下
            for (int i = a.Bag.Count - 1; i >= 0; i--)
                if (a.Bag[i].Held > 10) { var h = a.Bag[i]; a.Bag.RemoveAt(i); Consume(a, h); }
        }

        // ---------- 矿材 ----------
        public static int OreUnits(Agent a) => a.Ores.Sum(o => o.N);
        public static void AddOre(Agent a, string id, int n, float[] q = null)
        {
            var have = a.Ores.FirstOrDefault(o => o.Id == id);
            if (have == null) { have = new OreStack { Id = id }; a.Ores.Add(have); }
            have.N += n;
            if (q != null) for (int e = 0; e < 5; e++) have.Q[e] += q[e];
        }
        void Mine(Agent a)
        {
            if (a.IsPlayer) return;   // 玩家亲手采
            for (int i = Ores.Count - 1; i >= 0; i--)
            {
                var o = Ores[i];
                if (Math.Abs(o.X + 0.5f - a.X) > 1.2f || Math.Abs(o.Y + 0.5f - a.Y) > 1.2f) continue;
                if (!TakeOre(a, o)) return;
                Did(a, Act.Mine, null, Materials.Get(o.MatId).Name, (int)OreElem(o.MatId));
            }
        }
        bool TakeOre(Agent a, OreSpot o)
        {
            int take = o.N;   // 一处矿整处拿走（随身多少不设上限）
            if (take <= 0) return false;
            var q = new float[5]; float f = take / (float)o.N;
            for (int e = 0; e < 5; e++) { q[e] = o.Q[e] * f; o.Q[e] -= q[e]; }
            AddOre(a, o.MatId, take, q);
            o.N -= take; OresMined += take;
            if (o.N <= 0) Ores.Remove(o);
            return true;
        }
        // 玩家采矿：返回采到几份（包满返回 0）
        public int PickOre(Agent a, OreSpot o) { int before = OreUnits(a); TakeOre(a, o); return OreUnits(a) - before; }

        // ---------- 接入选地方 ----------
        float HerbLure(Agent a, int x, int y)
        {
            float v = 0;
            if (HerbGrid()) { int n = HerbsIn(x - 1, x + 1, y - 1, y + 1, _herbBuf); for (int k = 0; k < n; k++) v += HerbWorth(a, _herbBuf[k]) * 0.1f; }
            else foreach (var h in Herbs) if (Math.Abs(h.X - x) <= 1 && Math.Abs(h.Y - y) <= 1) v += HerbWorth(a, h) * 0.1f;
            // 能炼器的人（筑基以上）会被矿材吸引
            if (a.Realm >= 1)
                foreach (var o in Ores) if (Math.Abs(o.X - x) <= 1 && Math.Abs(o.Y - y) <= 1) v += o.N * Materials.Get(o.MatId).Cap * 0.8f;
            return v;
        }
        void ExtraCandidates(Agent a, Action<float, float> tryCell)
        {
            float vis = RealmVision[a.Realm];
            int n = 0;
            if (HerbGrid())
            {
                // 按格只看视野内的草木；合格的按列表顺序（Id 升序）取前 4 株，与逐株扫描同序
                var hits = _herbHits; hits.Clear();
                int x0 = Math.Max(0, (int)Math.Floor(a.X - vis) - 1), x1 = Math.Min(WorldField.GW - 1, (int)Math.Ceiling(a.X + vis) + 1);
                int y0 = Math.Max(0, (int)Math.Floor(a.Y - vis) - 1), y1 = Math.Min(WorldField.GH - 1, (int)Math.Ceiling(a.Y + vis) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var h = _herbAt[WorldField.Idx(x, y)];
                        if (h != null && Hypot(h.X - a.X, h.Y - a.Y) <= vis && HerbWorth(a, h) > 5) hits.Add(h);
                    }
                if (hits.Count > 1) hits.Sort(_byId);
                for (int k = 0; k < hits.Count && k < 4; k++) tryCell(hits[k].X, hits[k].Y);
                hits.Clear();
            }
            else
                foreach (var h in Herbs)
                {
                    if (n >= 4) break;
                    if (Hypot(h.X - a.X, h.Y - a.Y) <= vis && HerbWorth(a, h) > 5) { tryCell(h.X, h.Y); n++; }
                }
            if (a.Realm < 1) return;
            n = 0;
            foreach (var o in Ores)
            {
                if (n >= 3) break;
                if (Hypot(o.X - a.X, o.Y - a.Y) <= vis) { tryCell(o.X, o.Y); n++; }
            }
        }

        // ---------- 身后之物 ----------
        // 旁人眼中的身家：随身灵药、丹药、法宝
        float CarriedExtra(Agent a)
        {
            float s = 0;
            foreach (var h in a.Bag) s += h.P * 0.5f;
            foreach (var p in a.Pills) s += p.Total * 0.5f;
            foreach (var it in a.Arts) s += it.Stored + it.Art.Alloy.Cap * 0.2f;
            return s;
        }
        // 抢走败者身上对自己最值钱的一件身外之物（灵药、丹药、法宝），贪心的再拿一件；返回抢了什么
        string OnRobbed(Agent loser, Agent winner)
        {
            var took = new List<string>();
            int n = winner.Traits.Greed > 0.5f ? 2 : 1;
            for (int k = 0; k < n; k++)
            {
                object best = null; float bv = 0;
                foreach (var h in loser.Bag) { float v = Math.Max(WorthTo(winner, h), h.P * 0.1f); if (v > bv) { bv = v; best = h; } }
                foreach (var p in loser.Pills) { float v = Math.Max(WorthTo(winner, p), p.Total * 0.1f); if (v > bv) { bv = v; best = p; } }
                foreach (var it in loser.Arts) { float v = it.Stored + it.Art.Alloy.Cap * 0.2f; if (v > bv) { bv = v; best = it; } }
                if (best == null) break;
                // 统一走 TakeOff/PutOn：东西从败者身上取下（布着的阵也一并撤掉），再挂到胜者身上，不会一物两处
                if (!TakeOff(loser, best)) break;
                PutOn(winner, best);
                switch (best)
                {
                    case HerbItem h: took.Add($"一株 {(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药"); break;
                    case Pill p: took.Add($"一颗「{p.Kind}」丹"); break;
                    case ArtItem it:
                        took.Add($"法宝{it.Label}"); break;
                }
            }
            return took.Count == 0 ? null : string.Join("和", took);
        }
    }
}
