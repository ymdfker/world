// 动物的吃：在够得着的范围里啃 prey（饱和捕食）。只由「吃」动作调（动作只经决策排进队列）
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Life;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Verbs
    {
        // 吃 prey：想吃 = Attack × 体重 × D /（1 + Handle × D），D = 范围里能吃的量；各格按量分摊。返回能量
        internal static float Graze(B b, Biota L, int prey)
        {
            if (!b.Alive || b.Species < 0) return 0;
            var sp = Xianxia.Life.Species.All[b.Species]; int cx = (int)b.X, cy = (int)b.Y, r = sp.Range;
            var cells = new List<(int i, float a)>(); float D = 0;
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (!WorldField.InMap(x, y)) continue;
                    int i = WorldField.Idx(x, y); float a = L.Avail(prey, i);
                    if (a > 0) { cells.Add((i, a)); D += a; }
                }
            if (D <= 0) return 0;
            float want = Math.Min(sp.Attack * b.Mass * D / (1 + sp.Handle * D), BodyRules.GutRoom(b)), E = 0;   // 胃满即止，剩下的留在格里
            var q = new float[5];
            foreach (var (i, a) in cells) { float a0 = L.Avail(prey, i); E += L.Consume(prey, i, want * a / D, sp, q); b.Gulped += a0 - L.Avail(prey, i); }
            L.Respired += E; b.Eaten += E;
            BodyRules.Ingest(b, L.F, q);             // 凡兽存不住，散回所在格
            return E;
        }

    }
}
