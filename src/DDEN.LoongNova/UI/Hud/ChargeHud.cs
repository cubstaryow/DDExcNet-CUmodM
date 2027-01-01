using HarmonyLib;
using DDEN.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DDEN.LoongNova
{
    [HarmonyPatch(typeof(PlayerCamera), "HandleGunMenu")]
    internal static class ChargeHudPatch
    {
        private static void Postfix(PlayerCamera __instance)
        {
            var held = __instance.body != null ? __instance.body.GetItem(__instance.body.handSlot) : null;
            var hud = __instance.GetComponent<ChargeHud>();
            if (held != null && held.id == Registration.ChargeGunId)
            {
                if (__instance == PlayerCamera.main && __instance.GetComponent<CannonRackControls>() == null)
                    __instance.gameObject.AddComponent<CannonRackControls>();
                if (hud == null) hud = __instance.gameObject.AddComponent<ChargeHud>();
                hud.Draw(__instance, DragonGun.For(held));
            }
            else if (hud != null)
            {
                hud.Hide();
            }

            if (__instance == PlayerCamera.main)
            {
                var equipHud = __instance.GetComponent<ArsenalEquipmentHud>();
                if (equipHud == null) equipHud = __instance.gameObject.AddComponent<ArsenalEquipmentHud>();
                equipHud.Draw(__instance, hud);
            }
        }
    }

    public sealed class ChargeHud : MonoBehaviour
    {
        private RectTransform _root, _reticleRoot;
        private CannonVectorGraphic _panelGraphic, _reticleGraphic;
        private Image _ammoIcon, _reserveIcon;
        private readonly Vector2[] _poly8 = new Vector2[8];
        private readonly Vector2[] _hex6 = new Vector2[6];

        internal bool IsBottomVisible { get; private set; }
        internal float BottomWidth { get; private set; }
        internal float BottomHeight { get; private set; }

        internal void Hide()
        {
            IsBottomVisible = false;
            BottomWidth = 0f;
            BottomHeight = 0f;
            if (_root != null) _root.gameObject.SetActive(false);
            if (_reticleRoot != null) _reticleRoot.gameObject.SetActive(false);
        }

        internal void SetBottomCenterY(float centerY)
        {
            if (_root != null) _root.anchoredPosition = new Vector2(0f, centerY);
        }

        internal void Draw(PlayerCamera camera, DragonGun gun)
        {
            bool gogglesActive = TacticalGogglesPatches.Active(camera);
            if (camera != PlayerCamera.main || camera.gunMenu == null || !camera.gunMenu.activeInHierarchy
                || camera.body == null || !camera.body.conscious
                || !CannonHudConfig.ShowCannonHud
                || !CannonHudRules.SpecialHudAllowed(CannonHudConfig.RequireTacticalGoggles, gogglesActive)
                || DdenHub.AnyPanelVisible || PauseHandler.paused || camera.radialOpen
                || (camera.woundView != null && camera.woundView.activeSelf)
                || (camera.tradeMenu != null && camera.tradeMenu.activeSelf)
                || (camera.craftingPanel != null && camera.craftingPanel.activeSelf))
            {
                Hide();
                return;
            }
            if (_root == null && !Create(camera)) return;

            bool known = !Mp.IsRunning || Mp.IsServer || gun.Known;
            string chamberId = known && gun.Ammo.Loaded ? gun.Ammo.Id : string.Empty;
            string reserveId = known && gun.Ammo.MagazineLoaded ? gun.Ammo.MagazineId : string.Empty;
            CannonGlyphKind chamberGlyph = CannonHudRules.GlyphOf(chamberId);
            CannonGlyphKind reserveGlyph = CannonHudRules.GlyphOf(reserveId);

            float alpha = gun.Ammo.Chambered ? 1f : 0.35f;
            Sprite unknownChamberSprite = known && gun.Ammo.Loaded && chamberGlyph == CannonGlyphKind.Unknown
                ? Registration.RoundSprite(gun.Ammo.Id) : null;
            Sprite unknownReserveSprite = known && gun.Ammo.MagazineLoaded && reserveGlyph == CannonGlyphKind.Unknown
                ? Registration.RoundSprite(reserveId) : null;

            float fraction = gun.ChargeVisible ? gun.ChargeProgress : 0f;
            float seconds = fraction * (float)ChargeCycle.Maximum;
            bool scales = !string.IsNullOrEmpty(chamberId) && CannonHudRules.ScalesWithCharge(chamberId);
            bool ready = known && gun.Ammo.Ready;

            CannonHudStyle style = CannonHudConfig.Style;
            if (style == CannonHudStyle.ReticleArc)
            {
                IsBottomVisible = false;
                BottomWidth = 0f;
                BottomHeight = 0f;
                if (_root != null) _root.gameObject.SetActive(false);
                if (_ammoIcon != null) _ammoIcon.enabled = false;
                if (_reserveIcon != null) _reserveIcon.enabled = false;
                DrawReticleMode(camera, gun, chamberId, chamberGlyph, reserveGlyph, alpha, fraction, seconds, scales, ready);
                return;
            }

            if (_reticleRoot != null) _reticleRoot.gameObject.SetActive(false);
            Position(style);
            _root.gameObject.SetActive(true);
            _panelGraphic.Clear();

            if (style == CannonHudStyle.HexCore)
            {
                DrawHexCore(_panelGraphic, chamberId, chamberGlyph, reserveGlyph, alpha, fraction, seconds, scales, ready,
                    unknownChamberSprite, unknownReserveSprite);
            }
            else
            {
                DrawRailGauge(_panelGraphic, chamberId, chamberGlyph, reserveGlyph, alpha, fraction, seconds, scales, ready,
                    unknownChamberSprite, unknownReserveSprite);
            }
            _panelGraphic.Finish();
        }

        private bool Create(PlayerCamera camera)
        {
            if (camera.gunBindText == null || camera.gunBindText.Length < 3 || camera.gunBindText[2] == null || camera.mainCanvas == null) return false;
            var obj = new GameObject("LoongNova cannon instrument", typeof(RectTransform), typeof(LayoutElement));
            obj.GetComponent<LayoutElement>().ignoreLayout = true;
            CannonVectorGraphic.ApplyClickThrough(obj);
            _root = obj.GetComponent<RectTransform>();
            _root.SetParent(camera.mainCanvas.transform, false);
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0f);
            _root.pivot = new Vector2(0.5f, 0.5f);

            var panelObj = new GameObject("Vector HUD", typeof(RectTransform), typeof(CanvasRenderer), typeof(CannonVectorGraphic));
            panelObj.layer = 0;
            var panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.SetParent(_root, false);
            panelRect.anchorMin = Vector2.zero; panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero; panelRect.offsetMax = Vector2.zero;
            _panelGraphic = panelObj.GetComponent<CannonVectorGraphic>();
            _panelGraphic.raycastTarget = false;

            _ammoIcon = CreateSpriteSlot("Chamber sprite", _root);
            _reserveIcon = CreateSpriteSlot("Reserve sprite", _root);

            var retObj = new GameObject("LoongNova cannon reticle", typeof(RectTransform), typeof(CanvasRenderer), typeof(CannonVectorGraphic));
            CannonVectorGraphic.ApplyClickThrough(retObj);
            _reticleRoot = retObj.GetComponent<RectTransform>();
            _reticleRoot.SetParent(camera.mainCanvas.transform, false);
            _reticleRoot.anchorMin = _reticleRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _reticleRoot.pivot = new Vector2(0.5f, 0.5f);
            _reticleRoot.sizeDelta = new Vector2(200f, 130f);
            _reticleGraphic = retObj.GetComponent<CannonVectorGraphic>();
            _reticleGraphic.raycastTarget = false;
            _reticleRoot.gameObject.SetActive(false);
            return true;
        }

        private static Image CreateSpriteSlot(string name, RectTransform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            obj.layer = 0;
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            var img = obj.GetComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        private void Position(CannonHudStyle style)
        {
            float width = style == CannonHudStyle.HexCore ? CannonHudRules.HexWidth : CannonHudRules.RailWidth;
            float height = style == CannonHudStyle.HexCore ? CannonHudRules.HexHeight : CannonHudRules.RailHeight;
            float scale = CannonHudConfig.HudScale;
            IsBottomVisible = true;
            BottomWidth = width * scale;
            BottomHeight = height * scale;
            _root.sizeDelta = new Vector2(width, height);
            _root.localScale = Vector3.one * scale;
            _root.anchoredPosition = new Vector2(0f, 56f * scale);
        }

        private void DrawRailGauge(
            CannonVectorGraphic g,
            string chamberId,
            CannonGlyphKind chamberGlyph,
            CannonGlyphKind reserveGlyph,
            float chamberAlpha,
            float fraction,
            float seconds,
            bool scales,
            bool ready,
            Sprite unknownChamberSprite,
            Sprite unknownReserveSprite)
        {
            float w = _root.sizeDelta.x;
            float h = _root.sizeDelta.y;
            float effSec = ready ? seconds : 0f;
            bool full = ready && effSec >= 2.98f;
            bool canFire = ready && effSec >= (float)ChargeCycle.Minimum;
            float pulse = full ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 7f)) : 1f;

            Color chCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(chamberGlyph));
            Color resCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(reserveGlyph));
            Color cCol = CannonVectorGraphic.ToColor(CannonHudRules.ChargeColor(effSec, scales, chamberGlyph), pulse);
            Color outerCol = full ? new Color(1f, 0.30f, 0.31f, pulse) : (canFire ? cCol : new Color(0.28f, 0.33f, 0.41f, 0.9f));

            g.ChamferPoints(Vector2.zero, w, h, 9f, _poly8);
            g.PolygonFill(_poly8, new Color(0.043f, 0.063f, 0.086f, 0.93f));
            g.PolygonOutline(_poly8, full ? 2.0f : 1.3f, outerCol);

            // Corner tactical brackets
            float hw = w * 0.5f, hh = h * 0.5f;
            g.Polyline(new[] { new Vector2(-hw, hh - 18f), new Vector2(-hw, hh - 9f), new Vector2(-hw + 9f, hh), new Vector2(-hw + 20f, hh) }, 2.1f, chCol);
            g.Polyline(new[] { new Vector2(hw - 20f, hh), new Vector2(hw - 9f, hh), new Vector2(hw, hh - 9f), new Vector2(hw, hh - 18f) }, 2.1f, cCol);

            // Primary Chamber Slot (left)
            var chamberPos = new Vector2(-hw + 30f, 0f);
            g.ChamferPoints(chamberPos, 44f, 48f, 5.5f, _poly8);
            g.PolygonFill(_poly8, new Color(chCol.r, chCol.g, chCol.b, ready ? 0.13f : 0.03f));
            g.PolygonOutline(_poly8, 1.5f, new Color(chCol.r, chCol.g, chCol.b, chamberAlpha), chamberGlyph == CannonGlyphKind.Spent, 4.5f, 2.2f);

            // Feed arrow between reserve & chamber
            float resAlpha = reserveGlyph == CannonGlyphKind.Empty ? 0.42f : 0.88f;
            g.Line(new Vector2(-hw + 54f, 0f), new Vector2(-hw + 62f, 0f), 1.4f, new Color(resCol.r, resCol.g, resCol.b, resAlpha));
            g.Polyline(new[] { new Vector2(-hw + 57f, 3.2f), new Vector2(-hw + 54f, 0f), new Vector2(-hw + 57f, -3.2f) }, 1.4f, new Color(resCol.r, resCol.g, resCol.b, resAlpha));

            // Secondary Reserve Slot
            var reservePos = new Vector2(-hw + 79f, 0f);
            g.ChamferPoints(reservePos, 30f, 36f, 4f, _poly8);
            g.PolygonFill(_poly8, new Color(resCol.r, resCol.g, resCol.b, 0.08f * resAlpha));
            g.PolygonOutline(_poly8, 1.2f, new Color(resCol.r, resCol.g, resCol.b, resAlpha), reserveGlyph == CannonGlyphKind.Empty, 2.8f, 2f);

            if (unknownChamberSprite != null)
            {
                ConfigureFallbackSprite(_ammoIcon, unknownChamberSprite, chamberPos, chamberAlpha, 34f);
            }
            else
            {
                if (_ammoIcon != null) _ammoIcon.enabled = false;
                g.AmmoGlyph(chamberGlyph, chamberPos, 13.5f, chCol, chamberAlpha);
            }

            if (unknownReserveSprite != null)
            {
                ConfigureFallbackSprite(_reserveIcon, unknownReserveSprite, reservePos, resAlpha, 23f);
            }
            else
            {
                if (_reserveIcon != null) _reserveIcon.enabled = false;
                g.AmmoGlyph(reserveGlyph, reservePos, 8.8f, resCol, resAlpha);
            }

            // Segmented Charge Rail (right)
            float gx = -hw + 104f;
            float gw = hw - 14f - gx;
            float gy = -2f;
            float gh = 20f;
            g.Rect(new Vector2(gx + gw * 0.5f, gy), gw + 6f, gh + 6f, new Color(0.025f, 0.043f, 0.063f, 0.95f));
            g.RectOutline(new Vector2(gx + gw * 0.5f, gy), gw + 6f, gh + 6f, 1.1f, new Color(0.20f, 0.25f, 0.33f, 0.9f));

            const float gap = 2.6f;
            int segs = CannonHudRules.SegmentCount;
            float sw = (gw - gap * (segs - 1)) / segs;
            for (int i = 0; i < segs; i++)
            {
                float sx = gx + i * (sw + gap) + sw * 0.5f;
                float midSec = CannonHudRules.SegmentMidSeconds(i, segs);
                bool lit = ready && CannonHudRules.SegmentLit(i, segs, effSec);
                Color segCol = CannonVectorGraphic.ToColor(CannonHudRules.ChargeColor(midSec, scales, chamberGlyph));
                float segH = gh * CannonHudRules.SegmentHeightRatio(i, segs, scales);
                Color fill = lit
                    ? new Color(segCol.r, segCol.g, segCol.b, (full ? 0.96f : 0.88f) * pulse)
                    : new Color(0.12f, 0.16f, 0.23f, 0.60f);
                g.Rect(new Vector2(sx, gy), sw, segH, fill);
            }

            // Threshold ticks (0.7s min fire, 1.0s commit)
            float xMin = gx + ((float)ChargeCycle.Minimum / (float)ChargeCycle.Maximum) * gw;
            float xCom = gx + ((float)ChargeCycle.Commit / (float)ChargeCycle.Maximum) * gw;
            g.Line(new Vector2(xMin, gy - gh * 0.5f - 5f), new Vector2(xMin, gy + gh * 0.5f + 5f), 1.6f, new Color(0.29f, 0.87f, 0.50f, 0.95f));
            g.Line(new Vector2(xCom, gy - gh * 0.5f - 5f), new Vector2(xCom, gy + gh * 0.5f + 5f), 1.6f,
                scales ? new Color(0.98f, 0.80f, 0.08f, 0.95f) : new Color(0.28f, 0.33f, 0.41f, 0.7f));

            // Live charge cursor triangle below bar
            if (effSec > 0.01f)
            {
                float curX = gx + Mathf.Clamp01(effSec / (float)ChargeCycle.Maximum) * gw;
                g.Triangle(new Vector2(curX, gy - gh * 0.5f - 3f), new Vector2(curX - 4.5f, gy - gh * 0.5f - 10f), new Vector2(curX + 4.5f, gy - gh * 0.5f - 10f), cCol);
            }

            // Top pure-vector multiplier pips
            CannonHudRules.MultiplierPips(chamberId, effSec, out int litPips, out int totalPips);
            for (int p = 0; p < totalPips; p++)
            {
                float px = gx + gw - (totalPips - 1 - p) * 12f - 5f;
                float py = gy + gh * 0.5f + 11f;
                bool active = p < litPips;
                Color pipCol = active ? cCol : new Color(0.22f, 0.27f, 0.34f, 0.75f);
                g.Rect(new Vector2(px, py), 8.5f, 5f, pipCol);
            }
        }

        private void DrawHexCore(
            CannonVectorGraphic g,
            string chamberId,
            CannonGlyphKind chamberGlyph,
            CannonGlyphKind reserveGlyph,
            float chamberAlpha,
            float fraction,
            float seconds,
            bool scales,
            bool ready,
            Sprite unknownChamberSprite,
            Sprite unknownReserveSprite)
        {
            float w = _root.sizeDelta.x;
            float effSec = ready ? seconds : 0f;
            bool full = ready && effSec >= 2.98f;
            bool canFire = ready && effSec >= (float)ChargeCycle.Minimum;
            float pulse = full ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 7f)) : 1f;

            Color chCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(chamberGlyph));
            Color resCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(reserveGlyph));
            Color cCol = CannonVectorGraphic.ToColor(CannonHudRules.ChargeColor(effSec, scales, chamberGlyph), pulse);

            float maxWing = Mathf.Max(84f, w * 0.5f - 46f);
            float wLen = Mathf.Clamp01(effSec / (float)ChargeCycle.Maximum) * maxWing;
            float minLen = ((float)ChargeCycle.Minimum / (float)ChargeCycle.Maximum) * maxWing;
            float comLen = ((float)ChargeCycle.Commit / (float)ChargeCycle.Maximum) * maxWing;
            float boostFrac = CannonHudRules.BoostWingFraction(effSec, scales);
            float boostLen = boostFrac * (maxWing - comLen);

            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * 38f;
                var track = new[]
                {
                    new Vector2(sx, 10f),
                    new Vector2(sx + side * maxWing, 4f),
                    new Vector2(sx + side * (maxWing + 10f), 0f),
                    new Vector2(sx + side * maxWing, -4f),
                    new Vector2(sx, -10f)
                };
                g.PolygonFill(track, new Color(0.043f, 0.071f, 0.106f, 0.90f));
                g.PolygonOutline(track, 1.15f, new Color(0.20f, 0.25f, 0.33f, 0.9f));

                if (effSec > 0.02f)
                {
                    var active = new[]
                    {
                        new Vector2(sx, 7.8f),
                        new Vector2(sx + side * wLen, 3.1f),
                        new Vector2(sx + side * (wLen + 7.5f), 0f),
                        new Vector2(sx + side * wLen, -3.1f),
                        new Vector2(sx, -7.8f)
                    };
                    g.PolygonFill(active, new Color(cCol.r, cCol.g, cCol.b, 0.76f * pulse));
                    g.PolygonOutline(active, 1.25f, cCol);
                }

                if (boostFrac > 0.01f)
                {
                    float bx0 = sx + side * comLen;
                    float bx1 = bx0 + side * boostLen;
                    g.Line(new Vector2(bx0, 15.5f), new Vector2(bx1, 11.2f), 2.2f, cCol);
                    g.Line(new Vector2(bx0, -15.5f), new Vector2(bx1, -11.2f), 2.2f, cCol);
                }

                // Threshold markers
                g.Line(new Vector2(sx + side * minLen, -13.5f), new Vector2(sx + side * minLen, 13.5f), 1.7f, new Color(0.29f, 0.87f, 0.50f, 0.95f));
                g.Line(new Vector2(sx + side * comLen, -13.5f), new Vector2(sx + side * comLen, 13.5f), 1.7f,
                    scales ? new Color(0.98f, 0.80f, 0.08f, 0.95f) : new Color(0.28f, 0.33f, 0.41f, 0.7f));
            }

            if (full)
            {
                g.HexPoints(Vector2.zero, 37f, _hex6);
                g.PolygonOutline(_hex6, 1.7f, new Color(1f, 0.30f, 0.31f, pulse), true, 5f, 3f);
            }

            // Center Primary Hex Core
            g.HexPoints(Vector2.zero, 31f, _hex6);
            g.PolygonFill(_hex6, new Color(0.035f, 0.059f, 0.090f, 0.96f));
            g.PolygonOutline(_hex6, 2.0f, new Color(chCol.r, chCol.g, chCol.b, chamberAlpha), chamberGlyph == CannonGlyphKind.Spent, 5.5f, 2.8f);

            g.HexPoints(Vector2.zero, 25f, _hex6);
            g.PolygonFill(_hex6, new Color(chCol.r, chCol.g, chCol.b, ready ? 0.14f : 0.03f));
            g.PolygonOutline(_hex6, 1.15f, canFire ? cCol : new Color(0.20f, 0.25f, 0.33f, 0.85f));

            if (unknownChamberSprite != null)
            {
                ConfigureFallbackSprite(_ammoIcon, unknownChamberSprite, Vector2.zero, chamberAlpha, 32f);
            }
            else
            {
                if (_ammoIcon != null) _ammoIcon.enabled = false;
                g.AmmoGlyph(chamberGlyph, Vector2.zero, 13f, chCol, chamberAlpha);
            }

            // Top-right Satellite Reserve Hex
            float resAlpha = reserveGlyph == CannonGlyphKind.Empty ? 0.45f : 0.92f;
            var resCenter = new Vector2(34f, 24f);
            g.HexPoints(resCenter, 15.5f, _hex6);
            g.PolygonFill(_hex6, new Color(0.035f, 0.059f, 0.090f, 0.96f));
            g.PolygonOutline(_hex6, 1.4f, new Color(resCol.r, resCol.g, resCol.b, resAlpha), reserveGlyph == CannonGlyphKind.Empty, 3f, 2f);

            if (unknownReserveSprite != null)
            {
                ConfigureFallbackSprite(_reserveIcon, unknownReserveSprite, resCenter, resAlpha, 18f);
            }
            else
            {
                if (_reserveIcon != null) _reserveIcon.enabled = false;
                g.AmmoGlyph(reserveGlyph, resCenter, 7.2f, resCol, resAlpha);
            }
        }

        private void DrawReticleMode(
            PlayerCamera camera,
            DragonGun gun,
            string chamberId,
            CannonGlyphKind chamberGlyph,
            CannonGlyphKind reserveGlyph,
            float chamberAlpha,
            float fraction,
            float seconds,
            bool scales,
            bool ready)
        {
            if (_reticleRoot == null || camera.mainCanvas == null || camera.radialOpen || camera.woundView.activeSelf || camera.tradeMenu.activeSelf
                || (EventSystem.current != null && UIUtil.IsPointerOverUIElement()))
            {
                if (_reticleRoot != null) _reticleRoot.gameObject.SetActive(false);
                return;
            }

            Camera uiCam = camera.mainCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : camera.mainCanvas.worldCamera;
            var canvasRect = camera.mainCanvas.transform as RectTransform;
            if (canvasRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Input.mousePosition, uiCam, out Vector2 localPos))
            {
                _reticleRoot.gameObject.SetActive(false);
                return;
            }

            _reticleRoot.anchoredPosition = localPos;
            _reticleRoot.localScale = Vector3.one * CannonHudConfig.HudScale;
            _reticleRoot.gameObject.SetActive(true);
            _reticleGraphic.Clear();

            float effSec = ready ? seconds : 0f;
            bool charging = gun.ChargeVisible && ready && effSec > 0.01f;
            bool full = ready && effSec >= 2.98f;
            bool canFire = ready && effSec >= (float)ChargeCycle.Minimum;
            float pulse = full ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 7f)) : 1f;
            float hudAlpha = charging || !ready ? 0.96f : 0.62f;

            Color chCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(chamberGlyph));
            Color resCol = CannonVectorGraphic.ToColor(CannonHudRules.RoundColor(reserveGlyph));
            Color cCol = CannonVectorGraphic.ToColor(CannonHudRules.ChargeColor(effSec, scales, chamberGlyph), pulse * hudAlpha);

            // Compact converging 4-way reticle brackets (r=34)
            float spread = CannonHudRules.ReticleSpread(effSec / (float)ChargeCycle.Maximum);
            _reticleGraphic.CircleFill(Vector2.zero, 2.0f, canFire ? cCol : new Color(0.58f, 0.64f, 0.72f, hudAlpha), 10);
            _reticleGraphic.Polyline(new[] { new Vector2(-spread - 6.5f, 4f), new Vector2(-spread, 0f), new Vector2(-spread - 6.5f, -4f) }, 1.4f, cCol);
            _reticleGraphic.Polyline(new[] { new Vector2(spread + 6.5f, 4f), new Vector2(spread, 0f), new Vector2(spread + 6.5f, -4f) }, 1.4f, cCol);
            _reticleGraphic.Line(new Vector2(0f, spread + 6.5f), new Vector2(0f, spread), 1.3f, cCol);
            _reticleGraphic.Line(new Vector2(0f, -spread), new Vector2(0f, -spread - 6.5f), 1.3f, cCol);

            // Compact symmetric arcs (r=34)
            float radius = CannonHudRules.ReticleRadius;
            Color trackBg = new Color(0.12f, 0.16f, 0.23f, 0.72f * hudAlpha);
            _reticleGraphic.Arc(Vector2.zero, radius, 128f, 232f, 3.8f, trackBg, 16);
            _reticleGraphic.Arc(Vector2.zero, radius, 52f, -52f, 3.8f, trackBg, 16);

            float span = (Mathf.Clamp01(effSec / (float)ChargeCycle.Maximum)) * 104f;
            if (effSec > 0.02f)
            {
                _reticleGraphic.Arc(Vector2.zero, radius, 232f - span, 232f, 3.8f, cCol, 16);
                _reticleGraphic.Arc(Vector2.zero, radius, -52f, -52f + span, 3.8f, cCol, 16);
            }

            // Threshold radial notches (0.7s min fire, 1.0s commit)
            float minFrac = (float)ChargeCycle.Minimum / (float)ChargeCycle.Maximum;
            float comFrac = (float)ChargeCycle.Commit / (float)ChargeCycle.Maximum;
            DrawArcTick(_reticleGraphic, radius, 232f - minFrac * 104f, new Color(0.29f, 0.87f, 0.50f, hudAlpha));
            DrawArcTick(_reticleGraphic, radius, -52f + minFrac * 104f, new Color(0.29f, 0.87f, 0.50f, hudAlpha));
            Color comCol = scales ? new Color(0.98f, 0.80f, 0.08f, hudAlpha) : new Color(0.28f, 0.33f, 0.41f, hudAlpha * 0.8f);
            DrawArcTick(_reticleGraphic, radius, 232f - comFrac * 104f, comCol);
            DrawArcTick(_reticleGraphic, radius, -52f + comFrac * 104f, comCol);

            if (full)
            {
                _reticleGraphic.CircleOutline(Vector2.zero, radius + 6.5f, 1.1f, new Color(1f, 0.30f, 0.31f, pulse), 22, dashed: true);
            }

            // Compact dual-cartridge indicator closely tucked right of the arcs
            var stemA = new Vector2(radius + 4f, 0f);
            var stemB = new Vector2(radius + 11f, 0f);
            _reticleGraphic.Line(stemA, stemB, 1f, new Color(0.28f, 0.33f, 0.41f, hudAlpha));

            var chLeft = new Vector2(radius + 12f, 8f);
            _reticleGraphic.CartridgeSilhouette(chLeft, 26f, 11f, chCol, chamberAlpha * hudAlpha,
                chamberGlyph == CannonGlyphKind.Spent || chamberGlyph == CannonGlyphKind.Empty, ready);
            _reticleGraphic.AmmoGlyph(chamberGlyph, chLeft + new Vector2(10f, 0f), 4.6f, chCol, chamberAlpha * hudAlpha);

            float resAlpha = (reserveGlyph == CannonGlyphKind.Empty ? 0.42f : 0.86f) * hudAlpha;
            var resLeft = new Vector2(radius + 12f, -8.5f);
            _reticleGraphic.CartridgeSilhouette(resLeft, 20f, 9f, resCol, resAlpha,
                reserveGlyph == CannonGlyphKind.Empty, reserveGlyph != CannonGlyphKind.Empty);
            _reticleGraphic.AmmoGlyph(reserveGlyph, resLeft + new Vector2(8f, 0f), 3.6f, resCol, resAlpha);

            _reticleGraphic.Finish();
        }

        private static void DrawArcTick(CannonVectorGraphic g, float radius, float deg, Color col)
        {
            Vector2 inner = CannonVectorGraphic.PointOnCircle(Vector2.zero, radius - 4.5f, deg);
            Vector2 outer = CannonVectorGraphic.PointOnCircle(Vector2.zero, radius + 4.5f, deg);
            g.Line(inner, outer, 1.4f, col);
        }

        private static void ConfigureFallbackSprite(Image image, Sprite sprite, Vector2 center, float alpha, float maxSize)
        {
            if (image == null) return;
            image.sprite = sprite;
            image.enabled = true;
            image.color = new Color(1f, 1f, 1f, alpha);
            image.rectTransform.anchoredPosition = center;
            Vector2 scaled = (Vector2)sprite.bounds.size * 52f;
            float cap = Mathf.Max(scaled.x, scaled.y);
            image.rectTransform.sizeDelta = cap > maxSize && cap > 0.01f ? scaled * (maxSize / cap) : scaled;
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
            if (_reticleRoot != null) Destroy(_reticleRoot.gameObject);
        }
    }
}
