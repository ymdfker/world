// 游戏界面（IMGUI 初版）：右上角修行状态、头顶名牌、交互提示、事件滚动、斗法血条
// 窗口：Tab 储物袋　F 与人交谈（交谈 / 交易 / 请教 / 拜师 / 动手）　K 炼丹炉　L 炼器台　M 大事记　H 帮助　V 内视
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class GameUI : MonoBehaviour
    {
        enum Win { None, Bag, Npc, Trade, Alchemy, Forge, Chronicle, Help, Death, Neishi }
        Win _win;
        public bool AnyWindow => _win != Win.None || WorldMap.IsOpen;

        WorldRuntime W => WorldRuntime.I;
        Agent P => W.Player;
        WorldSim S => W.Sim;

        // 事件滚动、横幅
        readonly List<(float t, string s, bool imp)> _feed = new List<(float, string, bool)>();
        string _banner; float _bannerUntil;
        readonly Queue<Agent> _discReq = new Queue<Agent>();
        string _deathText;

        // 与人交谈
        Agent _npc; string _npcSay = "";
        readonly Dictionary<int, long> _talked = new Dictionary<int, long>(), _taught = new Dictionary<int, long>();
        // 交互提示
        string _prompt; NpcBody _nearNpc; HerbItem _nearHerb; OreSpot _nearOre; GroundItem _nearGround;
        Crop _nearCrop; FoodKind? _nearWild;   // 脚边的庄稼；脚下这一格成熟的野谷 / 野果

        Vector2 _scroll, _scroll2;
        int _bagTab;
        GUIStyle _lbl, _small, _title, _btn, _box, _head, _red;
        bool _cursorFree;

        public void Banner(string s, float secs = 3) { _banner = s; _bannerUntil = Time.time + secs; }
        public void OnEvent(WorldEvent ev)
        {
            if (P == null) return;
            bool mine = ev.AgentId == P.Id || ev.Text.Contains(P.Name);
            if (!ev.Important && !mine) return;
            _feed.Add((Time.time, $"[{ev.Tick / 12}年{ev.Tick % 12 + 1}月] {ev.Text}", mine));
            if (_feed.Count > 8) _feed.RemoveAt(0);
        }
        public void AskTakeDisciple(Agent s) { if (!_discReq.Contains(s)) _discReq.Enqueue(s); }
        public void ShowDeath(Agent dead, Agent killer)
        {
            string how = killer != null ? $"死于 {killer.Name}（{killer.RealmName}）之手" : dead.Cause == "breakthrough" ? "冲关失败，身死道消" : dead.Cause == "starve" ? "断粮饿死" : dead.Cause == "childbirth" ? "死于分娩" : "寿元耗尽，坐化";
            _deathText = $"{dead.Name}，{dead.TalentLabel}，{dead.RealmName}，享年 {(int)dead.Age} 岁，{how}。\n\n身上的灵气散回天地，随身之物散落原地。\n\n世界照常运转。";
            Open(Win.Death);
        }

        void Open(Win w)
        {
            var old = _win;
            // 左上角的修行 HUD 也收起；要在内视 Enter 之前恢复，免得内视存下的是「已收起」
            if (Big(w) && !Big(old)) { _qiHud = W.Qi.showHud; W.Qi.showHud = false; }
            else if (!Big(w) && Big(old)) W.Qi.showHud = _qiHud;
            if (w == Win.Trade && old != Win.Trade) ClearOffer();
            bool craftOld = old == Win.Alchemy || old == Win.Forge, craftNew = w == Win.Alchemy || w == Win.Forge;
            if (craftOld && w != old) W.Craft.Exit();
            if (old == Win.Neishi && w != old) W.Neishi.Exit();
            if (craftNew && w != old && !W.Craft.Enter(w == Win.Alchemy ? PlayerCraft.Kind.Alchemy : PlayerCraft.Kind.Forge, out var why))
            {
                Banner(why, 2.5f);
                w = Win.None;
            }
            if (w == Win.Neishi && w != old && !W.Neishi.Enter(out var why2))
            {
                Banner(why2, 2.5f);
                w = Win.None;
            }
            _win = w; _scroll = Vector2.zero;
        }
        // 居中的大窗口：打开时收起 HUD、名牌、消息栏，免得透过窗口叠字
        static bool Big(Win w) => w == Win.Bag || w == Win.Npc || w == Win.Trade || w == Win.Chronicle || w == Win.Help;
        bool _qiHud = true;
        public void OpenCraft(PlayerCraft.Kind k) => Open(k == PlayerCraft.Kind.Alchemy ? Win.Alchemy : Win.Forge);
        public void CloseCraft() { if (_win == Win.Alchemy || _win == Win.Forge) Open(Win.None); }
        public void OpenNeishi() => Open(Win.Neishi);
        public void OpenTrade(Agent a) { _npc = a; Open(Win.Trade); }
        // 测试用：替玩家勾选要换的东西
        public void TradePick(HerbItem give, HerbItem take) { _giveH.Clear(); _takeH.Clear(); if (give != null) _giveH.Add(give); if (take != null) _takeH.Add(take); }
        public void CloseNeishi() { if (_win == Win.Neishi) Open(Win.None); }
        public void CloseAll() => Open(Win.None);   // 测试用

        // ---------- 每帧：按键 ----------
        void Update()
        {
            long __t = Perf.Now();
            try {
            if (W == null || S == null || P == null) return;
            var kb = Keyboard.current;
            UpdateCursor();
            if (kb == null) return;
            if (_win == Win.Death)
            {
                if (kb.enterKey.wasPressedThisFrame) Reincarnate();
                return;
            }
            if (kb.escapeKey.wasPressedThisFrame && _win != Win.None) { Open(Win.None); return; }
            if (kb.tabKey.wasPressedThisFrame) Toggle(Win.Bag);
            if (kb.kKey.wasPressedThisFrame) Toggle(Win.Alchemy);
            if (kb.lKey.wasPressedThisFrame) Toggle(Win.Forge);
            if (kb.mKey.wasPressedThisFrame) Toggle(Win.Chronicle);
            if (kb.hKey.wasPressedThisFrame) Toggle(Win.Help);
            if (kb.vKey.wasPressedThisFrame) Toggle(Win.Neishi);
            if (_discReq.Count > 0)
            {
                var s = _discReq.Peek();
                if (!s.Alive || S.LiveMaster(s) != null) _discReq.Dequeue();
                else if (kb.yKey.wasPressedThisFrame) { _discReq.Dequeue(); S.Apprentice(s, P); Banner($"{s.Name} 拜入你门下", 3); }
                else if (kb.nKey.wasPressedThisFrame) { _discReq.Dequeue(); WorldSim.AddTrust(s, P, -0.1f); }
            }
            FindNearby();
            if (_win == Win.None && kb.fKey.wasPressedThisFrame) Interact();
            if (_win == Win.None && kb.gKey.wasPressedThisFrame) EatNow();
                    } finally { Perf.Done("界面逻辑", __t); }
        }

        void Toggle(Win w) => Open(_win == w ? Win.None : w);

        void Reincarnate() { W.Reincarnate(); Open(Win.None); _feed.Clear(); }

        // 打开窗口时放出鼠标、停止转镜头；关上时锁回
        void UpdateCursor()
        {
            bool free = AnyWindow;
            if (free == _cursorFree) return;
            _cursorFree = free;
            Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = free;
            var inp = W.PlayerT.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "StarterAssetsInputs");
            if (inp == null) return;
            var t = inp.GetType();
            t.GetField("cursorLocked")?.SetValue(inp, !free);
            t.GetField("cursorInputForLook")?.SetValue(inp, !free);
            t.GetField("look")?.SetValue(inp, Vector2.zero);
        }

        void FindNearby()
        {
            _nearNpc = null; _nearHerb = null; _nearOre = null; _nearGround = null; _nearCrop = null; _nearWild = null; _prompt = null;
            if (W.PlayerDead) return;
            var p = W.PlayerT.position;
            float bd = 4 * 4;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null) continue;
                float d = (b.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; _nearNpc = b; }
            }
            if (_nearNpc != null) { _prompt = S.IsDown(_nearNpc.A) ? $"F　搜 {_nearNpc.A.Name} 的身（倒地，无力抵抗）" : $"F　与 {_nearNpc.A.Name}（{_nearNpc.A.RealmName}）交谈"; return; }
            // 地上的东西（死者散落、别人放下的）：一格之内
            float gd = WorldSim.Reach;
            foreach (var g in S.Ground)
            {
                float d = Mathf.Sqrt((g.X + 0.5f - P.X) * (g.X + 0.5f - P.X) + (g.Y + 0.5f - P.Y) * (g.Y + 0.5f - P.Y));
                if (d <= gd) { gd = d; _nearGround = g; }
            }
            if (_nearGround != null)
            {
                int n = S.Ground.Count(g => g.X == _nearGround.X && g.Y == _nearGround.Y);
                _prompt = $"F　拾起地上的{ThingName(_nearGround.Thing)}{(n > 1 ? $"（此处共 {n} 件）" : "")}";
                return;
            }
            _nearHerb = W.Markers.NearestHerb(p, 2.5f);
            if (_nearHerb != null)
            {
                var h = _nearHerb;
                _prompt = $"F　采摘 {(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药·{Herbs.Get(h.Sp).Name}（药力 {h.P:F0}，你能吸收 {WorldSim.HerbShare(P, h) * 100:F0}%）";
                return;
            }
            _nearOre = W.Markers.NearestOre(p, 2.5f);
            if (_nearOre != null) { _prompt = $"F　采集 {Materials.Get(_nearOre.MatId).Name} ×{_nearOre.N}（随身 {WorldSim.OreUnits(P)} 份）"; return; }
            // 庄稼：一格之内（谁种的不管，地和庄稼归谁不设规则）
            float cd = WorldSim.Reach;
            foreach (var c in S.Crops)
            {
                if (c.Gone) continue;
                float d = Mathf.Sqrt((c.X + 0.5f - P.X) * (c.X + 0.5f - P.X) + (c.Y + 0.5f - P.Y) * (c.Y + 0.5f - P.Y));
                if (d <= cd) { cd = d; _nearCrop = c; }
            }
            if (_nearCrop != null)
            {
                var c = _nearCrop;
                _prompt = c.Ripe ? $"F　收割庄稼（约 {c.Yield:F0} 斤）" : $"F　照料庄稼（已长 {c.Grown:F0} 个月{(c.TendTick == S.Tick ? "，本月已照料" : "")}）";
                return;
            }
            // 身边（ForageR 格内）成熟的野谷、野果：一个月能踏遍这一片
            if (!WorldField.InMap((int)P.X, (int)P.Y)) return;
            foreach (var k in new[] { FoodKind.Fruit, FoodKind.Grain, FoodKind.Root })
            {
                float ripe = S.ForageRipe(P.X, P.Y, k);
                if (ripe < 1) continue;
                _nearWild = k;
                _prompt = $"F　采集{FoodName(k)}（方圆 {WorldSim.ForageR * WorldField.CellMeters:F0} 米内{(k == FoodKind.Root ? "可挖" : "成熟")} {ripe:F0} 斤，本月还能采 {Mathf.Max(0, S.GatherCap(P) - P.Gathered):F0} 斤）";
                return;
            }
        }
        static string FoodName(FoodKind k) => k == FoodKind.Grain ? "野谷" : k == FoodKind.Fruit ? "野果" : "块根";

        // 吃东西（G）：吃随身食物，补够这个月的需要（连同亏空），野果不耐放先吃
        public void EatNow()
        {
            float need = WorldSim.Need(P);
            if (need <= 0) { Banner("已辟谷，不必进食", 2); return; }
            float want = need - P.Eaten + P.Deficit;
            if (want <= 0.01f) { Banner("这个月已经吃饱了", 2); return; }
            if (P.Foods.Count == 0) { Banner("身上没有吃的：走到成熟的野谷、野果旁按 F 采集，或收割庄稼", 3); return; }
            W.SyncManaToSim();   // 食物所含灵气会被吸进体内
            float ate = 0;
            foreach (var f in P.Foods.OrderBy(f => f.Kind == FoodKind.Fruit ? 0 : f.Kind == FoodKind.Root ? 1 : 2).ToList())
            {
                if (want - ate <= 0.01f) break;
                ate += S.Eat(P, f, want - ate);
            }
            W.SyncManaFromSim();
            Banner(ate > 0 ? $"吃了 {ate:F0} 斤{(P.Eaten >= need ? "，这个月吃饱了" : $"，还差 {need - P.Eaten:F0} 斤")}" : "吃不下", 2.5f);
        }

        // 冲关：什么时候冲由玩家自己决定；成败是天道（模拟层 TryBreakthrough）
        public void TryBreak()
        {
            W.SyncManaToSim();
            int before = P.Realm;
            var r = S.TryBreakthrough(P);
            if (P.Alive && !W.PlayerDead) { W.SyncCaps(); W.Qi.shenshiCap = P.Shenshi; }   // 境界、容量、存量都可能变了
            Banner(r switch
            {
                WorldSim.BreakResult.Success => $"突破！{WorldSim.RealmNames[before]} → {P.RealmName}",
                WorldSim.BreakResult.Failed => before == 0 ? "冲击筑基失败，体内灵气散去一半" : before == 1 ? "结丹失败，丹田灵气溃散一半，折寿五年" : "冲击元婴失败，金丹受损，折寿二十年",
                WorldSim.BreakResult.Died => "冲关失败，身死道消",
                _ => "火候未到，冲不得",
            }, 4);
        }

        void Interact()
        {
            if (_nearNpc != null) { _npc = _nearNpc.A; _npcSay = S.IsDown(_npc) ? "（倒在地上，无力抵抗）" : Greeting(_npc); Open(Win.Npc); return; }
            if (_nearGround != null)
            {
                var g = _nearGround;
                if (S.PickUp(P, g)) Banner($"拾起{ThingName(g.Thing)}", 2);
                else Banner(S.IsDown(P) ? "你倒在地上，动弹不得" : "拾不起来", 2);
                return;
            }
            if (_nearHerb != null)
            {
                var h = _nearHerb;
                if (h.Age < 1) { Banner("这株灵药刚冒头，药力尚浅", 2); }
                if (S.PickHerb(P, h)) { W.Markers.Remove(h); Banner($"采得 {(int)h.Age} 年{WuXing.Names[(int)h.E]}属性灵药（药力 {h.P:F0}）", 2.5f); }
                return;
            }
            if (_nearOre != null)
            {
                var o = _nearOre;
                int n = S.PickOre(P, o);
                W.Markers.Refresh(o);
                Banner(n > 0 ? $"采得 {Materials.Get(o.MatId).Name} ×{n}" : "没采到", 2.5f);
                return;
            }
            if (_nearCrop != null)
            {
                var c = _nearCrop;
                if (c.Ripe) { var f = S.Reap(P, c); Banner(f != null ? $"收得谷 {f.Jin:F0} 斤" : "这个月力气用尽了，下个月再收", 2.5f); }
                else Banner(S.Tend(P, c) ? "照料了庄稼（春夏有人照料，收成更好）" : "够不着", 2);
                return;
            }
            if (_nearWild != null)
            {
                var k = _nearWild.Value;
                var f = S.Gather(P, k, S.GatherCap(P) - P.Gathered);
                Banner(f != null ? $"采得{FoodName(k)} {f.Jin:F0} 斤（G 吃东西）" : "这个月力气用尽了，下个月再采", 2.5f);
            }
        }

        // 身外之物的名字（搜身、地上的东西用）
        static string ThingName(object t) => t switch
        {
            HerbItem h => $" {(int)h.Age} 年{Herbs.Get(h.Sp).Name}（药力 {h.P:F0}）",
            OreStack o => $" {Materials.Get(o.Id).Name}×{o.N}",
            Pill p => $"丹药「{p.Kind}」",
            ArtItem it => $"法宝 {it.Label}",
            Food f => $" {(f.Kind == FoodKind.Grain ? "谷" : f.Kind == FoodKind.Fruit ? "野果" : "块根")} {f.Jin:F0} 斤",
            JadeSlip j => $"玉简（{j.Writer} 所写）",
            _ => "东西",
        };

        // 搜身：倒地者身上的东西，一次拿一件
        void SearchWin(Agent a)
        {
            GUILayout.Label($"{a.Name}（{a.RealmName}）倒在地上，无力抵抗。灵气是他自身的，拿不走；身外之物可以拿。", _lbl);
            GUILayout.Space(6);
            var things = a.Bag.Cast<object>().Concat(a.Ores).Concat(a.Pills).Concat(a.Arts).Concat(a.Foods).Concat(a.Slips).ToList();
            _scroll = GUILayout.BeginScrollView(_scroll);
            foreach (var t in things)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ThingName(t).Trim(), _lbl);
                if (Btn("拿走", 70)) { if (S.Take(P, a, t)) Banner($"从 {a.Name} 身上拿走{ThingName(t)}", 2); else Banner("拿不到（离得太远，或你自己动弹不得）", 2); }
                GUILayout.EndHorizontal();
            }
            if (things.Count == 0) GUILayout.Label("身上什么都没有。", _lbl);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (Btn("取其性命")) { Open(Win.None); S.KillLoser(a, P); Banner($"你结果了 {a.Name}，随身之物散落在地", 4); }
            if (Btn("离开")) Open(Win.None);
            GUILayout.EndHorizontal();
        }

        // ---------- 与人交谈 ----------
        static string TrustWord(float t) => t < -0.5f ? "仇视" : t < -0.1f ? "嫌恶" : t < 0.1f ? "陌生" : t < 0.3f ? "面熟" : t < 0.6f ? "交好" : "至交";
        static string Traits(Agent a)
        {
            var l = new List<string>();
            l.Add(a.Traits.Aggr > 0.45f ? "好斗" : a.Traits.Aggr < 0.12f ? "温和" : "平和");
            if (a.Traits.Social > 0.7f) l.Add("健谈");
            if (a.Traits.Greed > 0.7f) l.Add("贪利"); else if (a.Traits.Greed < 0.3f) l.Add("淡泊");
            l.Add(a.Traits.Caution > 0.7f ? "谨慎" : a.Traits.Caution < 0.35f ? "莽撞" : "稳重");
            return string.Join("、", l);
        }
        string Greeting(Agent a)
        {
            float t = WorldSim.GetTrust(a, P);
            if (t < -0.3f) return "（冷冷看着你，手按在腰间）";
            if (S.LiveMaster(P) == a) return "徒儿，修行可有进益？";
            if (S.LiveMaster(a) == P) return "师父。";
            return t > 0.3f ? $"原来是{P.Name}道友。" : "道友有何贵干？";
        }

        void Talk(Agent a)
        {
            if (_talked.TryGetValue(a.Id, out var tk) && tk == S.Tick) { _npcSay = "（他似乎没什么想说的了，过些时日再来）"; return; }
            _talked[a.Id] = S.Tick;
            float t = WorldSim.GetTrust(a, P);
            if (t < -0.3f) { _npcSay = "（一言不发）"; WorldSim.AddTrust(a, P, 0.01f); return; }
            WorldSim.AddTrust(a, P, 0.02f + 0.05f * a.Traits.Social);
            WorldSim.AddTrust(P, a, 0.03f);
            var opts = new List<string>();
            float vis = WorldSim.RealmVision[a.Realm];
            // 灵药消息（有几分交情才说）
            if (t >= 0.1f)
            {
                var h = S.Herbs.Where(x => Mathf.Abs(x.X - a.X) < vis && Mathf.Abs(x.Y - a.Y) < vis && x.Age >= 3).OrderByDescending(x => x.P).FirstOrDefault();
                if (h != null) opts.Add($"听说{W.Direction(P.X, P.Y, h.X + 0.5f, h.Y + 0.5f)}长着一株 {(int)h.Age} 年的{WuXing.Names[(int)h.E]}属性灵药，药力不浅。");
            }
            // 灵脉：按你的灵根指路
            int best = -1; float be = 0;
            for (int e = 0; e < 5; e++) if (P.Eff[e] > be) { be = P.Eff[e]; best = e; }
            var vein = S.Field.Veins.Where(v => (int)v.E == best).OrderBy(v => (v.X - P.X) * (v.X - P.X) + (v.Y - P.Y) * (v.Y - P.Y)).FirstOrDefault();
            if (vein != null) opts.Add($"看你身上的气息，修的是{WuXing.Names[best]}属性。{W.Direction(P.X, P.Y, vein.X + 0.5f, vein.Y + 0.5f)}有条{WuXing.Names[best]}脉，那里灵气最浓。");
            // 危险人物
            Agent danger = null;
            S.ForNear(a.X, a.Y, 30, c => { if (c != a && !c.IsPlayer && c.Realm > P.Realm && c.Traits.Aggr > 0.45f && (danger == null || c.Realm > danger.Realm)) danger = c; });
            if (danger != null) opts.Add($"小心 {danger.Name}（{danger.RealmName}），此人出手狠辣，常在{W.Direction(P.X, P.Y, danger.X, danger.Y)}一带。");
            // 自己
            var m = S.LiveMaster(a);
            opts.Add($"我修行 {(int)(a.Age - 15)} 年，如今{a.RealmName}。{(m != null ? $"家师是 {m.Name}（{m.RealmName}）。" : "无师无门，独自摸索。")}{(S.DiscipleCount(a) > 0 ? $"门下有 {S.DiscipleCount(a)} 名弟子。" : "")}");
            if (a.Bag.Any(h => WorldSim.HerbShare(a, h) < 0.3f)) opts.Add("我手上有几株用不上的灵药，你要不要看看？");
            if (a.Arts.Count > 0 && t > 0.3f) opts.Add($"我这件{a.Arts[0].Label}是 {a.Arts[0].Maker} 所炼，斗法时颇为得力。");
            _npcSay = opts[Random.Range(0, opts.Count)];
        }

        void AskTeach(Agent a)
        {
            bool close = S.LiveMaster(P) == a || WorldSim.GetTrust(a, P) > 0.6f;
            if (!close) { _npcSay = $"交情未到，岂能轻传？（需拜他为师，或他对你的信任到 0.60；现在 {WorldSim.GetTrust(a, P):F2}）"; return; }
            if (_taught.TryGetValue(a.Id, out var y) && y == S.Year) { _npcSay = "今年已传过你了，先回去好生参悟。"; return; }
            _taught[a.Id] = S.Year;
            foreach (var k in a.Techs)
                if (P.Techs.All(x => x.Id != k.Id) && S.LearnTech(P, k.Id, 0.2f, a.Name)) { _npcSay = $"{a.Name} 传你功法「{S.TechOf(k)?.Name}」。（熟练 20%，每月自行修习）"; return; }
            foreach (var r in a.Recipes)
                if (S.LearnRecipe(P, r, r.Score * 0.5f, a.Name)) { _npcSay = $"{a.Name} 传你丹方：{WorldSim.RecipeText(r)}"; return; }
            foreach (var d in a.Designs)
                if (S.LearnDesign(P, d, d.Score * 0.5f, a.Name)) { _npcSay = $"{a.Name} 传你器方：{WorldSim.DesignText(d)}"; return; }
            _npcSay = a.Techs.Count + a.Recipes.Count + a.Designs.Count == 0 ? "我自己尚无心得，无从传你。" : "我所知的，你都会了。";
        }

        // ---------- 炼丹炉（规则与 3D 场面在 PlayerCraft） ----------
        readonly Dictionary<string, int> _alcSel = new Dictionary<string, int>();
        bool _alcRules;

        // ---------- 炼器台 ----------
        readonly Dictionary<string, int> _frgSel = new Dictionary<string, int>();
        ShapeKind _shape = ShapeKind.Rod;
        ArtTemplate _tpl = ArtTemplate.Emit;
        float _power = 10;
        string _artName = "";
        Design CurDesign()
        {
            var d = new Design { Shape = _tpl == ArtTemplate.Formation ? ShapeKind.Block : _shape, Template = _tpl, Power = Mathf.RoundToInt(_power) };
            foreach (var kv in _frgSel) if (kv.Value > 0) d.Parts.Add((kv.Key, kv.Value));
            return d;
        }
        void DoForge()
        {
            var d = CurDesign();
            if (d.Parts.Count == 0) { W.Craft.FrgMsg = "先选材料"; return; }
            _frgSel.Clear();
            W.Craft.BeginForge(d, _artName);
        }

        // ---------- 绘制 ----------
        void Styles()
        {
            if (_lbl != null) return;
            _lbl = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
            _lbl.normal.textColor = Color.white;
            _small = new GUIStyle(_lbl) { fontSize = 13 };
            _title = new GUIStyle(_lbl) { fontSize = 19, fontStyle = FontStyle.Bold };
            _head = new GUIStyle(_lbl) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _red = new GUIStyle(_lbl); _red.normal.textColor = new Color(1, 0.45f, 0.4f);
            _btn = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            _box = new GUIStyle(GUI.skin.box);
            var tex = new Texture2D(1, 1); tex.SetPixel(0, 0, new Color(0.05f, 0.06f, 0.08f, 0.82f)); tex.Apply();
            _box.normal.background = tex;
        }

        void OnGUI()
        {
            long __t = Perf.Now();
            try {
            if (W == null || S == null || P == null) return;
            Styles();
            if (_win != Win.Death)
            {
                bool big = Big(_win);
                if (_win == Win.Neishi) NeishiHover();
                else if (!big) { NameTags(); Hud(); }
                CombatHud();
                if (_win != Win.Neishi && !big) Feed();
                if (_prompt != null && _win == Win.None) Center(Screen.height - 110, _prompt, 15);
                if (_discReq.Count > 0) Center(Screen.height - 150, $"{_discReq.Peek().Name}（{_discReq.Peek().RealmName}）想拜你为师　Y 收下　N 婉拒", 16);
                if (_banner != null && Time.time < _bannerUntil) Center(90, _banner, 20);
                if (W.Combat.Active || W.Combat.Charge > 0) Center(Screen.height / 2 - 12, "+", 22);
            }
            switch (_win)
            {
                case Win.Bag: Window("储物袋（Tab 关闭）", 720, 600, BagWin); break;
                case Win.Npc: Window(_npc?.Name ?? "", 620, 470, NpcWin); break;
                case Win.Trade: Window($"与 {_npc?.Name} 交易", 860, 560, TradeWin); break;
                case Win.Alchemy: SidePanel("炼丹炉（K 离开）", AlchemyHead, AlchemyWin); break;
                case Win.Forge: SidePanel("炼器台（L 离开）", ForgeHead, ForgeWin); break;
                case Win.Chronicle: Window("大事记（M 关闭）", 900, 640, ChronicleWin); break;
                case Win.Help: Window("帮助（H 关闭）", 760, 600, HelpWin); break;
                case Win.Death: Window("身死道消", 560, 330, DeathWin); break;
                case Win.Neishi: SidePanel("内视（V 退出）", NeishiHead, NeishiWin, 12); break;   // 内视时左上 HUD 已收起
            }
                    } finally { Perf.Done("界面", __t); }
        }

        void Center(float y, string s, int size)
        {
            var st = new GUIStyle(_lbl) { fontSize = size, alignment = TextAnchor.MiddleCenter };
            var r = new Rect(0, y, Screen.width, size + 12);
            var sh = new GUIStyle(st); sh.normal.textColor = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, sh);
            GUI.Label(r, s, st);
        }

        // 炼丹、炼器：面板靠左，右边留给 3D 场面
        //   header：按钮、结果、操作提示（总在上面，窗口再小也看得到）；body：可滚动的选料区
        Vector2 _panelScroll;
        void SidePanel(string title, System.Action header, System.Action body, float top = 62)
        {
            var r = new Rect(12, top, 420, Screen.height - top - 64);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 12, r.y + 10, r.width - 24, r.height - 20));
            GUILayout.Label(title, _title);
            header();
            GUILayout.Space(4);
            _panelScroll = GUILayout.BeginScrollView(_panelScroll);
            body();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void Window(string title, float w, float h, System.Action body)
        {
            w = Mathf.Min(w, Screen.width - 40); h = Mathf.Min(h, Screen.height - 40);
            var r = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(title, _title);
            body();
            GUILayout.EndArea();
        }

        void NameTags()
        {
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null) continue;
                var p = b.LabelPos;
                float d = Vector3.Distance(p, cam.transform.position);
                if (d > 40) continue;
                var sp = cam.WorldToScreenPoint(p);
                if (sp.z <= 0) continue;
                float t = WorldSim.GetTrust(b.A, P);
                var st = new GUIStyle(_head);
                st.normal.textColor = b.A.InRealtimeDuel ? new Color(1, 0.4f, 0.35f) : t > 0.3f ? new Color(0.6f, 1, 0.6f) : t < -0.2f ? new Color(1, 0.6f, 0.4f) : new Color(0.92f, 0.92f, 0.92f);
                string rel = S.LiveMaster(P) == b.A ? "·师父" : S.LiveMaster(b.A) == P ? "·弟子" : "";
                GUI.Label(new Rect(sp.x - 100, Screen.height - sp.y - 10, 200, 20), $"{b.A.Name}·{b.A.RealmName}{rel}", st);
            }
        }

        void Hud()
        {
            var a = P;
            var lines = new List<string>();
            int mon = (int)(S.Tick % 12) + 1;
            lines.Add($"<b>第 {S.Year} 年 {mon} 月</b>{(a.Meditating ? "　<color=#ffd27a>【打坐中·光阴 ×6】</color>" : "")}{(W.Lives > 1 ? $"　第 {W.Lives} 世" : "")}");
            lines.Add($"<b>{a.Name}</b>　{a.RealmName}　{a.TalentLabel}");
            lines.Add($"年 {(int)a.Age} / 寿元 {(int)a.Life}　神识 {a.Shenshi:F0}");
            if (a.Realm == 0) lines.Add(XueLine(a));
            else if (a.Realm == 1) lines.Add($"肉身灵气浓度 ρ {a.Rho:F2}/{WorldSim.Rho1:F0}　丹田 {a.Dantian:F0}/{WorldSim.DanBase:F0}（结丹）");
            else if (a.Realm == 2) lines.Add($"ρ {a.Rho:F2}/{WorldSim.Rho2:F0}　金丹 {a.Core:F0}/{WorldSim.YingBase:F0}（结婴）");
            else lines.Add($"元婴已成　ρ {a.Rho:F2}");
            var here = new List<string>();
            for (int e = 0; e < 5; e++) if (a.Counts[e] > 0) here.Add($"{WuXing.Names[e]}{S.Field.At((int)a.X, (int)a.Y, (Element)e):F1}");
            lines.Add($"脚下灵气（你能吸的）：{string.Join(" ", here)}　上月吸纳 {a.LastGain:F1}");
            lines.Add($"灵力 {W.Qi.PoolSum:F0}/{W.Qi.CapSum:F0}　当前属性 {WuXing.Names[W.Qi.CurElem]}（T 切换）");
            float need = WorldSim.Need(a);
            if (need > 0) lines.Add($"饥饱：本月已吃 {a.Eaten:F0}/{need:F0} 斤　储备 {a.Reserve:F0}{(a.Deficit > 0 ? $"　<color=#ff8866>亏空 {a.Deficit:F0}（满 {need:F0} 饿死）</color>" : "")}　随身食物 {a.Foods.Sum(f => f.Jin):F0} 斤（G 吃）");
            if (S.BreakReady(a)) lines.Add("<color=#ffd27a>火候已到，可以冲关：V 内视，点「冲关」</color>");
            if (a.Toxin > 0.5f || a.Tolerance > 0.05f) lines.Add($"丹毒 {a.Toxin:F0}（拖慢修炼）　耐药 {a.Tolerance:F1}");
            var m = S.LiveMaster(a); int dn = S.DiscipleCount(a);
            if (m != null || dn > 0) lines.Add($"{(m != null ? $"师父 {m.Name}（{m.RealmName}）" : "")}{(dn > 0 ? $"　弟子 {dn} 人" : "")}");
            lines.Add("<size=12>R 打坐　V 内视　F 交互　G 吃　Tab 储物袋　K 炼丹　L 炼器　M 大事记　B 世界俯视　H 帮助</size>");
            float w = 470, h = lines.Count * 21 + 16;
            var r = new Rect(Screen.width - w - 12, 10, w, h);
            GUI.Box(r, GUIContent.none, _box);
            float y = r.y + 8;
            foreach (var l in lines) { GUI.Label(new Rect(r.x + 10, y, w - 20, 22), l, _small); y += 21; }
        }

        // 练气期的开窍进度（HUD 一行）
        string XueLine(Agent a)
        {
            if (a.Mortal) return "凡人，无亲近窍穴";
            if (a.Opened == 0) { float f = 0; foreach (var v in a.XueFill) f += v; return $"尚未引气入体：打坐时脚下灵气慢慢灌进亲近窍穴（已灌 {f:F1}）"; }
            string head = $"已开 {a.Opened} / 亲近 {Meridians.Affine(a.XueElem)}　容量 {a.CapSum:F0}/{WorldSim.Z:F0}（筑基）";
            return S.CanTarget(a, a.XueTarget) ? $"{head}　冲「{Meridians.Names[a.XueTarget]}」 灵气 {a.Qi:F0}/还需 {S.PushNeed(a, a.XueTarget):F0}" : $"{head}　未选窍穴（打坐后自动选穴）";
        }

        void Bar(Rect r, float v, float max, Color c, string label)
        {
            GUI.Box(r, GUIContent.none, _box);
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(max > 0 ? v / max : 0), r.height - 4), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(r.x + 6, r.y, r.width, r.height), label, _small);
        }

        void CombatHud()
        {
            var c = W.Combat;
            if (!c.Active && c.PlayerHp >= c.PlayerHpMax - 0.5f && c.Shield <= 0 && c.Charge <= 0) return;
            float x = Screen.width / 2 - 200, y = Screen.height - 90;
            Bar(new Rect(x, y, 400, 20), c.PlayerHp, c.PlayerHpMax, new Color(0.8f, 0.2f, 0.2f), $"肉身 {c.PlayerHp:F0}/{c.PlayerHpMax:F0}");
            if (c.Shield > 0) Bar(new Rect(x, y - 24, 400, 16), c.Shield, P.Shenshi * 1.2f, Fx.ElemColor(W.Qi.CurElem), $"护体 {c.Shield:F0}");
            if (c.Charge > 0) Bar(new Rect(x, y + 24, 400, 14), c.Charge, P.Shenshi * 3, Fx.ElemColor(W.Qi.CurElem), $"凝气 {c.Charge:F0}");
            // 对手血条：左侧（右上角是修行面板）
            float fy = 70;
            foreach (var f in c.Foes)
            {
                if (f.Done) continue;
                Bar(new Rect(12, fy, 340, 18), f.Hp, f.HpMax, new Color(0.85f, 0.45f, 0.2f), $"{f.A.Name}（{f.A.RealmName}）{(f.Fleeing ? "遁走中" : "")}{(f.Shield > 0 ? $"　护体{WuXing.Names[f.ShieldE]} {f.Shield:F0}" : "")}");
                fy += 22;
            }
            if (!string.IsNullOrEmpty(c.LastHit)) GUI.Label(new Rect(Screen.width / 2 - 200, y - (c.Shield > 0 ? 48 : 24), 400, 20), c.LastHit, _small);
        }

        void Feed()
        {
            float y = Screen.height - 30;
            for (int i = _feed.Count - 1; i >= 0; i--)
            {
                var (t, s, mine) = _feed[i];
                float age = Time.time - t;
                if (age > 25) continue;
                var st = new GUIStyle(_small);
                st.normal.textColor = new Color(mine ? 1f : 0.85f, mine ? 0.85f : 0.88f, mine ? 0.5f : 0.92f, Mathf.Clamp01(1.5f - age / 20));
                GUI.Label(new Rect(14, y - 20, 900, 22), s, st);
                y -= 21;
            }
        }

        bool Btn(string s, float w = 0) => w > 0 ? GUILayout.Button(s, _btn, GUILayout.Width(w)) : GUILayout.Button(s, _btn);

        // ---------- 储物袋 ----------
        void BagWin()
        {
            _bagTab = GUILayout.Toolbar(_bagTab, new[] { $"灵药 {P.Bag.Count}", $"丹药 {P.Pills.Count}", $"矿材 {WorldSim.OreUnits(P)}", $"法宝 {P.Arts.Count}", $"功法 {P.Techs.Count}", "丹方·器方", $"食物 {P.Foods.Sum(f => f.Jin):F0} 斤" }, _btn);
            GUILayout.Space(6);
            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_bagTab == 0)
            {
                GUILayout.Label($"耐药 {P.Tolerance:F1}：连服药效递减（每颗/株 ÷ (1+耐药)），每年消退 0.6。吸收不了的属性散回天地。", _small);
                foreach (var h in P.Bag.OrderByDescending(x => WorldSim.HerbWorth(P, x)).ToList())
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{(int)h.Age} 年 {WuXing.Names[(int)h.E]}·{Herbs.Get(h.Sp).Name}　药力 {h.P:F0}　你能吸收 {WorldSim.HerbShare(P, h) * 100:F0}%（≈{WorldSim.HerbWorth(P, h) / (1 + P.Tolerance):F0} 灵气）　折 {WorldSim.HerbUnits(h)} 份药材", _lbl);
                    if (Btn("服用", 70)) { P.Bag.Remove(h); W.SyncManaToSim(); float g = S.Consume(P, h); W.SyncManaFromSim(); Banner($"吸纳灵气 {g:F0}", 2); }
                    GUILayout.EndHorizontal();
                }
                if (P.Bag.Count == 0) GUILayout.Label("空。灵脉附近会长出灵药（发光的植物），走近按 F 采摘。年份越久药力越足——但别人也盯着。", _lbl);
            }
            else if (_bagTab == 1)
            {
                foreach (var g in P.Pills.GroupBy(x => x).ToList())
                {
                    var p = g.Key; var eff = Furnace.Take(p, P.LG);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"「{p.Kind}」×{g.Count()}　每颗灵气 {p.Total:F0}　杂质(丹毒) {p.Imp:F1}　对你净得 {eff.Net:F0}{(eff.Harm > 0 ? $"　伤经脉 {eff.Harm:F0}" : "")}", _lbl);
                    if (Btn("服用", 70)) { P.Pills.Remove(p); W.SyncManaToSim(); var r = S.EatPill(P, p); W.SyncManaFromSim(); Banner($"服下「{p.Kind}」：吸纳 {r.Gained:F0}，丹毒 +{r.Toxin:F1}{(r.Harm > 0 ? $"，折寿 {r.Harm * 0.1f:F1} 年" : "")}", 3); }
                    GUILayout.EndHorizontal();
                }
                if (P.Pills.Count == 0) GUILayout.Label("空。按 K 开炉炼丹。", _lbl);
            }
            else if (_bagTab == 2)
            {
                foreach (var o in P.Ores)
                {
                    var m = Materials.Get(o.Id);
                    GUILayout.Label($"{m.Name} ×{o.N}　（{WuXing.Names[(int)WorldSim.OreElem(o.Id)]}　灵容 {m.Cap}　灵导 {m.Conduct:F2}　熔点 {m.Melt}°）", _lbl);
                }
                if (P.Ores.Count == 0) GUILayout.Label("空。灵脉附近有发光晶簇的石头，走近按 F 采集。按 L 炼器。", _lbl);
            }
            else if (_bagTab == 3)
            {
                foreach (var it in P.Arts.ToList())
                {
                    int e = P.Dominant;
                    GUILayout.BeginHorizontal();
                    string use = it.Template == ArtTemplate.Emit ? "　斗法按 1 放出" : it.Template == ArtTemplate.Force ? "　按 2 开关（御风加速）" : it.Template == ArtTemplate.Formation ? (P.Formation?.Item == it ? "　已布阵" : "") : "";
                    GUILayout.Label($"{it.Label}（{it.Maker} 炼）　存灵 {it.Stored:F0}/{it.Art.CapByElem[e]:F0}　品质 {it.Art.Quality * 100:F0}%{use}", _lbl);
                    if (Btn("灌注", 60))
                    {
                        W.SyncManaToSim(); float before = P.Qi;
                        S.ChargeArt(P, it, 1f);
                        W.SyncManaFromSim();
                        Banner($"灌注 {(before - P.Qi) * WorldSim.ManaToDuel:F0} 灵力", 2);
                    }
                    if (it.Template == ArtTemplate.Formation && Btn("在此布阵", 90)) { S.LayFormation(P, it, P.X, P.Y); Banner("守地阵已布下：在阵旁 40 米内斗法，阵会自动出手", 3); }
                    GUILayout.EndHorizontal();
                }
                if (P.Arts.Count == 0) GUILayout.Label("空。按 L 炼器；杀人也能夺宝。", _lbl);
            }
            else if (_bagTab == 4)
            {
                foreach (var k in P.Techs)
                {
                    var t = S.TechOf(k); if (t == null) continue;
                    GUILayout.Label($"「{t.Name}」{WorldSim.TechTypeName[t.Type]}·{(t.Type == TechType.Strike ? WuXing.Names[(int)t.E] + "属性" : "")}　品质 {t.Q * 100:F0}%　熟练 {k.Mastery * 100:F0}%　{t.Creator} 所创{(k.From != null ? $"，得自 {k.From}" : "")}{(WorldSim.CanUseTech(P, t) ? "" : "　【你的灵根用不了】")}", _lbl);
                }
                GUILayout.Label("功法：出手类提高该属性凝形的效率（未练 50%）；身法提高闪避和遁速。筑基后打坐时偶有所悟会自创功法；也可向师父、至交请教，或从死者身上夺得玉简。", _small);
            }
            else if (_bagTab == 6)
            {
                float need = WorldSim.Need(P);
                GUILayout.Label(need > 0 ? $"每月需食 {need:F0} 斤，本月已吃 {P.Eaten:F0} 斤　储备 {P.Reserve:F0}　亏空 {P.Deficit:F0}（亏空满一个月的量就饿死）" : "已辟谷，不必进食。", _small);
                if (need > 0 && Btn("吃东西（G）", 140)) EatNow();
                foreach (var f in P.Foods.ToList())
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{(f.Kind == FoodKind.Grain ? "谷" : f.Kind == FoodKind.Fruit ? "野果" : "块根")} {f.Jin:F1} 斤　所含灵气 {f.Q.Sum():F1}{(f.Kind != FoodKind.Grain ? "　（不耐放）" : "")}", _lbl);
                    if (f.Kind == FoodKind.Grain && Btn($"脚下撒种 {WorldSim.SeedSat:F0} 斤", 130))
                    {
                        var c = S.Sow(P, f, Mathf.Min(WorldSim.SeedSat, f.Jin));   // 一格撒满就是这么多，再多白扔
                        Banner(c != null ? $"在脚下撒了 {c.Seed:F1} 斤种子（春夏生长、秋天成熟，走近按 F 照料 / 收割）" : "撒不下（这一格已经撒满，种子白扔了）", 3);
                    }
                    GUILayout.EndHorizontal();
                }
                if (P.Foods.Count == 0) GUILayout.Label("空。野谷秋天成熟、野果夏末成熟，站在成熟处按 F 采集；谷可以撒种。", _lbl);
            }
            else
            {
                GUILayout.Label("<b>丹方</b>", _lbl);
                foreach (var r in P.Recipes) GUILayout.Label($"{WorldSim.RecipeText(r)}　评分 {r.Score:F0}　{r.Origin} 所创{(r.From != null ? $"，得自 {r.From}" : "")}", _small);
                GUILayout.Label("<b>器方</b>", _lbl);
                foreach (var d in P.Designs) GUILayout.Label($"{WorldSim.DesignText(d)}　{d.Origin} 所创", _small);
            }
            GUILayout.EndScrollView();
        }

        // ---------- 与人交谈 ----------
        void NpcWin()
        {
            var a = _npc;
            if (a == null || !a.Alive) { GUILayout.Label("此人已不在人世。", _lbl); if (Btn("离开")) Open(Win.None); return; }
            if (S.IsDown(a)) { SearchWin(a); return; }
            float t = WorldSim.GetTrust(a, P), t2 = WorldSim.GetTrust(P, a);
            var m = S.LiveMaster(a);
            GUILayout.Label($"{a.RealmName}　{(int)a.Age} 岁　{a.TalentLabel}", _lbl);
            GUILayout.Label($"性情：{Traits(a)}", _lbl);
            GUILayout.Label($"他对你：{TrustWord(t)}（{t:F2}）　你对他：{TrustWord(t2)}（{t2:F2}）", _lbl);
            GUILayout.Label($"师承：{(m == null ? "无" : m == P ? "你的弟子" : $"{m.Name}（{m.RealmName}）")}{(S.LiveMaster(P) == a ? "　——他是你的师父" : "")}　门下弟子 {S.DiscipleCount(a)} 人", _lbl);
            GUILayout.Label($"随身：灵药 {a.Bag.Count} 株　丹药 {a.Pills.Count} 颗　法宝 {a.Arts.Count} 件　功法 {a.Techs.Count} 门", _lbl);
            GUILayout.Space(8);
            GUILayout.Label($"<color=#ffe6a8>{a.Name}：{_npcSay}</color>", _lbl);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (Btn("交谈")) Talk(a);
            if (Btn("交易")) Open(Win.Trade);
            if (Btn("请教")) AskTeach(a);
            if (Btn("拜师")) { var why = S.AskApprentice(P, a); _npcSay = why == null ? "好，从今日起你便是我门下弟子。（有我指点，你修炼加速四成）" : why; }
            if (Btn("动手")) { Open(Win.None); W.Combat.PlayerAttacks(a); }
            if (Btn("离开")) Open(Win.None);
            GUILayout.EndHorizontal();
        }

        // 以物易物：灵气是自身炼化的，买不来也给不了，只换身外之物（灵药、丹药）
        readonly HashSet<HerbItem> _giveH = new HashSet<HerbItem>(), _takeH = new HashSet<HerbItem>();
        readonly Dictionary<Pill, int> _giveP = new Dictionary<Pill, int>(), _takeP = new Dictionary<Pill, int>();
        GUIStyle _tog;
        void ClearOffer() { _giveH.Clear(); _takeH.Clear(); _giveP.Clear(); _takeP.Clear(); }
        static List<Pill> Expand(Dictionary<Pill, int> d) { var l = new List<Pill>(); foreach (var kv in d) for (int k = 0; k < kv.Value; k++) l.Add(kv.Key); return l; }

        void TradeWin()
        {
            var a = _npc;
            if (a == null || !a.Alive) { Open(Win.None); return; }
            if (WorldSim.GetTrust(a, P) < -0.1f || WorldSim.GetTrust(P, a) < -0.1f) { GUILayout.Label("他不愿与你交易。", _lbl); if (Btn("返回")) Open(Win.Npc); return; }
            if (_tog == null) { _tog = new GUIStyle(GUI.skin.toggle) { fontSize = 13, richText = true, wordWrap = true }; _tog.normal.textColor = _tog.onNormal.textColor = _tog.hover.textColor = _tog.onHover.textColor = _small.normal.textColor; }
            // 东西已经不在身上（服掉了、被抢了）就从提议里拿掉
            _giveH.RemoveWhere(h => !P.Bag.Contains(h)); _takeH.RemoveWhere(h => !a.Bag.Contains(h));
            foreach (var p in _giveP.Keys.ToList()) { int n = Mathf.Min(_giveP[p], P.Pills.Count(x => x == p)); if (n <= 0) _giveP.Remove(p); else _giveP[p] = n; }
            foreach (var p in _takeP.Keys.ToList()) { int n = Mathf.Min(_takeP[p], a.Pills.Count(x => x == p)); if (n <= 0) _takeP.Remove(p); else _takeP[p] = n; }

            GUILayout.Label("以物易物。灵气是各人自己炼化的，买不来也给不了；能换的只有身外之物。勾选双方要换的东西，他觉得换到的更有用才答应（交情越深越不计较）；只给不要就是赠送。", _small);
            // 清单高度随窗口：底下的「你给/你得」、他的态度、按钮总要露出来
            float listH = Mathf.Clamp(Mathf.Min(560, Screen.height - 40) - 24 - 250, 80, 330);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(410));
            GUILayout.Label("<b>他的</b>（括号里是对你的用处）", _lbl);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(listH));
            Goods(a.Bag, a.Pills, _takeH, _takeP, P);
            if (a.Bag.Count == 0 && a.Pills.Count == 0) GUILayout.Label("（他身上没有灵药丹药）", _small);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("<b>你的</b>（括号里是他眼中的分量）", _lbl);
            _scroll2 = GUILayout.BeginScrollView(_scroll2, GUILayout.Height(listH));
            Goods(P.Bag, P.Pills, _giveH, _giveP, a);
            if (P.Bag.Count == 0 && P.Pills.Count == 0) GUILayout.Label("（你身上没有灵药丹药）", _small);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            var gH = _giveH.ToList(); var gP = Expand(_giveP); var tH = _takeH.ToList(); var tP = Expand(_takeP);
            bool any = gH.Count + gP.Count > 0, gift = tH.Count + tP.Count == 0;
            bool ok = S.WouldSwap(a, P, gH, gP, tH, tP, out float gain, out float loss);
            GUILayout.Label($"你给：{WorldSim.Things(gH, gP)}\n你得：{WorldSim.Things(tH, tP)}", _small);
            string mood = !any ? (gift ? "先勾选要换的东西。" : "你什么都没拿出来，他不会白给。")
                        : gift ? "白送：他会收下，对你多几分好感。"
                        : ok ? $"他心里掂量：换到 {gain:F0}，给出 {loss:F0}——愿意换。"
                        : $"他心里掂量：换到 {gain:F0}，给出 {loss:F0}——不划算，还差约 {loss * WorldSim.SwapMargin(a, P) - gain:F0}。";
            GUILayout.Label(mood, ok ? _lbl : _red);
            GUILayout.BeginHorizontal();
            GUI.enabled = ok;
            if (Btn(gift ? "赠送" : "换", 90))
            {
                if (S.DoSwap(P, a, gH, gP, tH, tP)) { Banner(gift ? $"你把{WorldSim.Things(gH, gP)}送给了 {a.Name}" : $"换得{WorldSim.Things(tH, tP)}", 3); ClearOffer(); }
                else Banner("东西对不上，没换成", 2);
            }
            GUI.enabled = true;
            if (Btn("清空", 90)) ClearOffer();
            if (Btn("返回", 90)) Open(Win.Npc);
            GUILayout.EndHorizontal();
        }

        // 一方的灵药、丹药清单：灵药逐株勾选，丹药同种按颗数加减；括号里写这件东西对 viewer 的用处
        void Goods(List<HerbItem> herbs, List<Pill> pills, HashSet<HerbItem> pickH, Dictionary<Pill, int> pickP, Agent viewer)
        {
            foreach (var h in herbs.OrderByDescending(x => x.P).ToList())
            {
                bool on = pickH.Contains(h);
                string who = viewer == P ? $"你吸 {WorldSim.HerbShare(P, h) * 100:F0}%" : $"他看 ≈{S.WorthTo(viewer, h):F0}";
                bool now = GUILayout.Toggle(on, $"{(int)h.Age}年 {WuXing.Names[(int)h.E]}·{Herbs.Get(h.Sp).Name} 药力{h.P:F0}（{who}）", _tog);
                if (now && !on) pickH.Add(h); else if (!now && on) pickH.Remove(h);
            }
            foreach (var g in pills.GroupBy(x => x).ToList())
            {
                var p = g.Key; pickP.TryGetValue(p, out int n);
                string who = viewer == P ? $"对你净得 {Furnace.Take(p, P.LG).Net:F0}" : $"他看 ≈{S.WorthTo(viewer, p):F0}/颗";
                GUILayout.BeginHorizontal();
                GUILayout.Label($"「{p.Kind}」×{g.Count()}（{who}）", _small);
                if (Btn("−", 28) && n > 0) n--;
                GUILayout.Label($"{n}", _small, GUILayout.Width(22));
                if (Btn("+", 28) && n < g.Count()) n++;
                GUILayout.EndHorizontal();
                if (n > 0) pickP[p] = n; else pickP.Remove(p);
            }
        }

        // ---------- 炼丹 ----------
        void AlchemyHead()
        {
            var C = W.Craft;
            if (!C.Burning)
            {
                var herbs = _alcSel.Where(kv => kv.Value > 0).Select(kv => (kv.Key, kv.Value)).ToList();
                GUILayout.BeginHorizontal();
                GUILayout.Label($"起火火力 {C.FireSet:F0}", _lbl, GUILayout.Width(120));
                C.FireSet = GUILayout.HorizontalSlider(C.FireSet, 0, 40);
                GUILayout.EndHorizontal();
                if (herbs.Count == 0) GUILayout.Label("<color=#aaa>在下面选药，再投药开炉</color>", _small);
                else if (Btn($"投药开炉（{herbs.Sum(h => h.Value)} 份）")) { C.StartFurnace(herbs, null); _alcSel.Clear(); }
            }
            else
            {
                var f = C.Furnace;
                GUILayout.Label($"炉温 <b>{f.T:F0}°</b>　已炼 {f.Time:F0} 秒　神识 {f.Load:F0}/{f.Shenshi:F0}{(f.Overload ? "　<color=#ff7060>超载</color>" : "")}", _lbl);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"火力 {C.FireSet:F0}", _lbl, GUILayout.Width(80));
                if (C.Auto == null) C.FireSet = GUILayout.HorizontalSlider(C.FireSet, 0, 40);
                else GUILayout.Label($"照丹方：{C.Auto.Fire1} → {C.Auto.Fire2}", _lbl);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (Btn("收丹（E）")) C.Collect();
                if (Btn(C.Speed > 1 ? "正常火候" : "加快 4 倍")) C.Speed = C.Speed > 1 ? 1 : 4;
                if (Btn("弃炉")) C.Abandon();
                GUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(C.AlcMsg)) GUILayout.Label(C.AlcMsg, _lbl);
            GUILayout.Label("<size=12>W/S 或 ↑↓ 掌火　E 收丹　右键拖动转镜头　滚轮推拉　K 离开（炉火照烧，走远 30 米炉散）</size>", _small);
        }

        void AlchemyWin()
        {
            var C = W.Craft;
            if (_alcRules = GUILayout.Toggle(_alcRules, " 丹房规则", _small))
                GUILayout.Label($"药材入炉受热化开，放出各属性灵气；五行相生相克在炉中转化；火大则焦、过热则炸；神识（你 {P.Shenshi:F0}）控不住满炉灵气会外泄。炉温 200–600° 时收丹。丹对你的用处取决于你的灵根。", _small);
            if (!C.Burning)
            {
                var units = WorldSim.BagUnits(P);
                GUILayout.Label("<b>选药入炉</b>（随身灵药按药力折合份数）", _lbl);
                foreach (var kv in units)
                {
                    var hb = Herbs.Get(kv.Key);
                    _alcSel.TryGetValue(kv.Key, out int sel);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{hb.Name}<size=12>（{WuXing.Names[(int)hb.Main]}·{(hb.Temp > 0.3f ? "热" : hb.Temp < -0.3f ? "寒" : "平")}）</size> {sel}/{kv.Value}", _lbl);
                    if (Btn("−", 30) && sel > 0) _alcSel[kv.Key] = sel - 1;
                    if (Btn("+", 30) && sel < kv.Value) _alcSel[kv.Key] = sel + 1;
                    GUILayout.EndHorizontal();
                }
                if (units.Count == 0) GUILayout.Label("（身上没有灵药，去野外采些来）", _lbl);
                if (P.Recipes.Count > 0)
                {
                    GUILayout.Label("<b>照丹方炼</b>（自动掌火）", _lbl);
                    foreach (var r in P.Recipes)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"{WorldSim.RecipeText(r)}　评分 {r.Score:F0}", _small);
                        bool ok = WorldSim.CanUse(P, r);
                        if (Btn(ok ? "照此炼" : "药不够", 70) && ok) C.StartFurnace(r.Herbs.ToList(), r);
                        GUILayout.EndHorizontal();
                    }
                }
            }
            else
            {
                var f = C.Furnace;
                GUILayout.Label($"<size=13>炉中灵气　{string.Join("　", Enumerable.Range(0, 5).Select(e => $"{WuXing.Names[e]} {f.Pool[e]:F0}"))}</size>", _lbl);
                GUILayout.Label($"<size=13>杂质 {f.Imp:F1}　未化药 {f.Herbs.Sum(h => h.left):F1} 份</size>", _lbl);
            }
        }

        // ---------- 炼器 ----------
        void ForgeHead()
        {
            if (W.Craft.Forging) GUILayout.Label("<b>炼制中……</b>", _lbl);
            else
            {
                if (Btn("开炉炼制")) DoForge();
                if (!string.IsNullOrEmpty(W.Craft.FrgMsg)) GUILayout.Label(W.Craft.FrgMsg, _lbl);
            }
            GUILayout.Label("<size=12>右键拖动转镜头　滚轮推拉　L 离开</size>", _small);
        }

        void ForgeWin()
        {
            if (_alcRules = GUILayout.Toggle(_alcRules, " 炼器规则", _small))
                GUILayout.Label($"材料熔成合金（熔点相差超过 700° 的会焚毁；五行相克器质发脆，相生灵导更顺）；按形制成器；刻纹越繁复越吃器物承受力与神识（你 {P.Shenshi:F0}）。", _small);
            GUILayout.Label("<b>选材料</b>", _lbl);
            foreach (var o in P.Ores)
            {
                var m = Materials.Get(o.Id);
                _frgSel.TryGetValue(o.Id, out int sel);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{m.Name}<size=12>（{WuXing.Names[(int)WorldSim.OreElem(o.Id)]} 容{m.Cap} 导{m.Conduct:F2} 熔{m.Melt}°）</size> {sel}/{o.N}", _lbl);
                if (Btn("−", 30) && sel > 0) _frgSel[o.Id] = sel - 1;
                if (Btn("+", 30) && sel < o.N) _frgSel[o.Id] = sel + 1;
                GUILayout.EndHorizontal();
            }
            if (P.Ores.Count == 0) GUILayout.Label("（身上没有矿材）", _lbl);
            GUILayout.BeginHorizontal();
            GUILayout.Label("用途", _lbl, GUILayout.Width(50));
            _tpl = (ArtTemplate)GUILayout.Toolbar((int)_tpl, new[] { "储灵", "远攻", "遁器", "守阵" }, _btn);
            GUILayout.EndHorizontal();
            if (_tpl != ArtTemplate.Formation)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("形制", _lbl, GUILayout.Width(50));
                _shape = (ShapeKind)GUILayout.Toolbar(Mathf.Min(2, (int)_shape), new[] { "剑", "环", "舟" }, _btn);
                GUILayout.EndHorizontal();
            }
            if (_tpl != ArtTemplate.None)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"纹力 {_power:F0}", _lbl, GUILayout.Width(80));
                _power = Mathf.Round(GUILayout.HorizontalSlider(_power, 2, 30));
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("器名", _lbl, GUILayout.Width(50));
            _artName = GUILayout.TextField(_artName, 12);
            GUILayout.EndHorizontal();
            // 预览
            var d = CurDesign();
            if (d.Parts.Count > 0)
            {
                var alloy = ForgeRules.Smelt(d.Parts, out var reason);
                if (alloy == null) GUILayout.Label("熔炼预判：" + reason, _red);
                else
                {
                    GUILayout.Label($"合金：体积 {alloy.Vol:F0}　质量 {alloy.Mass:F1}　灵容 {alloy.Cap:F0}　灵导 {alloy.Conduct:F2}　{string.Join("；", alloy.Notes)}", _small);
                    ForgeRules.Geometry(d.Shape, alloy.Vol, out float len, out float rad);
                    float half = d.Shape == ShapeKind.Disc || d.Shape == ShapeKind.Block ? rad : len / 2;
                    var ins = WorldSim.InsFor(d.Template, d.Power, half * 0.8f);
                    float cx = ForgeRules.Complexity(ins), size = (d.Shape == ShapeKind.Disc || d.Shape == ShapeKind.Block ? rad * 2 : len) / 0.025f, maxC = (10 + size) * alloy.Conduct * 3;
                    var st = cx > maxC || cx * 1.5f > P.Shenshi * 2 ? _red : _small;
                    if (ins.Count > 0) GUILayout.Label($"纹路繁复度 {cx:F0}（此器承受 {maxC:F0}）　刻纹需神识 {cx * 1.5f:F0}（你 {P.Shenshi:F0}，超过两倍必败，超过则品质下降）", st);
                }
            }
            if (P.Designs.Count > 0)
            {
                GUILayout.Label("<b>器方</b>", _lbl);
                foreach (var ds in P.Designs.ToList())
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(WorldSim.DesignText(ds), _small);
                    if (Btn("载入", 60)) { _frgSel.Clear(); foreach (var p in ds.Parts) _frgSel[p.id] = p.n; _tpl = ds.Template; _shape = ds.Shape; _power = ds.Power; }
                    GUILayout.EndHorizontal();
                }
            }
        }

        // ---------- 大事记 ----------
        void ChronicleWin()
        {
            GUILayout.Label(S.Summary(), _small);
            GUILayout.Label($"野生灵药 {S.Herbs.Count} 株　矿材 {S.Ores.Count} 处　功法自创 {S.TechInvented} 门、传授 {S.TechTaught} 次、夺得 {S.TechLooted} 次　炼丹 {S.BrewAttempts} 炉（炸 {S.BrewExploded}）成丹 {S.PillsMade} 颗　炼器 {S.ForgeAttempts} 次 成器 {S.ArtsMade} 件　布阵 {S.FormationsLaid} 座　交易 {S.TradeCount} 次", _small);
            var top = S.Agents.OrderByDescending(a => S.Power(a)).Take(5).Select(a => $"{a.Name}（{a.RealmName}{(a.IsPlayer ? "·你" : "")}）");
            GUILayout.Label("当世最强：" + string.Join("、", top), _small);
            GUILayout.Space(6);
            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = S.Events.Count - 1; i >= 0; i--)
            {
                var ev = S.Events[i];
                var st = ev.Important ? _lbl : _small;
                GUILayout.Label($"[{ev.Tick / 12}年{ev.Tick % 12 + 1}月] {ev.Text}", st);
            }
            GUILayout.EndScrollView();
        }

        void HelpWin()
        {
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label(
$@"<b>操作</b>
WASD 走　Shift 跑　空格 跳　Q 神行（按住，耗灵力）　E 御风（空格升 Ctrl 降，再按 E 落下）　Z/X 御风强度　T 切换出手属性
R 打坐（定住身形，从脚下灵气场吸灵气开窍修炼；光阴加速 6 倍；一动就出定）
V 内视：看自己的 36 窍穴、经脉、灵根；点窍穴改冲穴目标；打坐时按住左键引导冲穴（压力停在绿线和红线之间，越过红线经脉受损）
F 交互：采灵药、采矿材、采集成熟的野谷野果、照料 / 收割庄稼、与人交谈（交谈 / 交易 / 请教 / 拜师 / 动手）
G 吃东西（补够本月所需；凡人每月 30 斤，亏空满一个月就饿死；筑基后辟谷）　储物袋「食物」页可在脚下撒种
左键按住凝气、松开出手（凝形会追着准星附近的目标）　右键按住护体　1 放远攻器　2 开关遁器
Tab 储物袋（服药、服丹、给法宝灌注灵力、布阵）　K 炼丹炉　L 炼器台　M 大事记　H 帮助　Esc 关窗口

<b>规则</b>（没有任务，没有门派，世界自己运转）
· 灵气是五行的粒子，从灵脉涌出、扩散、缓慢逸散；修士只吸得了自己灵根属性的灵气，人挤人会互相抢。
· 36 个窍穴由 40 条经脉相连。生来每个窍穴有一定概率亲近某一属性（容量大小各异），一个都不亲近的就是凡人。打坐时脚下同属性灵气慢慢灌进亲近窍穴，灌满开第一窍（引气入体）；之后从已开窍穴沿经脉推灵气去冲别的亲近窍穴，路过未开窍穴、五行相转都有损耗。同属性相连的已开窍穴是一条灵根，容量越大吸纳越快。筑基需要已开窍穴容量合计达到 {WorldSim.Z:F0} 且灵气存满，然后在内视里点「冲关」——冲关可能失败（失败散去一半灵气）。
· 筑基后以灵气淬炼肉身（浓度越高结丹越稳）、凝聚丹田；丹田满了冲击金丹——冲关可能失败，甚至身死。金丹之后冲击元婴。
· 每个境界有寿元上限，寿尽坐化，体内灵气散回天地。
· 灵力（随时可调用的力量）回复也要从天地吸，灵脉旁快、荒地慢。
· 灵药长在灵脉附近，年份越久药力越强；同一株药对不同灵根的人价值不同。连服会耐药。
· 炼丹、炼器只给基础规则，丹方器方要自己摸索；摸索出好的会记下，也能传人。
· 人与人之间只有信任：相处、交易、救助让人亲近；争夺灵气、袭击让人记仇。信任够了可以拜师——有师父指点，修炼加速四成。
· 灵气一经炼化就是自己的：抢不走、买不来、给不了。能易手的只有身外之物（灵药、丹药），交易就是以物易物；身死则一身修为散回天地。
· 贪心又好斗的人会盯上身家丰厚的人，动手前会在心里推演胜算；同伴会相助。肉身打到 0 以下倒地、无力抵抗，一下打到负一半当场身死；倒地者身上的东西谁都能拿，杀不杀全看赢家。
· 五行生克：克则一点抵两点；对方护体生你的属性，你的凝形会吞掉护体；你的属性生对方护体，就是资敌。", _small);
            GUILayout.EndScrollView();
        }

        // ---------- 内视面板 ----------
        void NeishiHead()
        {
            var a = P; var nv = W.Neishi;
            GUILayout.Label($"已开窍穴容量合计 {a.CapSum:F0} / 筑基需 {WorldSim.Z:F0}", _small);
            if (S.CanTarget(a, a.XueTarget))
            {
                int t = a.XueTarget;
                float cost = S.PushNeed(a, t);
                var rt = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
                GUILayout.Label($"冲穴目标：「{Meridians.Names[t]}」·{WuXing.Names[a.XueElem[t]]}·容量 {a.XueCap0[t]:F1}", _lbl);
                Bar(GUILayoutUtility.GetRect(380, 22), a.XueFill[t], a.XueCap0[t], Fx.ElemColor(a.XueElem[t]), $"已灌入 {a.XueFill[t]:F1} / {a.XueCap0[t]:F1}　还需推出 {cost:F1}");
                if (rt.Src >= 0)
                {
                    int se = a.XueElem[rt.Src];
                    GUILayout.Label($"从「{Meridians.Names[rt.Src]}」引{WuXing.Names[se]}气（存量 {a.QiE[se]:F1}），途经 {rt.Hops} 个未开窍穴，到达 {rt.Keep * 100:F0}%{(se != a.XueElem[t] ? $"（{WuXing.Names[se]}化{WuXing.Names[a.XueElem[t]]}有损耗）" : "")}", _small);
                }
                var pr = GUILayoutUtility.GetRect(380, 20);
                float red = WorldSim.Redline(a);
                var pc = nv.Guiding ? new Color(0.45f, 0.9f, 0.5f) : nv.Pressure > red ? new Color(1, 0.35f, 0.3f) : new Color(0.8f, 0.8f, 0.85f);
                Bar(pr, nv.Pressure, 1, pc, $"压力 {nv.Pressure * 100:F0}%");
                Mark(pr, WorldSim.GuideLow, new Color(0.45f, 0.9f, 0.5f));
                Mark(pr, red, new Color(1, 0.3f, 0.25f));
            }
            else if (a.Mortal) GUILayout.Label("凡人：周身窍穴与灵气都不亲近，引不进灵气", _lbl);
            else if (a.Opened == 0) GUILayout.Label("尚未引气入体：打坐时，脚下与亲近窍穴同属性的灵气会慢慢灌进去，灌满便开第一窍", _lbl);
            else if (Meridians.Affine(a.XueElem) > a.Opened) GUILayout.Label("眼下没有可冲的窍穴（受损的经脉养好之前冲不得）", _lbl);
            else GUILayout.Label("亲近灵气的窍穴已尽开", _lbl);
            if (!string.IsNullOrEmpty(nv.Msg)) GUILayout.Label(nv.Msg, _red);
            if (a.Opened == 0 || Meridians.Affine(a.XueElem) <= a.Opened) { GUILayout.Label("<size=12>右键拖动转身　滚轮推拉　V 退出</size>", _small); return; }
            GUILayout.Label(a.Meditating ? "按住左键引导：压力停在绿线～红线之间加速，过红线伤经脉" : "R 打坐后才能引导冲穴", _small);
            GUILayout.Label("<size=12>点呼吸闪烁的窍穴改目标（灰色的窍穴与灵气不亲近）　右键拖动转身　滚轮推拉　V 退出</size>", _small);
        }
        void Mark(Rect r, float f, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(r.x + 2 + (r.width - 4) * f - 1, r.y - 2, 2, r.height + 4), Texture2D.whiteTexture);
            GUI.color = old;
        }
        void NeishiWin()
        {
            var a = P;
            GUILayout.Label($"{a.RealmName}　开窍 {a.Opened}/{Meridians.Affine(a.XueElem)}（亲近窍穴）　神识 {a.Shenshi:F0}　灵力 {W.Qi.PoolSum:F0}/{W.Qi.CapSum:F0}", _lbl);
            GUILayout.Space(4);
            GUILayout.Label("<b>五行灵根</b>（亲近几窍 · 已开 · 已开容量 / 天生容量 · 存量 · 最长一串 · 吸纳效率）", _small);
            var oc = a.Counts;
            for (int e = 0; e < 5; e++)
            {
                int innate = 0; for (int i = 0; i < 36; i++) if (a.XueElem[i] == e) innate++;
                if (innate <= 0) continue;
                GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(Fx.ElemColor(e))}>■</color> {WuXing.Names[e]}　亲近 {innate}　已开 {oc[e]}　容量 {a.CapOf(e):F1}/{a.InnateCap(e):F1}　存量 {a.QiE[e]:F1}　最长一串 {Meridians.Longest(a.XueElem, a.XueOpen, e)}　效率 {a.Eff[e]:F2}", _small);
            }
            GUILayout.Space(4);
            GUILayout.Label($"肉身灵气 {a.Body:F0}（浓度 ρ {a.Rho:F2}）", _small);
            if (a.Realm == 1) GUILayout.Label($"ρ {a.Rho:F2}/{WorldSim.Rho1:F0}　丹田 {a.Dantian:F0}/{WorldSim.DanBase:F0}（结丹）", _small);
            else if (a.Realm == 2) GUILayout.Label($"ρ {a.Rho:F2}/{WorldSim.Rho2:F0}　金丹 {a.Core:F0}/{WorldSim.YingBase:F0}（结婴）", _small);
            else if (a.Realm == 3) GUILayout.Label($"元婴已成　ρ {a.Rho:F2}", _small);
            if (S.BreakReady(a))
            {
                GUILayout.Label($"<color=#ffd27a>火候已到，可冲击{(a.Realm == 0 ? "筑基" : a.Realm == 1 ? "金丹" : "元婴")}（成功率约 {S.BreakChance(a) * 100:F0}%；{(a.Realm == 0 ? "失败散去一半灵气" : "失败可能身死")}）</color>", _small);
                if (Btn("冲关", 120)) TryBreak();
            }
            GUILayout.Label("同属性、经脉相连的已开窍穴是一条灵根，串的容量越大吸纳越快；冲穴时灵气从已开窍穴沿经脉推过去，路过未开的窍穴、五行相转都有损耗。", _small);
        }
        // 悬停窍穴的小标签：穴名 · 属性 · 状态
        void NeishiHover()
        {
            int i = W.Neishi.Hover; var cam = Camera.main; var b = W.QiFx.BodyOf(P);
            if (i < 0 || cam == null || b == null) return;
            var sp = cam.WorldToScreenPoint(b.P[i]); if (sp.z <= 0) return;
            string st = P.XueElem[i] < 0 ? "" : P.IsOpen(i) ? "已开" : S.Hurt(P, i) ? "经脉受损" : i == P.XueTarget ? "冲穴中" : S.CanTarget(P, i) ? "可冲（点击改目标）" : "未开";
            var r = new Rect(sp.x + 14, Screen.height - sp.y - 12, 280, 22);
            var sh = new GUIStyle(_small); sh.normal.textColor = new Color(0, 0, 0, 0.85f);
            string s = P.XueElem[i] < 0 ? $"{Meridians.Names[i]} · 不亲近灵气" : $"{Meridians.Names[i]} · {WuXing.Names[P.XueElem[i]]}·容量 {(P.IsOpen(i) ? P.XueCap[i] : P.XueCap0[i]):F1} · {st}";
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, sh);
            GUI.Label(r, s, _small);
        }

        void DeathWin()
        {
            GUILayout.Label(_deathText ?? "", _lbl);
            GUILayout.FlexibleSpace();
            if (Btn("转世重修（Enter）")) Reincarnate();
        }
    }
}
