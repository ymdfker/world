// 实时斗法（玩家在场时；玩家不在场的斗法仍由斗法核心结算）
// 规则（与功法原型、斗法核心同一套思路）：
//   出手：按住左键凝气（每秒凝 神识 点灵力，取自当前属性的灵力池），松开发出；神识操控飞行中的凝形追向目标
//         效率：练过该属性的攻击功法才有加成（未练 0.5）
//   护体：按住右键，以当前属性灵力护体（上限 1.2 × 神识）；松开收回体内
//   五行：凝形撞上护体按生克结算——克则 1 抵 2；护体生我则吞噬护体；我生护体则资敌
//   命中护体后剩下的灵力打在肉身上（肉身 = 100 + 金丹灵气）
//   法宝：1 放远攻器（器中存灵，剑气）；2 开关遁器（御风时加推力，耗器中存灵）；守地阵在阵旁自动开火
//   守恒：斗法中用掉的灵力散回当地灵气场
//   肉身相搏：1.5 米内拳脚相加，每秒伤害用斗法核心同一公式（Duel.BodyDamagePerSec，力道/硬度见 WorldSim.BodyPow/BodyTough）
//         玩家：手里当前属性没灵力时，左键是出拳（够得着才打得到）；NPC：没灵力可打就逼近、贴身互殴（阶段 3 决策层可改）
// 败者：血量低于 35% 想逃。肉身打到 0 以下倒地、无力抵抗；一下打到 −50% 上限以下当场身死（Duel.FateOf）
// 倒地者杀不杀、拿不拿：NPC 赢了按杀心掷骰（阶段 3 换成决策）；玩家赢了自己决定——对倒地者再出手即补刀，走近按 F 搜身
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Player;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class Combat : MonoBehaviour
    {
        public sealed class Foe
        {
            public Agent A; public NpcBody B;
            public float Hp, HpMax, Shield, Charge, ChargeTarget, Cd, Kill, ShieldIdle;
            public int ShieldE, AtkE;
            public bool Fleeing, Done, Dead, Escaped, Down;
            public GameObject ShieldGo;
        }
        sealed class Orb
        {
            public Vector3 P, V; public int E; public float Q, Life, Steer;
            public bool FromPlayer, Blade, TargetPlayer; public Foe Owner, Target; public GameObject Go;
        }

        public bool Active => _foes.Count > 0;
        public IReadOnlyList<Foe> Foes => _foes;
        public float PlayerHp, PlayerHpMax = 100, Shield, Charge;
        public bool ForceArtOn;
        public string LastHit;
        int _shieldE;
        bool _playerAttacker;
        List<Agent> _sideA, _sideD;
        readonly List<Foe> _foes = new List<Foe>();
        readonly List<Orb> _orbs = new List<Orb>();
        GameObject _shieldGo, _chargeGo;
        float _formCd, _forceDrain;
        const float OrbSpeed = 32, HitR = 0.9f, FleeDist = 90, Reach = Duel.MeleeReach / Duel.PxPerM;
        float _punchCd; Foe _meleeDownBy;

        WorldRuntime W => WorldRuntime.I;
        QiCultivator Qi => W.Qi;
        Agent P => W.Player;
        Vector3 PlayerChest => W.PlayerT.position + Vector3.up * 1.1f;

        void Start()
        {
            ResetPlayer();
            _shieldGo = MakeShield("护体");
            _shieldGo.SetActive(false);
            _chargeGo = Fx.Sphere("凝气", Fx.Glow(0, 3f), 0.2f);
            _chargeGo.SetActive(false);
        }

        public void ResetPlayer()
        {
            PlayerHpMax = P != null ? WorldSim.HpMax(P) : 100;
            PlayerHp = PlayerHpMax;
            Shield = 0; Charge = 0;
            foreach (var f in _foes) EndFoe(f);
            _foes.Clear();
            foreach (var o in _orbs) Destroy(o.Go);
            _orbs.Clear();
        }

        static GameObject MakeShield(string name)
        {
            var go = Fx.Sphere(name, Fx.Glow(0, 1.2f, 0.18f), 2.3f);
            return go;
        }

        // ---------- 开打 ----------
        public bool BeginAmbush(Agent attacker)
        {
            if (Active || W.PlayerDead) return false;
            Begin(attacker, playerAttacks: false);
            W.UI.Banner($"{attacker.Name}（{attacker.RealmName}）向你出手！", 4);
            return true;
        }

        public void PlayerAttacks(Agent target)
        {
            if (W.PlayerDead || !target.Alive) return;
            if (Active)
            {
                if (_foes.All(f => f.A != target)) { W.Sim.CheckOath(P, new Deed { Kind = DeedKind.Attack, Target = target.Id }); AddFoe(target, 0.15f); }   // 心魔誓：出手即核对
                return;
            }
            Begin(target, playerAttacks: true);
            WorldSim.AddTrust(target, P, -0.3f);
            W.UI.Banner($"你向 {target.Name}（{target.RealmName}）出手", 3);
        }

        void Begin(Agent other, bool playerAttacks)
        {
            _playerAttacker = playerAttacks;
            if (playerAttacks) { _sideA = new List<Agent> { P }; _sideD = W.Sim.GatherSide(other, P, false); }
            else { _sideA = W.Sim.GatherSide(other, P, true); _sideD = new List<Agent> { P }; }
            // 心魔誓：动手的一方（玩家，或袭击玩家的 NPC 及其帮手）核对「不攻击某人」的誓，与模拟层 Fight 相同
            foreach (var x in _sideA) foreach (var y in _sideD) W.Sim.CheckOath(x, new Deed { Kind = DeedKind.Attack, Target = y.Id });
            var foes = playerAttacks ? _sideD : _sideA;
            for (int i = 0; i < foes.Count; i++)
                AddFoe(foes[i], i == 0 ? (playerAttacks ? Mathf.Max(0.15f, W.Sim.KillIntent(foes[i], P)) : W.Sim.KillIntent(foes[i], P)) : 0.2f);
            PlayerHpMax = WorldSim.HpMax(P);
            W.SetMeditating(false);
        }

        void AddFoe(Agent a, float kill)
        {
            var b = W.Avatars.Ensure(a);
            if (b == null) return;
            a.InRealtimeDuel = true;
            b.Driven = true;
            var f = new Foe { A = a, B = b, HpMax = WorldSim.HpMax(a), Kill = kill, Cd = Random.Range(0.6f, 1.6f), ShieldE = a.Dominant, AtkE = a.Dominant };
            f.Hp = f.HpMax;
            f.ShieldGo = MakeShield("对手护体");
            f.ShieldGo.SetActive(false);
            _foes.Add(f);
        }

        void EndFoe(Foe f)
        {
            if (f.ShieldGo != null) Destroy(f.ShieldGo);
            if (f.A != null) { f.A.InRealtimeDuel = false; f.A.PX = f.A.X; f.A.PY = f.A.Y; f.A.Retarget = 0; }
            if (f.B != null) { f.B.Driven = false; f.B.Face = Vector3.zero; }
            // 没用完的护体、凝气收回体内（存不下的散回脚下）
            if (f.A != null && f.A.Alive) { ReturnQi(f.A, f.ShieldE, f.Shield / WorldSim.ManaToDuel); ReturnQi(f.A, f.AtkE, f.Charge / WorldSim.ManaToDuel); }
            else if (f.A != null) { Deposit(f.B != null ? f.B.transform.position : W.PlayerT.position, f.ShieldE, f.Shield); Deposit(f.B != null ? f.B.transform.position : W.PlayerT.position, f.AtkE, f.Charge); }
            f.Shield = 0; f.Charge = 0;
        }

        // NPC 收回的灵力按属性存回身体（AddQi：存到容量为止），存不下的散回脚下（灵气场单位）
        void ReturnQi(Agent a, int e, float amt)
        {
            if (amt <= 0) return;
            float rest = W.Sim.AddQi(a, e, amt);
            if (rest > 0) { var q = new float[5]; q[e] = rest; W.Sim.Deposit(a, q); }
        }
        // 从 NPC 某属性存量里取出（取出的去了护体/凝气，斗法结束收回或散掉，守恒）；返回实际取出（灵气场单位）
        static float TakeQi(Agent a, int e, float amt) { float t = Mathf.Clamp(amt, 0, a.QiE[e]); a.QiE[e] -= t; return t; }

        // ---------- 每帧 ----------
        void Update()
        {
            if (W == null || W.Sim == null) return;
            float dt = Time.deltaTime;
            if (!W.PlayerDead)
            {
                HandleInput(dt);
                Formation(dt);
                if (!Active) PlayerHp = Mathf.Min(PlayerHpMax = WorldSim.HpMax(P), PlayerHp + PlayerHpMax * 0.08f * dt);
            }
            foreach (var f in _foes) if (!f.Done) FoeAI(f, dt);
            if (_meleeDownBy != null) { var by = _meleeDownBy; _meleeDownBy = null; if (!W.PlayerDead && Active) PlayerDown(by, Duel.FateOf(PlayerHp, PlayerHpMax) == Duel.Fate.Dead); }
            UpdateOrbs(dt);
            UpdateVisuals();
            CheckEnd();
        }

        void HandleInput(float dt)
        {
            var mouse = Mouse.current; var kb = Keyboard.current;
            bool free = !W.UI.AnyWindow && !P.Meditating && mouse != null;
            float S = P.Shenshi;
            // 护体
            if (free && mouse.rightButton.isPressed)
            {
                if (Shield <= 0) _shieldE = Qi.CurElem;
                float add = S * 1.5f * dt;
                if (Shield < S * 1.2f && Qi.TrySpend(_shieldE, add)) Shield += add;
                float hold = Shield * 0.02f * dt;   // 维持护体的损耗
                Shield -= hold; Deposit(W.PlayerT.position, _shieldE, hold);
            }
            else if (Shield > 0) { ReturnToPool(_shieldE, Shield); Shield = 0; }
            // 手里没灵力：左键出拳
            _punchCd -= dt;
            bool noQi = Qi.Pool == null || Qi.Pool[Qi.CurElem] < 1;
            if (free && noQi && Charge <= 0 && mouse.leftButton.wasPressedThisFrame && _punchCd <= 0) { Punch(); _punchCd = 1f / Duel.BlowRate; }
            // 凝气出手
            if (free && mouse.leftButton.isPressed)
            {
                float add = S * dt;
                if (Charge < S * 3 && Qi.TrySpend(Qi.CurElem, add)) Charge += add;
            }
            if (Charge > 0 && (mouse == null || !mouse.leftButton.isPressed))
            {
                if (Charge >= 2 && free) FirePlayer(Charge * W.Sim.AttackEff(P, Qi.CurElem), Qi.CurElem, false, 1.5f + S / 80f);
                else ReturnToPool(Qi.CurElem, Charge);
                Charge = 0;
            }
            if (kb == null || W.UI.AnyWindow) return;
            // 法宝
            if (kb.digit1Key.wasPressedThisFrame) FireEmitArt();
            if (kb.digit2Key.wasPressedThisFrame) { ForceArtOn = !ForceArtOn && P.Arts.Any(a => a.Template == ArtTemplate.Force); W.UI.Banner(ForceArtOn ? "遁器已启用（御风时加速）" : "遁器已收起", 2); }
            var force = ForceArtOn ? P.Arts.FirstOrDefault(a => a.Template == ArtTemplate.Force && a.Stored > 0.5f) : null;
            if (force != null)
            {
                var ins = force.Art.Ins.First();
                Qi.bonusFlow = ins.Flow * force.Art.Quality * 3;
                Qi.speedMul = 1 + 0.03f * ins.Flow * force.Art.Quality;
                if (Qi.Current == QiCultivator.Mode.Fly)
                {
                    float c = ForgeRules.RunCost(force.Art, ins.Flow * 0.15f) * dt;
                    force.Stored = Mathf.Max(0, force.Stored - c);
                    Deposit(W.PlayerT.position, (int)force.StoredE, c);
                }
            }
            else { Qi.bonusFlow = 0; Qi.speedMul = 1; }
        }

        void ReturnToPool(int e, float q)
        {
            float cap = Qi.PoolCap(e);
            float back = Mathf.Min(q, cap - Qi.Pool[e]);
            Qi.Pool[e] += Mathf.Max(0, back);
            if (q - back > 0) Deposit(W.PlayerT.position, e, q - back);
        }

        // 灵力散回灵气场（斗法单位 → 灵气场单位）
        void Deposit(Vector3 at, int e, float qDuel)
        {
            if (qDuel <= 0) return;
            var (cx, cy) = WorldField.WorldToCell(at.x, at.z);
            W.Field.Deposit((int)cx, (int)cy, (Element)e, qDuel / WorldSim.ManaToDuel);
        }

        (Vector3 from, Vector3 dir) Aim()
        {
            var cam = Camera.main;
            var from = PlayerChest + W.PlayerT.forward * 0.6f;
            if (cam == null) return (from, W.PlayerT.forward);
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            float skip = Vector3.Distance(cam.transform.position, W.PlayerT.position) + 1.5f;
            Vector3 target = ray.GetPoint(120);
            foreach (var h in Physics.RaycastAll(ray, 300, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (h.distance > skip) { target = h.point; break; }
            return (from, (target - from).normalized);
        }

        // 准星附近（8° 内）的修士
        Agent AimedAgent(Vector3 from, Vector3 dir)
        {
            Agent best = null; float bestAng = 8;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null) continue;
                var to = b.transform.position + Vector3.up * 1.1f - from;
                if (to.magnitude > 120) continue;
                float ang = Vector3.Angle(dir, to);
                if (ang < bestAng) { bestAng = ang; best = b.A; }
            }
            return best;
        }

        void FirePlayer(float q, int e, bool blade, float steer)
        {
            var (from, dir) = Aim();
            var tgtA = AimedAgent(from, dir);
            if (tgtA != null && _foes.All(f => f.A != tgtA)) PlayerAttacks(tgtA);
            var tgt = _foes.FirstOrDefault(f => f.A == tgtA && !f.Done);
            Spawn(new Orb { P = from, V = dir * OrbSpeed * (blade ? 1.4f : 1), E = e, Q = q, FromPlayer = true, Blade = blade, Target = tgt, Steer = steer, Life = 4 });
        }

        // 出拳：打面前 1.5 米内最近的人（斗法中的对手，或旁人——打旁人即动手；打倒地的人即补刀）
        void Punch()
        {
            var me = W.PlayerT.position;
            NpcBody best = null; float bd = Reach;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null || !b.A.Alive) continue;
                var to = b.transform.position - me; to.y = 0;
                if (to.magnitude < bd && Vector3.Dot(to, W.PlayerT.forward) > -0.2f * to.magnitude) { bd = to.magnitude; best = b; }
            }
            if (best == null) return;
            var a = best.A;
            var f = _foes.FirstOrDefault(x => x.A == a && !x.Done);
            if (f == null)
            {
                if (W.Sim.IsDown(a)) { W.Sim.KillLoser(a, P); W.UI.Banner($"你结果了倒地的 {a.Name}，随身之物散落在地", 4); return; }
                PlayerAttacks(a);
                f = _foes.FirstOrDefault(x => x.A == a && !x.Done);
                if (f == null) return;
            }
            float dmg = Duel.Blow * WorldSim.BodyPow(P) * Random.Range(0.5f, 1.5f) / WorldSim.BodyTough(a);
            float ab = Mathf.Min(f.Shield, dmg); f.Shield -= ab; dmg -= ab;
            if (ab > 0) Deposit(best.transform.position, f.ShieldE, ab);   // 被拳打散的护体灵力散回当地
            LastHit = $"一拳打中 {a.Name}：{dmg:F0}{(ab > 0 ? "（护体挡下 " + ab.ToString("F0") + "）" : "")}";
            DamageFoe(f, dmg, "被你打死");
        }

        void FireEmitArt()
        {
            var it = P.Arts.FirstOrDefault(a => a.Template == ArtTemplate.Emit && a.Stored > 0.5f);
            if (it == null) { W.UI.Banner("没有存着灵力的远攻器（储物袋里灌注）", 2); return; }
            var ins = it.Art.Ins.First();
            float cost = ForgeRules.RunCost(it.Art, ins.Amount);
            if (it.Stored < cost) { W.UI.Banner("远攻器灵力不足", 2); return; }
            it.Stored -= cost;
            // 法宝放出的剑气不受神识追踪，但快而锋利
            FirePlayer(ins.Amount * 2.5f, (int)it.StoredE, true, 0);
        }

        // 守地阵：玩家在阵旁 40 米内斗法时，阵每隔一段时间朝最近的敌人放出气团
        void Formation(float dt)
        {
            var fm = P.Formation;
            if (fm?.Item == null || !Active) return;
            var at = W.CellToWorld(fm.X, fm.Y) + Vector3.up * 1.5f;
            if (Vector3.Distance(at, W.PlayerT.position) > 40) return;
            _formCd -= dt;
            if (_formCd > 0) return;
            var ins = fm.Item.Art.Ins.First();
            _formCd = ins.Period > 0 ? ins.Period : 1.2f;
            float cost = ForgeRules.RunCost(fm.Item.Art, ins.Amount);
            var tgt = _foes.Where(f => !f.Done).OrderBy(f => Vector3.Distance(f.B.transform.position, at)).FirstOrDefault();
            if (tgt == null || fm.Item.Stored < cost) return;
            fm.Item.Stored -= cost;
            var dir = (tgt.B.transform.position + Vector3.up * 1.1f - at).normalized;
            Spawn(new Orb { P = at, V = dir * OrbSpeed, E = (int)fm.Item.StoredE, Q = ins.Amount * 2.5f, FromPlayer = true, Target = tgt, Steer = 0.6f, Life = 4 });
        }

        void Spawn(Orb o)
        {
            o.Go = Fx.Sphere(o.Blade ? "剑气" : "凝形", Fx.Glow(o.E, 3.5f), 0.18f + 0.05f * Mathf.Sqrt(o.Q));
            if (o.Blade) o.Go.transform.localScale = new Vector3(0.12f, 0.12f, 0.9f + 0.02f * o.Q);
            o.Go.transform.position = o.P;
            _orbs.Add(o);
        }

        // ---------- 对手 ----------
        void FoeAI(Foe f, float dt)
        {
            var a = f.A; var b = f.B;
            if (!a.Alive || b == null) { f.Done = true; return; }
            var pos = b.transform.position;
            var toP = W.PlayerT.position - pos; toP.y = 0;
            float d = toP.magnitude;
            var dirP = d > 0.01f ? toP / d : Vector3.forward;
            float S = a.Shenshi, pool = a.Qi * WorldSim.ManaToDuel;
            float speed = (3.5f + 2.5f * a.Realm) * (1 + W.Sim.BodyEff(a) * 0.6f);

            Vector3 vel;
            if (f.Fleeing || W.PlayerDead)
            {
                vel = -dirP * speed * 1.2f;
                if (d > FleeDist || W.PlayerDead) { f.Escaped = !W.PlayerDead; f.Done = true; }
            }
            else
            {
                // 有灵力：保持 12–18 米，绕着走；没灵力可打：两条腿逼近、贴身拳脚（阶段 3 决策层可改）
                bool melee = pool <= 3 && !a.Arts.Any(x => x.Template == ArtTemplate.Emit && x.Stored > 0.5f);
                float want = melee ? Reach * 0.6f : 15;
                if (melee) speed = Mathf.Max(speed, Duel.RunSpeedM(WorldSim.BodyPow(a)));
                var side = Vector3.Cross(Vector3.up, dirP) * Mathf.Sin(Time.time * 0.7f + a.Id) * (melee ? 0 : 1);
                var mv = dirP * Mathf.Clamp((d - want) * 0.3f, -1, 1) + side * 0.7f;
                vel = mv.sqrMagnitude > 1 ? mv.normalized * speed : mv * speed;
                if (melee && d <= Reach && !W.PlayerDead && _meleeDownBy == null)   // 本帧已被打倒就不再叠伤
                {
                    float dmg = Duel.BodyDamagePerSec(WorldSim.BodyPow(a), WorldSim.BodyTough(P)) * dt * Random.Range(0.5f, 1.5f);
                    float ab = Mathf.Min(Shield, dmg); Shield -= ab; dmg -= ab;
                    if (ab > 0) Deposit(W.PlayerT.position, _shieldE, ab);
                    PlayerHp -= dmg;
                    if (dmg > 0) LastHit = $"{a.Name} 拳脚打在你身上";
                    if (PlayerHp <= 0) _meleeDownBy = f;   // 遍历对手时不能清表：循环后再结算倒地
                }
                // 出手：先挑克制玩家护体的属性
                f.Cd -= dt;
                if (f.Cd <= 0 && f.Charge <= 0 && pool > 3)
                {
                    f.AtkE = PickAtkElem(a, Shield > 0 ? _shieldE : Qi.CurElem);
                    f.ChargeTarget = Mathf.Min(a.QiE[f.AtkE] * WorldSim.ManaToDuel, S * Random.Range(0.5f, 1.4f));
                    f.Charge = 0.01f;
                }
                if (f.Charge > 0)
                {
                    float add = Mathf.Min(S * dt, f.ChargeTarget - f.Charge, a.QiE[f.AtkE] * WorldSim.ManaToDuel);
                    f.Charge += TakeQi(a, f.AtkE, add / WorldSim.ManaToDuel) * WorldSim.ManaToDuel;
                    if (f.Charge >= f.ChargeTarget - 0.01f && d < 70)
                    {
                        var from = pos + Vector3.up * 1.3f + dirP * 0.6f;
                        float tFly = d / OrbSpeed;
                        var lead = PlayerChest + Qi.Velocity * tFly * 0.7f;
                        Spawn(new Orb { P = from, V = (lead - from).normalized * OrbSpeed, E = f.AtkE, Q = f.Charge * W.Sim.AttackEff(a, f.AtkE), TargetPlayer = true, Owner = f, Steer = 0.8f + S / 100f, Life = 4 });
                        f.Charge = 0;
                        f.Cd = Random.Range(0.7f, 2.2f) / (0.5f + a.Traits.Aggr);
                    }
                }
                // 护体：看到凝形飞来（12 米内、朝着自己）才举
                bool threat = _orbs.Any(o => o.FromPlayer && (o.P - pos).sqrMagnitude < 144 && Vector3.Dot(o.V, pos - o.P) > 0);
                if (threat && Random.value < a.Traits.Caution * dt * 8 + 0.02f)
                {
                    if (f.Shield <= 0) f.ShieldE = a.QiE[a.Dominant] > 0 ? a.Dominant : RichestElem(a);
                    float add = Mathf.Min(S * 2 * dt, S * 1.2f - f.Shield, a.QiE[f.ShieldE] * WorldSim.ManaToDuel);
                    if (add > 0) f.Shield += TakeQi(a, f.ShieldE, add / WorldSim.ManaToDuel) * WorldSim.ManaToDuel;
                    f.ShieldIdle = 0;
                }
                else if (f.Shield > 0 && (f.ShieldIdle += dt) > 2) { ReturnQi(a, f.ShieldE, f.Shield / WorldSim.ManaToDuel); f.Shield = 0; }
            }
            var p = pos + vel * dt;
            p.y = W.GroundY(p.x, p.z);
            b.transform.position = p;
            b.Vel = vel;
            b.Face = f.Fleeing ? Vector3.zero : dirP;
            var (cx, cy) = WorldRuntime.ClampCell(WorldField.WorldToCell(p.x, p.z));
            a.X = a.PX = a.Tx = cx; a.Y = a.PY = a.Ty = cy;
        }

        static int RichestElem(Agent a) { int b = 0; for (int e = 1; e < 5; e++) if (a.QiE[e] > a.QiE[b]) b = e; return b; }
        static int PickAtkElem(Agent a, int shieldE)
        {
            int best = RichestElem(a); float bs = -9;
            for (int e = 0; e < 5; e++)
            {
                if (a.Counts[e] <= 0 || a.QiE[e] * WorldSim.ManaToDuel < 3) continue;
                var rel = WuXing.Relation((Element)e, (Element)shieldE);
                float s = rel == WxRelation.BeiSheng ? 3 : rel == WxRelation.Ke ? 2 : rel == WxRelation.Same ? 1 : rel == WxRelation.BeiKe ? 0 : -1;
                s += a.Counts[e] / 36f;   // 窍穴多的属性灵力足
                if (s > bs) { bs = s; best = e; }
            }
            return best;
        }

        // ---------- 凝形飞行与命中 ----------
        void UpdateOrbs(float dt)
        {
            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                var o = _orbs[i];
                o.Life -= dt;
                Vector3? aimAt = o.TargetPlayer ? PlayerChest : o.Target != null && !o.Target.Done ? o.Target.B.transform.position + Vector3.up * 1.1f : (Vector3?)null;
                if (aimAt.HasValue && o.Steer > 0)
                    o.V = Vector3.RotateTowards(o.V, (aimAt.Value - o.P).normalized * o.V.magnitude, o.Steer * dt, 0);
                o.P += o.V * dt;
                o.Go.transform.position = o.P;
                if (o.Blade) o.Go.transform.rotation = Quaternion.LookRotation(o.V);
                bool gone = o.Life <= 0 || o.P.y < W.GroundY(o.P.x, o.P.z) - 0.2f;
                if (!gone && o.TargetPlayer && !W.PlayerDead && (o.P - PlayerChest).sqrMagnitude < HitR * HitR) { HitPlayer(o); gone = true; }
                if (!gone && o.FromPlayer)
                {
                    foreach (var f in _foes)
                        if (!f.Done && (o.P - (f.B.transform.position + Vector3.up * 1.1f)).sqrMagnitude < HitR * HitR) { HitFoe(f, o); gone = true; break; }
                    if (!gone)
                        foreach (var b in W.Avatars.Active.Values.ToList())
                            if (b.A != null && !b.A.InRealtimeDuel && (o.P - (b.transform.position + Vector3.up * 1.1f)).sqrMagnitude < HitR * HitR)
                            {
                                if (W.Sim.IsDown(b.A) && b.A.Alive)
                                {
                                    // 补刀：倒地的人无力抵抗（这是玩家自己的选择）
                                    W.Sim.KillLoser(b.A, P);
                                    W.UI.Banner($"你结果了倒地的 {b.A.Name}，随身之物散落在地", 4);
                                    gone = true; break;
                                }
                                PlayerAttacks(b.A);
                                var f = _foes.FirstOrDefault(x => x.A == b.A);
                                if (f != null) HitFoe(f, o);
                                gone = true; break;
                            }
                }
                if (gone)
                {
                    if (o.Q > 0) Deposit(o.P, o.E, o.Q);
                    Destroy(o.Go);
                    _orbs.RemoveAt(i);
                }
            }
        }

        float Clash(Orb o, ref float shield, int shieldE, out string note)
        {
            float q = o.Q; note = "";
            if (shield > 0)
            {
                var r = WuXing.Clash((Element)o.E, q, (Element)shieldE, shield);
                note = r.Rel switch { WxRelation.Ke => "克制护体", WxRelation.BeiKe => "被护体化去", WxRelation.Sheng => "反哺了护体", WxRelation.BeiSheng => "吞噬护体", _ => "与护体相抵" };
                Deposit(o.P, shieldE, Mathf.Max(0, shield - r.Q2));
                shield = r.Q2; q = r.Q1;
            }
            return q * (o.Blade ? 1.5f : 1);
        }

        void HitFoe(Foe f, Orb o)
        {
            float dmg = Clash(o, ref f.Shield, f.ShieldE, out var note);
            f.Hp -= dmg;
            LastHit = $"击中 {f.A.Name}：{dmg:F0}{(note != "" ? "（" + note + "）" : "")}";
            Burst(o.P, o.E, 30);
            DamageFoe(f, 0, "被你一击毙命");
        }

        // 扣血（dmg 可为 0：已扣过）并按血量判倒地/身死
        void DamageFoe(Foe f, float dmg, string killedHow)
        {
            f.Hp -= dmg;
            if (f.Done) return;
            var fate = Duel.FateOf(f.Hp, f.HpMax);
            if (fate == Duel.Fate.Dead)
            {
                f.Done = true; f.Dead = true;
                EndFoe(f);
                W.Sim.KillLoser(f.A, P);
                W.UI.Banner($"{f.A.Name} {killedHow}，随身之物散落在地", 4);
            }
            else if (fate == Duel.Fate.Down)
            {
                // 倒地：不再抵抗；杀不杀、拿不拿由玩家决定（再出手即补刀，走近按 F 搜身）
                f.Done = true; f.Down = true;
                EndFoe(f);
                W.Sim.KnockDown(f.A);
                W.UI.Banner($"{f.A.Name} 倒在地上，无力抵抗（再出手即取其性命；走近按 F 搜身）", 4);
            }
        }

        void HitPlayer(Orb o)
        {
            float dmg = Clash(o, ref Shield, _shieldE, out var note);
            PlayerHp -= dmg;
            LastHit = $"{o.Owner?.A.Name ?? "?"} 击中你：{dmg:F0}{(note != "" ? "（" + note + "）" : "")}";
            Burst(o.P, o.E, 30);
            if (PlayerHp <= 0) PlayerDown(o.Owner, Duel.FateOf(PlayerHp, PlayerHpMax) == Duel.Fate.Dead);
        }

        // 玩家肉身打到 0 以下：倒地（或一下打到 −50% 以下当场身死）。倒地后对方杀不杀、拿不拿按杀心掷骰（阶段 3 换成决策）
        void PlayerDown(Foe by, bool dead)
        {
            var killer = by?.A ?? _foes.FirstOrDefault()?.A;
            float kill = by?.Kill ?? 0.3f;
            foreach (var f in _foes) { f.Done = true; EndFoe(f); }
            var W2 = W;
            var (A, D) = (_sideA, _sideD);
            var winners = new List<Agent>(_playerAttacker ? D : A); var losers = new List<Agent>(_playerAttacker ? A : D);
            if (killer != null) { winners.Remove(killer); winners.Insert(0, killer); }
            losers.Remove(P); losers.Insert(0, P);
            _foes.Clear();
            if (killer == null || winners.Count == 0) { PlayerHp = PlayerHpMax * 0.2f; return; }
            W2.SyncManaToSim();
            W2.Sim.SettleFight(A, D, winners, losers, dead, null, !dead, null, kill);
            if (W2.PlayerDead || !P.Alive) return;
            W2.SyncManaFromSim();
            PlayerHp = Mathf.Max(PlayerHp, PlayerHpMax * 0.2f);
            W2.UI.Banner($"你倒在地上，无力抵抗……{killer.Name} 没有下死手，扬长而去", 5);
        }

        void CheckEnd()
        {
            if (!Active) return;
            if (W.PlayerDead) { foreach (var f in _foes) EndFoe(f); _foes.Clear(); return; }
            // 玩家逃远了：斗法结束
            bool farAll = _foes.All(f => f.Done || Vector3.Distance(f.B.transform.position, W.PlayerT.position) > FleeDist);
            if (!_foes.All(f => f.Done) && !farAll) return;
            var principal = _foes[0];
            bool playerWon = _foes.All(f => f.Done && (f.Dead || f.Escaped || f.Down));   // 倒地的算出局
            var winners = playerWon == _playerAttacker ? _sideA : _sideD;
            var losers = playerWon == _playerAttacker ? _sideD : _sideA;
            if (winners.Count > 0 && losers.Count > 0) W.Sim.SettleGrudges(_sideA, _sideD, winners, losers);
            if (playerWon && principal.Escaped && principal.A.Alive) W.UI.Banner($"{principal.A.Name} 败逃", 4);
            else if (!playerWon) W.UI.Banner("你脱离了斗法", 3);
            foreach (var f in _foes) EndFoe(f);
            _foes.Clear();
            ForceArtOn = ForceArtOn && P.Arts.Any(a => a.Template == ArtTemplate.Force);
        }

        // ---------- 表现 ----------
        // 斗法中灵力迸散：一团四散的烟缕
        void Burst(Vector3 at, int e, int n)
        {
            QiSilk.I?.PuffBurst(at, Color.Lerp(Fx.ElemColor(e), Color.white, 0.2f), Mathf.Max(3, n / 3), 6f, 0.14f, 0.6f, 0, false, 1.5f);
        }

        void UpdateVisuals()
        {
            bool on = Shield > 0.5f && !W.PlayerDead;
            _shieldGo.SetActive(on);
            if (on)
            {
                _shieldGo.transform.position = W.PlayerT.position + Vector3.up * 1f;
                _shieldGo.GetComponent<MeshRenderer>().sharedMaterial = Fx.Glow(_shieldE, 1.2f, 0.12f + 0.25f * Mathf.Clamp01(Shield / (P.Shenshi * 1.2f)));
            }
            bool ch = Charge > 0.5f;
            _chargeGo.SetActive(ch);
            if (ch)
            {
                _chargeGo.transform.position = PlayerChest + W.PlayerT.forward * 0.6f + W.PlayerT.right * 0.3f;
                _chargeGo.transform.localScale = Vector3.one * (0.15f + 0.05f * Mathf.Sqrt(Charge));
                _chargeGo.GetComponent<MeshRenderer>().sharedMaterial = Fx.Glow(Qi.CurElem, 3f);
            }
            foreach (var f in _foes)
            {
                if (f.ShieldGo == null) continue;
                bool s = !f.Done && f.Shield > 0.5f;
                f.ShieldGo.SetActive(s);
                if (s)
                {
                    f.ShieldGo.transform.position = f.B.transform.position + Vector3.up;
                    f.ShieldGo.GetComponent<MeshRenderer>().sharedMaterial = Fx.Glow(f.ShieldE, 1.2f, 0.12f + 0.25f * Mathf.Clamp01(f.Shield / (f.A.Shenshi * 1.2f)));
                }
            }
        }
    }
}
