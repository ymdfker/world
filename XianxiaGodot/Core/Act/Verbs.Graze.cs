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
            if (!b.Alive || !BodyRules.CanEatSolid(b)) return 0;
            var sp = Xianxia.Life.Species.Of(b); int cx = (int)b.X, cy = (int)b.Y, r = sp.Range;
            var cells = new List<(int i, float a)>(); float D = 0;
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (!WorldField.InMap(x, y)) continue;
                    int i = WorldField.Idx(x, y); float a = L.Avail(prey, i);
                    if (a > 0) { cells.Add((i, a)); D += a; }
                }
            if (D <= 0) return 0;
            float want = Math.Min(sp.Attack * BodyRules.IntakeMass(b) * D / (1 + sp.Handle * D), BodyRules.GutRoom(b)), E = 0;   // 胃满即止，剩下的留在格里
            var q = new float[5]; float dig = 0, pro = 0, water = 0;
            if (Biota.Herds(prey))
            {   // 成群小兽是一只只的：按各格的量随机挑一格（由种子定）去抓，整只地抓到吃够；最后一只吃不下的成残骸
                ulong h = Rnd.Hash(L.F.Seed, L.F.Tick, b.Id, cy * 65536 + cx, 13); float rem = want;
                while (rem > 0)
                {
                    float sa = 0; foreach (var (i, _) in cells) sa += L.Avail(prey, i); if (sa <= 0) break;
                    double u = Rnd.U(ref h) * sa; int pick = -1;
                    foreach (var (i, _) in cells) { float av = L.Avail(prey, i); if (av <= 0) continue; pick = i; if (u < av) break; u -= av; }
                    float a0 = L.Avail(prey, pick); dig += L.Consume(prey, pick, rem, sp, q, out var e, out var p, out var wa); E += e; pro += p; water += wa;
                    float ate = a0 - L.Avail(prey, pick) - Biota.Left; if (ate <= 0) break; b.Gulped += ate; rem -= ate;
                }
            }
            else foreach (var (i, a) in cells) { float a0 = L.Avail(prey, i); dig += L.Consume(prey, i, want * a / D, sp, q, out var e, out var p, out var wa); E += e; pro += p; water += wa; b.Gulped += a0 - L.Avail(prey, i); }
            L.Respired += dig; b.Eaten += E; b.EatenPro += pro;   // 化掉的干物当月呼出（同人吃东西，BodyRules.Excrete）
            if (L.F.Water != null && water > 0) { L.F.Water.Sea -= water / 1000; BodyRules.Hydrate(b, water, L.F); }   // 嫩草、猎物带的水（活体的水不另记账，从海来），多的尿回海
            BodyRules.Ingest(b, L.F, q);             // 凡兽存不住，散回所在格
            return E;
        }

    }
}
