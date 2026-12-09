// 认知（阶段 2b）之听说与对证：听来的事实带来源和手数；以后亲见同一主体同一属性就比对，给说话人记对 / 错（Beta 计数）。
//   对证时沿来源链记账：链的源头（说是亲见的那人）记满一次，往我这边每转一手减半（转述者只是担保）。链是听来的，说话人也可能谎报来源——记的是我所知的链。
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
        public const float RelayK = 0.5f;            // 转述者每离源头一手，担的对错减半
        public void Verify(int who, bool right, float w = 1)
        {
            if (who == 0 || who == Me || w <= 0) return;
            _cred.TryGetValue(who, out var c);
            _cred[who] = right ? (c.ok + w, c.bad) : (c.ok, c.bad + w);
        }
        // 一条来源链对证：Via[0] 告诉我的人 … Via[^1] 源头
        public void Verify(int[] via, bool right)
        {
            float w = 1;
            for (int i = via.Length - 1; i >= 0; i--, w *= RelayK) Verify(via[i], right, w);
        }
        public float Belief(Fact f) { float b = 1; foreach (var v in f.Via) b *= Trust(v); return b; }
        public float Belief(int[] via) { float b = 1; foreach (var v in via) b *= Trust(v); return b; }

        // 听过的话（信号编号 → 说出的时刻）：同一句话只算一次消息——不重记、不当新传闻加强、对证只记一次账。
        //   转述是另一句话（新编号），照常算。信号每月开头散尽，上个月以前的编号不会再被听见，Month 里一并忘掉。
        readonly Dictionary<long, long> _heard = new Dictionary<long, long>();
        bool Heard(long id, long tick)
        {
            if (id == 0) return true;   // 没编号（不是经 Signals 发出的）：无从去重
            if (_heard.ContainsKey(id)) return false;
            _heard[id] = tick; return true;
        }
        void ForgetHeard(long tick)
        {
            List<long> drop = null;
            foreach (var kv in _heard) if (kv.Value < tick - 1) (drop ??= new List<long>()).Add(kv.Key);
            if (drop != null) foreach (var k in drop) _heard.Remove(k);
        }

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
