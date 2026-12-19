using System;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Public access to the standard character modifier profile plus library-applied movement multipliers.</summary>
    public static class CharacterModifiers
    {
        private static readonly CharacterModifierProfile DefaultProfile = new CharacterModifierProfile();

        public static CharacterModifierProfile Get(Body body)
        {
            return CharacterRuntime.TryGetDefinition(body, out var definition) && definition.Modifiers != null
                ? definition.Modifiers
                : DefaultProfile;
        }

        public static float MoveSpeedMultiplier(Body body) => SafeMultiplier(Get(body).MoveSpeedMultiplier);
        public static float JumpSpeedMultiplier(Body body) => SafeMultiplier(Get(body).JumpSpeedMultiplier);

        /// <summary>Heat/Cold tolerance in 0..1: scales temperature drift above/below 37°C inside HandleBodyTemperature.</summary>
        public static float HeatResistance(Body body) => SafeResistance(Get(body).HeatResistance);
        public static float ColdResistance(Body body) => SafeResistance(Get(body).ColdResistance);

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
