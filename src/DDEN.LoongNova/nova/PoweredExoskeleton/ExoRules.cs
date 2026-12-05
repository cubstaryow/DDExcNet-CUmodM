using System;

namespace DDEN.LoongNova
{
    // Computed bonuses only. Never write STR, base speed, item mass or armour durability.
    internal static class ExoRules
    {
        internal const float LoadAssistance = 20f, MovementMultiplier = 1.15f;
        internal const float JumpMultiplier = 1.20f, MuscleMultiplier = 1.25f;
        internal static float Encumbrance(float original, bool assisting) => assisting && Finite(original) && original > 0
            ? Math.Max(0, original - LoadAssistance) : original;
        internal static float Movement(float original, bool assisting) => assisting && Finite(original) && original > 0
            ? original * MovementMultiplier : original;
        internal static float JumpSpeed(float original, bool assisting) => assisting && Finite(original) && original > 0
            ? original * JumpMultiplier : original;
        internal static float MuscleForce(float original, bool assisting) => assisting && Finite(original) && original > 0
            ? original * MuscleMultiplier : original;
        internal static float Armor(float original, float contribution, bool broken) => broken && Finite(original)
            && Finite(contribution) && contribution > 0 ? Math.Max(0.1f, original - contribution) : original;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
