// 炼器：规则核心（与网页原型 forge-core.js 同一套）
// 只定：材料属性 + 熔炼/存灵/烙印的基本规则。不定任何法宝种类。
//   1. 材料：密度、灵容、灵导（0–1）、五行亲和、熔点
//   2. 熔炼：属性按质量加权；亲和相克 → 灵容下降（变脆）；相生 → 灵导上升；熔点相差 700° 以上不能同炉
//   3. 存灵：亲和属性存得多，被器物亲和所克的属性存得少
//   4. 神识烙印：推力纹（沿器物自身方向施力）、释放纹（把所存灵力凝成气团/剑气放出）；
//      触发：常驻 / 按键催动 / 定时 / 离手；运转消耗器物自存灵力，不占神识
//   5. 纹路越复杂越需灵导好、体积大的材料；刻纹消耗炼器者神识，神识不足则纹路品质差
// 纯 C#，不依赖 Unity。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed class ForgeMaterial
    {
        public string Id, Name;
        public float Density, Cap, Conduct, Melt;
        public float[] Aff;   // [金,木,水,火,土]
    }

    public static class Materials
    {
        public static readonly ForgeMaterial[] All =
        {
            M("fantie", "凡铁", 7.8f, 0.5f, 0.3f, new[] { 0.2f, 0, 0, 0, 0 }, 1500),
            M("jinggang", "精钢", 7.8f, 0.8f, 0.4f, new[] { 0.4f, 0, 0, 0, 0 }, 1600),
            M("hantie", "寒铁", 8.5f, 1.2f, 0.5f, new[] { 0.2f, 0, 0.8f, 0, 0 }, 1700),
            M("chitong", "赤铜", 8.9f, 1.0f, 0.7f, new[] { 0, 0, 0, 0.8f, 0 }, 1100),
            M("jinjing", "金精", 9.5f, 2.0f, 0.6f, new[] { 1f, 0, 0, 0, 0 }, 1900),
            M("qingmu", "青灵木", 0.8f, 1.5f, 0.5f, new[] { 0, 0.9f, 0, 0, 0 }, 600),
            M("leijimu", "雷击木", 0.9f, 1.0f, 0.95f, new[] { 0, 0.6f, 0, 0.3f, 0 }, 650),
            M("lingyu", "灵玉", 3.0f, 3.0f, 0.4f, new[] { 0, 0, 0, 0, 0.8f }, 1400),
            M("xuangui", "玄龟甲", 2.5f, 1.2f, 0.3f, new[] { 0, 0, 0.7f, 0, 0.3f }, 1300),
            M("huojing", "火晶", 2.6f, 2.5f, 0.6f, new[] { 0, 0, 0, 1f, 0 }, 1200),
        };
        static ForgeMaterial M(string id, string name, float d, float cap, float cond, float[] aff, float melt)
            => new ForgeMaterial { Id = id, Name = name, Density = d, Cap = cap, Conduct = cond, Aff = aff, Melt = melt };
        static Dictionary<string, ForgeMaterial> _byId;
        public static ForgeMaterial Get(string id) { _byId ??= All.ToDictionary(m => m.Id); return _byId[id]; }
    }

    public enum ShapeKind { Rod, Disc, Plate, Block }   // 长条（剑/棍/针）、圆盘（环/轮/盾）、薄板（符/牌/舟）、方墩（底座/镇物）
    public enum InsKind { Force, Emit }
    public enum InsTrigger { Key, Always, Pulse, Free }

    public sealed class Inscription
    {
        public InsKind Kind;
        public float Px, Py, Pz;      // 器物局部坐标（米；x 向前＝剑尖方向）
        public float DirX = 1, DirY, DirZ; // 器物局部方向
        public float Flow = 10;       // 推力纹：灵力/秒
        public float Amount = 8;      // 释放纹：每次放出的灵力
        public bool Blade;            // 释放纹：剑气（否则气团）
        public InsTrigger Trigger = InsTrigger.Key;
        public float Period = 1f;     // 定时（秒）
    }

    public sealed class Alloy
    {
        public float Vol, Mass, Cap, Conduct;
        public float[] Aff = new float[5];
        public List<string> Notes = new List<string>();
    }

    public sealed class Artifact
    {
        public string Name;
        public ShapeKind Shape;
        public List<(string id, int n)> Parts;
        public Alloy Alloy;
        public List<Inscription> Ins;
        public float Complexity, MaxComplexity, Quality, ShenshiCost;
        public float[] CapByElem = new float[5];
        // 尺寸（米）
        public float Length, Radius;
        // 运行时
        public float Stored; public Element StoredE;
    }

    public static class ForgeRules
    {
        public const float MeltGap = 700;

        public static Alloy Smelt(IEnumerable<(string id, int n)> parts, out string reason)
        {
            reason = null;
            var ps = parts.Where(p => p.n > 0).ToList();
            if (ps.Count == 0) { reason = "没有放入材料"; return null; }
            float lo = ps.Min(p => Materials.Get(p.id).Melt), hi = ps.Max(p => Materials.Get(p.id).Melt);
            if (ps.Count > 1 && hi - lo > MeltGap)
            {
                var burnt = ps.Where(p => Materials.Get(p.id).Melt < hi - MeltGap).Select(p => Materials.Get(p.id).Name);
                reason = $"熔点相差太大：{string.Join("、", burnt)}在 {hi}° 的熔炉中焚毁";
                return null;
            }
            var a = new Alloy();
            foreach (var (id, n) in ps)
            {
                var m = Materials.Get(id);
                float pm = m.Density * n;
                a.Vol += n; a.Mass += pm; a.Cap += m.Cap * n * 10; a.Conduct += m.Conduct * pm;
                for (int e = 0; e < 5; e++) a.Aff[e] += m.Aff[e] * pm;
            }
            a.Conduct /= a.Mass;
            for (int e = 0; e < 5; e++) a.Aff[e] /= a.Mass;
            for (int x = 0; x < 5; x++)
            {
                int k = (int)WuXing.Overcomes((Element)x), s = (int)WuXing.Generates((Element)x);
                float ke = Math.Min(a.Aff[x], a.Aff[k]);
                if (ke > 0.05f) { a.Cap *= 1 - 0.6f * ke; a.Notes.Add($"{WuXing.Names[x]}克{WuXing.Names[k]}：器质发脆，灵容 −{Math.Round(60 * ke)}%"); }
                float sh = Math.Min(a.Aff[x], a.Aff[s]);
                if (sh > 0.05f) { a.Conduct = Math.Min(0.99f, a.Conduct + 0.3f * sh); a.Notes.Add($"{WuXing.Names[x]}生{WuXing.Names[s]}：灵力流转顺畅，灵导 +{0.3f * sh:F2}"); }
            }
            return a;
        }

        public static float CapFor(Alloy a, Element e)
        {
            float f = 1 + 0.5f * a.Aff[(int)e];
            for (int x = 0; x < 5; x++) if ((int)WuXing.Overcomes((Element)x) == (int)e) f -= 0.6f * a.Aff[x];
            return a.Cap * Math.Max(0.2f, f);
        }

        // 尺寸：与原型同比例（原型 1 单位 = 2.5 厘米；剑长 = 8 + 4.5 × 体积）
        public static void Geometry(ShapeKind shape, float vol, out float length, out float radius)
        {
            const float U = 0.025f;
            switch (shape)
            {
                case ShapeKind.Rod: length = (8 + 4.5f * vol) * 2 * U; radius = 2 * U; break;
                case ShapeKind.Disc: length = 0; radius = (5 + 2.2f * vol) * U; break;
                case ShapeKind.Plate: length = (6 + 3 * vol) * 2 * U; radius = 3.5f * U; break;
                default: length = 0; radius = (7 + 3 * vol) * U; break;
            }
        }

        public static float Complexity(IEnumerable<Inscription> ins)
            => ins.Sum(i => (i.Kind == InsKind.Force ? i.Flow : i.Amount * 1.5f) * (i.Trigger == InsTrigger.Always ? 1.3f : 1f));

        public static Artifact Forge(string name, List<(string id, int n)> parts, ShapeKind shape, List<Inscription> ins, float shenshi, out string reason)
        {
            var alloy = Smelt(parts, out reason);
            if (alloy == null) return null;
            Geometry(shape, alloy.Vol, out float len, out float rad);
            float sizeUnits = (shape == ShapeKind.Disc || shape == ShapeKind.Block ? rad * 2 : len) / 0.025f;
            float cx = Complexity(ins), maxC = (10 + sizeUnits) * alloy.Conduct * 3;
            if (cx > maxC) { reason = $"纹路太繁复（{cx:F0}），此器只承受得住 {maxC:F0}"; return null; }
            float need = cx * 1.5f;
            if (ins.Count > 0 && need > shenshi * 2) { reason = $"刻纹需要神识 {need:F0}，炼器者神识 {shenshi} 远远不够"; return null; }
            float quality = ins.Count > 0 ? Math.Min(1, shenshi / Math.Max(1, need)) * (0.7f + 0.3f * alloy.Conduct) : 1;
            var art = new Artifact
            {
                Name = string.IsNullOrEmpty(name) ? "无名之器" : name, Shape = shape, Parts = parts, Alloy = alloy, Ins = ins,
                Complexity = cx, MaxComplexity = maxC, Quality = quality, ShenshiCost = need, Length = len, Radius = rad,
            };
            for (int e = 0; e < 5; e++) art.CapByElem[e] = CapFor(alloy, (Element)e);
            return art;
        }

        // 纹路运转损耗：灵导越高损耗越小
        public static float RunCost(Artifact a, float baseCost) => baseCost / ((float)Math.Sqrt(a.Alloy.Conduct) * a.Quality);
    }
}
