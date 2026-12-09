// 认知（阶段 2b）之听说与对证：听来的事实带来源和手数；以后亲见同一主体同一属性就比对，给说话人记对 / 错（Beta 计数）。
//   信度 = 来源链上各人可信度之积：手越多信越少。说什么（含假话）由调用方定。
using System;
using System.Collections.Generic;

namespace Xianxia.Cognition
{
    public sealed partial class Mind
    {
        public const float TrustA = 2, TrustB = 1;   // 先验：没打过交道的人，三分之二信
        readonly Dictionary<int, (float ok, float bad)> _cred = new Dictionary<int, (float, float)>();

        public float Trust(int who)
        {
            if (who == Me) return 1;
            _cred.TryGetValue(who, out var c);
            return (c.ok + TrustA) / (c.ok + c.bad + TrustA + TrustB);
        }
        public (float ok, float bad) Record(int who) { _cred.TryGetValue(who, out var c); return c; }
        public void Verify(int who, bool right)
        {
            if (who == 0 || who == Me) return;
            _cred.TryGetValue(who, out var c);
            _cred[who] = right ? (c.ok + 1, c.bad) : (c.ok, c.bad + 1);
        }
        public float Belief(Fact f) { float b = 1; foreach (var v in f.Via) b *= Trust(v); return b; }
        public float Belief(int[] via) { float b = 1; foreach (var v in via) b *= Trust(v); return b; }

        static int[] Prepend(int who, int[] via) { var r = new int[via.Length + 1]; r[0] = who; Array.Copy(via, 0, r, 1, via.Length); return r; }

        // 听见 speaker 说了一条事实（原样是说话人给出的那份；这里复制）
        public Fact Hear(Fact said, int speaker, long tick)
        {
            if (!P.Speaks || said == null || speaker == 0 || speaker == Me) return null;
            var f = said.Copy(); f.Via = Prepend(speaker, said.Via ?? Fact.Seen); f.Weight = 0; f.Strength = 0;
            var r = Note(f, tick);
            if (r == f && f.Of == Xianxia.Sense.Subject.Thing && f.Prop == "Holder") HeardMove(f);
            return r;
        }

        // 要说出口的一份：自己记得的（转述加强记忆）；说假话由调用方自己造一条 Fact
        public Fact Tell(Key k, long tick)
        {
            var f = Recall(k, tick); if (f == null || Cur(f, tick) < P.Forget) return null;
            var s = f.Copy(); s.Weight = 0; s.Strength = 0; return s;
        }
    }
}
