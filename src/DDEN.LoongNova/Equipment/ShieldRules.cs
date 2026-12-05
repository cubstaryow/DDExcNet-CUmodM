using System;

namespace DDEN.LoongNova
{
    internal static class ShieldRules
    {
        internal const int Durability = 10000, BlockWear = 125;
        internal const float GuardCost = 50;
        /// <summary>受击结算（扣电或扣耐久）的最短间隔：持续伤害/辐射每帧触发也只按 2 秒一次结算。</summary>
        internal const float SpendInterval = 2f;
        internal static float Wear(float condition, int amount)
            => (float)Math.Max(0, Math.Round(Math.Max(0, Math.Min(1, condition)) * Durability) - amount) / Durability;
        internal static bool Powered(bool loaded, double energy) => loaded && energy >= GuardCost;
    }
}
