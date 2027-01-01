using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;
using Microsoft.Win32;

namespace DDEN.ModManager;

public sealed class ModListTemplateSelector : DataTemplateSelector
{
    public DataTemplate? GroupTemplate { get; set; }
    public DataTemplate? ModTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        => item is MainWindow.ModGroupHeaderViewModel ? GroupTemplate : ModTemplate;
}

public partial class MainWindow : Window
{
    private readonly ModLoaderBridge _bridge = new();
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _telemetryCoalesceTimer;
    private ManagerSettings _settings = new();
    private PresetStoreData _presetStore = new();
    private List<ModEntry> _allMods = new();
    private List<ConflictIssue> _staticIssues = new();
    private Dictionary<string, string> _guidToName = new(StringComparer.OrdinalIgnoreCase);
    private TelemetrySnapshot? _telemetry;
    private TelemetrySnapshot? _pendingTelemetry;

    // Stable display order so toggling a mod never makes its row jump away
    private readonly ObservableCollection<object> _modListItems = new();
    private readonly List<string> _stableOrderKeys = new();
    private readonly HashSet<string> _expandedModKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _collapsedFolders = new(StringComparer.OrdinalIgnoreCase);
    private bool _showStaticHarmony;
    private bool _monitorPanelExpanded;

    // Initialization & event reentrancy guards
    private bool _isInitialized;
    private bool _suppressPresetCombo;
    private bool _suppressMonitorEvents;
    private bool _switchingDeployMode;

    // Preset staging state (changes are staged until user clicks "部署到游戏目录")
    private Dictionary<string, bool> _stagedStates = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _newlyInstalledKeys = new(StringComparer.OrdinalIgnoreCase);
    private ModPreset? _activePreset;
    private bool _isDraftMode;

    // Diagnostics view cache & filters
    private readonly HashSet<string> _mutedEventKeys = new(StringComparer.Ordinal);
    private int _clearedEventTotal;
    private string _lastStageSig = "";
    private string _lastTimingsSig = "";
    private string _lastOverlapsSig = "";
    private string _lastEventsSig = "";
    private bool _diagDirty;
    private bool _modsDirty;
    private bool _pollingProcess;
    private bool _gameRunning;
    private bool _hasShared;

    public MainWindow()
    {
        InitializeComponent();
        ModListBox.ItemsSource = _modListItems;

        _settings = SettingsStore.Load();
        _presetStore = PresetStore.Load();
        if (_settings.CollapsedFolders != null)
        {
            foreach (string f in _settings.CollapsedFolders)
                if (!string.IsNullOrWhiteSpace(f)) _collapsedFolders.Add(f);
        }

        ThemeManager.ApplyTheme(_settings.Theme);
        ThemeManager.ApplyScale(_settings.UiScalePercent);
        ThemeManager.UpdateWindowChromeCaption(this, 46, _settings.UiScalePercent);

        string? detected = GameLocator.AutoDetect(_settings.GameRoot);
        if (!string.IsNullOrEmpty(detected))
        {
            _settings.GameRoot = detected;
            SettingsStore.Save(_settings);
        }

        _bridge.TelemetryUpdated += snap =>
        {
            System.Threading.Volatile.Write(ref _pendingTelemetry, snap);
        };

        _telemetryCoalesceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _telemetryCoalesceTimer.Tick += (_, _) =>
        {
            var snap = System.Threading.Interlocked.Exchange(ref _pendingTelemetry, null);
            if (snap != null) ApplyTelemetry(snap);
        };
        _telemetryCoalesceTimer.Start();

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _uiTimer.Tick += (_, _) => PollGameProcessAsync();
        _uiTimer.Start();

        SyncSettingsControls();
        _isInitialized = true;
        ReloadAll($"已就绪 · 数据目录：{ManagerPaths.DataRoot}");
    }

    protected override void OnClosed(EventArgs e)
    {
        _telemetryCoalesceTimer.Stop();
        _uiTimer.Stop();
        _bridge.Dispose();
        base.OnClosed(e);
    }

    internal void StopBackgroundWorkForCrash()
    {
        try { _telemetryCoalesceTimer?.Stop(); } catch { }
        try { _uiTimer?.Stop(); } catch { }
        try { _bridge?.Dispose(); } catch { }
        try { Hide(); } catch { }
    }

    private void SyncSettingsControls()
    {
        _suppressMonitorEvents = true;
        try
        {
            SuppressSplashCheckBox.IsChecked = _settings.SuppressNativeSplashWhenLaunched;
            if (_settings.DeployMode == DeployMode.HardlinkLibrary)
            {
                RadioDeployHardlink.IsChecked = true;
                DeployModeQuickText.Text = "硬链接库";
                DeployModeQuietText.Text = "部署：硬链接库";
            }
            else
            {
                RadioDeployReplace.IsChecked = true;
                DeployModeQuickText.Text = "目录替换";
                DeployModeQuietText.Text = "部署：目录替换";
            }
            SystemGamePathBox.Text = _settings.GameRoot;
            PortableDataPathText.Text = "数据目录：" + ManagerPaths.DataRoot;

            MonitorMasterCheck.IsChecked = _settings.EnableRuntimeMonitoring;
            MonitorOverlapsCheck.IsChecked = _settings.MonitorHarmonyOverlaps;
            RadioEventOff.IsChecked = _settings.EventMonitorMode == EventMonitorMode.Off;
            RadioEventErr.IsChecked = _settings.EventMonitorMode == EventMonitorMode.ErrorsOnly;
            RadioEventAll.IsChecked = _settings.EventMonitorMode == EventMonitorMode.All;
            UpdateEventModeBadge();

            ThemeRadioCyan.IsChecked = _settings.Theme == AppTheme.TacticalCyan;
            ThemeRadioAmber.IsChecked = _settings.Theme == AppTheme.DeepCaveAmber;
            ThemeRadioCrimson.IsChecked = _settings.Theme == AppTheme.CrimsonProtocol;
            ThemeRadioLight.IsChecked = _settings.Theme == AppTheme.ArcticLight;

            int pct = ThemeManager.ClampScalePercent(_settings.UiScalePercent);
            CurrentScaleText.Text = $"当前缩放：{pct}%";
            Scale85.IsChecked = pct == 85;
            Scale90.IsChecked = pct == 90;
            Scale100.IsChecked = pct == 100;
            Scale110.IsChecked = pct == 110;
            Scale125.IsChecked = pct == 125;
            Scale140.IsChecked = pct == 140;
            Scale150.IsChecked = pct == 150;

            GroupByFolderCheck.IsChecked = _settings.GroupByFolder;
            CollapseGroupsDefaultCheck.IsChecked = _settings.CollapseGroupsByDefault;
            ProModeCheck.IsChecked = _settings.ProMode;

            ApplyProModeVisuals();
        }
        finally
        {
            _suppressMonitorEvents = false;
        }
    }

    private void ApplyProModeVisuals()
    {
        bool pro = _settings.ProMode;
        PortableBadge.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        DeployModeProPanel.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        DeployModeQuietText.Visibility = pro ? Visibility.Collapsed : Visibility.Visible;
        DisableAllDraftBtn.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        SystemPipeDetailText.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        TelemetryProgressBar.Visibility = (pro || (_telemetry != null && _telemetry.Stage != "Complete")) ? Visibility.Visible : Visibility.Collapsed;

        bool showDrawer = pro || _monitorPanelExpanded;
        MonitorSettingsDrawer.Visibility = showDrawer ? Visibility.Visible : Visibility.Collapsed;
        ToggleMonitorPanelBtn.Content = showDrawer ? "收起监控设置" : "⚙ 监控设置";

        ToggleGroupModeBtn.Content = _settings.GroupByFolder ? "分组：文件夹" : "分组：平铺";
        ToggleCollapseAllBtn.Visibility = _settings.GroupByFolder ? Visibility.Visible : Visibility.Collapsed;

        bool validGame = GameLocator.IsValidGameRoot(_settings.GameRoot);
        GamePathChip.ToolTip = validGame ? $"{_settings.GameRoot}\n（点击更改游戏目录）" : "点击选择游戏目录";
        GamePathText.Text = !validGame
            ? "未定位游戏目录"
            : pro ? _settings.GameRoot : Path.GetFileName(_settings.GameRoot.TrimEnd('\\', '/'));
    }

    private void UpdateEventModeBadge()
    {
        if (EventModeBadgeText == null) return;
        EventModeBadgeText.Text = !_settings.EnableRuntimeMonitoring ? "监控已暂停"
            : _settings.EventMonitorMode == EventMonitorMode.Off ? "已关闭"
            : _settings.EventMonitorMode == EventMonitorMode.ErrorsOnly ? "仅错误"
            : "全部日志";
        EventModeBadgeText.Foreground = (!_settings.EnableRuntimeMonitoring || _settings.EventMonitorMode == EventMonitorMode.Off)
            ? ThemeManager.TextMuted : ThemeManager.AccentMint;
    }

    private void ReloadAll(string? footerNote = null)
    {
        bool validGame = GameLocator.IsValidGameRoot(_settings.GameRoot);
        SystemGamePathBox.Text = _settings.GameRoot;
        PortableDataPathText.Text = "数据目录：" + ManagerPaths.DataRoot;
        GameStateDot.Fill = validGame ? ThemeManager.AccentMint : ThemeManager.AccentCrimson;
        ApplyProModeVisuals();

        if (validGame)
        {
            if (_settings.EnableRuntimeMonitoring)
                _bridge.StartWatching(_settings.GameRoot);
            else
                _bridge.StopWatching();

            _allMods = ModScanner.ScanAll(_settings.GameRoot, out _hasShared);
            RebuildGuidNameMap();
            _staticIssues = StaticConflictAnalyzer.Analyze(_allMods, _hasShared);
            _telemetry = _settings.EnableRuntimeMonitoring
                ? (_bridge.ReadCacheSnapshot(_settings.GameRoot) ?? _telemetry)
                : null;
        }
        else
        {
            _bridge.StopWatching();
            _allMods = new();
            _guidToName = new(StringComparer.OrdinalIgnoreCase);
            _hasShared = false;
            _staticIssues = new();
            _telemetry = null;
        }

        SyncStableOrder(reset: false);
        EnsurePresetsAndStage(clearDraft: true);

        _lastStageSig = "";
        _lastTimingsSig = "";
        _lastOverlapsSig = "";
        _lastEventsSig = "";

        ApplyTelemetry(_telemetry, forceRefresh: true);
        RefreshStaticIssuesView();
        RefreshModListView(preserveScroll: true);
        UpdateLoaderPillUi();

        if (!string.IsNullOrEmpty(footerNote)) FooterStatusText.Text = footerNote;
    }

    private void RebuildGuidNameMap()
    {
        _guidToName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in _allMods)
        {
            if (!string.IsNullOrWhiteSpace(m.Guid) && !_guidToName.ContainsKey(m.Guid))
                _guidToName[m.Guid] = m.Name;
        }
    }

    private void SyncStableOrder(bool reset)
    {
        if (reset) _stableOrderKeys.Clear();
        var present = new HashSet<string>(_allMods.Select(m => m.Key), StringComparer.OrdinalIgnoreCase);
        _stableOrderKeys.RemoveAll(k => !present.Contains(k));
        var existing = new HashSet<string>(_stableOrderKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var m in _allMods.OrderBy(m => m.Kind).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (existing.Add(m.Key))
                _stableOrderKeys.Add(m.Key);
        }
    }

    private void EnsurePresetsAndStage(bool clearDraft)
    {
        if (_presetStore.Presets.Count == 0 && _allMods.Count > 0)
        {
            var initial = PresetStore.CreateFromCurrent("默认预设", "自动从首次扫描生成", _allMods);
            _presetStore.Presets.Add(initial);
            PresetStore.Save(_presetStore);
            _settings.ActivePresetId = initial.Id;
            SettingsStore.Save(_settings);
        }

        var selected = _presetStore.Presets.FirstOrDefault(p => p.Id == _settings.ActivePresetId)
            ?? _presetStore.Presets.FirstOrDefault();
        _activePreset = selected;
        if (selected != null && _settings.ActivePresetId != selected.Id)
        {
            _settings.ActivePresetId = selected.Id;
            SettingsStore.Save(_settings);
        }

        _suppressPresetCombo = true;
        try
        {
            PresetComboBox.ItemsSource = null;
            PresetComboBox.ItemsSource = _presetStore.Presets;
            PresetComboBox.SelectedItem = selected;
        }
        finally
        {
            _suppressPresetCombo = false;
        }

        if (clearDraft || !_isDraftMode)
        {
            _isDraftMode = false;
            _stagedStates = BuildLiveStateMap(_allMods);

            _newlyInstalledKeys.Clear();
            if (selected != null)
            {
                var known = new HashSet<string>(selected.KnownModKeys, StringComparer.OrdinalIgnoreCase);
                known.UnionWith(selected.EnabledModKeys);
                foreach (var mod in _allMods)
                {
                    if (!known.Contains(mod.Key) && !PresetStore.IsProtectedModLoader(mod))
                        _newlyInstalledKeys.Add(mod.Key);
                }
            }
        }

        UpdatePendingDeployBanner();
        UpdatePresetDirtyUi();
    }

    private void UpdatePresetDirtyUi()
    {
        if (PresetDirtyBadge == null || RevertPresetBtn == null) return;
        bool dirty = false;
        if (_activePreset != null && !_isDraftMode)
        {
            var enabledSet = new HashSet<string>(_activePreset.EnabledModKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            dirty = _allMods.Any(m => m.Enabled != enabledSet.Contains(m.Key) && !(_activePreset.ProtectModLoader && PresetStore.IsProtectedModLoader(m)));
        }
        PresetDirtyBadge.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        RevertPresetBtn.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Dictionary<string, bool> BuildLiveStateMap(IEnumerable<ModEntry> mods)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods)
            map[m.Key] = m.Enabled;
        return map;
    }

    private void StagePresetPlan(ModPreset preset, PresetDiffPlan plan)
    {
        _activePreset = preset;
        _settings.ActivePresetId = preset.Id;
        SettingsStore.Save(_settings);

        _stagedStates = plan.StagedStates;
        _newlyInstalledKeys = plan.NewlyInstalledKeys;
        _isDraftMode = true;

        UpdatePendingDeployBanner(plan.MissingPresetKeys.Count);
        UpdatePresetDirtyUi();
        RefreshModListView(preserveScroll: true);
    }

    private void UpdatePendingDeployBanner(int missingCount = 0)
    {
        int toEnable = 0, toDisable = 0;
        foreach (var mod in _allMods)
        {
            bool target = _stagedStates.TryGetValue(mod.Key, out bool st) ? st : mod.Enabled;
            if (target && !mod.Enabled) toEnable++;
            else if (!target && mod.Enabled) toDisable++;
        }

        int newCount = _newlyInstalledKeys.Count;
        if (!_isDraftMode || (toEnable == 0 && toDisable == 0 && newCount == 0 && missingCount == 0))
        {
            PendingDeployBar.Visibility = Visibility.Collapsed;
            return;
        }

        string presetName = _activePreset?.Name ?? "草稿";
        var parts = new List<string>();
        if (toEnable > 0) parts.Add($"待启用 {toEnable} 项");
        if (toDisable > 0) parts.Add($"待停用 {toDisable} 项");
        if (newCount > 0) parts.Add($"新装模组 {newCount} 项（已置顶并默认关闭）");
        if (missingCount > 0) parts.Add($"预设记录缺失 {missingCount} 项");
        if (parts.Count == 0) parts.Add("与当前目录一致");

        PendingDeploySummaryText.Text = $"预设「{presetName}」尚未写入磁盘：" + string.Join(" · ", parts);
        PendingDeployBar.Visibility = Visibility.Visible;
    }

    // ===== Telemetry & Diagnostics Subviews =====
    private void ApplyTelemetry(TelemetrySnapshot? snap, bool forceRefresh = false)
    {
        if (!_settings.EnableRuntimeMonitoring && snap != null && !forceRefresh)
            return;

        _telemetry = snap;

        string stageSig = snap == null
            ? "null"
            : $"{snap.Stage}|{snap.Completed}|{snap.Total}|{snap.CurrentPlugin}|{snap.ElapsedSec:0.0}|{snap.Stalled}";

        if (forceRefresh || stageSig != _lastStageSig)
        {
            _lastStageSig = stageSig;
            if (!_settings.EnableRuntimeMonitoring)
            {
                TelemetryStageText.Text = "运行期监控已暂停";
                TelemetryProgressBar.Value = 0;
                TelemetryProgressBar.Visibility = _settings.ProMode ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (snap == null)
            {
                TelemetryStageText.Text = "暂无运行遥测记录（启动游戏后自动更新）";
                TelemetryProgressBar.Value = 0;
                TelemetryProgressBar.Visibility = _settings.ProMode ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                string stalled = snap.Stalled ? "（疑似卡顿）" : "";
                if (snap.Stage == "Complete")
                {
                    TelemetryStageText.Text = _settings.ProMode
                        ? $"STAGE=Complete ({snap.Completed}/{snap.Total}) · {snap.ElapsedSec:0.1}s"
                        : $"上次启动加载 {snap.Completed} 个模组，总耗时 {snap.ElapsedSec:0.1} 秒";
                    TelemetryProgressBar.Value = 100;
                    TelemetryProgressBar.Visibility = _settings.ProMode ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    string pct = snap.Total > 0 ? $" ({snap.Completed}/{snap.Total})" : "";
                    string cur = string.IsNullOrWhiteSpace(snap.CurrentPlugin) ? "" : $" · {snap.CurrentPlugin}";
                    TelemetryStageText.Text = $"正在加载{pct}{cur} · {snap.ElapsedSec:0.1}s{stalled}";
                    TelemetryProgressBar.Value = snap.Total > 0 ? Math.Clamp(snap.Completed * 100.0 / snap.Total, 5, 98) : 25;
                    TelemetryProgressBar.Visibility = Visibility.Visible;
                }
            }
        }

        string timingsSig = BuildTimingsSig(snap);
        if (timingsSig != _lastTimingsSig)
        {
            _lastTimingsSig = timingsSig;
            if (snap != null && snap.PluginTimings.Count > 0)
            {
                foreach (var mod in _allMods)
                {
                    var timing = snap.PluginTimings.FirstOrDefault(t =>
                        string.Equals(t.Name, $"{mod.Name} {mod.Version}", StringComparison.OrdinalIgnoreCase)
                        || t.Name.StartsWith(mod.Name + " ", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(t.Name, mod.Name, StringComparison.OrdinalIgnoreCase));
                    if (timing != null)
                    {
                        mod.LiveLoadMs = timing.DurationMs;
                        mod.LiveStatus = timing.Status;
                    }
                }
            }

            if (ModMatrixPanel.Visibility == Visibility.Visible)
                RefreshModListView(preserveScroll: true);
            else
                _modsDirty = true;
        }

        var aggregatedEvents = GetFilteredAggregatedEvents(snap);
        UpdateKpiAndNavBadge(snap, aggregatedEvents);

        string overlapsSig = BuildOverlapsSig(snap);
        string eventsSig = BuildEventsSig(snap);
        bool diagChanged = forceRefresh || overlapsSig != _lastOverlapsSig || eventsSig != _lastEventsSig;

        if (diagChanged)
        {
            if (DiagnosticsPanel.Visibility == Visibility.Visible)
                RefreshRuntimeLists(snap, forceRefresh, aggregatedEvents);
            else
                _diagDirty = true;
        }
    }

    private void UpdateKpiAndNavBadge(TelemetrySnapshot? snap, List<RuntimeEventSnapshot> filteredEvents)
    {
        int errors = _staticIssues.Count(i => i.Severity == ConflictSeverity.Error);
        int warns = _staticIssues.Count(i => i.Severity == ConflictSeverity.Warning);
        int runtimeFatalErrors = filteredEvents.Count(e => e.Level == "Fatal" || e.Level == "Error");

        var activeOverlaps = (_settings.EnableRuntimeMonitoring && _settings.MonitorHarmonyOverlaps && snap != null)
            ? snap.RuntimeOverlaps
            : new List<RuntimeOverlapSnapshot>();
        int runtimeOverlaps = activeOverlaps.Count;
        int highOverlaps = activeOverlaps.Count(o => o.Risk == "high");
        int runtimeEvents = filteredEvents.Sum(e => Math.Max(1, e.Count));

        KpiErrorCount.Text = errors.ToString();
        KpiWarnCount.Text = warns.ToString();
        KpiRuntimeOverlapCount.Text = runtimeOverlaps.ToString();
        KpiHighOverlapCount.Text = highOverlaps.ToString();
        KpiRuntimeEventCount.Text = runtimeEvents.ToString();

        // Graded nav badge: Red only for real Errors / runtime Fatal/Error; Amber for real Warnings; Hidden when clean!
        int redTotal = errors + runtimeFatalErrors;
        if (redTotal > 0)
        {
            ConflictBadge.Visibility = Visibility.Visible;
            ConflictBadge.Background = ThemeManager.ConflictBgErr;
            ConflictBadge.BorderBrush = ThemeManager.AccentCrimson;
            ConflictBadgeText.Foreground = ThemeManager.AccentCrimson;
            ConflictBadgeText.Text = redTotal.ToString();
        }
        else if (warns > 0)
        {
            ConflictBadge.Visibility = Visibility.Visible;
            ConflictBadge.Background = ThemeManager.ConflictBgWarn;
            ConflictBadge.BorderBrush = ThemeManager.AccentAmber;
            ConflictBadgeText.Foreground = ThemeManager.AccentAmber;
            ConflictBadgeText.Text = warns.ToString();
        }
        else
        {
            ConflictBadge.Visibility = Visibility.Collapsed;
        }

        // Update human-readable health banner
        if (HealthBannerBorder != null && HealthConclusionText != null)
        {
            if (errors > 0 || runtimeFatalErrors > 0)
            {
                HealthBannerBorder.Background = ThemeManager.ConflictBgErr;
                HealthBannerBorder.BorderBrush = ThemeManager.AccentCrimson;
                HealthConclusionText.Foreground = ThemeManager.AccentCrimson;
                var parts = new List<string>();
                if (errors > 0) parts.Add($"{errors} 项阻塞问题");
                if (warns > 0) parts.Add($"{warns} 项优化建议");
                if (runtimeFatalErrors > 0) parts.Add($"{runtimeFatalErrors} 类运行期报错");
                HealthConclusionText.Text = "发现 " + string.Join("、", parts);
            }
            else if (warns > 0)
            {
                HealthBannerBorder.Background = ThemeManager.ConflictBgWarn;
                HealthBannerBorder.BorderBrush = ThemeManager.AccentAmber;
                HealthConclusionText.Foreground = ThemeManager.AccentAmber;
                HealthConclusionText.Text = $"发现 {warns} 项优化建议（无阻塞问题，可按需一键处理）";
            }
            else
            {
                HealthBannerBorder.Background = ThemeManager.MintSoftBg;
                HealthBannerBorder.BorderBrush = ThemeManager.AccentMint;
                HealthConclusionText.Foreground = ThemeManager.AccentMint;
                HealthConclusionText.Text = "✓ 全部已启用模组检查通过，可正常启动游戏";
            }
        }
    }

    private void RefreshStaticIssuesView()
    {
        if (StaticIssuesList == null) return;
        string q = (StaticSearchBox.Text ?? "").Trim();
        int harmonyCount = _staticIssues.Count(i => i.Code == "HARMONY_OVERLAP");
        bool showHarmony = _settings.ProMode || _showStaticHarmony || !string.IsNullOrEmpty(q);

        if (ToggleStaticHarmonyBtn != null)
        {
            ToggleStaticHarmonyBtn.Visibility = harmonyCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            ToggleStaticHarmonyBtn.Content = showHarmony
                ? $"▾ 隐藏高级参考：Harmony 协作（{harmonyCount}）"
                : $"▸ 高级参考：Harmony 协作（{harmonyCount}）";
        }

        var filtered = _staticIssues.Where(i =>
        {
            if (!showHarmony && i.Code == "HARMONY_OVERLAP") return false;
            if (!string.IsNullOrEmpty(q))
            {
                return i.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || i.Detail.Contains(q, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }).Select(i => new IssueRowViewModel(i, _settings.ProMode)).ToList();

        StaticIssuesList.ItemsSource = filtered;
        NoStaticIssuesText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshRuntimeLists(TelemetrySnapshot? snap, bool force = false, List<RuntimeEventSnapshot>? preAggregated = null)
    {
        string overlapsSig = BuildOverlapsSig(snap);
        if (force || overlapsSig != _lastOverlapsSig)
        {
            _lastOverlapsSig = overlapsSig;
            RefreshOverlapsFiltered(snap);
        }

        string eventsSig = BuildEventsSig(snap);
        if (force || eventsSig != _lastEventsSig)
        {
            _lastEventsSig = eventsSig;
            RefreshEventsFiltered(snap, preAggregated);
        }

        _diagDirty = false;
    }

    private void RefreshOverlapsFiltered(TelemetrySnapshot? snap)
    {
        if (RuntimeOverlapsList == null) return;
        if (!_settings.EnableRuntimeMonitoring || !_settings.MonitorHarmonyOverlaps || snap == null)
        {
            RuntimeOverlapsList.ItemsSource = Array.Empty<object>();
            NoRuntimeOverlapsText.Visibility = Visibility.Visible;
            NoRuntimeOverlapsText.Text = !_settings.EnableRuntimeMonitoring
                ? "运行期监控已关闭"
                : !_settings.MonitorHarmonyOverlaps
                    ? "Harmony 补丁栈扫描已关闭（可在「监控设置」中开启）"
                    : "暂无运行期补丁协作数据";
            return;
        }

        string q = (OverlapSearchBox.Text ?? "").Trim();
        bool highOnly = OverlapFilterHigh.IsChecked == true;
        bool highMed = OverlapFilterHighMed.IsChecked == true;

        var rows = snap.RuntimeOverlaps.Where(o =>
        {
            if (highOnly && o.Risk != "high") return false;
            if (highMed && o.Risk != "high" && o.Risk != "medium") return false;
            if (!string.IsNullOrEmpty(q))
            {
                return o.Target.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || o.Owners.Any(owner => owner.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || FriendlyOwnerName(owner).Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            return true;
        }).Select(o => new OverlapRowViewModel(o, o.Owners.Select(FriendlyOwnerName).ToArray(), _settings.ProMode)).ToList();

        RuntimeOverlapsList.ItemsSource = rows;
        NoRuntimeOverlapsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoRuntimeOverlapsText.Text = "无符合筛选条件的协作方法";
    }

    private string FriendlyOwnerName(string owner)
    {
        if (string.IsNullOrWhiteSpace(owner)) return owner;
        if (_guidToName.TryGetValue(owner, out string? name) && !string.IsNullOrWhiteSpace(name))
            return name;
        return owner;
    }

    private void RefreshEventsFiltered(TelemetrySnapshot? snap, List<RuntimeEventSnapshot>? preAggregated = null)
    {
        if (RuntimeEventsList == null) return;
        if (!_settings.EnableRuntimeMonitoring || _settings.EventMonitorMode == EventMonitorMode.Off)
        {
            RuntimeEventsList.ItemsSource = Array.Empty<object>();
            NoRuntimeEventsText.Visibility = Visibility.Visible;
            NoRuntimeEventsText.Text = !_settings.EnableRuntimeMonitoring
                ? "运行期监控已暂停"
                : "运行期异常信号捕获已关闭（可在「监控设置」中按需开启）";
            return;
        }

        string q = (EventSearchBox.Text ?? "").Trim();
        bool errOnly = EventFilterErr.IsChecked == true;
        bool warnOnly = EventFilterWarn.IsChecked == true;

        var source = preAggregated ?? GetFilteredAggregatedEvents(snap);
        var events = source.Where(ev =>
        {
            bool isErr = ev.Level == "Fatal" || ev.Level == "Error";
            if (errOnly && !isErr) return false;
            if (warnOnly && isErr) return false;
            if (!string.IsNullOrEmpty(q))
            {
                return ev.Source.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || ev.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || ev.Message.Contains(q, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }).AsEnumerable().Reverse().Select(e => new EventRowViewModel(e)).ToList();

        RuntimeEventsList.ItemsSource = events;
        NoRuntimeEventsText.Visibility = events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoRuntimeEventsText.Text = "当前条件下未捕获运行期异常信号";
    }

    private List<RuntimeEventSnapshot> GetFilteredAggregatedEvents(TelemetrySnapshot? snap)
    {
        var list = new List<RuntimeEventSnapshot>();
        if (!_settings.EnableRuntimeMonitoring || _settings.EventMonitorMode == EventMonitorMode.Off || snap == null || snap.RuntimeEvents.Count == 0)
            return list;

        int startIdx = _clearedEventTotal <= snap.RuntimeEvents.Count ? _clearedEventTotal : 0;
        var indexByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = startIdx; i < snap.RuntimeEvents.Count; i++)
        {
            var ev = snap.RuntimeEvents[i];
            bool isErr = ev.Level == "Fatal" || ev.Level == "Error";
            if (_settings.EventMonitorMode == EventMonitorMode.ErrorsOnly && !isErr)
                continue;

            string key = $"{ev.Level}\n{ev.Source}\n{ev.Category}\n{ev.Message}";
            if (_mutedEventKeys.Contains(key)) continue;

            int inc = Math.Max(1, ev.Count);
            if (indexByKey.TryGetValue(key, out int idx))
            {
                list[idx].Count += inc;
                list[idx].TimeUtc = ev.TimeUtc;
            }
            else
            {
                indexByKey[key] = list.Count;
                list.Add(new RuntimeEventSnapshot
                {
                    TimeUtc = ev.TimeUtc,
                    Level = ev.Level,
                    Source = ev.Source,
                    Category = ev.Category,
                    Message = ev.Message,
                    Count = inc
                });
            }
        }
        return list;
    }

    private static string BuildTimingsSig(TelemetrySnapshot? snap)
    {
        if (snap == null || snap.PluginTimings.Count == 0) return "";
        var last = snap.PluginTimings[^1];
        return $"{snap.PluginTimings.Count}|{last.Name}|{last.DurationMs:0.#}|{last.Status}";
    }

    private static string BuildOverlapsSig(TelemetrySnapshot? snap)
    {
        if (snap == null || snap.RuntimeOverlaps.Count == 0) return "";
        var first = snap.RuntimeOverlaps[0];
        var last = snap.RuntimeOverlaps[^1];
        return $"{snap.RuntimeOverlaps.Count}|{first.Target}|{last.Target}|{snap.RuntimeOverlaps.Sum(o => o.Prefixes + o.Postfixes + o.Transpilers)}";
    }

    private static string BuildEventsSig(TelemetrySnapshot? snap)
    {
        if (snap == null || snap.RuntimeEvents.Count == 0) return "";
        var last = snap.RuntimeEvents[^1];
        int totalCount = snap.RuntimeEvents.Sum(e => Math.Max(1, e.Count));
        return $"{snap.RuntimeEvents.Count}|{totalCount}|{last.TimeUtc}|{last.Message}";
    }

    private static string FormatLocalTime(string utcText)
    {
        if (DateTimeOffset.TryParse(utcText, out var dto))
            return dto.ToLocalTime().ToString("HH:mm:ss");
        return utcText ?? "";
    }

    private void RefreshModListView(bool preserveScroll = false)
    {
        double savedOffset = 0;
        ScrollViewer? sv = preserveScroll ? FindDescendant<ScrollViewer>(ModListBox) : null;
        if (sv != null) savedOffset = sv.VerticalOffset;

        string q = (SearchBox.Text ?? "").Trim();
        bool showEnabled = FilterEnabled.IsChecked == true;
        bool showDisabled = FilterDisabled.IsChecked == true;
        bool showConflicts = FilterConflicts.IsChecked == true;

        if (ClearSearchBtn != null)
            ClearSearchBtn.Visibility = string.IsNullOrEmpty(q) ? Visibility.Collapsed : Visibility.Visible;

        var orderLookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _stableOrderKeys.Count; i++)
            orderLookup[_stableOrderKeys[i]] = i;

        var allRows = _allMods
            .Select(m =>
            {
                bool staged = _stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled;
                bool isNew = _newlyInstalledKeys.Contains(m.Key);
                bool hasCfg = !string.IsNullOrWhiteSpace(m.Guid)
                    && GameLocator.IsValidGameRoot(_settings.GameRoot)
                    && File.Exists(Path.Combine(GameLocator.GetConfigDir(_settings.GameRoot), m.Guid + ".cfg"));
                return new ModRowViewModel(
                    m,
                    staged,
                    isNew,
                    _isDraftMode,
                    _settings.ProMode,
                    _expandedModKeys.Contains(m.Key),
                    hasCfg,
                    indented: false);
            })
            .Where(vm =>
            {
                if (showEnabled && !vm.StagedEnabled) return false;
                if (showDisabled && vm.StagedEnabled) return false;
                if (showConflicts && !vm.HasConflict) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    return vm.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || vm.Entry.Guid.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || vm.Entry.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase);
                }
                return true;
            })
            .OrderByDescending(vm => vm.IsNewlyInstalled)
            .ThenBy(vm => orderLookup.TryGetValue(vm.Entry.Key, out int idx) ? idx : int.MaxValue)
            .ToList();

        var displayItems = new List<object>(allRows.Count + 8);
        bool useGrouping = _settings.GroupByFolder && string.IsNullOrEmpty(q);

        if (useGrouping)
        {
            // Count mods per top-level folder (only folders with >= 2 mods become collapsible groups)
            var folderCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in allRows)
            {
                string? folder = ModScanner.GetTopFolderSegment(row.Entry.RelativePath);
                if (!string.IsNullOrEmpty(folder))
                    folderCounts[folder] = folderCounts.TryGetValue(folder, out int c) ? c + 1 : 1;
            }

            var groupedBuckets = new Dictionary<string, List<ModRowViewModel>>(StringComparer.OrdinalIgnoreCase);
            var looseRows = new List<ModRowViewModel>();

            foreach (var row in allRows)
            {
                string? folder = ModScanner.GetTopFolderSegment(row.Entry.RelativePath);
                if (!string.IsNullOrEmpty(folder) && folderCounts.TryGetValue(folder, out int cnt) && cnt >= 2)
                {
                    if (!groupedBuckets.TryGetValue(folder, out var bucket))
                        groupedBuckets[folder] = bucket = new List<ModRowViewModel>();
                    row.SetIndented(true);
                    bucket.Add(row);
                }
                else
                {
                    row.SetIndented(false);
                    looseRows.Add(row);
                }
            }

            foreach (var kv in groupedBuckets.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                string folderName = kv.Key;
                var mods = kv.Value;
                bool isCollapsed = _collapsedFolders.Contains(folderName);
                int onCount = mods.Count(m => m.StagedEnabled);
                displayItems.Add(new ModGroupHeaderViewModel(folderName, onCount, mods.Count, isCollapsed, mods.Select(m => m.Entry.Key).ToList(), mods));
                if (!isCollapsed)
                    displayItems.AddRange(mods);
            }

            displayItems.AddRange(looseRows);
            UpdateCollapseAllButtonText(groupedBuckets.Keys);
        }
        else
        {
            foreach (var row in allRows)
            {
                row.SetIndented(false);
                displayItems.Add(row);
            }
        }

        _modListItems.Clear();
        foreach (var item in displayItems)
            _modListItems.Add(item);
        EmptyModsHint.Visibility = _modListItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Live counts on filter chips
        int total = _allMods.Count;
        int enabledCount = _allMods.Count(m => _stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled);
        int disabledCount = total - enabledCount;
        int conflictCount = _allMods.Count(m => m.ConflictSeverity >= ConflictSeverity.Warning);

        FilterAll.Content = $"全部 {total}";
        FilterEnabled.Content = $"已启用 {enabledCount}";
        FilterDisabled.Content = $"已停用 {disabledCount}";
        FilterConflicts.Content = conflictCount > 0 ? $"需处理 {conflictCount}" : "需处理";

        FooterCountText.Text = _settings.ProMode
            ? $"MODS: {total}  |  ACTIVE: {enabledCount}  |  ISSUES: {conflictCount}"
            : $"已启用 {enabledCount} / {total} 个模组";
        _modsDirty = false;

        if (sv != null && savedOffset > 0)
        {
            ModListBox.UpdateLayout();
            sv.ScrollToVerticalOffset(Math.Min(savedOffset, sv.ScrollableHeight));
        }
    }

    private void UpdateCollapseAllButtonText(IEnumerable<string> folderNames)
    {
        var folders = folderNames.ToList();
        if (folders.Count == 0)
        {
            ToggleCollapseAllBtn.Visibility = Visibility.Collapsed;
            return;
        }
        ToggleCollapseAllBtn.Visibility = Visibility.Visible;
        bool allCollapsed = folders.All(f => _collapsedFolders.Contains(f));
        ToggleCollapseAllBtn.Content = allCollapsed ? "全部展开" : "全部折叠";
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null) return null;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private async void PollGameProcessAsync()
    {
        if (_pollingProcess) return;
        _pollingProcess = true;
        try
        {
            bool running = await Task.Run(ModLoaderBridge.IsGameRunning);
            if (running != _gameRunning)
            {
                _gameRunning = running;
                UpdateLoaderPillUi();
            }
        }
        finally
        {
            _pollingProcess = false;
        }
    }

    private void UpdateLoaderPillUi()
    {
        bool valid = GameLocator.IsValidGameRoot(_settings.GameRoot);
        bool embedded = ModLoaderBridge.HasEmbeddedModLoader();
        bool pro = _settings.ProMode;
        SyncLoaderButton.IsEnabled = valid && embedded && !_gameRunning;
        SyncLoaderButton.ToolTip = _gameRunning ? "请退出游戏后再同步前置组件。" : null;
        if (!valid)
        {
            LoaderDot.Fill = ThemeManager.AccentCrimson;
            LoaderStatusText.Text = pro ? "MODLOADER: 需选游戏目录" : "需选游戏目录";
            SystemLoaderDetailText.Text = "未定位到有效游戏目录。";
            SystemPipeDetailText.Text = "PIPE: -";
            return;
        }

        var info = ModLoaderBridge.InspectModLoader(_settings.GameRoot);
        string pipe = ModLoaderBridge.ComputePipeName(_settings.GameRoot);
        SystemPipeDetailText.Text = $"PIPE: {pipe}  |  CACHE: BepInEx\\cache\\dden-loader-telemetry.json";

        if (!embedded)
        {
            LoaderDot.Fill = ThemeManager.AccentAmber;
            LoaderStatusText.Text = pro
                ? (info.Installed ? $"MODLOADER {info.InstalledVersion} · 无内置版本" : "MODLOADER: 未安装")
                : (info.Installed ? "预加载器已安装" : "预加载器未安装");
            SystemLoaderDetailText.Text = "当前管理器未嵌入 ModLoader，无法核对或同步。";
            SyncLoaderButton.Content = "无内置 ModLoader";
        }
        else if (!info.Installed)
        {
            LoaderDot.Fill = ThemeManager.AccentAmber;
            LoaderStatusText.Text = pro ? "MODLOADER: 未安装（点击同步）" : "预加载器未安装";
            SystemLoaderDetailText.Text = "尚未安装 DDEN.ModLoader.dll，点击右侧按钮一键部署。";
            SyncLoaderButton.Content = "安装预加载器";
        }
        else if (!info.UpToDate)
        {
            LoaderDot.Fill = ThemeManager.AccentAmber;
            LoaderStatusText.Text = pro ? $"MODLOADER {info.InstalledVersion} (有新版可同步)" : "预加载器可更新";
            SystemLoaderDetailText.Text = $"已安装 v{info.InstalledVersion}，与当前内置版本不同，建议点击同步。";
            SyncLoaderButton.Content = "同步最新版";
        }
        else
        {
            LoaderDot.Fill = _gameRunning ? ThemeManager.AccentPrimary : ThemeManager.AccentMint;
            LoaderStatusText.Text = pro
                ? (_gameRunning ? $"MODLOADER {info.InstalledVersion} · RUNNING" : $"MODLOADER {info.InstalledVersion} · LINKED")
                : (_gameRunning ? "游戏运行中" : "预加载器已就绪");
            SystemLoaderDetailText.Text = $"已就绪：v{info.InstalledVersion}（与内置版本一致）。";
            SyncLoaderButton.Content = "重新同步";
        }
    }

    // ===== Folder Group Controls =====
    private void OnGroupHeaderClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.Tag is not ModGroupHeaderViewModel group) return;

        bool nowCollapsed = !group.IsCollapsed;
        group.IsCollapsed = nowCollapsed;
        if (nowCollapsed)
            _collapsedFolders.Add(group.FolderName);
        else
            _collapsedFolders.Remove(group.FolderName);
        PersistCollapsedFolders();

        int idx = _modListItems.IndexOf(group);
        if (idx >= 0)
        {
            if (nowCollapsed)
            {
                while (idx + 1 < _modListItems.Count && _modListItems[idx + 1] is ModRowViewModel)
                    _modListItems.RemoveAt(idx + 1);
            }
            else
            {
                for (int i = 0; i < group.Children.Count; i++)
                    _modListItems.Insert(idx + 1 + i, group.Children[i]);
            }
        }

        UpdateCollapseAllButtonText(_modListItems.OfType<ModGroupHeaderViewModel>().Select(g => g.FolderName));
    }

    private void OnGroupQuickToggleClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModGroupHeaderViewModel group) return;
        bool enableAll = group.EnabledCount < group.TotalCount;

        if (_isDraftMode)
        {
            foreach (string key in group.ModKeys)
                _stagedStates[key] = enableAll;
            UpdatePendingDeployBanner();
            RefreshModListView(preserveScroll: true);
            FooterStatusText.Text = $"[草稿] {(enableAll ? "待启用" : "待停用")}分组「{group.FolderName}」";
            return;
        }

        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("请先关闭游戏后再批量切换模组。", "游戏运行中", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int changed = 0;
        foreach (string key in group.ModKeys)
        {
            var entry = _allMods.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
            if (entry == null || entry.Enabled == enableAll) continue;
            ModToggleService.SetEnabled(_settings.GameRoot, entry, enableAll, _settings.DeployMode);
            changed++;
        }
        ReloadAll($"{(enableAll ? "已启用" : "已停用")}分组「{group.FolderName}」（{changed} 项）");
    }

    private void OnToggleGroupModeClick(object sender, RoutedEventArgs e)
    {
        _settings.GroupByFolder = !_settings.GroupByFolder;
        SettingsStore.Save(_settings);
        SyncSettingsControls();
        RefreshModListView(preserveScroll: true);
    }

    private void OnToggleCollapseAllClick(object sender, RoutedEventArgs e)
    {
        var folders = _allMods
            .Select(m => ModScanner.GetTopFolderSegment(m.RelativePath))
            .Where(f => !string.IsNullOrEmpty(f))
            .GroupBy(f => f!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= 2)
            .Select(g => g.Key)
            .ToList();

        bool allCollapsed = folders.All(f => _collapsedFolders.Contains(f));
        _collapsedFolders.Clear();
        if (!allCollapsed)
        {
            foreach (string f in folders) _collapsedFolders.Add(f);
        }
        PersistCollapsedFolders();
        RefreshModListView(preserveScroll: true);
    }

    private void PersistCollapsedFolders()
    {
        _settings.CollapsedFolders = _collapsedFolders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        SettingsStore.Save(_settings);
    }

    // ===== Preset Controls =====
    private void OnPresetSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || _suppressPresetCombo) return;
        if (PresetComboBox.SelectedItem is not ModPreset preset) return;

        var plan = PresetStore.ComputePresetStage(preset, _allMods);
        StagePresetPlan(preset, plan);
        FooterStatusText.Text = $"已加载预设「{preset.Name}」草稿：待启用 {plan.ToEnableCount}，待停用 {plan.ToDisableCount}，新装 {plan.NewlyInstalledKeys.Count}";
    }

    private void OnSavePresetClick(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null)
        {
            OnManagePresetsClick(sender, e);
            return;
        }

        PresetStore.UpdateFromMods(_activePreset, _allMods, m =>
            _stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled);
        PresetStore.Save(_presetStore);

        _newlyInstalledKeys.Clear();
        RefreshModListView(preserveScroll: true);
        UpdatePendingDeployBanner();
        UpdatePresetDirtyUi();
        FooterStatusText.Text = $"已将当前状态保存至预设「{_activePreset.Name}」。";
    }

    private void OnRevertToPresetClick(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null) return;
        var plan = PresetStore.ComputePresetStage(_activePreset, _allMods);
        StagePresetPlan(_activePreset, plan);
        FooterStatusText.Text = $"已生成「{_activePreset.Name}」还原草稿，点击「部署到游戏目录」生效。";
    }

    private void OnManagePresetsClick(object sender, RoutedEventArgs e)
    {
        var dlg = new PresetManagerDialog(_presetStore, _allMods, _stagedStates, _activePreset?.Id ?? "")
        {
            Owner = this
        };
        bool? ok = dlg.ShowDialog();

        _suppressPresetCombo = true;
        try
        {
            PresetComboBox.ItemsSource = null;
            PresetComboBox.ItemsSource = _presetStore.Presets;
            var target = _presetStore.Presets.FirstOrDefault(p => p.Id == (dlg.RequestedSelectPresetId ?? _activePreset?.Id))
                ?? _presetStore.Presets.FirstOrDefault();
            PresetComboBox.SelectedItem = target;
            _activePreset = target;
        }
        finally
        {
            _suppressPresetCombo = false;
        }

        if (ok == true && !string.IsNullOrEmpty(dlg.RequestedSelectPresetId))
        {
            var chosen = _presetStore.Presets.FirstOrDefault(p => p.Id == dlg.RequestedSelectPresetId);
            if (chosen != null)
                StagePresetPlan(chosen, PresetStore.ComputePresetStage(chosen, _allMods));
        }
        UpdatePresetDirtyUi();
    }

    private void OnStageDisableAllClick(object sender, RoutedEventArgs e)
    {
        var temp = new ModPreset
        {
            Id = _activePreset?.Id ?? "",
            Name = "纯原版草稿（全停用）",
            ProtectModLoader = true,
            EnabledModKeys = new List<string>(),
            KnownModKeys = _allMods.Select(m => m.Key).ToList()
        };
        _isDraftMode = true;
        var plan = PresetStore.ComputePresetStage(temp, _allMods);
        _stagedStates = plan.StagedStates;
        _newlyInstalledKeys = plan.NewlyInstalledKeys;
        UpdatePendingDeployBanner();
        RefreshModListView(preserveScroll: true);
        FooterStatusText.Text = "已生成「全停用草稿」（尚未写入磁盘，点击「部署到游戏目录」应用）。";
    }

    private void OnDiscardDraftClick(object sender, RoutedEventArgs e)
    {
        _isDraftMode = false;
        _stagedStates = BuildLiveStateMap(_allMods);
        EnsurePresetsAndStage(clearDraft: true);
        RefreshModListView(preserveScroll: true);
        FooterStatusText.Text = "已放弃待部署切换，恢复显示当前真实状态。";
    }

    private void OnDeployPresetClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("检测到游戏正在运行，请先关闭游戏后再执行预设部署。", "请先关闭游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var res = PresetStore.DeployStagedPlan(_settings.GameRoot, _allMods, _stagedStates, _activePreset, _settings.DeployMode);
            if (!res.Success)
            {
                MessageBox.Show(res.Message, "部署失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            PresetStore.Save(_presetStore);
            _isDraftMode = false;
            _newlyInstalledKeys.Clear();
            ReloadAll(res.Message);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"部署预设失败：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadAll();
        }
    }

    // ===== Navigation, Monitor Controls, Theme, Grouping & ProMode =====
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || ModMatrixPanel == null || DiagnosticsPanel == null || SystemPanel == null) return;
        ModMatrixPanel.Visibility = NavMods.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsPanel.Visibility = NavDiagnostics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SystemPanel.Visibility = NavSystem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (ModMatrixPanel.Visibility == Visibility.Visible && _modsDirty)
            RefreshModListView(preserveScroll: true);
        if (DiagnosticsPanel.Visibility == Visibility.Visible && _diagDirty)
            RefreshRuntimeLists(_telemetry, force: true);
    }

    private void OnLoaderPillClick(object sender, MouseButtonEventArgs e) => NavSystem.IsChecked = true;
    private void OnDeployQuietClick(object sender, MouseButtonEventArgs e) => NavSystem.IsChecked = true;

    private void OnToggleMonitorPanelClick(object sender, RoutedEventArgs e)
    {
        _monitorPanelExpanded = !_monitorPanelExpanded;
        ApplyProModeVisuals();
    }

    private void OnToggleStaticHarmonyClick(object sender, RoutedEventArgs e)
    {
        _showStaticHarmony = !_showStaticHarmony;
        RefreshStaticIssuesView();
    }

    private void OnExecuteIssueActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not IssueRowViewModel vm || !vm.HasAction) return;
        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("请先关闭游戏后再执行自动修复。", "游戏运行中", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var target = _allMods.FirstOrDefault(m => string.Equals(m.Key, vm.Issue.ActionTargetKey, StringComparison.OrdinalIgnoreCase));
        if (target == null) return;

        bool enable = vm.Issue.ActionType == "ENABLE_MOD";
        try
        {
            ModToggleService.SetEnabled(_settings.GameRoot, target, enable, _settings.DeployMode);
            ReloadAll($"{(enable ? "已启用" : "已停用")}：{target.Name}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"操作失败：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadAll();
        }
    }

    private void OnDiagTabChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || DiagStaticView == null || DiagOverlapsView == null || DiagEventsView == null) return;
        DiagStaticView.Visibility = DiagTabStatic.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiagOverlapsView.Visibility = DiagTabOverlaps.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiagEventsView.Visibility = DiagTabEvents.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnDiagFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        if (DiagStaticView.Visibility == Visibility.Visible)
        {
            if (StaticSearchPlaceholder != null)
                StaticSearchPlaceholder.Visibility = string.IsNullOrEmpty(StaticSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RefreshStaticIssuesView();
        }
        else if (DiagOverlapsView.Visibility == Visibility.Visible)
        {
            if (OverlapSearchPlaceholder != null)
                OverlapSearchPlaceholder.Visibility = string.IsNullOrEmpty(OverlapSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RefreshOverlapsFiltered(_telemetry);
        }
        else if (DiagEventsView.Visibility == Visibility.Visible)
        {
            if (EventSearchPlaceholder != null)
                EventSearchPlaceholder.Visibility = string.IsNullOrEmpty(EventSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RefreshEventsFiltered(_telemetry);
        }
    }

    private void OnMonitorSwitchChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        _settings.EnableRuntimeMonitoring = MonitorMasterCheck.IsChecked == true;
        _settings.MonitorHarmonyOverlaps = MonitorOverlapsCheck.IsChecked == true;
        SettingsStore.Save(_settings);

        if (_settings.EnableRuntimeMonitoring && GameLocator.IsValidGameRoot(_settings.GameRoot))
            _bridge.StartWatching(_settings.GameRoot);
        else
            _bridge.StopWatching();

        UpdateEventModeBadge();
        ApplyTelemetry(_telemetry, forceRefresh: true);
        FooterStatusText.Text = _settings.EnableRuntimeMonitoring
            ? "已开启运行期监控（部分采集开关将于下次启动游戏时生效）。"
            : "已暂停运行期遥测监控。";
    }

    private void OnEventModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        _settings.EventMonitorMode = RadioEventOff.IsChecked == true ? EventMonitorMode.Off
            : RadioEventAll.IsChecked == true ? EventMonitorMode.All
            : EventMonitorMode.ErrorsOnly;
        SettingsStore.Save(_settings);
        UpdateEventModeBadge();
        UpdateKpiAndNavBadge(_telemetry, GetFilteredAggregatedEvents(_telemetry));
        RefreshEventsFiltered(_telemetry);
        FooterStatusText.Text = $"异常捕获模式已切换为「{EventModeBadgeText.Text}」。";
    }

    private void OnListPrefChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        bool prevDefault = _settings.CollapseGroupsByDefault;
        _settings.GroupByFolder = GroupByFolderCheck.IsChecked == true;
        _settings.CollapseGroupsByDefault = CollapseGroupsDefaultCheck.IsChecked == true;

        if (!prevDefault && _settings.CollapseGroupsByDefault)
        {
            foreach (var g in _allMods.Select(m => ModScanner.GetTopFolderSegment(m.RelativePath))
                         .Where(f => !string.IsNullOrEmpty(f))
                         .GroupBy(f => f!, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() >= 2))
            {
                _collapsedFolders.Add(g.Key);
            }
            _settings.CollapsedFolders = _collapsedFolders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        SettingsStore.Save(_settings);
        ApplyProModeVisuals();
        RefreshModListView(preserveScroll: true);
    }

    private void OnProModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        _settings.ProMode = ProModeCheck.IsChecked == true;
        SettingsStore.Save(_settings);
        ApplyProModeVisuals();
        UpdateLoaderPillUi();
        RefreshModListView(preserveScroll: true);
        RefreshStaticIssuesView();
        RefreshRuntimeLists(_telemetry, force: true);
        FooterStatusText.Text = _settings.ProMode ? "已开启专业模式（显示完整技术信息）。" : "已关闭专业模式（恢复简洁视图）。";
    }

    private void OnThemeRadioChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        if (!Enum.TryParse<AppTheme>(tag, out var theme)) return;

        _settings.Theme = theme;
        SettingsStore.Save(_settings);
        ThemeManager.ApplyTheme(theme);

        GameStateDot.Fill = GameLocator.IsValidGameRoot(_settings.GameRoot) ? ThemeManager.AccentMint : ThemeManager.AccentCrimson;
        UpdateLoaderPillUi();
        UpdateEventModeBadge();
        UpdateKpiAndNavBadge(_telemetry, GetFilteredAggregatedEvents(_telemetry));
        RefreshModListView(preserveScroll: true);
        RefreshStaticIssuesView();
        RefreshRuntimeLists(_telemetry, force: true);
        FooterStatusText.Text = $"已切换主题：{rb.Content}";
    }

    private void OnScaleRadioChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        if (!int.TryParse(tag, out int pct)) return;

        pct = ThemeManager.ClampScalePercent(pct);
        _settings.UiScalePercent = pct;
        SettingsStore.Save(_settings);
        ThemeManager.ApplyScale(pct);
        ThemeManager.UpdateWindowChromeCaption(this, 46, pct);
        CurrentScaleText.Text = $"当前缩放：{pct}%";
        FooterStatusText.Text = $"已调整界面缩放为 {pct}%";
    }

    private void OnOverlapSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || RuntimeOverlapsList.SelectedItem is not OverlapRowViewModel vm) return;
        var sb = new StringBuilder();
        sb.AppendLine($"目标方法：{vm.Ov.Target}");
        sb.AppendLine($"补丁计数：前置 {vm.Ov.Prefixes} / 后置 {vm.Ov.Postfixes} / 字节码 {vm.Ov.Transpilers}");
        sb.AppendLine();
        sb.AppendLine($"参与协作的模组（{vm.Ov.Owners.Length}）：");
        foreach (string owner in vm.Ov.Owners)
        {
            string friendly = FriendlyOwnerName(owner);
            sb.AppendLine(string.Equals(friendly, owner, StringComparison.Ordinal)
                ? $"  • {owner}"
                : $"  • {friendly}  ({owner})");
        }
        OverlapDetailBox.Text = sb.ToString().TrimEnd();
    }

    private void OnEventSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || RuntimeEventsList.SelectedItem is not EventRowViewModel vm) return;
        EventDetailBox.Text = $"[{vm.Ev.Level}/{vm.Ev.Category}] {vm.Ev.Source} @ {FormatLocalTime(vm.Ev.TimeUtc)} (累计 x{Math.Max(1, vm.Ev.Count)})\n\n{vm.Ev.Message}";
    }

    private void OnClearEventsClick(object sender, RoutedEventArgs e)
    {
        _clearedEventTotal = _telemetry?.RuntimeEvents.Count ?? 0;
        var agg = GetFilteredAggregatedEvents(_telemetry);
        UpdateKpiAndNavBadge(_telemetry, agg);
        RefreshEventsFiltered(_telemetry, agg);
        FooterStatusText.Text = "已清空当前异常显示列表。";
    }

    private void OnMuteSelectedEventClick(object sender, RoutedEventArgs e)
    {
        if (RuntimeEventsList.SelectedItem is not EventRowViewModel vm)
        {
            MessageBox.Show("请先选中一条重复异常记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _mutedEventKeys.Add(vm.EventKey);
        var agg = GetFilteredAggregatedEvents(_telemetry);
        UpdateKpiAndNavBadge(_telemetry, agg);
        RefreshEventsFiltered(_telemetry, agg);
        FooterStatusText.Text = "已静音所选异常信号。";
    }

    private void OnResetMutedEventsClick(object sender, RoutedEventArgs e)
    {
        _mutedEventKeys.Clear();
        _clearedEventTotal = 0;
        var agg = GetFilteredAggregatedEvents(_telemetry);
        UpdateKpiAndNavBadge(_telemetry, agg);
        RefreshEventsFiltered(_telemetry, agg);
        FooterStatusText.Text = "已恢复全部异常信号显示。";
    }

    private void OnCopySingleEventClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(EventDetailBox.Text))
        {
            Clipboard.SetText(EventDetailBox.Text);
            FooterStatusText.Text = "已复制该条异常详情到剪贴板。";
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshModListView(preserveScroll: false);
    }

    private void OnClearSearchClick(object sender, RoutedEventArgs e) => SearchBox.Text = "";

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || ModListBox == null) return;
        RefreshModListView(preserveScroll: false);
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => ReloadAll("已重新扫描模组目录。");
    private void OnRefreshTelemetryClick(object sender, RoutedEventArgs e) => ApplyTelemetry(_bridge.ReadCacheSnapshot(_settings.GameRoot), forceRefresh: true);

    private void OnToggleDeployModeClick(object sender, RoutedEventArgs e)
    {
        DeployMode next = _settings.DeployMode == DeployMode.StandardReplace
            ? DeployMode.HardlinkLibrary
            : DeployMode.StandardReplace;
        _ = SwitchDeployModeAsync(next);
    }

    private void OnDeployRadioChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents || RadioDeployHardlink == null || RadioDeployReplace == null) return;
        DeployMode next = RadioDeployHardlink.IsChecked == true ? DeployMode.HardlinkLibrary : DeployMode.StandardReplace;
        _ = SwitchDeployModeAsync(next);
    }

    private async Task SwitchDeployModeAsync(DeployMode targetMode)
    {
        if (_switchingDeployMode || _settings.DeployMode == targetMode)
        {
            SyncSettingsControls();
            return;
        }

        if (GameLocator.IsValidGameRoot(_settings.GameRoot) && ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("检测到游戏正在运行，请先关闭游戏后再切换部署模式。", "请先关闭游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
            SyncSettingsControls();
            return;
        }

        if (targetMode == DeployMode.HardlinkLibrary
            && GameLocator.IsValidGameRoot(_settings.GameRoot)
            && !HardlinkUtil.IsSameVolume(_settings.GameRoot, ManagerPaths.LibraryRoot))
        {
            var crossConfirm = MessageBox.Show(
                $"游戏目录（{Path.GetPathRoot(_settings.GameRoot)}）与管理器数据目录（{Path.GetPathRoot(ManagerPaths.LibraryRoot)}）不在同一磁盘分区，无法创建零占用硬链接。\n\n是否仍切换为镜像库模式（自动使用复制维护镜像）？",
                "跨分区提示",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (crossConfirm != MessageBoxResult.Yes)
            {
                SyncSettingsControls();
                return;
            }
        }

        _switchingDeployMode = true;
        try
        {
            string note;
            if (GameLocator.IsValidGameRoot(_settings.GameRoot))
            {
                FooterStatusText.Text = targetMode == DeployMode.HardlinkLibrary
                    ? "正在建立镜像库与 NTFS 硬链接..."
                    : "正在迁回目录替换模式...";
                string root = _settings.GameRoot;
                var res = await Task.Run(() => HardlinkLibraryService.SwitchMode(root, targetMode));
                if (!res.Success)
                {
                    MessageBox.Show(res.Message, "切换部署模式失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    SyncSettingsControls();
                    return;
                }
                note = res.Message;
            }
            else
            {
                note = targetMode == DeployMode.HardlinkLibrary ? "已切换为硬链接镜像库" : "已切换为目录替换";
            }

            _settings.DeployMode = targetMode;
            SettingsStore.Save(_settings);
            SyncSettingsControls();
            ReloadAll(note);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"切换部署模式异常：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
            SyncSettingsControls();
        }
        finally
        {
            _switchingDeployMode = false;
        }
    }

    private async void OnSyncLibraryClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot)) return;
        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("请先关闭游戏后再同步镜像库。", "请先关闭游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string root = _settings.GameRoot;
        var res = await Task.Run(() => HardlinkLibraryService.SyncMirror(root));
        ReloadAll(res.Message);
    }

    private void OnOpenLibraryDirClick(object sender, RoutedEventArgs e) => OpenExistingFolder(ManagerPaths.LibraryRoot);

    private void OnSuppressSplashChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        _settings.SuppressNativeSplashWhenLaunched = SuppressSplashCheckBox.IsChecked == true;
        SettingsStore.Save(_settings);
    }

    // ===== Mod Operations (In-Place Toggle, Expand, Config, Recycle Bin) =====
    private void OnModRowClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.Tag is not ModRowViewModel vm) return;
        ToggleExpandRowInPlace(vm);
    }

    private void OnToggleModExpandClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        ToggleExpandRowInPlace(vm);
    }

    private void ToggleExpandRowInPlace(ModRowViewModel vm)
    {
        bool nowExpanded = !vm.IsExpanded;
        vm.IsExpanded = nowExpanded;
        if (nowExpanded)
            _expandedModKeys.Add(vm.Entry.Key);
        else
            _expandedModKeys.Remove(vm.Entry.Key);
    }

    private void OnModConflictPillClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        NavDiagnostics.IsChecked = true;
        DiagTabStatic.IsChecked = true;
    }

    private void OnModToggleClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not CheckBox cb || cb.Tag is not ModRowViewModel vm) return;

        if (_isDraftMode)
        {
            bool next = !vm.StagedEnabled;
            _stagedStates[vm.Entry.Key] = next;
            UpdatePendingDeployBanner();
            RefreshModListView(preserveScroll: true);
            FooterStatusText.Text = $"[草稿] {(next ? "待启用" : "待停用")}：{vm.Name}";
            return;
        }

        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("游戏正在运行，请先关闭游戏再启停模组。", "游戏运行中", MessageBoxButton.OK, MessageBoxImage.Warning);
            RefreshModListView(preserveScroll: true);
            return;
        }

        try
        {
            bool target = !vm.Entry.Enabled;
            ModToggleService.SetEnabled(_settings.GameRoot, vm.Entry, target, _settings.DeployMode);

            // In-place refresh: re-scan cached metadata (fast) and keep exact row order & scroll position
            _allMods = ModScanner.ScanAll(_settings.GameRoot, out _hasShared);
            RebuildGuidNameMap();
            _staticIssues = StaticConflictAnalyzer.Analyze(_allMods, _hasShared);
            _stagedStates = BuildLiveStateMap(_allMods);
            SyncStableOrder(reset: false);
            UpdatePresetDirtyUi();
            var agg = GetFilteredAggregatedEvents(_telemetry);
            UpdateKpiAndNavBadge(_telemetry, agg);
            RefreshStaticIssuesView();
            RefreshModListView(preserveScroll: true);
            FooterStatusText.Text = $"{(target ? "已启用" : "已停用")}：{vm.Name}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"切换模组状态失败：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadAll();
        }
    }

    private void OnOpenModConfigClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        string cfgPath = Path.Combine(GameLocator.GetConfigDir(_settings.GameRoot), vm.Entry.Guid + ".cfg");
        if (File.Exists(cfgPath))
            Process.Start(new ProcessStartInfo(cfgPath) { UseShellExecute = true });
    }

    private void OnCopyModGuidClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModRowViewModel vm || string.IsNullOrWhiteSpace(vm.Entry.Guid)) return;
        Clipboard.SetText(vm.Entry.Guid);
        FooterStatusText.Text = $"已复制 GUID：{vm.Entry.Guid}";
    }

    private void OnOpenModFolderClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        string target = vm.Entry.FullPath;
        if (File.Exists(target))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target}\"") { UseShellExecute = true });
        else if (Directory.Exists(vm.Entry.UnitPath))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{vm.Entry.UnitPath}\"") { UseShellExecute = true });
    }

    private void OnDeleteModClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        var confirm = MessageBox.Show(
            $"确定将「{vm.Name}」移至 Windows 回收站吗？\n目标：{(vm.Entry.IsFolderUnit ? vm.Entry.UnitPath : vm.Entry.FullPath)}",
            "移至回收站",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            ModToggleService.DeleteMod(_settings.GameRoot, vm.Entry, useRecycleBin: true);
            _expandedModKeys.Remove(vm.Entry.Key);
            ReloadAll($"已移至回收站：{vm.Name}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"移除失败：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ===== Export & Import / Drag & Drop =====
    private void OnExportPackClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "未定位游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var savedProfile = _activePreset?.ExportProfile ?? _presetStore.DefaultExportProfile;
        var dlg = new ExportDialog(
            _settings.GameRoot,
            _activePreset?.Name,
            savedProfile,
            profile =>
            {
                if (_activePreset != null) _activePreset.ExportProfile = profile;
                else _presetStore.DefaultExportProfile = profile;
                PresetStore.Save(_presetStore);
            })
        {
            Owner = this
        };
        dlg.ShowDialog();
    }

    private void OnImportPackageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择模组 .zip / 完整整合包 / .dll 文件",
            Filter = "模组与整合包 (*.zip;*.dll)|*.zip;*.dll|所有文件 (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true) _ = ImportPathsAsync(dlg.FileNames);
    }

    private void OnWindowDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DropOverlay.Visibility = Visibility.Visible;
        }
        else e.Effects = DragDropEffects.None;
    }

    private void OnWindowDragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            _ = ImportPathsAsync(paths);
    }

    private async Task ImportPathsAsync(string[] paths)
    {
        if (paths == null || paths.Length == 0) return;
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "未定位游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        FooterStatusText.Text = $"正在识别包体结构 ({paths.Length} 项)...";
        string gameRoot = _settings.GameRoot;
        DeployMode deployMode = _settings.DeployMode;

        var inspections = await Task.Run(() =>
            paths.Select(p => ZipModInstaller.InspectPackage(gameRoot, p)).ToList());

        var preview = new ImportPreviewDialog(inspections, deployMode, _settings.ProMode) { Owner = this };
        if (preview.ShowDialog() != true)
        {
            FooterStatusText.Text = "已取消导入。";
            return;
        }

        var selectedPlans = preview.SelectedPlans;
        if (selectedPlans.Count == 0)
        {
            FooterStatusText.Text = "未选择可导入的有效包体。";
            return;
        }

        FooterStatusText.Text = "正在部署所选包体...";
        var results = await Task.Run(() =>
        {
            var list = new List<(string Name, InstallResult Result)>();
            foreach (var plan in selectedPlans)
            {
                var res = ZipModInstaller.InstallFromPath(gameRoot, plan.Inspection.SourcePath, plan.Options);
                list.Add((plan.PackageName, res));
            }
            return list;
        });

        int ok = results.Count(r => r.Result.Success);
        var sb = new StringBuilder();
        foreach (var (name, res) in results)
            sb.AppendLine($"• {name}: {res.Message}");

        ReloadAll($"已导入 {ok}/{results.Count} 个包体。");
        if (results.Count > 1 || ok == 0)
            MessageBox.Show(sb.ToString().Trim(), "导入部署结果", MessageBoxButton.OK, ok > 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // ===== Launch & System Actions =====
    private void OnLaunchNormalClick(object sender, RoutedEventArgs e) => LaunchGame(disableMp: false);
    private void OnLaunchSoloClick(object sender, RoutedEventArgs e) => LaunchGame(disableMp: true);

    private void LaunchGame(bool disableMp)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_isDraftMode)
        {
            int pendingDiff = _allMods.Count(m =>
                (_stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled) != m.Enabled);
            if (pendingDiff > 0)
            {
                var choice = MessageBox.Show(
                    $"当前预设「{_activePreset?.Name}」有 {pendingDiff} 项待部署变更。\n是否先部署再启动游戏？\n\n[是] 部署后启动   [否] 忽略草稿直接启动   [取消] 返回",
                    "存在未部署变更",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);
                if (choice == MessageBoxResult.Cancel) return;
                if (choice == MessageBoxResult.Yes)
                {
                    PresetStore.DeployStagedPlan(_settings.GameRoot, _allMods, _stagedStates, _activePreset, _settings.DeployMode);
                    PresetStore.Save(_presetStore);
                    _isDraftMode = false;
                    ReloadAll();
                }
            }
        }

        int hardErrors = _staticIssues.Count(i => i.Severity == ConflictSeverity.Error);
        if (hardErrors > 0)
        {
            var r = MessageBox.Show(
                $"当前存在 {hardErrors} 项阻塞问题（如缺少前置或重复模组），仍要启动游戏吗？",
                "检测到模组问题",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes)
            {
                NavDiagnostics.IsChecked = true;
                DiagTabStatic.IsChecked = true;
                return;
            }
        }

        try
        {
            var res = ModLoaderBridge.LaunchGame(
                _settings.GameRoot,
                disableMp,
                _settings.SuppressNativeSplashWhenLaunched,
                _settings.EventMonitorMode,
                _settings.MonitorHarmonyOverlaps,
                out _);
            FooterStatusText.Text = res.Message;
            PollGameProcessAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"启动游戏失败：{ex.Message}", "DDEN 模组管理器", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnAutoDetectGameRootClick(object sender, RoutedEventArgs e)
    {
        string? detected = GameLocator.AutoDetect();
        if (string.IsNullOrEmpty(detected))
        {
            MessageBox.Show("未能自动探测到游戏目录，请点击「浏览目录」手动选择。", "自动探测", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _settings.GameRoot = detected;
        SettingsStore.Save(_settings);
        ReloadAll("已定位游戏目录：" + detected);
    }

    private void OnBrowseGameRootClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择 Casualties Unknown 游戏根目录" };
        if (dlg.ShowDialog() == true)
        {
            if (!GameLocator.IsValidGameRoot(dlg.FolderName))
            {
                MessageBox.Show($"所选目录内未找到 {GameLocator.ExeName} 或 BepInEx 文件夹。", "目录无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _settings.GameRoot = dlg.FolderName;
            SettingsStore.Save(_settings);
            ReloadAll("已切换游戏目录：" + dlg.FolderName);
        }
    }

    private void OnSyncModLoaderClick(object sender, RoutedEventArgs e)
    {
        var res = ModLoaderBridge.InstallOrUpdateEmbeddedModLoader(_settings.GameRoot, _settings.DeployMode == DeployMode.HardlinkLibrary);
        if (res.Success) ReloadAll(res.Message);
        else MessageBox.Show(res.Message, "预加载器联动", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnOpenPluginsDirClick(object sender, RoutedEventArgs e) => OpenExistingFolder(GameLocator.GetPluginsDir(_settings.GameRoot));
    private void OnOpenPatchersDirClick(object sender, RoutedEventArgs e) => OpenExistingFolder(GameLocator.GetPatchersDir(_settings.GameRoot));
    private void OnOpenLangDirClick(object sender, RoutedEventArgs e) => OpenExistingFolder(GameLocator.GetLangDir(_settings.GameRoot));
    private void OnOpenDataRootClick(object sender, RoutedEventArgs e) => OpenExistingFolder(ManagerPaths.DataRoot);

    private void OnOpenLogFileClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settings.GameRoot)) return;
        string log = Path.Combine(GameLocator.GetBepInExRoot(_settings.GameRoot), "LogOutput.log");
        if (File.Exists(log)) Process.Start(new ProcessStartInfo(log) { UseShellExecute = true });
        else MessageBox.Show("尚未生成 BepInEx/LogOutput.log。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void OpenExistingFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== DDEN ModManager Diagnostics ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
        sb.AppendLine($"GameRoot: {_settings.GameRoot}");
        sb.AppendLine($"DataRoot: {ManagerPaths.DataRoot}");
        sb.AppendLine($"PipeName: {ModLoaderBridge.ComputePipeName(_settings.GameRoot)}");
        sb.AppendLine($"EnabledMods: {_allMods.Count(m => m.Enabled)}/{_allMods.Count}");
        sb.AppendLine("-- Static Issues --");
        foreach (var i in _staticIssues) sb.AppendLine($"[{i.Severity}] {i.Code} {i.Title} :: {i.Detail}");
        if (_telemetry != null)
        {
            sb.AppendLine($"-- Runtime Telemetry ({_telemetry.Stage}, elapsed={_telemetry.ElapsedSec:0.1}s) --");
            foreach (var o in _telemetry.RuntimeOverlaps)
                sb.AppendLine($"[OVERLAP:{o.Risk}] {o.Target} <= {string.Join(", ", o.Owners)} (P:{o.Prefixes}/Post:{o.Postfixes}/T:{o.Transpilers})");
            foreach (var ev in GetFilteredAggregatedEvents(_telemetry))
                sb.AppendLine($"[{FormatLocalTime(ev.TimeUtc)} {ev.Level}/{ev.Category} x{Math.Max(1, ev.Count)}] {ev.Source}: {ev.Message}");
        }
        Clipboard.SetText(sb.ToString());
        FooterStatusText.Text = "诊断报告已复制到剪贴板。";
    }

    // ===== Row ViewModels =====
    public sealed class ModGroupHeaderViewModel : INotifyPropertyChanged
    {
        private bool _isCollapsed;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ModGroupHeaderViewModel(string folderName, int enabledCount, int totalCount, bool isCollapsed, List<string> modKeys, List<ModRowViewModel> children)
        {
            FolderName = folderName;
            EnabledCount = enabledCount;
            TotalCount = totalCount;
            _isCollapsed = isCollapsed;
            ModKeys = modKeys;
            Children = children;
        }

        public string FolderName { get; }
        public int EnabledCount { get; }
        public int TotalCount { get; }
        public bool IsCollapsed
        {
            get => _isCollapsed;
            set
            {
                if (_isCollapsed == value) return;
                _isCollapsed = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCollapsed)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChevronText)));
            }
        }
        public List<string> ModKeys { get; }
        public List<ModRowViewModel> Children { get; }
        public string ChevronText => _isCollapsed ? "▸" : "▾";
        public string CountText => $"已启用 {EnabledCount} / {TotalCount}";
        public string QuickToggleLabel => EnabledCount < TotalCount ? "全部启用" : "全部停用";
    }

    public sealed class ModRowViewModel : INotifyPropertyChanged
    {
        private readonly bool _draftMode;
        private readonly bool _proMode;
        private bool _indented;
        private bool _isExpanded;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ModRowViewModel(
            ModEntry entry,
            bool stagedEnabled,
            bool isNewlyInstalled,
            bool draftMode,
            bool proMode,
            bool isExpanded,
            bool hasConfigFile,
            bool indented)
        {
            Entry = entry;
            StagedEnabled = stagedEnabled;
            IsNewlyInstalled = isNewlyInstalled;
            _draftMode = draftMode;
            _proMode = proMode;
            _isExpanded = isExpanded;
            HasConfigFile = hasConfigFile;
            _indented = indented;
        }

        public void SetIndented(bool indented) => _indented = indented;

        public ModEntry Entry { get; }
        public string Name => Entry.Name;
        public bool StagedEnabled { get; }
        public bool IsNewlyInstalled { get; }
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExpandButtonText)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionsOpacity)));
            }
        }
        public bool HasConfigFile { get; }
        public bool HasGuid => !string.IsNullOrWhiteSpace(Entry.Guid);
        public bool ShowProDetails => _proMode;
        public Thickness RowMargin => _indented ? new Thickness(18, 0, 0, 0) : new Thickness(0);
        public double ActionsOpacity => _isExpanded || _proMode ? 1.0 : 0.32;
        public string ExpandButtonText => _isExpanded ? "收起" : "⋯";

        public bool HasPendingChange => _draftMode && StagedEnabled != Entry.Enabled;
        public string PendingLabel => StagedEnabled ? "待启用" : "待停用";

        public bool ShowKindBadge => _proMode || Entry.Kind == ModKind.Patcher;
        public string KindBadgeText => _proMode ? Entry.KindBadge : "预加载器";
        public bool ShowHardlinkBadge => _proMode && Entry.IsHardlinked;
        public bool HasLiveTiming => Entry.LiveLoadMs.HasValue;
        public bool ShowTimingBadge => _proMode && Entry.LiveLoadMs.HasValue;
        public string LiveTimingText => Entry.LiveLoadMs.HasValue ? $"{Entry.LiveLoadMs.Value:0.#}ms" : "";
        public string LiveTimingDetailText => Entry.LiveLoadMs.HasValue
            ? (Entry.LiveLoadMs.Value >= 100 ? $"{Entry.LiveLoadMs.Value:0.#} ms（偏慢）" : $"{Entry.LiveLoadMs.Value:0.#} ms")
            : "-";

        public string VersionBadge => Entry.Version == "-" ? "" : "v" + Entry.Version;
        public string GuidDisplay => string.IsNullOrWhiteSpace(Entry.Guid) ? "无" : Entry.Guid;
        public string PathDisplay => Entry.RelativePath;
        public string SublineText => string.IsNullOrWhiteSpace(Entry.Guid)
            ? Entry.RelativePath
            : $"{Entry.Guid}  ·  {Entry.RelativePath}";

        public string DependenciesDisplay
        {
            get
            {
                if (Entry.Dependencies.Count == 0) return "依赖：无";
                var hard = Entry.Dependencies.Where(d => !d.IsSoft).Select(d => d.Guid).ToList();
                var soft = Entry.Dependencies.Where(d => d.IsSoft).Select(d => d.Guid).ToList();
                var parts = new List<string>();
                if (hard.Count > 0) parts.Add("必需：" + string.Join("、", hard));
                if (soft.Count > 0) parts.Add("可选：" + string.Join("、", soft));
                return "依赖：" + string.Join("  |  ", parts);
            }
        }

        public bool HasConflict => Entry.ConflictSeverity >= ConflictSeverity.Warning && !string.IsNullOrEmpty(Entry.ConflictSummary);
        public string ConflictShortText => Entry.ConflictSummary;

        public Brush TitleBrush => StagedEnabled ? ThemeManager.TextPrimary : ThemeManager.TextDisabled;
        public Brush StatusLedBrush => !StagedEnabled ? ThemeManager.TextMuted
            : Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.AccentCrimson
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? ThemeManager.AccentAmber
            : ThemeManager.AccentPrimary;
        public Brush LeftStripeBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.AccentCrimson
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? ThemeManager.AccentAmber
            : Brushes.Transparent;
        public Brush CardBorderBrush => IsNewlyInstalled ? ThemeManager.AccentAmber
            : Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.CardBorderError
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? ThemeManager.CardBorderWarn
            : ThemeManager.CardBorderNormal;
        public Brush ConflictBgBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.ConflictBgErr : ThemeManager.ConflictBgWarn;
        public Brush ConflictBorderBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.AccentCrimson : ThemeManager.AccentAmber;
        public Brush ConflictFgBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.AccentCrimson : ThemeManager.AccentAmber;

        public Brush PendingBgBrush => StagedEnabled ? ThemeManager.MintSoftBg : ThemeManager.ConflictBgWarn;
        public Brush PendingBorderBrush => StagedEnabled ? ThemeManager.AccentMint : ThemeManager.AccentAmber;
        public Brush PendingFgBrush => StagedEnabled ? ThemeManager.AccentMint : ThemeManager.AccentAmber;
    }

    private sealed class IssueRowViewModel
    {
        public ConflictIssue Issue { get; }
        private readonly bool _proMode;
        public IssueRowViewModel(ConflictIssue issue, bool proMode)
        {
            Issue = issue;
            _proMode = proMode;
        }
        public string Code => Issue.Code;
        public bool ShowCodeBadge => _proMode || Issue.Severity == ConflictSeverity.Error;
        public string Title => Issue.Title;
        public string Detail => Issue.Detail;
        public string SuggestionText => "建议：" + Issue.Suggestion;
        public bool HasAction => !string.IsNullOrEmpty(Issue.ActionType) && !string.IsNullOrEmpty(Issue.ActionTargetKey);
        public string ActionLabel => Issue.ActionLabel;
        public Brush AccentBrush => Issue.Severity == ConflictSeverity.Error ? ThemeManager.AccentCrimson
            : Issue.Severity == ConflictSeverity.Warning ? ThemeManager.AccentAmber : ThemeManager.AccentPrimary;
        public Brush BorderBrush => Issue.Severity == ConflictSeverity.Error ? ThemeManager.CardBorderError
            : Issue.Severity == ConflictSeverity.Warning ? ThemeManager.CardBorderWarn : ThemeManager.CardBorderNormal;
        public Brush PillBg => Issue.Severity == ConflictSeverity.Error ? ThemeManager.ConflictBgErr : ThemeManager.ConflictBgWarn;
    }

    private sealed class OverlapRowViewModel
    {
        public RuntimeOverlapSnapshot Ov { get; }
        private readonly string[] _friendlyOwners;
        private readonly bool _proMode;
        public OverlapRowViewModel(RuntimeOverlapSnapshot ov, string[] friendlyOwners, bool proMode)
        {
            Ov = ov;
            _friendlyOwners = friendlyOwners;
            _proMode = proMode;
        }
        public string Target => Ov.Target;
        public string FriendlyOwnersText => "协作模组：" + string.Join("、", _friendlyOwners);
        public string CompactStats => _proMode
            ? $"{Ov.Owners.Length} Mods | P:{Ov.Prefixes} Post:{Ov.Postfixes} T:{Ov.Transpilers}"
            : $"{Ov.Owners.Length} 个模组";
        public string RiskText => Ov.Risk == "high" ? "高频" : Ov.Risk == "medium" ? "中频" : "正常";
        public Brush RiskFgBrush => Ov.Risk == "high" ? ThemeManager.AccentAmber : ThemeManager.AccentPrimary;
        public Brush RiskBorderBrush => Ov.Risk == "high" ? ThemeManager.CardBorderWarn : ThemeManager.CardBorderNormal;
        public Brush RiskBgBrush => Ov.Risk == "high" ? ThemeManager.ConflictBgWarn : ThemeManager.MintSoftBg;
    }

    private sealed class EventRowViewModel
    {
        public RuntimeEventSnapshot Ev { get; }
        public EventRowViewModel(RuntimeEventSnapshot ev) => Ev = ev;
        public string EventKey => $"{Ev.Level}\n{Ev.Source}\n{Ev.Category}\n{Ev.Message}";
        public string CompactPrefix => $"[{Ev.Level}] {Ev.Source}";
        public string Message => Ev.Message;
        public bool HasCount => Ev.Count > 1;
        public string CountText => $"×{Ev.Count}";
        public Brush LevelBrush => Ev.Level == "Fatal" || Ev.Level == "Error" ? ThemeManager.AccentCrimson : ThemeManager.AccentAmber;
    }
}
