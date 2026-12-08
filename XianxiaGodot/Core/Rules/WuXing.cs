// 五行：基本规则（与网页原型 wuxing.js 同一套）
//   1. 炼化后的灵力带有属性（来自炼化它的灵根）
//   2. 不同主人的两股灵力相遇：
//      同属性 → 1:1 抵消（互斥）
//      相克（金克木、木克土、土克水、水克火、火克金）→ 克方 1 点抵消被克方 2 点
//      相生（金生水、水生木、木生火、火生土、土生金）→ 生方被对方吸收，转化为对方属性（总量守恒）
//   3. 同一人的两股灵力汇合：同属性相加；相生则转化后相加；相克则按上条抵消
// 纯 C#，不依赖 Unity，可在服务端复用。
namespace Xianxia.Rules
{
    public enum Element { Metal = 0, Wood = 1, Water = 2, Fire = 3, Earth = 4 }

    public enum WxRelation { Same, Ke, BeiKe, Sheng, BeiSheng }

    public static class WuXing
    {
        public const int Count = 5;
        public static readonly string[] Names = { "金", "木", "水", "火", "土" };

        // a 生 Sheng[a]；a 克 Ke[a]
        static readonly int[] ShengOf = { 2, 3, 1, 4, 0 };
        static readonly int[] KeOf = { 1, 4, 3, 0, 2 };

        public static Element Generates(Element a) => (Element)ShengOf[(int)a];
        public static Element Overcomes(Element a) => (Element)KeOf[(int)a];

        public static WxRelation Relation(Element a, Element b)
        {
            if (a == b) return WxRelation.Same;
            if (KeOf[(int)a] == (int)b) return WxRelation.Ke;
            if (KeOf[(int)b] == (int)a) return WxRelation.BeiKe;
            if (ShengOf[(int)a] == (int)b) return WxRelation.Sheng;
            return WxRelation.BeiSheng;
        }

        public struct ClashResult
        {
            public float Q1, Q2;       // 双方剩余
            public WxRelation Rel;
            public float Amount;       // 抵消或转化的量（用于提示）
        }

        // 不同主人：e1 的 q1 遇上 e2 的 q2
        public static ClashResult Clash(Element e1, float q1, Element e2, float q2)
        {
            var rel = Relation(e1, e2);
            switch (rel)
            {
                case WxRelation.Same:
                {
                    float m = System.Math.Min(q1, q2);
                    return new ClashResult { Q1 = q1 - m, Q2 = q2 - m, Rel = rel, Amount = m };
                }
                case WxRelation.Ke:
                {
                    float m = System.Math.Min(q1, q2 / 2f);
                    return new ClashResult { Q1 = q1 - m, Q2 = q2 - 2f * m, Rel = rel, Amount = 2f * m };
                }
                case WxRelation.BeiKe:
                {
                    float m = System.Math.Min(q2, q1 / 2f);
                    return new ClashResult { Q1 = q1 - 2f * m, Q2 = q2 - m, Rel = rel, Amount = 2f * m };
                }
                case WxRelation.Sheng: // e1 生 e2：e1 被吸收
                    return new ClashResult { Q1 = 0, Q2 = q2 + q1, Rel = rel, Amount = q1 };
                default:               // e2 生 e1：e1 吸收 e2
                    return new ClashResult { Q1 = q1 + q2, Q2 = 0, Rel = rel, Amount = q2 };
            }
        }

        public struct MixResult { public Element E; public float Q; public WxRelation Rel; }

        // 同一人：两股灵力汇合
        public static MixResult Mix(Element e1, float q1, Element e2, float q2)
        {
            if (q1 <= 0.01f) return new MixResult { E = e2, Q = q2, Rel = WxRelation.Same };
            if (q2 <= 0.01f) return new MixResult { E = e1, Q = q1, Rel = WxRelation.Same };
            var rel = Relation(e1, e2);
            switch (rel)
            {
                case WxRelation.Same: return new MixResult { E = e1, Q = q1 + q2, Rel = rel };
                case WxRelation.Sheng: return new MixResult { E = e2, Q = q1 + q2, Rel = rel };
                case WxRelation.BeiSheng: return new MixResult { E = e1, Q = q1 + q2, Rel = rel };
                default:
                {
                    var r = Clash(e1, q1, e2, q2);
                    return r.Q1 >= r.Q2 ? new MixResult { E = e1, Q = r.Q1, Rel = rel } : new MixResult { E = e2, Q = r.Q2, Rel = rel };
                }
            }
        }
    }

    // 灵根：各属性已开窍穴数 + 吸纳效率（效率由窍穴容量连成的串算出，见 Meridians.Efficiency）
    public sealed class LingGen
    {
        public const int Xue = 36;
        public readonly int[] Counts = new int[WuXing.Count];   // 各属性已开窍穴数
        public readonly float[] Eff = new float[WuXing.Count];  // 各属性吸纳效率

        public LingGen(int[] counts, float[] eff)
        {
            for (int i = 0; i < WuXing.Count; i++) { Counts[i] = i < counts.Length ? counts[i] : 0; Eff[i] = i < eff.Length ? eff[i] : 0; }
        }
        // 3D 独立场景（没接入世界）用：只知道各属性窍穴数时，按每穴容量 8 估效率
        public LingGen(params int[] counts)
        {
            for (int i = 0; i < WuXing.Count && i < counts.Length; i++) { Counts[i] = counts[i]; Eff[i] = (float)System.Math.Pow(counts[i] * 8 / (double)Meridians.C0, Meridians.ChainPow); }
        }

        public bool Has(Element e) => Counts[(int)e] > 0;
        public int KindCount { get { int k = 0; foreach (var c in Counts) if (c > 0) k++; return k; } }

        public Element Dominant
        {
            get { int b = 0; for (int e = 1; e < WuXing.Count; e++) if (Eff[e] > Eff[b] || (Eff[e] == Eff[b] && Counts[e] > Counts[b])) b = e; return (Element)b; }
        }

        // 服下的东西里，该属性的灵气能吸进几成（= 吸纳效率，封顶 1）
        public float Efficiency(Element e) => System.Math.Min(1f, Eff[(int)e]);

        public string Label()
        {
            if (KindCount == 0) return "未开窍";
            var parts = new System.Collections.Generic.List<string>();
            for (int e = 0; e < WuXing.Count; e++) if (Counts[e] > 0) parts.Add(WuXing.Names[e] + Counts[e]);
            string[] kinds = { "单", "双", "三", "四", "五" };
            return kinds[KindCount - 1] + "灵根（" + string.Join(" ", parts) + "）";
        }

        public static LingGen FivePresetBalanced() => new LingGen(8, 7, 7, 7, 7);
    }
}
