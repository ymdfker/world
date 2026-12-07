// 心魔誓（设计稿第 7 节）：天道记下誓言；违背就心魔加深。发不发誓、誓什么、守不守由人决定
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

namespace Xianxia.Sim
{
    public enum ClauseKind { NoAttack, Give, Teach, Defend }   // 不许攻击某人；到期前给某人东西；到期前教某人；某人遇袭时相助
    public sealed class Clause { public ClauseKind Kind; public int Who; public long Due = -1; public string Thing; public bool Done; }
    public sealed class Oath { public int Id; public long At; public List<Clause> Clauses = new List<Clause>(); public bool Broken; }
    public enum DeedKind { Attack, Give, Teach, LeftUnaided }    // 实际做了什么（LeftUnaided：某人遇袭而自己在附近没出手）
    public sealed class Deed { public DeedKind Kind; public int Target; public string Thing; }

    public partial class WorldSim
    {
        int _oathNextId = 1;

        // 条款里「什么东西」「什么知识」的写法；Clause.Thing 用同样的写法，空 = 不限
        public static string ThingKey(object t) => t switch
        {
            HerbItem h => "herb:" + h.Sp,
            OreStack o => "ore:" + o.Id,
            Food f => "food:" + f.Kind,
            Pill p => "pill:" + p.Main,
            ArtItem it => "art:" + it.Template,
            JadeSlip j => "slip:" + j.Kind,
            _ => "",
        };
        public static string KnowKey(KnowKind kind, KnownTech t, Recipe r, Design d) =>
            kind == KnowKind.Tech ? "tech:" + t?.Id : kind == KnowKind.Recipe ? "recipe:" + r?.Key : "design:" + d?.Key;

        public Oath Swear(Agent a, params Clause[] clauses)
        {
            var o = new Oath { Id = _oathNextId++, At = Field.Tick };
            o.Clauses.AddRange(clauses);
            a.Oaths.Add(o);
            return o;
        }

        // 一件事做了：违背的誓言作废并罚；履行了的义务记下
        public void CheckOath(Agent a, Deed d)
        {
            foreach (var o in a.Oaths)
            {
                if (o.Broken) continue;
                foreach (var c in o.Clauses)
                {
                    if (c.Done || c.Who != d.Target) continue;
                    bool hit = string.IsNullOrEmpty(c.Thing) || c.Thing == d.Thing;
                    if (c.Kind == ClauseKind.NoAttack && d.Kind == DeedKind.Attack) { Break(a, o); break; }
                    if (c.Kind == ClauseKind.Defend && d.Kind == DeedKind.LeftUnaided) { Break(a, o); break; }
                    if (hit && c.Kind == ClauseKind.Give && d.Kind == DeedKind.Give) c.Done = true;
                    if (hit && c.Kind == ClauseKind.Teach && d.Kind == DeedKind.Teach) c.Done = true;
                }
            }
        }

        // 每月：到期没履行的义务
        void CheckOathsDue(Agent a)
        {
            foreach (var o in a.Oaths)
                if (!o.Broken && o.Clauses.Any(c => !c.Done && c.Due >= 0 && Field.Tick > c.Due && (c.Kind == ClauseKind.Give || c.Kind == ClauseKind.Teach)))
                    Break(a, o);
        }

        void Break(Agent a, Oath o)
        {
            o.Broken = true;
            a.Xinmo++;
            if (a.IsPlayer) Log("你违背了心魔誓，心魔又深一层", a, true);
        }
    }
}
