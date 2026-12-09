// 东西值多少：只看能在烂掉前吃进去的那份（边际）。烂按 Comps.Rot 与 Matter.RotF（20 °C）；超出吃得完的部分值≈0
using System;
using System.Collections.Generic;
using Xianxia.Cognition;
using Xianxia.Rules;
using Xianxia.Sense;
using Xianxia.Body;

namespace Xianxia.Volition
{
    public struct Lot { public float Kg, Keep, Pro; public int Id; }   // 总能 kg（含蛋白）、能放几个月、可消化蛋白 kg
    public struct Use { public float E, P; }                         // 吃得进的能、蛋白

    public sealed partial class Will
    {
        // 吃得进的成分：人按 Matter.Digestible（糖、脂肉）；动物按物种消化系数
        public float Edible(Comp c)
        {
            if (B.Species < 0 && B.Age < 2) return 0;   // 两岁内吃不了干食（身体如此），只吃奶
            if (B.Species < 0) return c == Comp.Sugar || c == Comp.Protein ? 1 : c == Comp.Fat ? Comps.FatK : 0;
            var sp = Xianxia.Life.Species.All[B.Species];
            return c == Comp.Fiber ? sp.DigFiber : c == Comp.Sugar ? sp.DigSugar : c == Comp.Fat ? sp.DigFat : c == Comp.Protein ? sp.DigProtein : 0;
        }
        public float DigOf(Thing t)
        {
            if (B.Species < 0) return B.Age < 2 ? 0 : t.Digestible;
            float s = 0; foreach (int c in Comps.Organic) s += t.C[c] * Edible((Comp)c); return s;
        }
        // 能放几个月：有机物加权日速率的倒数（e 倍衰减的时间）
        public static float KeepOfThing(Thing t, float maxKeep = 6, float ta = 20)
        {
            float f = Matter.RotF(t, ta), k = 0, all = 0;
            foreach (int c in Comps.Organic) { k += t.C[c] * Comps.Rot[c] * f; all += t.C[c]; }
            return all <= 0 || k <= 0 ? maxKeep : Math.Min(maxKeep, all / (k * 30));
        }
        public float KeepOf(Thing t) => KeepOfThing(t, P.MaxKeep);
        // 某成分本身能放多久：照 KeepOf，拿 1 kg 该成分当探针（做法记的是「手里有了某成分」，不知含水）
        public float KeepOfComp(Comp c)
        {
            var t = new Thing(); t.C[(int)c] = 1;
            return KeepOf(t);
        }
        // 做法得来的能放多久：见过坏就按见过的；否则取「亲历放了这么久还没坏」与按到手含水、放处温度的探针估之大（不知含水按成分本身）
        public float KeepOfRecipe(Recipe r, Comp c)
        {
            if (r.Spoil >= 0) return Math.Min(P.MaxKeep, r.Spoil);
            float est;
            if (r.Wet < 0) est = KeepOfComp(c);
            else { var t = new Thing(); t.C[(int)c] = 1; t.C[(int)Comp.Water] = r.Wet / Math.Max(1e-3f, 1 - r.Wet); est = KeepOfThing(t, P.MaxKeep, float.IsNaN(r.Store) ? 20 : r.Store); }
            return Math.Min(P.MaxKeep, Math.Max(r.Kept, est));
        }
        public float ProOf(Thing t) => B.Species < 0 ? t.Protein : 0;   // 动物本组不记蛋白
        public Lot LotOf(Thing t) => new Lot { Kg = DigOf(t), Keep = KeepOf(t), Pro = ProOf(t), Id = t.Id };
        // 记忆里的一件：找得到按实物（大小看得见），找不到按 1 kg 估
        public Lot LotOf(int id, int looks) { var t = Find(id); return t != null ? LotOf(t) : new Lot { Kg = 0.5f * Edible((Comp)looks), Keep = 1, Pro = B.Species < 0 && looks == (int)Comp.Protein ? 0.5f : 0, Id = id }; }

        // 本体感：身上能吃的
        public List<Lot> MyStock() { var l = new List<Lot>(); foreach (var t in Held()) { if (t.Worn) continue; var x = LotOf(t); if (x.Kg > 0) l.Add(x); } return l; }
        // 记得的某人身上的东西
        public List<Lot> StockOf(int who)
        {
            if (_stocks == null || _stocksAt != _prep)
            {   // 一遍扫完「谁拿着什么」：每回想事（Prep）扫一次；想事之间沿用
                _stocks = new Dictionary<int, List<Lot>>(); _stocksAt = _prep;
                foreach (var f in M.With("Holder"))
                {
                    if (f.Of != Subject.Thing || !(f.Value is int h) || h == 0) continue;
                    int looks = M.Get(Subject.Thing, f.Id, "Looks")?.Value is int k ? k : 0;
                    var x = LotOf(f.Id, looks); if (x.Kg <= 0) continue;
                    if (!_stocks.TryGetValue(h, out var l)) _stocks[h] = l = new List<Lot>(); l.Add(x);
                }
            }
            return _stocks.TryGetValue(who, out var r) ? new List<Lot>(r) : new List<Lot>();
        }
        // 我看到的他（Others.See）：每回想事（Prep）算一次；想事之间（看人学时估他过得多好）沿用
        internal Vital SeenOf(int who)
        {
            if (_seenV == null || _seenVAt != _prep) { _seenV = new Dictionary<int, Vital>(); _seenVAt = _prep; }
            if (!_seenV.TryGetValue(who, out var v)) _seenV[who] = v = Others.See(this, who);
            return v;
        }
        Dictionary<int, Vital> _seenV; int _seenVAt = -1;
        Dictionary<int, List<Lot>> _stocks; int _stocksAt = -1, _prep;

        // 预测期 m 内、烂掉前吃得进的：先吃先烂的（按能放多久排），每月吃 N；人的蛋白折能截到 ProtEnergyMax·N·m
        public static Use Usable(Vital v, List<Lot> lots, float m)
        {
            if (lots.Count == 0) return default;
            var s = lots.ToArray(); Array.Sort(s, (a, b) => a.Keep.CompareTo(b.Keep));
            float e = 0, pro = 0, np = 0;
            foreach (var x in s)
            {
                float take = Math.Min(x.Kg, Math.Max(0, v.N * Math.Min(x.Keep, m) - e)), f = x.Kg > 0 ? take / x.Kg : 0;
                e += take; pro += x.Pro * f; np += (x.Kg - x.Pro) * f;
            }
            float cap = v.Pn > 0 ? BodyRules.ProtEnergyMax * v.N * m : float.MaxValue;
            return new Use { E = np + Math.Min(e - np, cap), P = pro };
        }
        static float Hunger(Vital v, float m) => Vital.Starve(v, m) + Vital.ProtLack(v, m);
        // 得失（死亡当量，正 = 好）：before → after；预测期取 max(Horizon, 涉及的东西能放多久)
        public float Gain(Vital v, List<Lot> before, List<Lot> after, float keep)
        {
            float m = Math.Clamp(keep, P.Horizon, P.MaxKeep);
            var ub = Usable(v, before, m); var ua = Usable(v, after, m);
            var vb = v; vb.R += ub.E; vb.Pr += ub.P; var va = v; va.R += ua.E; va.Pr += ua.P;
            return Hunger(vb, m) - Hunger(va, m);
        }
        public float GainAdd(Vital v, List<Lot> stock, Lot add) { var a = new List<Lot>(stock) { add }; return Gain(v, stock, a, add.Keep); }
        // 做功的代价：从储备扣，最远看到 MaxKeep
        public float Effort(Vital v, List<Lot> stock, float kg)
        {
            var vb = v; vb.R += Usable(v, stock, P.MaxKeep).E; var va = vb; va.R -= kg;
            return Vital.Starve(va, P.MaxKeep) - Vital.Starve(vb, P.MaxKeep);
        }
    }
}
