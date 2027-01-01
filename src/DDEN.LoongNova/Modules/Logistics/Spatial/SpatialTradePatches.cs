using HarmonyLib;

namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class SpatialTradePatches
    {
        [HarmonyPatch(typeof(TraderScript), "GenerateInventory"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Inventory(TraderScript __instance)
        {
            if (__instance.items == null) return;
            __instance.items.RemoveAll(item => item != null && item.id == SpatialCatalog.CrateId);
            // Preserve the preference assigned by each native inventory group.
        }
    }
}
