// 并行循环统一走这里：游戏里给画面线程留出核（Max 设成核数一半），测试和开天空跑用满
using System;
using System.Threading.Tasks;

namespace Xianxia.Rules
{
    public static class Par
    {
        public static readonly ParallelOptions Opt = new ParallelOptions { MaxDegreeOfParallelism = -1 };
        public static void For(int from, int to, Action<int> body) => Parallel.For(from, to, Opt, body);
    }
}
