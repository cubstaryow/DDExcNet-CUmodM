using System;

namespace DDEN.LoongNova
{
    internal static class ShieldRules
    {
        internal const int Durability = 10000, BlockWear = 250;
        internal const float GuardCost = 50;
        internal static float Wear(float condition, int amount)
            => (float)Math.Max(0, Math.Round(Math.Max(0, Math.Min(1, condition)) * Durability) - amount) / Durability;
        internal static bool Powered(bool loaded, double energy) => loaded && energy >= GuardCost;
    }
}
