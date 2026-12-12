using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DDEN.ModManager.Core;
using Microsoft.Win32;

namespace DDEN.ModManager;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush BrushCyan = Freeze("#00E5FF");
    private static readonly SolidColorBrush BrushMint = Freeze("#22E5A8");
    private static readonly SolidColorBrush BrushAmber = Freeze("#F59E0B");
    private static readonly SolidColorBrush BrushCrimson = Freeze("#FF4D6D");
    private static readonly SolidColorBrush BrushMuted = Freeze("#526987");
    private static readonly SolidColorBrush BrushCardBorderNormal = Freeze("#1B2D45");
    private static readonly SolidColorBrush BrushCardBorderWarn = Freeze("#664615");
    private static readonly SolidColorBrush BrushCardBorderError = Freeze("#701F32");
    private static readonly SolidColorBrush BrushConflictBgWarn = Freeze("#291E0B");
    private static readonly SolidColorBrush BrushConflictBgErr = Freeze("#2D111B");
    private static readonly SolidColorBrush BrushTextEnabled = Freeze("#E6F1FF");
    private static readonly SolidColorBrush BrushTextDisabled = Freeze("#697F9E");

    private readonly ModLoaderBridge _bridge = new();
    private readonly DispatcherTimer _uiTimer;
    private ManagerSettings _settings;
    private List<ModEntry> _allMods = new();
    private List<ConflictIssue> _staticIssues = new();
    private TelemetrySnapshot? _telemetry;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsStore.Load();

        string? detected = GameLocator.AutoDetect(_settings.GameRoot);
        if (!string.IsNullOrEmpty(detected))
        {
            _settings.GameRoot = detected;
            SettingsStore.Save(_settings);
        }

        _bridge.TelemetryUpdated += snap => Dispatcher.BeginInvoke(() => ApplyTelemetry(snap));

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _uiTimer.Tick += (_, _) => UpdateProcessAndLoaderPill();
        _uiTimer.Start();

        SyncSettingsControls();
        ReloadAll("已就绪，拖拽 .zip / .dll 可直接自动识别安装。");
    }

    protected override void OnClosed(EventArgs e)
    {
        _uiTimer.Stop();
        _bridge.Dispose();
        base.OnClosed(e);
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    private void SyncSettingsControls()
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
    }

    private void ReloadAll(string? footerNote = null)
    {
        bool validGame = GameLocator.IsValidGameRoot(_settings.GameRoot);
        GamePathText.Text = validGame ? _settings.GameRoot : "未定位 Casualties Unknown 目录（点击选择）";
        SystemGamePathBox.Text = _settings.GameRoot;
        GameStateDot.Fill = validGame ? BrushMint : BrushCrimson;

        if (validGame)
        {
            _bridge.StartWatching(_settings.GameRoot);
            _allMods = ModScanner.ScanAll(_settings.GameRoot);
            _staticIssues = StaticConflictAnalyzer.Analyze(_allMods);
            _telemetry = _bridge.ReadCacheSnapshot(_settings.GameRoot) ?? _telemetry;
        }
        else
        {
            _allMods = new();
            _staticIssues = new();
            _telemetry = null;
        }

        ApplyTelemetry(_telemetry);
        RefreshModListView();
        RefreshDiagnosticsView();
        UpdateProcessAndLoaderPill();

        if (!string.IsNullOrEmpty(footerNote)) FooterStatusText.Text = footerNote;
    }

    private void ApplyTelemetry(TelemetrySnapshot? snap)
    {
        _telemetry = snap;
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

        if (snap == null)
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

        RefreshDiagnosticsView();
        RefreshModListView();
    }

    private void RefreshModListView()
    {
        string q = (SearchBox.Text ?? "").Trim();
        bool showAll = FilterAll.IsChecked == true;
        bool showEnabled = FilterEnabled.IsChecked == true;
        bool showDisabled = FilterDisabled.IsChecked == true;
        bool showConflicts = FilterConflicts.IsChecked == true;

        var filtered = _allMods.Where(m =>
        {
            if (showEnabled && !m.Enabled) return false;
            if (showDisabled && m.Enabled) return false;
            if (showConflicts && m.ConflictSeverity == ConflictSeverity.None) return false;
            if (!string.IsNullOrEmpty(q))
            {
                return m.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || m.Guid.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || m.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }).Select(m => new ModRowViewModel(m)).ToList();

        ModListBox.ItemsSource = filtered;
        EmptyModsHint.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        int total = _allMods.Count;
        int enabledCount = _allMods.Count(m => m.Enabled);
        int conflictCount = _allMods.Count(m => m.ConflictSeverity >= ConflictSeverity.Warning);
        FooterCountText.Text = $"MODS: {total}  |  ACTIVE: {enabledCount}  |  WARN/ERR: {conflictCount}";
    }

    private void RefreshDiagnosticsView()
    {
        int errors = _staticIssues.Count(i => i.Severity == ConflictSeverity.Error);
        int warns = _staticIssues.Count(i => i.Severity >= ConflictSeverity.Warning && i.Severity != ConflictSeverity.Error);
        int runtimeOverlaps = _telemetry?.RuntimeOverlaps.Count ?? 0;
        int runtimeEvents = _telemetry?.RuntimeEvents.Count ?? 0;

        KpiErrorCount.Text = errors.ToString();
        KpiWarnCount.Text = warns.ToString();
        KpiRuntimeOverlapCount.Text = runtimeOverlaps.ToString();
        KpiRuntimeEventCount.Text = runtimeEvents.ToString();

        int alertTotal = errors + warns + (_telemetry?.RuntimeOverlaps.Count(o => o.Risk == "high") ?? 0) + runtimeEvents;
        if (alertTotal > 0)
        {
            ConflictBadge.Visibility = Visibility.Visible;
            ConflictBadgeText.Text = alertTotal.ToString();
        }
        else
        {
            ConflictBadge.Visibility = Visibility.Collapsed;
        }

        StaticIssuesList.ItemsSource = _staticIssues.Select(i => new IssueRowViewModel(i)).ToList();
        NoStaticIssuesText.Visibility = _staticIssues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var overlaps = _telemetry?.RuntimeOverlaps.Select(o => new OverlapRowViewModel(o)).ToList() ?? new();
        RuntimeOverlapsList.ItemsSource = overlaps;
        NoRuntimeOverlapsText.Visibility = overlaps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var events = _telemetry?.RuntimeEvents.AsEnumerable().Reverse().Select(e => new EventRowViewModel(e)).ToList() ?? new();
        RuntimeEventsList.ItemsSource = events;
        NoRuntimeEventsText.Visibility = events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateProcessAndLoaderPill()
    {
        bool valid = GameLocator.IsValidGameRoot(_settings.GameRoot);
        bool running = ModLoaderBridge.IsGameRunning();

        if (!valid)
        {
            LoaderDot.Fill = BrushCrimson;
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
            LoaderDot.Fill = BrushAmber;
            LoaderStatusText.Text = "MODLOADER: 未安装（点击同步）";
            SystemLoaderDetailText.Text = "BepInEx/patchers/DDEN.ModLoader.dll 未安装，点击右侧按钮可一键部署内置预加载器。";
            SyncLoaderButton.Content = "安装 DDEN.ModLoader.dll";
        }
        else if (!info.UpToDate && ModLoaderBridge.HasEmbeddedModLoader())
        {
            LoaderDot.Fill = BrushAmber;
            LoaderStatusText.Text = $"MODLOADER {info.InstalledVersion} (有新版可同步)";
            SystemLoaderDetailText.Text = $"已安装：{info.InstalledPath}（v{info.InstalledVersion}），与内置遥测版哈希不一致，建议点击同步。";
            SyncLoaderButton.Content = "同步最新 DDEN.ModLoader.dll";
        }
        else
        {
            LoaderDot.Fill = running ? BrushCyan : BrushMint;
            LoaderStatusText.Text = running ? $"MODLOADER {info.InstalledVersion} · RUNNING" : $"MODLOADER {info.InstalledVersion} · LINKED";
            SystemLoaderDetailText.Text = $"已就绪：{info.InstalledPath}（v{info.InstalledVersion}，与当前管理器内置版本完全一致）。";
            SyncLoaderButton.Content = "重新部署 DDEN.ModLoader.dll";
        }
    }

    // ===== Navigation & Toolbar =====
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (ModMatrixPanel == null || DiagnosticsPanel == null || SystemPanel == null) return;
        ModMatrixPanel.Visibility = NavMods.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsPanel.Visibility = NavDiagnostics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SystemPanel.Visibility = NavSystem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLoaderPillClick(object sender, MouseButtonEventArgs e) => NavSystem.IsChecked = true;

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshModListView();
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (ModListBox != null) RefreshModListView();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => ReloadAll("已重新扫描模组目录与冲突状态。");
    private void OnRefreshTelemetryClick(object sender, RoutedEventArgs e) => ApplyTelemetry(_bridge.ReadCacheSnapshot(_settings.GameRoot));

    private void OnToggleDeployModeClick(object sender, RoutedEventArgs e)
    {
        _settings.DeployMode = _settings.DeployMode == DeployMode.StandardReplace ? DeployMode.HardlinkLibrary : DeployMode.StandardReplace;
        SettingsStore.Save(_settings);
        SyncSettingsControls();
        FooterStatusText.Text = _settings.DeployMode == DeployMode.HardlinkLibrary
            ? "已切换部署模式：NTFS 硬链接库部署（跨盘自动复制）"
            : "已切换部署模式：文件夹内常规模组替换";
    }

    private void OnDeployRadioChanged(object sender, RoutedEventArgs e)
    {
        if (RadioDeployHardlink == null || RadioDeployReplace == null) return;
        _settings.DeployMode = RadioDeployHardlink.IsChecked == true ? DeployMode.HardlinkLibrary : DeployMode.StandardReplace;
        SettingsStore.Save(_settings);
        DeployModeQuickText.Text = _settings.DeployMode == DeployMode.HardlinkLibrary ? "硬链接库" : "目录替换";
    }

    private void OnSuppressSplashChanged(object sender, RoutedEventArgs e)
    {
        _settings.SuppressNativeSplashWhenLaunched = SuppressSplashCheckBox.IsChecked == true;
        SettingsStore.Save(_settings);
    }

    // ===== Mod Operations =====
    private void OnModToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.Tag is not ModRowViewModel vm) return;
        try
        {
            bool target = !vm.Entry.Enabled;
            ModToggleService.SetEnabled(_settings.GameRoot, vm.Entry, target);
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

    // ===== Import / Drag & Drop =====
    private void OnImportPackageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择模组 .zip 压缩包或 .dll 文件",
            Filter = "模组安装包 (*.zip;*.dll)|*.zip;*.dll|所有文件 (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true) ImportPaths(dlg.FileNames);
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
            ImportPaths(paths);
    }

    private void ImportPaths(string[] paths)
    {
        if (!GameLocator.IsValidGameRoot(_settings.GameRoot))
        {
            MessageBox.Show("请先在顶部或「系统与联动」中选择有效的游戏目录。", "未定位游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int ok = 0;
        var sb = new StringBuilder();
        foreach (string p in paths)
        {
            var res = ZipModInstaller.InstallFromPath(_settings.GameRoot, p, _settings.DeployMode);
            if (res.Success) ok++;
            sb.AppendLine($"• {Path.GetFileName(p)}: {res.Message}");
        }

        ReloadAll($"已导入 {ok}/{paths.Length} 个模组包。");
        if (paths.Length > 1 || ok == 0)
            MessageBox.Show(sb.ToString().Trim(), "模组导入结果", MessageBoxButton.OK, ok > 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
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
                return;
            }
        }

        try
        {
            var res = ModLoaderBridge.LaunchGame(_settings.GameRoot, disableMp, _settings.SuppressNativeSplashWhenLaunched, out _);
            FooterStatusText.Text = res.Message;
            UpdateProcessAndLoaderPill();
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
        sb.AppendLine($"EnabledMods: {_allMods.Count(m => m.Enabled)}/{_allMods.Count}");
        sb.AppendLine("-- Static Issues --");
        foreach (var i in _staticIssues) sb.AppendLine($"[{i.Severity}] {i.Code} {i.Title} :: {i.Detail}");
        if (_telemetry != null)
        {
            sb.AppendLine($"-- Runtime Telemetry ({_telemetry.Stage}, elapsed={_telemetry.ElapsedSec:0.1}s) --");
            foreach (var o in _telemetry.RuntimeOverlaps)
                sb.AppendLine($"[OVERLAP:{o.Risk}] {o.Target} <= {string.Join(", ", o.Owners)} (P:{o.Prefixes}/Post:{o.Postfixes}/T:{o.Transpilers})");
            foreach (var ev in _telemetry.RuntimeEvents)
                sb.AppendLine($"[{ev.TimeUtc} {ev.Level}/{ev.Category}] {ev.Source}: {ev.Message}");
        }
        Clipboard.SetText(sb.ToString());
        FooterStatusText.Text = "诊断摘要已复制到剪贴板。";
    }

    // ===== Row ViewModels =====
    private sealed class ModRowViewModel
    {
        public ModRowViewModel(ModEntry entry) => Entry = entry;
        public ModEntry Entry { get; }
        public string Name => Entry.Name;
        public bool Enabled => Entry.Enabled;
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

        public Brush TitleBrush => Entry.Enabled ? BrushTextEnabled : BrushTextDisabled;
        public Brush StatusLedBrush => !Entry.Enabled ? BrushMuted
            : Entry.ConflictSeverity == ConflictSeverity.Error ? BrushCrimson
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? BrushAmber
            : BrushCyan;
        public Brush CardBorderBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? BrushCardBorderError
            : Entry.ConflictSeverity == ConflictSeverity.Warning ? BrushCardBorderWarn
            : BrushCardBorderNormal;
        public Brush ConflictBgBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? BrushConflictBgErr : BrushConflictBgWarn;
        public Brush ConflictBorderBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? BrushCrimson : BrushAmber;
        public Brush ConflictFgBrush => Entry.ConflictSeverity == ConflictSeverity.Error ? BrushCrimson : BrushAmber;
    }

    private sealed class IssueRowViewModel
    {
        private readonly ConflictIssue _issue;
        public IssueRowViewModel(ConflictIssue issue) => _issue = issue;
        public string Code => _issue.Code;
        public string Title => _issue.Title;
        public string Detail => _issue.Detail;
        public string SuggestionText => "建议：" + _issue.Suggestion;
        public Brush AccentBrush => _issue.Severity == ConflictSeverity.Error ? BrushCrimson
            : _issue.Severity == ConflictSeverity.Warning ? BrushAmber : BrushCyan;
        public Brush BorderBrush => _issue.Severity == ConflictSeverity.Error ? BrushCardBorderError
            : _issue.Severity == ConflictSeverity.Warning ? BrushCardBorderWarn : BrushCardBorderNormal;
        public Brush PillBg => _issue.Severity == ConflictSeverity.Error ? BrushConflictBgErr : BrushConflictBgWarn;
    }

    private sealed class OverlapRowViewModel
    {
        private readonly RuntimeOverlapSnapshot _ov;
        public OverlapRowViewModel(RuntimeOverlapSnapshot ov) => _ov = ov;
        public string Target => _ov.Target;
        public string OwnersText => "Owners: " + string.Join(", ", _ov.Owners);
        public string CountsText => $"Prefixes: {_ov.Prefixes}   Postfixes: {_ov.Postfixes}   Transpilers: {_ov.Transpilers}";
        public string RiskText => _ov.Risk.ToUpperInvariant();
        public Brush RiskFgBrush => _ov.Risk == "high" ? BrushCrimson : _ov.Risk == "medium" ? BrushAmber : BrushCyan;
        public Brush RiskBorderBrush => _ov.Risk == "high" ? BrushCardBorderError : _ov.Risk == "medium" ? BrushCardBorderWarn : BrushCardBorderNormal;
        public Brush RiskBgBrush => _ov.Risk == "high" ? BrushConflictBgErr : BrushConflictBgWarn;
    }

    private sealed class EventRowViewModel
    {
        private readonly RuntimeEventSnapshot _ev;
        public EventRowViewModel(RuntimeEventSnapshot ev) => _ev = ev;
        public string Header => $"[{_ev.Level}/{_ev.Category}] {_ev.Source} @ {_ev.TimeUtc}";
        public string Message => _ev.Message;
        public Brush LevelBrush => _ev.Level == "Fatal" || _ev.Level == "Error" ? BrushCrimson : BrushAmber;
    }
}
