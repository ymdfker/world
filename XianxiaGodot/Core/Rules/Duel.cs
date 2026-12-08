// 斗法核心（与网页原型 duel-core.js 同一套）：两方在一条线上斗法，用于世界模拟里 NPC 之间的斗法结算
//   规则与常数取自功法原型：推力、凝形质量、神识带宽、施力消耗、护体、五行 Clash、动能伤害、逸散
//   追踪：亲手发出的凝形飞行中受神识操控修正方向；法宝/阵法放出的不追踪
//   闪避：横移加速度扣除追踪加速度后，飞行期间横移超过（身体半径+凝形半径）即闪开
//   收回：受控凝形被闪开即收回；斗法结束时护体与受控凝形收回体内
//   肉身相搏：贴身（1.5 米内）拳脚互殴，每秒伤害 ∝ 出手力道 BodyPow，先由护体挡、再按肉身硬度 BodyTough 折减；
//     手里没有可用灵力（凡人、灵气耗尽）的人只能靠两条腿逼近对方——这是"能做什么"，作交战者的默认动作（阶段 3 决策层可改）
//     拳脚是一下一下的小伤：打倒（血 ≤ 0）后对方不再被当目标，所以徒手极少当场打死，死要靠补刀（决策，交给模拟层）
// 仍是假设：未练功法者效率 0.5；逃不逃由人决定（斗法不替人逃）；肉身底子 100；察觉反应延迟 0–0.15 秒
// 纯 C#，不依赖 Unity。距离单位沿用原型（像素，40 像素 ≈ 1 米），仅用于数值结算。
using System;
using System.Collections.Generic;
using System.Linq;

namespace Xianxia.Rules
{
    public sealed class DuelArt { public bool Emit; public float Amount; public Element E; public float Stored, Cost, Accel; public object Ref; }
    public sealed class DuelFormation { public float Amount, Stored, Cost, Period; public Element E; public object Ref; }

    public sealed class Fighter
    {
        public object Id;
        public int[] Counts = new int[5];
        public float[] Pools = new float[5];
        public float S = 100, HpMax = 100, Aggr = 0.5f, Caution = 0.5f, KillIntent = 0.5f;
        public float? AtkEff; public int AtkElem = -1; public bool Combo;   // 攻击类功法
        public float? BodyEff;                                               // 身法
        public float BodyPow = 1, BodyTough = 1;                             // 肉身：出手力道（成年凡人 1）、硬度（成年凡人 1）
        public List<DuelArt> Arts = new List<DuelArt>();
        public DuelFormation Formation; public bool Home; public bool WuxingOn = true;
    }

    public sealed class FighterResult
    {
        public object Id; public int Side; public float Hp, HpMax, Spent, Dealt, Taken; public bool Dead, Down;
        public List<DuelArt> Arts; public DuelFormation Formation;
    }

    public sealed class DuelResult
    {
        public int Winner; public float Time; public bool LoserDied, LoserDown, LoserEscaped;
        public List<FighterResult> States = new List<FighterResult>();
    }

    public static class Duel
    {
        const float FORCE = 3600, BODY_MASS = 60, HOLD_COST = 0.02f, HOLD_LOAD = 0.3f, KINETIC_K = 1f / 200000, MIN_IMPACT = 180;
        const float EMIT_SPEED = 380, DRAG = 0.0006f, C_DRAG = 0.002f, RANGE = 650, BODY_R = 8, START_D = 300, DT = 0.1f, MAX_T = 60;
        const float PUSH_T = 0.3f, FREE_DECAY = 0.35f, HELD_DECAY = 0.01f, BASE_EFF = 0.5f, KEY_INTERVAL = 1f;
        // 肉身相搏：够得着 1.5 米；每秒约 1.5 下，一下 2.5 × 力道 × (0.5~1.5)；跑动 4 米/秒 × √力道，起步加速 10 米/秒²
        public const float MeleeReach = 60, BlowRate = 1.5f, Blow = 2.5f, RunSpeed = 160, RunAccel = 400;
        public const float PxPerM = 40;
        /// <summary>肉身相搏的平均每秒伤害（未计护体）：力道 × 每秒下数 × 每下伤害 ÷ 对方硬度。3D 层实时斗法也用它。</summary>
        public static float BodyDamagePerSec(float pow, float tough) => BlowRate * Blow * pow / Math.Max(0.1f, tough);
        /// <summary>徒手跑动的最高速度（米/秒）</summary>
        public static float RunSpeedM(float pow) => RunSpeed / PxPerM * (float)Math.Sqrt(Math.Max(0.05f, pow));

        public enum Fate { Up, Down, Dead }
        public const float DeathAt = -0.5f;   // 血低于上限的 −50% 才死；0 到 −50% 之间无力抵抗、倒地
        public static Fate FateOf(float hp, float hpMax) => hp <= DeathAt * hpMax ? Fate.Dead : hp <= 0 ? Fate.Down : Fate.Up;

        sealed class St
        {
            public Fighter F; public int Side; public float X, V, Hp, Shield, AtkCd, KeyCd, FormCd, Spent, Dealt, Taken;
            public float[] Pools; public int ShieldE; public bool Fleeing, Escaped, Dead, Down;
            public List<DuelArt> Arts; public DuelFormation Formation;
            public bool Alive => !Dead && !Escaped && !Down;   // 倒地者无力抵抗，不再出手也不再被选为目标
        }
        sealed class Con { public St From, To; public float X, V, M, Mass, T, Steer; public int E; }

        // 求和与 LINQ 的 Sum(float) 同法：double 累加再转 float（结果逐位相同），只是不分配
        static float Total(float[] p) { double s = 0; foreach (var v in p) s += v; return (float)s; }
        static float ValidSum(St st) { double s = 0; var c = st.F.Counts; for (int x = 0; x < 5; x++) if (c[x] >= 5) s += st.Pools[x]; return (float)s; }
        static int ValidCount(Fighter f) { int n = 0; for (int x = 0; x < 5; x++) if (f.Counts[x] >= 5) n++; return n; }
        static float Draw(St st, int e, float amt) { float take = Math.Min(st.Pools[e], amt); st.Pools[e] -= take; st.Spent += take; return take; }
        // 先取 first，再按序取其余有效属性（窍穴 ≥ 5）
        static float DrawPooled(St st, float amt, int first)
        {
            float got = 0;
            if (got >= amt) return got;
            got += Draw(st, first, amt - got);
            for (int x = 0; x < 5; x++)
            {
                if (st.F.Counts[x] < 5 || x == first) continue;
                if (got >= amt) break;
                got += Draw(st, x, amt - got);
            }
            return got;
        }
        static void Recall(St st, int e, float amt) { st.Pools[e] += amt; st.Spent -= amt; }
        static float EffAtk(St st, int e) => st.F.AtkEff.HasValue && (st.F.Combo || st.F.AtkElem == -1 || st.F.AtkElem == e) ? Math.Max(BASE_EFF, st.F.AtkEff.Value) : BASE_EFF;
        static float EffBody(St st) => Math.Max(BASE_EFF, st.F.BodyEff ?? 0);
        static float ForceAccel(St st) { double s = 0; foreach (var a in st.Arts) if (!a.Emit && a.Stored > 0.5f) s += a.Accel; return (float)s; }
        static void SpendForceArts(St st, float dt) { foreach (var a in st.Arts) if (!a.Emit && a.Stored > 0) a.Stored = Math.Max(0, a.Stored - a.Cost * dt); }

        // 朝 dir 方向移动：灵力推动（qiAcc）与两条腿不叠加——加速度取两者大者；腿只把速度带到徒手最高速度，再快全凭灵力
        static void Move(St st, float dir, float qiAcc)
        {
            float vmax = RunSpeed * (float)Math.Sqrt(Math.Max(0.05f, st.F.BodyPow)), along = st.V * dir;
            float acc = along < vmax ? Math.Max(qiAcc, RunAccel) : qiAcc;
            float dv = acc * DT;
            if (qiAcc < RunAccel && along < vmax) dv = Math.Min(dv, Math.Max(qiAcc * DT, vmax - along));   // 腿主导时不越过徒手最高速度
            st.V += dir * dv;
        }
        // 能亲手出手吗：与 PickAttack 同一条件（有该属性窍穴、可用灵力够凝一团 ≥ 0.5）
        static bool CanStrike(St st)
        {
            var f = st.F;
            float m0 = f.S * Shares(f, st.Fleeing).atk * 0.5f;
            bool combo = f.Combo && ValidCount(f) >= 3;
            float pooled = combo ? ValidSum(st) : 0;
            for (int e = 0; e < 5; e++)
            {
                if (f.Counts[e] == 0) continue;
                float avail = combo && f.Counts[e] >= 5 ? pooled : st.Pools[e];
                if (Math.Min(m0, avail) >= 0.5f) return true;
            }
            return false;
        }
        // 手里还有能打出去的灵力（亲手凝形、存着灵的远攻器、自家阵）
        static bool HasQiAttack(St st)
        {
            if (CanStrike(st)) return true;
            foreach (var a in st.Arts) if (a.Emit && a.Stored >= a.Cost) return true;
            return st.Formation != null && st.F.Home && st.Formation.Stored >= st.Formation.Cost;
        }
        static void Hurt(St src, St tgt, float dmg)
        {
            tgt.Hp -= dmg; tgt.Taken += dmg; src.Dealt += dmg;
            var fate = FateOf(tgt.Hp, tgt.F.HpMax);
            if (fate == Fate.Dead) { tgt.Dead = true; tgt.Down = false; }
            else if (fate == Fate.Down) tgt.Down = true;   // 补不补刀是决策，交给模拟层
        }

        static (float shield, float atk, float dodge) Shares(Fighter f, bool fleeing)
        {
            if (fleeing) return (0.2f, 0, 0.8f);
            float atk = 0.3f + 0.4f * f.Aggr, shield = 0.2f + 0.4f * f.Caution, dodge = 0.15f, s = atk + shield + dodge;
            return (shield / s, atk / s, dodge / s);
        }

        static (int e, float m, bool pooled)? PickAttack(St st, St foe, float band)
        {
            var f = st.F;
            float m0 = band * 0.5f;
            bool combo = f.Combo && ValidCount(f) >= 3;
            float pooledSum = combo ? ValidSum(st) : 0;
            (int e, float m, bool pooled, float score)? best = null;
            for (int e = 0; e < 5; e++)
            {
                if (f.Counts[e] == 0) continue;
                bool canPool = combo && f.Counts[e] >= 5;
                float avail = canPool ? pooledSum : st.Pools[e];
                float m = Math.Min(m0, avail);
                if (m < 0.5f) continue;
                float left = f.WuxingOn ? WuXing.Clash((Element)e, m, (Element)foe.ShieldE, foe.Shield).Q1 : Math.Max(0, m - foe.Shield);
                float score = left + m * 0.01f;
                if (best == null || score > best.Value.score) best = (e, m, avail > st.Pools[e], score);
            }
            return best.HasValue ? (best.Value.e, best.Value.m, best.Value.pooled) : ((int, float, bool)?)null;
        }

        public static DuelResult Run(List<Fighter> sideA, List<Fighter> sideB, Func<double> rng)
        {
            var states = new List<St>();
            for (int i = 0; i < sideA.Count; i++) states.Add(Make(sideA[i], 0, -i * 20));
            for (int i = 0; i < sideB.Count; i++) states.Add(Make(sideB[i], 1, START_D + i * 20));
            var principal = new[] { states[0], states[sideA.Count] };
            var cons = new List<Con>();
            bool?[] pursue = { null, null };
            float t = 0;
            var order = states.ToList();
            for (; t < MAX_T; t += DT)
            {
                for (int i = order.Count - 1; i > 0; i--) { int j = (int)(rng() * (i + 1)); (order[i], order[j]) = (order[j], order[i]); }
                foreach (var st in order)
                {
                    if (!st.Alive) continue;
                    var f = st.F;
                    var foeP = principal[1 - st.Side];
                    var target = foeP.Alive ? foeP : states.FirstOrDefault(x => x.Side != st.Side && x.Alive);
                    if (target == null) break;
                    float d = Math.Abs(target.X - st.X);
                    var sh = Shares(f, st.Fleeing);
                    // 护体
                    st.Shield *= 1 - HELD_DECAY * DT;
                    float shieldCap = f.S * sh.shield / HOLD_LOAD;
                    if (st.Shield < shieldCap) st.Shield += Draw(st, st.ShieldE, Math.Min(shieldCap - st.Shield, f.S * sh.shield * DT));
                    st.AtkCd -= DT; st.KeyCd -= DT; st.FormCd -= DT;
                    bool engage = !st.Fleeing && d <= RANGE && !(target.Fleeing && pursue[st.Side] == false);
                    // 亲手出手（追踪）
                    if (engage && st.AtkCd <= 0)
                    {
                        float band = f.S * sh.atk;
                        var pick = PickAttack(st, target, band);
                        if (pick.HasValue)
                        {
                            var (pe, pm, pooled) = pick.Value;
                            float got = pooled ? DrawPooled(st, pm, pe) : Draw(st, pe, pm);
                            float push = band * 0.5f, mass = 1 + 0.4f * got;
                            float v = EffAtk(st, pe) * push * FORCE * PUSH_T / mass;
                            float steer = EffAtk(st, pe) * push * FORCE / mass / (1 + d / 2 / 200);
                            Draw(st, st.ShieldE, push * HOLD_COST * (PUSH_T + d / Math.Max(v, 1)));
                            cons.Add(new Con { From = st, To = target, X = st.X, V = Math.Sign(target.X - st.X) * v, M = got, E = pe, Mass = mass, Steer = steer });
                            st.AtkCd = PUSH_T + 0.2f;
                        }
                    }
                    // 法宝：按键释放（不占神识）
                    if (engage && st.KeyCd <= 0)
                    {
                        foreach (var a in st.Arts)
                        {
                            if (!a.Emit || a.Stored < a.Cost) continue;
                            a.Stored -= a.Cost;
                            cons.Add(new Con { From = st, To = target, X = st.X, V = Math.Sign(target.X - st.X) * EMIT_SPEED, M = a.Amount, E = (int)a.E, Mass = 1 + 0.4f * a.Amount });
                        }
                        st.KeyCd = KEY_INTERVAL;
                    }
                    // 阵法：在自家阵旁定时开火
                    if (st.Formation != null && f.Home && st.FormCd <= 0 && st.Formation.Stored >= st.Formation.Cost && d <= RANGE)
                    {
                        st.Formation.Stored -= st.Formation.Cost;
                        cons.Add(new Con { From = st, To = target, X = st.X, V = Math.Sign(target.X - st.X) * EMIT_SPEED, M = st.Formation.Amount, E = (int)st.Formation.E, Mass = 1 + 0.4f * st.Formation.Amount });
                        st.FormCd = st.Formation.Period;
                    }
                    // 肉身相搏：够得着就拳脚相加（打在护体上先被护体挡下）
                    if (!st.Fleeing && d <= MeleeReach && rng() < BlowRate * DT)
                    {
                        float dmg = Blow * f.BodyPow * (0.5f + (float)rng()) / Math.Max(0.1f, target.F.BodyTough);
                        float ab = Math.Min(target.Shield, dmg); target.Shield -= ab; dmg -= ab;
                        if (dmg > 0) Hurt(st, target, dmg);
                    }
                    // 移动：逃者远遁、追者追击；手里没灵力可打的人用两条腿逼近（阶段 3：默认动作，决策层可改）
                    float toT = Math.Sign(target.X - st.X == 0 ? 1 : target.X - st.X);
                    if (st.Fleeing)
                    {
                        float acc = EffBody(st) * f.S * sh.dodge * FORCE / BODY_MASS + ForceAccel(st);
                        Draw(st, st.ShieldE, f.S * sh.dodge * HOLD_COST * DT); SpendForceArts(st, DT);
                        Move(st, -toT, acc);
                    }
                    else if (target.Fleeing && pursue[st.Side] == true)
                    {
                        float acc = EffBody(st) * f.S * (sh.dodge + sh.shield * 0.5f) * FORCE / BODY_MASS + ForceAccel(st);
                        Draw(st, st.ShieldE, f.S * sh.dodge * HOLD_COST * DT); SpendForceArts(st, DT);
                        Move(st, toT, acc);
                    }
                    else if (!HasQiAttack(st))
                    {
                        if (d > MeleeReach * 0.6f) Move(st, toT, 0);
                        else st.V = 0;   // 贴身扭打
                    }
                    st.V -= Math.Sign(st.V) * Math.Min(Math.Abs(st.V), DRAG * st.V * st.V * DT);
                    st.X += st.V * DT;
                    if (st.Fleeing && d > RANGE) st.Escaped = true;
                    // 逃不逃是决策（阶段 3 决策层设 Fleeing）；斗法本身不替人决定逃
                }
                // 凝形飞行与命中
                for (int i = cons.Count - 1; i >= 0; i--)
                {
                    var c = cons[i];
                    c.T += DT;
                    c.M *= 1 - (c.Steer > 0 ? HELD_DECAY : FREE_DECAY) * DT;
                    c.V -= Math.Sign(c.V) * Math.Min(Math.Abs(c.V), C_DRAG * c.V * c.V * DT);
                    c.X += c.V * DT;
                    var tgt = c.To;
                    if (!tgt.Alive || c.M < 0.3f || Math.Abs(c.V) < 5)
                    {
                        if (!tgt.Alive && c.Steer > 0 && c.From.Alive) Recall(c.From, c.E, c.M);   // 目标已倒，手里还牵着的收回来
                        cons.RemoveAt(i); continue;
                    }
                    float r = BODY_R + 3 + 0.25f * c.M;
                    if (Math.Abs(c.X - tgt.X) > r && Math.Sign(tgt.X - c.X) == Math.Sign(c.V)) continue;
                    cons.RemoveAt(i);
                    float tf = Math.Max(0, c.T - (float)rng() * 0.15f);
                    var sh = Shares(tgt.F, tgt.Fleeing);
                    float aDodge = EffBody(tgt) * tgt.F.S * sh.dodge * FORCE / BODY_MASS + ForceAccel(tgt);
                    Draw(tgt, tgt.ShieldE, tgt.F.S * sh.dodge * HOLD_COST * Math.Min(tf, 1));
                    if (0.5f * Math.Max(0, aDodge - c.Steer) * tf * tf > r) { if (c.Steer > 0 && c.From.Alive) Recall(c.From, c.E, c.M); continue; }
                    float left = c.M, kin = Math.Abs(c.V) >= MIN_IMPACT ? 0.5f * c.Mass * c.V * c.V * KINETIC_K : 0;
                    if (tgt.Shield > 0.05f && left > 0)
                    {
                        if (tgt.F.WuxingOn) { var cr = WuXing.Clash((Element)c.E, left, (Element)tgt.ShieldE, tgt.Shield); left = cr.Q1; tgt.Shield = cr.Q2; }
                        else { float m = Math.Min(left, tgt.Shield); left -= m; tgt.Shield -= m; }
                    }
                    float ab = Math.Min(tgt.Shield, kin); tgt.Shield -= ab; kin -= ab;
                    Hurt(c.From, tgt, left * 0.8f + kin);
                }
                var pA = principal[0]; var pB = principal[1];
                if (!pA.Alive || !pB.Alive) break;
                if (pA.Fleeing && pursue[1] == false) { pA.Escaped = true; break; }
                if (pB.Fleeing && pursue[0] == false) { pB.Escaped = true; break; }
                // 灵力打空也不算完：还能拳脚相搏，打到有人倒下或时间到
            }
            // 收回
            foreach (var st in states) if (!st.Dead && st.Shield > 0) { Recall(st, st.ShieldE, st.Shield); st.Shield = 0; }
            foreach (var c in cons) if (c.Steer > 0 && !c.From.Dead) Recall(c.From, c.E, c.M);

            var res = new DuelResult { Time = t };
            var A = principal[0]; var B = principal[1];
            if (A.Dead || A.Escaped || A.Down) res.Winner = 1;
            else if (B.Dead || B.Escaped || B.Down) res.Winner = 0;
            else
            {
                float ha = A.Hp / A.F.HpMax, hb = B.Hp / B.F.HpMax;
                if (Math.Abs(ha - hb) > 0.01f) res.Winner = ha > hb ? 0 : 1;
                else { float qa = Total(A.Pools) + A.Shield, qb = Total(B.Pools) + B.Shield; res.Winner = Math.Abs(qa - qb) > 0.5f ? (qa > qb ? 0 : 1) : (rng() < 0.5 ? 0 : 1); }
            }
            var loser = principal[1 - res.Winner];
            res.LoserDied = loser.Dead;
            res.LoserDown = loser.Down;
            res.LoserEscaped = !loser.Dead && !loser.Down;
            foreach (var s in states)
                res.States.Add(new FighterResult { Id = s.F.Id, Side = s.Side, Hp = s.Hp, HpMax = s.F.HpMax, Spent = s.Spent, Dealt = s.Dealt, Taken = s.Taken, Dead = s.Dead, Down = s.Down, Arts = s.Arts, Formation = s.Formation });
            return res;
        }

        static St Make(Fighter f, int side, float x)
        {
            int dom = 0; for (int e = 1; e < 5; e++) if (f.Counts[e] > f.Counts[dom]) dom = e;
            return new St
            {
                F = f, Side = side, X = x, Hp = f.HpMax, Pools = (float[])f.Pools.Clone(), ShieldE = dom,
                Arts = f.Arts.Select(a => new DuelArt { Emit = a.Emit, Amount = a.Amount, E = a.E, Stored = a.Stored, Cost = a.Cost, Accel = a.Accel, Ref = a.Ref }).ToList(),
                Formation = f.Formation == null ? null : new DuelFormation { Amount = f.Formation.Amount, Stored = f.Formation.Stored, Cost = f.Formation.Cost, Period = f.Formation.Period, E = f.Formation.E, Ref = f.Formation.Ref },
            };
        }
    }
}
