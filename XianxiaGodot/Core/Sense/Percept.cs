// 感知（阶段 2a）之结果：某时、某处、哪个感官、收到的是什么状态或变化、多清楚。
//   辨认层次由清晰度定：Something 只知那里有东西（在动 / 有声 / 有味 / 有灵气扰动）；Kind 知道是哪类（一个人、一只狼）和哪种属性在变；Who 才知道是谁、哪样东西。
//   没有事件标签；没有想法、知识、包里的东西。
namespace Xianxia.Sense
{
    public enum Channel : byte { Light, Sound, Scent, Qi, Self }   // Self：本体感——自己身体的状态与变化，不经眼耳

    public sealed class Percept
    {
        public long Tick; public Channel By;
        public float X, Y;                  // 米
        public float Level, Clarity; public Grade Grade;
        public bool Body;                   // 看见 / 闻到的是一个活着的身体本身（状态），不是变化
        public int Kind = int.MinValue;     // ≥ Kind：身体的物种（-1 人）
        public int Who;                     // ≥ Who：身体 Id
        public Change What;                 // ≥ Kind：变化的属性；≥ Who：连同哪样、从什么变成什么
        public object Said;                 // ≥ Kind：听清的话
        public long SaidId;                 // 那句话的编号（= 信号 Id）；同一句再听见不是新消息
        public long SaidTick;               // 那句话是何时说的
        public Trace Trace;                 // 看见的地面痕迹（≥ Kind 才有内容；Who 才知道谁留的）
        public float Age = -1;              // ≥ Kind：看得出大致年纪（岁；短命的物种几个月就长成，不取整）
        public float Mass;                  // ≥ Kind：看得出身体多大（kg）；0 = 看不出
        public int Looks = -1;              // ≥ Kind：看得出东西主要是什么（成分 Comp 下标）；-1 = 不是东西或看不清
    }
}
