// 认知（阶段 2b）之事实：记忆就是一条条事实。只存「某主体的某属性是什么 / 从什么变成什么」、何时何地、从哪来（亲见 / 谁说的、第几手）。
//   不存标签（贼、好人、抢）：属性名只用物理属性名（与感知的 Change.Prop 同一套）。
using System;
using Xianxia.Sense;

namespace Xianxia.Cognition
{
    // 索引：同一主体同一属性只留一条（新的覆盖旧值）
    public readonly struct Key : IEquatable<Key>
    {
        public readonly Subject Of; public readonly int Id; public readonly string Prop;
        public Key(Subject of, int id, string prop) { Of = of; Id = id; Prop = prop; }
        public bool Equals(Key o) => Of == o.Of && Id == o.Id && Prop == o.Prop;
        public override bool Equals(object o) => o is Key k && Equals(k);
        public override int GetHashCode() => HashCode.Combine((int)Of, Id, Prop);
        public override string ToString() => $"{Of}#{Id}.{Prop}";
    }

    public sealed class Fact
    {
        public static readonly int[] Seen = new int[0];
        public Subject Of; public int Id; public string Prop;
        public object From, Value;          // From 非空 = 一次变化；空 = 当时的状态
        public long Tick; public float X, Y;   // 何时（月）、何处（米）
        public int[] Via = Seen;            // 来源链：Via[0] 告诉我的人，Via[1] 告诉他的人……；空 = 亲见
        public float Clarity = Organs.WhoAt;
        // 记在谁心里之后才有的量
        public float Weight;                // 要紧度（最近一次）
        public float Strength; public long At;   // 强度、强度最后结算的时刻（之后按月指数衰减）
        public int Hand => Via.Length;
        public Key Key => new Key(Of, Id, Prop);
        public Fact Copy() { var f = (Fact)MemberwiseClone(); return f; }
    }

    // 记性参数：人与动物同一套，动物学得慢、忘得快、不说话
    public sealed class MindParams
    {
        public float Keep = 0.8f;       // 每月强度保留比例
        public float Forget = 0.05f;    // 低于此即忘
        public float Learn = 1;         // 学的快慢（强度增量倍数）
        public float New = 0.5f, Again = 0.2f;   // 新奇（没见过 / 变了）、再见同样的
        public float SelfK = 5, ThingK = 3, KinK = 2;   // 对自己身体、所持东西、血亲的直接影响
        public float Recall = 0.5f;     // 回想 / 转述一次加强（× 要紧度）
        public bool Speaks = true;
        public static readonly MindParams Human = new MindParams();
        public static readonly MindParams Beast = new MindParams { Keep = 0.6f, Forget = 0.15f, Learn = 0.5f, Speaks = false };
    }
}
