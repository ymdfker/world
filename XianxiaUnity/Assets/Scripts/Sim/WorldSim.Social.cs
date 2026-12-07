// 世界模拟 · 人与人、交易（与网页原型 w-social.js / w-trade.js 同一套规则）
// 只有个体层面的规则，没有任何"组织/宗门"概念：
//   信任：每人对熟人有 -1~1 的信任值，随时间淡忘
//   相处：同属性挨着修炼互相争夺灵气 → 生厌；不冲突且相安无事 → 熟络
//   袭击：贪心 × 对方身家（随身的身外之物）+ 旧怨，且心中推演有把握（算上双方身边的帮手）→ 动手
//   帮手：信任被袭者的人会出手；被帮者感激；同仇敌忾者彼此信任增加；死者的亲近之人记恨凶手
//   庇护与提携：弱者亲近不敌视自己的强者；乐于交往的强者愿意提携弱者
//   拜师：弱者信任强者、强者也信任弱者 → 拜师；徒弟得师父指点修炼加速
// 灵气一经炼化就是修士自身的东西，抢不走、买不来、给不了；能交易、能抢夺、能夺走的只有身外之物（灵药、丹药、法宝……）
// 交易：不设货币，以物易物；双方都觉得换到的更有用（对方交情深就不那么计较）才成交
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        const float ContactR = 2, HelpR = 5, TrustDecay = 0.998f;
        readonly Dictionary<int, int> _discCount = new Dictionary<int, int>();
        public int TradeCount;

        // 3D 层可挂：NPC 起意袭击玩家（返回 true 表示 3D 层接手，开始实时斗法）
        public Func<Agent, Agent, bool> OnAttackPlayer;
        // 有人想拜玩家为师
        public event Action<Agent, Agent> OnApprenticeRequest;

        public static float GetTrust(Agent a, Agent b) => a.Trust.TryGetValue(b.Id, out var v) ? v : 0;
        public static void AddTrust(Agent a, Agent b, float d)
        {
            if (a == b) return;
            a.Trust[b.Id] = Math.Max(-1, Math.Min(1, GetTrust(a, b) + d));
        }
        public Agent LiveMaster(Agent a) => a.Master != 0 && ById.TryGetValue(a.Master, out var m) && m.Alive ? m : null;
        public int DiscipleCount(Agent t) => Agents.Count(a => a.Alive && a.Master == t.Id);
        static bool ShareElement(Agent a, Agent b) => (InnateMask(a) & InnateMask(b)) != 0;
        // 天生有容量的属性（位图）：InnateCap(e) > 0 ⇔ 有亲近 e 的窍穴且天生容量 > 0（容量非负）
        static int InnateMask(Agent a)
        {
            int m = 0; var el = a.XueElem; var c0 = a.XueCap0;
            for (int i = 0; i < el.Length; i++) if (el[i] >= 0 && el[i] < 5 && c0[i] > 0) m |= 1 << el[i];
            return m;
        }
        // 旁人眼中的身家：只算随身的身外之物（灵气是自身的，抢不走，不算）
        public float Carried(Agent a) => CarriedExtra(a);

        // 选地点时的社会考量（乘到灵气收益上）：靠近信任的人和师父，远离仇人与危险的强者
        float SocialFactor(Agent a, int x, int y)
        {
            float ally = 0, danger = 0, pa = Power(a);
            var m = LiveMaster(a);
            if (m != null && Hypot(m.X - x, m.Y - y) < 4) ally += 0.6f;
            ForNear(x, y, 5, c =>
            {
                if (c == a) return;
                float t = GetTrust(a, c);
                if (t > 0.3f) ally += 0.25f * t;
                float pc = Power(c);
                if (t < -0.2f) danger += 0.5f * Math.Min(4, pc / pa) * -t;
                else if (t < 0.1f && pc > pa * 2 && c.Traits.Aggr > 0.4f) danger += 0.15f * Math.Min(4, pc / pa) * a.Traits.Caution;
            });
            return (1 + Math.Min(1.5f, ally)) / (1 + danger);
        }
        // 手里有用不上的灵药 → 人多的地方更有吸引力（找人换）
        bool HasSurplus(Agent a) => a.Bag.Any(h => HerbShare(a, h) < 0.3f);
        float MarketFactor(Agent a, int crowd) => HasSurplus(a) ? 1 + 0.15f * Math.Min(6, crowd) : 1;

        // ---------- 斗法 ----------
        public List<Agent> GatherSide(Agent principal, Agent opponent, bool isAttacker)
        {
            var side = new List<Agent> { principal };
            ForNear(principal.X, principal.Y, HelpR, c =>
            {
                if (c == principal || c == opponent || c.IsPlayer || c.InRealtimeDuel) return;
                float tp = GetTrust(c, principal), to = GetTrust(c, opponent);
                bool isMaster = LiveMaster(principal) == c || LiveMaster(c) == principal;
                // 袭击方只有关系很铁的人愿意跟着动手；防守方，信任者就会护着
                bool willing = isAttacker ? (tp > 0.5f && to < 0.2f) : ((tp > 0.3f || isMaster) && tp > to);
                if (willing) side.Add(c);
            });
            return side;
        }

        public float KillIntent(Agent att, Agent def) => Math.Min(0.9f, att.Traits.Aggr * 0.6f + Math.Max(0, -GetTrust(att, def)) * 0.5f);

        void Fight(Agent att, Agent def)
        {
            var A = GatherSide(att, def, true);
            var D = GatherSide(def, att, false);
            float killA = KillIntent(att, def), killD = 0.15f;
            // 心魔誓：攻击者核对不攻击的誓；遇袭者周围发过相助誓却没出手的人，也违誓
            foreach (var x in A) foreach (var y in D) CheckOath(x, new Deed { Kind = DeedKind.Attack, Target = y.Id });
            foreach (var v in D) ForNear(v.X, v.Y, 8, c => { if (!A.Contains(c) && !D.Contains(c) && c.Oaths.Count > 0) CheckOath(c, new Deed { Kind = DeedKind.LeftUnaided, Target = v.Id }); });
            var res = ResolveFight(A, D, killA, killD);
            bool attWin = res.attWin;
            foreach (var x in A) Did(x, Act.Fight, def, attWin ? "出手得手" : "出手被击退");
            foreach (var x in D) Did(x, Act.Fight, att, attWin ? "遭袭落败" : "击退来敌");
            var W = attWin ? A : D; var L = attWin ? D : A;
            Agent winner = W[0], loser = L[0];
            SettleFight(A, D, W, L, res.loserDied, res.alliesDead, res.loserDown, res.alliesDown, attWin ? killA : killD);   // 按赢家的杀意
            if (A.Count + D.Count >= 4 || (res.loserDied && loser.Realm >= 1) || att.Realm >= 2)
            {
                string Side(List<Agent> s) => s.Count > 1 ? $"{s[0].Name}等 {s.Count} 人" : s[0].Name;
                Log($"{Side(A)} 袭击 {Side(D)}，{(attWin ? "得手" : "反被击退")}，{loser.Name} {(res.loserDied ? "身死" : res.loserDown ? "倒地" : "败逃")}", loser, A.Count + D.Count >= 6);
            }
        }

        // 恩怨、生死、抢夺（实时斗法结束后 3D 层也调这个）
        // 斗法之后：死的死，倒地的倒地。倒地者杀不杀、拿不拿东西是赢家的决策——
        // 阶段 1 过渡：按赢家的杀意掷一次骰子（阶段 3 换成决策层）。
        public void SettleFight(List<Agent> A, List<Agent> D, List<Agent> W, List<Agent> L, bool loserDied, List<Agent> alliesDead,
                                bool loserDown = false, List<Agent> alliesDown = null, float killIntent = 0.5f)
        {
            Agent winner = W[0], loser = L[0];
            SettleGrudges(A, D, W, L);
            if (alliesDead != null) foreach (var x in alliesDead) if (x.Alive && x != loser) Die(x, "killed", winner);
            if (alliesDown != null) foreach (var x in alliesDown) KnockDown(x);
            if (loserDied) { KillLoser(loser, winner); return; }
            if (!loserDown) return;   // 败者没倒地（败逃）：还能抵抗，东西拿不走（设计稿 6.1）
            KnockDown(loser);
            if (Rand() < killIntent) { KillLoser(loser, winner); return; }   // 阶段 3 换成决策
            Rob(loser, winner, L);
        }
        public void KillLoser(Agent loser, Agent winner)
        {
            ForNear(loser.X, loser.Y, RealmVision[3], c => { if (c != loser && GetTrust(c, loser) > 0.4f) AddTrust(c, winner, -0.6f); });
            Die(loser, "killed", winner);
        }
        // 败者倒地（或不抵抗）：被夺走身上最值钱的身外之物（贪心的再多拿一件）。灵气是败者自身的，夺不走。逃不逃是败者自己的事。
        // 返回夺走了什么（给 3D 层提示用），什么都没有返回 null
        public string Rob(Agent loser, Agent winner, List<Agent> L = null)
        {
            // 与 Take 同一条物理：对方倒地或不抵抗才拿得到（距离不查：刚斗完法，人就在跟前）
            if (loser == null || winner == null || !loser.Alive || !winner.Alive || (!IsDown(loser) && !loser.Yielding)) return null;
            string took = OnRobbed(loser, winner);
            return took;
        }
        // 恩怨（斗法双方、帮手、旁观者），功法熟练，计数
        public void SettleGrudges(List<Agent> A, List<Agent> D, List<Agent> W, List<Agent> L)
        {
            Agent att = A[0], def = D[0], winner = W[0], loser = L[0];
            foreach (var l in L) foreach (var w in W) AddTrust(l, w, -0.5f);
            foreach (var w in W) foreach (var l in L) AddTrust(w, l, -0.2f);
            foreach (var x in D) foreach (var y in D) if (x != y) AddTrust(x, y, 0.25f);   // 患难与共
            foreach (var x in A) foreach (var y in A) if (x != y) AddTrust(x, y, 0.1f);
            foreach (var h in D.Skip(1)) AddTrust(def, h, 0.35f);                          // 被救者感激
            ForNear(att.X, att.Y, 8, c => { if (!A.Contains(c) && !D.Contains(c)) AddTrust(c, att, -0.05f); });   // 旁观者看挑事者不顺眼
            foreach (var x in new[] { winner, loser }) foreach (var k in x.Techs) k.Mastery = Math.Min(1, k.Mastery + 0.03f);
            Stat.Fights++;
            if (A.Count + D.Count >= 6) Stat.BigFights++;
        }

        // ---------- 每月相遇 ----------
        void ConsiderPair(Agent a, Agent b)
        {
            if (ShareElement(a, b))
            {
                // 同属性争夺：只有真吸不饱时才积怨
                float scarce = Math.Max(0, 1 - (a.LastGain + b.LastGain) / 2);
                AddTrust(a, b, -0.006f * scarce * (0.5f + a.Traits.Greed));
                AddTrust(b, a, -0.006f * scarce * (0.5f + b.Traits.Greed));
            }
            else
            {
                AddTrust(a, b, 0.012f * a.Traits.Social);
                AddTrust(b, a, 0.012f * b.Traits.Social);
            }
            // 庇护与提携：弱者亲近强者求庇护；乐于交往的强者愿意提携
            float pwA = Power(a), pwB = Power(b);
            var (weak, strong) = pwA < pwB ? (a, b) : (b, a);
            float pwWeak = pwA < pwB ? pwA : pwB, pwStrong = pwA < pwB ? pwB : pwA;
            if (pwStrong > pwWeak * 2 && GetTrust(weak, strong) > -0.2f && GetTrust(strong, weak) > -0.2f)
            {
                AddTrust(weak, strong, 0.02f * weak.Traits.Caution);
                _discCount.TryGetValue(strong.Id, out int dn);
                if (dn < 2 + 3 * strong.Realm) AddTrust(strong, weak, 0.015f * strong.Traits.Social);
            }
            // 同门、师徒彼此亲近
            Agent ma = LiveMaster(a), mb = LiveMaster(b);
            if ((ma != null && ma == mb) || ma == b || mb == a) { AddTrust(a, b, 0.02f); AddTrust(b, a, 0.02f); }

            TryTrade(a, b);
            TryApprentice(a, b);
            TryApprentice(b, a);
            if (a.InRealtimeDuel || b.InRealtimeDuel) return;
            if (!TryAttack(a, b)) TryAttack(b, a);
        }

        void TryApprentice(Agent student, Agent teacher)
        {
            if (student.IsPlayer) return;   // 玩家拜师由玩家自己决定
            if (teacher.Realm <= student.Realm || LiveMaster(student) != null) return;
            if (GetTrust(student, teacher) < 0.4f || GetTrust(teacher, student) < 0.3f) return;
            _discCount.TryGetValue(teacher.Id, out int n);
            if (n >= 2 + 3 * teacher.Realm) return;
            if (teacher.IsPlayer) { OnApprenticeRequest?.Invoke(student, teacher); return; }   // 收不收徒由玩家决定
            Apprentice(student, teacher);
        }
        public void Apprentice(Agent student, Agent teacher)
        {
            _discCount.TryGetValue(teacher.Id, out int n);
            student.Master = teacher.Id;
            _discCount[teacher.Id] = n + 1;
            Did(student, Act.Apprentice, teacher, "拜师"); Did(teacher, Act.Teach, student, "收徒");
            Stat.Apprentices++;
            if (teacher.Realm >= 2 || n >= 3 || teacher.IsPlayer || student.IsPlayer)
                Log($"{student.Name} 拜入 {RealmNames[teacher.Realm]}修士 {teacher.Name} 门下（第 {n + 1} 名弟子）", teacher, teacher.IsPlayer || student.IsPlayer);
        }
        // 玩家求拜师：对方信你、你境界低、他还收得下
        public string AskApprentice(Agent player, Agent teacher)
        {
            if (LiveMaster(player) != null) return "你已有师承";
            if (teacher.Realm <= player.Realm) return $"{teacher.Name} 修为不在你之上，无从教你";
            int n = DiscipleCount(teacher);
            if (n >= 2 + 3 * teacher.Realm) return $"{teacher.Name} 门下已有 {n} 名弟子，不再收徒";
            float t = GetTrust(teacher, player);
            if (t < 0.3f) return $"{teacher.Name} 与你不熟（信任 {t:F2}，需 0.30），婉拒了";
            Apprentice(player, teacher);
            AddTrust(player, teacher, 0.3f);
            return null;
        }

        bool TryAttack(Agent a, Agent b)
        {
            if (a.IsPlayer) return false;   // 玩家动不动手由玩家决定
            float t = GetTrust(a, b);
            if (t > 0.2f || LiveMaster(a) == b || LiveMaster(b) == a) return false;
            // 先掷骰（Carried 是纯计算，先后不影响结果）：骰子已超过动机上限（身家比取满 3）时不必再算双方身家
            double roll = Rand();
            float k = a.Traits.Aggr * Aggression;
            if (k >= 0 && a.Traits.Greed >= 0 && roll >= k * (a.Traits.Greed * 3 + Math.Max(0, -t) * 1.2f) * 0.02f) return false;
            float motive = a.Traits.Greed * Math.Min(3, Carried(b) / (Carried(a) + 20)) + Math.Max(0, -t) * 1.2f;
            if (roll >= a.Traits.Aggr * Aggression * motive * 0.02f) return false;   // 没起歹念
            if (!JudgeAttack(a, b)) return false;                                         // 心中推演，没把握
            if (b.IsPlayer)
            {
                if (OnAttackPlayer != null && OnAttackPlayer(a, b)) return true;
                return false;
            }
            Fight(a, b);
            return true;
        }

        void StepSocial()
        {
            _discCount.Clear();
            foreach (var a in Agents) if (a.Alive && LiveMaster(a) != null) { _discCount.TryGetValue(a.Master, out int n); _discCount[a.Master] = n + 1; }
            RebuildBuckets();
            foreach (var a in Agents)
            {
                if (!a.Alive) continue;
                ForNear(a.X, a.Y, ContactR, b =>
                {
                    if (b.Id <= a.Id || !a.Alive || !b.Alive) return;
                    ConsiderPair(a, b);
                });
            }
            // 淡忘
            if (Field.Tick % 12 == 0)
            {
                float f = (float)Math.Pow(TrustDecay, 12);
                foreach (var a in Agents)
                    foreach (var id in a.Trust.Keys.ToList())
                    {
                        float nv = a.Trust[id] * f;
                        if (Math.Abs(nv) < 0.03f || !ById.TryGetValue(id, out var o) || !o.Alive) a.Trust.Remove(id);
                        else a.Trust[id] = nv;
                    }
            }
        }

        // ---------- 交易：以物易物，只换身外之物 ----------
        void TryTrade(Agent a, Agent b)
        {
            if (a.IsPlayer || b.IsPlayer) return;   // 玩家交易由玩家决定
            if (GetTrust(a, b) < -0.1f || GetTrust(b, a) < -0.1f) return;
            TryBarter(a, b);
        }

        // 身外之物在某人眼里的分量：灵药看他吸得了多少药力，丹药看服下净得多少灵气；耐药的人看得淡些
        public float WorthTo(Agent a, HerbItem h) => HerbWorth(a, h) / (1 + a.Tolerance * 0.5f);
        public float WorthTo(Agent a, Pill p) => Math.Max(0, Furnace.Take(p, a.LG).Net) / (1 + a.Tolerance);
        float WorthTo(Agent a, List<HerbItem> hs, List<Pill> ps)
        {
            float s = 0;
            if (hs != null) foreach (var h in hs) s += WorthTo(a, h);
            if (ps != null) foreach (var p in ps) s += WorthTo(a, p);
            return s;
        }
        // 他肯换的门槛：换到的分量 ≥ 给出的分量 × 这个倍数（交情越深越不计较）
        public static float SwapMargin(Agent npc, Agent other) => 1.15f - 0.15f * Math.Max(0, Math.Min(1, GetTrust(npc, other)));

        // 玩家提议：玩家给 give*，换他的 take*。他觉得换到的分量够就答应；他什么都不给就是白送，当然收下
        public bool WouldSwap(Agent npc, Agent player, List<HerbItem> giveH, List<Pill> giveP, List<HerbItem> takeH, List<Pill> takeP, out float gain, out float loss)
        {
            gain = WorthTo(npc, giveH, giveP);
            loss = WorthTo(npc, takeH, takeP);
            bool giveAny = (giveH?.Count ?? 0) + (giveP?.Count ?? 0) > 0, takeAny = (takeH?.Count ?? 0) + (takeP?.Count ?? 0) > 0;
            if (!giveAny) return false;
            return !takeAny || gain >= loss * SwapMargin(npc, player);
        }

        // 交换（a 给 aH/aP，b 给 bH/bP）；东西不在对方身上就不成
        public bool DoSwap(Agent a, Agent b, List<HerbItem> aH, List<Pill> aP, List<HerbItem> bH, List<Pill> bP)
        {
            aH ??= new List<HerbItem>(); aP ??= new List<Pill>(); bH ??= new List<HerbItem>(); bP ??= new List<Pill>();
            if (!Has(a.Bag, aH) || !Has(a.Pills, aP) || !Has(b.Bag, bH) || !Has(b.Pills, bP)) return false;
            foreach (var h in aH) { a.Bag.Remove(h); b.Bag.Add(h); }
            foreach (var p in aP) { a.Pills.Remove(p); b.Pills.Add(p); }
            foreach (var h in bH) { b.Bag.Remove(h); a.Bag.Add(h); }
            foreach (var p in bP) { b.Pills.Remove(p); a.Pills.Add(p); }
            bool gift = bH.Count + bP.Count == 0;
            AddTrust(a, b, gift ? 0.02f : 0.06f); AddTrust(b, a, gift ? 0.15f : 0.06f);
            a.Trades++; b.Trades++; TradeCount++;
            Did(a, Act.Trade, b, gift ? "赠物" : "以物易物"); Did(b, Act.Trade, a, gift ? "受赠" : "以物易物");
            if (a.IsPlayer || b.IsPlayer)
                Log(gift ? $"{a.Name} 赠给 {b.Name} {Things(aH, aP)}" : $"{a.Name} 以{Things(aH, aP)}换得 {b.Name} 的{Things(bH, bP)}", a, true);
            return true;
        }
        static bool Has<T>(List<T> owned, List<T> want)
        {
            var left = new List<T>(owned);
            foreach (var x in want) if (!left.Remove(x)) return false;
            return true;
        }
        public static string Things(List<HerbItem> hs, List<Pill> ps)
        {
            var parts = new List<string>();
            if (hs != null) parts.AddRange(hs.Select(h => $"{(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药"));
            if (ps != null) parts.AddRange(ps.GroupBy(p => p).Select(g => $"{g.Count()} 颗「{g.Key.Kind}」丹"));
            return parts.Count == 0 ? "（无）" : string.Join("、", parts);
        }

        // 以物易物：两人各拿出一株，双方都觉得换到的更有用
        public (HerbItem mine, HerbItem theirs)? BarterOffer(Agent a, Agent b, bool aIsPlayer = false)
        {
            HerbItem bi = null, bj = null; float bestGain = 0;
            if (a.Bag.Count == 0 || b.Bag.Count == 0) return null;
            // 各株在双方眼里的分量先算好（纯计算，与在双重循环里逐次算结果相同）
            int na = a.Bag.Count, nb = b.Bag.Count;
            var aa = Worths(a, a.Bag, 0); var ba = Worths(b, a.Bag, 1); var ab = Worths(a, b.Bag, 2); var bb = Worths(b, b.Bag, 3);
            for (int i = 0; i < na; i++)
                for (int j = 0; j < nb; j++)
                {
                    var ha = a.Bag[i]; var hb = b.Bag[j];
                    float gA = aIsPlayer ? 1 : ab[j] - aa[i];
                    float gB = ba[i] - bb[j];
                    if (gA <= 0 || gB <= 0) continue;
                    float g = aIsPlayer ? gB : Math.Min(gA, gB);
                    if (g > bestGain) { bestGain = g; bi = ha; bj = hb; }
                }
            return bi == null ? ((HerbItem, HerbItem)?)null : (bi, bj);
        }
        readonly float[][] _worthBuf = new float[4][];
        float[] Worths(Agent who, List<HerbItem> bag, int slot)
        {
            var w = _worthBuf[slot];
            if (w == null || w.Length < bag.Count) w = _worthBuf[slot] = new float[Math.Max(16, bag.Count * 2)];
            for (int i = 0; i < bag.Count; i++) w[i] = HerbWorth(who, bag[i]);
            return w;
        }
        public void DoBarter(Agent a, Agent b, HerbItem ha, HerbItem hb)
        {
            int i = a.Bag.IndexOf(ha), j = b.Bag.IndexOf(hb);
            if (i < 0 || j < 0) return;
            a.Bag[i] = hb; b.Bag[j] = ha;
            AddTrust(a, b, 0.06f); AddTrust(b, a, 0.06f);
            a.Trades++; b.Trades++; TradeCount++;
            Did(a, Act.Trade, b, "以药易药", (int)ha.E); Did(b, Act.Trade, a, "以药易药", (int)hb.E);
            if (a.IsPlayer || b.IsPlayer || ha.P + hb.P > 150)
                Log($"{a.Name} 以{WuXing.Names[(int)ha.E]}属性灵药（药力 {ha.P:F0}）换得 {b.Name} 的{WuXing.Names[(int)hb.E]}属性灵药（药力 {hb.P:F0}）", a, a.IsPlayer || b.IsPlayer);
        }
        bool TryBarter(Agent a, Agent b)
        {
            var o = BarterOffer(a, b);
            if (o == null) return false;
            DoBarter(a, b, o.Value.mine, o.Value.theirs);
            return true;
        }
    }
}
