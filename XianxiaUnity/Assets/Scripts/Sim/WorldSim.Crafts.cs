// 世界模拟 · 炼丹与炼器（与网页原型 w-alchemy.js / w-forge.js 同一套规则，用的就是丹房、炼器台的规则核心）
// 炼丹（无"丹师"设定）：
//   筑基以上、手里有两株以上灵药时，偶尔开炉；有丹方就照着炼（偶尔改动一点），没有就随意配伍、随意定火候去试
//   成丹后按"这丹对自己灵根有多大用"评价；更好就记下（丹方）；炸炉损失灵气
//   服丹：受耐药限制；丹毒拖慢修炼并慢慢排出；寒热伤经脉折损寿元
// 炼器（无"器师"设定）：
//   筑基以上、手里有两份以上矿材时偶尔开炉；照记得的器方炼，或拿手头材料随意试
//   只会刻最基本的纹路：不刻纹（储灵）/ 按键释放（远攻）/ 按键推力（遁走）/ 方墩定时释放（守地）
//   熔点悬殊材料焚毁、纹路太繁复器毁，材料都白费
// 传承：师父每年把最好的丹方、器方传给徒弟；至交偶尔互传；杀人可能夺得
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public int BrewAttempts, BrewExploded, PillsMade, PillsEaten, ForgeAttempts, ForgeBurnt, ForgeFailed, ArtsMade, FormationsLaid;

        // ---------- 炼丹 ----------
        public static string RecipeKey(Recipe r) => string.Join("+", r.Herbs.Select(h => h.sp + h.n).OrderBy(s => s)) + $"|{r.Fire1}/{r.T1}|{r.Fire2}/{r.Tc}";
        public static string RecipeText(Recipe r) => string.Join("、", r.Herbs.Select(h => $"{Rules.Herbs.Get(h.sp).Name}×{h.n}")) + $"；火力 {r.Fire1} 炼 {r.T1} 秒，转火力 {r.Fire2} 再 {r.Tc} 秒收丹";

        public static Dictionary<string, int> BagUnits(Agent a)
        {
            var m = new Dictionary<string, int>();
            foreach (var h in a.Bag) { m.TryGetValue(h.Sp, out int n); m[h.Sp] = n + HerbUnits(h); }
            return m;
        }
        public static bool CanUse(Agent a, Recipe r) { var u = BagUnits(a); return r.Herbs.All(h => u.TryGetValue(h.sp, out int n) && n >= h.n); }
        // 从随身草木里取出够数的药材（一株折合几份），返回取出的那些
        public static List<HerbItem> TakeHerbs(Agent a, IEnumerable<(string sp, int n)> herbs)
        {
            var used = new List<HerbItem>();
            foreach (var need in herbs)
            {
                int left = need.n;
                for (int i = a.Bag.Count - 1; i >= 0 && left > 0; i--)
                {
                    if (a.Bag[i].Sp != need.sp) continue;
                    left -= HerbUnits(a.Bag[i]);
                    used.Add(a.Bag[i]);
                    a.Bag.RemoveAt(i);
                }
            }
            return used;
        }
        // 药种表上这些份数的药材含多少灵气（丹炉物理按它算）
        public static float TableQi(IEnumerable<(string sp, int n)> herbs) { float s = 0; foreach (var h in herbs) s += h.n * Rules.Herbs.Get(h.sp).QTotal; return s; }
        // 出炉结算（本计划 0.3 第 3 条）：丹药灵气按药材实际所含折算，剩下的全部散回当地；p 为空（炸炉、废丹、弃炉）则全散
        public void SettleBrew(Agent a, List<HerbItem> used, float tableIn, Pill p)
        {
            var inQ = new float[5]; float inTot = 0;
            foreach (var h in used) for (int e = 0; e < 5; e++) { inQ[e] += h.Q[e]; inTot += h.Q[e]; }
            float pillTot = 0;
            if (p != null && tableIn > 0) { float sc = inTot / tableIn; for (int e = 0; e < 5; e++) p.Q[e] *= sc; pillTot = p.Total * p.Count; }
            float rem = Math.Max(0, inTot - pillTot);
            if (inTot > 0) for (int e = 0; e < 5; e++) Field.Deposit((int)a.X, (int)a.Y, (Element)e, rem * inQ[e] / inTot);
        }

        Recipe RandomRecipe(Agent a)
        {
            var u = BagUnits(a);
            var sps = u.Keys.OrderBy(_ => Rand()).Take(RandInt(1, 3)).ToList();
            var r = new Recipe { Fire1 = RandInt(10, 32), T1 = RandInt(20, 70), Fire2 = RandInt(8, 22), Tc = RandInt(10, 40) };
            foreach (var sp in sps) r.Herbs.Add((sp, RandInt(1, Math.Min(3, u[sp]))));
            return r;
        }
        Recipe Mutate(Recipe r)
        {
            var m = r.Clone();
            int k = RandInt(0, 3);
            if (k == 0) m.Fire1 = Math.Max(6, Math.Min(36, m.Fire1 + RandInt(-4, 4)));
            if (k == 1) m.T1 = Math.Max(10, Math.Min(90, m.T1 + RandInt(-10, 10)));
            if (k == 2) m.Fire2 = Math.Max(4, Math.Min(30, m.Fire2 + RandInt(-4, 4)));
            if (k == 3) m.Tc = Math.Max(5, Math.Min(60, m.Tc + RandInt(-8, 8)));
            return m;
        }

        // 跑一炉（丹房规则）：返回丹，炸炉 exploded=true
        public static Pill Brew(float shenshi, Recipe r, out bool exploded)
        {
            exploded = false;
            var f = new Furnace(shenshi);
            foreach (var h in r.Herbs) f.AddHerb(h.sp, h.n);
            const float dt = 0.25f;
            f.Fire = r.Fire1;
            for (float t = 0; t < r.T1; t += dt) { f.Step(dt); if (f.Exploded) { exploded = true; return null; } }
            f.Fire = r.Fire2;
            for (float t = 0; t < r.Tc; t += dt) { f.Step(dt); if (f.Exploded) { exploded = true; return null; } }
            return f.Condense(out _);
        }

        public bool LearnRecipe(Agent a, Recipe r, float score, string from = null)
        {
            string key = RecipeKey(r);
            var have = a.Recipes.FirstOrDefault(x => x.Key == key);
            if (have != null) { if (from == null) have.Score = have.Score * 0.5f + score * 0.5f; return false; }   // 亲手炼过才更新评价
            var c = r.Clone(); c.Key = key; c.Score = score; c.Origin = r.Origin ?? a.Name; c.From = from;
            a.Recipes.Add(c);
            a.Recipes = a.Recipes.OrderByDescending(x => x.Score).ToList();   // 只排序（最好的在前），记得多少不设上限
            return true;
        }

        void TryAlchemy(Agent a)
        {
            if (a.IsPlayer) return;   // 玩家亲手炼丹
            if (a.Realm < 1 || a.Bag.Count < 2 || Rand() > 1.0 / 24) return;   // 平均两年开一次炉
            var usable = a.Recipes.Where(r => CanUse(a, r)).ToList();
            Recipe r; bool explore;
            if (usable.Count > 0 && Rand() < 0.75)
            {
                r = Rand() < 0.3 ? Mutate(usable[0]) : usable[0];
                explore = r != usable[0];
                if (explore) r.Origin = usable[0].Origin;
            }
            else { r = RandomRecipe(a); explore = true; }
            if (!CanUse(a, r)) return;
            var used = TakeHerbs(a, r.Herbs);
            BrewAttempts++;
            var p = Brew(a.Shenshi, r, out bool exploded);
            SettleBrew(a, used, TableQi(r.Herbs), exploded ? null : p);
            if (exploded)
            {
                Did(a, Act.Alchemy, null, "炸炉");
                BrewExploded++;
                LoseQi(a, 0.15f);   // 反震：存量散一成五回天地
                if (a.Realm >= 2) Log($"{a.Name} 开炉炼丹，炸炉，元气受损", a);
                return;
            }
            if (p == null) { Did(a, Act.Alchemy, null, "废丹"); return; }
            Did(a, Act.Alchemy, null, $"炼成「{p.Kind}」丹 {p.Count} 枚", (int)p.Main);
            float per = Furnace.Take(p, a.LG).Net, score = per * p.Count;
            PillsMade += p.Count;
            if (per > 0) for (int i = 0; i < p.Count; i++) a.Pills.Add(p);
            else for (int e = 0; e < 5; e++) Field.Deposit((int)a.X, (int)a.Y, (Element)e, p.Q[e] * p.Count);   // 无用的丹不留，丹中灵气散回当地
            string herbsSig(Recipe x) => string.Join(",", x.Herbs.Select(h => h.sp).OrderBy(s => s));
            var sameHerbs = a.Recipes.FirstOrDefault(x => herbsSig(x) == herbsSig(r));
            if (score > 0 && (sameHerbs == null || score > sameHerbs.Score))
            {
                if (sameHerbs != null && explore) a.Recipes.Remove(sameHerbs);
                bool isNew = LearnRecipe(a, r, score);
                if (isNew && p.Purity >= 0.9f && per >= 15) Log($"{a.Name} 摸索出新丹方，炼成「{p.Kind}」丹（{RecipeText(r)}）", a, true);
            }
        }

        // 服丹（玩家从储物袋里服也走这里）
        public PillEffect EatPill(Agent a, Pill p)
        {
            var r = Furnace.Take(p, a.LG);
            float got = Ingest(a, p.Q, 1 / (1 + a.Tolerance));   // 吸不进的散回天地
            a.Toxin += r.Toxin;
            a.Life -= r.Harm * 0.1f;   // 寒热伤经脉，折损寿元
            a.Tolerance += 1;
            PillsEaten++;
            r.Gained = got;
            return r;
        }
        void EatPills(Agent a)
        {
            if (a.Pills.Count == 0 || a.Tolerance > 0.3f) return;
            var p = a.Pills[0]; a.Pills.RemoveAt(0);
            EatPill(a, p);
        }

        // ---------- 炼器 ----------
        public static string DesignKey(Design d) => string.Join("+", d.Parts.Select(p => p.id + p.n).OrderBy(s => s)) + $"|{d.Shape}|{d.Template}|{d.Power}";
        static readonly Dictionary<ShapeKind, string> ShapeName = new Dictionary<ShapeKind, string> { { ShapeKind.Rod, "长条" }, { ShapeKind.Disc, "圆盘" }, { ShapeKind.Plate, "薄板" }, { ShapeKind.Block, "方墩" } };
        public static string DesignText(Design d) => string.Join("、", d.Parts.Select(p => $"{Materials.Get(p.id).Name}×{p.n}")) + $"，{ShapeName[d.Shape]}，{ArtNames.Of(d.Template)}" + (d.Template != ArtTemplate.None ? $"（纹力 {d.Power}）" : "");

        // 按模板刻纹：远攻器＝前端按键放剑气；遁器＝尾端按键推力；守地阵＝方墩定时放气团
        public static List<Inscription> InsFor(ArtTemplate t, int power, float front)
        {
            var l = new List<Inscription>();
            if (t == ArtTemplate.Emit) l.Add(new Inscription { Kind = InsKind.Emit, Px = front, Amount = power, Blade = true, Trigger = InsTrigger.Key, Period = 1 });
            else if (t == ArtTemplate.Force) l.Add(new Inscription { Kind = InsKind.Force, Px = -front, Flow = power, Trigger = InsTrigger.Key, Period = 1 });
            else if (t == ArtTemplate.Formation) l.Add(new Inscription { Kind = InsKind.Emit, Px = front, Amount = power, Blade = false, Trigger = InsTrigger.Pulse, Period = 1.2f });
            return l;
        }
        public static Artifact Realize(float shenshi, Design d, string name, out string reason)
        {
            var alloy = ForgeRules.Smelt(d.Parts, out reason);
            if (alloy == null) return null;
            ForgeRules.Geometry(d.Shape, alloy.Vol, out float len, out float rad);
            float half = d.Shape == ShapeKind.Disc || d.Shape == ShapeKind.Block ? rad : len / 2;
            return ForgeRules.Forge(name, new List<(string, int)>(d.Parts), d.Shape, InsFor(d.Template, d.Power, half * 0.8f), shenshi, out reason);
        }

        static bool HasOres(Agent a, IEnumerable<(string id, int n)> parts) => parts.All(p => (a.Ores.FirstOrDefault(o => o.Id == p.id)?.N ?? 0) >= p.n);
        // 耗掉的矿料，所含灵气散回当地（本计划 0.3 第 4 条）
        public void UseOres(Agent a, IEnumerable<(string id, int n)> parts)
        {
            foreach (var p in parts)
            {
                var o = a.Ores.FirstOrDefault(x => x.Id == p.id);
                if (o == null || o.N <= 0) continue;
                int n = Math.Min(p.n, o.N); float f = n / (float)o.N;
                for (int e = 0; e < 5; e++) { float l = o.Q[e] * f; o.Q[e] -= l; Field.Deposit((int)a.X, (int)a.Y, (Element)e, l); }
                o.N -= n;
            }
            a.Ores.RemoveAll(o => o.N <= 0);
        }
        Design RandomDesign(Agent a)
        {
            var kinds = a.Ores.OrderBy(_ => Rand()).Take(RandInt(1, 3)).ToList();
            var d = new Design { Template = (ArtTemplate)RandInt(0, 3), Power = RandInt(4, 20) };
            foreach (var o in kinds) d.Parts.Add((o.Id, RandInt(1, Math.Min(3, o.N))));
            d.Shape = d.Template == ArtTemplate.Formation ? ShapeKind.Block : (ShapeKind)RandInt(0, 2);
            return d;
        }
        public bool LearnDesign(Agent a, Design d, float score, string from = null)
        {
            string key = DesignKey(d);
            var have = a.Designs.FirstOrDefault(x => x.Key == key);
            if (have != null) { if (from == null) have.Score = have.Score * 0.5f + score * 0.5f; return false; }
            var c = d.Clone(); c.Key = key; c.Score = score; c.Origin = d.Origin ?? a.Name;
            a.Designs.Add(c);
            a.Designs = a.Designs.OrderByDescending(x => x.Score).ToList();   // 只排序（最好的在前），记得多少不设上限
            return true;
        }

        // 新炼成一件法宝：登记、估值、（守地阵）布阵
        public ArtItem AddArt(Agent a, Artifact art, ArtTemplate template)
        {
            var it = new ArtItem { Art = art, Template = template, OwnerId = a.Id, Maker = a.Name, Year = Year };
            a.Arts.Add(it);
            ArtsMade++;
            return it;
        }
        public void LayFormation(Agent a, ArtItem it, float x, float y)
        {
            var old = a.Formation?.Item;
            if (old != null && old != it && !a.Arts.Contains(old))   // 旧阵的阵器不在身上：留在原地
                Drop(Math.Max(0, Math.Min(WorldField.GW - 1, (int)a.Formation.X)), Math.Max(0, Math.Min(WorldField.GH - 1, (int)a.Formation.Y)), old);
            a.Formation = new FormationSite { X = x, Y = y, Value = a.IsPlayer ? 1 : ItemValue(a, it), Item = it };
            FormationsLaid++;
            if (FormationsLaid <= 3 || a.IsPlayer || a.Formation.Value > 1.2f) Log($"{a.Name} 在{NearestPlaceName(x, y)}布下守地阵", a, true);
        }

        void TryForge(Agent a)
        {
            if (a.IsPlayer) return;   // 玩家亲手炼器
            if (a.Realm < 1 || OreUnits(a) < 2 || Rand() > 1.0 / 36) return;
            var usable = a.Designs.Where(x => HasOres(a, x.Parts)).ToList();
            Design d;
            if (usable.Count > 0 && Rand() < 0.7) { d = usable[0].Clone(); if (Rand() < 0.3) d.Power = Math.Max(2, d.Power + RandInt(-4, 4)); }
            else d = RandomDesign(a);
            if (!HasOres(a, d.Parts)) return;
            UseOres(a, d.Parts);
            ForgeAttempts++;
            var art = Realize(a.Shenshi, d, "", out string reason);
            if (art == null) { Did(a, Act.Forge, null, "炼器失败"); if (reason != null && reason.Contains("熔点")) ForgeBurnt++; else ForgeFailed++; return; }
            var it = AddArt(a, art, d.Template);
            Did(a, Act.Forge, null, $"炼成{it.Label}");
            float v = ItemValue(a, it);
            var same = a.Designs.FirstOrDefault(x => x.Template == d.Template);
            if (v > 0 && (same == null || v > same.Score))
            {
                bool isNew = LearnDesign(a, d, v);
                if (isNew && v > 0.8f) Log($"{a.Name} 炼成一件{ArtNames.Of(d.Template)}（{DesignText(d)}），斗法实测增益 {v:F2}", a, v > 1.5f);
            }
            // 修剪后这件可能已放在脚下（地上）：不在身上就不能拿去布阵，否则一物两处
            if (d.Template == ArtTemplate.Formation && a.Arts.Contains(it) && (a.Formation == null || v > a.Formation.Value)) LayFormation(a, it, a.Tx, a.Ty);
        }

        public string NearestPlaceName(float x, float y)
        {
            string name = "荒野"; float bd = 1e9f;
            foreach (var v in Field.Veins) { float d = Hypot(v.X - x, v.Y - y); if (d < bd) { bd = d; name = $"{WuXing.Names[(int)v.E]}脉"; } }
            foreach (var t in Field.Towns) { float d = Hypot(t.X - x, t.Y - y); if (d < bd) { bd = d; name = t.Name; } }
            return bd < 12 ? name + "旁" : "荒野";
        }
    }
}
