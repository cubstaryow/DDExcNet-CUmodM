using System;

namespace DDEN.LoongNova
{
    internal static class JiahaoPrescripts
    {
        internal const int Count = 15;
        internal const float Radius = 60;
        internal static string Key(int line) => line >= 0 && line < Count ? "jiahaoLine" + line : null;
        internal static int RandomLine(int previous, Func<int, int> choose)
        {
            // 0 is the once-per-character entrance; 1/2 are the boot sequence.
            int line = 3 + choose(Count - 3);
            return line == previous ? 3 + (line - 3 + 1) % (Count - 3) : line;
        }
    }
}
