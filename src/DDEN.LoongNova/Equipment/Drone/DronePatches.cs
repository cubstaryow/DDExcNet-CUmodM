using System.Collections.Generic;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class DronePatches
    {
        [HarmonyPatch(typeof(Item), "Start"), HarmonyPostfix]
        private static void Started(Item __instance)
        {
            if (__instance != null && __instance.id == DroneCatalog.Id)
                CompanionDrone.For(__instance).Refresh();
        }

        [HarmonyPatch(typeof(Container), nameof(Container.GetEncumberance)), HarmonyPrefix]
        private static void Encumbrance(Container __instance)
        {
            if (__instance != null && __instance.TryGetComponent<CompanionDrone>(out var drone))
            {
                drone.Settle();
                drone.Refresh();
            }
        }

        [HarmonyPatch(typeof(Container), nameof(Container.UnloadItem)), HarmonyPrefix]
        private static void UnloadItem(Container __instance, Item item)
        {
            if (item != null)
            {
                CompanionDrone.MarkPlayerDropped(item);
                if (__instance != null && __instance.TryGetComponent<CompanionDrone>(out _))
                    CompanionDrone.RecordDroppedItem(item);
            }
        }

        [HarmonyPatch(typeof(Body), nameof(Body.DropItem), typeof(Item)), HarmonyPrefix]
        private static void DropItem(Item item)
        {
            if (item != null) CompanionDrone.MarkPlayerDropped(item);
        }

        [HarmonyPatch(typeof(Body), nameof(Body.DropWearable)), HarmonyPrefix]
        private static void DropWearable(Item item)
        {
            if (item != null) CompanionDrone.MarkPlayerDropped(item);
        }

        [HarmonyPatch(typeof(Body), nameof(Body.PickUpItem), typeof(Item), typeof(int), typeof(bool)), HarmonyPostfix]
        private static void PickUpItem(Item item)
        {
            if (item != null) CompanionDrone.ClearPlayerDropped(item);
        }

        [HarmonyPatch(typeof(Body), nameof(Body.WearWearable)), HarmonyPostfix]
        private static void WearWearable(Item item)
        {
            if (item != null) CompanionDrone.ClearPlayerDropped(item);
        }

        [HarmonyPatch(typeof(PlayerCamera), "TryPerformInventoryAction"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Inventory(PlayerCamera __instance, RaycastResult hit, List<RaycastResult> uiCasts, ref bool __result)
        {
            var dragged = __instance.dragItem;
            if (__instance.body == null || dragged == null || hit.gameObject == null
                || !hit.gameObject.TryGetComponent<InvButton>(out var button) || !button.Overlaps(uiCasts))
                return true;

            var item = button.GetItem();
            if (item == null || item == dragged || item.id != DroneCatalog.Id) return true;

            var drone = CompanionDrone.For(item);
            if (dragged.id == Registration.CellId)
            {
                if (drone.State.Loaded) return true;
                drone.Request("load", __instance.body, dragged);
            }
            else if (drone.State.Loaded && dragged.Stats.HasTag("tool"))
            {
                drone.Request("eject", __instance.body);
            }
            else
            {
                return true;
            }

            InventoryActionGuard.MarkHandled();
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ItemHoverDescription)), HarmonyPostfix]
        private static void Hint(Item item, ref (string, string) __result)
        {
            if (item == null || item.id != DroneCatalog.Id || !item.Stats.rec.recognizable) return;

            var drone = CompanionDrone.For(item);
            drone.Settle();
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (Mp.IsRunning && !Mp.IsServer && body != null)
                drone.Request("read", body);

            bool known = !Mp.IsRunning || Mp.IsServer || drone.Known;
            string hint = EquipmentStatusText.Card(known, drone.State.Loaded, drone.State.Energy, Registration.Text);

            if (known)
            {
                bool active = drone.State.IsDeployedActive;
                hint += "\n" + EquipmentStatusText.Line(
                    Registration.Text(active ? "statusDroneActive" : "statusDroneInactive"),
                    active ? EquipmentStatusText.Tone.Ready : EquipmentStatusText.Tone.Low);

                string modeKey;
                EquipmentStatusText.Tone modeTone;
                switch (drone.State.Mode)
                {
                    case DroneMode.Pickup:
                        modeKey = "statusDroneModePickup";
                        modeTone = EquipmentStatusText.Tone.Ready;
                        break;
                    case DroneMode.Sentry:
                        modeKey = "statusDroneModeSentry";
                        modeTone = EquipmentStatusText.Tone.Ready;
                        break;
                    case DroneMode.Light:
                        modeKey = "statusDroneModeLight";
                        modeTone = EquipmentStatusText.Tone.Ready;
                        break;
                    case DroneMode.Hover:
                        modeKey = "statusDroneModeHover";
                        modeTone = EquipmentStatusText.Tone.Low;
                        break;
                    default:
                        modeKey = "statusDroneModeOff";
                        modeTone = EquipmentStatusText.Tone.Neutral;
                        break;
                }
                hint += "\n" + EquipmentStatusText.Line(Registration.Text(modeKey), modeTone);
            }

            __result.Item2 = hint + "\n\n" + __result.Item2;
        }

        [HarmonyPatch(typeof(PlayerCamera), "HandleWorldHover"), HarmonyPostfix]
        private static void WorldHover(PlayerCamera __instance, ref UsableObject usableObject)
        {
            if (usableObject != null || __instance == null || __instance.body == null || !__instance.body.conscious || Camera.main == null)
                return;

            var col = Physics2D.OverlapPoint(Camera.main.ScreenToWorldPoint(Input.mousePosition), LayerMask.GetMask("Descriptor"));
            if (col == null || !col.TryGetComponent<DroneFollowerVisual>(out var visual)
                || visual.Drone == null || visual.Drone.Item == null
                || !visual.TryGetComponent<UsableObject>(out var uo))
                return;

            if (Vector2.Distance(__instance.body.transform.position, uo.transform.position) >= 10f * uo.rangeMultiplier)
                return;

            usableObject = uo;
            var tooltip = PlayerCamera.ItemHoverDescription(visual.Drone.Item);
            tooltip.Item2 = (string.IsNullOrEmpty(tooltip.Item2) ? "" : tooltip.Item2 + "\n\n") +
                            "<color=#FFFFFF><sprite index=20>" + uo.toggleString;
            GlobalDark.main.SetTooltip(tooltip);
            AccessTools.Field(typeof(PlayerCamera), "cursor")?.SetValue(__instance, 4);
            if (__instance.hoverSquare != null && visual.Renderer != null)
            {
                __instance.hoverSquare.transform.position = visual.transform.position;
                __instance.hoverSquare.sprite = visual.Renderer.sprite;
                __instance.hoverSquare.drawMode = SpriteDrawMode.Simple;
                __instance.hoverSquare.transform.rotation = Quaternion.identity;
                __instance.hoverSquare.transform.localScale = visual.transform.localScale;
                __instance.hoverSquare.flipX = false;
                __instance.hoverSquare.enabled = true;
            }
        }

        [HarmonyPatch(typeof(InvButton), nameof(InvButton.UpdateGraphic)), HarmonyPostfix]
        private static void WornSlotIcon(InvButton __instance)
        {
            if (__instance == null || __instance.itemImg == null || Registration.DroneBodySprite == null) return;
            var item = __instance.GetItem();
            if (item == null || item.id != DroneCatalog.Id) return;
            __instance.itemImg.sprite = Registration.DroneBodySprite;
            __instance.itemImg.rectTransform.sizeDelta = PlayerCamera.ImageSizeDelta(
                Registration.DroneBodySprite.texture, 3f, __instance.maxImageSize);
        }

        [HarmonyPatch(typeof(PlayerCamera), "HandleStartDragging"), HarmonyPostfix]
        private static void DragIcon(PlayerCamera __instance)
        {
            if (__instance == null || __instance.dragItem == null || __instance.dragItem.id != DroneCatalog.Id
                || __instance.dragImage == null || Registration.DroneBodySprite == null)
                return;
            __instance.dragImage.sprite = Registration.DroneBodySprite;
            __instance.dragImage.rectTransform.sizeDelta = PlayerCamera.ImageSizeDelta(
                Registration.DroneBodySprite.texture, 5f, 128f);
        }
    }
}
