// 他过得多好：只看我记得、看得到的五样（身体、血脉、寿元、能耐、别人对他），按我自己的权重合成。看不见他心里的权重
using System;
using Xianxia.Act;
using Xianxia.Cognition;
using Xianxia.Sense;

namespace Xianxia.Volition
{
    public static class Esteem
    {
        static float Sat(float x) => x <= 0 ? 0 : x / (1 + x);
        public static float Of(Will me, int who)
        {
            if (who == 0 || who == me.B.Id) return 1;
            var M = me.M; var v = Others.Seen(me, who);
            float hurt = M.Get(Subject.Body, who, "XueHurt")?.Value is float h ? Math.Min(1, h) : 0;
            float body = Sat(v.F / Math.Max(1, Stamina.Fmax(me.B))) * (1 - hurt);                 // 身体：壮不壮、有无伤
            int kids = 0;
            foreach (var p in new[] { "MotherId", "FatherId" }) foreach (var f in M.With(p)) if (f.Value is int x && x == who) kids++;
            float kin = Sat(kids / 2f);                                                            // 血脉：记得的孩子
            float old = v.L > 0 ? Math.Min(1, v.A / v.L) * body : 0;                              // 寿元：老而硬朗
            float kg = 0; foreach (var l in me.StockOf(who)) kg += l.Kg;
            float able = (Sat(kg / Math.Max(1e-3f, v.N)) + Sat(M.Shown(who) / 3)) / 2;            // 能耐：见他持有的、见他做成的
            float got = 0; var i = M.Of(who); if (i != null) foreach (var d in i.Did[(int)Effect.In]) got += d;
            float treat = Sat(got / 2);                                                            // 别人对他：东西往他那流（争时让他也是）
            var W = me.P.Wt; float[] s = { (body + able) / 2, kin, old, (able + treat) / 2 };
            float a = 0, z = 0; for (int k = 0; k < 4; k++) { a += W[k] * s[k]; z += W[k]; }
            return z <= 0 ? 0 : a / z;
        }
    }
}
