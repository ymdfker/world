// 知识的传递（设计稿 6.4）：知识在人脑子里；口授（一格之内）或刻进玉简。教不教、教给谁由人决定
using System;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public enum KnowKind { Tech, Recipe, Design }
    public sealed class JadeSlip { public KnowKind Kind; public int TechId; public Recipe Recipe; public Design Design; public string Writer; }

    public partial class WorldSim
    {
        public const float LearnStart = 0.2f;   // 刚学会：两成熟练（丹方、器方按原评分的两成）
        public const string SlipOre = "lingyu";

        // 让 b 学会一门知识
        bool Learn(Agent b, KnowKind kind, KnownTech t, Recipe r, Design d, string from) => kind switch
        {
            KnowKind.Tech => t != null && LearnTech(b, t.Id, LearnStart, from),
            KnowKind.Recipe => r != null && LearnRecipe(b, r, r.Score * LearnStart, from),
            KnowKind.Design => d != null && LearnDesign(b, d, d.Score * LearnStart, from),
            _ => false,
        };
        static (KnownTech, Recipe, Design) Pick(Agent a, KnowKind kind, int index) => kind switch
        {
            KnowKind.Tech => (index >= 0 && index < a.Techs.Count ? a.Techs[index] : null, null, null),
            KnowKind.Recipe => (null, index >= 0 && index < a.Recipes.Count ? a.Recipes[index] : null, null),
            KnowKind.Design => (null, null, index >= 0 && index < a.Designs.Count ? a.Designs[index] : null),
            _ => (null, null, null),
        };

        // 口授：一格之内
        public bool Teach(Agent a, Agent b, KnowKind kind, int index)
        {
            if (!CanAct(a) || b == null || !b.Alive || a == b || Hypot(a.X - b.X, a.Y - b.Y) > Reach) return false;
            var (t, r, d) = Pick(a, kind, index);
            bool ok = Learn(b, kind, t, r, d, a.Name);
            if (ok) CheckOath(a, new Deed { Kind = DeedKind.Teach, Target = b.Id, Thing = KnowKey(kind, t, r, d) });
            return ok;
        }

        // 刻玉简：耗一份灵玉（灵玉所含灵气散回所在格）
        public JadeSlip Write(Agent a, KnowKind kind, int index)
        {
            if (!CanAct(a)) return null;
            var (t, r, d) = Pick(a, kind, index);
            if (t == null && r == null && d == null) return null;
            var cost = new[] { (SlipOre, 1) };
            if (!HasOres(a, cost)) return null;
            UseOres(a, cost);
            var slip = new JadeSlip { Kind = kind, TechId = t?.Id ?? 0, Recipe = r?.Clone(), Design = d?.Clone(), Writer = a.Name };
            a.Slips.Add(slip);
            return slip;
        }

        // 读玉简：自己身上的
        public bool Read(Agent a, JadeSlip s)
        {
            if (!CanAct(a) || s == null || !a.Slips.Contains(s)) return false;
            var t = s.Kind == KnowKind.Tech ? new KnownTech { Id = s.TechId } : null;
            return Learn(a, s.Kind, t, s.Recipe, s.Design, s.Writer);
        }
    }
}
