using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Detects the needle-break accident inside SyringeMinigame.Update.</summary>
    [HarmonyPatch(typeof(SyringeMinigame), nameof(SyringeMinigame.Update))]
    internal static class NeedleHook
    {
        private static readonly FieldInfo LimbField = AccessTools.Field(typeof(SyringeMinigame), "limb");
        private static readonly SentinelSlot Slot = new SentinelSlot();

        [HarmonyPrefix]
        private static bool Before(SyringeMinigame __instance, List<RaycastResult> uiCasts)
        {
            Slot.Restore();
            if (__instance == null) return true;
            Limb limb = LimbField != null ? LimbField.GetValue(__instance) as Limb : null;
            if (limb == null) return true;
            Slot.Park(limb);
            return true;
        }

        [HarmonyPostfix]
        private static void After(SyringeMinigame __instance, List<RaycastResult> uiCasts)
        {
            Limb limb;
            int written;
            int before;
            if (!Slot.Unpark(out limb, out written, out before)) return;
            if (written != -1) ShardHub.Inject(limb, DamageCause.Needle);
        }

        internal static void Undo()
        {
            Slot.Restore();
        }
    }
}
