// 阶段 4a：守恒账与年快照
//   灵气：天地（地上 + 地下）+ 草木 + 身体 + 东西
//   干物：Biota.Balance 的干物账（草木、枯物、东西、腐殖、大兽，扣掉放进来的、光合、呼出）+ 人吞下的干料 − 人流出的血里的蛋白
//   养分：Biota.Balance 的养分账 + 养分系数 ×（人吞下的 − 血里流出的）
//   水：水体 + 东西里的水 − 人缺的水（身体的水 = 常数 − 缺水）− 开局放进来的
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Life;
using Xianxia.Rules;
using B = Xianxia.Body.Body;

namespace Xianxia.Worlds
{
    public sealed partial class World
    {
        public double AddedDry, AddedWater;
        public double[] Ledger0;
        static readonly int[] DryIdx = { 1, 2, 3, 7, 8 };   // 与 Biota.DryTotal 记的成分一致

        public double[] Ledgers()
        {
            double qi = L.QiTotal() + Bs.Qi();
            for (int e = 0; e < 5; e++) { foreach (var v in W.Field[e]) qi += v; foreach (var v in W.Under[e]) qi += v; }
            foreach (var t in W.Matter.All) for (int e = 0; e < 5; e++) qi += t.Qi[e];
            double ate = 0, blood = 0, lack = 0;
            foreach (var b in Bs.All)
            {
                if (b.Species >= 0) continue;
                foreach (int k in DryIdx) ate += b.Ate[k];
                blood += 0.2 * b.BledOut; lack += b.WaterLack;
            }
            var (dry, nut) = L.Balance();
            double water = W.Water.TotalVolume() * 1000 - lack - AddedWater;
            foreach (var t in W.Matter.All) water += t.C[0];
            return new[] { qi, dry + ate - blood - CorpseDry, nut + Biota.NutK * (ate - blood - CorpseDry), water };
        }

        public void Snapshot()
        {
            var s = new Snap { Year = (int)((W.Tick - T0) / 12), Tick = W.Tick };
            var groups = new SortedDictionary<int, (int n, double x, double y)>();
            var food = new Dictionary<int, float>();
            foreach (var t in W.Matter.All) if (t.At == Where.Body && t.Holder != 0) { food.TryGetValue(t.Holder, out var f); food[t.Holder] = f + t.Digestible; }
            foreach (var b in People)
            {
                s.Pop++; int a = (int)b.Age; s.Ages[a < 2 ? 0 : a < 16 ? 1 : a < 40 ? 2 : a < 60 ? 3 : 4]++;
                int g = GroupOf(b.Id); groups.TryGetValue(g, out var gv); groups[g] = (gv.n + 1, gv.x + b.X, gv.y + b.Y);
                if (food.TryGetValue(b.Id, out var f)) s.Food += f;
                foreach (var r in Ms.Of(b).Recipes) { s.Know.TryGetValue(r.Key, out var n); s.Know[r.Key] = n + 1; }
            }
            foreach (var kv in groups) s.Groups.Add((kv.Key, kv.Value.n, (float)(kv.Value.x / kv.Value.n), (float)(kv.Value.y / kv.Value.n)));
            foreach (var b in Bs.All) if (b.Alive && b.Species >= 0) { var nm = Species.All[b.Species].Name; s.Beasts.TryGetValue(nm, out var n); s.Beasts[nm] = n + 1; }
            int n2 = WorldField.GW * WorldField.GH; for (int i = 0; i < n2; i++) s.Ripe += L.Ripe(i);
            long from = W.Tick - 12;
            foreach (var e in H.Events) if (e.Kind == "死" && e.Tick >= from && e.Tick < W.Tick) { s.Deaths.TryGetValue(e.Text, out var n); s.Deaths[e.Text] = n + 1; }
            var led = Ledgers(); for (int k = 0; k < 4; k++) s.Ledger[k] = Ledger0 == null ? 0 : led[k] - Ledger0[k];
            H.Years.Add(s);
        }

        // 一行年报
        public string Summary(Snap s)
        {
            var bt = string.Join(" ", s.Beasts.Select(kv => $"{kv.Key}{kv.Value}"));
            var dt = string.Join(" ", s.Deaths.Select(kv => $"{kv.Key}{kv.Value}"));
            int births = H.Events.Count(e => e.Kind == "生" && e.Tick >= s.Tick - 12 && e.Tick < s.Tick);
            return $"年{s.Year} 人{s.Pop} [{string.Join(",", s.Ages)}] 生{births} 死[{dt}] 粮{s.Food:F0}kg {bt} 实{s.Ripe:F0}kg 做法{s.Know.Count} 账[{string.Join(",", s.Ledger.Select(v => v.ToString("G3")))}]";
        }
    }
}
