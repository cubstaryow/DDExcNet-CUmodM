using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.UnitListMgr
{
    [BepInPlugin(Guid, "DDEN Unit List Manager", "1.1.0")]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed partial class UnitListPlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion, IDdenModuleActivity, IDdenConfigPolicy, IDdenConfigPresentation, IDdenConfigAvailability
    {
        public const string Guid = "com.dden.unitlistmgr";
        internal static LogChannel Log;
        internal static string T(string chinese, string english) => DdenLocalization.Language == DdenLanguage.English ? english : chinese;
        private ConfigEntry<KeyboardShortcut> _radialKey;
        private ConfigEntry<string> _favorites;
        private static ConfigEntry<bool> _allowGuests, _disableAchievements;
        internal static bool AllowGuestSpawn => _allowGuests?.Value ?? true;
        internal static bool DisableAchievementsOnSpawn => _disableAchievements?.Value ?? true;
        private readonly SpawnService _service = new SpawnService();
        private ItemView _view;
        private bool _radial;
        private bool _ownsBlocker;
        private Vector2 _radialOrigin;
        private Vector3 _radialPressWorld;
        private bool _hasRadialPressWorld;
        private readonly string[] _slots = new string[8];
        private KeyCode _quick;
        private bool _resolvingKeys;
        internal static string QuickKeyLabel { get; private set; } = "F8";
        internal string ArmedEntityId { get; private set; }
        internal int ArmedEntityCount { get; private set; } = 1;
        internal bool IsArmed => _block != 0 || !string.IsNullOrWhiteSpace(ArmedEntityId);
        internal void ArmEntity(string id, int count)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            _block = 0;
            ArmedEntityId = id.Trim();
            ArmedEntityCount = Math.Max(1, Math.Min(SpawnRules.MaxEntityCount, count));
        }
        internal void ClearArmed()
        {
            _block = 0;
            ArmedEntityId = null;
            ArmedEntityCount = 1;
        }

        public string Id => "unitlistmgr";
        public string DisplayName => T("物品工具", "Item tools");
        public string Version => "1.1.0-beta";
        public string Summary => T("物品/单位生成、属性与快捷轮盘 · 实验性", "Item & entity catalog, properties and quick wheel · Experimental");
        public bool Ready => true;
        public bool IsRunning => _radial || _service.Busy;
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.2.0";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.1.0";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Entries();
        public bool CanEditConfig(ConfigEntryBase entry, bool normallyInteractive) => normallyInteractive && ConfigUnavailableReason(entry) == null;
        public object ConfigDisplayValue(ConfigEntryBase entry) => entry.BoxedValue;
        public string ConfigNotice => !Mp.TogetherReady ? T("Together 未就绪 · 物品工具以单机模式运行，成就选项仍生效。", "Together is not ready. Item tools use single-player mode; achievement policy remains active.")
            : Mp.IsRunning && !Mp.IsServer && !Mp.CoreReady ? T("CCL MP 未就绪 · 客机生成不可用。", "CCL multiplayer bridge is not ready; guest spawning is unavailable.") : "";
        public string ConfigUnavailableReason(ConfigEntryBase entry)
        {
            if (!ReferenceEquals(entry, _allowGuests)) return null;
            if (!Mp.TogetherReady) return T("Together 未就绪", "Together is not ready");
            if (!Mp.CoreReady) return T("CCL MP 未就绪", "CCL multiplayer bridge is not ready");
            return Mp.IsRunning && !Mp.IsServer ? T("此项由主机决定。", "The host controls this setting.") : null;
        }
        public string Localize(string original, string language) => original;
        public DdenConfigMetadata Metadata(ConfigEntryBase entry)
        {
            string key = entry.Definition.Key;
            if (key == "AllowGuestSpawn" || key == "DisableAchievements")
                return new DdenConfigMetadata {
                    DisplayName = key == "AllowGuestSpawn" ? T("是否允许客机生成", "Allow guest spawning") : T("是否禁用成就", "Disable achievements"),
                    Description = key == "AllowGuestSpawn" ? T("默认开启。仅主机设置有效；关闭后拒绝客机请求，仍需满足 MP 原作弊权限。", "On by default. Host controls this extra restriction; MP cheat permissions still apply.")
                        : T("默认开启。实际生成后标记已作弊；多人由主机决定。关闭不清除既有标记，也不绕过游戏或其他模组的限制。", "On by default. Created items mark the save cheated. Host controls MP. Turning off does not clear existing flags or override other restrictions."),
                    IsExperimental = false, PerformanceImpact = DdenPerformanceImpact.Low
                };
            return new DdenConfigMetadata {
                DisplayName = key == "OpenKey" ? T("打开物品工具", "Open item tools") : key == "QuickMenuKey" ? T("快捷轮盘 / 鼠标生成", "Quick wheel / cursor spawn") : T("轮盘槽位", "Quick slots"),
                Description = key == "OpenKey" ? T("打开管理器中的物品页；没有管理器时打开独立窗口。", "Open the item page, or a standalone window without the manager.")
                    : key == "QuickMenuKey" ? T("常规：按住滑选九宫格，松开在鼠标处生成（支持物品与单位）；武装单位/生物后：点按直接在鼠标处生成，Ctrl+快捷键恢复轮盘。", "Normal: hold & slide 3x3 wheel, release to spawn at cursor (items or units). Armed entity: press to spawn at cursor; Ctrl+hotkey restores wheel.")
                    : T("八个快捷槽位（物品或单位/生物），可在主面板分配。", "Eight quick slots (items or units/hostiles); assign from the main panel."),
                IsExperimental = true, PerformanceImpact = DdenPerformanceImpact.Low,
                ExperimentalNote = null
            };
        }

        private void Awake()
        {
            Log = DDEN.Shared.Log.For(Logger, "UnitListMgr");
            ConfigMigration.Retire(Config, "UI/OpenKey");
            _radialKey = Config.Bind("UI", "QuickMenuKey", new KeyboardShortcut(KeyCode.F8), "按住并滑动鼠标，松开后在鼠标处生成默认物品；中心或 Esc 取消。 / Hold and slide; release to spawn a default item at the cursor. Center or Esc cancels.");
            _favorites = Config.Bind("UI", "QuickSlots", "", "八个快捷物品 ID，以 | 分隔；只记录种类，不记录主面板属性。 / Eight item IDs separated by |. Property overrides are never stored.");
            _allowGuests = Config.Bind("Host", "AllowGuestSpawn", true, "是否允许客机生成物品；仅主机设置生效，仍须满足 MP 作弊规则。 / Allow guest spawning, in addition to MP cheat permissions. Host setting only.");
            _disableAchievements = Config.Bind("Generation", "DisableAchievements", true, "生成物品时标记存档已作弊并禁用成就。多人由主机设置决定。关闭不会清除已有标记。 / Mark saves cheated and disable achievements on creation. Host controls multiplayer; disabling never clears an existing flag.");
            LoadSlots();
            _view = new ItemView(_service, _slots, SaveSlots, () => ArmedEntityId, () => ArmedEntityCount, ArmEntity, ClearArmed);
            DdenHub.Register(this);
            KeysChanged(null, EventArgs.Empty);
            _radialKey.SettingChanged += KeysChanged;
            _favorites.SettingChanged += SlotsChanged;
        }
        private void KeysChanged(object sender, EventArgs args)
        {
            if (_resolvingKeys) return;
            _resolvingKeys = true;
            try
            {
                _quick = Compat.ResolveHotkey(_radialKey, Guid, true);
                QuickKeyLabel = _quick == KeyCode.None ? T("未绑定", "Unbound") : _radialKey.Value.ToString();
            }
            finally { _resolvingKeys = false; }
        }
        private void SlotsChanged(object sender, EventArgs args) => LoadSlots();
        private void LoadSlots()
        {
            Array.Clear(_slots, 0, _slots.Length);
            string[] ids = _favorites.Value.Split('|');
            for (int i = 0; i < Math.Min(8, ids.Length); i++) _slots[i] = ids[i].Trim();
        }
        private void SaveSlots() => _favorites.Value = string.Join("|", _slots);
        public void DrawPage(Rect area) => DrawCatalog(area);
        public bool DrawSettings(Rect area) => false;

        private void Update()
        {
            _service.Tick();
            if (_block != 0 && (_catalogWorld != WorldGeneration.world ||
                Input.GetKeyDown(KeyCode.Escape) && !DdenHub.AnyPanelVisible && !_panelWasVisible)) ClearArmed();
            _panelWasVisible = DdenHub.AnyPanelVisible;
            if (IsArmed && (SpawnService.LocalBody == null || !SpawnService.LocalBody.alive)) ClearArmed();
            if (!Application.isFocused)
            {
                _radial = false; UpdateBlocker(); return;
            }
            if (_quick != KeyCode.None && _radialKey.Value.IsDown() && !DdenHub.AnyPanelVisible && SpawnService.LocalBody != null)
            {
                if (IsArmed)
                {
                    if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    {
                        ClearArmed();
                        _service.ShowFailure(T("已切回九宫格快捷轮盘模式。", "Restored quick wheel mode."), false);
                    }
                    else
                    {
                        var camera = Camera.main;
                        if (camera != null && camera.orthographic)
                        {
                            Vector3 world = camera.ScreenToWorldPoint(Input.mousePosition);
                            if (_block != 0 && (UIUtil.IsPointerOverUIElement() || PauseHandler.paused)) return;
                            _service.Submit(new SpawnRequest {
                                Protocol = _block == 0 ? 1 : 2, BlockId = _block,
                                RequestId = System.Guid.NewGuid().ToString("N"),
                                ItemId = _block == 0 ? ArmedEntityId : "block:" + _block,
                                IsEntity = _block == 0,
                                AtCursor = true,
                                DefaultOnly = true,
                                Count = ArmedEntityCount,
                                X = world.x,
                                Y = world.y
                            });
                        }
                        else _service.ShowFailure(T("当前没有可用的游戏镜头。", "Game camera is unavailable."), true);
                    }
                }
                else
                {
                    _radialOrigin = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                    var pressCamera = Camera.main;
                    if (pressCamera != null && pressCamera.orthographic)
                    {
                        _radialPressWorld = pressCamera.ScreenToWorldPoint(Input.mousePosition);
                        _hasRadialPressWorld = true;
                    }
                    else
                    {
                        _hasRadialPressWorld = false;
                    }
                    _radial = true;
                }
            }
            if (_radial && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1) || SpawnService.LocalBody == null)) _radial = false;
            else if (_radial && !Input.GetKey(_quick))
            {
                _radial = false;
                Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                int sector = SpawnRules.Sector(mouse.x - _radialOrigin.x, mouse.y - _radialOrigin.y);
                if (sector >= 0 && SpawnRules.ParseSlot(_slots[sector], out bool isEntity, out string targetId))
                {
                    if (_hasRadialPressWorld)
                    {
                        // This request is constructed afresh: it cannot inherit edited properties.
                        _service.Submit(new SpawnRequest { RequestId = System.Guid.NewGuid().ToString("N"), ItemId = targetId,
                            IsEntity = isEntity, AtCursor = true, DefaultOnly = true, Count = 1, X = _radialPressWorld.x, Y = _radialPressWorld.y });
                    }
                    else _service.ShowFailure(T("当前没有可用的游戏镜头。", "Game camera is unavailable."), true);
                }
            }
            UpdateBlocker();
        }
        private void UpdateBlocker()
        {
            bool visible = _radial;
            DdenHub.SetPanelVisible(Id, visible);
            if (visible) { DdenBlocker.Show(0.06f); _ownsBlocker = true; }
            else if (_ownsBlocker)
            {
                if (!DdenHub.AnyPanelVisible) DdenBlocker.Hide();
                _ownsBlocker = false;
            }
        }
        private void OnEnable() { _service.Enabled = true; }
        private void OnDisable() { _service.Enabled = false; _radial = false; UpdateBlocker(); }
        private void OnDestroy()
        {
            _radialKey.SettingChanged -= KeysChanged; _favorites.SettingChanged -= SlotsChanged;
            DdenHub.SetPanelVisible(Id, false);
        }
        private ConfigEntry<float> _managerScale;
        private float ToastScale()
        {
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.dden.cumodm", out var manager) || manager.Instance == null) return 1;
            var config = manager.Instance.Config;
            if (_managerScale == null || !ReferenceEquals(_managerScale.ConfigFile, config))
                config.TryGetEntry("UI", "Scale", out _managerScale);
            float value = _managerScale?.Value ?? 1;
            return float.IsNaN(value) || float.IsInfinity(value) ? 1 : Mathf.Clamp(value, .75f, 2f);
        }
        private void OnGUI()
        {
            if (_radial) DrawRadial();
            if (IsArmed && !_radial && !DdenHub.AnyPanelVisible && SpawnService.LocalBody != null) DrawArmedBanner();
            if (_service.ShowToast)
            {
                int depth = GUI.depth; Matrix4x4 matrix = GUI.matrix;
                GUI.depth = -10000;
                try
                {
                    float scale = ToastScale();
                    GUI.matrix = Matrix4x4.identity;
                    float width = Mathf.Min((_service.QuickFeedback ? 380 : 560) * scale, Screen.width - 32 * scale);
                    ResultNotice.Draw(new Rect((Screen.width - width) / 2, 56 * scale, width, 30 * scale), _service.ToastText, _service.Notice, true, scale);
                }
                finally { GUI.matrix = matrix; GUI.depth = depth; }
            }
        }
        private static Color EntityAccent(EntityKind kind) =>
            kind == EntityKind.Hostile ? new Color(0.92f, 0.34f, 0.30f)
            : kind == EntityKind.Hazard ? new Color(0.96f, 0.68f, 0.26f)
            : new Color(0.48f, 0.78f, 0.96f);

        private string KindShortTag(EntityKind kind) =>
            kind == EntityKind.Hostile ? T("敌", "H")
            : kind == EntityKind.Hazard ? T("陷", "T")
            : T("单", "U");

        private string KindLabel(EntityKind kind) =>
            kind == EntityKind.Hostile ? T("敌对目标", "Hostile")
            : kind == EntityKind.Hazard ? T("陷阱炮台", "Hazard")
            : T("单位建筑", "Unit");

        private void DrawArmedBanner()
        {
            int depth = GUI.depth; Matrix4x4 matrix = GUI.matrix;
            GUI.depth = -9990;
            try
            {
                float scale = ToastScale();
                GUI.matrix = Matrix4x4.identity;
                if (_block != 0) { DrawBlockPreview(); return; }
                var entry = Catalog.TryGetEntity(ArmedEntityId, out var e) ? e : null;
                Color accent = entry != null ? EntityAccent(entry.Kind) : DdenUI.Accent;
                string tag = entry != null ? KindLabel(entry.Kind) : T("单位", "Entity");
                string text = $"[{tag}] {Catalog.EntityName(ArmedEntityId)} ×{ArmedEntityCount}  ·  {QuickKeyLabel} {T("鼠标生成", "Spawn at cursor")}  ·  Ctrl+{QuickKeyLabel} {T("恢复轮盘", "Wheel")}";
                float width = Mathf.Min(540 * scale, Screen.width - 32 * scale);
                var rect = new Rect((Screen.width - width) / 2, 14 * scale, width, 30 * scale);
                DdenUI.Fill(rect, new Color(0.05f, 0.08f, 0.12f, 0.86f));
                DdenUI.Frame(rect, accent, Mathf.Max(1f, scale));
                DdenUI.Fill(new Rect(rect.x, rect.y, 4 * scale, rect.height), accent);
                var style = new GUIStyle(DdenUI.Row)
                {
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Clip,
                    fontSize = Mathf.Max(1, Mathf.RoundToInt(DdenUI.Sub.fontSize * scale))
                };
                DdenUI.Label(new Rect(rect.x + 10 * scale, rect.y + 2 * scale, rect.width - 16 * scale, rect.height - 4 * scale),
                    DdenUI.ElideToWidth(text, rect.width - 20 * scale, style), style);
            }
            finally { GUI.matrix = matrix; GUI.depth = depth; }
        }

        private void DrawRadial()
        {
            // Keep the eight cells inside the screen as one group, preserving their spacing.
            // Selection still uses the original anchor so moving the visual group never changes a gesture.
            var layout = new RadialLayout(Screen.width, Screen.height, _radialOrigin.x, _radialOrigin.y);
            float scale = layout.Scale, halfWidth = layout.HalfWidth, halfHeight = layout.HalfHeight;
            var center = new Vector2(layout.X, layout.Y);
            Vector2 mouse = Event.current.mousePosition;
            int active = SpawnRules.Sector(mouse.x - _radialOrigin.x, mouse.y - _radialOrigin.y);

            var centered = new GUIStyle(DdenUI.Sub) { alignment = TextAnchor.MiddleCenter };
            string activeId = "";
            bool activeIsEntity = false;
            bool activeFilled = false;
            EntityEntry activeEntity = null;

            for (int i = 0; i < 8; i++)
            {
                var box = new Rect(layout.CellX(i), layout.CellY(i), halfWidth * 2, halfHeight * 2);
                bool filled = SpawnRules.ParseSlot(_slots[i], out bool isEntity, out string targetId);
                bool chosen = active == i;
                EntityEntry entity = filled && isEntity && Catalog.TryGetEntity(targetId, out var found) ? found : null;
                Color slotAccent = !filled ? DdenUI.Warn : entity != null ? EntityAccent(entity.Kind) : DdenUI.Accent;
                if (chosen) { activeId = targetId; activeIsEntity = isEntity; activeFilled = filled; activeEntity = entity; }

                DdenUI.Fill(box, chosen ? new Color(0.16f, 0.29f, 0.37f, 0.76f) : new Color(0.05f, 0.07f, 0.1f, 0.60f));
                DdenUI.Frame(box, chosen ? slotAccent : DdenUI.AccentDim, chosen ? 2 : 1);
                if (chosen) DdenUI.Fill(new Rect(box.x, box.y, 4, box.height), slotAccent);
                DdenUI.Label(new Rect(box.x + 5, box.y + 3, 18, 16), (i + 1).ToString(), DdenUI.Sub);

                if (filled)
                {
                    if (isEntity)
                    {
                        var tagStyle = new GUIStyle(DdenUI.Sub) { alignment = TextAnchor.UpperRight };
                        tagStyle.normal.textColor = slotAccent;
                        DdenUI.Label(new Rect(box.xMax - 22, box.y + 3, 17, 16), KindShortTag(entity != null ? entity.Kind : EntityKind.Unit), tagStyle);
                    }
                    float icon = 28 * scale;
                    Catalog.DrawIcon(new Rect(box.center.x - icon / 2, box.y + 5, icon, icon), targetId, isEntity);
                    string label = Catalog.DisplayName(targetId, isEntity);
                    DdenUI.Label(new Rect(box.x + 5, box.yMax - 25, box.width - 10, 20), DdenUI.ElideToWidth(label, box.width - 10, centered), centered);
                }
                else DdenUI.Label(new Rect(box.x + 6, box.y + halfHeight - 10, box.width - 12, 20), T("未分配", "Unassigned"), centered);
            }
            var middle = new Rect(center.x - halfWidth, center.y - halfHeight, halfWidth * 2, halfHeight * 2);
            DdenUI.Fill(middle, new Color(0.05f, 0.07f, 0.1f, 0.65f));
            DdenUI.Frame(middle, activeFilled ? (activeEntity != null ? EntityAccent(activeEntity.Kind) : DdenUI.Accent) : DdenUI.AccentDim);
            if (active >= 0)
            {
                Vector2 dir = (mouse - _radialOrigin);
                if (dir.sqrMagnitude > 1f)
                {
                    dir.Normalize();
                    Vector2 dot = center + dir * (Mathf.Min(halfWidth, halfHeight) - 5 * scale);
                    DdenUI.Fill(new Rect(dot.x - 3 * scale, dot.y - 3 * scale, 6 * scale, 6 * scale),
                        activeFilled ? (activeEntity != null ? EntityAccent(activeEntity.Kind) : DdenUI.Accent) : DdenUI.Warn);
                }
            }
            string text;
            if (active < 0)
                text = T("滑动选择\n中心 / 右键取消", "Select\nCenter / RMB: cancel");
            else if (!activeFilled)
                text = T("空槽\n不生成", "Empty\nNo action");
            else
            {
                string kindText = activeIsEntity ? KindLabel(activeEntity != null ? activeEntity.Kind : EntityKind.Unit) : T("物品", "Item");
                text = DdenUI.ElideToWidth(Catalog.DisplayName(activeId, activeIsEntity), middle.width - 12, centered)
                    + "\n" + kindText + " · " + T("松开", "Release");
            }
            var centerStyle = new GUIStyle(centered) { wordWrap = true };
            DdenUI.Label(new Rect(middle.x + 6, middle.y + 6, middle.width - 12, middle.height - 12), text, centerStyle);
        }
    }
}
