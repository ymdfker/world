// 世界模拟 · 灵物：万物沾染灵气（设计稿第 3 节）
//   东西所含灵气趋向平衡含量 = 浓缩倍数 S × 属性亲和 × 所在格该属性浓度 × 质量；少了从场里吸，多了散回场里，每月走差额的 k 倍。
//   灵气越浓的地方沾染得越快、越多，所以灵脉附近灵物多；离开灵气浓处，灵物慢慢减效。总量守恒。
//   「灵物」只是叫法：物理上就是「东西 + 含有多少灵气（按属性分）」。丹药、法宝、玉简不参与。
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float HerbS = 3, HerbK = 0.04f;    // 草木（每份）
        public const float FoodS = 0.02f, FoodK = 0.02f; // 谷果（每斤）
        public const float OreS = 2, OreK = 0.01f;       // 矿（每份）
        public static readonly float[] AllAff = { 1, 1, 1, 1, 1 };

        public void Soak(int x, int y, float[] q, float[] aff, float mass, float S, float k)
        {
            if (!WorldField.InMap(x, y)) return;
            int i = WorldField.Idx(x, y); var F = Field.Field;   // 与 Field.At / Absorb / Deposit 同一算式，只省去逐次的越界检查
            for (int e = 0; e < 5; e++)
            {
                var f = F[e];
                float d = (S * aff[e] * f[i] * mass - q[e]) * k;
                if (d > 0) { float got = Math.Min(f[i], d); f[i] -= got; q[e] += got; }
                else if (d < 0) { f[i] += -d; q[e] += d; }
            }
        }

        // 药种的属性亲和 = 药种表里的灵气配比按最大值归一；矿料用炼器表里的 Aff
        static readonly Dictionary<string, float[]> _herbAff = new Dictionary<string, float[]>();
        public static float[] HerbAff(string sp)
        {
            if (_herbAff.TryGetValue(sp, out var a)) return a;
            var q = Rules.Herbs.Get(sp).Q; float m = q.Max();
            a = q.Select(v => m > 0 ? v / m : 0).ToArray();
            _herbAff[sp] = a;
            return a;
        }
        public static float[] OreAff(string matId) => Materials.Get(matId).Aff;

        void SoakHerb(int x, int y, HerbItem h) => Soak(x, y, h.Q, HerbAff(h.Sp), h.M, HerbS, HerbK);
        void SoakOre(int x, int y, string mat, int n, float[] q) => Soak(x, y, q, OreAff(mat), n, OreS, OreK);

        // 每月：野生草木、地上矿点、人身上带的草木和矿料、食物、地上的东西
        int ChunkStepsAt(int x, int y) => WorldField.InMap(x, y) ? Field.ChunkSteps(WorldField.ChunkOf(x, y)) : 1;
        void SoakHerbs(HerbItem[] hs) { foreach (var h in hs) for (int k = ChunkStepsAt(h.X, h.Y); k > 0; k--) SoakHerb(h.X, h.Y, h); }
        // 3D 层把长在地上的灵药的沾染提前放到后台线程（紧跟天地、野食之后；名单在主线程先拍下）
        bool _herbsAhead;
        public void StepHerbsAhead(HerbItem[] snapshot) { SoakHerbs(snapshot); _herbsAhead = true; }
        public void StepSpirit()
        {
            // 远处粗算：没人的区块每 CoarseEvery 个月补算攒下的几步
            if (_herbsAhead) _herbsAhead = false; else SoakHerbs(Herbs.ToArray());
            foreach (var o in Ores) for (int k = ChunkStepsAt(o.X, o.Y); k > 0; k--) SoakOre(o.X, o.Y, o.MatId, o.N, o.Q);
            foreach (var a in Agents)
            {
                if (!a.Alive) continue;
                int cx = (int)a.X, cy = (int)a.Y;
                foreach (var h in a.Bag) SoakHerb(cx, cy, h);
                foreach (var o in a.Ores) SoakOre(cx, cy, o.Id, o.N, o.Q);
            }
        }

        // 万物所含的灵气（守恒核算用）：草木、矿、人身上的丹药与法宝（食物、地上的东西见任务 8、11）
        public double ThingsQi()
        {
            double t = 0;
            foreach (var h in Herbs) t += h.P;
            foreach (var o in Ores) t += o.Q.Sum();
            foreach (var a in Agents)
            {
                foreach (var h in a.Bag) t += h.P;
                foreach (var o in a.Ores) t += o.Q.Sum();
                foreach (var f in a.Foods) t += f.Q.Sum();
                foreach (var p in a.Pills) t += p.Total;
                foreach (var it in a.Arts) t += it.Stored / ManaToDuel;
                if (a.Formation?.Item != null && !a.Arts.Contains(a.Formation.Item)) t += a.Formation.Item.Stored / ManaToDuel;
            }
            for (int k = 0; k < 3; k++) if (WildQ[k] != null) foreach (var v in WildQ[k]) t += v;
            foreach (var c in Crops) t += c.Q.Sum();
            foreach (var g in Ground)
                t += g.Thing switch
                {
                    HerbItem h => h.P, OreStack o => o.Q.Sum(), Pill p => p.Total, Food f => f.Q.Sum(),
                    ArtItem it => it.Stored / ManaToDuel, _ => 0,
                };
            return t;
        }
    }
}
