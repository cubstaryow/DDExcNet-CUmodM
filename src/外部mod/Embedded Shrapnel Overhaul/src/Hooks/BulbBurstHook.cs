using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Detects a head-slot lightbulb bursting during CustomItemBehaviour.Update.</summary>
    [HarmonyPatch(typeof(CustomItemBehaviour), nameof(CustomItemBehaviour.Update))]
    internal static class BulbBurstHook
    {
        private static readonly SentinelSlot Slot = new SentinelSlot();

        [HarmonyPrefix]
        private static bool Before(CustomItemBehaviour __instance)
        {
            Slot.Restore();
            if (__instance == null) return true;

            Item item = __instance.GetComponent<Item>();
            if (item == null || item.id != "lightbulb") return true;
            Transform parent = item.transform.parent;
            if (parent == null) return true;
            InventorySlot slot = parent.GetComponent<InventorySlot>();
            if (slot == null) return true;

            Slot.Park(slot.limb);
            return true;
        }

        [HarmonyPostfix]
        private static void After(CustomItemBehaviour __instance)
        {
            Limb limb;
            int written;
            int before;
            if (!Slot.Unpark(out limb, out written, out before)) return;
            if (written != -1) ShardHub.Inject(limb, DamageCause.Bulb);
        }

        internal static void Undo()
        {
            Slot.Restore();
        }
    }
}
