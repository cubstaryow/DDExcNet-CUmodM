using System;
using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    [StatusOptions(Key = "dden.loongnova.raw-dragon-plasma.v1", SaveEnabled = true, ClientAuthoritative = false)]
    public sealed class RawDragonPlasmaAftereffect : BodyStatus
    {
        public float Remaining;
        public float PendingRemaining;
        public float PendingDelay;
        public float ActiveElapsed;
        public float TargetTimer;
        public int TargetLimb = -1;
        public bool Injected;
        public bool PendingInjected;
    }

    internal static class RawDragonPlasmaEffects
    {
        internal static void ApplyDrink(float amount, Body body)
        {
            if (!RawDragonPlasmaRules.Finite(amount) || amount <= 0f || body == null || !body.alive || (Mp.IsRunning && !Mp.IsServer)) return;
            body.vomiter?.Vomit();
            var status = body.GetStatus<RawDragonPlasmaAftereffect>();
            status.Remaining = RawDragonPlasmaRules.Extend(status.Remaining, AmpouleFluidCatalog.DrinkAftereffectSeconds);
            MedicalEffects.PushHealth(body);
        }

        internal static void ApplyInject(float amount, Limb limb)
        {
            float duration = RawDragonPlasmaRules.InjectDuration(amount);
            if (duration <= 0f || limb == null || limb.body == null || !limb.body.alive || (Mp.IsRunning && !Mp.IsServer)) return;
            var body = limb.body;
            var status = body.GetStatus<RawDragonPlasmaAftereffect>();
            status.PendingRemaining = RawDragonPlasmaRules.AddDuration(status.PendingRemaining, duration);
            status.PendingInjected = true;
            status.PendingDelay = RawDragonPlasmaRules.ClampDelay(
                UnityEngine.Random.Range(AmpouleFluidCatalog.InjectDelayMinSeconds, AmpouleFluidCatalog.InjectDelayMaxSeconds));
        }

        internal static void Purge(Body body, float seconds)
        {
            if (body == null || !RawDragonPlasmaRules.Finite(seconds) || seconds <= 0f || (Mp.IsRunning && !Mp.IsServer)) return;
            var status = body.GetStatus<RawDragonPlasmaAftereffect>();
            float used = Mathf.Min(status.Remaining, seconds);
            status.Remaining = Mathf.Max(0f, status.Remaining - used);
            float left = seconds - used;
            if (left > 0f && status.PendingRemaining > 0f)
            {
                status.PendingRemaining = Mathf.Max(0f, status.PendingRemaining - left);
                if (status.PendingRemaining <= 0f)
                {
                    status.PendingDelay = 0f;
                    status.PendingInjected = false;
                }
            }
            if (status.Remaining <= 0f)
            {
                status.ActiveElapsed = 0f;
                status.TargetTimer = 0f;
                status.TargetLimb = -1;
                status.Injected = false;
            }
        }

        internal static bool Clear(Body body)
        {
            if (body == null || (Mp.IsRunning && !Mp.IsServer)) return false;
            var status = body.GetStatus<RawDragonPlasmaAftereffect>();
            bool had = status.Remaining > 0f || status.PendingRemaining > 0f || status.PendingDelay > 0f
                || status.ActiveElapsed > 0f || status.Injected || status.PendingInjected;
            if (!had) return false;
            status.Remaining = 0f;
            status.PendingRemaining = 0f;
            status.PendingDelay = 0f;
            status.ActiveElapsed = 0f;
            status.TargetTimer = 0f;
            status.TargetLimb = -1;
            status.Injected = false;
            status.PendingInjected = false;
            return true;
        }

        internal static void Tick(Body body, float delta, Func<int, int> pickIndex = null)
        {
            if (body == null) return;
            var status = body.GetStatus<RawDragonPlasmaAftereffect>();
            if (status.Remaining <= 0f && status.PendingRemaining <= 0f) return;
            if (!body.alive)
            {
                status.Remaining = 0f;
                status.PendingRemaining = 0f;
                status.PendingDelay = 0f;
                status.ActiveElapsed = 0f;
                status.TargetTimer = 0f;
                status.TargetLimb = -1;
                status.Injected = false;
                status.PendingInjected = false;
                return;
            }
            float activeDelta = delta;
            bool activated = false;
            if (status.PendingRemaining > 0f)
            {
                bool wasActive = status.Remaining > 0f;
                if (status.PendingDelay > 0f)
                {
                    float delayStep = MedicalRules.TreatmentStep(status.PendingDelay, delta);
                    status.PendingDelay = Mathf.Max(0f, status.PendingDelay - delayStep);
                    if (status.PendingDelay <= 0f)
                    {
                        status.Remaining = RawDragonPlasmaRules.AddDuration(status.Remaining, status.PendingRemaining);
                        status.PendingRemaining = 0f;
                        if (status.PendingInjected) { status.Injected = true; status.PendingInjected = false; }
                        activated = true;
                        activeDelta = wasActive ? delta : Mathf.Max(0f, delta - delayStep);
                    }
                }
                else
                {
                    status.Remaining = RawDragonPlasmaRules.AddDuration(status.Remaining, status.PendingRemaining);
                    status.PendingRemaining = 0f;
                    if (status.PendingInjected) { status.Injected = true; status.PendingInjected = false; }
                    activated = true;
                }
            }
            if (status.Remaining <= 0f) return;
            bool circulation = body.GetStatus<CirculationSupport>().Remaining > 0f;
            float drainRate = circulation ? AmpouleFluidCatalog.CirculationDrainMultiplier : 1f;
            float remainingBefore = status.Remaining;
            float remainingLoss = MedicalRules.TreatmentStep(remainingBefore, activeDelta * drainRate);
            float seconds = remainingLoss / drainRate;
            status.Remaining = Mathf.Max(0f, remainingBefore - remainingLoss);
            float endElapsed = status.ActiveElapsed + seconds;
            status.ActiveElapsed = status.Remaining <= 0f ? 0f : endElapsed;
            if (Mp.IsRunning && !Mp.IsServer) return;
            body.thirst = RawDragonPlasmaRules.DrainVital(body.thirst, AmpouleFluidCatalog.ThirstDrainPerSecond, seconds);
            body.hunger = RawDragonPlasmaRules.DrainVital(body.hunger, AmpouleFluidCatalog.HungerDrainPerSecond, seconds);
            body.happiness = RawDragonPlasmaRules.DrainHappiness(body.happiness, seconds);
            body.internalBleeding = RawDragonPlasmaRules.AddInternalBleeding(body.internalBleeding, seconds);
            if (!circulation) body.bloodVolume = RawDragonPlasmaRules.DrainBloodVolume(body.bloodVolume, seconds);
            body.temperature = RawDragonPlasmaRules.RaiseTemperature(body.temperature, seconds);
            float left = seconds;
            while (left > 0f)
            {
                if (status.TargetTimer <= 0f || !ValidLimb(body, status.TargetLimb))
                {
                    status.TargetLimb = PickRandomOrganicLimb(body, pickIndex);
                    status.TargetTimer = 1f;
                }
                if (status.TargetLimb < 0) break;
                float slice = Mathf.Min(left, status.TargetTimer);
                var limb = body.limbs[status.TargetLimb];
                limb.muscleHealth = RawDragonPlasmaRules.DamageLimb(limb.muscleHealth, slice);
                limb.skinHealth = RawDragonPlasmaRules.DamageLimb(limb.skinHealth, slice);
                status.TargetTimer -= slice;
                left -= slice;
            }
            if (status.Injected)
            {
                if (body.GetStatus<NeuralResilience>().Charges <= 0)
                    body.brainHealth = RawDragonPlasmaRules.InjectBrainDrain(body.brainHealth, endElapsed, seconds, remainingBefore, drainRate);
                if (!circulation)
                {
                    body.bloodOxygen = RawDragonPlasmaRules.InjectOxygenDrain(body.bloodOxygen, endElapsed, seconds);
                    body.fibrillationProgress = RawDragonPlasmaRules.InjectFibrillationGain(body.fibrillationProgress, endElapsed, seconds);
                }
                body.septicShock = RawDragonPlasmaRules.InjectSepticGain(body.septicShock, endElapsed, seconds);
            }
            if (activated || status.Remaining <= 0f || !body.alive)
            {
                if (status.Remaining <= 0f || !body.alive)
                {
                    status.ActiveElapsed = 0f;
                    status.TargetTimer = 0f;
                    status.TargetLimb = -1;
                    status.Injected = false;
                }
                MedicalEffects.PushHealth(body);
            }
        }

        private static bool ValidLimb(Body body, int index)
        {
            if (body.limbs == null || index < 0 || index >= body.limbs.Length) return false;
            var limb = body.limbs[index];
            return limb != null && !limb.dismembered && !limb.prostheticInfo.hasProsthetic;
        }

        private static int PickRandomOrganicLimb(Body body, Func<int, int> pickIndex)
        {
            if (body.limbs == null) return -1;
            var candidates = new List<int>(body.limbs.Length);
            for (int i = 0; i < body.limbs.Length; i++)
                if (ValidLimb(body, i)) candidates.Add(i);
            if (candidates.Count == 0) return -1;
            int chosen = pickIndex != null ? pickIndex(candidates.Count) : UnityEngine.Random.Range(0, candidates.Count);
            if (chosen < 0 || chosen >= candidates.Count) chosen = 0;
            return candidates[chosen];
        }
    }

    [HarmonyPatch(typeof(Body), "Update")]
    internal static class RawDragonPlasmaPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Apply(Body __instance) => RawDragonPlasmaEffects.Tick(__instance, Time.deltaTime);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.TryLastStand))]
    internal static class RawDragonPlasmaLastStandPatch
    {
        [HarmonyPrefix]
        internal static void Before(Body __instance, out bool __state) =>
            __state = __instance != null && __instance.succesfullyRolledLastStand;

        [HarmonyPostfix]
        internal static void After(Body __instance, bool __state)
        {
            if (__instance == null || __state || !__instance.succesfullyRolledLastStand || (Mp.IsRunning && !Mp.IsServer)) return;
            if (RawDragonPlasmaEffects.Clear(__instance)) MedicalEffects.PushHealth(__instance);
        }
    }
}
