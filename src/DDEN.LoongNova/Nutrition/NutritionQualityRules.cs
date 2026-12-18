using System;
namespace DDEN.LoongNova
{
    internal static class NutritionQualityRules
    {
        internal const float UnderweightRatePerSecond = 0.06f;
        internal const float OverweightRatePerSecond = 0.015f;
        internal const float BoneHealPerSecond = 0.2f;
        internal static float Recover(float value, float seconds) =>
            !NutritionState.Finite(value) || !NutritionState.Finite(seconds) || seconds <= 0 || value >= 100
                ? value
                : Math.Min(100f, value + 0.1f * seconds);
        internal static float Weight(float offset, float seconds)
        {
            if (!NutritionState.Finite(offset) || !NutritionState.Finite(seconds) || seconds <= 0 || offset == 0) return offset;
            return offset < 0
                ? Math.Min(0f, offset + UnderweightRatePerSecond * seconds)
                : Math.Max(0f, offset - OverweightRatePerSecond * seconds);
        }
        internal static float HealBone(float timer, float seconds)
        {
            if (!NutritionState.Finite(timer)) return timer;
            if (timer <= 0f) return 0f;
            if (!NutritionState.Finite(seconds) || seconds <= 0f) return timer;
            return Math.Max(0f, timer - BoneHealPerSecond * seconds);
        }
    }
}
