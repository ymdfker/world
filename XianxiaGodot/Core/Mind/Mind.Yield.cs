// 认知（4a 觅食）之经验：远看只看得出一片地顶上是哪种草木；那种草木的地平均每格摘得到多少，是自己走进去看过的（Yield）累积出来的。
//   与印象同一做法：只存次数与总量（按记性同一个月保留比例 Keep 淡去，近来的经历占得重，季节一变就跟着变）。开局祖辈在营地近旁看过的算开局记忆。
using System;
using System.Collections.Generic;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        readonly Dictionary<int, (float kg, float n)> _yield = new Dictionary<int, (float, float)>();
        // 走进一片看到的：这种草木的地，平均每格摘得下 perCell kg
        public void LearnYield(int veg, float perCell, float n = 1)
        {
            _yield.TryGetValue(veg, out var e); _yield[veg] = (e.kg + perCell * n, e.n + n);
        }
        // 估：这种草木的地平均每格有多少（没见过这种 = 不知道，NaN）
        public float ExpectYield(int veg) => _yield.TryGetValue(veg, out var e) && e.n > 0 ? e.kg / e.n : float.NaN;
        public float YieldSeen(int veg) => _yield.TryGetValue(veg, out var e) ? e.n : 0;
        void FadeYield()
        {
            if (_yield.Count == 0) return;
            List<int> drop = null; var ks = new List<int>(_yield.Keys);
            foreach (var k in ks) { var e = _yield[k]; e.kg *= P.Keep; e.n *= P.Keep; _yield[k] = e; if (e.n < P.Forget) (drop ??= new List<int>()).Add(k); }
            if (drop != null) foreach (var k in drop) _yield.Remove(k);
        }
    }
}
