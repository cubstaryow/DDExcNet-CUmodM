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

    public readonly struct CharacterLevels
    {
        public readonly int Strength, Resilience, Intelligence;
        internal CharacterLevels(Body body)
        {
            Strength = body.skills.STR;
            Resilience = body.skills.RES;
            Intelligence = body.skills.INT;
        }
        internal bool Matches(CharacterLevels other) => Strength == other.Strength &&
            Resilience == other.Resilience && Intelligence == other.Intelligence;
    }

    /// <summary>Opt-in ability executed with Body.Update. Interval callbacks run only on the authority.</summary>
    public abstract class CharacterBodyAbility : CharacterAbility
    {
        internal float Elapsed;
        public virtual float IntervalSeconds => 0f;
        public virtual void BeforeBodyUpdate(Body body, CharacterUpdateContext context) { }
        public virtual void AfterBodyUpdate(Body body, CharacterUpdateContext context) { }
        public virtual void OnLevelsChanged(Body body, CharacterLevels previous, CharacterLevels current) { }
        public virtual void OnIntake(Body body, CharacterIntake intake) { }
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
            internal float Energy, Stamina, Blood, Oxygen, Brain, Trauma, Shock;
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
            __state.Oxygen = __instance.bloodOxygen;
            __state.Brain = __instance.brainHealth;
            __state.Trauma = __instance.traumaAmount;
            __state.Shock = __instance.shock;
        }

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void After(Body __instance, Frame __state, bool __runOriginal)
        {
            var identity = __state.Identity;
            if (!__runOriginal || identity == null || __instance == null || !__instance.alive ||
                !CharacterIdentity.TryGetActive(__instance, out var current) || current != identity || identity.InstanceId != __state.Instance ||
                string.IsNullOrEmpty(identity.CharacterId)) return;
            var ctx = __state.Context;
            var profile = CharacterModifiers.Get(__instance);
            CharacterVitals.Apply(__instance, identity, profile);
            if (ctx.IsAuthority && ctx.DeltaTime > 0)
            {
                __instance.energy = Scale(__state.Energy, __instance.energy,
                    __instance.energy < __state.Energy ? profile.EnergyDrainMultiplier : profile.EnergyRecoveryMultiplier);
                if (__instance.stamina > __state.Stamina)
                    __instance.stamina = Scale(__state.Stamina, __instance.stamina, profile.StaminaRecoveryMultiplier);
                if (__instance.bloodVolume < __state.Blood && __instance.bloodVolume > 0)
                    __instance.bloodVolume = Scale(__state.Blood, __instance.bloodVolume, CharacterVitals.LossFactor(profile, profile.BloodLossMultiplier), false);
                else if (__instance.bloodVolume > __state.Blood)
                    __instance.bloodVolume = ScaleDelta(__state.Blood, __instance.bloodVolume, profile.BloodRegenerationMultiplier, 100);
                if (__instance.bloodOxygen < __state.Oxygen)
                    __instance.bloodOxygen = ScaleDelta(__state.Oxygen, __instance.bloodOxygen, profile.OxygenLossMultiplier, 0);
                if (__instance.brainHealth < __state.Brain)
                    __instance.brainHealth = ScaleDelta(__state.Brain, __instance.brainHealth, profile.BrainDamageMultiplier, 0);
                if (__instance.traumaAmount > __state.Trauma)
                    __instance.traumaAmount = ScaleDelta(__state.Trauma, __instance.traumaAmount, profile.TraumaGainMultiplier, 100);
                if (__instance.shock > __state.Shock)
                    __instance.shock = ScaleDelta(__state.Shock, __instance.shock, profile.ShockGainMultiplier, 100);
                CharacterRecovery.ApplyOnAuthority(__instance, profile, ctx.DeltaTime);
                CharacterEffects.Advance(__instance, identity, ctx.DeltaTime);
            }
            CharacterAbilities.DispatchBody(__instance, ctx, false);
        }

        private static float ScaleDelta(float before, float after, float factor, float limit)
        {
            if (factor == 1f) return after;
            float value = before + (after - before) * CharacterModifiers.SafeFactor(factor, 0, 10);
            return after > before ? Mathf.Min(value, Mathf.Max(limit, after)) : Mathf.Max(value, Mathf.Min(limit, after));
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
        /// <summary>Uses the native whole-extremity operation. Never replace a prosthetic or a vital limb.</summary>
        public static bool TryRegrow(Limb limb)
        {
            if (limb == null || !limb.dismembered || limb.isVital || limb.isHead ||
                !CharacterRuntime.IsAuthoritative() || !CharacterRuntime.TryGetId(limb.body, out _) ||
                !CharacterRuntime.IsBodySyncReady(limb.body)) return false;
            var body = limb.body;
            if (!body.alive || body.limbs == null || Array.IndexOf(body.limbs, limb) < 3) return false;
            var root = body.GetTopOfExtremity(limb);
            if (root == null || root.body != body) return false;
            var chain = TourniquetScript.GetLowerLimbs(root);
            if (!chain.Contains(limb)) return false;
            foreach (var part in chain)
                if (part == null || part.body != body || part.isHead || part.isVital || part.prostheticInfo.hasProsthetic)
                    return false;
            limb.Reattach();
            return !limb.dismembered;
        }

        public static void Apply(Body body, CharacterModifierProfile p, float seconds)
        {
            if (body == null || !body.alive || p == null || !(seconds > 0) || float.IsInfinity(seconds) ||
                !CharacterRuntime.IsAuthoritative()) return;
            ApplyOnAuthority(body, p, seconds);
        }

        internal static void ApplyOnAuthority(Body body, CharacterModifierProfile p, float seconds)
        {
            if (body.sleeping) seconds *= CharacterModifiers.SafeFactor(p.SleepingRecoveryMultiplier, 0, 10);
            if (!(seconds > 0) || float.IsInfinity(seconds)) return;
            Reduce(ref body.sicknessAmount, p.SicknessRecovery, seconds);
            Reduce(ref body.hearingLoss, p.HearingRecovery, seconds);
            Reduce(ref body.traumaAmount, p.TraumaRecovery, seconds);
            Reduce(ref body.shock, p.ShockRecovery, seconds);
            Reduce(ref body.hemothorax, p.HemothoraxRecovery, seconds);
            Reduce(ref body.strokeAmount, p.StrokeRecovery, seconds);
            Reduce(ref body.wetness, p.DryingRate, seconds);
            Reduce(ref body.dirtyness, p.CleaningRate, seconds);
            Restore(ref body.clawHealth, p.ClawRecovery, seconds);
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
            {
                var profile = CharacterModifiers.Get(__instance.body);
                __result *= CharacterVitals.LossFactor(profile, profile.LimbBleedRateMultiplier);
            }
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
