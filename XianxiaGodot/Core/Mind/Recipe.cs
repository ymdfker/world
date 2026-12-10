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
        public int From; public float Esteem, Got, GotPro;   // 首个教我的人（0 = 自己）、当时看他多好、到手 kg、其中蛋白 kg（滑动平均）
        public float Wet = -1, Store = float.NaN, Kept, Spoil = -1;   // 到手时含水（滑动平均；−1 不知）、放处温度、亲历放了几个月还没坏、亲历几个月坏了（−1 没见过坏）
        public float Lag;                                     // 动手到出结果的秒（成的才学；滑动平均；0 不知）
        public bool Reuse;                                    // 结果是手上原有那件变了（晒、熏），不是多出一件
        public string Key => Act + "→" + Outcome;
        public bool Aimed { get { foreach (var k in Conds.Keys) if (k.StartsWith("对:")) return true; return false; } }   // 对着活物、草木用力（打猎、采集），不是把手上那件变了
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
        //   who = 做的人（0 / 我 = 自己）；clear = 看清多少（0..1）；kg = 到手多少。把握按「看他多好 × 看清多少」
        public Recipe Watch(string act, string outcome, IEnumerable<string> present, long tick, int who = 0, float clear = 1, float kg = 0, float pro = 0, float wet = -1, bool reuse = false, float lag = 0)
        {
            var set = new HashSet<string>(present);
            float k = K(who, clear); bool other = who != 0 && who != Me;
            if (other) _shown[who] = Shown(who) + 1;
            var r = RecipeOf(act, outcome);
            if (r == null)
            {
                r = new Recipe { Act = act, Outcome = outcome, At = tick, Strength = P.Learn * RecipeK * k, Hits = 1, Tries = 1, From = other ? who : 0, Esteem = k, Got = kg, GotPro = pro, Wet = wet, Reuse = reuse, Lag = lag };
                foreach (var c in set) r.Conds[c] = 1;
                _recipes[r.Key] = r; return r;
            }
            r.Esteem = Math.Max(r.Esteem, k);
            return Tried(r, set, true, tick, k, kg, pro, wet, lag);
        }
        // 同一动作的做法里学到的最长「动手到出结果」
        public float LagOf(string act) { float l = 0; foreach (var r in _recipes.Values) if (r.Act == act) l = Math.Max(l, r.Lag); return l; }

        // 看见有人照某做法用了力、等过了还没出结果：同一条对证路，砸了（按看他多好 × 看清多少打折）
        public void SawFail(string act, IEnumerable<string> present, long tick, int who, float clear)
        {
            List<Recipe> l = null;
            foreach (var r in _recipes.Values) if (r.Act == act) (l ??= new List<Recipe>()).Add(r);
            if (l == null) return;
            var set = new HashSet<string>(present); float k = K(who, clear);
            foreach (var r in l) if (r.Match(set) >= Similar) Tried(r, set, false, tick, k);
        }

        public const float ClearAt = 20, PriorEsteem = 0.5f, GotK = 0.3f;
        public Func<int, float> Esteem;          // 他过得多好（意层挂上；心里只记结果）
        readonly Dictionary<int, float> _shown = new Dictionary<int, float>();
        public float Shown(int who) => _shown.TryGetValue(who, out var n) ? n : 0;    // 见他做成几回
        float K(int who, float clear) => who == 0 || who == Me ? 1 : Math.Clamp((Esteem?.Invoke(who) ?? PriorEsteem) * clear, 0, 1);

        // 照着做了一次（由调用方做、调用方告诉成没成）
        public Recipe Tried(Recipe r, ICollection<string> present, bool worked, long tick, float k = 1, float kg = 0, float pro = 0, float wet = -1, float lag = 0)
        {
            r.Strength = CurR(r, tick); r.At = tick; r.Tries++;
            if (worked)
            {
                r.Hits++; r.Strength += P.Learn * RecipeK * k;
                if (lag > 0) r.Lag = r.Lag <= 0 ? lag : r.Lag + GotK * (lag - r.Lag);
                if (wet >= 0) r.Wet = r.Wet < 0 ? wet : r.Wet + GotK * (wet - r.Wet);
                if (kg > 0) { r.GotPro = r.Got <= 0 ? pro : r.GotPro + GotK * (pro - r.GotPro); r.Got = r.Got <= 0 ? kg : r.Got + GotK * (kg - r.Got); }
                foreach (var c in r.Conds.Keys.ToList())
                {
                    float v = present.Contains(c) ? r.Conds[c] + CondUp : r.Conds[c] * CondFade;
                    if (v < CondGone) r.Conds.Remove(c); else r.Conds[c] = v;
                }
            }
            else r.Strength *= 1 - (1 - FailK) * k;
            return r;
        }

        // 亲历：这条做法得来的东西放了 months 个月；rotted = 这回看到它坏了（坏在上回没坏之后半月上下）
        public static void Kept(Recipe r, float months, bool rotted)
        {
            if (!rotted) { r.Kept = Math.Max(r.Kept, months); return; }
            float est = Math.Max(0, months - 1) + 0.5f;
            r.Spoil = r.Spoil < 0 ? est : r.Spoil + GotK * (est - r.Spoil);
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
        //   lag：祖辈亲历的动手到出结果的秒（同 Recipe.Lag）。生火按本世界的磨热物理约半个时辰（见测试「动作·磨火」）；压一下的 1 s
        public static readonly (string act, string outcome, string[] conds, float strength, float lag)[] Lore =
        {
            ("Push=Rub F32 v1",    "Burning=True", new[] { "持:Fiber", "旁:干" }, 30, 3600),     // 生火：干木相搓（约 40 N、1 m/s）
            ("Push=Press F128 v0", "Biota=谷",     new[] { "持:Sugar", "旁:土湿", "旁:春" }, 30, 1),  // 种谷：春天把谷粒压进湿土
            ("Push=Press F16 v0",  "Warm=True",    new[] { "持:Fat", "持:Fiber", "旁:冷" }, 30, 1),   // 做皮衣：带脂兽皮裹紧身上
            // 打猎：手持石（石片）挥击兽身（约 600 N 满力）→ 得肉；采集：手拉认得的可吃草木（约 16 N）→ 得块根、谷、果。
            //   「对:」= 用力对着的是活物 / 草木（不是手上那件）：怎么走近、打几下、隔着扔、捉兔鱼、摘哪格由方案按物理排（Plan.Hunt/Hurl/Catches/Pick）
            ("Push=Strike F512 v0", "持:Protein",  new[] { "持:Mineral", "对:兽" }, 30, 0),
            ("Push=Pull F16 v0",    "持:Sugar",    new[] { "对:草木" }, 30, 0),
        };
        public static void Give(Mind m, long tick)
        {
            foreach (var (act, outcome, conds, s, lag) in Lore)
            {
                var r = new Recipe { Act = act, Outcome = outcome, Via = new[] { Elder }, Strength = s, Lag = lag };
                foreach (var c in conds) r.Conds[c] = 2;
                m.Inherit(r, tick);
            }
        }
    }
}
