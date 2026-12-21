using System;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Public access to the standard character modifier profile plus library-applied rules.</summary>
    public static class CharacterModifiers
    {
        private static readonly CharacterModifierProfile DefaultProfile = new CharacterModifierProfile();

        public static CharacterModifierProfile Get(Body body)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity) ||
                !CharacterRegistry.TryGet(identity.CharacterId, out var definition)) return DefaultProfile;
            return CharacterEffects.Resolve(identity.Effects, definition.EffectiveModifiers ?? DefaultProfile);
        }

        public static float MoveSpeedMultiplier(Body body) => SafeMultiplier(Get(body).MoveSpeedMultiplier);
        public static float JumpSpeedMultiplier(Body body) => SafeMultiplier(Get(body).JumpSpeedMultiplier);

        /// <summary>Heat/Cold tolerance in 0..1: scales temperature drift above/below 37°C inside HandleBodyTemperature.</summary>
        public static float HeatResistance(Body body) => SafeResistance(Get(body).HeatResistance);
        public static float ColdResistance(Body body) => SafeResistance(Get(body).ColdResistance);

        public static float HungerRateMultiplier(Body body)
        {
            var profile = Get(body);
            return SafeRate(profile.HungerThirstRateMultiplier) * SafeRate(profile.HungerRateMultiplier);
        }

        public static float ThirstRateMultiplier(Body body)
        {
            var profile = Get(body);
            return SafeRate(profile.HungerThirstRateMultiplier) * SafeRate(profile.ThirstRateMultiplier);
        }

        public static float StaminaDrainMultiplier(Body body)
        {
            return SafeFactor(Get(body).StaminaDrainMultiplier, 0f, 10f);
        }

        public static float MoodFloor(Body body) => SafeMoodFloor(Get(body).MoodFloor);

        internal static float SafeMoodFloor(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return -100f;
            return Mathf.Clamp(value, -100f, 100f);
        }

        public static float NegativeMoodLossMultiplier(Body body) => SafeMoodMultiplier(Get(body).NegativeMoodLossMultiplier);
        public static float OrdinaryMoodGainMultiplier(Body body) => SafeMoodMultiplier(Get(body).OrdinaryMoodGainMultiplier);
        public static bool HasNauseaImmunity(Body body) => Get(body).NauseaImmunity;
        public static bool HasCorpsePenaltyImmunity(Body body) => Get(body).CorpsePenaltyImmunity;

        internal static float SafeResistance(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return Mathf.Clamp01(value);
        }

        internal static float SafeMultiplier(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 1f;
            return Mathf.Clamp(value, 0.1f, 10f);
        }

        internal static float SafeRate(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 1f;
            return Mathf.Clamp(value, 0.05f, 10f);
        }

        internal static float SafeFactor(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 1f;
            return Mathf.Clamp(value, min, max);
        }

        internal static float SafeMoodMultiplier(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 1f;
            return Mathf.Clamp01(value);
        }

        /// <summary>Scale only a decrease of stamina (net drain) by the character's StaminaDrainMultiplier.</summary>
        internal static float ScaleStaminaDrain(Body body, float before, float after)
        {
            if (body == null || float.IsNaN(before) || float.IsNaN(after) || !(after < before)) return after;
            float multiplier = StaminaDrainMultiplier(body);
            if (Mathf.Approximately(multiplier, 1f)) return after;
            float scaled = before + (after - before) * multiplier;
            return float.IsNaN(scaled) || float.IsInfinity(scaled) ? after : scaled;
        }
    }

    [HarmonyPatch(typeof(Body), "HandleBody")]
    internal static class CharacterHandleBodyModifierPatch
    {
        private static System.Collections.Generic.IEnumerable<CodeInstruction> Transpiler(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions) =>
            CharacterMetabolism.ReplaceCaps(instructions, false);

        [HarmonyPrefix]
        private static void Prefix(Body __instance, out float __state)
        {
            __state = __instance != null ? __instance.stamina : float.NaN;
        }

        [HarmonyPostfix]
        private static void Postfix(Body __instance, float __state)
        {
            if (__instance == null) return;
            __instance.stamina = CharacterModifiers.ScaleStaminaDrain(__instance, __state, __instance.stamina);
            if (CharacterModifiers.HasNauseaImmunity(__instance)) __instance.sicknessAmount = 0f;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Jump))]
    internal static class CharacterJumpStaminaModifierPatch
    {
        [HarmonyPrefix]
        private static void Prefix(Body __instance, out float __state)
        {
            __state = __instance != null ? __instance.stamina : float.NaN;
        }

        [HarmonyPostfix]
        private static void Postfix(Body __instance, float __state)
        {
            if (__instance == null) return;
            __instance.stamina = CharacterModifiers.ScaleStaminaDrain(__instance, __state, __instance.stamina);
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Attack))]
    internal static class CharacterAttackStaminaModifierPatch
    {
        [HarmonyPrefix]
        private static void Prefix(Body __instance, out float __state)
        {
            __state = __instance != null ? __instance.stamina : float.NaN;
        }

        [HarmonyPostfix]
        private static void Postfix(Body __instance, float __state)
        {
            if (__instance == null) return;
            __instance.stamina = CharacterModifiers.ScaleStaminaDrain(__instance, __state, __instance.stamina);
        }
    }

    [HarmonyPatch(typeof(Body), "get_BaseHungerRate")]
    internal static class CharacterHungerRateModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Body __instance, ref float __result)
        {
            if (__instance == null || float.IsNaN(__result) || float.IsInfinity(__result)) return;
            float multiplier = CharacterModifiers.HungerRateMultiplier(__instance);
            if (!Mathf.Approximately(multiplier, 1f)) __result *= multiplier;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.BaseThirstRate))]
    internal static class CharacterThirstRateModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Body __instance, ref float __result)
        {
            if (__instance == null || float.IsNaN(__result) || float.IsInfinity(__result)) return;
            float multiplier = CharacterModifiers.ThirstRateMultiplier(__instance);
            if (!Mathf.Approximately(multiplier, 1f)) __result *= multiplier;
        }
    }

    [HarmonyPatch(typeof(Body), "get_actualMaxSpeed")]
    internal static class CharacterMoveSpeedModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Body __instance, ref float __result)
        {
            if (__instance == null || float.IsNaN(__result) || __result <= 0f) return;
            float multiplier = CharacterModifiers.MoveSpeedMultiplier(__instance);
            if (!Mathf.Approximately(multiplier, 1f)) __result *= multiplier;
        }
    }

    [HarmonyPatch(typeof(Body), "get_actualJumpSpeed")]
    internal static class CharacterJumpSpeedModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Body __instance, ref float __result)
        {
            if (__instance == null || float.IsNaN(__result) || __result <= 0f) return;
            float multiplier = CharacterModifiers.JumpSpeedMultiplier(__instance);
            if (!Mathf.Approximately(multiplier, 1f)) __result *= multiplier;
        }
    }

    [HarmonyPatch(typeof(Body), "HandleBodyTemperature")]
    internal static class CharacterTemperatureResistancePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Body __instance, out float __state)
        {
            __state = __instance != null ? __instance.temperature : float.NaN;
        }

        [HarmonyPostfix]
        private static void Postfix(Body __instance, float __state)
        {
            if (__instance == null || float.IsNaN(__state)) return;
            float after = __instance.temperature;
            if (float.IsNaN(after) || float.IsInfinity(after)) return;
            float delta = after - __state;
            if (delta > 0f && after > 37f)
                delta *= 1f - CharacterModifiers.HeatResistance(__instance);
            else if (delta < 0f && after < 37f)
                delta *= 1f - CharacterModifiers.ColdResistance(__instance);
            float adjusted = __state + delta;
            if (Mathf.Approximately(adjusted, after)) return;
            __instance.temperature = adjusted;
            __instance.tempDiffFromNormal = adjusted - 37f;
        }
    }
}
