// 认知（阶段 2b）之做法：粗糙可算的归纳。「动作 + 当时持物 + 周围若干状态 → 结果」整条记下，不分析关键因素；
//   条件相似再试；成了：在场的条件加强、不在场的条件减弱，低于阈值就从做法里去掉（对不上的条件随淡忘被排除）；没成：整条做法减弱。
//   发明（偶然记下）、迷信（多余条件一直在场就一直留着）、失传（没人用没人说就淡忘）由此涌现。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Cognition
{
    public sealed class Recipe
    {
        public string Act;                       // 动作：身体发出的用力（物理量粗写，"Push=Rub F32 v1"，见 Act.Push.Sig）
        public string Outcome;                   // 结果：东西的哪个属性变成什么（"Burning=True"）
        public Dictionary<string, float> Conds = new Dictionary<string, float>();   // "持:Fiber"（手里东西的主要成分）、"旁:干"（周围状态）→ 各自强弱
        public int[] Via = Fact.Seen;            // 来源链（同事实）
        public float Strength; public long At;
        public int Tries, Hits;
        public string Key => Act + "→" + Outcome;
        public Recipe Copy() { var r = (Recipe)MemberwiseClone(); r.Conds = new Dictionary<string, float>(Conds); return r; }
        // 条件相似度：在场条件的强弱占全部条件强弱之比
        public float Match(ICollection<string> present) { float a = 0, s = 0; foreach (var kv in Conds) { s += kv.Value; if (present.Contains(kv.Key)) a += kv.Value; } return s <= 0 ? 1 : a / s; }
    }

    public sealed partial class Mind
    {
        public const float Similar = 0.6f, CondUp = 1, CondFade = 0.5f, CondGone = 0.25f, FailK = 0.6f, RecipeK = 3;
        readonly Dictionary<string, Recipe> _recipes = new Dictionary<string, Recipe>();
        public IEnumerable<Recipe> Recipes => _recipes.Values;
        public Recipe RecipeOf(string act, string outcome) => _recipes.TryGetValue(act + "→" + outcome, out var r) ? r : null;
        float CurR(Recipe r, long tick) => tick <= r.At ? r.Strength : r.Strength * MathF.Pow(P.Keep, tick - r.At);

        // 看见（或自己做出）一次：动作 + 在场条件 → 结果
        public Recipe Watch(string act, string outcome, IEnumerable<string> present, long tick)
        {
            var set = new HashSet<string>(present);
            var r = RecipeOf(act, outcome);
            if (r == null)
            {
                r = new Recipe { Act = act, Outcome = outcome, At = tick, Strength = P.Learn * RecipeK, Hits = 1, Tries = 1 };
                foreach (var c in set) r.Conds[c] = 1;
                _recipes[r.Key] = r; return r;
            }
            return Tried(r, set, true, tick);
        }

        // 照着做了一次（由调用方做、调用方告诉成没成）
        public Recipe Tried(Recipe r, ICollection<string> present, bool worked, long tick)
        {
            r.Strength = CurR(r, tick); r.At = tick; r.Tries++;
            if (worked)
            {
                r.Hits++; r.Strength += P.Learn * RecipeK;
                foreach (var c in r.Conds.Keys.ToList())
                {
                    float v = present.Contains(c) ? r.Conds[c] + CondUp : r.Conds[c] * CondFade;
                    if (v < CondGone) r.Conds.Remove(c); else r.Conds[c] = v;
                }
            }
            else r.Strength *= FailK;
            return r;
        }

        // 条件相似的做法（够强、够像），按 像 × 强 × 信 排
        public List<Recipe> Suggest(ICollection<string> present, long tick)
            => _recipes.Values.Where(r => CurR(r, tick) >= P.Forget && r.Match(present) >= Similar)
                .OrderByDescending(r => r.Match(present) * CurR(r, tick) * Belief(r.Via)).ToList();

        public Recipe TellRecipe(string key, long tick)
        {
            if (!_recipes.TryGetValue(key, out var r) || CurR(r, tick) < P.Forget) return null;
            r.Strength = CurR(r, tick) + P.Learn * P.Recall; r.At = tick;
            var s = r.Copy(); s.Strength = 0; return s;
        }
        public Recipe HearRecipe(Recipe said, int speaker, long tick)
        {
            if (!P.Speaks || said == null || speaker == 0 || speaker == Me) return null;
            var via = Prepend(speaker, said.Via ?? Fact.Seen);
            float add = P.Learn * RecipeK * Belief(via);
            if (_recipes.TryGetValue(said.Key, out var r)) { r.Strength = CurR(r, tick) + add * 0.5f; r.At = tick; return r; }
            r = said.Copy(); r.Via = via; r.Strength = add; r.At = tick; r.Tries = 0; r.Hits = 0;
            _recipes[r.Key] = r; return r;
        }
        // 开局给的（祖先传下的）：当作很早就从一个不在世的人那里听来
        public void Inherit(Recipe r, long tick) { var c = r.Copy(); c.At = tick; _recipes[c.Key] = c; }

        void FadeRecipes(long tick)
        {
            List<string> drop = null;
            foreach (var r in _recipes.Values) { r.Strength = CurR(r, tick); r.At = tick; if (r.Strength < P.Forget) (drop ??= new List<string>()).Add(r.Key); }
            if (drop != null) foreach (var k in drop) _recipes.Remove(k);
        }
    }

    // 祖先初始记忆（配置）：开局直接给。条件只写物理可见的东西（手里东西的主要成分、周围状态），结果写东西的属性变化
    public static class Ancestors
    {
        public const int Elder = -1;   // 来源：不在世的先人（信度按先验）
        public static readonly (string act, string outcome, string[] conds, float strength)[] Lore =
        {
            ("Push=Rub F32 v1",    "Burning=True", new[] { "持:Fiber", "旁:干" }, 30),           // 生火：干木相搓（约 40 N、1 m/s）
            ("Push=Press F128 v0", "Biota=谷",     new[] { "持:Sugar", "旁:土湿", "旁:春" }, 30),  // 种谷：春天把谷粒压进湿土
            ("Push=Press F16 v0",  "Warm=True",    new[] { "持:Fat", "持:Fiber", "旁:冷" }, 30),   // 做皮衣：带脂兽皮裹紧身上
        };
        public static void Give(Mind m, long tick)
        {
            foreach (var (act, outcome, conds, s) in Lore)
            {
                var r = new Recipe { Act = act, Outcome = outcome, Via = new[] { Elder }, Strength = s };
                foreach (var c in conds) r.Conds[c] = 2;
                m.Inherit(r, tick);
            }
        }
    }
}
