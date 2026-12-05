using System;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class ExoVisualFit
    {
        private static bool _reported;

        [HarmonyPatch(typeof(Wearable), nameof(Wearable.CreateSprites)), HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("net.cucorelib")]
        private static void Created(Wearable __instance, Body body) => Apply(__instance, body);

        // CCL reapplies the primary worn sprite after CreateSprites. Fit again after that final assignment.
        [HarmonyPatch(typeof(Body), nameof(Body.WearWearable)), HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("net.cucorelib")]
        private static void Worn(Body __instance, Item item)
        {
            if (item != null && item.id == PoweredExoskeleton.ItemId && PoweredExoskeleton.For(item).Owner == __instance)
                Apply(item.GetComponent<Wearable>(), __instance);
        }

        private static void Apply(Wearable wearable, Body body)
        {
            if (wearable == null || body == null) return;
            var item = wearable.GetComponent<Item>();
            if (item == null || item.id != PoweredExoskeleton.ItemId) return;
            try
            {
                Fit(item.GetComponent<SpriteRenderer>(), body.LimbByName("UpTorso"));
                if (wearable.secondaryObjects == null || wearable.secondaryLimbs == null) return;
                for (int i = 0; i < wearable.secondaryObjects.Length && i < wearable.secondaryLimbs.Length; i++)
                {
                    var obj = wearable.secondaryObjects[i];
                    if (obj != null) Fit(obj.GetComponent<SpriteRenderer>(), body.LimbByName(wearable.secondaryLimbs[i]));
                }
            }
            catch (Exception error)
            {
                if (!_reported) { _reported = true; LoongNovaPlugin.Log.Warn("Exoskeleton visual fit: " + error.GetBaseException().Message); }
            }
        }

        private static void Fit(SpriteRenderer renderer, Limb limb)
        {
            if (renderer == null || renderer.sprite == null || limb == null) return;
            var native = limb.GetComponent<SpriteRenderer>();
            if (native == null || native.sprite == null) return;
            var source = limb.name == "Head" ? ExoRegistration.HelmetFor(native.sprite.name) : renderer.sprite;
            if (source == null) return;
            var fromSize = source.rect.size / source.pixelsPerUnit;
            var fromCenter = (source.rect.size * 0.5f - source.pivot) / source.pixelsPerUnit;
            // Match the whole native frame (including transparent pixels), not a tightly packed mesh crop.
            var size = native.sprite.rect.size / native.sprite.pixelsPerUnit;
            var center = (native.sprite.rect.size * 0.5f - native.sprite.pivot) / native.sprite.pixelsPerUnit;
            if (fromSize.x <= 0 || fromSize.y <= 0 || size.x <= 0 || size.y <= 0) return;
            var scale = new Vector2(size.x / fromSize.x, size.y / fromSize.y);
            renderer.sprite = source;
            // Assign absolute values: repeated wear/CCL callbacks never compound the fit.
            renderer.transform.localScale = new Vector3(scale.x, scale.y, 1);
            renderer.transform.localPosition = new Vector3(center.x - fromCenter.x * scale.x,
                center.y - fromCenter.y * scale.y, renderer.transform.localPosition.z);
            // Native Body.DropWearable resets item scale to one, and CCL restores its icon/offset.
            // No collider data is edited; the worn item's rigidbody is already disabled by the game.
            // Body.SwitchDir mirrors the hierarchy; an extra renderer flip would reverse the armor.
        }

        internal static void Dispose()
        {
            _reported = false;
        }
    }
}
