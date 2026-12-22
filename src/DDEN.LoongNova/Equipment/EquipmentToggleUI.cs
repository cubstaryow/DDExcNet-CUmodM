using System.Collections.Generic;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DDEN.LoongNova
{
    internal static class EquipmentToggles
    {
        internal static bool SupportsToggle(Item item) =>
            item != null && (item.id == Registration.TacticalGogglesId || item.id == Registration.BeltId || item.id == DroneCatalog.Id);

        internal static bool TryReadMode(Item item, out bool known, out int stage, out int stageCount)
        {
            known = false;
            stage = 0;
            stageCount = 0;
            if (item == null) return false;
            if (item.id == Registration.TacticalGogglesId)
            {
                var box = MicroSpaceCrate.For(item);
                known = !Mp.IsRunning || Mp.IsServer || box.Known;
                stage = (int)box.State.ScanMode;
                stageCount = 4;
                return true;
            }
            if (item.id == Registration.BeltId)
            {
                var belt = GravityBelt.For(item);
                known = !Mp.IsRunning || Mp.IsServer || belt.Known;
                stage = belt.State.SlowFallEnabled ? 0 : 1;
                stageCount = 2;
                return true;
            }
            if (item.id == DroneCatalog.Id)
            {
                var drone = CompanionDrone.For(item);
                known = !Mp.IsRunning || Mp.IsServer || drone.Known;
                stage = DronePowerState.CycleIndex(drone.State.Mode);
                stageCount = 5;
                return true;
            }
            return false;
        }

        internal static bool TryToggle(Item item, Body body)
        {
            if (item == null || body == null || !body.conscious) return false;
            if (item.id == Registration.TacticalGogglesId)
            {
                MicroSpaceCrate.For(item).Request("cycle-mode", body);
                return true;
            }
            if (item.id == Registration.BeltId)
            {
                GravityBelt.For(item).Request("toggle-slowfall", body);
                return true;
            }
            if (item.id == DroneCatalog.Id)
            {
                CompanionDrone.For(item).Request("cycle-mode", body);
                return true;
            }
            return false;
        }
    }

    internal sealed class EquipmentToggleBadge : MonoBehaviour
    {
        private static Texture2D _backdropTex, _iconTex, _pipTex;
        private static Sprite _backdropSprite, _iconSprite, _pipSprite;
        private Item _item;
        private Image _backdrop, _icon;
        private Image[] _pips;
        private int _lastVisual = -1;

        internal static void Attach(GameObject slotObject, Item item)
        {
            if (slotObject == null || !EquipmentToggles.SupportsToggle(item)) return;
            EnsureSprites();
            int expectedPips = item.id == DroneCatalog.Id ? 4 : (item.id == Registration.TacticalGogglesId ? 3 : 2);
            var existing = slotObject.transform.Find("LoongNovaToggle");
            EquipmentToggleBadge badge;
            if (existing != null)
            {
                badge = existing.GetComponent<EquipmentToggleBadge>();
                if (badge != null && badge._pips != null && badge._pips.Length == expectedPips)
                {
                    badge._item = item;
                    badge.Refresh(force: true);
                    return;
                }
                Object.Destroy(existing.gameObject);
            }

            var obj = new GameObject("LoongNovaToggle", typeof(RectTransform), typeof(Image), typeof(Button), typeof(EquipmentToggleBadge));
            obj.layer = slotObject.layer;
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(slotObject.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-2f, -2f);
            rect.sizeDelta = new Vector2(34f, 34f);

            var backdrop = obj.GetComponent<Image>();
            backdrop.sprite = _backdropSprite;
            backdrop.color = new Color(0.08f, 0.11f, 0.15f, 0.90f);
            backdrop.raycastTarget = true;

            var iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObj.layer = slotObject.layer;
            var iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.SetParent(rect, false);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = new Vector2(0f, 4f);
            iconRect.sizeDelta = new Vector2(16f, 16f);
            var icon = iconObj.GetComponent<Image>();
            icon.sprite = _iconSprite;
            icon.raycastTarget = false;

            var pips = new Image[expectedPips];
            float pipW = expectedPips >= 4 ? 5f : (expectedPips == 3 ? 7f : 10f);
            float pipGap = expectedPips >= 4 ? 1.5f : (expectedPips == 3 ? 2f : 3f);
            float totalW = expectedPips * pipW + (expectedPips - 1) * pipGap;
            float startX = -totalW * 0.5f + pipW * 0.5f;
            for (int i = 0; i < expectedPips; i++)
            {
                var pipObj = new GameObject("Pip" + i, typeof(RectTransform), typeof(Image));
                pipObj.layer = slotObject.layer;
                var pipRect = pipObj.GetComponent<RectTransform>();
                pipRect.SetParent(rect, false);
                pipRect.anchorMin = pipRect.anchorMax = new Vector2(0.5f, 0.5f);
                pipRect.pivot = new Vector2(0.5f, 0.5f);
                pipRect.anchoredPosition = new Vector2(startX + i * (pipW + pipGap), -10.5f);
                pipRect.sizeDelta = new Vector2(pipW, 3f);
                var pip = pipObj.GetComponent<Image>();
                pip.sprite = _pipSprite;
                pip.raycastTarget = false;
                pips[i] = pip;
            }

            badge = obj.GetComponent<EquipmentToggleBadge>();
            badge._item = item;
            badge._backdrop = backdrop;
            badge._icon = icon;
            badge._pips = pips;
            badge.Refresh(force: true);

            var button = obj.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(badge.OnClick);
        }

        private void OnClick()
        {
            var cam = PlayerCamera.main;
            if (cam == null || cam.body == null) return;
            if (EquipmentToggles.TryToggle(_item, cam.body))
            {
                cam.PlayUISound(PlayerCamera.UISoundType.MiniClick);
                Refresh(force: true);
            }
        }

        private void LateUpdate() => Refresh(force: false);

        private void Refresh(bool force)
        {
            if (_backdrop == null || _icon == null || _pips == null) return;
            if (!EquipmentToggles.TryReadMode(_item, out bool known, out int stage, out int stageCount))
            {
                Destroy(gameObject);
                return;
            }
            int visual = known ? (stageCount << 4) | (stage + 1) : 0;
            if (!force && visual == _lastVisual) return;
            _lastVisual = visual;

            Color dimPip = new Color(0.24f, 0.28f, 0.34f, 0.75f);
            if (!known)
            {
                _backdrop.color = new Color(0.10f, 0.10f, 0.12f, 0.75f);
                _icon.color = new Color(0.42f, 0.44f, 0.48f, 0.55f);
                for (int i = 0; i < _pips.Length; i++) _pips[i].color = dimPip;
                return;
            }

            int litCount = stageCount == 5
                ? 4 - stage
                : (stageCount == 4 ? 3 - stage : stageCount - stage);

            Color litColor;
            if (stage == 0)
            {
                _backdrop.color = new Color(0.06f, 0.15f, 0.14f, 0.92f);
                litColor = new Color(0.30f, 0.91f, 0.69f, 1f);
                _icon.color = litColor;
            }
            else if (stageCount == 5 && stage == 2)
            {
                _backdrop.color = new Color(0.18f, 0.08f, 0.07f, 0.92f);
                litColor = new Color(1.00f, 0.46f, 0.36f, 1f);
                _icon.color = litColor;
            }
            else if ((stageCount == 5 && stage == 3) || (stageCount == 4 && stage == 2))
            {
                _backdrop.color = new Color(0.07f, 0.13f, 0.18f, 0.92f);
                litColor = new Color(0.48f, 0.86f, 1.00f, 1f);
                _icon.color = litColor;
            }
            else if (litCount > 0)
            {
                _backdrop.color = new Color(0.15f, 0.13f, 0.07f, 0.92f);
                litColor = new Color(1.00f, 0.82f, 0.40f, 1f);
                _icon.color = litColor;
            }
            else
            {
                _backdrop.color = new Color(0.11f, 0.12f, 0.15f, 0.88f);
                litColor = dimPip;
                _icon.color = new Color(0.54f, 0.57f, 0.63f, 0.85f);
            }

            for (int i = 0; i < _pips.Length; i++)
                _pips[i].color = i < litCount ? litColor : dimPip;
        }

        private static void EnsureSprites()
        {
            if (_backdropSprite == null)
            {
                _backdropTex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var pixels = new Color32[16 * 16];
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    bool corner = (x == 0 || x == 15) && (y == 0 || y == 15);
                    bool border = x == 0 || x == 15 || y == 0 || y == 15;
                    pixels[y * 16 + x] = corner ? new Color32(0, 0, 0, 0)
                        : border ? new Color32(180, 200, 220, 140)
                        : new Color32(255, 255, 255, 255);
                }
                _backdropTex.SetPixels32(pixels);
                _backdropTex.Apply();
                _backdropSprite = Sprite.Create(_backdropTex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }
            if (_iconSprite == null)
            {
                _iconTex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var pixels = new Color32[16 * 16];
                const float cx = 7.5f, cy = 7.5f;
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool ring = dist >= 4.1f && dist <= 6.2f && !(y > 9 && Mathf.Abs(dx) < 2.1f);
                    bool stem = Mathf.Abs(dx) <= 1.0f && y >= 7 && y <= 14;
                    pixels[y * 16 + x] = ring || stem ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
                _iconTex.SetPixels32(pixels);
                _iconTex.Apply();
                _iconSprite = Sprite.Create(_iconTex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }
            if (_pipSprite == null)
            {
                _pipTex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var white = new Color32(255, 255, 255, 255);
                _pipTex.SetPixels32(new[] { white, white, white, white });
                _pipTex.Apply();
                _pipSprite = Sprite.Create(_pipTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            }
        }

        internal static void Dispose()
        {
            if (_backdropSprite != null) Object.Destroy(_backdropSprite);
            if (_iconSprite != null) Object.Destroy(_iconSprite);
            if (_pipSprite != null) Object.Destroy(_pipSprite);
            if (_backdropTex != null) Object.Destroy(_backdropTex);
            if (_iconTex != null) Object.Destroy(_iconTex);
            if (_pipTex != null) Object.Destroy(_pipTex);
            _backdropSprite = _iconSprite = _pipSprite = null;
            _backdropTex = _iconTex = _pipTex = null;
        }
    }

    [HarmonyPatch]
    internal static class EquipmentTogglePatches
    {
        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.UpdateWearables)), HarmonyPostfix]
        private static void AttachWearableToggles(PlayerCamera __instance)
        {
            if (__instance == null || __instance.unwearButtons == null) return;
            for (int i = 0; i < __instance.unwearButtons.Count; i++)
            {
                var slot = __instance.unwearButtons[i];
                if (slot == null) continue;
                var button = slot.GetComponent<InvButton>();
                var item = button != null ? button.GetItem() : null;
                if (EquipmentToggles.SupportsToggle(item))
                {
                    EquipmentToggleBadge.Attach(slot, item);
                }
                else
                {
                    var stale = slot.transform.Find("LoongNovaToggle");
                    if (stale != null) Object.Destroy(stale.gameObject);
                }
            }
        }

        [HarmonyPatch(typeof(PlayerCamera), "HandleWhileDragging"), HarmonyPostfix]
        private static void MiddleClickHoverToggle(PlayerCamera __instance, List<RaycastResult> uiCasts)
        {
            if (!Input.GetMouseButtonDown(2) || __instance == null || __instance.body == null || !__instance.body.conscious
                || PauseHandler.paused || uiCasts == null
                || (__instance.itemCustomizer != null && __instance.itemCustomizer.activeSelf)
                || (ConsoleScript.instance != null && ConsoleScript.instance.active))
                return;
            for (int i = 0; i < uiCasts.Count; i++)
            {
                var obj = uiCasts[i].gameObject;
                if (obj == null || !obj.TryGetComponent<InvButton>(out var button) || !button.Overlaps(uiCasts)) continue;
                var item = button.GetItem();
                if (!EquipmentToggles.SupportsToggle(item)) return;
                if (EquipmentToggles.TryToggle(item, __instance.body))
                    __instance.PlayUISound(PlayerCamera.UISoundType.MiniClick);
                return;
            }
        }
    }
}
