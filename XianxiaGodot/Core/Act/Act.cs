// 动作（阶段 3a）：身体对世界施力。动作 = 动词 + 对象 + 工具 + 用力；结果全由物质规律算（Work.*）。
//   无意志：做什么由调用方排进队列（决策在 3b）。时间单位：秒。
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Act
{
    public enum Verb : byte { Wait, Walk, Take, Put, Give, Force, Dig, Pile, Place, Eat, Drink, Feed, Speak, Swear, Write, Read, Sleep, Wear, Doff, Mate, Throw, Catch }
    public enum Mode : byte { None, Strike, Press, Rub, Pull, Throw }

    // 用力：方式、大小（N）、速度（m/s，磨、拉的相对速度）、时长（s）
    public struct Push
    {
        public Mode Mode; public float N, V, Sec;
        public static Push Rub(float n, float v, float sec = 1) => new Push { Mode = Mode.Rub, N = n, V = v, Sec = sec };
        public static Push Strike(float n) => new Push { Mode = Mode.Strike, N = n, Sec = 1 };
        public static Push Press(float n, float sec = 1) => new Push { Mode = Mode.Press, N = n, Sec = sec };
        public static Push Pull(float n, float sec = 1) => new Push { Mode = Mode.Pull, N = n, Sec = sec };
        static int P2(float x) => x <= 0 ? 0 : 1 << System.Math.Max(0, (int)System.MathF.Round(System.MathF.Log2(x)));
        // 物理量的粗写：力、速度按 2 的幂取整，相近的用力归为同一做法
        public string Sig => $"{Mode} F{P2(N)} v{P2(V)}";
        public bool Same(Push o) => Mode == o.Mode && N == o.N && V == o.V && Sec == o.Sec;
        // Sig 的逆："Rub F32 v1" → 方式、力、速度（时长 1 s）
        public static Push Parse(string sig)
        {
            var p = new Push { Sec = 1 };
            foreach (var part in (sig ?? "").Split(' '))
            {
                if (part.Length == 0) continue;
                if (System.Enum.TryParse<Mode>(part, out var m)) p.Mode = m;
                else if (part[0] == 'F' && float.TryParse(part.Substring(1), out var n)) p.N = n;
                else if (part[0] == 'v' && float.TryParse(part.Substring(1), out var v)) p.V = v;
            }
            return p;
        }
    }

    public sealed class Act
    {
        public Verb Verb; public Push Push;
        public Thing Target, Tool; public Xianxia.Body.Body Other; public int Fx, Fy; public float X, Y;
        public object Said; public float Db = 60;
        public int Prey;                   // 动物吃：啃哪一物种（Species 下标；Verbs.Graze）；捉：捉哪一种（兔、鱼）
        public float V;                    // 走：选的速度 m/s（0 = 平常步速 WalkV）；跑是同一个动作选得快
        public int Cell = -1;              // 捉：在哪一大格的小生物里捉
        public double Sec;                 // 这一件要多久（排队时由 Work 按物理估；中止时截短）
        public bool Same(Act o) => Verb == o.Verb && Target == o.Target && Tool == o.Tool && Other == o.Other && Fx == o.Fx && Fy == o.Fy && X == o.X && Y == o.Y && Said == o.Said && Prey == o.Prey && V == o.V && Cell == o.Cell && Push.Same(o.Push) && Sec == o.Sec;

        public static Act Wait(Xianxia.Body.Body b, double sec) => b.Queue.Add(new Act { Verb = Verb.Wait, Sec = sec });
    }

    // 一个身体的行动队列：做完一件才轮下一件
    public sealed class Queue
    {
        readonly LinkedList<Act> _q = new LinkedList<Act>();
        public double Done;                 // 上一件做完的时刻
        public const double NotYet = double.NegativeInfinity;
        public double Start = NotYet;       // 队首开工的时刻（自本月月初的秒，跨月的那件可为负）；NotYet = 还没开工
        public bool Begun => Start > NotYet;
        // 换月：时刻都记成「自本月月初的秒」，月初把上月的刻度平移 −一月（不然上月末开工的那件在新月里要等到下月才算完）
        public void Shift(double dt) { Done -= dt; if (Begun) Start -= dt; }
        public int Batch = 1;               // 这一笔合了几件（粗算）
        public int Count => _q.Count;
        public Act Head => _q.First?.Value;
        public IEnumerable<Act> Items => _q;
        public Act Add(Act a) { _q.AddLast(a); return a; }
        public void Front(Act a) { _q.AddFirst(a); Start = NotYet; }
        public Act Pop() { var a = _q.First.Value; _q.RemoveFirst(); return a; }
        // 队首起连续相同的件数（粗算合并用）
        public int Run() { int n = 0; Act h = Head; foreach (var a in _q) { if (!a.Same(h)) break; n++; } return n; }
        public void Drop(int n) { for (int i = 0; i < n && _q.Count > 0; i++) _q.RemoveFirst(); }
    }
}
