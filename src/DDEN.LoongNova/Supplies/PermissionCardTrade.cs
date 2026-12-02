using System;
using System.Linq;
using HarmonyLib;
using DDEN.Shared;

namespace DDEN.LoongNova
{
    [HarmonyPatch(typeof(TraderScript), "GenerateInventory")]
    internal static class PermissionCardTrade
    {
        // Decide before native inventory generation; never hook CCL's category rolls.
        [HarmonyPrefix]
        private static void Prefix(out bool __state)
        {
            __state = !(Mp.IsRunning && !Mp.IsServer) && UnityEngine.Random.value < 0.04f;
        }

        internal static bool Skippable(string id) => id == Registration.PickaxeId
            || id == Registration.WrenchId || id == Registration.NutritionId
            || id == Registration.SmelterId || id == SpatialCatalog.ChargerId;

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(TraderScript __instance, bool __state)
        {
            if (Mp.IsRunning && !Mp.IsServer || __instance.items == null) return;
            var items = __instance.items;
            if (items.Any(i => i != null && i.id == Registration.SupplyAccessCardId)) return;
            if (__state)
            {
                int skip = items.FindIndex(i => i != null && Skippable(i.id));
                if (skip >= 0) items.RemoveAt(skip);
            }
            else
            {
                if (items.Any(i => i != null && i.id != null && i.id.StartsWith("dden.loongnova.", StringComparison.Ordinal))) return;
                if (UnityEngine.Random.value >= 0.06f) return;
            }
            items.Add(new TraderItem { id = Registration.SupplyAccessCardId, value = 20,
                preference = TraderScript.TraderItemPreference.WantsKeep, bought = false });
        }
    }
}
