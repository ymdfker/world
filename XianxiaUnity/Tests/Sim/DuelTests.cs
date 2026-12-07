// 斗法结局：0 血倒地，−50% 血才死；倒地也算分出胜负
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Rules;

public static class DuelTests
{
    static Fighter F(string id, float pool, float hp) { var f = new Fighter { Id = id, HpMax = hp, S = 60, KillIntent = 1 }; f.Counts[0] = 10; f.Pools[0] = pool; return f; }

    public static void Register()
    {
        T.Case("结局阈值：血 > 0 站着；0 到 −50% 倒地；再低才死", () =>
        {
            T.Eq(Duel.Fate.Up, Duel.FateOf(1, 100), "站着");
            T.Eq(Duel.Fate.Down, Duel.FateOf(0, 100), "0 血倒地");
            T.Eq(Duel.Fate.Down, Duel.FateOf(-49, 100), "−49 倒地");
            T.Eq(Duel.Fate.Dead, Duel.FateOf(-50, 100), "−50 死");
        });
        T.Case("强弱悬殊：弱者倒地或死，倒地的人有记录；死的人血一定低于 −50%", () =>
        {
            int down = 0, dead = 0;
            var rng = new Random(7);
            for (int k = 0; k < 40; k++)
            {
                var fb = F("B", 0, 100); fb.Caution = 0;   // 不想逃：看倒地/死
                // 血低于 35% 的人总会想逃（Caution=0 也一样），而逃起来靠身法、不费灵气，S=60 的强者追不上；
                // 所以强者神识要大到一两下就把弱者打空：S=200 打到倒地，S=300 一下打死
                var fa = F("A", 2000, 100); fa.S = k % 2 == 0 ? 200 : 300;
                var r = Duel.Run(new List<Fighter> { fa }, new List<Fighter> { fb }, () => rng.NextDouble());
                T.Eq(0, r.Winner, "强者赢");
                var b = r.States[1];
                T.True(b.Down || b.Dead || r.LoserEscaped, "弱者倒地、死或逃");
                if (b.Dead) { dead++; T.True(b.Hp <= -0.5f * b.HpMax, $"死者血 {b.Hp}"); }
                if (b.Down) { down++; T.True(b.Hp <= 0 && b.Hp > -0.5f * b.HpMax, $"倒地血 {b.Hp}"); T.True(r.LoserDown, "结果标倒地"); }
            }
            T.True(down > 0 && dead > 0, $"倒地 {down}、死 {dead}");
        });
    

        // 肉身相搏：凡人没有灵气也能互殴
        static Fighter Mortal(string id, float pow = 1, float hp = 100) => new Fighter { Id = id, S = 0, HpMax = hp, BodyPow = pow, KillIntent = 1 };
        T.Case("凡人互殴：总有人倒下，几十秒分出胜负，多半是倒地而非打死", () =>
        {
            int down = 0, dead = 0, both = 0; float tSum = 0;
            for (int k = 0; k < 60; k++)
            {
                var rng = new Random(100 + k);
                var r = Duel.Run(new List<Fighter> { Mortal("A") }, new List<Fighter> { Mortal("B") }, () => rng.NextDouble());
                var l = r.States[1 - r.Winner];
                if (l.Dead) dead++; else if (l.Down) down++; else both++;
                tSum += r.Time;
            }
            Console.WriteLine($"    凡人互殴 60 场：倒地 {down}、死 {dead}、都站着 {both}、平均 {tSum / 60:F0} 秒");
            T.True(both == 0, $"都站着 {both}");
            T.True(down > dead * 5, $"倒地 {down} 应远多于死 {dead}");
            T.True(tSum / 60 > 10 && tSum / 60 < 60, $"平均 {tSum / 60} 秒");
        });
        T.Case("练气修士（有灵气）对凡人：修士 ≥90% 胜", () =>
        {
            int win = 0;
            for (int k = 0; k < 50; k++)
            {
                var rng = new Random(300 + k);
                var c = F("C", 200, 110); c.BodyPow = 1.1f;
                var r = Duel.Run(new List<Fighter> { c }, new List<Fighter> { Mortal("M") }, () => rng.NextDouble());
                if (r.Winner == 0) win++;
            }
            T.True(win >= 45, $"修士胜 {win}/50");
        });
        T.Case("孩子对成年人：成年人多半赢", () =>
        {
            int win = 0;
            for (int k = 0; k < 50; k++)
            {
                var rng = new Random(500 + k);
                var r = Duel.Run(new List<Fighter> { Mortal("Adult") }, new List<Fighter> { Mortal("Kid", 0.58f, 50) }, () => rng.NextDouble());
                if (r.Winner == 0) win++;
            }
            T.True(win >= 45, $"成年人胜 {win}/50");
        });
        T.Case("灵力零碎（两种属性各 0.3，凝不成一团）：照样逼近拳脚相搏，有人倒下", () =>
        {
            for (int k = 0; k < 10; k++)
            {
                var rng = new Random(700 + k);
                Fighter Crumbs(string id) { var f = new Fighter { Id = id, S = 60, HpMax = 100 }; f.Counts[0] = 3; f.Counts[1] = 3; f.Pools[0] = 0.3f; f.Pools[1] = 0.3f; return f; }
                var r = Duel.Run(new List<Fighter> { Crumbs("A") }, new List<Fighter> { Crumbs("B") }, () => rng.NextDouble());
                var l = r.States[1 - r.Winner];
                T.True(l.Down || l.Dead, $"第 {k} 场败者血 {l.Hp}，用时 {r.Time}");
            }
        });
        T.Case("拳脚伤害：每秒伤害随力道、硬度", () =>
        {
            T.True(Duel.BodyDamagePerSec(1, 1) > 2 && Duel.BodyDamagePerSec(1, 1) < 8, $"凡人 {Duel.BodyDamagePerSec(1, 1)}");
            T.True(Duel.BodyDamagePerSec(2, 1) > Duel.BodyDamagePerSec(1, 1) && Duel.BodyDamagePerSec(1, 2) < Duel.BodyDamagePerSec(1, 1), "单调");
        });
    }
}
