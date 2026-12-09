// 决策之个人参数：人人相同（3c 再按经历调）；动物想得浅
namespace Xianxia.Volition
{
    public sealed class WillParams
    {
        public int Depth = 3, Cands = 12;         // 倒推深度、每层候选上限
        public float Urgent = 0.05f;              // 死亡风险高于此只想一层、不试别的
        public float[] Wt = { 1, 1, 0.3f, 0.2f }; // 活命、血脉、寿元、变强
        public float Disc = 0.5f;                 // 每月折现
        public float Horizon = 1;                 // 预测期（月）
        public float MaxKeep = 6;                 // 估东西的值最远看到几个月（放得住的东西看到这）
        public float Explore = 0.05f;             // 试别的做法的概率
        public float Temp = 0.1f, TempMin = 1e-6f;   // 分辨差别：相对（韦伯比）+ 绝对下限（死亡当量）
        public float Stick = 0.002f;              // 新方案要好过手上的这么多才换
        public float Interrupt = 2f;              // 要紧度过此重想
        public double Review = 7200;              // 长事回看（秒）
        public bool Speaks = true;
        public float LieCost = 0.01f, HarmCost = 0.3f;   // 失信、挨打（死亡当量）
        public float Near = 30;                   // 留意多远内的身体（米）
        public WillParams Clone() { var p = (WillParams)MemberwiseClone(); p.Wt = (float[])Wt.Clone(); return p; }
        // 个人参数：权重是自己的（遗传来的），其余同物种
        public static WillParams For(Xianxia.Body.Body b) { var p = (b.Species < 0 ? Human : Beast).Clone(); if (b.Drive != null) p.Wt = (float[])b.Drive.Clone(); return p; }
        public static readonly WillParams Human = new WillParams();
        public static readonly WillParams Beast = new WillParams { Depth = 1, Cands = 4, Wt = new float[] { 1, 1, 0, 0 }, Explore = 0.02f, Interrupt = 1.5f, Review = 600, Speaks = false };
    }
}
