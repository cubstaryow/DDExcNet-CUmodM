using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CUCharacterLib
{
    /// <summary>
    /// Character-select integration. The vanilla selection index stays a template species (0..2);
    /// the library tracks the selected custom character separately. A compact native-styled button
    /// on the right opens a library-owned character gallery (portrait card grid + detail panel).
    /// </summary>
    internal static class CharacterMenu
    {
        internal static string SelectedId;

        private static readonly Color PanelBg = new Color(0.035f, 0.065f, 0.09f, 0.97f);
        private static readonly Color DetailBg = new Color(0.05f, 0.085f, 0.115f, 0.97f);
        private static readonly Color PanelBorder = new Color(0.22f, 0.5f, 0.62f, 0.95f);
        private static readonly Color CardBorder = new Color(0.2f, 0.42f, 0.52f, 0.9f);
        private static readonly Color CardBorderSelected = new Color(1f, 0.82f, 0.35f, 1f);
        private static readonly Color CardBg = new Color(0.055f, 0.1f, 0.14f, 0.98f);
        private static readonly Color TextMain = new Color(0.92f, 0.97f, 1f, 1f);
        private static readonly Color TextDim = new Color(0.62f, 0.75f, 0.82f, 1f);
        private static readonly Color Accent = new Color(1f, 0.82f, 0.35f, 1f);

        private static PreRunScript _menu;
        private static Transform _charSelect;

        private static GameObject _entryObject;
        private static TextMeshProUGUI _entryLabel;

        private static GameObject _galleryObject;
        private static RectTransform _gridContent;
        private static TextMeshProUGUI _detailName;
        private static TextMeshProUGUI _detailStats;
        private static TextMeshProUGUI _detailDescription;
        private static TextMeshProUGUI _detailQuirks;
        private static TextMeshProUGUI _emptyLabel;
        private static CharacterGalleryHotkeys _hotkeys;

        private sealed class CardView
        {
            public CharacterDefinition Definition;
            public Image Border;
        }

        private static readonly List<CardView> Cards = new List<CardView>();
        private static int _cardsRegistryVersion = -1;
        private static bool _cardsChinese;
        private static RectTransform _detailContent;
        private static ScrollRect _detailScroll;
        private static CharacterDefinition _detailDefinition;
        private static bool _suppressVanillaClear;

        private static readonly MethodInfo UpdateCharacterTextMethod =
            AccessTools.Method(typeof(PreRunScript), "UpdateCharacterText");

        internal static bool TryGetSelected(out CharacterDefinition definition)
        {
            definition = null;
            if (string.IsNullOrEmpty(SelectedId)) return false;
            return CharacterRegistry.TryGet(SelectedId, out definition);
        }

        internal static void ResetForMenu()
        {
            SelectedId = null;
            CharacterSession.Clear();
            _menu = null;
            _charSelect = null;
            _entryObject = null;
            _entryLabel = null;
            _galleryObject = null;
            _gridContent = null;
            _detailName = null;
            _detailStats = null;
            _detailDescription = null;
            _detailQuirks = null;
            _emptyLabel = null;
            _hotkeys = null;
            _detailDefinition = null;
            Cards.Clear();
            _cardsRegistryVersion = -1;
            _detailContent = null;
            _detailScroll = null;
            _suppressVanillaClear = false;
        }

        internal static void OnMenuAwake(PreRunScript pr)
        {
            ResetForMenu();
            _menu = pr;
        }

        internal static void OnMenuStart(PreRunScript pr)
        {
            _menu = pr;

            if (CharacterRegistry.All.Count == 0)
            {
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] no custom characters registered; skipping selection UI.");
                return;
            }

            EnsureEntryButton(pr);
            RefreshEntryLabel();
            ApplySelectedText(pr);
        }

        internal static void OnUpdateCharacterText(PreRunScript pr)
        {
            ApplySelectedText(pr);
        }

        internal static void OnSelectCharacterPrefix(int chr)
        {
            if (_suppressVanillaClear) return;
            if (string.IsNullOrEmpty(SelectedId)) return;
            SelectedId = null;
            CharacterSession.Clear();
            RefreshUi();
            CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] vanilla character selected (#" + chr + "); custom selection cleared.");
        }

        internal static void Select(PreRunScript pr, CharacterDefinition definition)
        {
            if (pr == null || definition == null) return;
            if (!CharacterRegistry.TryGetTemplate(definition, out int template)) return;

            SelectedId = definition.Id;
            CharacterSession.LocalId = definition.Id;
            _menu = pr;
            _suppressVanillaClear = true;
            try
            {
                pr.SelectCharacter(template);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] SelectCharacter failed: " + ex.Message);
            }
            finally
            {
                _suppressVanillaClear = false;
            }

            // Together may block SelectCharacter (species lock); still refresh the preview text.
            try
            {
                UpdateCharacterTextMethod?.Invoke(pr, null);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] manual UpdateCharacterText failed: " + ex.Message);
            }

            RefreshUi();
            CharacterNetwork.NotifyLocalSelectionChanged(definition);
            CharacterLibPlugin.Log?.LogInfo(
                "[CUCharacterLib] selected custom character '" + definition.Id + "' (template #" + template + ").");
        }

        private static void ClearCustomSelection()
        {
            SelectedId = null;
            CharacterSession.Clear();
            _suppressVanillaClear = true;
            try
            {
                UpdateCharacterTextMethod?.Invoke(_menu, null);
            }
            catch
            {
                // ignore
            }
            finally
            {
                _suppressVanillaClear = false;
            }
            CharacterNetwork.NotifyLocalSelectionChanged(null);
            RefreshUi();
        }

        private static void ApplySelectedText(PreRunScript pr)
        {
            if (pr == null || !TryGetSelected(out var definition)) return;
            try
            {
                pr.charSelectName.text = definition.Name?.Resolve() ?? string.Empty;
                pr.charSelectNotes.text = definition.Description?.Resolve() ?? string.Empty;
                pr.charSelectQuirks.text = definition.Quirks?.Resolve() ?? string.Empty;
                var stats = definition.Stats ?? new CharacterStats();
                pr.charSelectStats.text = "[STR] " + stats.Strength + "\n[RES] " + stats.Resilience + "\n[INT] " + stats.Intelligence;
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] preview text override failed: " + ex.Message);
            }
        }

        // ---------------------------------------------------------------- entry button

        private static void EnsureEntryButton(PreRunScript pr)
        {
            if (_entryObject != null) return;
            if (CharacterLibPlugin.MenuShowPanel != null && !CharacterLibPlugin.MenuShowPanel.Value)
            {
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] custom character entry disabled by config.");
                return;
            }

            _charSelect = FindCharSelect(pr);
            if (_charSelect == null)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] char select root not found; custom character entry not added.");
                return;
            }

            try
            {
                float anchorX = Mathf.Clamp(CharacterLibPlugin.MenuPanelAnchorX != null ? CharacterLibPlugin.MenuPanelAnchorX.Value : 0.665f, 0.35f, 0.95f);
                float anchorY = Mathf.Clamp(CharacterLibPlugin.MenuPanelAnchorY != null ? CharacterLibPlugin.MenuPanelAnchorY.Value : 0.72f, 0.2f, 0.95f);

                var go = new GameObject("CUCharacterLib_Entry", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(_charSelect, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(anchorX, anchorY);
                rt.anchorMax = new Vector2(anchorX, anchorY);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(260f, 112f);
                rt.anchoredPosition = Vector2.zero;
                rt.localScale = Vector3.one;
                go.transform.SetAsLastSibling();

                var border = go.GetComponent<Image>();
                border.color = PanelBorder;
                border.raycastTarget = true;
                var inner = CreatePanelImage(go.transform, "Content", PanelBg, 2f);

                _entryLabel = CreateText(go.transform, "Label", pr, 19f, TextMain, TextAlignmentOptions.Center);
                Stretch(_entryLabel.rectTransform, 10f, 8f);
                _entryLabel.enableWordWrapping = false;

                var button = go.GetComponent<Button>();
                button.targetGraphic = border;
                button.transition = Selectable.Transition.None;
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(new UnityAction(OpenGallery));
                button.interactable = true;

                _entryObject = go;
                CharacterLibPlugin.Log?.LogInfo(
                    "[CUCharacterLib] gallery entry created at anchor (" + anchorX.ToString("0.###") + ", " + anchorY.ToString("0.###") + ").");
                DumpHierarchy(_charSelect, 2);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] creating gallery entry failed: " + ex);
                _entryObject = null;
                _entryLabel = null;
            }
        }

        private static void RefreshEntryLabel()
        {
            if (_entryLabel == null) return;
            bool zh = IsChinese();
            string title = zh ? "自定义角色" : "Custom character";
            if (TryGetSelected(out var definition))
            {
                string name = definition.ShortName != null ? definition.ShortName.Resolve() : string.Empty;
                if (string.IsNullOrEmpty(name) && definition.Name != null) name = definition.Name.Resolve();
                if (string.IsNullOrEmpty(name)) name = definition.Id;
                _entryLabel.text = "<size=17>" + title + "</size>\n<size=23><b>" + name + "</b></size>\n<size=15><color=#ffd24d>" +
                                   (zh ? "已选择 · 点击打开图鉴" : "Selected · open gallery") + "</color></size>";
            }
            else
            {
                _entryLabel.text = "<size=17>" + title + "</size>\n<size=20>" + (zh ? "打开角色图鉴" : "Open gallery") + "</size>\n<size=15><color=#9fb3c8>" +
                                   CharacterRegistry.All.Count + (zh ? " 个已注册" : " registered") + "</color></size>";
            }
        }

        // ---------------------------------------------------------------- gallery overlay

        private static void OpenGallery()
        {
            if (_menu == null) return;
            if (_galleryObject == null) BuildGallery();
            if (_galleryObject == null) return;

            int registryVersion = CharacterRegistry.Version;
            bool chinese = IsChinese();
            if (_cardsRegistryVersion != registryVersion || _cardsChinese != chinese)
            {
                RebuildCards();
                _cardsRegistryVersion = registryVersion;
                _cardsChinese = chinese;
            }
            _detailDefinition = TryGetSelected(out var selected)
                ? selected
                : (CharacterRegistry.All.Count > 0 ? CharacterRegistry.All[0] : null);
            RefreshGallery();
            _galleryObject.SetActive(true);
            _galleryObject.transform.SetAsLastSibling();
            CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] gallery opened (" + CharacterRegistry.All.Count + " character(s)).");
        }

        private static void CloseGallery()
        {
            if (_galleryObject != null) _galleryObject.SetActive(false);
            CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] gallery closed.");
        }

        private static void BuildGallery()
        {
            if (_charSelect == null) _charSelect = FindCharSelect(_menu);
            if (_charSelect == null) return;

            try
            {
                var overlay = new GameObject("CUCharacterLib_Gallery", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                overlay.transform.SetParent(_charSelect, false);
                var overlayRect = overlay.GetComponent<RectTransform>();
                overlayRect.anchorMin = Vector2.zero;
                overlayRect.anchorMax = Vector2.one;
                overlayRect.offsetMin = Vector2.zero;
                overlayRect.offsetMax = Vector2.zero;
                var canvas = overlay.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 5000;

                var backdropGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
                backdropGo.transform.SetParent(overlay.transform, false);
                var backdropRect = backdropGo.GetComponent<RectTransform>();
                backdropRect.anchorMin = Vector2.zero;
                backdropRect.anchorMax = Vector2.one;
                backdropRect.offsetMin = Vector2.zero;
                backdropRect.offsetMax = Vector2.zero;
                var backdropImage = backdropGo.GetComponent<Image>();
                backdropImage.color = new Color(0f, 0f, 0f, 0.62f);
                backdropImage.raycastTarget = true;
                var backdropButton = backdropGo.GetComponent<Button>();
                backdropButton.targetGraphic = backdropImage;
                backdropButton.transition = Selectable.Transition.None;
                backdropButton.onClick = new Button.ButtonClickedEvent();
                backdropButton.onClick.AddListener(new UnityAction(CloseGallery));

                var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
                panelGo.transform.SetParent(overlay.transform, false);
                var panelRect = panelGo.GetComponent<RectTransform>();
                panelRect.anchorMin = new Vector2(0.63f, 0.5f);
                panelRect.anchorMax = new Vector2(0.63f, 0.5f);
                panelRect.pivot = new Vector2(0.5f, 0.5f);
                panelRect.sizeDelta = new Vector2(1300f, 900f);
                panelRect.anchoredPosition = Vector2.zero;
                var panelBorder = panelGo.GetComponent<Image>();
                panelBorder.color = PanelBorder;
                panelBorder.raycastTarget = true;
                CreatePanelImage(panelGo.transform, "Fill", PanelBg, 3f);

                var title = CreateText(panelGo.transform, "Title", _menu, 34f, TextMain, TextAlignmentOptions.Left);
                title.rectTransform.anchorMin = new Vector2(0f, 1f);
                title.rectTransform.anchorMax = new Vector2(0f, 1f);
                title.rectTransform.pivot = new Vector2(0f, 1f);
                title.rectTransform.sizeDelta = new Vector2(520f, 50f);
                title.rectTransform.anchoredPosition = new Vector2(28f, -16f);
                title.text = "<b>" + (IsChinese() ? "角色图鉴" : "Character Gallery") + "</b>";
                title.enableWordWrapping = false;

                var closeButton = CreateButton(panelGo.transform, "Close", IsChinese() ? "关闭" : "Close", 150f, 46f, CloseGallery);
                var closeRect = closeButton.GetComponent<RectTransform>();
                closeRect.anchorMin = new Vector2(1f, 1f);
                closeRect.anchorMax = new Vector2(1f, 1f);
                closeRect.pivot = new Vector2(1f, 1f);
                closeRect.anchoredPosition = new Vector2(-24f, -14f);

                BuildGrid(panelGo.transform);
                BuildDetail(panelGo.transform);

                _hotkeys = overlay.AddComponent<CharacterGalleryHotkeys>();
                _hotkeys.CloseRequested = CloseGallery;

                _galleryObject = overlay;
                overlay.SetActive(false);
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] gallery UI built under '" + _charSelect.name + "'.");
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogError("[CUCharacterLib] building gallery failed: " + ex);
                _galleryObject = null;
            }
        }

        private static void BuildGrid(Transform panel)
        {
            var viewportGo = new GameObject("GridArea", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(panel, false);
            var viewportRect = viewportGo.GetComponent<RectTransform>();
            viewportRect.anchorMin = new Vector2(0f, 1f);
            viewportRect.anchorMax = new Vector2(0f, 1f);
            viewportRect.pivot = new Vector2(0f, 1f);
            viewportRect.sizeDelta = new Vector2(820f, 790f);
            viewportRect.anchoredPosition = new Vector2(24f, -84f);

            var viewportImage = viewportGo.GetComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0.01f);
            viewportImage.raycastTarget = true;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            _gridContent = contentGo.GetComponent<RectTransform>();
            _gridContent.anchorMin = new Vector2(0f, 1f);
            _gridContent.anchorMax = new Vector2(0f, 1f);
            _gridContent.pivot = new Vector2(0f, 1f);
            _gridContent.anchoredPosition = Vector2.zero;
            _gridContent.sizeDelta = new Vector2(820f, 790f);

            var scroll = viewportGo.GetComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = _gridContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.scrollSensitivity = 38f;

            _emptyLabel = CreateText(viewportGo.transform, "Empty", _menu, 26f, TextDim, TextAlignmentOptions.Center);
            _emptyLabel.rectTransform.anchorMin = Vector2.zero;
            _emptyLabel.rectTransform.anchorMax = Vector2.one;
            _emptyLabel.rectTransform.offsetMin = Vector2.zero;
            _emptyLabel.rectTransform.offsetMax = Vector2.zero;
            _emptyLabel.text = IsChinese() ? "还没有注册自定义角色" : "No custom characters registered";
            _emptyLabel.gameObject.SetActive(false);
        }

        private static void BuildDetail(Transform panel)
        {
            var detailGo = new GameObject("Detail", typeof(RectTransform), typeof(Image));
            detailGo.transform.SetParent(panel, false);
            var detailRect = detailGo.GetComponent<RectTransform>();
            detailRect.anchorMin = new Vector2(1f, 1f);
            detailRect.anchorMax = new Vector2(1f, 1f);
            detailRect.pivot = new Vector2(1f, 1f);
            detailRect.sizeDelta = new Vector2(400f, 790f);
            detailRect.anchoredPosition = new Vector2(-24f, -84f);
            var detailBg = detailGo.GetComponent<Image>();
            detailBg.color = DetailBg;
            detailBg.raycastTarget = true;

            _detailName = CreateText(detailGo.transform, "Name", _menu, 28f, TextMain, TextAlignmentOptions.TopLeft);
            _detailName.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailName.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailName.rectTransform.pivot = new Vector2(0f, 1f);
            _detailName.rectTransform.offsetMin = new Vector2(20f, 0f);
            _detailName.rectTransform.offsetMax = new Vector2(-20f, 0f);
            _detailName.rectTransform.sizeDelta = new Vector2(-40f, 86f);
            _detailName.rectTransform.anchoredPosition = new Vector2(0f, -16f);
            _detailName.text = string.Empty;

            _detailStats = CreateText(detailGo.transform, "Stats", _menu, 20f, Accent, TextAlignmentOptions.TopLeft);
            PlaceTop(_detailStats.rectTransform, -108f, 58f, 20f);
            _detailStats.text = string.Empty;
            _detailStats.enableWordWrapping = true;

            var scrollGo = new GameObject("DetailScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            scrollGo.transform.SetParent(detailGo.transform, false);
            var scrollRect = scrollGo.GetComponent<RectTransform>();
            scrollRect.anchorMin = Vector2.zero;
            scrollRect.anchorMax = Vector2.one;
            scrollRect.offsetMin = new Vector2(16f, 76f);
            scrollRect.offsetMax = new Vector2(-16f, -172f);
            var scrollImage = scrollGo.GetComponent<Image>();
            scrollImage.color = new Color(0f, 0f, 0f, 0.01f);
            scrollImage.raycastTarget = true;
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _detailContent = contentGo.GetComponent<RectTransform>();
            _detailContent.anchorMin = new Vector2(0f, 1f);
            _detailContent.anchorMax = new Vector2(1f, 1f);
            _detailContent.pivot = new Vector2(0.5f, 1f);
            _detailContent.anchoredPosition = Vector2.zero;
            _detailContent.sizeDelta = new Vector2(0f, 400f);
            _detailScroll = scrollGo.GetComponent<ScrollRect>();
            _detailScroll.viewport = scrollRect;
            _detailScroll.content = _detailContent;
            _detailScroll.horizontal = false;
            _detailScroll.vertical = true;
            _detailScroll.movementType = ScrollRect.MovementType.Clamped;
            _detailScroll.scrollSensitivity = 32f;
            _detailScroll.inertia = true;

            _detailDescription = CreateText(_detailContent, "Description", _menu, 18f, TextMain, TextAlignmentOptions.TopLeft);
            _detailDescription.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailDescription.rectTransform.anchorMax = new Vector2(0f, 1f);
            _detailDescription.rectTransform.pivot = new Vector2(0f, 1f);
            _detailDescription.rectTransform.sizeDelta = new Vector2(368f, 24f);
            _detailDescription.overflowMode = TextOverflowModes.Overflow;
            _detailDescription.text = string.Empty;

            _detailQuirks = CreateText(_detailContent, "Quirks", _menu, 17f, TextDim, TextAlignmentOptions.TopLeft);
            _detailQuirks.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailQuirks.rectTransform.anchorMax = new Vector2(0f, 1f);
            _detailQuirks.rectTransform.pivot = new Vector2(0f, 1f);
            _detailQuirks.rectTransform.sizeDelta = new Vector2(368f, 24f);
            _detailQuirks.overflowMode = TextOverflowModes.Overflow;
            _detailQuirks.text = string.Empty;

            var finish = CreateButton(detailGo.transform, "Finish", IsChinese() ? "完成" : "Done", 168f, 46f, CloseGallery);
            var finishRect = finish.GetComponent<RectTransform>();
            finishRect.anchorMin = new Vector2(0f, 0f);
            finishRect.anchorMax = new Vector2(0f, 0f);
            finishRect.pivot = new Vector2(0f, 0f);
            finishRect.anchoredPosition = new Vector2(20f, 20f);

            var vanilla = CreateButton(detailGo.transform, "Vanilla", IsChinese() ? "使用原版" : "Use vanilla", 168f, 46f, OnUseVanillaClicked);
            var vanillaRect = vanilla.GetComponent<RectTransform>();
            vanillaRect.anchorMin = new Vector2(1f, 0f);
            vanillaRect.anchorMax = new Vector2(1f, 0f);
            vanillaRect.pivot = new Vector2(1f, 0f);
            vanillaRect.anchoredPosition = new Vector2(-20f, 20f);
        }

        private static void RebuildCards()
        {
            if (_gridContent == null) return;
            for (int i = _gridContent.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_gridContent.GetChild(i).gameObject);
            }
            Cards.Clear();

            var all = CharacterRegistry.All;
            if (all.Count == 0)
            {
                _emptyLabel?.gameObject.SetActive(true);
                _gridContent.sizeDelta = new Vector2(820f, 790f);
                return;
            }
            _emptyLabel?.gameObject.SetActive(false);

            const int columns = 3;
            const float cellWidth = 260f;
            const float cardWidth = 236f;
            const float cardHeight = 330f;
            const float gapY = 20f;
            const float margin = 20f;
            int rows = (all.Count + columns - 1) / columns;
            float contentHeight = Mathf.Max(790f, margin + rows * (cardHeight + gapY) + 10f);
            _gridContent.sizeDelta = new Vector2(820f, contentHeight);

            for (int i = 0; i < all.Count; i++)
            {
                var definition = all[i];
                int row = i / columns;
                int col = i % columns;

                var cardGo = new GameObject("Card_" + definition.Id, typeof(RectTransform), typeof(Image), typeof(Button));
                cardGo.transform.SetParent(_gridContent, false);
                var cardRect = cardGo.GetComponent<RectTransform>();
                cardRect.anchorMin = new Vector2(0f, 1f);
                cardRect.anchorMax = new Vector2(0f, 1f);
                cardRect.pivot = new Vector2(0f, 1f);
                cardRect.sizeDelta = new Vector2(cardWidth, cardHeight);
                cardRect.anchoredPosition = new Vector2(margin + col * cellWidth, -(margin + row * (cardHeight + gapY)));

                var border = cardGo.GetComponent<Image>();
                border.color = CardBorder;
                border.raycastTarget = true;

                var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
                innerGo.transform.SetParent(cardGo.transform, false);
                var innerRect = innerGo.GetComponent<RectTransform>();
                Stretch(innerRect, 3f, 3f);
                var innerImage = innerGo.GetComponent<Image>();
                innerImage.color = CardBg;
                innerImage.raycastTarget = false;

                var portraitGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
                portraitGo.transform.SetParent(cardGo.transform, false);
                var portraitRect = portraitGo.GetComponent<RectTransform>();
                portraitRect.anchorMin = new Vector2(0.5f, 1f);
                portraitRect.anchorMax = new Vector2(0.5f, 1f);
                portraitRect.pivot = new Vector2(0.5f, 1f);
                portraitRect.sizeDelta = new Vector2(204f, 258f);
                portraitRect.anchoredPosition = new Vector2(0f, -12f);
                var portraitImage = portraitGo.GetComponent<Image>();
                portraitImage.sprite = GetPortraitSprite(definition);
                portraitImage.color = definition.Portrait != null ? Color.white : definition.Tint;
                portraitImage.preserveAspect = true;
                portraitImage.raycastTarget = false;

                var name = CreateText(cardGo.transform, "Name", _menu, 19f, TextMain, TextAlignmentOptions.Center);
                name.rectTransform.anchorMin = new Vector2(0f, 0f);
                name.rectTransform.anchorMax = new Vector2(1f, 0f);
                name.rectTransform.pivot = new Vector2(0.5f, 0f);
                name.rectTransform.sizeDelta = new Vector2(-16f, 46f);
                name.rectTransform.anchoredPosition = new Vector2(0f, 8f);
                string caption = definition.ShortName != null ? definition.ShortName.Resolve() : string.Empty;
                if (string.IsNullOrEmpty(caption) && definition.Name != null) caption = definition.Name.Resolve();
                if (string.IsNullOrEmpty(caption)) caption = definition.Id;
                name.text = caption;
                name.overflowMode = TextOverflowModes.Ellipsis;

                var button = cardGo.GetComponent<Button>();
                button.targetGraphic = border;
                button.transition = Selectable.Transition.None;
                button.onClick = new Button.ButtonClickedEvent();
                var captured = definition;
                button.onClick.AddListener(new UnityAction(() => OnCardClicked(captured)));

                Cards.Add(new CardView { Definition = definition, Border = border });
            }
        }

        private static void OnCardClicked(CharacterDefinition definition)
        {
            if (_menu == null || definition == null) return;
            _detailDefinition = definition;
            Select(_menu, definition);
            RefreshGallery();
        }

        private static void OnUseVanillaClicked()
        {
            ClearCustomSelection();
            CloseGallery();
        }

        private static void RefreshGallery()
        {
            var selected = SelectedId;
            foreach (var card in Cards)
            {
                if (card == null || card.Border == null) continue;
                card.Border.color = card.Definition.Id == selected ? CardBorderSelected : CardBorder;
            }

            var definition = _detailDefinition;
            if (definition == null && TryGetSelected(out var selectedDefinition)) definition = selectedDefinition;
            if (definition == null && CharacterRegistry.All.Count > 0) definition = CharacterRegistry.All[0];

            if (_detailName == null) return;
            if (definition == null)
            {
                _detailName.text = string.Empty;
                _detailStats.text = string.Empty;
                _detailDescription.text = string.Empty;
                _detailQuirks.text = string.Empty;
                LayoutDetailContent();
                return;
            }

            var stats = definition.Stats ?? new CharacterStats();
            _detailName.text = "<b>" + (definition.Name?.Resolve() ?? definition.Id) + "</b>";
            _detailStats.text = "STR " + stats.Strength + " (" + Mathf.RoundToInt(stats.StrengthGain * 100f) + "%)   RES " +
                                stats.Resilience + " (" + Mathf.RoundToInt(stats.ResilienceGain * 100f) + "%)   INT " +
                                stats.Intelligence + " (" + Mathf.RoundToInt(stats.IntelligenceGain * 100f) + "%)";
            _detailDescription.text = definition.Description?.Resolve() ?? string.Empty;
            _detailQuirks.text = definition.Quirks?.Resolve() ?? string.Empty;
            LayoutDetailContent();
        }

        private static void LayoutDetailContent()
        {
            if (_detailContent == null || _detailDescription == null || _detailQuirks == null) return;
            const float width = 368f;
            float descHeight = Mathf.Max(24f, _detailDescription.GetPreferredValues(_detailDescription.text ?? string.Empty, width, 0f).y);
            float quirksHeight = Mathf.Max(24f, _detailQuirks.GetPreferredValues(_detailQuirks.text ?? string.Empty, width, 0f).y);
            _detailDescription.rectTransform.anchoredPosition = new Vector2(0f, 0f);
            _detailDescription.rectTransform.sizeDelta = new Vector2(width, descHeight + 2f);
            _detailQuirks.rectTransform.anchoredPosition = new Vector2(0f, -(descHeight + 14f));
            _detailQuirks.rectTransform.sizeDelta = new Vector2(width, quirksHeight + 2f);
            _detailContent.sizeDelta = new Vector2(0f, descHeight + 14f + quirksHeight + 8f);
            if (_detailScroll != null) _detailScroll.verticalNormalizedPosition = 1f;
        }

        private static void RefreshUi()
        {
            RefreshEntryLabel();
            if (_galleryObject != null && _galleryObject.activeInHierarchy) RefreshGallery();
        }

        // ---------------------------------------------------------------- helpers

        private static void Stretch(RectTransform rect, float horizontal, float vertical)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontal, vertical);
            rect.offsetMax = new Vector2(-horizontal, -vertical);
        }

        private static Image CreatePanelImage(Transform parent, string name, Color color, float inset)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void PlaceTop(RectTransform rect, float y, float height, float margin)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.offsetMin = new Vector2(margin, 0f);
            rect.offsetMax = new Vector2(-margin, 0f);
            rect.sizeDelta = new Vector2(-margin * 2f, height);
            rect.anchoredPosition = new Vector2(0f, y);
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, PreRunScript pr, float fontSize, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (pr != null && pr.charSelectName != null) text.font = pr.charSelectName.font;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = true;
            return text;
        }

        private static Button CreateButton(Transform parent, string name, string label, float width, float height, UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, height);

            var border = go.GetComponent<Image>();
            border.color = PanelBorder;
            border.raycastTarget = true;
            CreatePanelImage(go.transform, "Fill", CardBg, 2f);

            var text = CreateText(go.transform, "Label", _menu, 20f, TextMain, TextAlignmentOptions.Center);
            Stretch(text.rectTransform, 6f, 4f);
            text.text = label;
            text.enableWordWrapping = false;

            var button = go.GetComponent<Button>();
            button.targetGraphic = border;
            button.transition = Selectable.Transition.None;
            button.onClick = new Button.ButtonClickedEvent();
            if (onClick != null) button.onClick.AddListener(onClick);
            return button;
        }

        private static Sprite GetPortraitSprite(CharacterDefinition definition)
        {
            if (definition != null && definition.Portrait != null) return definition.Portrait;
            if (_menu != null && definition != null && CharacterRegistry.TryGetTemplate(definition, out int template))
            {
                if (_menu.charInnerImages != null && template < _menu.charInnerImages.Count &&
                    _menu.charInnerImages[template] != null && _menu.charInnerImages[template].sprite != null)
                {
                    return _menu.charInnerImages[template].sprite;
                }
                if (_menu.charImages != null && template < _menu.charImages.Count &&
                    _menu.charImages[template] != null && _menu.charImages[template].sprite != null)
                {
                    return _menu.charImages[template].sprite;
                }
            }
            return null;
        }

        private static bool IsChinese()
        {
            return (Locale.currentLangName ?? string.Empty).StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }

        private static Transform FindCharSelect(PreRunScript pr)
        {
            if (pr == null) return null;
            if (pr.charImages != null)
            {
                for (int i = 0; i < pr.charImages.Count; i++)
                {
                    var image = pr.charImages[i];
                    if (image == null) continue;
                    var t = image.transform;
                    while (t != null)
                    {
                        if (t.name == "CharSelect") return t;
                        if (pr.runSettingsScreen != null && t == pr.runSettingsScreen.transform) break;
                        t = t.parent;
                    }
                }
            }
            if (pr.charSelectName != null)
            {
                var t = pr.charSelectName.transform;
                while (t != null)
                {
                    if (t.name == "CharSelect") return t;
                    t = t.parent;
                }
            }
            if (pr.runSettingsScreen != null)
            {
                var found = FindDeepChild(pr.runSettingsScreen.transform, "CharSelect");
                if (found != null) return found;
            }
            var fallback = FindDeepChild(pr.transform, "CharSelect");
            if (fallback != null) return fallback;
            if (pr.charImages != null && pr.charImages.Count > 0 && pr.charImages[0] != null)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] CharSelect root not found by name; falling back to the character card parent.");
                return pr.charImages[0].transform.parent;
            }
            return pr.transform;
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name) return child;
                var found = FindDeepChild(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void DumpHierarchy(Transform root, int maxDepth)
        {
            if (root == null || CharacterLibPlugin.DebugLogMenuLayout == null || !CharacterLibPlugin.DebugLogMenuLayout.Value) return;
            var sb = new StringBuilder();
            sb.AppendLine("[CUCharacterLib] CharSelect hierarchy:");
            DumpRecursive(root, 0, sb, maxDepth);
            CharacterLibPlugin.Log?.LogInfo(sb.ToString());
        }

        private static void DumpRecursive(Transform t, int level, StringBuilder sb, int maxDepth)
        {
            if (t == null) return;
            sb.Append(' ', level * 2).Append("- ").Append(t.name);
            var rt = t as RectTransform;
            if (rt != null)
            {
                sb.Append(" [pos=").Append(rt.position.x.ToString("0")).Append(',').Append(rt.position.y.ToString("0"))
                    .Append(" size=").Append(rt.rect.width.ToString("0")).Append('x').Append(rt.rect.height.ToString("0")).Append(']');
            }
            if (t.GetComponent<Button>() != null) sb.Append(" <Button>");
            if (t.GetComponent<Image>() != null) sb.Append(" <Image>");
            sb.AppendLine();
            if (level >= maxDepth) return;
            for (int i = 0; i < t.childCount; i++) DumpRecursive(t.GetChild(i), level + 1, sb, maxDepth);
        }
    }
}
