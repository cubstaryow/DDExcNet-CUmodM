using System;
namespace DDEN.LoongNova
{
    internal static class PickaxeWear
    {
        internal const int Durability = 3000;
        internal static float Spend(float condition)
        {
            float remaining = (float)(Math.Max(0, Math.Round((double)condition * Durability - 1, 3)) / Durability);
            return remaining < 0.00001f ? 0 : remaining;
        }
    }
}
