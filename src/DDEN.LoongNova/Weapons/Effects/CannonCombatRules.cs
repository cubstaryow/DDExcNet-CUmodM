using System;

namespace DDEN.LoongNova
{
    /// <summary>Pure targeting and falloff rules shared by cannon rounds (offline testable).</summary>
    internal static class CannonCombatRules
    {
        internal static bool CanDamageBody(bool sameAsShooter, bool isMultiplayer, bool targetIsPlayer, bool pvpEnabled)
        {
            if (sameAsShooter) return false;
            if (isMultiplayer && targetIsPlayer && !pvpEnabled) return false;
            return true;
        }

        internal static float ExplosiveFalloff(float distance, float radius)
        {
            if (radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius)) return 1f;
            if (distance <= 0f || float.IsNaN(distance)) return 1f;
            float inner = radius * 0.45f;
            if (distance <= inner) return 1f;
            if (distance >= radius) return 0.65f;
            float t = (distance - inner) / (radius - inner);
            return 1f - 0.35f * t;
        }
    }
}
