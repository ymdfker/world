// 身体·第 3 组：意志补丁（喂养、求偶、做法记储藏、看人失败的等待）。不写行为规则：只补决策 / 记忆里缺的量
using System;
using System.Linq;
using System.Collections.Generic;
using Xianxia.Rules;
using Xianxia.Body;
using Xianxia.Cognition;
using Xianxia.Sense;
using Xianxia.Volition;
using Xianxia.Act;

public static class WillPatchTests
{
    const string Farm = "Push=Press F128 v0";
    public static void Register()
    {
        T.Case("意志补丁·1 有饿孩子的父母比无孩子者干活多、存得多，并把吃的给孩子", () =>
        {
            using (var p = new Pop(31))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0;
                var par = new List<Body>(); var lone = new List<Body>(); var kids = new List<Body>();
                for (int h = 0; h < 6; h++)
                {
                    float x = 20 + h * 6;
                    var mo = p.Add(0, x, 20, 28, true, (Farm, "持:Sugar", 20)); var da = p.Add(0, x, 20, 30, false, (Farm, "持:Sugar", 20));
                    kids.Add(p.Kid(mo, da, 5)); kids.Add(p.Kid(mo, da, 8));            // 两个半大孩子（自己不会做）
                    par.Add(mo); par.Add(da);
                    lone.Add(p.Add(0, x + 3, 20, 29, h % 2 == 0, (Farm, "持:Sugar", 20)));
                }
                p.NoBirth = true;                                                     // 只看喂养：不生新的
                int wp = 0, wl = 0; float gp = 0, gl = 0;
                for (int k = 0; k < 24; k++)
                {
                    p.Step();
                    foreach (var b in par) if (p.Did.TryGetValue(b.Id, out var d) && d.ok) { wp++; gp += d.kg; }
                    foreach (var b in lone) if (p.Did.TryGetValue(b.Id, out var d) && d.ok) { wl++; gl += d.kg; }
                }
                float rp = wp / (float)par.Count, rl = wl / (float)lone.Count;
                float fed = p.Fed.Where(f => kids.Any(c => c.Id == f.to)).Sum(f => f.kg);
                Console.WriteLine($"      两年里人均干活月数：父母 {rp:F1}，无孩子 {rl:F1}；人均收 {gp / par.Count:F0} / {gl / lone.Count:F0} kg；喂孩子 {fed:F0} kg，孩子活 {kids.Count(c => c.Alive)}/{kids.Count}");
                T.True(rp >= 1.3f * rl, "父母干活多");
                T.True(gp / par.Count >= 1.3f * gl / lone.Count, "父母存（收）得多");
                T.True(fed > 0 && kids.Count(c => c.Alive) >= 10, "把吃的给孩子，孩子活着");
            }
        });
        T.Case("意志补丁·2 婴儿哭时母亲喂奶；无人喂的婴儿饿死", () =>
        {
            using (var p = new Pop(32))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0; p.NoBirth = true;
                var mo = p.Add(0, 20, 20, 25, true, (Farm, "持:Sugar", 20)); var da = p.Add(0, 20, 20, 27, false, (Farm, "持:Sugar", 20));
                var baby = p.Kid(mo, da, 0);
                var lost = p.Add(0, 60, 20, 25, true); var orphan = p.Kid(lost, null, 0); lost.Alive = false;   // 远处、娘已死
                int cried = 0, milk = 0, cryMilk = 0;
                for (int k = 0; k < 12; k++)
                {
                    p.Step();
                    bool c = p.Cried.Contains(baby.Id), m = p.Fed.Any(f => f.to == baby.Id && f.milk);
                    if (c) cried++; if (m) milk++; if (c && m) cryMilk++;
                }
                Console.WriteLine($"      一年：婴儿{(baby.Alive ? "活" : "死:" + baby.Cause)} 哭 {cried} 月，吃奶 {milk} 月（哭的月里喂 {cryMilk}）；孤儿 {(orphan.Alive ? "活" : "死")}，哭过 {p.CryCount(orphan.Id)} 回");
                T.True(baby.Alive && milk >= 6, "母亲喂奶，婴儿活");   // 原 ≥10 月按旧表「婴儿月需 4 kg」（无出处）；统一后按 Kleiber + 长身体，3.5 kg 婴儿月需约 1.5–2.5 kg，一月的奶（≈4 kg）够一个半到两个多月
                T.True(cried > 0 && cryMilk >= cried * 0.8f, "哭了就喂");
                T.True(!orphan.Alive && p.CryCount(orphan.Id) > 0, "无人喂的婴儿哭过、饿死");
            }
        });
        T.Case("意志补丁·3 挑壮、能养的配对；双方同意才成；养不起时少生", () =>
        {
            int strong = 0, n = 0;
            for (int s = 0; s < 5; s++)
                using (var p = new Pop(330 + s))
                {
                    p.Yield = (a, g, mo) => 0;
                    var her = p.Add(0, 20, 20, 22, true); p.Give(her, 80);
                    var big = p.Add(0, 20.5f, 20, 24, false); big.Mass = 80; for (int k = 0; k < 4; k++) p.Give(big, 30);   // 壮、有存粮
                    var thin = p.Add(0, 19.5f, 20, 24, false); thin.Mass = 45; p.Give(thin, 15);
                    for (int k = 0; k < 12 && her.PregnantAt < 0; k++) p.Step();
                    if (her.PregnantAt >= 0) { n++; if (her.PregFather == big.Id) strong++; }
                }
            Console.WriteLine($"      五回里怀上 {n} 回，其中壮而有粮的父亲 {strong} 回");
            T.True(n >= 4 && strong >= n - 1, "挑壮、能养的");

            using (var p = new Pop(340))
            {
                var her = p.Add(0, 20, 20, 22, true); her.Drive = new[] { 1f, 0, 0.3f, 0.2f };   // 她不看重血脉
                var him = p.Add(0, 20, 20, 24, false); p.Give(him, 60); p.Give(her, 60);
                for (int k = 0; k < 12; k++) p.Step();
                Console.WriteLine($"      她不愿：他提了 {p.Asked(him.Id)} 回，她怀上 {(her.PregnantAt >= 0 ? "是" : "否")}");
                T.True(p.Asked(him.Id) > 0 && her.PregnantAt < 0 && p.Births == 0, "一方不同意不成");
            }

            int rich = 0, poor = 0;
            using (var p = new Pop(341))
            {
                p.Yield = (a, g, mo) => a != Farm ? 0 : g == 0 ? 40 : 12;            // 1 群收得仅够自己吃
                for (int g = 0; g < 2; g++)
                    for (int i = 0; i < 16; i++) p.Add(g, 20 + 100 * g + (i % 4) * 0.5f, 20 + (i / 4) * 0.5f, 18 + i % 8, i % 2 == 0, (Farm, "持:Sugar", 20));
                p.Years(5);
                rich = p.Bs.All.Count(b => b.MotherId != 0 && p.Group[b.Id] == 0); poor = p.Bs.All.Count(b => b.MotherId != 0 && p.Group[b.Id] == 1);
            }
            Console.WriteLine($"      五年生：有余的群 {rich}，仅够吃的群 {poor}");
            T.True(rich >= 4 && poor <= 0.6f * rich, "养不起时少生");
        });
        T.Case("意志补丁·4 多代：不代喂、不代配，人群照样延续", () =>
        {
            using (var p = new Pop(34))
            {
                p.Yield = (a, g, mo) => a == Farm ? 40 : 0;
                for (int i = 0; i < 20; i++) p.Add(0, 20 + (i % 5) * 0.5f, 20 + (i / 5) * 0.5f, 16 + i % 12, i % 2 == 0, (Farm, "持:Sugar", 20));
                var first = p.Bs.All.Select(b => b.Id).ToHashSet();
                p.Years(40);
                int alive = p.Alive.Count(), g2 = p.Bs.All.Count(b => b.MotherId != 0 && !first.Contains(b.MotherId));
                Console.WriteLine($"      40 年：活 {alive} 人，生 {p.Births}，孙辈及以下 {g2}，开头的还活 {p.Alive.Count(b => first.Contains(b.Id))}");
                T.True(alive >= 15, "人群还在");
                T.True(g2 >= 3, "有孙辈");
            }
        });
        T.Case("意志补丁·5 晒过东西的人记得晒干放得久；晒干做法被学去、传开", () =>
        {
            using (var p = new Pop(35))
            {
                const string sun = "Push=Press F8 v0";
                p.Yield = (a, g, mo) => a == Farm ? (mo % 12 < 3 ? 60 : 14) : 0;     // 一年收三个月的大头，余月仅够吃
                p.Wet = 0.6f; p.Merge = false; p.Sun = sun;                           // 收的是湿谷，各收各一份；晒 = 搭架代晒干
                var dryer = p.Add(0, 20, 20, 30, false, (Farm, "持:Sugar", 20), (sun, "持:Sugar", 20));
                p.Ms.Of(dryer).RecipeOf(sun, "持:Sugar").Reuse = true;                // 他晒过：知道晒是让手上那份变干
                var folk = new List<Body>();
                for (int i = 0; i < 11; i++) folk.Add(p.Add(0, 20 + (i % 4) * 0.4f, 20.4f + (i / 4) * 0.4f, 22 + i, i % 2 == 0, (Farm, "持:Sugar", 20)));
                p.NoBirth = true;
                p.Years(1);
                var dr = p.Ms.Of(dryer).RecipeOf(sun, "持:Sugar"); var wr = p.Ms.Of(folk[0]).RecipeOf(Farm, "持:Sugar");   // 不晒的人
                Console.WriteLine($"      一年后：晒的人记得晒干的放 {dr.Kept:F1} 月（含水 {dr.Wet:F2}）；不晒的人见湿收的 {wr.Spoil:F1} 月就坏（含水 {wr.Wet:F2}）");
                T.True(dr.Kept >= 3 && dr.Spoil < 0 && wr.Spoil >= 0 && wr.Spoil < 1, "晒干的放得久、湿的放不住（经验）");
                p.Years(3);
                int know = folk.Count(b => b.Alive && p.Ms.Of(b).RecipeOf(sun, "持:Sugar") != null);
                int use = 0; for (int k = 0; k < 12; k++) { p.Step(); use += p.Done.Count(d => d.r.Act == sun && folk.Any(f => f.Id == d.id)); }
                Console.WriteLine($"      四年后：{know}/11 人学会晒，一年里照做 {use} 回");
                T.True(know >= 6 && use >= 6, "晒干做法传开");
            }
        });
        T.Case("意志补丁·6 看人生火：等到着才记成，没马上着不算没成", () =>
        {
            var m = new Mind(1); long tk = 100; const int who = 2;
            string act = "Push=" + Push.Rub(32, 1).Sig; var dry = new[] { "旁:干" };
            m.Esteem = _ => 1;
            List<Percept> Saw(bool rub, int fire)
            {
                var l = new List<Percept> { new Percept { By = Channel.Light, Body = true, Who = who, X = 1, Y = 0, Clarity = 20, Kind = -1, Age = 30 } };
                if (rub) l.Add(new Percept { By = Channel.Light, Who = who, X = 1, Y = 0, Clarity = 20, What = new Change { Of = Subject.Body, Id = who, Prop = "Push", To = Push.Rub(32, 1).Sig } });
                if (fire > 0) l.Add(new Percept { By = Channel.Light, Who = 0, X = 1.5f, Y = 0, Clarity = 20, What = new Change { Of = Subject.Thing, Id = fire, Prop = "Burning", From = false, To = true } });
                return l;
            }
            // 从未成过（祖传）：按看到的动作时长等
            var r = new Recipe { Act = act, Outcome = "Burning=True", Strength = 20, Via = new[] { Ancestors.Elder } }; r.Conds["旁:干"] = 2; m.Inherit(r, tk); r = m.RecipeOf(act, "Burning=True");
            int t0 = r.Tries;
            for (int s = 0; s <= 40; s += 5) m.Take(Saw(true, 0), 0, 0, 30, tk, dry, s);
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 60);
            T.True(r.Tries == t0, "磨着、刚停：不记失败");
            m.Take(Saw(false, 900), 0, 0, 30, tk, dry, 75);
            T.True(r.Tries == t0 + 1 && r.Hits >= 1 && r.Lag > 60, $"停手后不久着了：记成，学到动手到出结果约 {r.Lag:F0} s");
            // 成过的：超过 2 倍学到的时长才记失败
            int t1 = r.Tries; float s1 = r.Strength;
            for (int s = 1000; s <= 1020; s += 5) m.Take(Saw(true, 0), 0, 0, 30, tk, dry, s);
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 1000 + 1.5f * r.Lag);
            T.True(r.Tries == t1, "未过 2 倍：还在等");
            m.Take(Saw(false, 0), 0, 0, 30, tk, dry, 1000 + 2.2f * r.Lag);
            T.True(r.Tries == t1 + 1 && r.Strength < s1, "过了 2 倍没着：记一次没成");
        });
    }
}
