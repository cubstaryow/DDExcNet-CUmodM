using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    [HarmonyPatch(typeof(InvButton), nameof(InvButton.UpdateGraphic))]
    internal static class InventoryStateVisuals
    {
        [HarmonyPrefix]
        internal static void BeforeRefresh(InvButton __instance)
        {
            if (__instance == null) return;
            var item = __instance.GetItem();
            if (item == null || item.id != SpatialCatalog.CrateId) return;
            var device = MicroSpaceCrate.For(item);
            device.Settle(); device.Refresh();
        }
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Refresh(InvButton __instance)
        {
            if (__instance == null || __instance.itemImg == null) return;
            var item = __instance.GetItem();
            if (item == null) return;
            if (item.id == SpatialCatalog.CrateId)
            {
                // Keep the native container capacity bar. Charge is shown through condition.
                return;
            }
            if (item.id == Registration.ShieldId)
            {
                var icon = Registration.ShieldItemSprite;
                if (icon == null) return;
                __instance.itemImg.sprite = icon;
                __instance.itemImg.rectTransform.sizeDelta = PlayerCamera.ImageSizeDelta(icon.texture, 3, __instance.maxImageSize);
                return;
            }
            if (Registration.IsGun(item.id)) DragonGun.For(item).RefreshSprite();
            else if (item.id == MedicalCatalog.InjectorId) MedicalInjector.For(item).RefreshSprite();
            else if (item.id == SpatialCatalog.ChargerId) MicroSpaceCrate.For(item).RefreshSprite();
            else return;
            // CCL's icon postfix can restore its registered/snapshot icon after the native renderer lookup.
            // Read the instance's current load state last, for hand slots, medical slots and container slots alike.
            var renderer = item.GetComponent<SpriteRenderer>();
            if (renderer == null || renderer.sprite == null) return;
            __instance.itemImg.sprite = renderer.sprite;
            __instance.itemImg.rectTransform.sizeDelta = PlayerCamera.ImageSizeDelta(renderer.sprite.texture, 3, __instance.maxImageSize);
        }
    }
}
