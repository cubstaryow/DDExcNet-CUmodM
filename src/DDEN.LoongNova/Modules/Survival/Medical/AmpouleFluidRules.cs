using System;

namespace DDEN.LoongNova
{
    internal sealed class AmpouleFluidSpec
    {
        internal readonly string FluidId;
        internal readonly string AmpouleId;
        internal readonly string LocaleKey;
        internal readonly float VolumeMl;
        internal readonly float ValuePerLiter;
        internal readonly byte R, G, B;

        internal AmpouleFluidSpec(string fluidId, string ampouleId, string localeKey, float volumeMl, float valuePerLiter, byte r, byte g, byte b)
        {
            FluidId = fluidId;
            AmpouleId = ampouleId;
            LocaleKey = localeKey;
            VolumeMl = volumeMl;
            ValuePerLiter = valuePerLiter;
            R = r;
            G = g;
            B = b;
        }
    }

    internal static class AmpouleFluidCatalog
    {
        internal const string MedicalFluidId = "dden.loongnova.medical-fluid";
        internal const string CirculationFluidId = "dden.loongnova.circulation-fluid";
        internal const string RegenerationFluidId = "dden.loongnova.regeneration-fluid";
        internal const string AwakeningFluidId = "dden.loongnova.awakening-fluid";
        internal const string ResilienceFluidId = "dden.loongnova.neural-resilience-fluid";

        internal const int CraftIntelligence = 14;
        internal const float CraftDragonization = 50f;
        internal const float DrinkAftereffectSeconds = 30f;
        internal const float InjectSecondsPerMl = 6f;
        internal const float InjectDelayMinSeconds = 10f;
        internal const float InjectDelayMaxSeconds = 20f;
        internal const float RampStepSeconds = 5f;
        internal const float ThirstDrainPerSecond = 0.1f;
        internal const float HungerDrainPerSecond = 0.1f;
        internal const float HappinessDrainPerSecond = 0.1f;
        internal const float RandomLimbDamagePerSecond = 1f;
        internal const float InternalBleedingPerSecond = 0.4f;
        internal const float BloodVolumeDrainPerSecond = 0.05f;
        internal const float TemperatureRisePerSecond = 0.05f;
        internal const float MedicalAmpoulePurgeSeconds = 120f;
        internal const float BrainSafeSeconds = 120f;
        internal const float BrainPenaltyMinRemaining = 60f;
        internal const float HealingFieldPurgePerSecond = 10f;
        internal const float CirculationDrainMultiplier = 3f;
        internal const float InjectBrainBasePerSecond = 0.6f;
        internal const float InjectBrainAccelPerSecond = 0.04f;
        internal const float InjectOxygenBasePerSecond = 0.25f;
        internal const float InjectOxygenAccelPerSecond = 0.008f;
        internal const float InjectFibrillationBasePerSecond = 0.2f;
        internal const float InjectFibrillationAccelPerSecond = 0.004f;
        internal const float InjectSepticBasePerSecond = 0.2f;
        internal const float InjectSepticAccelPerSecond = 0.004f;

        internal static readonly AmpouleFluidSpec[] All =
        {
            new AmpouleFluidSpec(MedicalFluidId, MedicalCatalog.MedicalId, "medical-fluid", 200f, 120f, 72, 224, 152),
            new AmpouleFluidSpec(CirculationFluidId, MedicalCatalog.CirculationId, "circulation-fluid", 200f, 120f, 215, 56, 72),
            new AmpouleFluidSpec(RegenerationFluidId, MedicalCatalog.RegenerationId, "regeneration-fluid", 500f, 200f, 224, 78, 138),
            new AmpouleFluidSpec(AwakeningFluidId, MedicalCatalog.AwakeningId, "awakening-fluid", 100f, 120f, 66, 206, 245),
            new AmpouleFluidSpec(ResilienceFluidId, MedicalCatalog.ResilienceId, "neural-resilience-fluid", 500f, 200f, 148, 108, 240)
        };
    }

    internal static class RawDragonPlasmaRules
    {
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static float InjectDuration(float ml) =>
            !Finite(ml) || ml <= 0f ? 0f : ml * AmpouleFluidCatalog.InjectSecondsPerMl;

        internal static float ClampDelay(float seconds) =>
            !Finite(seconds)
                ? AmpouleFluidCatalog.InjectDelayMinSeconds
                : Math.Max(AmpouleFluidCatalog.InjectDelayMinSeconds, Math.Min(AmpouleFluidCatalog.InjectDelayMaxSeconds, seconds));

        internal static float Extend(float current, float duration)
        {
            float safeCurrent = Finite(current) && current > 0f ? current : 0f;
            float safeDuration = Finite(duration) && duration > 0f ? duration : 0f;
            return Math.Max(safeCurrent, safeDuration);
        }

        internal static float AddDuration(float current, float added)
        {
            float safeCurrent = Finite(current) && current > 0f ? current : 0f;
            float safeAdded = Finite(added) && added > 0f ? added : 0f;
            return safeCurrent + safeAdded;
        }

        internal static float DrainVital(float value, float ratePerSecond, float seconds) =>
            !Finite(value) || !Finite(ratePerSecond) || !Finite(seconds) || seconds <= 0f || ratePerSecond <= 0f
                ? value
                : Math.Max(-50f, value - ratePerSecond * seconds);

        internal static float DrainHappiness(float value, float seconds) =>
            !Finite(value) || !Finite(seconds) || seconds <= 0f
                ? value
                : value - AmpouleFluidCatalog.HappinessDrainPerSecond * seconds;

        internal static float DamageLimb(float value, float seconds) =>
            !Finite(value) || !Finite(seconds) || seconds <= 0f
                ? value
                : Math.Max(0f, value - AmpouleFluidCatalog.RandomLimbDamagePerSecond * seconds);

        internal static float AddInternalBleeding(float value, float seconds) =>
            !Finite(value) || !Finite(seconds) || seconds <= 0f
                ? value
                : Math.Min(100f, value + AmpouleFluidCatalog.InternalBleedingPerSecond * seconds);

        internal static float DrainBloodVolume(float value, float seconds) =>
            !Finite(value) || !Finite(seconds) || seconds <= 0f
                ? value
                : Math.Max(-100f, value - AmpouleFluidCatalog.BloodVolumeDrainPerSecond * seconds);

        internal static float RaiseTemperature(float value, float seconds) =>
            !Finite(value) || !Finite(seconds) || seconds <= 0f
                ? value
                : value + AmpouleFluidCatalog.TemperatureRisePerSecond * seconds;

        private static float RampIntegral(float baseRate, float accel, float t0, float span) =>
            (baseRate + accel * (t0 + 0.5f * span)) * span;

        internal static float InjectBrainDrain(float current, float endElapsed, float seconds, float remainingBefore, float drainRate = 1f)
        {
            if (!Finite(current) || !Finite(seconds) || seconds <= 0f || !Finite(remainingBefore) || !Finite(drainRate) || drainRate <= 0f) return current;
            float t1 = Finite(endElapsed) && endElapsed > 0f ? endElapsed : 0f;
            float t0 = Math.Max(0f, t1 - seconds);
            float tauStart = Math.Max(0f, AmpouleFluidCatalog.BrainSafeSeconds - t0);
            float tauEnd = Math.Min(seconds, (remainingBefore - AmpouleFluidCatalog.BrainPenaltyMinRemaining) / drainRate);
            if (tauEnd <= tauStart) return current;
            float span = tauEnd - tauStart;
            return Math.Max(0f, current - RampIntegral(
                AmpouleFluidCatalog.InjectBrainBasePerSecond,
                AmpouleFluidCatalog.InjectBrainAccelPerSecond,
                t0 + tauStart - AmpouleFluidCatalog.BrainSafeSeconds,
                span));
        }

        internal static float InjectOxygenDrain(float current, float endElapsed, float seconds)
        {
            if (!Finite(current) || !Finite(seconds) || seconds <= 0f) return current;
            float t1 = Finite(endElapsed) && endElapsed > 0f ? endElapsed : 0f;
            float t0 = Math.Max(0f, t1 - seconds);
            return Math.Max(0f, current - RampIntegral(AmpouleFluidCatalog.InjectOxygenBasePerSecond, AmpouleFluidCatalog.InjectOxygenAccelPerSecond, t0, seconds));
        }

        internal static float InjectFibrillationGain(float current, float endElapsed, float seconds)
        {
            if (!Finite(current) || !Finite(seconds) || seconds <= 0f) return current;
            float t1 = Finite(endElapsed) && endElapsed > 0f ? endElapsed : 0f;
            float t0 = Math.Max(0f, t1 - seconds);
            return Math.Min(100f, current + RampIntegral(AmpouleFluidCatalog.InjectFibrillationBasePerSecond, AmpouleFluidCatalog.InjectFibrillationAccelPerSecond, t0, seconds));
        }

        internal static float InjectSepticGain(float current, float endElapsed, float seconds)
        {
            if (!Finite(current) || !Finite(seconds) || seconds <= 0f) return current;
            float t1 = Finite(endElapsed) && endElapsed > 0f ? endElapsed : 0f;
            float t0 = Math.Max(0f, t1 - seconds);
            return Math.Min(100f, current + RampIntegral(AmpouleFluidCatalog.InjectSepticBasePerSecond, AmpouleFluidCatalog.InjectSepticAccelPerSecond, t0, seconds));
        }

        internal static int Severity(float remaining, float activeElapsed)
        {
            if (!Finite(remaining) || remaining <= 0f) return 0;
            int target = remaining > 100f ? 3 : remaining > 50f ? 2 : remaining > 20f ? 1 : 0;
            float elapsed = Finite(activeElapsed) && activeElapsed > 0f ? activeElapsed : 0f;
            float step = AmpouleFluidCatalog.RampStepSeconds;
            int cap = elapsed >= step * 3f ? 3 : elapsed >= step * 2f ? 2 : elapsed >= step ? 1 : 0;
            return Math.Min(target, cap);
        }

        internal static bool IsCritical(float remaining, float activeElapsed) => Severity(remaining, activeElapsed) >= 3;
    }
}
