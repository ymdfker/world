// 成群小动物远按群、近按个体（统一身体设计 §2）：每片开头，大身体（物种数据 Big：人、鹿、狼、熊）感知范围（该物种的 SeenM）触到的格里，
//   群抽成个体（Biota.Materialize）；成了个体的离开所有感知范围，并回所在格的群（Biota.Merge）。成个体的小动物自己不当「感知者」去抽别的——
//   否则一只兔抽出四邻、四邻再抽，整张图都成个体（按群算的本意落空）。同种子同结果：按格号顺序、按 (月, 片, 格) 定随机。
using System;
using System.Collections.Generic;
using Xianxia.Body;
using Xianxia.Life;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Worlds
{
    public sealed partial class World
    {
        bool[][] _anchor;
        public int Materialized, Merged;   // 诊断：累计抽出、并回的只数
        void HerdSync(int slice)
        {
            if (L?.Herd == null) return;
            int GW = WorldField.GW, GH = WorldField.GH, n = GW * GH;
            _anchor ??= new bool[Biota.NS][];
            for (int s = 0; s < Biota.NS; s++)
            {
                if (!Biota.Herds(s)) continue;
                var an = _anchor[s] ??= new bool[n]; Array.Clear(an, 0, n);
                int r = (int)(Species.All[s].SeenM / WorldField.CellMeters);
                foreach (var b in Bs.All)
                {
                    if (!b.Alive || !Species.Of(b).Big) continue;
                    int cx = Math.Clamp((int)b.X, 0, GW - 1), cy = Math.Clamp((int)b.Y, 0, GH - 1);
                    for (int y = Math.Max(0, cy - r); y <= Math.Min(GH - 1, cy + r); y++) for (int x = Math.Max(0, cx - r); x <= Math.Min(GW - 1, cx + r); x++) an[y * GW + x] = true;
                }
                // 并回：离开感知的
                var gone = new List<B>();
                foreach (var b in Bs.All) if (b.Alive && b.Species == s && !an[b.Cell]) gone.Add(b);
                foreach (var b in gone) { Drop(b); L.Merge(b); _dead.Add(b.Id); Merged++; }
                // 抽出：感知到的格里整只的
                var rng = new Random(unchecked((int)(W.Tick * 7919 + slice * 104729 + s * 31)));
                for (int i = 0; i < n; i++) if (an[i] && L.HerdAt(s, i) != null) Materialized += L.Materialize(s, i, rng).Count;
                var ind = L.Indiv[s]; ind.Clear();
                foreach (var b in Bs.All) if (b.Alive && b.Species == s) { ind.TryGetValue(b.Cell, out int k); ind[b.Cell] = k + 1; }
            }
        }
    }
}
