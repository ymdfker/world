// 血亲：喂（奶或身上能吃的，同一把尺子：他少缺多少 × 亲缘 对 我少了多少）、哭（发声，值 = 近处血亲给我的把握 × 我得的）
using System;
using System.Collections.Generic;
using Xianxia.Act;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using A = Xianxia.Act.Act;

namespace Xianxia.Volition
{
    public sealed partial class Will
    {
        // 记得的、本月见过在旁人范围内的血亲
        List<(int id, float r)> _near;   // 本回想事时算一次（Prep 清）
        List<(int id, float r)> KinNear(long tick)
        {
            Prep(tick);
            if (_near != null) return _near;
            var l = _near = new List<(int, float)>();
            foreach (var f in M.With("X,Y"))
            {
                if (f.Of != Subject.Body || f.Id == B.Id || f.Tick < tick || !(f.Value is ValueTuple<float, float> q)) continue;
                if (Dist(Mx, My, q.Item1, q.Item2) > Mind.OthersM) continue;
                float r = Relate(f.Id); if (r > 0) l.Add((f.Id, r));
            }
            return l;
        }
        // 近处血亲有在 MaxKeep 内会缺吃的（按我看到的他）
        bool KinShort(long tick)
        {
            foreach (var (k, _) in KinNear(tick)) { var v = Others.Seen(this, k); if (Vital.Starve(v, P.MaxKeep) > 0) return true; }
            return false;
        }
        // 记得她有两岁内的孩子 = 有奶
        bool Nursing(int who)
        {
            foreach (var f in M.With("MotherId"))
                if (f.Value is int m && m == who && (f.Id == B.Id ? B.Age : M.Get(Subject.Body, f.Id, "Age")?.Value is float a ? a : 99) < Xianxia.Life.Species.Of(KindOf(f.Id)).WeanYr) return true;   // 还没断奶（他那一种的断奶年龄）
            return false;
        }
        Lot Milk(float kg)   // 奶当下就喝（算一月内吃得进）；奶里蛋白按我这一种
         => new Lot { Kg = kg, Keep = 1, Pro = Xianxia.Life.Species.Of(B).MilkProt * kg };

        // 喂近处血亲：有奶喂奶；身上能吃的喂他一月需的量
        public List<Plan> Feeds(long tick)
        {
            var ps = new List<Plan>();
            Prep(tick);
            bool milk = BodyRules.Lactating(B, tick) && B.Milked < BodyRules.MilkMax(B);
            List<(Thing t, Lot l)> food = null;
            foreach (var t in Held()) { if (t.Worn) continue; var l = LotOf(t); if (l.Kg > 1e-3f) (food ??= new List<(Thing, Lot)>()).Add((t, l)); }
            if (!milk && food == null) return ps;
            foreach (var (k, r) in KinNear(tick))
            {
                var o = Body(k); if (o == null) continue;
                var his = Others.Seen(this, k); var hs = StockOf(k);
                var pos = PosOf(k);
                if (milk)
                {
                    float kg = Math.Min(BodyRules.MilkMax(B) - B.Milked, his.N);
                    var pl = Near(new Plan { Other = k, Fed = kg }, pos);
                    pl.Add(new A { Verb = Verb.Feed, Other = o, Sec = kg * Verbs.SuckSecPerKg });
                    pl.KinGain = r * GainAdd(his, hs, Milk(kg));
                    pl.Gain = -Effort(_v, _stock, kg);
                    ps.Add(pl);
                }
                if (food == null || his.A < Xianxia.Life.Species.Of(KindOf(k)).SolidYr) continue;   // 还吃不了干的（看得出的年纪、他那一种）
                foreach (var (t, l) in food)
                {
                    float kg = Math.Min(l.Kg, his.N), f = kg / l.Kg;
                    var give = new Lot { Kg = kg, Keep = l.Keep, Pro = l.Pro * f };
                    var after = _stock.FindAll(x => x.Id != t.Id);
                    if (l.Kg - kg > 1e-4f) after.Add(new Lot { Kg = l.Kg - kg, Keep = l.Keep, Pro = l.Pro * (1 - f), Id = l.Id });
                    var pl = Near(new Plan { Other = k, Thing = t, Fed = kg }, pos);
                    pl.Add(new A { Verb = Verb.Feed, Target = t, Other = o, Sec = Verbs.BiteSec(t, t.Mass * f) });
                    pl.KinGain = r * GainAdd(his, hs, give);
                    pl.Gain = Gain(_v, _stock, after, l.Keep);
                    ps.Add(pl);
                }
            }
            return ps;
        }
        Plan Near(Plan p, (float x, float y)? pos)
        {
            if (pos != null && Dist(Mx, My, pos.Value.x, pos.Value.y) > BodyRules.Reach * WorldField.CellMeters) p.Add(Verbs.Walk(B, pos.Value.x / WorldField.CellMeters, pos.Value.y / WorldField.CellMeters));
            return p;
        }

        public const double CrySec = 60;
        // 哭：近处血亲（没有就按同类先验）听见、给我的把握（他平时给人东西的频率；生人先验）× 我得他能给的（有奶 = 奶，否则他身上最好的一件）
        public Plan Cry(long tick)
        {
            Prep(tick);
            if (Cried == tick) return null;   // 这会儿已在哭
            float best = 0;
            foreach (var (k, _) in KinNear(tick))
            {
                float g = 0;
                if (Nursing(k)) { var kb = Body(k); g = GainAdd(_v, _stock, Milk(Math.Min(kb != null ? BodyRules.MilkMax(kb) : _v.N, _v.N))); }
                foreach (var l in StockOf(k)) g = Math.Max(g, GainAdd(_v, _stock, l));
                if (g <= 0) continue;
                best = Math.Max(best, Others.Expect(this, k, Effect.Out, false, false, tick) * g);
            }
            // 近处没记得的血亲：按对同类的印象（婴孩生来有先验，经历照常改；没有这印象就不指望）估「附近有同类听见、肯给一口」
            int key = Mind.KindKey(B.Species);
            if (best <= 0 && M.Of(key) != null)
            {
                float g = GainAdd(_v, _stock, Milk(_v.N));
                float weak = Math.Clamp(1 - Stamina.Fmax(B) / Stamina.F0, 0, 1);   // 我比一个寻常大人弱多少（本体感的力）
                best = weak * M.Predict(key, Effect.Out, false, true) * g;          // 先验记在「我比他弱」的情境，按弱多少连续加权
            }
            if (best <= 0) return null;
            var p = new Plan { Gain = best };
            p.Add(new A { Verb = Verb.Speak, Said = null, Db = 70, Sec = CrySec });
            return p;
        }

        // 跟 who 生个孩子（我这边）：亲缘 ½ × 怀上的把握 × 孩子活得成（看他过得好）对 养他摊到我的（从我储备扣）
        public const float RaiseShare = 0.5f;
        public bool Child(int who, long tick, Plan pl)
        {
            Prep(tick);
            float pc = Conceivable(who, tick); if (pc <= 0) return false;
            pl.KinGain = 0.5f * pc * Esteem.Of(this, who);
            var sp = Xianxia.Life.Species.Of(B);   // 养一窝：初生的基础需要 × 窝数（我这一种）
            pl.Gain = -Effort(_v, _stock, pc * RaiseShare * sp.Litter * BodyRules.BasalMonth(sp, sp.Birth) * P.MaxKeep);
            return true;
        }
        // 怀上的把握：本体感（我）+ 记得的他（同种、性别、年纪、在喂奶的孩子）；一切物种同式，按我这一种的生育数据（发情季见 BodyRules.Fertile）
        float Conceivable(int who, long tick)
        {
            var sp = Xianxia.Life.Species.Of(B);
            if (B.Age < sp.FertileYr || who == B.Id || KindOf(who) != B.Species) return 0;
            if (!(M.Get(Subject.Body, who, "Female")?.Value is bool fem) || fem == B.Female) return 0;
            float age = M.Get(Subject.Body, who, "Age")?.Value is float a ? a : 0;
            if (age < sp.FertileYr) return 0;
            if (B.Female) return BodyRules.Fertile(B, tick) ? sp.ConceiveP : 0;
            int mo = (int)(tick % 12) + 1; if (mo < sp.SeasonFrom || mo > sp.SeasonTo) return 0;   // 不在她那一种的发情季
            return Nursing(who) || age > Others.Seen(this, who).L * sp.ReproEnd ? 0 : sp.ConceiveP;
        }
    }
}
