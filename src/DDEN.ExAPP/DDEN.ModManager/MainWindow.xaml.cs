using System;
using System.Collections.Generic;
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

public partial class MainWindow : Window
{
    private readonly ModLoaderBridge _bridge = new();
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _telemetryCoalesceTimer;
    private ManagerSettings _settings = new();
    private PresetStoreData _presetStore = new();
    private List<ModEntry> _allMods = new();
    private List<ConflictIssue> _staticIssues = new();
    private TelemetrySnapshot? _telemetry;
    private TelemetrySnapshot? _pendingTelemetry;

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

    public MainWindow()
    {
        InitializeComponent();

        _settings = SettingsStore.Load();
        _presetStore = PresetStore.Load();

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
        ReloadAll($"已就绪，便携数据目录：{ManagerPaths.DataRoot}");
    }

    protected override void OnClosed(EventArgs e)
    {
        _telemetryCoalesceTimer.Stop();
        _uiTimer.Stop();
        _bridge.Dispose();
        base.OnClosed(e);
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
            }
            else
            {
                RadioDeployReplace.IsChecked = true;
                DeployModeQuickText.Text = "目录替换";
            }
            SystemGamePathBox.Text = _settings.GameRoot;
            PortableDataPathText.Text = "便携数据目录（配置 / 预设 / 停用库）：" + ManagerPaths.DataRoot;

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
        }
        finally
        {
            _suppressMonitorEvents = false;
        }
    }

    private void UpdateEventModeBadge()
    {
        if (EventModeBadgeText == null) return;
        EventModeBadgeText.Text = !_settings.EnableRuntimeMonitoring ? "监控已暂停"
            : _settings.EventMonitorMode == EventMonitorMode.Off ? "已关闭"
            : _settings.EventMonitorMode == EventMonitorMode.ErrorsOnly ? "仅 Error/Fatal"
            : "全部日志";
        EventModeBadgeText.Foreground = (!_settings.EnableRuntimeMonitoring || _settings.EventMonitorMode == EventMonitorMode.Off)
            ? ThemeManager.TextMuted : ThemeManager.AccentMint;
    }

    private void ReloadAll(string? footerNote = null)
    {
        bool validGame = GameLocator.IsValidGameRoot(_settings.GameRoot);
        GamePathText.Text = validGame ? _settings.GameRoot : "未定位 Casualties Unknown 目录（点击选择）";
        SystemGamePathBox.Text = _settings.GameRoot;
        PortableDataPathText.Text = "便携数据目录（配置 / 预设 / 停用库）：" + ManagerPaths.DataRoot;
        GameStateDot.Fill = validGame ? ThemeManager.AccentMint : ThemeManager.AccentCrimson;

        if (validGame)
        {
            if (_settings.EnableRuntimeMonitoring)
                _bridge.StartWatching(_settings.GameRoot);
            else
                _bridge.StopWatching();

            _allMods = ModScanner.ScanAll(_settings.GameRoot);
            _staticIssues = StaticConflictAnalyzer.Analyze(_allMods);
            _telemetry = _settings.EnableRuntimeMonitoring
                ? (_bridge.ReadCacheSnapshot(_settings.GameRoot) ?? _telemetry)
                : null;
        }
        else
        {
            _bridge.StopWatching();
            _allMods = new();
            _staticIssues = new();
            _telemetry = null;
        }

        EnsurePresetsAndStage(clearDraft: true);

        _lastStageSig = "";
        _lastTimingsSig = "";
        _lastOverlapsSig = "";
        _lastEventsSig = "";

        ApplyTelemetry(_telemetry, forceRefresh: true);
        RefreshStaticIssuesView();
        RefreshModListView();
        UpdateLoaderPillUi();

        if (!string.IsNullOrEmpty(footerNote)) FooterStatusText.Text = footerNote;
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
        RefreshModListView();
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
        if (newCount > 0) parts.Add($"检测到新装模组 {newCount} 项（已置顶并默认关闭）");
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
                TelemetryStageText.Text = "运行期监控已暂停（可点击下方开关重新开启）";
                TelemetryProgressBar.Value = 0;
            }
            else if (snap == null)
            {
                TelemetryStageText.Text = "暂无本次/历史 ModLoader 遥测快照";
                TelemetryProgressBar.Value = 0;
            }
            else
            {
                string pct = snap.Total > 0 ? $" ({snap.Completed}/{snap.Total})" : "";
                string cur = string.IsNullOrWhiteSpace(snap.CurrentPlugin) ? "" : $" · {snap.CurrentPlugin}";
                string stalled = snap.Stalled ? " [疑似卡顿]" : "";
                TelemetryStageText.Text = $"STAGE={snap.Stage}{pct}{cur} · {snap.ElapsedSec:0.1}s{stalled}";
                TelemetryProgressBar.Value = snap.Stage == "Complete"
                    ? 100
                    : snap.Total > 0 ? Math.Clamp(snap.Completed * 100.0 / snap.Total, 5, 98) : 25;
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
                RefreshModListView();
            else
                _modsDirty = true;
        }

        UpdateKpiAndNavBadge(snap);

        string overlapsSig = BuildOverlapsSig(snap);
        string eventsSig = BuildEventsSig(snap);
        bool diagChanged = forceRefresh || overlapsSig != _lastOverlapsSig || eventsSig != _lastEventsSig;

        if (diagChanged)
        {
            if (DiagnosticsPanel.Visibility == Visibility.Visible)
                RefreshRuntimeLists(snap, forceRefresh);
            else
                _diagDirty = true;
        }
    }

    private void UpdateKpiAndNavBadge(TelemetrySnapshot? snap)
    {
        int errors = _staticIssues.Count(i => i.Severity == ConflictSeverity.Error);
        int warns = _staticIssues.Count(i => i.Severity >= ConflictSeverity.Warning && i.Severity != ConflictSeverity.Error);

        var activeOverlaps = (_settings.EnableRuntimeMonitoring && _settings.MonitorHarmonyOverlaps && snap != null)
            ? snap.RuntimeOverlaps
            : new List<RuntimeOverlapSnapshot>();
        int runtimeOverlaps = activeOverlaps.Count;
        int highOverlaps = activeOverlaps.Count(o => o.Risk == "high");

        var filteredEvents = GetFilteredAggregatedEvents(snap);
        int runtimeEvents = filteredEvents.Sum(e => Math.Max(1, e.Count));

        KpiErrorCount.Text = errors.ToString();
        KpiWarnCount.Text = warns.ToString();
        KpiRuntimeOverlapCount.Text = runtimeOverlaps.ToString();
        KpiHighOverlapCount.Text = highOverlaps.ToString();
        KpiRuntimeEventCount.Text = runtimeEvents.ToString();

        int alertTotal = errors + warns + highOverlaps + filteredEvents.Count;
        if (alertTotal > 0)
        {
            ConflictBadge.Visibility = Visibility.Visible;
            ConflictBadgeText.Text = alertTotal.ToString();
        }
        else
        {
            ConflictBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshStaticIssuesView()
    {
        if (StaticIssuesList == null) return;
        string q = (StaticSearchBox.Text ?? "").Trim();
        bool onlySevere = StaticFilterSevere.IsChecked == true;
        bool onlyOverlap = StaticFilterOverlap.IsChecked == true;

        var filtered = _staticIssues.Where(i =>
        {
            if (onlySevere && i.Code == "HARMONY_OVERLAP") return false;
            if (onlyOverlap && i.Code != "HARMONY_OVERLAP") return false;
            if (!string.IsNullOrEmpty(q))
            {
                return i.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || i.Detail.Contains(q, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }).Select(i => new IssueRowViewModel(i)).ToList();

        StaticIssuesList.ItemsSource = filtered;
        NoStaticIssuesText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshRuntimeLists(TelemetrySnapshot? snap, bool force = false)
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
            RefreshEventsFiltered(snap);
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
                    ? "Harmony 补丁栈扫描已关闭（可在顶部勾选开启）"
                    : "暂无运行期补丁重叠数据";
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
                    || o.Owners.Any(owner => owner.Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            return true;
        }).Select(o => new OverlapRowViewModel(o)).ToList();

        RuntimeOverlapsList.ItemsSource = rows;
        NoRuntimeOverlapsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoRuntimeOverlapsText.Text = "无符合筛选条件的补丁重叠项";
    }

    private void RefreshEventsFiltered(TelemetrySnapshot? snap)
    {
        if (RuntimeEventsList == null) return;
        if (!_settings.EnableRuntimeMonitoring || _settings.EventMonitorMode == EventMonitorMode.Off)
        {
            RuntimeEventsList.ItemsSource = Array.Empty<object>();
            NoRuntimeEventsText.Visibility = Visibility.Visible;
            NoRuntimeEventsText.Text = !_settings.EnableRuntimeMonitoring
                ? "运行期监控已暂停"
                : "运行期异常信号捕获已关闭（按需切回「仅 Error/Fatal」或「全部」即可恢复）";
            return;
        }

        string q = (EventSearchBox.Text ?? "").Trim();
        bool errOnly = EventFilterErr.IsChecked == true;
        bool warnOnly = EventFilterWarn.IsChecked == true;

        var events = GetFilteredAggregatedEvents(snap).Where(ev =>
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

    private void RefreshModListView()
    {
        string q = (SearchBox.Text ?? "").Trim();
        bool showEnabled = FilterEnabled.IsChecked == true;
        bool showDisabled = FilterDisabled.IsChecked == true;
        bool showConflicts = FilterConflicts.IsChecked == true;

        var viewModels = _allMods
            .Select(m =>
            {
                bool staged = _stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled;
                bool isNew = _newlyInstalledKeys.Contains(m.Key);
                return new ModRowViewModel(m, staged, isNew, _isDraftMode);
            })
            .Where(vm =>
            {
                if (showEnabled && !vm.StagedEnabled) return false;
                if (showDisabled && vm.StagedEnabled) return false;
                if (showConflicts && vm.Entry.ConflictSeverity == ConflictSeverity.None) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    return vm.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || vm.Entry.Guid.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || vm.Entry.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase);
                }
                return true;
            })
            .OrderByDescending(vm => vm.IsNewlyInstalled)
            .ThenByDescending(vm => vm.HasPendingChange)
            .ThenByDescending(vm => vm.StagedEnabled)
            .ThenBy(vm => vm.Entry.Kind)
            .ThenBy(vm => vm.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ModListBox.ItemsSource = viewModels;
        EmptyModsHint.Visibility = viewModels.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        int total = _allMods.Count;
        int enabledCount = _allMods.Count(m => _stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled);
        int conflictCount = _allMods.Count(m => m.ConflictSeverity >= ConflictSeverity.Warning);
        FooterCountText.Text = $"MODS: {total}  |  ACTIVE: {enabledCount}  |  WARN/ERR: {conflictCount}";
        _modsDirty = false;
    }

    private async void PollGameProcessAsync()
    {
        if (_pollingProcess) return;
        _pollingProcess = true;
        try
        {
            bool running = await Task.Run(ModLoaderBridge.IsGameRunning);
            _gameRunning = running;
            UpdateLoaderPillUi();
        }
        finally
        {
            _pollingProcess = false;
        }
    }

    private void UpdateLoaderPillUi()
    {
        bool valid = GameLocator.IsValidGameRoot(_settings.GameRoot);
        if (!valid)
        {
            LoaderDot.Fill = ThemeManager.AccentCrimson;
            LoaderStatusText.Text = "MODLOADER: 需选游戏目录";
            SystemLoaderDetailText.Text = "未定位到有效游戏目录。";
            SystemPipeDetailText.Text = "PIPE: -";
            return;
        }

        var info = ModLoaderBridge.InspectModLoader(_settings.GameRoot);
        string pipe = ModLoaderBridge.ComputePipeName(_settings.GameRoot);
        SystemPipeDetailText.Text = $"PIPE: {pipe}  |  CACHE: BepInEx\\cache\\dden-loader-telemetry.json";

        if (!info.Installed)
        {
            LoaderDot.Fill = ThemeManager.AccentAmber;
            LoaderStatusText.Text = "MODLOADER: 未安装（点击同步）";
            SystemLoaderDetailText.Text = "BepInEx/patchers/DDEN.ModLoader.dll 未安装，点击右侧按钮可一键部署内置预加载器。";
            SyncLoaderButton.Content = "安装 DDEN.ModLoader.dll";
        }
        else if (!info.UpToDate && ModLoaderBridge.HasEmbeddedModLoader())
        {
            LoaderDot.Fill = ThemeManager.AccentAmber;
            LoaderStatusText.Text = $"MODLOADER {info.InstalledVersion} (有新版可同步)";
            SystemLoaderDetailText.Text = $"已安装：{info.InstalledPath}（v{info.InstalledVersion}），与内置遥测版哈希不一致，建议点击同步。";
            SyncLoaderButton.Content = "同步最新 DDEN.ModLoader.dll";
        }
        else
        {
            LoaderDot.Fill = _gameRunning ? ThemeManager.AccentPrimary : ThemeManager.AccentMint;
            LoaderStatusText.Text = _gameRunning ? $"MODLOADER {info.InstalledVersion} · RUNNING" : $"MODLOADER {info.InstalledVersion} · LINKED";
            SystemLoaderDetailText.Text = $"已就绪：{info.InstalledPath}（v{info.InstalledVersion}，与当前管理器内置版本完全一致）。";
            SyncLoaderButton.Content = "重新部署 DDEN.ModLoader.dll";
        }
    }

    // ===== Preset Controls =====
    private void OnPresetSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || _suppressPresetCombo) return;
        if (PresetComboBox.SelectedItem is not ModPreset preset) return;

        var plan = PresetStore.ComputePresetStage(preset, _allMods);
        StagePresetPlan(preset, plan);
        FooterStatusText.Text = $"已加载预设「{preset.Name}」草稿：待启用 {plan.ToEnableCount}，待停用 {plan.ToDisableCount}，新装 {plan.NewlyInstalledKeys.Count}（点击「部署到游戏目录」生效）。";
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
        RefreshModListView();
        UpdatePendingDeployBanner();
        FooterStatusText.Text = $"已将当前列表与基线保存至预设「{_activePreset.Name}」。";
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
        RefreshModListView();
        FooterStatusText.Text = "已生成「全停用草稿」（尚未写入磁盘，点击「部署到游戏目录」正式应用）。";
    }

    private void OnDiscardDraftClick(object sender, RoutedEventArgs e)
    {
        _isDraftMode = false;
        _stagedStates = BuildLiveStateMap(_allMods);
        EnsurePresetsAndStage(clearDraft: true);
        RefreshModListView();
        FooterStatusText.Text = "已放弃待部署预设切换，恢复显示当前磁盘真实状态。";
    }

    private void OnDeployPresetClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (ModLoaderBridge.IsGameRunning())
        {
            MessageBox.Show("检测到游戏正在运行，请先关闭游戏后再执行预设部署，以免 DLL 被占用导致部分文件移动失败。", "请先关闭游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            MessageBox.Show($"部署预设失败：{ex.Message}", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadAll();
        }
    }

    // ===== Navigation, Monitor Controls, Theme & Scale =====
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
            RefreshModListView();
        if (DiagnosticsPanel.Visibility == Visibility.Visible && _diagDirty)
            RefreshRuntimeLists(_telemetry, force: true);
    }

    private void OnLoaderPillClick(object sender, MouseButtonEventArgs e) => NavSystem.IsChecked = true;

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
        if (StaticSearchPlaceholder != null)
            StaticSearchPlaceholder.Visibility = string.IsNullOrEmpty(StaticSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (OverlapSearchPlaceholder != null)
            OverlapSearchPlaceholder.Visibility = string.IsNullOrEmpty(OverlapSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (EventSearchPlaceholder != null)
            EventSearchPlaceholder.Visibility = string.IsNullOrEmpty(EventSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        RefreshStaticIssuesView();
        RefreshOverlapsFiltered(_telemetry);
        RefreshEventsFiltered(_telemetry);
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
            ? "已开启运行期监控（部分 ModLoader 采集开关将于下次启动游戏时生效）。"
            : "已暂停运行期遥测监控，界面零后台开销。";
    }

    private void OnEventModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressMonitorEvents) return;
        _settings.EventMonitorMode = RadioEventOff.IsChecked == true ? EventMonitorMode.Off
            : RadioEventAll.IsChecked == true ? EventMonitorMode.All
            : EventMonitorMode.ErrorsOnly;
        SettingsStore.Save(_settings);
        UpdateEventModeBadge();
        UpdateKpiAndNavBadge(_telemetry);
        RefreshEventsFiltered(_telemetry);
        FooterStatusText.Text = $"异常信号捕获模式已切换为「{EventModeBadgeText.Text}」（ModLoader 底层采集将于下次启动游戏生效）。";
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
        RefreshModListView();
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
        FooterStatusText.Text = $"已调整界面缩放等级为 {pct}%";
    }

    private void OnOverlapSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || RuntimeOverlapsList.SelectedItem is not OverlapRowViewModel vm) return;
        var sb = new StringBuilder();
        sb.AppendLine($"目标方法：{vm.Ov.Target}");
        sb.AppendLine($"风险等级：{vm.RiskText}");
        sb.AppendLine($"栈计数：Prefixes={vm.Ov.Prefixes} / Postfixes={vm.Ov.Postfixes} / Transpilers={vm.Ov.Transpilers}");
        sb.AppendLine();
        sb.AppendLine($"涉及插件（{vm.Ov.Owners.Length}）：");
        foreach (string owner in vm.Ov.Owners)
            sb.AppendLine("  • " + owner);
        OverlapDetailBox.Text = sb.ToString().TrimEnd();
    }

    private void OnEventSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || RuntimeEventsList.SelectedItem is not EventRowViewModel vm) return;
        EventDetailBox.Text = $"[{vm.Ev.Level}/{vm.Ev.Category}] {vm.Ev.Source} @ {vm.Ev.TimeUtc} (累计 x{Math.Max(1, vm.Ev.Count)})\n\n{vm.Ev.Message}";
    }

    private void OnClearEventsClick(object sender, RoutedEventArgs e)
    {
        _clearedEventTotal = _telemetry?.RuntimeEvents.Count ?? 0;
        UpdateKpiAndNavBadge(_telemetry);
        RefreshEventsFiltered(_telemetry);
        FooterStatusText.Text = "已清空当前异常信号显示列表。";
    }

    private void OnMuteSelectedEventClick(object sender, RoutedEventArgs e)
    {
        if (RuntimeEventsList.SelectedItem is not EventRowViewModel vm)
        {
            MessageBox.Show("请先选中一条想要静音的重复异常记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _mutedEventKeys.Add(vm.EventKey);
        UpdateKpiAndNavBadge(_telemetry);
        RefreshEventsFiltered(_telemetry);
        FooterStatusText.Text = "已静音所选重复异常信号。";
    }

    private void OnResetMutedEventsClick(object sender, RoutedEventArgs e)
    {
        _mutedEventKeys.Clear();
        _clearedEventTotal = 0;
        UpdateKpiAndNavBadge(_telemetry);
        RefreshEventsFiltered(_telemetry);
        FooterStatusText.Text = "已恢复显示全部已清空与静音的异常信号。";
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
        RefreshModListView();
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || ModListBox == null) return;
        RefreshModListView();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => ReloadAll("已重新扫描模组目录与冲突状态。");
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
            MessageBox.Show("检测到游戏正在运行，请先关闭游戏后再切换部署模式，以免文件被占用导致切换中断。", "请先关闭游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
            SyncSettingsControls();
            return;
        }

        if (targetMode == DeployMode.HardlinkLibrary
            && GameLocator.IsValidGameRoot(_settings.GameRoot)
            && !HardlinkUtil.IsSameVolume(_settings.GameRoot, ManagerPaths.LibraryRoot))
        {
            var crossConfirm = MessageBox.Show(
                $"游戏目录（{Path.GetPathRoot(_settings.GameRoot)}）与管理器数据目录（{Path.GetPathRoot(ManagerPaths.LibraryRoot)}）不在同一磁盘分区，Windows 无法跨分区创建零占用 NTFS 硬链接。\n\n是否仍切换为镜像库模式（将自动使用文件复制维护镜像，占用额外空间）？",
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
                    ? "正在建立 DDENCUmodM\\library\\ 1:1 镜像与 NTFS 硬链接..."
                    : "正在解绑镜像硬链接并迁回标准目录模式...";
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
                note = targetMode == DeployMode.HardlinkLibrary
                    ? "已切换部署模式：硬链接镜像库（选择游戏目录后生效）"
                    : "已切换部署模式：常规目录替换";
            }

            _settings.DeployMode = targetMode;
            SettingsStore.Save(_settings);
            SyncSettingsControls();
            ReloadAll(note);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"切换部署模式异常：{ex.Message}", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            SyncSettingsControls();
        }
        finally
        {
            _switchingDeployMode = false;
        }
    }

    private async void OnSyncLibraryClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先选择有效的游戏目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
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

    // ===== Mod Operations =====
    private void OnModToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.Tag is not ModRowViewModel vm) return;

        if (_isDraftMode)
        {
            bool next = !vm.StagedEnabled;
            _stagedStates[vm.Entry.Key] = next;
            UpdatePendingDeployBanner();
            RefreshModListView();
            FooterStatusText.Text = $"[草稿] {(next ? "待启用" : "待停用")}：{vm.Name}（点击「部署到游戏目录」写入磁盘）";
            return;
        }

        try
        {
            bool target = !vm.Entry.Enabled;
            ModToggleService.SetEnabled(_settings.GameRoot, vm.Entry, target, _settings.DeployMode);
            ReloadAll($"{(target ? "已启用" : "已停用")}：{vm.Name}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"切换模组状态失败：{ex.Message}", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadAll();
        }
    }

    private void OnOpenModFolderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        string target = vm.Entry.FullPath;
        if (File.Exists(target))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target}\"") { UseShellExecute = true });
        else if (Directory.Exists(vm.Entry.UnitPath))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{vm.Entry.UnitPath}\"") { UseShellExecute = true });
    }

    private void OnDeleteModClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not ModRowViewModel vm) return;
        var confirm = MessageBox.Show(
            $"确定永久移除「{vm.Name}」吗？\n目标：{(vm.Entry.IsFolderUnit ? vm.Entry.UnitPath : vm.Entry.FullPath)}",
            "确认移除模组",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            ModToggleService.DeleteMod(_settings.GameRoot, vm.Entry);
            ReloadAll($"已移除模组：{vm.Name}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"移除失败：{ex.Message}", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ===== Export & Import / Drag & Drop =====
    private void OnExportPackClick(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先在顶部或「系统与联动」中选择有效的游戏目录。", "未定位游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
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
            MessageBox.Show("请先在顶部或「系统与联动」中选择有效的游戏目录。", "未定位游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        FooterStatusText.Text = $"正在识别包体结构 ({paths.Length} 项)...";
        string gameRoot = _settings.GameRoot;
        DeployMode deployMode = _settings.DeployMode;

        var inspections = await Task.Run(() =>
            paths.Select(p => ZipModInstaller.InspectPackage(gameRoot, p)).ToList());

        var preview = new ImportPreviewDialog(inspections, deployMode) { Owner = this };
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
            MessageBox.Show("请先选择有效的游戏目录。", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_isDraftMode)
        {
            int pendingDiff = _allMods.Count(m =>
                (_stagedStates.TryGetValue(m.Key, out bool st) ? st : m.Enabled) != m.Enabled);
            if (pendingDiff > 0)
            {
                var choice = MessageBox.Show(
                    $"当前预设「{_activePreset?.Name}」有 {pendingDiff} 项待部署变更尚未写入游戏目录。\n是否先「部署到游戏目录」再启动游戏？\n\n[是] 部署后启动   [否] 忽略草稿直接启动   [取消] 返回",
                    "存在未部署预设变更",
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
                $"当前存在 {hardErrors} 项阻塞级静态冲突（重复/缺少前置等），仍要启动游戏吗？",
                "检测到模组冲突",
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
            MessageBox.Show($"启动游戏失败：{ex.Message}", "DDEN Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnAutoDetectGameRootClick(object sender, RoutedEventArgs e)
    {
        string? detected = GameLocator.AutoDetect();
        if (string.IsNullOrEmpty(detected))
        {
            MessageBox.Show("未能自动探测到游戏目录，请点击「浏览目录」手动指定 Casualties Unknown 所在文件夹。", "自动探测", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _settings.GameRoot = detected;
        SettingsStore.Save(_settings);
        ReloadAll("已自动定位游戏目录：" + detected);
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
        else MessageBox.Show(res.Message, "ModLoader 联动", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        sb.AppendLine($"EnabledMods: {_allMods.Count(m => m.Enabled)}/{_allMods.Count}");
        sb.AppendLine("-- Static Issues --");
        foreach (var i in _staticIssues) sb.AppendLine($"[{i.Severity}] {i.Code} {i.Title} :: {i.Detail}");
        if (_telemetry != null)
        {
            sb.AppendLine($"-- Runtime Telemetry ({_telemetry.Stage}, elapsed={_telemetry.ElapsedSec:0.1}s) --");
            foreach (var o in _telemetry.RuntimeOverlaps)
                sb.AppendLine($"[OVERLAP:{o.Risk}] {o.Target} <= {string.Join(", ", o.Owners)} (P:{o.Prefixes}/Post:{o.Postfixes}/T:{o.Transpilers})");
            foreach (var ev in GetFilteredAggregatedEvents(_telemetry))
                sb.AppendLine($"[{ev.TimeUtc} {ev.Level}/{ev.Category} x{Math.Max(1, ev.Count)}] {ev.Source}: {ev.Message}");
        }
        Clipboard.SetText(sb.ToString());
        FooterStatusText.Text = "诊断摘要已复制到剪贴板。";
    }

    // ===== Row ViewModels =====
    private sealed class ModRowViewModel
    {
        private readonly bool _draftMode;

        public ModRowViewModel(ModEntry entry, bool stagedEnabled, bool isNewlyInstalled, bool draftMode)
        {
            Entry = entry;
            StagedEnabled = stagedEnabled;
            IsNewlyInstalled = isNewlyInstalled;
            _draftMode = draftMode;
        }

        public ModEntry Entry { get; }
        public string Name => Entry.Name;
        public bool StagedEnabled { get; }
        public bool IsNewlyInstalled { get; }
        public bool HasPendingChange => _draftMode && StagedEnabled != Entry.Enabled;
        public string PendingLabel => StagedEnabled ? "待启用" : "待停用";
        public string KindBadge => Entry.KindBadge;
        public bool IsHardlinked => Entry.IsHardlinked;
        public bool HasLiveTiming => Entry.LiveLoadMs.HasValue;
        public string LiveTimingText => Entry.LiveLoadMs.HasValue ? $"{Entry.LiveLoadMs.Value:0.#}ms" : "";
        public string VersionBadge => Entry.Version == "-" ? "" : "v" + Entry.Version;
        public string SublineText => string.IsNullOrWhiteSpace(Entry.Guid)
            ? Entry.RelativePath
            : $"{Entry.Guid}  ·  {Entry.RelativePath}";
        public bool HasConflict => Entry.ConflictSeverity >= ConflictSeverity.Warning && !string.IsNullOrEmpty(Entry.ConflictSummary);
        public string ConflictSummary => Entry.ConflictSummary;

        public Brush TitleBrush => StagedEnabled ? ThemeManager.TextPrimary : ThemeManager.TextDisabled;
        public Brush StatusLedBrush => !StagedEnabled ? ThemeManager.TextMuted
            : Entry.ConflictSeverity == ConflictSeverity.Error ? ThemeManager.AccentCrimson
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? ThemeManager.AccentAmber
            : ThemeManager.AccentPrimary;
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
        private readonly ConflictIssue _issue;
        public IssueRowViewModel(ConflictIssue issue) => _issue = issue;
        public string Code => _issue.Code;
        public string Title => _issue.Title;
        public string Detail => _issue.Detail;
        public string SuggestionText => "建议：" + _issue.Suggestion;
        public Brush AccentBrush => _issue.Severity == ConflictSeverity.Error ? ThemeManager.AccentCrimson
            : _issue.Severity == ConflictSeverity.Warning ? ThemeManager.AccentAmber : ThemeManager.AccentPrimary;
        public Brush BorderBrush => _issue.Severity == ConflictSeverity.Error ? ThemeManager.CardBorderError
            : _issue.Severity == ConflictSeverity.Warning ? ThemeManager.CardBorderWarn : ThemeManager.CardBorderNormal;
        public Brush PillBg => _issue.Severity == ConflictSeverity.Error ? ThemeManager.ConflictBgErr : ThemeManager.ConflictBgWarn;
    }

    private sealed class OverlapRowViewModel
    {
        public RuntimeOverlapSnapshot Ov { get; }
        public OverlapRowViewModel(RuntimeOverlapSnapshot ov) => Ov = ov;
        public string Target => Ov.Target;
        public string CompactStats => $"{Ov.Owners.Length} Mods  |  P:{Ov.Prefixes}  Post:{Ov.Postfixes}  T:{Ov.Transpilers}";
        public string RiskText => Ov.Risk.ToUpperInvariant();
        public Brush RiskFgBrush => Ov.Risk == "high" ? ThemeManager.AccentCrimson : Ov.Risk == "medium" ? ThemeManager.AccentAmber : ThemeManager.AccentPrimary;
        public Brush RiskBorderBrush => Ov.Risk == "high" ? ThemeManager.CardBorderError : Ov.Risk == "medium" ? ThemeManager.CardBorderWarn : ThemeManager.CardBorderNormal;
        public Brush RiskBgBrush => Ov.Risk == "high" ? ThemeManager.ConflictBgErr : ThemeManager.ConflictBgWarn;
    }

    private sealed class EventRowViewModel
    {
        public RuntimeEventSnapshot Ev { get; }
        public EventRowViewModel(RuntimeEventSnapshot ev) => Ev = ev;
        public string EventKey => $"{Ev.Level}\n{Ev.Source}\n{Ev.Category}\n{Ev.Message}";
        public string CompactPrefix => $"[{Ev.Level}/{Ev.Category}] {Ev.Source}";
        public string Message => Ev.Message;
        public bool HasCount => Ev.Count > 1;
        public string CountText => $"×{Ev.Count}";
        public Brush LevelBrush => Ev.Level == "Fatal" || Ev.Level == "Error" ? ThemeManager.AccentCrimson : ThemeManager.AccentAmber;
    }
}
