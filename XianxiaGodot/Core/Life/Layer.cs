// 稀疏的每格一层数：按 1024 格一块，块里第一次写进非默认值时才开；没开的块读出来就是默认值。
//   物种只占世界一部分（鱼只在水里、陆上的不在海里），这样不在的地方不占内存。读写结果与整张数组完全一样。
using System;
using System.Threading;

namespace Xianxia.Life
{
    public sealed class Layer
    {
        const int B = 10, K = 1 << B, M = K - 1;
        readonly float[][] _c; readonly float _def;
        public readonly int Length;
        public Layer(int n, float def = 0) { Length = n; _def = def; _c = new float[(n + M) >> B][]; }

        public float this[int i]
        {
            get { var c = _c[i >> B]; return c == null ? _def : c[i & M]; }
            set { var c = _c[i >> B]; if (c == null) { if (value == _def) return; c = Open(i >> B); } c[i & M] = value; }
        }

        float[] Open(int b)   // 按行并行时两行可能同时开同一块：先到的算
        {
            var a = new float[K]; if (_def != 0) Array.Fill(a, _def);
            return Interlocked.CompareExchange(ref _c[b], a, null) ?? a;
        }

        public long Bytes { get { long t = 0; foreach (var c in _c) if (c != null) t += c.Length * 4L; return t; } }
        public double Sum() { double t = 0; for (int i = 0; i < Length; i++) t += this[i]; return t; }
    }
}
