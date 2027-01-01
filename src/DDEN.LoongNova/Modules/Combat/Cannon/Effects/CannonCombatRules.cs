using System;

namespace DDEN.LoongNova
{
    /// <summary>Pure targeting and falloff rules shared by cannon rounds (offline testable).</summary>
    internal static class CannonCombatRules
    {
        internal const float ExplosiveCoreFraction = 0.42f;
        internal const float ExplosiveEdgeFalloff = 0.45f;
        internal const float OccludedBlastMultiplier = 0.35f;
        internal const float SelfBlastScale = 0.65f;
        internal const float DirectHitBonus = 250f;

        internal static bool CanDamageBody(bool sameAsShooter, bool isMultiplayer, bool targetIsPlayer, bool pvpEnabled, bool allowSelfDamage = false)
        {
            if (sameAsShooter) return allowSelfDamage;
            if (isMultiplayer && targetIsPlayer && !pvpEnabled) return false;
            return true;
        }

        internal static float ExplosiveFalloff(float distance, float radius)
        {
            if (radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius)) return 1f;
            if (distance <= 0f || float.IsNaN(distance)) return 1f;
            float inner = radius * ExplosiveCoreFraction;
            if (distance <= inner) return 1f;
            if (distance >= radius) return ExplosiveEdgeFalloff;
            float t = (distance - inner) / (radius - inner);
            return 1f - (1f - ExplosiveEdgeFalloff) * t;
        }

        internal static float BlastOcclusionMultiplier(bool occluded) => occluded ? OccludedBlastMultiplier : 1f;
    }
}
