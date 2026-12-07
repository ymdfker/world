// 世界模拟 · 功法与斗法（与网页原型 w-gongfa.js / w-duel.js 同一套规则）
// 功法（抽象版）= { 类型, 属性, 品质 }，每人另有熟练度：
//   出手（凝形攻击）：用某属性灵力；该属性窍穴越少，越发挥不出
//   轮转（五行轮转）：须至少三种属性各占 5 个以上窍穴；属性越多越强
//   身法：闪避与遁速
//   筑基以上偶尔琢磨新招，比会的更好就留下；每月练，熟练度渐长；能精修的门数受神识限制（境界 + 1 门）
//   师父传给徒弟、至交偶尔互传，学到时熟练度只有 20%；杀人可能夺得功法玉简
// 斗法：每一场都用斗法核心（Duel.Run）结算
//   斗法用体内五份灵气存量（× 40 换成斗法单位）；斗法只耗灵气；用掉的灵气散回当地灵气场
//   神识由身体开发算出（Agent.Shenshi）；肉身 = 100 + 金丹 + 100 × 肉身浓度
//   肉身相搏：力道 BodyPow（年岁 × (1 + ρ)）、硬度已含在血量上限里（ρ 不重复计），凡人也能拳脚伤人
//   法宝、功法值多少：带着它与"没有它的自己"斗法 3 场实测，不用主观系数
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed class FighterOpts
    {
        public bool NoAtkTech, NoBodyTech;
        public (float eff, int e, bool combo)? ForceAtk;
        public float? ForceBody;
        public ArtItem WithItem, WithoutItem;
        public bool OverrideFormation; public FormationSite Formation; public bool AtHome;
    }

    public sealed partial class WorldSim
    {
        public const float ManaToDuel = 40;
        const float ForceK = 3600;
        public readonly Dictionary<int, Tech> TechRegistry = new Dictionary<int, Tech>();
        int _techNextId = 1;
        public int TechInvented, TechTaught, TechLooted, DuelDeaths, DuelDowns, DuelEscapes;
        public static readonly Dictionary<TechType, string> TechTypeName = new Dictionary<TechType, string> { { TechType.Strike, "出手" }, { TechType.Combo, "轮转" }, { TechType.Body, "身法" } };

        // 与 a.Counts 同一算法，只是不分配数组（斗法推演里每门功法都要查）
        public static int ValidElems(Agent a)
        {
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0, c4 = 0;
            for (int i = 0; i < Xue; i++)
            {
                if (!a.IsOpen(i)) continue;
                switch (a.XueElem[i]) { case 0: c0++; break; case 1: c1++; break; case 2: c2++; break; case 3: c3++; break; case 4: c4++; break; }
            }
            return (c0 >= 5 ? 1 : 0) + (c1 >= 5 ? 1 : 0) + (c2 >= 5 ? 1 : 0) + (c3 >= 5 ? 1 : 0) + (c4 >= 5 ? 1 : 0);
        }
        static bool HasOpen(Agent a, int e) { for (int i = 0; i < Xue; i++) if (a.XueElem[i] == e && a.IsOpen(i)) return true; return false; }
        public static bool CanUseTech(Agent a, Tech t) => t.Type == TechType.Combo ? ValidElems(a) >= 3 : t.Type == TechType.Strike ? HasOpen(a, (int)t.E) : true;
        public Tech TechOf(KnownTech k) => TechRegistry.TryGetValue(k.Id, out var t) ? t : null;

        string TechName(Agent a, TechType type, Element e)
        {
            string sur = a.Name.Substring(0, 1);
            if (type == TechType.Combo) return $"{sur}氏{new[] { "三才", "四象", "五行" }[Math.Min(2, ValidElems(a) - 3)]}轮转诀";
            if (type == TechType.Strike) return $"{sur}氏{WuXing.Names[(int)e]}{new[] { "诀", "剑诀", "掌", "印", "指" }[RandInt(0, 4)]}";
            return $"{sur}氏{new[] { "流云步", "踏风行", "缩地术", "游龙身法", "惊鸿步" }[RandInt(0, 4)]}";
        }

        public bool LearnTech(Agent a, int id, float mastery, string from = null)
        {
            if (a.Techs.Any(k => k.Id == id)) return false;
            a.Techs.Add(new KnownTech { Id = id, Mastery = mastery, From = from });   // 学会就记得，不设门数上限；斗法时 BestTech 从所有会的里挑最好的
            return true;
        }

        void TryInvent(Agent a)
        {
            if (a.Realm < 1) return;
            // 玩家闭关参悟：只在打坐时，机会是常人的三倍
            double chance = a.IsPlayer ? (a.Meditating ? 3.0 / 120 : 0) : 1.0 / 120;
            if (Rand() > chance) return;
            var types = new List<TechType> { TechType.Strike, TechType.Body };
            if (ValidElems(a) >= 3) types.Add(TechType.Combo);
            var type = types[RandInt(0, types.Count - 1)];
            var e = (Element)a.Dominant;
            float q = Math.Min(1, (float)Rand() * (0.35f + 0.2f * a.Realm));
            var same = a.Techs.Select(TechOf).Where(t => t != null && (t.Type == TechType.Body) == (type == TechType.Body)).ToList();
            if (same.Count > 0 && same.All(t => t.Q >= q)) return;   // 不如已会的，作罢
            var tech = new Tech { Id = _techNextId++, Name = TechName(a, type, e), Type = type, E = e, Q = q, Creator = a.Name, Year = Year };
            TechRegistry[tech.Id] = tech;
            TechInvented++;
            LearnTech(a, tech.Id, 0.5f);
            Did(a, Act.Insight, null, $"顿悟「{tech.Name}」", (int)e);
            if (q >= 0.7f || a.IsPlayer) Log($"{a.Name}（{RealmNames[a.Realm]}）自创「{tech.Name}」（{TechTypeName[type]}，品质 {q * 100:F0}%）", a, q >= 0.85f || a.IsPlayer);
        }

        void Practice(Agent a) { foreach (var k in a.Techs) k.Mastery = Math.Min(1, k.Mastery + 0.01f * (1 - k.Mastery)); }

        // ---------- 修士 → 斗法者 ----------
        (Tech t, float eff)? BestTech(Agent a, bool wantBody)
        {
            (Tech, float)? best = null; float bv = -1;
            foreach (var k in a.Techs)
            {
                var t = TechOf(k);
                if (t == null || !CanUseTech(a, t) || (t.Type == TechType.Body) != wantBody) continue;
                float v = t.Q * k.Mastery;
                if (v > bv) { bv = v; best = (t, v); }
            }
            return best;
        }
        static DuelArt ArtForDuel(ArtItem it)
        {
            var ins = it.Art.Ins.FirstOrDefault();
            if (ins == null || !(it.Stored > 0.5f)) return null;
            if (it.Template == ArtTemplate.Emit) return new DuelArt { Emit = true, Amount = ins.Amount, E = it.StoredE, Stored = it.Stored, Cost = ForgeRules.RunCost(it.Art, ins.Amount), Ref = it };
            if (it.Template == ArtTemplate.Force) return new DuelArt { Emit = false, Accel = ins.Flow * ForceK * it.Art.Quality / (60 + it.Art.Alloy.Mass), Stored = it.Stored, Cost = ForgeRules.RunCost(it.Art, ins.Flow * 0.15f), Ref = it };
            return null;
        }

        // 实时斗法用：某属性出手的效率（未练功法 0.5）、身法效率（0 = 未练）
        public float AttackEff(Agent a, int e)
        {
            float best = 0.5f;
            foreach (var k in a.Techs)
            {
                var t = TechOf(k);
                if (t == null || t.Type == TechType.Body || !CanUseTech(a, t)) continue;
                if (t.Type == TechType.Strike && (int)t.E != e) continue;
                best = Math.Max(best, t.Q * k.Mastery);
            }
            return best;
        }
        public float BodyEff(Agent a) { var b = BestTech(a, true); return b?.eff ?? 0; }

        // 肉身：底子 100 + 金丹 + 淬体（肉身浓度越高越扛打）
        public static float HpMax(Agent a) => (100 + a.Core + 100 * a.Rho) * (a.Age < 16 ? 0.5f : 1);
        // 肉身力道：成年凡人 1；孩子按年岁长（6 岁 0.3 → 16 岁 1）；寿数过七成后渐衰（最低 0.5）；淬体（肉身浓度 ρ）越高越有力
        public static float BodyPow(Agent a)
        {
            float age = a.Age < 16 ? 0.3f + 0.7f * Math.Max(0, a.Age - 6) / 10 : 1;
            if (a.Life > 0 && a.Age > 0.7f * a.Life) age *= Math.Max(0.5f, 1 - 1.5f * (a.Age / a.Life - 0.7f));
            return age * (1 + a.Rho);
        }
        // 肉身硬度：凡人 1；淬体越深越扛打（拳脚伤害按它折减）
        public static float BodyTough(Agent a) => 1;   // 肉身灵气浓度 ρ 已算进血量上限（HpMax），这里不重复计

        public Fighter AgentFighter(Agent a, float killIntent, FighterOpts o = null)
        {
            o ??= new FighterOpts();
            var f = new Fighter { Id = a, S = a.Shenshi, HpMax = HpMax(a), BodyPow = BodyPow(a), BodyTough = BodyTough(a), Aggr = a.Traits.Aggr, Caution = a.Traits.Caution, KillIntent = killIntent, WuxingOn = WuxingOn };
            Array.Copy(a.Counts, f.Counts, 5);
            for (int e = 0; e < 5; e++) f.Pools[e] = Math.Max(0, a.QiE[e]) * ManaToDuel;
            if (o.ForceAtk.HasValue) { f.AtkEff = o.ForceAtk.Value.eff; f.AtkElem = o.ForceAtk.Value.e; f.Combo = o.ForceAtk.Value.combo; }
            else if (!o.NoAtkTech) { var b = BestTech(a, false); if (b != null) { f.AtkEff = b.Value.eff; f.AtkElem = b.Value.t.Type == TechType.Strike ? (int)b.Value.t.E : -1; f.Combo = b.Value.t.Type == TechType.Combo; } }
            if (o.ForceBody.HasValue) f.BodyEff = o.ForceBody;
            else if (!o.NoBodyTech) { var b = BestTech(a, true); if (b != null) f.BodyEff = b.Value.eff; }
            foreach (var it in a.Arts)
            {
                if (o.WithoutItem == it) continue;
                var d = ArtForDuel(it);
                if (d != null) f.Arts.Add(d);
            }
            if (o.WithItem != null) { var d = ArtForDuel(o.WithItem); if (d != null) f.Arts.Add(d); }
            var fm = o.OverrideFormation ? o.Formation : a.Formation;
            if (fm != null && fm.Item != null && fm.Item.Stored > 0.5f && (o.AtHome || Hypot(fm.X - a.X, fm.Y - a.Y) < 4))
            {
                var ins = fm.Item.Art.Ins.First();
                f.Formation = new DuelFormation { Amount = ins.Amount, E = fm.Item.StoredE, Stored = fm.Item.Stored, Cost = ForgeRules.RunCost(fm.Item.Art, ins.Amount), Period = ins.Period > 0 ? ins.Period : 1.2f, Ref = fm.Item };
                f.Home = true;
            }
            return f;
        }

        // 把斗法中的消耗落到人身上；用掉的灵力散回斗法所在地
        void ApplyDuel(DuelResult res, List<Fighter> fighters)
        {
            for (int i = 0; i < res.States.Count; i++)
            {
                var s = res.States[i]; var f = fighters[i]; var a = (Agent)f.Id;
                float spentWorld = Math.Max(0, s.Spent) / ManaToDuel;
                Deposit(a, DrawQi(a, spentWorld));   // 用掉的灵气散回当地
                // 法宝里用掉的灵气按器中所存的属性散回当地
                for (int k = 0; k < f.Arts.Count; k++)
                {
                    var it = (ArtItem)f.Arts[k].Ref;
                    SpillArt(a, it, Math.Max(0, it.Stored - s.Arts[k].Stored) / ManaToDuel);
                    it.Stored = s.Arts[k].Stored;
                }
                if (f.Formation != null && s.Formation != null)
                {
                    var it = (ArtItem)f.Formation.Ref;
                    SpillArt(a, it, Math.Max(0, it.Stored - s.Formation.Stored) / ManaToDuel);
                    it.Stored = s.Formation.Stored;
                }
            }
        }

        void SpillArt(Agent a, ArtItem it, float amount)
        {
            if (amount <= 0) return;
            if (it.HasStoredE) Field.Deposit((int)a.X, (int)a.Y, it.StoredE, amount);
            else DepositSpread(a, amount);
        }

        // 斗法结算：返回胜负、败者死/倒地，以及帮手里死了谁、倒了谁
        (bool attWin, bool loserDied, bool loserDown, List<Agent> alliesDead, List<Agent> alliesDown) ResolveFight(List<Agent> A, List<Agent> D, float killA, float killD)
        {
            var fa = A.Select((c, i) => AgentFighter(c, i == 0 ? killA : 0.2f)).ToList();
            var fd = D.Select((c, i) => AgentFighter(c, i == 0 ? killD : 0.2f)).ToList();
            var res = Duel.Run(fa, fd, RngFunc);
            var all = fa.Concat(fd).ToList();
            ApplyDuel(res, all);
            bool attWin = res.Winner == 0;
            var lose = attWin ? fd : fa;
            if (res.LoserDied) DuelDeaths++; else if (res.LoserDown) DuelDowns++; else DuelEscapes++;
            var alliesDead = new List<Agent>(); var alliesDown = new List<Agent>();
            for (int i = 0; i < res.States.Count; i++)
            {
                if (all[i] == lose[0]) continue;
                if (res.States[i].Dead) alliesDead.Add((Agent)all[i].Id);
                else if (res.States[i].Down) alliesDown.Add((Agent)all[i].Id);
            }
            return (attWin, res.LoserDied, res.LoserDown, alliesDead, alliesDown);
        }

        // 动手前心中推演：按双方现状模拟（不真的消耗）；谨慎的人要推演两次都赢才动手
        public bool JudgeAttack(Agent a, Agent b)
        {
            var A = GatherSide(a, b, true); var D = GatherSide(b, a, false);
            int tries = a.Traits.Caution > 0.6f ? 2 : 1;
            for (int i = 0; i < tries; i++)
            {
                var r = Duel.Run(A.Select(c => AgentFighter(c, 0.5f)).ToList(), D.Select(c => AgentFighter(c, 0.15f)).ToList(), RngFunc);
                if (r.Winner != 0) return false;
            }
            return true;
        }

        // 每月用自身灵力给法宝、阵灌注
        public void ChargeArt(Agent a, ArtItem it, float maxFrac = 0.5f)
        {
            if (it.Template == ArtTemplate.None && !a.IsPlayer) return;
            int e = a.Dominant;
            if (it.HasStoredE && (int)it.StoredE != e) { Field.Deposit((int)a.X, (int)a.Y, it.StoredE, it.Stored / ManaToDuel); it.Stored = 0; }   // 换属性：原存的散回天地
            it.StoredE = (Element)e; it.HasStoredE = true;
            float cap = it.Art.CapByElem[e];
            if (it.Stored >= cap) return;
            float amt = Math.Min((cap - it.Stored) / ManaToDuel, a.QiE[e] * maxFrac);
            a.QiE[e] -= amt;
            it.Stored += amt * ManaToDuel;
        }
        void ChargeArts(Agent a)
        {
            foreach (var it in a.Arts) ChargeArt(a, it);
            if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item)) ChargeArt(a, a.Formation.Item);
        }

        // ---------- 实测 ----------
        float DuelGain(Agent a, FighterOpts with, FighterOpts without, int n = 3)
        {
            float g = 0;
            for (int i = 0; i < n; i++)
            {
                var fa = AgentFighter(a, 0.3f, with); var fb = AgentFighter(a, 0.3f, without);
                var r = Duel.Run(new List<Fighter> { fa }, new List<Fighter> { fb }, RngFunc);
                var s = r.States[0];
                g += (r.Winner == 0 ? 1 : -1) + (s.Dealt - s.Taken) / fa.HpMax;
            }
            return g / n;
        }
        ArtItem ChargedClone(Agent a, ArtItem it) { int e = a.Dominant; return new ArtItem { Art = it.Art, Template = it.Template, Stored = it.Art.CapByElem[e], StoredE = (Element)e, HasStoredE = true }; }
        public float ItemValue(Agent a, ArtItem it)
        {
            string key = $"{a.Id}:{a.Realm}";
            if (it.ValKey == key) return it.Val;
            float v = 0;
            if (it.Template == ArtTemplate.Emit || it.Template == ArtTemplate.Force)
                v = DuelGain(a, new FighterOpts { WithItem = ChargedClone(a, it), WithoutItem = it }, new FighterOpts { WithoutItem = it });
            else if (it.Template == ArtTemplate.Formation)
                v = DuelGain(a, new FighterOpts { OverrideFormation = true, Formation = new FormationSite { X = a.X, Y = a.Y, Item = ChargedClone(a, it) }, AtHome = true }, new FighterOpts { OverrideFormation = true });
            it.ValKey = key; it.Val = v;
            return v;
        }
        readonly Dictionary<string, float> _techValCache = new Dictionary<string, float>();
        public float TechValue(Agent a, Tech t)
        {
            string key = $"{a.Id}:{a.Realm}:{t.Id}";
            if (_techValCache.TryGetValue(key, out var v)) return v;
            v = t.Type == TechType.Body
                ? DuelGain(a, new FighterOpts { ForceBody = t.Q }, new FighterOpts { NoBodyTech = true })
                : DuelGain(a, new FighterOpts { ForceAtk = (t.Q, t.Type == TechType.Strike ? (int)t.E : -1, t.Type == TechType.Combo) }, new FighterOpts { NoAtkTech = true });
            if (_techValCache.Count > 20000) _techValCache.Clear();
            _techValCache[key] = v;
            return v;
        }

    }
}
