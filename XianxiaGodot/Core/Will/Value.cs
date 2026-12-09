// 东西值多少：只看能在烂掉前吃进去的那份（边际）。烂按 Comps.Rot 与 Matter.RotF（20 °C）；超出吃得完的部分值≈0
using System;
using System.Collections.Generic;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;

namespace Xianxia.Volition
{
    public struct Lot { public float Kg, Keep; public int Id; }   // 可消化 kg、能放几个月

    public sealed partial class Will
    {
        // 吃得进的成分：人按 Matter.Digestible（糖、脂肉）；动物按物种消化系数
        public float Edible(Comp c)
        {
            if (B.Species < 0) return c == Comp.Sugar || c == Comp.Fat ? 1 : 0;
            var sp = Xianxia.Life.Species.All[B.Species];
            return c == Comp.Fiber ? sp.DigFiber : c == Comp.Sugar ? sp.DigSugar : c == Comp.Fat ? sp.DigFat : 0;
        }
        public float DigOf(Thing t)
        {
            if (B.Species < 0) return t.Digestible;
            float s = 0; for (int c = 1; c <= 3; c++) s += t.C[c] * Edible((Comp)c); return s;
        }
        public float KeepOf(Thing t)
        {
            float f = Matter.RotF(t, 20), rot = 0, all = 0;
            for (int c = 1; c <= 3; c++) { rot += t.C[c] * Math.Min(1, Comps.Rot[c] * f); all += t.C[c]; }
            return all <= 0 || rot <= 0 ? P.MaxKeep : Math.Min(P.MaxKeep, all / rot);
        }
        // 某成分本身能放多久：照 KeepOf，拿 1 kg 该成分当探针（做法记的是「手里有了某成分」，不知含水）
        public float KeepOfComp(Comp c)
        {
            var t = new Thing(); t.C[(int)c] = 1;
            return KeepOf(t);
        }
        public Lot LotOf(Thing t) => new Lot { Kg = DigOf(t), Keep = KeepOf(t), Id = t.Id };
        // 记忆里的一件：找得到按实物（大小看得见），找不到按 1 kg 估
        public Lot LotOf(int id, int looks) { var t = Find(id); return t != null ? LotOf(t) : new Lot { Kg = 0.5f * Edible((Comp)looks), Keep = 1, Id = id }; }

        // 本体感：身上能吃的
        public List<Lot> MyStock() { var l = new List<Lot>(); foreach (var t in Held()) { var x = LotOf(t); if (x.Kg > 0) l.Add(x); } return l; }
        // 记得的某人身上的东西
        public List<Lot> StockOf(int who)
        {
            var l = new List<Lot>();
            foreach (var f in M.With("Holder"))
            {
                if (f.Of != Subject.Thing || !(f.Value is int h) || h != who) continue;
                int looks = M.Get(Subject.Thing, f.Id, "Looks")?.Value is int k ? k : 0;
                var x = LotOf(f.Id, looks); if (x.Kg > 0) l.Add(x);
            }
            return l;
        }

        // 烂掉前吃得进的总量：先吃先烂的（按能放多久排），每月吃 N
        public static float Usable(float n, List<Lot> lots)
        {
            if (lots.Count == 0) return 0;
            var s = lots.ToArray(); Array.Sort(s, (a, b) => a.Keep.CompareTo(b.Keep));
            float eaten = 0;
            foreach (var x in s) eaten += Math.Min(x.Kg, Math.Max(0, n * x.Keep - eaten));
            return eaten;
        }
        // 得失（死亡当量，正 = 好）：before → after；预测期取 max(Horizon, 涉及的东西能放多久)
        public float Gain(Vital v, List<Lot> before, List<Lot> after, float keep)
        {
            float m = Math.Clamp(keep, P.Horizon, P.MaxKeep);
            var vb = v; vb.R += Usable(v.N, before); var va = v; va.R += Usable(v.N, after);
            return Vital.Starve(vb, m) - Vital.Starve(va, m);
        }
        public float GainAdd(Vital v, List<Lot> stock, Lot add) { var a = new List<Lot>(stock) { add }; return Gain(v, stock, a, add.Keep); }
        // 做功的代价：从储备扣，最远看到 MaxKeep
        public float Effort(Vital v, List<Lot> stock, float kg)
        {
            var vb = v; vb.R += Usable(v.N, stock); var va = vb; va.R -= kg;
            return Vital.Starve(va, P.MaxKeep) - Vital.Starve(vb, P.MaxKeep);
        }
    }
}
