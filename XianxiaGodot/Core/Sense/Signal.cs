// 感知（阶段 2a）之信号：物理函数改世界时顺手发出的「这里发生了一个物理变化」。
//   信号只带物理量：位置（米）、响度（1 m 处 dB）、显眼度（看得见的大小，米）、扰动的灵气量、来源身体、变化内容（某样东西的某个属性从什么变成什么）。
//   不带事件标签：「给 / 偷 / 抢」不是信号，只有「物 X 的 Holder 从 A 变成 B」。
//   瞬时信号（声、动静、灵气波动）留到下一次 Clear：世界每月步进开头清；动作层（Core/Act）按秒推进时，发信号与感知由调用方在同一时刻做。
//   按 160 m 见方（一个区块）分桶，感知只查附近桶。
using System;
using System.Collections.Generic;

namespace Xianxia.Sense
{
    public enum Subject : byte { None, Body, Thing, Cell, Patch }   // Patch：远看的一片地（FarSight.Block × Block 大格）

    // 状态或变化：Of 的第 Id 个的 Prop 属性从 From 变成 To（From 为空 = 只是当前状态）。Prop 只用物理属性名（字段名），不用事件名
    public sealed class Change
    {
        public Subject Of; public int Id; public string Prop; public object From, To;
        public Change Blur() => new Change { Of = Of, Prop = Prop };   // 认不出是谁时：只知道某类东西的某个属性在变
    }

    public sealed class Signal
    {
        public long Tick;
        public float X, Y;          // 米（细格坐标）
        public float Sound;         // 1 m 处的声级 dB；0 = 没声
        public float Show;          // 看得见的变化有多大（米）；0 = 看不见
        public float Qi;            // 扰动的灵气量
        public int Src;             // 发出它的身体 Id；0 = 不是身体发的
        public int SrcKind = int.MinValue;   // 发出它的身体的物种（-1 人）
        public Change What;         // 变化内容
        public object Said;         // 说出的话（声音带着）
        public long Id;             // 这一次发出的唯一编号（Emit 时给）：同一句话在空气里留着、被再听见，仍是同一句
    }

    public sealed class Signals
    {
        public const float Bucket = 160f;
        readonly Dictionary<long, List<Signal>> _b = new Dictionary<long, List<Signal>>();
        public int Count { get; private set; }
        long _next;   // 本世界内递增：编号永不重复（跨 Clear）
        public static long Key(int bx, int by) => ((long)by << 32) | (uint)bx;

        public void Emit(Signal s)
        {
            s.Id = System.Threading.Interlocked.Increment(ref _next);
            long k = Key((int)Math.Floor(s.X / Bucket), (int)Math.Floor(s.Y / Bucket));
            lock (_b) { if (!_b.TryGetValue(k, out var l)) _b[k] = l = new List<Signal>(); l.Add(s); Count++; }
        }
        public void Clear() { lock (_b) { _b.Clear(); Count = 0; } }

        // 以 (x, y) 为中心、半径 r 米内的桶里的信号（粗筛，调用方再按距离算）
        public long Last => System.Threading.Interlocked.Read(ref _next);   // 最近发出的编号
        public void Near(float x, float y, float r, List<Signal> into) => Near(x, y, r, into, 0);
        // after：只要编号大于它的（上一次感知之后才发出的）；桶里按发出先后排，二分找起点
        public void Near(float x, float y, float r, List<Signal> into, long after)
        {
            int x0 = (int)Math.Floor((x - r) / Bucket), x1 = (int)Math.Floor((x + r) / Bucket);
            int y0 = (int)Math.Floor((y - r) / Bucket), y1 = (int)Math.Floor((y + r) / Bucket);
            for (int by = y0; by <= y1; by++)
                for (int bx = x0; bx <= x1; bx++)
                    if (_b.TryGetValue(Key(bx, by), out var l))
                    {
                        int lo = 0, hi = l.Count;
                        while (lo < hi) { int mid = (lo + hi) / 2; if (l[mid].Id <= after) lo = mid + 1; else hi = mid; }
                        for (int i = lo; i < l.Count; i++) into.Add(l[i]);
                    }
        }
        public IEnumerable<Signal> All() { foreach (var l in _b.Values) foreach (var s in l) yield return s; }
    }
}
