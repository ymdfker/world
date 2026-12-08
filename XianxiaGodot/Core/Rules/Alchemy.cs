// 炼丹：规则核心（与网页原型 alchemy-core.js 同一套）
// 只定：草药属性 + 炉中的基本物理/五行规则 + 收丹与服丹规则。不定任何丹方。
//   1. 化药：炉温超过草药的化开温度，草药按温差释放灵气与杂质；寒性药化开时吸热，热性药放热
//   2. 焦糊：炉温超过草药的焦糊温度，药中尚未释放的灵气焦化为杂质
//   3. 炉中五行：相生（需火候）A 逐渐转化为 B；相克 1:2 湮灭并剧烈放热
//   4. 淬炼：炉温高于 450 时杂质被缓慢烧去；温度越高灵气逸散越快
//   5. 神识：散在炉中的灵气需神识约束；越多越杂负荷越大；超载则外逸
//   6. 炸炉：炉温超过 900 即炸炉
//   7. 收丹：炉温须在 200–600 之间；丹的一切属性由此刻炉中所剩决定
//   8. 服丹：每属性只吸得进自己吸纳效率那一份；杂质成丹毒；寒热过度伤经脉（火窍多耐热、水窍多耐寒）
// 纯 C#，不依赖 Unity。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed class Herb
    {
        public string Id, Name;
        public float[] Q;      // 每份所含 [金,木,水,火,土] 灵气
        public float Imp;      // 杂质
        public float Temp;     // 药性：-1 极寒 … +1 极热
        public float Melt, Burn;
        public float QTotal => Q.Sum();
        public Element Main { get { int b = 0; for (int e = 1; e < 5; e++) if (Q[e] > Q[b]) b = e; return (Element)b; } }
    }

    public static class Herbs
    {
        public static readonly Herb[] All =
        {
            H("qingling", "青灵草", new float[] { 0, 10, 0, 0, 0 }, 3, 0, 150, 600),
            H("chiyan", "赤焰花", new float[] { 0, 0, 0, 10, 0 }, 2, 0.6f, 250, 750),
            H("hantan", "寒潭莲", new float[] { 0, 0, 10, 0, 0 }, 2, -0.6f, 120, 500),
            H("jinxian", "金线藤", new float[] { 10, 0, 0, 0, 0 }, 4, 0, 400, 850),
            H("huangjing", "黄精根", new float[] { 0, 0, 0, 0, 10 }, 5, 0.1f, 300, 800),
            H("xueshen", "雪参", new float[] { 0, 3, 14, 0, 0 }, 3, -1, 100, 450),
            H("huolong", "火龙果", new float[] { 0, 2, 0, 16, 0 }, 4, 1, 200, 650),
            H("zizhi", "紫芝", new float[] { 0, 8, 6, 0, 0 }, 2, -0.1f, 180, 550),
            H("tiegu", "铁骨草", new float[] { 8, 0, 0, 0, 6 }, 6, 0.1f, 380, 820),
            H("yuehua", "月华露", new float[] { 0, 0, 8, 0, 0 }, 0.5f, -0.3f, 60, 400),
            H("xueteng", "血藤", new float[] { 0, 7, 0, 7, 0 }, 8, 0.4f, 220, 700),
            H("dilong", "地龙根", new float[] { 2, 0, 0, 0, 12 }, 3, 0, 320, 900),
        };
        static Herb H(string id, string name, float[] q, float imp, float temp, float melt, float burn)
            => new Herb { Id = id, Name = name, Q = q, Imp = imp, Temp = temp, Melt = melt, Burn = burn };
        static Dictionary<string, Herb> _byId;
        public static Herb Get(string id) { _byId ??= All.ToDictionary(h => h.Id); return _byId[id]; }
    }

    public sealed class Pill
    {
        public int Count;
        public float[] Q = new float[5];
        public float Imp, Temp;
        public float Total => Q.Sum();
        public float Purity => Total / (Total + Imp);
        public Element Main { get { int b = 0; for (int e = 1; e < 5; e++) if (Q[e] > Q[b]) b = e; return (Element)b; } }
        public int Second
        {
            get
            {
                var order = Enumerable.Range(0, 5).OrderByDescending(e => Q[e]).ToArray();
                return Q[order[1]] >= Total * 0.25f ? order[1] : -1;
            }
        }
        public string Grade => Purity >= 0.9f ? "极纯" : Purity >= 0.75f ? "纯" : Purity >= 0.5f ? "杂" : "浊";
        public string Heat => Temp > 0.45f ? "燥热" : Temp > 0.15f ? "温" : Temp < -0.45f ? "阴寒" : Temp < -0.15f ? "凉" : "平";
        public string Kind => WuXing.Names[(int)Main] + (Second >= 0 ? WuXing.Names[Second] : "") + "·" + Grade + "·" + Heat;
    }

    public struct PillEffect { public float Gained, Toxin, Harm, Net; }

    public sealed class Furnace
    {
        // 常数
        public const float Ambient = 20, HeatGain = 1.25f, HeatLoss = 0.05f, TMax = 900;
        public const float DissolveK = 0.0003f, DissolveMax = 0.2f, TempHeat = 60, CharK = 0.0005f;
        public const float ShengK = 0.05f, ShengLoss = 0.05f, KeK = 0.08f, KeHeat = 15, KeImp = 0.5f;
        public const float RefineT = 450, RefineK = 0.0004f, LeakBase = 0.004f, LeakHotT = 600;
        public const float CondenseTMin = 200, CondenseTMax = 600, CondenseKeep = 0.9f, PillSize = 25;

        public float T = Ambient, Fire, Time, Shenshi;
        public readonly float[] Pool = new float[5];
        public float Imp, HeatSig, QiReleased, Load;
        public bool Exploded, Done, Overload;
        public readonly List<(string id, float left)> Herbs = new List<(string, float)>();
        // 统计
        public readonly float[] ShengDone = new float[5], KeDone = new float[5];
        public float Charred, Refined, Leaked;

        public Furnace(float shenshi = 100) { Shenshi = shenshi; }
        public float PoolTotal => Pool.Sum();

        public void AddHerb(string id, int n = 1)
        {
            if (Exploded || Done) return;
            for (int i = 0; i < n; i++) Herbs.Add((id, 1f));
        }

        public void Step(float dt)
        {
            if (Exploded || Done) return;
            Time += dt;
            T += (Fire * HeatGain - HeatLoss * (T - Ambient)) * dt;

            // 1-2. 化药与焦糊
            for (int i = 0; i < Herbs.Count; i++)
            {
                var (id, left) = Herbs[i];
                if (left <= 0) continue;
                var H = Rules.Herbs.Get(id);
                if (T > H.Melt)
                {
                    float r = Math.Min(left, Math.Min(DissolveMax, DissolveK * (T - H.Melt)) * dt);
                    left -= r;
                    float qsum = 0;
                    for (int e = 0; e < 5; e++) { Pool[e] += H.Q[e] * r; qsum += H.Q[e] * r; }
                    Imp += H.Imp * r;
                    T += H.Temp * TempHeat * r;
                    HeatSig += H.Temp * qsum;
                    QiReleased += qsum;
                }
                if (T > H.Burn && left > 0)
                {
                    float c = Math.Min(left, CharK * (T - H.Burn) * dt);
                    left -= c;
                    float lost = H.QTotal * c;
                    Imp += lost + H.Imp * c;
                    Charred += lost;
                }
                Herbs[i] = (id, left);
            }
            Herbs.RemoveAll(h => h.left <= 1e-4f);

            // 3. 炉中五行
            if (PoolTotal > 0.01f)
            {
                float fT = Math.Max(0, Math.Min(1.5f, (T - 200) / 300));
                for (int a = 0; a < 5; a++)
                {
                    int b = (int)WuXing.Generates((Element)a);
                    if (Pool[a] <= 0 || Pool[b] <= 0) continue;
                    float d = Math.Min(Pool[a], ShengK * Pool[a] * (Pool[b] / (Pool[b] + 5)) * fT * dt);
                    Pool[a] -= d; Pool[b] += d * (1 - ShengLoss); ShengDone[a] += d;
                }
                for (int a = 0; a < 5; a++)
                {
                    int b = (int)WuXing.Overcomes((Element)a);
                    if (Pool[a] <= 0 || Pool[b] <= 0) continue;
                    float d = KeK * (Pool[a] * Pool[b]) / Math.Max(1, PoolTotal) * (0.5f + T / 600) * dt;
                    d = Math.Min(d, Math.Min(Pool[a], Pool[b] / 2));
                    Pool[a] -= d; Pool[b] -= 2 * d; T += d * KeHeat; Imp += d * KeImp; KeDone[a] += d;
                }
            }

            // 4. 淬炼
            if (T > RefineT && Imp > 0)
            {
                float r = Math.Min(Imp, Imp * RefineK * (T - RefineT) * dt);
                Imp -= r; Refined += r;
            }

            // 5. 神识约束与逸散
            int kinds = Pool.Count(x => x > 0.5f);
            Load = PoolTotal * 0.5f * (1 + 0.3f * Math.Max(0, kinds - 1));
            Overload = Load > Shenshi;
            float leak = LeakBase * (1 + Math.Max(0, T - LeakHotT) / 200);
            if (Overload) leak += 0.1f * (Load - Shenshi) / Load;
            for (int e = 0; e < 5; e++) { float l = Pool[e] * Math.Min(1, leak * dt); Pool[e] -= l; Leaked += l; }

            // 6. 炸炉
            if (T > TMax) Exploded = true;
        }

        // 7. 收丹：成功返回丹，否则返回 null 并给出原因
        public Pill Condense(out string reason)
        {
            reason = null;
            if (Exploded || Done) { reason = "炉已毁或已收丹"; return null; }
            if (T < CondenseTMin) { reason = $"炉温 {T:F0}° 太低，灵气凝不住（需 {CondenseTMin}–{CondenseTMax}°）"; return null; }
            if (T > CondenseTMax) { reason = $"炉温 {T:F0}° 太高，灵气躁动收不拢（需 {CondenseTMin}–{CondenseTMax}°）"; return null; }
            if (PoolTotal < 5) { reason = "炉中灵气太少，不足以成丹"; return null; }
            Done = true;
            float keep = CondenseKeep * (Overload ? Shenshi / Load : 1);
            var q = Pool.Select(x => x * keep).ToArray();
            float qt = q.Sum();
            int n = Math.Max(1, (int)Math.Floor(qt / PillSize));
            float residue = 0;
            foreach (var (id, left) in Herbs) { var H = Rules.Herbs.Get(id); residue += (H.QTotal * 0.5f + H.Imp) * left; }
            var pill = new Pill { Count = n, Imp = (Imp + residue) / n, Temp = QiReleased > 0 ? Math.Max(-1, Math.Min(1, HeatSig / QiReleased)) : 0 };
            for (int e = 0; e < 5; e++) pill.Q[e] = q[e] / n;
            return pill;
        }

        // 8. 服丹
        public static PillEffect Take(Pill pill, LingGen lg)
        {
            float gained = 0;
            for (int e = 0; e < 5; e++)
            {
                float v = lg.Efficiency((Element)e);   // 只吸得进自己吸纳效率那一份
                gained += pill.Q[e] * v;
            }
            float tolHot = 0.3f + lg.Counts[3] / 36f * 0.9f, tolCold = 0.3f + lg.Counts[2] / 36f * 0.9f;
            float over = pill.Temp > 0 ? Math.Max(0, pill.Temp - tolHot) : Math.Max(0, -pill.Temp - tolCold);
            float harm = over * pill.Total * 0.8f;
            return new PillEffect { Gained = gained, Toxin = pill.Imp, Harm = harm, Net = gained - pill.Imp - harm };
        }
    }
}
