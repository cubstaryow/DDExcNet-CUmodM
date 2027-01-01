using System;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// Single Body.Update entry point for all DDEN.LoongNova per-body effects.
    /// Consolidating 8 separate Harmony patches avoids repeated DMD recompilations at startup
    /// and ensures deterministic execution after CUCharacterLib's Body.Update delta scaling.
    /// </summary>
    [HarmonyPatch(typeof(Body), "Update")]
    internal static class BodyUpdateDispatcher
    {
        private static bool _loggedError;

        [HarmonyPrefix]
        private static void Before(Body __instance)
        {
            if (__instance == null) return;
            try
            {
                SupportMedicalEffects.AwakeFloor(__instance);
            }
            catch (Exception error)
            {
                ReportOnce("Body.Update prefix", error);
            }
        }

        [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("net.cucharacterlib")]
        private static void After(Body __instance)
        {
            if (__instance == null) return;
            float dt = Time.deltaTime;
            try { NutritionPatches.Satisfied(__instance); } catch (Exception error) { ReportOnce("NutritionPatches.Satisfied", error); }
            try { SmelterComfortPatch.Comfortable(__instance); } catch (Exception error) { ReportOnce("SmelterComfortPatch.Comfortable", error); }
            try { RegenerationComaPatch.Hold(__instance); } catch (Exception error) { ReportOnce("RegenerationComaPatch.Hold", error); }
            try { SupportMedicalEffects.Tick(__instance, dt); } catch (Exception error) { ReportOnce("SupportMedicalEffects.Tick", error); }
            try { RawDragonPlasmaEffects.Tick(__instance, dt); } catch (Exception error) { ReportOnce("RawDragonPlasmaEffects.Tick", error); }
            try { LimbGrowthPatch.Grow(__instance); } catch (Exception error) { ReportOnce("LimbGrowthPatch.Grow", error); }
            try { DragonLifeBlessingPatch.Bless(__instance); } catch (Exception error) { ReportOnce("DragonLifeBlessingPatch.Bless", error); }
            try { HealingFieldTreatmentPatch.Treat(__instance); } catch (Exception error) { ReportOnce("HealingFieldTreatmentPatch.Treat", error); }
        }

        private static void ReportOnce(string stage, Exception error)
        {
            if (_loggedError) return;
            _loggedError = true;
            LoongNovaPlugin.Log?.Warn(stage + ": " + error.GetBaseException().Message);
        }
    }
}
