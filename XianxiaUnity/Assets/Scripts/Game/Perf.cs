// 卡顿体检：给可疑的每帧代码计时，记下各自近 10 秒里最慢的一次（只在编辑器里记）
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Xianxia.Game
{
    public static class Perf
    {
        static readonly Dictionary<string, double> _worst = new Dictionary<string, double>();
        public static long Now() => Stopwatch.GetTimestamp();
        public static void Done(string name, long t0)
        {
#if UNITY_EDITOR
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            if (!_worst.TryGetValue(name, out var w) || ms > w) _worst[name] = ms;
#endif
        }
        public static string Take()
        {
            var s = string.Join("　", _worst.OrderByDescending(kv => kv.Value).Take(5).Select(kv => $"{kv.Key} {kv.Value:F0}"));
            _worst.Clear(); return s;
        }
    }
}
