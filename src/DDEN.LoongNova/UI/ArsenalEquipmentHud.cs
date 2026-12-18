using DDEN.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace DDEN.LoongNova
{
    public sealed class ArsenalEquipmentHud : MonoBehaviour
    {
        private struct BadgeEntry
        {
            internal int IconKind; // 0 = Belt, 1 = Exo, 2 = Off-hand Shield
            internal float EnergyFraction;
            internal bool CardLoaded;
            internal bool ActiveHighlight;
            internal float DurabilityOrNeg;
        }

        private RectTransform _topRoot, _weaponRoot, _badgeRoot;
        private CannonVectorGraphic _topGraphic, _weaponGraphic, _badgeGraphic;
        private readonly Vector2[] _poly8 = new Vector2[8];
        private readonly BadgeEntry[] _badges = new BadgeEntry[4];

        internal void HideAll()
        {
            if (_topRoot != null) _topRoot.gameObject.SetActive(false);
            if (_weaponRoot != null) _weaponRoot.gameObject.SetActive(false);
            if (_badgeRoot != null) _badgeRoot.gameObject.SetActive(false);
        }

        internal void Draw(PlayerCamera camera, ChargeHud chargeHud)
        {
            if (camera != PlayerCamera.main || camera.mainCanvas == null || camera.body == null || !camera.body.conscious
                || !TacticalGogglesOverlay.IsLocalScanDisplayAllowed(camera))
            {
                HideAll();
                return;
            }

            bool gogglesActive = TacticalGogglesPatches.Active(camera);
            if (!CannonHudRules.SpecialHudAllowed(CannonHudConfig.RequireTacticalGoggles, gogglesActive))
            {
                HideAll();
                return;
            }

            if (_topRoot == null && !Create(camera)) return;

            var body = camera.body;
            float scale = CannonHudConfig.HudScale;

            DrawTopGoggles(body, gogglesActive, scale);

            bool cannonBottom = chargeHud != null && chargeHud.IsBottomVisible;
            bool weaponVisible = false;
            float activeWidth = cannonBottom ? chargeHud.BottomWidth : 0f;

            Item mainHeld = body.HoldingItem(body.handSlot) ? body.GetItem(body.handSlot) : null;
            bool gunMenuOpen = camera.gunMenu != null && camera.gunMenu.activeInHierarchy;

            bool scorchSelected = !cannonBottom && CannonHudConfig.ShowScorchHud && gunMenuOpen
                && mainHeld != null && mainHeld.id == Registration.GunId;
            Item shieldHandItem = FindActiveShieldItem(body, mainHeld, out bool shieldOffHandCoexist);
            bool mainShieldSelected = !cannonBottom && !scorchSelected && CannonHudConfig.ShowShieldHud
                && shieldHandItem != null;

            int badgeCount = 0;
            if (CannonHudConfig.ShowBeltHud)
            {
                var belt = GravityBelt.Worn(body);
                if (belt != null)
                {
                    bool beltKnown = !Mp.IsRunning || Mp.IsServer || belt.Known;
                    _badges[badgeCount++] = new BadgeEntry
                    {
                        IconKind = 0,
                        EnergyFraction = beltKnown ? belt.State.ChargeFraction : 0f,
                        CardLoaded = beltKnown && belt.State.Cell.Loaded,
                        ActiveHighlight = beltKnown && belt.WingsOpen,
                        DurabilityOrNeg = -1f
                    };
                }
            }

            if (CannonHudConfig.ShowExoHud)
            {
                var exo = PoweredExoskeleton.Worn(body);
                if (exo != null)
                {
                    bool exoKnown = !Mp.IsRunning || Mp.IsServer || exo.Known;
                    _badges[badgeCount++] = new BadgeEntry
                    {
                        IconKind = 1,
                        EnergyFraction = exoKnown ? exo.State.Cell.Energy / EnergyState.Capacity : 0f,
                        CardLoaded = exoKnown && exo.State.Cell.Loaded,
                        ActiveHighlight = exoKnown && exo.Assisting(body),
                        DurabilityOrNeg = exo.Item != null ? exo.Item.condition : 1f
                    };
                }
            }

            if (CannonHudConfig.ShowDroneHud)
            {
                var drone = CompanionDrone.Worn(body);
                if (drone != null)
                {
                    bool droneKnown = !Mp.IsRunning || Mp.IsServer || drone.Known;
                    _badges[badgeCount++] = new BadgeEntry
                    {
                        IconKind = 3,
                        EnergyFraction = droneKnown ? (float)(drone.State.Energy / EnergyState.Capacity) : 0f,
                        CardLoaded = droneKnown && drone.State.Loaded,
                        ActiveHighlight = droneKnown && drone.State.IsDeployedActive,
                        DurabilityOrNeg = -1f
                    };
                }
            }

            if (CannonHudConfig.ShowShieldHud && shieldOffHandCoexist && (cannonBottom || scorchSelected) && shieldHandItem != null)
            {
                var device = MicroSpaceCrate.For(shieldHandItem);
                bool shieldKnown = !Mp.IsRunning || Mp.IsServer || device.Known;
                _badges[badgeCount++] = new BadgeEntry
                {
                    IconKind = 2,
                    EnergyFraction = shieldKnown ? (float)(device.State.Energy / EnergyState.Capacity) : 0f,
                    CardLoaded = shieldKnown && device.State.Cell.Loaded,
                    ActiveHighlight = shieldKnown && ShieldResources.Powered(shieldHandItem),
                    DurabilityOrNeg = shieldHandItem.condition
                };
            }

            if (scorchSelected)
            {
                weaponVisible = true;
                activeWidth = CannonHudRules.ScorchWidth * scale;
                DrawScorchD1(DragonGun.For(mainHeld), scale);
            }
            else if (mainShieldSelected)
            {
                weaponVisible = true;
                activeWidth = CannonHudRules.ShieldWidth * scale;
                DrawShieldMain(shieldHandItem, scale);
            }
            else
            {
                _weaponRoot.gameObject.SetActive(false);
            }

            bool hasBottomWeapon = cannonBottom || weaponVisible;
            float weaponY = (hasBottomWeapon && badgeCount > 0 && CannonHudConfig.BadgeLayout == EquipmentBadgeLayout.BottomRow)
                ? 84f * scale
                : 56f * scale;

            if (cannonBottom) chargeHud.SetBottomCenterY(weaponY);
            if (weaponVisible) _weaponRoot.anchoredPosition = new Vector2(0f, weaponY);

            DrawBadges(badgeCount, hasBottomWeapon, activeWidth, weaponY, scale);
        }

        private bool Create(PlayerCamera camera)
        {
            Transform canvas = camera.mainCanvas.transform;
            _topRoot = CreateLayerRoot("LoongNova goggles hud", canvas, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), out _topGraphic);
            _weaponRoot = CreateLayerRoot("LoongNova weapon battery hud", canvas, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), out _weaponGraphic);
            _badgeRoot = CreateLayerRoot("LoongNova equipment badges", canvas, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), out _badgeGraphic);
            HideAll();
            return true;
        }

        private static RectTransform CreateLayerRoot(string name, Transform canvas, Vector2 anchor, Vector2 pivot, out CannonVectorGraphic graphic)
        {
            var rootObj = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            rootObj.GetComponent<LayoutElement>().ignoreLayout = true;
            CannonVectorGraphic.ApplyClickThrough(rootObj);
            var root = rootObj.GetComponent<RectTransform>();
            root.SetParent(canvas, false);
            root.anchorMin = root.anchorMax = anchor;
            root.pivot = pivot;

            var vecObj = new GameObject("Vector", typeof(RectTransform), typeof(CanvasRenderer), typeof(CannonVectorGraphic));
            vecObj.layer = 0;
            var vecRect = vecObj.GetComponent<RectTransform>();
            vecRect.SetParent(root, false);
            vecRect.anchorMin = Vector2.zero;
            vecRect.anchorMax = Vector2.one;
            vecRect.offsetMin = Vector2.zero;
            vecRect.offsetMax = Vector2.zero;
            graphic = vecObj.GetComponent<CannonVectorGraphic>();
            graphic.raycastTarget = false;
            return root;
        }

        private void DrawTopGoggles(Body body, bool gogglesActive, float scale)
        {
            var head = body.LimbByName("Head");
            var gogglesItem = head != null && !head.dismembered ? body.GetWearableBySlotID("eyes", head) : null;
            if (!CannonHudConfig.ShowGogglesHud || gogglesItem == null || gogglesItem.id != Registration.TacticalGogglesId)
            {
                _topRoot.gameObject.SetActive(false);
                return;
            }

            var device = MicroSpaceCrate.For(gogglesItem);
            bool known = !Mp.IsRunning || Mp.IsServer || device.Known;
            bool loaded = known && device.State.Cell.Loaded;
            float energy = known ? (float)device.State.Energy : 0f;
            float frac = loaded ? Mathf.Clamp01(energy / EnergyState.Capacity) : 0f;
            bool low = loaded && frac <= 0.201f && energy > 0f;
            float pulse = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6.5f)) : 1f;

            _topRoot.sizeDelta = new Vector2(CannonHudRules.GogglesWidth, CannonHudRules.GogglesHeight);
            _topRoot.localScale = Vector3.one * scale;
            _topRoot.anchoredPosition = new Vector2(0f, -20f * scale);
            _topRoot.gameObject.SetActive(true);
            _topGraphic.Clear();

            float w = CannonHudRules.GogglesWidth;
            float h = CannonHudRules.GogglesHeight;
            float hw = w * 0.5f;
            Vector2 center = new Vector2(0f, -h * 0.5f);

            Color col = CannonVectorGraphic.ToColor(CannonHudRules.BatteryColor(frac, loaded), pulse);
            Color border = loaded ? col : new Color(0.94f, 0.27f, 0.27f, 0.90f);

            _topGraphic.ChamferPoints(center, w, h, 4.5f, _poly8);
            _topGraphic.PolygonFill(_poly8, new Color(0.031f, 0.051f, 0.078f, 0.93f));
            _topGraphic.PolygonOutline(_poly8, 1.15f, border, dashed: !loaded, dash: 4f, gap: 2.5f);

            Vector2 iconCenter = new Vector2(-hw + 15f, center.y);
            if (CannonHudConfig.GogglesIconStyle == GogglesScanIconStyle.ScanBracket)
            {
                _topGraphic.DrawScanBracketIcon(iconCenter, 6.8f, col, gogglesActive, Time.unscaledTime);
            }
            else
            {
                _topGraphic.DrawRadarSweepIcon(iconCenter, 7.0f, col, gogglesActive, Time.unscaledTime);
            }

            _topGraphic.Line(new Vector2(-hw + 29f, center.y - 7f), new Vector2(-hw + 29f, center.y + 7f), 1.0f, new Color(0.14f, 0.20f, 0.29f, 0.95f));

            const int cells = 10;
            const float gap = 2f;
            float bx = -hw + 35f;
            float bw = hw - 7f - bx;
            float sw = (bw - gap * (cells - 1)) / cells;
            for (int i = 0; i < cells; i++)
            {
                float sx = bx + i * (sw + gap) + sw * 0.5f;
                float ratio = loaded ? CannonHudRules.CellFillRatio(energy, EnergyState.Capacity, i, cells) : 0f;
                _topGraphic.Rect(new Vector2(sx, center.y), sw, 8f, new Color(0.095f, 0.135f, 0.195f, 0.9f));
                if (ratio > 0.005f)
                {
                    float fw = sw * ratio;
                    float fx = sx - sw * 0.5f + fw * 0.5f;
                    _topGraphic.Rect(new Vector2(fx, center.y), fw, 8f, col);
                }
            }

            _topGraphic.Finish();
        }

        private void DrawScorchD1(DragonGun gun, float scale)
        {
            float w = CannonHudRules.ScorchWidth;
            float h = CannonHudRules.ScorchHeight;
            float hw = w * 0.5f;

            _weaponRoot.sizeDelta = new Vector2(w, h);
            _weaponRoot.localScale = Vector3.one * scale;
            _weaponRoot.gameObject.SetActive(true);
            _weaponGraphic.Clear();

            bool known = !Mp.IsRunning || Mp.IsServer || gun.Known;
            bool loaded = known && gun.State.Loaded;
            float energy = known ? gun.State.Energy : 0f;
            float frac = loaded ? Mathf.Clamp01(energy / EnergyState.Capacity) : 0f;
            bool safe = gun.Gun != null && gun.Gun.safe;
            bool low = loaded && !safe && frac <= 0.201f && energy > 0f;
            float pulse = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6.5f)) : 1f;
            float dur = gun.Item != null ? Mathf.Clamp01(gun.Item.condition) : 1f;

            Color col = CannonVectorGraphic.ToColor(CannonHudRules.BatteryColor(frac, loaded, safe), pulse);
            _weaponGraphic.ChamferPoints(Vector2.zero, w, h, 7f, _poly8);
            _weaponGraphic.PolygonFill(_poly8, new Color(0.035f, 0.055f, 0.086f, 0.93f));
            _weaponGraphic.PolygonOutline(_poly8, 1.3f, col, dashed: !loaded, dash: 4f, gap: 2.5f);

            Vector2 slotCenter = new Vector2(-hw + 30f, 0f);
            _weaponGraphic.ChamferPoints(slotCenter, 38f, 38f, 4.5f, _poly8);
            _weaponGraphic.PolygonFill(_poly8, new Color(col.r, col.g, col.b, loaded ? 0.11f : 0.03f));
            _weaponGraphic.PolygonOutline(_poly8, 1.15f, col, dashed: !loaded, dash: 3.5f, gap: 2.2f);
            _weaponGraphic.DrawCardChipGlyph(slotCenter, 1.08f, col, loaded);

            float gx = -hw + 58f;
            float gw = hw - 14f - gx;
            float gy = 1f;
            float gh = 19f;
            _weaponGraphic.Rect(new Vector2(gx + gw * 0.5f, gy), gw + 5f, gh + 5f, new Color(0.020f, 0.035f, 0.055f, 0.95f));
            _weaponGraphic.RectOutline(new Vector2(gx + gw * 0.5f, gy), gw + 5f, gh + 5f, 1.0f, new Color(0.16f, 0.22f, 0.30f, 0.9f));

            const int cells = 10;
            const float gap = 2.8f;
            float cw = (gw - gap * (cells - 1)) / cells;
            for (int i = 0; i < cells; i++)
            {
                float cx = gx + i * (cw + gap) + cw * 0.5f;
                float ratio = loaded ? CannonHudRules.CellFillRatio(energy, EnergyState.Capacity, i, cells) : 0f;
                _weaponGraphic.Rect(new Vector2(cx, gy), cw, gh, new Color(0.08f, 0.12f, 0.17f, 0.92f));
                if (ratio > 0.005f)
                {
                    float fw = cw * ratio;
                    float fx = cx - cw * 0.5f + fw * 0.5f;
                    _weaponGraphic.Rect(new Vector2(fx, gy), fw, gh, col);
                }
            }

            // Bottom 2px durability hairline
            float durY = gy - gh * 0.5f - 6.5f;
            _weaponGraphic.Rect(new Vector2(gx + gw * 0.5f, durY), gw, 2.2f, new Color(0.12f, 0.16f, 0.22f, 0.9f));
            if (dur > 0.005f)
            {
                float dw = gw * dur;
                Color durCol = dur <= 0.25f ? new Color(0.97f, 0.44f, 0.44f, 0.95f) : new Color(0.58f, 0.64f, 0.72f, 0.90f);
                _weaponGraphic.Rect(new Vector2(gx + dw * 0.5f, durY), dw, 2.2f, durCol);
            }

            // Top status dot + 4 quartile ticks
            Color dotCol = safe ? new Color(0.96f, 0.62f, 0.04f, 0.95f)
                : (loaded && energy >= EnergyState.ShotCost ? new Color(0.29f, 0.87f, 0.50f, 0.95f) : new Color(0.94f, 0.27f, 0.27f, 0.95f));
            _weaponGraphic.CircleFill(new Vector2(gx + 3.5f, gy + gh * 0.5f + 7f), 2.5f, dotCol, 8);
            for (int q = 0; q < 4; q++)
            {
                float qx = gx + gw - (3 - q) * 14f - 5f;
                bool lit = loaded && energy >= (q + 1) * 250f;
                _weaponGraphic.Rect(new Vector2(qx, gy + gh * 0.5f + 7f), 10f, 3.5f, lit ? col : new Color(0.16f, 0.22f, 0.30f, 0.8f));
            }

            _weaponGraphic.Finish();
        }

        private void DrawShieldMain(Item shieldItem, float scale)
        {
            float w = CannonHudRules.ShieldWidth;
            float h = CannonHudRules.ShieldHeight;
            float hw = w * 0.5f;

            _weaponRoot.sizeDelta = new Vector2(w, h);
            _weaponRoot.localScale = Vector3.one * scale;
            _weaponRoot.gameObject.SetActive(true);
            _weaponGraphic.Clear();

            var device = MicroSpaceCrate.For(shieldItem);
            bool known = !Mp.IsRunning || Mp.IsServer || device.Known;
            bool loaded = known && device.State.Cell.Loaded;
            float energy = known ? (float)device.State.Energy : 0f;
            float frac = loaded ? Mathf.Clamp01(energy / EnergyState.Capacity) : 0f;
            bool powered = known && ShieldResources.Powered(shieldItem);
            bool low = loaded && frac <= 0.201f && energy > 0f;
            float pulse = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6.5f)) : 1f;
            float dur = Mathf.Clamp01(shieldItem.condition);

            Color frameCol = powered
                ? new Color(0.98f, 0.75f, 0.14f, pulse)
                : new Color(0.39f, 0.45f, 0.55f, 0.90f);
            Color barCol = CannonVectorGraphic.ToColor(CannonHudRules.BatteryColor(frac, loaded), pulse);

            _weaponGraphic.ChamferPoints(Vector2.zero, w, h, 6.5f, _poly8);
            _weaponGraphic.PolygonFill(_poly8, new Color(0.035f, 0.055f, 0.086f, 0.93f));
            _weaponGraphic.PolygonOutline(_poly8, powered ? 1.5f : 1.1f, frameCol, dashed: !powered, dash: 4f, gap: 2.5f);

            Vector2 iconCenter = new Vector2(-hw + 26f, 0f);
            _weaponGraphic.DrawShieldGlyph(iconCenter, 10.5f, frameCol, powered);

            float gx = -hw + 52f;
            float gw = hw - 14f - gx;
            float gy = 2f;
            float gh = 16f;
            const int cells = 10;
            const float gap = 2.4f;
            float cw = (gw - gap * (cells - 1)) / cells;
            for (int i = 0; i < cells; i++)
            {
                float cx = gx + i * (cw + gap) + cw * 0.5f;
                float ratio = loaded ? CannonHudRules.CellFillRatio(energy, EnergyState.Capacity, i, cells) : 0f;
                _weaponGraphic.Rect(new Vector2(cx, gy), cw, gh, new Color(0.08f, 0.12f, 0.17f, 0.92f));
                if (ratio > 0.005f)
                {
                    float fw = cw * ratio;
                    float fx = cx - cw * 0.5f + fw * 0.5f;
                    _weaponGraphic.Rect(new Vector2(fx, gy), fw, gh, barCol);
                }
            }

            // Bottom 2px physical durability hairline
            float durY = gy - gh * 0.5f - 6.5f;
            _weaponGraphic.Rect(new Vector2(gx + gw * 0.5f, durY), gw, 2.2f, new Color(0.12f, 0.16f, 0.22f, 0.9f));
            if (dur > 0.005f)
            {
                float dw = gw * dur;
                Color durCol = dur <= 0.25f ? new Color(0.97f, 0.44f, 0.44f, 0.95f) : new Color(0.80f, 0.84f, 0.88f, 0.92f);
                _weaponGraphic.Rect(new Vector2(gx + dw * 0.5f, durY), dw, 2.2f, durCol);
            }

            _weaponGraphic.Finish();
        }

        private void DrawBadges(int count, bool hasBottomWeapon, float weaponScaledWidth, float weaponCenterY, float scale)
        {
            if (count <= 0)
            {
                _badgeRoot.gameObject.SetActive(false);
                return;
            }

            float size = CannonHudRules.BadgeSize;
            _badgeRoot.sizeDelta = new Vector2(10f, 10f);
            _badgeRoot.localScale = Vector3.one * scale;
            _badgeRoot.anchoredPosition = Vector2.zero;
            _badgeRoot.gameObject.SetActive(true);
            _badgeGraphic.Clear();

            float unscaledHalfWeapon = scale > 0.01f ? (weaponScaledWidth / scale) * 0.5f : 0f;
            float unscaledWeaponY = scale > 0.01f ? weaponCenterY / scale : weaponCenterY;

            if (CannonHudConfig.BadgeLayout == EquipmentBadgeLayout.WeaponFlanks && hasBottomWeapon)
            {
                int leftIdx = 0, rightIdx = 0;
                for (int i = 0; i < count; i++)
                {
                    bool onLeft = (i & 1) == 0;
                    float x = onLeft
                        ? -(unscaledHalfWeapon + 28f + leftIdx++ * 46f)
                        : (unscaledHalfWeapon + 28f + rightIdx++ * 46f);
                    DrawSingleBadge(_badges[i], new Vector2(x, unscaledWeaponY), size);
                }
            }
            else
            {
                const float step = 46f;
                float rowY = hasBottomWeapon ? 26f : 44f;
                float startX = -((count - 1) * step) * 0.5f;
                for (int i = 0; i < count; i++)
                {
                    DrawSingleBadge(_badges[i], new Vector2(startX + i * step, rowY), size);
                }
            }

            _badgeGraphic.Finish();
        }

        private void DrawSingleBadge(in BadgeEntry entry, Vector2 center, float size)
        {
            bool low = entry.CardLoaded && entry.EnergyFraction <= 0.201f && entry.EnergyFraction > 0f;
            float pulse = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6.5f)) : 1f;
            _badgeGraphic.DrawIconRingBadge(center, size, entry.IconKind, entry.EnergyFraction, entry.CardLoaded, entry.ActiveHighlight, entry.DurabilityOrNeg, pulse, _poly8);
        }

        private static Item FindActiveShieldItem(Body body, Item mainHeld, out bool offHandCoexist)
        {
            offHandCoexist = false;
            if (body == null || body.slots == null) return null;

            if (body.handSlot == 0 && mainHeld != null && mainHeld.id == Registration.ShieldId && BlastShield.Aiming(body, 0))
                return mainHeld;

            if (body.slots.Length > 1 && BlastShield.Aiming(body, 1))
            {
                Item offItem = body.GetItem(1);
                if (offItem != null && offItem.id == Registration.ShieldId)
                {
                    offHandCoexist = mainHeld != null && mainHeld.id != Registration.ShieldId;
                    return offItem;
                }
            }

            return null;
        }

        private void OnDisable() => HideAll();

        private void OnDestroy()
        {
            if (_topRoot != null) Destroy(_topRoot.gameObject);
            if (_weaponRoot != null) Destroy(_weaponRoot.gameObject);
            if (_badgeRoot != null) Destroy(_badgeRoot.gameObject);
        }
    }
}
