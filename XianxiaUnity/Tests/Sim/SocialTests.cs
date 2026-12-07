// 人与人之间：灵气是自身的，抢不走、买不来、给不了；交易、抢夺、杀人只动身外之物
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;
using Xianxia.Sim;

public static class SocialTests
{
    static HerbItem Herb(Element e, float p) { var h = new HerbItem { M = 1, Age = p / 3, Sp = "qingling" }; h.Q[(int)e] = p; return h; }
    static Pill PillOf(Element e, float q) { var p = new Pill { Count = 1, Imp = 0.5f, Temp = 0 }; p.Q[(int)e] = q; return p; }

    public static void Register()
    {
        T.Case("杀人：凶手不得死者灵气，死者一身修为全散回天地；死后遗物落在原地", () =>
        {
            var s = TH.Sim();
            var dead = TH.Cultivator(s, 30, 30); var killer = TH.Cultivator(s, 31, 30);
            dead.Bag.Add(Herb(Element.Wood, 20));
            float kq = killer.Qi;
            double before = TH.FieldSum(s) + WorldSim.BodyQi(dead);
            s.Die(dead, "killed", killer);
            T.Near(kq, killer.Qi, 1e-6, "凶手灵气不变");
            T.Near(before, TH.FieldSum(s), 1e-2, "死者灵气全部回到灵气场");
            T.Eq(0, killer.Bag.Count, "凶手不会自动得到遗物");
            T.True(s.Ground.Any(g => g.Thing is HerbItem), "遗物落在地上");
        });
        T.Case("抢夺：双方灵气都不变；夺走对胜者最值钱的身外之物", () =>
        {
            var s = TH.Sim();
            var loser = TH.Cultivator(s, 30, 30); var winner = TH.Cultivator(s, 31, 30);
            winner.Traits.Greed = 0.2f;   // 不贪：只拿一件
            float lq = loser.Qi, wq = winner.Qi;
            var cheap = Herb(Element.Wood, 10); var dear = Herb(Element.Wood, 200);
            loser.Bag.Add(cheap); loser.Bag.Add(dear);
            T.True(s.Rob(loser, winner) == null && loser.Bag.Count == 2, "败者没倒地、也没放弃抵抗：什么也拿不走");
            s.KnockDown(loser);
            string took = s.Rob(loser, winner);
            T.Near(lq, loser.Qi, 1e-6, "败者灵气不变"); T.Near(wq, winner.Qi, 1e-6, "胜者灵气不变");
            T.True(winner.Bag.Contains(dear) && !loser.Bag.Contains(dear), "最值钱的那株被夺走");
            T.True(loser.Bag.Contains(cheap), "只拿一件");
            T.True(took != null && took.Contains("灵药"), $"返回夺走了什么：{took}");
            var poor = TH.Cultivator(s, 32, 30); s.KnockDown(poor);
            T.True(s.Rob(poor, winner) == null, "身无长物：什么也抢不到");
        });
        T.Case("旁人眼中的身家只算身外之物", () =>
        {
            var s = TH.Sim();
            var a = TH.Cultivator(s, 30, 30);
            a.Dantian = 300; a.Body = 50;
            T.Near(0, s.Carried(a), 1e-6, "空手：灵气再多也不算身家");
            a.Bag.Add(Herb(Element.Wood, 100));
            T.True(s.Carried(a) > 0, "带着灵药就有身家");
        });
        T.Case("灵气是自身的：徒弟修炼不会让师父的灵气变多", () =>
        {
            var s = TH.Sim();
            var m = TH.Cultivator(s, 30, 30); m.Realm = 1;
            var d = TH.Cultivator(s, 30, 31); for (int e = 0; e < 5; e++) d.QiE[e] = 0;
            s.Apprentice(d, m);
            float mq = m.Qi;
            for (int k = 0; k < 6; k++) s.Cultivate(d);
            T.Near(mq, m.Qi, 1e-6, "师父灵气不因徒弟修炼而增加");
        });
        T.Case("以物易物：只动身外之物、不动灵气；分量不够不换，白送照收", () =>
        {
            var s = TH.Sim();
            var npc = TH.Cultivator(s, 30, 30); var pl = TH.Cultivator(s, 31, 30); pl.IsPlayer = true;
            float nq = npc.Qi, pq = pl.Qi;
            var mine = Herb(Element.Wood, 150); var mine2 = Herb(Element.Wood, 5); var pill = PillOf(Element.Wood, 40);
            var his = Herb(Element.Wood, 60);
            pl.Bag.Add(mine); pl.Bag.Add(mine2); pl.Pills.Add(pill); npc.Bag.Add(his);
            var none = new List<HerbItem>(); var noP = new List<Pill>();
            T.True(!s.WouldSwap(npc, pl, new List<HerbItem> { mine2 }, noP, new List<HerbItem> { his }, noP, out _, out _), "拿小的换大的：不换");
            T.True(s.WouldSwap(npc, pl, new List<HerbItem> { mine }, noP, new List<HerbItem> { his }, noP, out float g, out float l), $"拿大的换小的：换（得 {g:F0} 失 {l:F0}）");
            T.True(s.WouldSwap(npc, pl, none, new List<Pill> { pill }, none, noP, out _, out _), "白送丹药：收下");
            T.True(!s.WouldSwap(npc, pl, none, noP, new List<HerbItem> { his }, noP, out _, out _), "白要：不给");
            T.True(s.DoSwap(pl, npc, new List<HerbItem> { mine }, noP, new List<HerbItem> { his }, noP), "交换成功");
            T.True(npc.Bag.Contains(mine) && pl.Bag.Contains(his) && !pl.Bag.Contains(mine) && !npc.Bag.Contains(his), "东西换了手");
            T.Near(nq, npc.Qi, 1e-6, "他的灵气不变"); T.Near(pq, pl.Qi, 1e-6, "你的灵气不变");
            T.True(!s.DoSwap(pl, npc, new List<HerbItem> { mine }, noP, none, noP), "已经不在身上的东西给不出去");
        });
    }
}
