// 阶段 4a：开局。开天（地形、气候、水、灵气）→ 铺草木空跑到平衡 → 放大兽再空跑 → 按地形 / 气候 / 水 / 生态算适宜度选几处 → 放人。
//   人：几户有血缘的家庭，男女老少齐，群内彼此记得（位置、年纪、性别、爹娘）；祖传做法（生火、做皮衣）；穿皮衣，带石块、石片、口粮。
//   不给种地、晒干、盖屋。
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Life;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Worlds
{
    public sealed class GenesisParams
    {
        public int Groups = 4, Families = 5;
        public int PlantYears = 3, BeastYears = 2;       // 先空跑草木，再连大兽空跑
        public int Deer = 30, Wolves = 6, Bears = 2;
        public int StartMonth = 8;                       // 放人的月份（秋收前后）
        public int WaterR = 10, FoodR = 5, Apart = 20;    // 有水的半径、算吃的半径（格）；群间至少相隔（格）（开局布置，不是世界规则：植被蒸腾改按实测后 8 月河少了，原 3 格 / 45 格只放得下一群；改 100 m 内有水、群隔 200 m）
        public float MinColdest = -5;                    // 最冷月均温下限 °C
        public static readonly GenesisParams Default = new GenesisParams();
    }

    public sealed partial class World
    {
        public static readonly string[] LoreKeep = { "Burning=True", "Warm=True", "持:Protein", "持:Sugar" };   // 祖传做法里保留的：生火、皮衣、打猎、采集（种谷不给；设计 §开局知识）

        public static World Genesis(int seed, GenesisParams gp = null)
        {
            gp ??= GenesisParams.Default;
            var wd = new World(seed);
            var w = wd.W = WorldField.Fresh(seed); var L = wd.L = w.Biota;
            BodyRules.Bind(L.Beasts, w);
            L.Populate();
            for (int k = 0; k < gp.PlantYears * 12; k++) { w.Step(); w.Tick++; }
            wd.SpawnBeasts(gp);
            for (int k = 0; k < gp.BeastYears * 12; k++) wd.Month();
            while (w.Month != gp.StartMonth) wd.Month();
            wd.PickSites(gp);
            wd.T0 = w.Tick;
            for (int g = 0; g < Math.Min(wd.Sites.Count, gp.Groups); g++) wd.SpawnGroup(g, gp);
            wd.Ledger0 = wd.Ledgers();
            wd.Snapshot();
            return wd;
        }

        bool Grassy(int i) => W.Terrain.Height[i] > 2 && !L.Wet(i) && L.Mass[Species.Grass][i] > 1;
        int RandomCell(Func<int, bool> ok)
        {
            int n = WorldField.GW * WorldField.GH;
            for (int k = 0; k < 100000; k++) { int i = R.Next(n); if (ok(i)) return i; }
            return -1;
        }
        void SpawnBeasts(GenesisParams gp)
        {
            void Put(int sp, int count)
            {
                for (int k = 0; k < count; k++)
                {
                    // 统一身体：兽也要喝。同人的开局（住处近旁有水、住着的知道水在哪）：落在活动范围（Range 格）内有水边的草地，记得范围内的水
                    var s = Species.All[sp];
                    int i = RandomCell(c => Grassy(c) && WaterNear(c, s.Range)); if (i < 0) return;
                    float age = s.MatureYr + (float)U() * s.LifeYr * 0.4f;
                    var b = Beast.Spawn(L, sp, i % WorldField.GW + (float)U(), i / WorldField.GW + (float)U(), age, U);
                    b.Female = k % 2 == 0;
                    var m = Ms.Of(b); long t = W.Tick; int x0 = i % WorldField.GW, y0 = i / WorldField.GW;
                    for (int y = y0 - s.Range; y <= y0 + s.Range; y++) for (int x = x0 - s.Range; x <= x0 + s.Range; x++)
                    {
                        if (!WorldField.InMap(x, y)) continue; int j = WorldField.Idx(x, y); if (W.Water.Surf[j] < BodyRules.RiverM3) continue;
                        m.Note(new Fact { Of = Subject.Cell, Id = j, Prop = "Water", Value = true, Tick = t, X = (x + 0.5f) * WorldField.CellMeters, Y = (y + 0.5f) * WorldField.CellMeters, Clarity = 20 }, t);
                    }
                }
            }
            Put(Species.Deer, gp.Deer); Put(Species.Wolf, gp.Wolves); Put(Species.Bear, gp.Bears);
        }

        // ---------- 适宜度 ----------
        public float Coldest(int i) { float t = float.MaxValue; for (int m = 1; m <= 12; m++) t = Math.Min(t, W.Climate.Temp(i, m)); return t; }
        public bool WaterNear(int i, int r)
        {
            int x0 = i % WorldField.GW, y0 = i / WorldField.GW;
            for (int y = y0 - r; y <= y0 + r; y++) for (int x = x0 - r; x <= x0 + r; x++)
                    if (WorldField.InMap(x, y) && W.Water.Surf[WorldField.Idx(x, y)] >= BodyRules.RiverM3) return true;
            return false;
        }
        // 近处能吃的草木（会结实的：谷、块根、果的植株 + 已结的）干重 kg
        public float FoodNear(int i, int r)
        {
            int x0 = i % WorldField.GW, y0 = i / WorldField.GW; float s = 0;
            for (int y = y0 - r; y <= y0 + r; y++) for (int x = x0 - r; x <= x0 + r; x++)
                {
                    if (!WorldField.InMap(x, y)) continue; int j = WorldField.Idx(x, y);
                    foreach (int p in Biota.Picked) s += L.Avail(p, j);
                }
            return s;
        }
        public float Suit(int i, GenesisParams gp)
        {
            int x = i % WorldField.GW, y = i / WorldField.GW, m = gp.FoodR + 2;
            if (x < m || y < m || x >= WorldField.GW - m || y >= WorldField.GH - m) return -1;
            if (W.Terrain.Height[i] <= 2 || L.Wet(i) || W.Water.Surf[i] >= BodyRules.RiverM3) return -1;
            if (!WaterNear(i, gp.WaterR) || Coldest(i) <= gp.MinColdest) return -1;
            return FoodNear(i, gp.FoodR) * (1 + 0.02f * Math.Min(10, Coldest(i) - gp.MinColdest));
        }
        void PickSites(GenesisParams gp)
        {
            int n = WorldField.GW * WorldField.GH; var sc = new float[n];
            Par.For(0, n, i => sc[i] = Suit(i, gp));
            var order = new List<int>(); for (int i = 0; i < n; i++) if (sc[i] > 0) order.Add(i);
            order.Sort((a, b) => sc[b] != sc[a] ? sc[b].CompareTo(sc[a]) : a.CompareTo(b));
            foreach (int i in order)
            {
                int x = i % WorldField.GW, y = i / WorldField.GW; bool ok = true;
                foreach (var (sx, sy) in Sites) if (Math.Max(Math.Abs(sx - x), Math.Abs(sy - y)) < gp.Apart) { ok = false; break; }
                if (!ok) continue;
                Sites.Add((x, y)); if (Sites.Count >= gp.Groups) break;
            }
        }

        // ---------- 放人 ----------
        B Person(int g, float age, bool female)
        {
            var (sx, sy) = Sites[g];
            var b = BodyRules.Born(Bs, sx + 0.5f + (float)(U() - 0.5) * 0.8f, sy + 0.5f + (float)(U() - 0.5) * 0.8f, age, W.Tick, U);
            b.Female = female; Group[b.Id] = g;
            L.Added += BodyRules.OrgDry(b); AddedWater += BodyRules.BodyWater(b);   // 放进来的身体（同东西：干物记 Added，水记 AddedWater）
            Gear(b, age);
            return b;
        }
        void Item(B b, float block, float edge, bool worn, float cook, params (Comp c, float kg)[] parts)
        {
            int fx = Math.Clamp((int)(b.X * Shape.N), 0, Shape.FW - 1), fy = Math.Clamp((int)(b.Y * Shape.N), 0, Shape.FH - 1);
            var t = W.Matter.Make(fx, fy, parts); t.At = Where.Body; t.Holder = b.Id; t.Block = block; t.Edge = edge; t.Worn = worn; t.Cook = cook; t.Stowed = !worn && edge <= 0 && cook > 0;
            AddedDry += t.Dry; AddedWater += t.C[0]; L.Added += t.Dry - t.C[(int)Comp.Mineral] - t.C[(int)Comp.Metal] - t.C[(int)Comp.Char];
        }
        // 东西：皮衣（穿着）、石块、石片（锋利）、口粮（干肉）
        void Gear(B b, float age)
        {
            float k = Math.Min(1, BodyRules.Grown(age) / QiRules.BodyMass);
            Item(b, 0.1f, 0, true, 0, (Comp.Protein, 2.5f * k), (Comp.Fat, 0.3f * k), (Comp.Water, 0.2f * k));   // 带毛兽皮：蓬松（成块 0.1），约 1 cm 厚、1.5 clo
            if (age < 6) return;
            Item(b, 1, 0, false, 0, (Comp.Mineral, 1f));
            Item(b, 1, 2e-5f, false, 0, (Comp.Mineral, 0.2f));
            Item(b, 0.8f, 0, false, 1, (Comp.Protein, 2.2f), (Comp.Fat, 0.4f), (Comp.Water, 0.4f));
        }
        void SpawnGroup(int g, GenesisParams gp)
        {
            var mem = new List<B>(); long t = W.Tick;
            for (int f = 0; f < gp.Families; f++)
            {
                var da = Person(g, 20 + (float)U() * 20, false); var mo = Person(g, 18 + (float)U() * 17, true); mem.Add(da); mem.Add(mo);
                if (U() < 0.6)
                {
                    var gr = Person(g, Math.Min(65, da.Age + 20 + (float)U() * 6), U() < 0.5); mem.Add(gr);
                    if (gr.Female) da.MotherId = gr.Id; else da.FatherId = gr.Id;
                }
                int kids = R.Next(5); float youngest = 99;
                for (int k = 0; k < kids; k++)
                {
                    float age = (float)U() * Math.Min(14, mo.Age - 16); var c = Person(g, age, U() < 0.5);
                    c.MotherId = mo.Id; c.FatherId = da.Id; mem.Add(c); youngest = Math.Min(youngest, age);
                }
                if (youngest < 2) mo.LactUntil = t + 1;
            }
            // 群内彼此记得：位置、年纪、性别、身量、爹娘；还记得营地近旁哪里有水（住在这儿的人都知道，同祖传做法，是开局记忆）
            var (gx, gy) = Sites[g]; var water = new List<int>();
            for (int y = gy - gp.WaterR; y <= gy + gp.WaterR; y++) for (int x = gx - gp.WaterR; x <= gx + gp.WaterR; x++)
                    if (WorldField.InMap(x, y) && W.Water.Surf[WorldField.Idx(x, y)] >= BodyRules.RiverM3) water.Add(WorldField.Idx(x, y));
            // 住在这儿的人也知道近旁各种草木的地大致结多少（开局记忆，同上）：营地近旁每片的「顶上草木 → 平均每格摘得下」
            var yields = new List<(int veg, float y)>(); int r0 = gp.WaterR / FarSight.Block;
            { int gb = FarSight.BlockOf(WorldField.Idx(gx, gy)), bx0 = gb % FarSight.BW, by0 = gb / FarSight.BW;
              for (int by = by0 - r0; by <= by0 + r0; by++) for (int bx = bx0 - r0; bx <= bx0 + r0; bx++)
                  { if (bx < 0 || by < 0 || bx >= FarSight.BW || by >= FarSight.BH) continue; int blk = by * FarSight.BW + bx, veg = FarSight.VegOf(W, blk); if (veg >= 0) yields.Add((veg, FarSight.YieldOf(W, blk))); } }
            foreach (var me in mem)
            {
                var m = Ms.Of(me);
                foreach (var (veg, y) in yields) m.LearnYield(veg, y);
                foreach (int i in water) { float cx = (i % WorldField.GW + 0.5f) * WorldField.CellMeters, cy = (i / WorldField.GW + 0.5f) * WorldField.CellMeters; m.Note(new Fact { Of = Subject.Cell, Id = i, Prop = "Water", Value = true, Tick = t, X = cx, Y = cy, Clarity = 20 }, t); }
                foreach (var o in mem)
                {
                    float x = BodyRules.Mx(o), y = BodyRules.My(o);
                    if (o != me)
                    {
                        m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "X,Y", Value = (x, y), Tick = t, X = x, Y = y, Clarity = 20 }, t);
                        m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "Age", Value = o.Age, Tick = t, X = x, Y = y, Clarity = 20 }, t);
                        m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "Mass", Value = o.Mass, Tick = t, X = x, Y = y, Clarity = 20 }, t);
                        m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "Kind", Value = -1, Tick = t, X = x, Y = y, Clarity = 20 }, t);
                    }
                    m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "Female", Value = o.Female, Tick = t, X = x, Y = y, Clarity = 20 }, t);
                    if (o.MotherId != 0) m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "MotherId", Value = o.MotherId, Tick = t, Clarity = 20 }, t);
                    if (o.FatherId != 0) m.Note(new Fact { Of = Subject.Body, Id = o.Id, Prop = "FatherId", Value = o.FatherId, Tick = t, Clarity = 20 }, t);
                }
                foreach (var (act, outcome, conds, s, lag) in Ancestors.Lore)
                {
                    if (Array.IndexOf(LoreKeep, outcome) < 0) continue;
                    var r = new Recipe { Act = act, Outcome = outcome, Via = new[] { Ancestors.Elder }, Strength = s, Lag = lag };
                    foreach (var cd in conds) r.Conds[cd] = 2;
                    m.Inherit(r, t);
                }
            }
        }
    }
}
