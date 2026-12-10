// 动词 → 动作：每个动词落到 Work.* 的物理与 Stamina 的体力；做完从队首出队。
//   用力的累只在这里记（一处、同式）：每件开工时按当下体力算功率，逐件推进——细算粗算走同一串指数，结果一致。
//   走、说：BodyRules.Walk/Speak 是瞬时的物理原语（脚印、脚步声、话音）；队列里的 Verb.Walk/Speak 是唯一带耗时与体力的入口。
//   粗算一笔 n 件：逐件算物理（只是几次乘法），信号只在第一件发、声级加 10·log10(n)（同处 n 次能量叠加）——用力不用力同一条。
using System;
using Xianxia.Body;
using Xianxia.Rules;
using Xianxia.Sense;
using B = Xianxia.Body.Body;

namespace Xianxia.Act
{
    public static partial class Verbs
    {
        public const float WalkV = 1.3f;          // 空身步速 m/s
        public const float WalkJ = 0.5f;          // 走路机械功 J/(kg·m)
        // 跑：速度是选的。人跑每米耗能与速度无关 ≈1 kcal/kg/km = 4.2 J/(kg·m) 代谢（Margaria 1963），× 肌肉效率 0.25 ≈ 1.05 机械当量；
        //   人走跑转换 ≈2 m/s（Thorstensson & Roberthson 1987）；未经训练的成人冲刺极速 7–9 m/s 取 8。
        //   四足兽各步态（走、小跑、奔）每米最低耗能相同（Hoyt & Taylor 1981），跑也按 WalkJ；极速按物种（Species.VMax）
        public const float RunJ = 1.05f, GaitV = 2f, HumanVMax = 8f;
        public static float VMax(B b) => b.Species >= 0 ? Xianxia.Life.Species.All[b.Species].VMax : HumanVMax;
        public static float CostJ(B b, float v) => b.Species < 0 && v > GaitV ? RunJ : WalkJ;
        // 这段走（跑）选的速度：没选 = 平常步速；至多极速；再按负重打折
        static float Speed(B b, float want, float load) => Math.Min(want > 0 ? want : WalkV, Math.Max(WalkV, VMax(b))) * Matter.SpeedFactor(load, Matter.CarryPerStrength * Stamina.Fmax(b) / Stamina.F0);
        public const float Lift = 0.5f, G = 9.8f; // 拿放抬高 m
        public const double HandSec = 2, SwearSec = 10;
        // 吞咽：水大口喝约 20 g/s；干料要嚼，约 0.25 g/s（一碗半斤饭约十分钟）。一件吃多少 kg = 秒 ÷ 每 kg 的秒；胃量由 BodyRules.Into 封顶
        public const double SwallowSecPerKg = 50, ChewSecPerKgDry = 4000;
        public const double SuckSecPerKg = 20000;  // 吃奶：一月约 4 kg、每天十来回
        // 吃下 kg（湿重）要几秒
        public static double BiteSec(Thing f, float kg) { if (f == null || f.Mass <= 0) return 0; float d = f.Dry / f.Mass; return kg * (SwallowSecPerKg * (1 - d) + ChewSecPerKgDry * d); }
        static float Bite(Thing f, double sec) { if (f == null || f.Mass <= 0) return 0; float d = f.Dry / f.Mass; return (float)(sec / (SwallowSecPerKg * (1 - d) + ChewSecPerKgDry * d)); }

        // 排一段走：耗时按距离、负重定（做时按当下再算）
        public static Act Walk(B b, float x, float y, float v = 0) => new Act { Verb = Verb.Walk, X = x, Y = y, V = v, Sec = WalkSec(b, null, x, y, v) };
        static float Load(B b, WorldField w) { float s = 0; if (w != null) foreach (var t in w.Matter.All) if (t.At == Where.Body && t.Holder == b.Id) s += t.Mass; return s; }
        // 身上负重：一次推进里按持有者记一张表，有东西换手的才重数
        static float Load(B b, Clock c)
        {
            if (c?.W == null) return 0;
            if (c.Carry == null)
            {
                c.Carry = new System.Collections.Generic.Dictionary<int, float>();
                foreach (var t in c.W.Matter.All) if (t.At == Where.Body && t.Holder != 0) { c.Carry.TryGetValue(t.Holder, out var m); c.Carry[t.Holder] = m + t.Mass; }
            }
            else if (c.Dirty.Remove(b.Id)) c.Carry[b.Id] = Load(b, c.W);
            return c.Carry.TryGetValue(b.Id, out var s) ? s : 0;
        }
        static float Dist(B b, float x, float y) { float dx = (x - b.X) * WorldField.CellMeters, dy = (y - b.Y) * WorldField.CellMeters; return MathF.Sqrt(dx * dx + dy * dy); }
        static double WalkSec(B b, Clock c, float x, float y, float want = 0)
        {
            float v = Speed(b, want, Load(b, c));
            float d = Dist(b, x, y); return d <= 0 ? 0 : v <= 0 ? double.PositiveInfinity : d / v;
        }

        // 背着 load kg 走（want：选的速度，0 = 平常步速）到 (x, y) 要几秒（决策估方案用：身上的东西决策自己看得到；超过背得动的 = 无穷）
        public static double WalkSecFor(B b, float load, float x, float y, float want = 0)
        {
            float v = Speed(b, want, load);
            float d = Dist(b, x, y); return d <= 0 ? 0 : v <= 0 ? double.PositiveInfinity : d / v;
        }
        // 此刻 now 身体在哪（大格）：正走着的那段按走了多久的比例在路上（走是一路挪过去的，不是到了终点才跳过去）
        public static (float x, float y) PosAt(B b, double now)
        {
            var q = b.Queue; var a = q.Head;
            if (a == null || a.Verb != Verb.Walk || !q.Begun || a.Sec <= 0 || now <= q.Start) return (b.X, b.Y);
            float f = (float)Math.Min(1, (now - q.Start) / a.Sec);
            return (b.X + (a.X - b.X) * f, b.Y + (a.Y - b.Y) * f);
        }
        // 走（跑）了 dt 秒（< 这段要的时长）：挪到路上那一点、记这一截的功与累；余下的留在队首（跨片、跑累了停下都走这里）
        internal static void WalkPart(Clock c, B b, Act a, double dt)
        {
            if (dt <= 0 || a.Sec <= 0) return;
            var (x, y) = PosAt(b, b.Queue.Start + dt);
            float d = Dist(b, x, y); double J = CostJ(b, (float)(Dist(b, a.X, a.Y) / a.Sec)) * b.Mass * d;
            BodyRules.Walk(b, c.W, x, y);
            Stamina.Spend(b, J, c); Stamina.Work(b, (float)(J / dt), dt);
            a.Sec -= dt; b.Queue.Start += dt;
        }
        // 轮到 a 开始做时（t0）：状态先变（如睡下）；走按当下负重、力气定耗时
        public static void Begin(Clock c, B b, Act a, double t0)
        {
            if (a.Verb == Verb.Sleep) b.Asleep = true;
            if (a.Verb == Verb.Walk) { a.Sec = WalkSec(b, c, a.X, a.Y, a.V); if (double.IsInfinity(a.Sec)) { a.Sec = 0; a.X = b.X; a.Y = b.Y; } }   // 背不动（负重过力气）：原地不动，这一步作罢
        }

        // 从 t0 起做 n 件相同的 a（已是队首），出队，返回实际用了多少秒
        public static double Do(Clock c, B b, Act a, int n, double t0, bool coarse)
        {
            switch (a.Verb)
            {
                case Verb.Force: case Verb.Dig: case Verb.Write: case Verb.Catch: return Force(c, b, a, n, t0);
                case Verb.Sleep: Stamina.Idle(b, n * a.Sec); b.Asleep = false; break;
                default:
                    // 逐件：每件开工按当下重估耗时（走：此刻的距离、负重），与细算逐件 Begin 同式
                    double used = 0;
                    for (int i = 0; i < n; i++)
                    {
                        c.Now = t0 + used; if (i > 0) Begin(c, b, a, c.Now);
                        if (a.Verb == Verb.Walk && a.Sec > 0)
                        {   // 跑得太猛撑不到头：跑到累垮那一刻就停在路上，歇一阵（同用力累垮）
                            float P = (float)(CostJ(b, (float)(Dist(b, a.X, a.Y) / a.Sec)) * b.Mass * Dist(b, a.X, a.Y) / a.Sec);
                            double can = Stamina.Until(b, P, Stamina.Stuck);
                            if (can < a.Sec)
                            {
                                b.Queue.Start = c.Now; WalkPart(c, b, a, can); used += can;
                                b.Queue.Drop(i + 1); b.Fatigue = Math.Max(b.Fatigue, Stamina.Stuck);
                                b.Queue.Front(new Act { Verb = Verb.Wait, Sec = Stamina.RestFor(b, b.Fatigue) });
                                return used;
                            }
                        }
                        Stamina.Work(b, Once(c, b, a, i == 0 ? n : 0), a.Sec); used += a.Sec;
                    }
                    b.Queue.Drop(n);
                    return used;
            }
            b.Queue.Drop(n);
            return n * a.Sec;
        }

        // 不用力的一件：做物理变化，返回这件的平均功率 W（累的驱动；0 = 歇着）。loud：发信号且叠 n 件的声（0 = 不发）
        static float Once(Clock c, B b, Act a, int loud)
        {
            var w = c.W; float db = loud > 1 ? 10 * MathF.Log10(loud) : 0; double J = 0;
            if (a.Target != null && a.Verb != Verb.Walk && a.Verb != Verb.Wait) { c.Dirty.Add(b.Id); if (a.Other != null) c.Dirty.Add(a.Other.Id); if (a.Target.Holder != 0) c.Dirty.Add(a.Target.Holder); }
            switch (a.Verb)
            {
                case Verb.Walk:
                    J = CostJ(b, a.Sec > 0 ? (float)(Dist(b, a.X, a.Y) / a.Sec) : 0) * b.Mass * Dist(b, a.X, a.Y);
                    if (loud > 0) BodyRules.Walk(b, w, a.X, a.Y); else { b.X = a.X; b.Y = a.Y; }
                    break;
                case Verb.Take: case Verb.Put: case Verb.Give: case Verb.Place:
                    if (a.Target == null) break;
                    if (a.Verb == Verb.Take && a.Target.At == Where.Body && a.Target.Holder == b.Id) break;   // 已在自己身上：拿不拿一样（穿着的不脱）
                    J = a.Target.Mass * G * Lift;
                    int from = a.Target.Holder; a.Target.Worn = false;   // 换手、放下即脱
                    if (a.Verb == Verb.Take) { a.Target.At = Where.Body; a.Target.Holder = b.Id; a.Target.Stowed = false; }
                    else if (a.Verb == Verb.Give && a.Other != null) { a.Target.Holder = a.Other.Id; a.Target.Stowed = false; }
                    else { var (fx, fy) = a.Verb == Verb.Place ? (a.Fx, a.Fy) : ((int)BodyRules.Mx(b), (int)BodyRules.My(b)); a.Target.At = Where.Ground; a.Target.Fx = fx; a.Target.Fy = fy; a.Target.Holder = 0; }
                    if (loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 30 + db, Show = 0.3f, What = new Change { Of = Subject.Thing, Id = a.Target.Id, Prop = "Holder", From = from, To = a.Target.Holder } });
                    break;
                case Verb.Wear: case Verb.Doff:
                    if (a.Target == null || a.Target.At != Where.Body || a.Target.Holder != b.Id) break;
                    a.Target.Worn = a.Verb == Verb.Wear; a.Target.Stowed = false; J = a.Target.Mass * G * Lift;
                    if (loud > 0) BodyRules.Emit(b, w, new Signal { Sound = 25 + db, Show = 0.5f, What = new Change { Of = Subject.Thing, Id = a.Target.Id, Prop = "Worn", To = a.Target.Worn ? 1 : 0 } });
                    break;
                case Verb.Pile:
                    if (a.Target == null) break;
                    J = a.Target.Mass * G * Lift; w.Matter.PileBack(a.Target, a.Fx, a.Fy);
                    break;
                case Verb.Drink:
                    if (b.Species < 0) BodyRules.Drink(b, a.Target, (float)(a.Sec / SwallowSecPerKg), w);
                    else if (w?.Biota != null) Graze(b, w.Biota, a.Prey);   // 动物的「喝」仍走原路
                    break;
                case Verb.Eat:
                    if (b.Species >= 0) { if (w?.Biota != null) { if (a.Prey >= 0) Graze(b, w.Biota, a.Prey); else foreach (int p in Xianxia.Life.Species.All[b.Species].Eats) Graze(b, w.Biota, p); } }   // 动物：在够得着的范围里啃（Prey −1：食谱里的都啃，胃满即止）
                    else BodyRules.Eat(b, a.Target, Math.Min(BodyRules.MealKg(b), Bite(a.Target, a.Sec)), w);   // 一顿至多一胃
                    break;
                case Verb.Feed: if (a.Target == null) BodyRules.Nurse(b, a.Other, (float)(a.Sec / SuckSecPerKg), w?.Tick ?? 0, w); else BodyRules.Feed(b, a.Other, a.Target, Bite(a.Target, a.Sec), w); break;   // 无东西 = 喂奶
                case Verb.Speak: if (loud > 0) { if (a.Said == null) BodyRules.Cry(b, w, a.Db + db); else BodyRules.Speak(b, w, a.Said, a.Db + db); } break;
                case Verb.Mate: if (a.Other != null) { var rr = new Random((int)(w?.Tick ?? 0) * 7919 ^ b.Id * 31 ^ a.Other.Id); BodyRules.Conceive(b, a.Other, w?.Tick ?? 0, rr.NextDouble); } break;   // 同房（两人都应了才排得上）
                case Verb.Throw: if (a.Target != null && a.Other != null) { J = Work.ArmJ(b); Work.Throw(b, a.Target, a.Other, w, c, loud > 0 ? 1 : 0); return (float)(J / Math.Max(1e-3, a.Sec)); } break;   // 功已在 Throw 里记
                case Verb.Swear: if (a.Said is Clause[] cl) BodyRules.Swear(c.B, b, w?.Tick ?? 0, cl); break;
                // Wait、Read：只耗时；读到什么由 2a 感知定
            }
            if (J > 0) Stamina.Spend(b, J, c);
            return a.Sec > 0 ? (float)(J / a.Sec) : 0;
        }

        // 用力的功率（W，累的驱动）：挥击按每下的功摊到这件的时长；磨按 F·v；挖按 F·挖速；压、拉、推不动按使劲不动
        static float Power(B b, Act a)
        {
            float n = Math.Min(a.Push.N, Stamina.Fmax(b));
            if (a.Verb == Verb.Dig) return n * Work.DigV;
            if (a.Verb == Verb.Catch) return CostJ(b, WalkV) * b.Mass * WalkV;   // 捉：在格里走着找
            if (a.Target == null && a.Other == null) return Stamina.IsoPower(b, a.Push.N);
            return a.Push.Mode switch
            {
                Mode.Strike => (float)(n * Work.Swing / Math.Max(1e-3, a.Sec)),
                Mode.Rub => n * a.Push.V,
                _ => Stamina.IsoPower(b, a.Push.N),
            };
        }

        // 这件的物理做 sec 秒（sec < a.Sec 表示累垮中断）：返回真用的秒（磨着火即停）
        static double Apply(Clock c, B b, Act a, double sec, int loud)
        {
            var w = c.W;
            if (a.Verb == Verb.Catch) { double u = Work.Catch(b, a, sec, w, c, loud); Stamina.Spend(b, CostJ(b, WalkV) * b.Mass * WalkV * u, c); return u; }
            if (a.Verb == Verb.Dig) { Work.Dig(b, a.Tool, a.Fx, a.Fy, a.Push.N, sec, w, c, loud); return sec; }
            if (a.Push.Mode == Mode.Pull && a.Other == null && a.Target == null) { double u = Work.Pick(b, sec, w, c, loud); Stamina.Spend(b, Math.Min(a.Push.N, Stamina.Fmax(b)) * Stamina.VIso * u, c); return u; }   // 拉草木：摘（摘光了就停）
            if (a.Target == null && a.Other == null) { Stamina.Spend(b, Math.Min(a.Push.N, Stamina.Fmax(b)) * Stamina.VIso * sec, c); return sec; }
            switch (a.Push.Mode)
            {
                case Mode.Strike:
                    if (a.Target == null)
                    {
                        if (a.Other != null) { if (sec >= a.Sec) Work.Hit(b, a.Tool, a.Other, a.Push, w, c, loud); }   // 打身体
                        else Stamina.Spend(b, Math.Min(a.Push.N, Stamina.Fmax(b)) * Work.Swing, c);
                        return sec;
                    }
                    if (sec >= a.Sec) Work.Strike(b, a.Tool, a.Target, a.Push, w, c, loud); return sec;   // 一下没挥完不算
                case Mode.Rub: return Work.Rub(b, a.Tool, a.Target, a.Push, sec, w, c, loud);
                case Mode.Pull: if (a.Other != null && a.Target != null && a.Target.At == Where.Body && a.Target.Holder == a.Other.Id) Work.Pull(b, a.Other, a.Target, w, c, sec); return sec;   // 他手上已没有这件：抓了个空
                default: Work.Press(b, a.Tool, a.Target, a.Push, w, c, a.Said, loud); return sec;   // 带内容即写刻
            }
        }

        // 用力：逐件做；累垮就停，队首插一段歇
        static double Force(Clock c, B b, Act a, int n, double t0)
        {
            double used = 0;
            for (int i = 0; i < n; i++)
            {
                c.Now = t0 + used;
                float P = Power(b, a);
                double can = Stamina.Until(b, P, Stamina.Stuck), sec = Math.Min(a.Sec, can);
                double did = Apply(c, b, a, sec, i == 0 ? n : 0);
                Stamina.Work(b, P, did); used += did;
                if (did < a.Sec)
                {
                    b.Queue.Drop(i + 1);   // 中断的这件剩下的作废
                    if (can <= did) { b.Fatigue = Math.Max(b.Fatigue, Stamina.Stuck); b.Queue.Front(new Act { Verb = Verb.Wait, Sec = Stamina.RestFor(b, b.Fatigue) }); }
                    return used;
                }
            }
            b.Queue.Drop(n);
            return used;
        }
    }
}
