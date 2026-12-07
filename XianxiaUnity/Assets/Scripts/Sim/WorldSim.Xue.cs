// 世界模拟 · 窍穴：出生、引气入体、冲穴、开穴、玩家亲手引导（加压 / 受损）
// 规则见 Rules/Meridians.cs。做不做、冲哪个、推多少，由人自己决定（阶段 3）；这里只管做了会怎样。
using System;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public sealed partial class WorldSim
    {
        public const float GuideLow = 0.45f;   // 引导加压：绿区下沿
        public const int HurtMonths = 6;       // 经脉受损后多少个月冲不得
        public const float InductK = 0.05f;    // 引气入体：每月从脚下灌进未开亲近窍穴 = 该属性浓度 × InductK

        // 玩家没选目标（或目标失效）时自动选了一个：3D 层据此提示
        public event Action<Agent, int> OnAutoTarget;

        // 引导加压的红线：神识越强越稳
        public static float Redline(Agent a) => 0.7f + 0.25f * Math.Min(1f, a.Shenshi / 220f);

        // 出生：窍穴全没开
        void InitXue(Agent a)
        {
            a.XueOpen = 0; a.XueTarget = -1;
            for (int i = 0; i < Xue; i++) { a.XueCap[i] = 0; a.XueFill[i] = 0; a.XueHurtUntil[i] = 0; }
            for (int e = 0; e < 5; e++) a.QiE[e] = 0;
            RecalcEff(a);
        }

        public void RecalcEff(Agent a) => Meridians.Efficiency(a.XueElem, a.XueOpen, a.XueCap, a.Eff);
        public bool Hurt(Agent a, int i) => i >= 0 && i < Xue && a.XueHurtUntil[i] > Field.Tick;
        public bool CanTarget(Agent a, int i) => Meridians.Openable(a.XueElem, a.XueOpen, i) && !Hurt(a, i);
        public bool SetTarget(Agent a, int i) { if (!CanTarget(a, i)) return false; a.XueTarget = i; return true; }

        // 冲开 t 还要从体内推出多少灵气（路途散失和转化损耗都算上）；冲不得返回 0
        public float PushNeed(Agent a, int t)
        {
            if (!CanTarget(a, t)) return 0;
            var r = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
            return r.Keep > 0 ? Math.Max(0, a.XueCap0[t] - a.XueFill[t]) / r.Keep : 0;
        }

        // 最省灵气的可冲窍穴（给玩家自动选目标用，不是 NPC 的行为）
        public int CheapestTarget(Agent a)
        {
            int best = -1; float bn = float.MaxValue;
            for (int t = 0; t < Xue; t++) { if (!CanTarget(a, t)) continue; float n = PushNeed(a, t); if (n < bn) { bn = n; best = t; } }
            return best;
        }

        // 开穴：容量 = 天生容量，灌进去的灵气成为该属性的存量
        public void OpenXue(Agent a, int i)
        {
            if (a.IsOpen(i) || a.XueElem[i] < 0) return;
            bool first = a.XueOpen == 0;
            a.XueOpen |= 1UL << i;
            a.XueCap[i] = a.XueCap0[i];
            a.QiE[a.XueElem[i]] += a.XueFill[i];
            a.XueFill[i] = 0;
            RecalcEff(a);
            if (first && a.Realm == 0) a.Life = Math.Max(a.Life, RealmLife[0] * Rand(0.85f, 1.15f));   // 引气入体，踏入练气
            if (a.IsPlayer) Log($"你开辟了「{Meridians.Names[i]}」（第 {a.Opened} 个窍穴）", a);
        }

        // 引气入体：一窍未开时，脚下与未开亲近窍穴同属性的灵气慢慢灌进去，灌满天生容量就开了（只开第一个）
        void Induct(Agent a, float scale)
        {
            if (a.XueOpen != 0) return;
            int cx = (int)a.X, cy = (int)a.Y;
            for (int i = 0; i < Xue; i++)
            {
                int e = a.XueElem[i];
                if (e < 0) continue;
                float need = a.XueCap0[i] - a.XueFill[i];
                a.XueFill[i] += Field.Absorb(cx, cy, (Element)e, Math.Min(need, Field.At(cx, cy, (Element)e) * InductK * scale));
                if (a.XueFill[i] >= a.XueCap0[i] - 1e-4f) { OpenXue(a, i); return; }
            }
        }

        public struct PushResult { public float Drawn, Arrived; public bool Opened; }

        // 冲穴：从起点窍穴那一属性的存量里推出至多 amount，沿最省的路线灌进 t；路上散失、转化损耗散回脚下；灌满就开
        public PushResult Push(Agent a, int t, float amount)
        {
            var res = new PushResult();
            if (!CanTarget(a, t) || amount <= 0) return res;
            var rt = Meridians.BestRoute(a.XueElem, a.XueOpen, t);
            if (rt.Src >= 0 && a.QiE[a.XueElem[rt.Src]] <= 1e-6f)   // 最省的那条起点没灵气了：换一条有灵气可推的
            {
                var alt = Meridians.BestRoute(a.XueElem, a.XueOpen, t, j => a.QiE[a.XueElem[j]] > 1e-6f);
                if (alt.Src >= 0) rt = alt;
            }
            if (rt.Src < 0 || rt.Keep <= 0) return res;
            int se = a.XueElem[rt.Src];
            float need = Math.Max(0, a.XueCap0[t] - a.XueFill[t]) / rt.Keep;
            float drawn = Math.Min(Math.Min(amount, need), a.QiE[se]);
            if (drawn <= 0) return res;
            a.QiE[se] -= drawn;
            float arrive = drawn * rt.Keep;
            a.XueFill[t] += arrive;
            Field.Deposit((int)a.X, (int)a.Y, (Element)se, drawn - arrive);
            res.Drawn = drawn; res.Arrived = arrive;
            if (a.XueFill[t] >= a.XueCap0[t] - 1e-4f) { OpenXue(a, t); res.Opened = true; }
            return res;
        }

        void EnsureTarget(Agent a)
        {
            if (CanTarget(a, a.XueTarget)) return;
            a.XueTarget = CheapestTarget(a);
            if (a.IsPlayer && a.XueTarget >= 0) OnAutoTarget?.Invoke(a, a.XueTarget);
        }

        public struct GuideResult { public float Added; public bool Hurt, Opened; }

        // 亲手引导（玩家打坐时在内视里按住左键）：pressure 0–1，monthsPerSec 当前光阴流速
        //   绿区 [0.45, 红线]：每秒推出 1.5 倍自动吸纳速度（至少每秒所需的 2%）
        //   超过红线：经脉受损——存量散三成、目标里灌进的散一半（都回脚下灵气场），这个窍穴半年冲不得，改选别的
        public GuideResult Guide(Agent a, float dt, float pressure, float monthsPerSec)
        {
            var r = new GuideResult();
            if (!a.Meditating) return r;
            EnsureTarget(a);
            if (!CanTarget(a, a.XueTarget)) return r;
            int t = a.XueTarget;
            if (pressure > Redline(a))
            {
                LoseQi(a, 0.3f);
                float spill = a.XueFill[t] * 0.5f;
                a.XueFill[t] -= spill;
                Field.Deposit((int)a.X, (int)a.Y, (Element)a.XueElem[t], spill);
                a.XueHurtUntil[t] = Field.Tick + HurtMonths;
                r.Hurt = true;
                if (a.IsPlayer) Log($"冲击「{Meridians.Names[t]}」用力过猛，经脉受损，半年内冲不得", a);
                EnsureTarget(a);
                return r;
            }
            if (pressure < GuideLow) return r;
            float rate = 1.5f * Math.Max(a.LastGain * monthsPerSec, PushNeed(a, t) * 0.02f) * dt;
            var p = Push(a, t, rate);
            r.Added = p.Drawn; r.Opened = p.Opened;
            return r;
        }

        public const float WidenK = 0.5f;
        // 拓宽效率：越撑越难（现容量 / 天生容量 越大，w 越小）
        public static float WidenW(Agent a, int i) => a.XueCap0[i] > 0 && a.XueCap[i] > 0 ? WidenK / (a.XueCap[i] / a.XueCap0[i]) : 0;

        // 拓宽：从该窍穴属性的存量里取 q 压进已开的窍穴 i，容量 + q×w（这份灵气留在撑出来的新空间里），其余散回脚下。
        // 压力过红线则经脉受损（同冲穴）。返回容量增量
        public float Widen(Agent a, int i, float q, float pressure = GuideLow)
        {
            if (i < 0 || i >= Xue || !a.IsOpen(i) || Hurt(a, i) || q <= 0) return 0;
            int e = a.XueElem[i];
            if (pressure > Redline(a))
            {
                LoseQi(a, 0.3f);
                a.XueHurtUntil[i] = Field.Tick + HurtMonths;
                if (a.IsPlayer) Log($"拓宽「{Meridians.Names[i]}」用力过猛，经脉受损", a);
                return 0;
            }
            q = Math.Min(q, a.QiE[e]);
            if (q <= 0) return 0;
            float dc = q * WidenW(a, i);
            a.QiE[e] -= q;
            a.XueCap[i] += dc;
            a.QiE[e] += dc;
            Field.Deposit((int)a.X, (int)a.Y, (Element)e, q - dc);
            RecalcEff(a);
            return dc;
        }
    }
}
