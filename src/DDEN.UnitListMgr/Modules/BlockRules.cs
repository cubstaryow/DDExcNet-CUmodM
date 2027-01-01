namespace DDEN.UnitListMgr
{
    internal static class BlockRules
    {
        // Ordinary terrain only. Exclude air, infinite rock, hazardous and unbreakable tiles.
        internal static bool Allowed(int id) => id >= 1 && id <= 38
            && id != 14 && id != 22 && id != 36;

        internal static bool InBounds(int x, int y, uint width, uint height) =>
            x > 0 && y > 0 && x + 1L < width && y + 1L < height;
    }
}
