using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    public readonly struct CharacterUpdateContext
    {
        public readonly bool IsAuthority, IsLocal;
        public readonly float DeltaTime;
        internal CharacterUpdateContext(bool authority, bool local, float dt)
        {
            IsAuthority = authority;
            IsLocal = local;
            DeltaTime = dt;
        }
    }

    /// <summary>Opt-in ability executed with Body.Update. Interval callbacks run only on the authority.</summary>
    public abstract class CharacterBodyAbility : CharacterAbility
    {
        internal float Elapsed;
        public virtual float IntervalSeconds => 0f;
        public virtual void BeforeBodyUpdate(Body body, CharacterUpdateContext context) { }
        public virtual void AfterBodyUpdate(Body body, CharacterUpdateContext context) { }
        public virtual void TickInterval(Body body, float elapsed) { }
    }

    [HarmonyPatch(typeof(Body), "Update")]
    internal static class CharacterBodyUpdates
    {
        internal struct Frame
        {
            internal CharacterIdentity Identity;
            internal string Instance;
            internal CharacterUpdateContext Context;
            internal float Energy, Stamina, Blood;
        }

        [HarmonyPrefix, HarmonyPriority(Priority.Last)]
        private static void Before(Body __instance, out Frame __state, bool __runOriginal)
        {
            __state = default;
            if (!__runOriginal || !__instance.alive || !CharacterIdentity.TryGetActive(__instance, out var identity) ||
                string.IsNullOrEmpty(identity.CharacterId) || CharacterBoundItems.Loading) return;
            bool authority = CharacterRuntime.IsAuthoritative();
            bool local = CharacterRuntime.IsLocalBody(__instance);
            if (!authority && !local) return;
            float dt = Time.deltaTime;
            if (dt < 0 || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            var ctx = new CharacterUpdateContext(authority, local, dt);
            __state.Identity = identity;
            __state.Instance = identity.InstanceId;
            __state.Context = ctx;
            CharacterAbilities.DispatchBody(__instance, ctx, true);
            __state.Energy = __instance.energy;
            __state.Stamina = __instance.stamina;
            __state.Blood = __instance.bloodVolume;
        }

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void After(Body __instance, Frame __state, bool __runOriginal)
        {
            var identity = __state.Identity;
            if (!__runOriginal || identity == null || __instance == null || !__instance.alive ||
                !CharacterIdentity.TryGetActive(__instance, out var current) || current != identity || identity.InstanceId != __state.Instance ||
                string.IsNullOrEmpty(identity.CharacterId)) return;
            var ctx = __state.Context;
            if (ctx.IsAuthority && ctx.DeltaTime > 0)
            {
                var profile = CharacterModifiers.Get(__instance);
                __instance.energy = Scale(__state.Energy, __instance.energy,
                    __instance.energy < __state.Energy ? profile.EnergyDrainMultiplier : profile.EnergyRecoveryMultiplier);
                if (__instance.stamina > __state.Stamina)
                    __instance.stamina = Scale(__state.Stamina, __instance.stamina, profile.StaminaRecoveryMultiplier);
                if (__instance.bloodVolume < __state.Blood && __instance.bloodVolume > 0)
                    __instance.bloodVolume = Scale(__state.Blood, __instance.bloodVolume, profile.BloodLossMultiplier, false);
                CharacterRecovery.ApplyOnAuthority(__instance, profile, ctx.DeltaTime);
                CharacterEffects.Advance(__instance, identity, ctx.DeltaTime);
            }
            CharacterAbilities.DispatchBody(__instance, ctx, false);
        }

        private static float Scale(float before, float after, float factor, bool cap = true)
        {
            if (factor == 1f || before == after) return after;
            float scaled = before + (after - before) * CharacterModifiers.SafeFactor(factor, 0f, 10f);
            return Mathf.Clamp(scaled, 0f, cap ? Mathf.Max(100f, before) : before);
        }
    }

    /// <summary>Optional additive recovery rates, in units per simulation second. Never revives a body.</summary>
    public static class CharacterRecovery
    {
        public static void Apply(Body body, CharacterModifierProfile p, float seconds)
        {
            if (body == null || !body.alive || p == null || !(seconds > 0) || float.IsInfinity(seconds) ||
                !CharacterRuntime.IsAuthoritative()) return;
            ApplyOnAuthority(body, p, seconds);
        }

        internal static void ApplyOnAuthority(Body body, CharacterModifierProfile p, float seconds)
        {
            Restore(ref body.bloodVolume, p.BloodRecovery, seconds, p.BloodVolumeMax);
            Restore(ref body.bloodOxygen, p.OxygenRecovery, seconds);
            if (body.brainHealth > 0) Restore(ref body.brainHealth, p.BrainRecovery, seconds);
            Reduce(ref body.internalBleeding, p.InternalBleedingRecovery, seconds);
            Reduce(ref body.septicShock, p.SepsisRecovery, seconds);
            Reduce(ref body.radiationSickness, p.RadiationRecovery, seconds);
            Reduce(ref body.venomCurrent, p.VenomRecovery, seconds);
            Reduce(ref body.venomTotal, p.VenomRecovery, seconds);
            if (body.limbs == null || !(p.SkinRecovery > 0 || p.MuscleRecovery > 0 || p.BleedingRecovery > 0 ||
                p.InfectionRecovery > 0 || p.PainRecovery > 0 || p.BoneRecovery > 0)) return;
            foreach (var limb in body.limbs)
            {
                if (limb == null || limb.dismembered || limb.prostheticInfo.hasProsthetic) continue;
                Restore(ref limb.skinHealth, p.SkinRecovery, seconds);
                Restore(ref limb.muscleHealth, p.MuscleRecovery, seconds);
                Reduce(ref limb.bleedAmount, p.BleedingRecovery, seconds);
                Reduce(ref limb.pain, p.PainRecovery, seconds);
                Reduce(ref limb.infectionAmount, p.InfectionRecovery, seconds);
                if (p.InfectionRecovery > 0 && limb.infectionAmount <= 0) limb.infected = false;
                if (p.BoneRecovery > 0 && limb.broken)
                {
                    Reduce(ref limb.boneHealTimer, p.BoneRecovery, seconds);
                    if (limb.boneHealTimer <= 0) limb.MendBone();
                }
            }
        }

        private static void Restore(ref float value, float rate, float dt, float ceiling = 100f)
        {
            if (value < ceiling && rate > 0 && !float.IsInfinity(rate) && !float.IsInfinity(ceiling))
                value = Mathf.Min(ceiling, value + rate * dt);
        }

        private static void Reduce(ref float value, float rate, float dt)
        {
            if (value > 0 && rate > 0 && !float.IsInfinity(rate)) value = Mathf.Max(0f, value - rate * dt);
        }
    }

    [HarmonyPatch(typeof(Body), "HandlePeriodicChecks")]
    internal static class CharacterPeriodicModifiers
    {
        // Adjust the freshly computed limit before vanilla checks overload and grants XP.
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.Field(typeof(Body), nameof(Body.maxEncumberance));
            var adjust = AccessTools.Method(typeof(CharacterPeriodicModifiers), nameof(Capacity));
            bool found = false;
            foreach (var code in instructions)
            {
                if (code.opcode == OpCodes.Stfld && Equals(code.operand, field))
                {
                    found = true;
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                    yield return new CodeInstruction(OpCodes.Call, adjust);
                }
                yield return code;
            }
            if (!found) CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] maxEncumberance assignment missing");
        }

        private static float Capacity(float vanilla, Body body)
        {
            var profile = CharacterModifiers.Get(body);
            float bonus = float.IsNaN(profile.WeightCapacityBonus) ? 0f : Mathf.Clamp(profile.WeightCapacityBonus, -1000f, 1000f);
            float factor = CharacterModifiers.SafeMultiplier(profile.WeightCapacityMultiplier);
            return bonus == 0f && factor == 1f ? vanilla : Mathf.Max(0.1f, (vanilla + bonus) * factor);
        }

        [HarmonyPostfix]
        private static void After(Body __instance, float ___halfSecondCheckTime, bool __runOriginal)
        {
            if (!__runOriginal || Time.unscaledDeltaTime <= 0 || ___halfSecondCheckTime != 0f || WorldGeneration.world == null ||
                WorldGeneration.world.generatingWorld || WorldGeneration.world.cutsceneActive ||
                !CharacterRuntime.TryGetId(__instance, out _)) return;
            var profile = CharacterModifiers.Get(__instance);
            if (profile.ImmunityBonus != 0 && !float.IsNaN(profile.ImmunityBonus) && CharacterRuntime.IsAuthoritative())
            {
                __instance.immunity = Mathf.Clamp(__instance.immunity + profile.ImmunityBonus, 0f, 200f);
                __instance.curImmunityMult = __instance.immunityInfectionSpeed.Evaluate(__instance.immunity);
            }
        }
    }

    // Limb.Update runs separately from Body.Update, including when Together sets the base bleed rate.
    [HarmonyPatch(typeof(Limb), "get_bleedSpeedMult")]
    internal static class CharacterLimbBleeding
    {
        private static void Postfix(Limb __instance, ref float __result)
        {
            if (__result > 0f)
                __result *= CharacterModifiers.SafeFactor(CharacterModifiers.Get(__instance.body).LimbBleedRateMultiplier, 0f, 10f);
        }
    }

    [HarmonyPatch(typeof(Limb), "get_SkinHealRate")]
    internal static class CharacterSkinHealing
    {
        private static void Postfix(Limb __instance, ref float __result)
        {
            if (__result > 0) __result *= CharacterModifiers.SafeFactor(CharacterModifiers.Get(__instance.body).SkinHealMultiplier, 0, 10);
        }
    }

    [HarmonyPatch(typeof(Limb), "get_MuscleHealRate")]
    internal static class CharacterMuscleHealing
    {
        private static void Postfix(Limb __instance, ref float __result)
        {
            if (__result > 0) __result *= CharacterModifiers.SafeFactor(CharacterModifiers.Get(__instance.body).MuscleHealMultiplier, 0, 10);
        }
    }

    [HarmonyPatch(typeof(Limb), nameof(Limb.GetArmorReduction))]
    internal static class CharacterArmor
    {
        private static void Postfix(Limb __instance, ref float __result)
        {
            if (__result > 0) __result *= CharacterModifiers.SafeMultiplier(CharacterModifiers.Get(__instance.body).ArmorMultiplier);
        }
    }
}
