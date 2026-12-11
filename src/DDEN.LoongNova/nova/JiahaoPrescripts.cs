using System;

namespace DDEN.LoongNova
{
    internal static class JiahaoPrescripts
    {
        /// <summary>
        /// 固定开机序列：0 = ...SYSTEM INIT...，1 = ...READY...，2 = ...CLEAR...。
        /// 之后的句子来自 <see cref="BeeperLines"/> 的动态列表，全局行号 = <see cref="BootCount"/> + 列表下标。
        /// </summary>
        internal const int BootCount = 3;

        internal const float Radius = 60;

        internal static int Count(int lines) => BootCount + Math.Max(0, lines);

        internal static bool IsBoot(int line) => line >= 0 && line < BootCount;

        internal static string BootKey(int line) => IsBoot(line) ? "jiahaoBoot" + line : null;

        /// <summary>
        /// 从列表里挑一句（避免与上一句重复）。<paramref name="lines"/> 是列表句数，
        /// 返回的是 <see cref="BootCount"/> 起的全局行号；列表为空时返回 -1。
        /// </summary>
        internal static int RandomLine(int previous, int lines, Func<int, int> choose)
        {
            if (lines <= 0) return -1;
            int pick = choose(lines);
            if (pick < 0 || pick >= lines) pick = 0;
            int line = BootCount + pick;
            return line == previous ? BootCount + (pick + 1) % lines : line;
        }
    }
}
