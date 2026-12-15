using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;
using Microsoft.Win32;

namespace DDEN.ModManager;

public partial class ExportDialog : Window
{
    private readonly string _gameRoot;
    private readonly string? _activePresetName;
    private readonly PresetExportProfile? _savedProfile;
    private readonly Action<PresetExportProfile>? _saveProfileCallback;
    private List<ExportTreeNode> _roots = new();
    private CancellationTokenSource? _exportCts;
    private bool _suppressPresetEvent;
    private bool _statsUpdateQueued;

    public ExportDialog(
        string gameRoot,
        string? activePresetName = null,
        PresetExportProfile? savedProfile = null,
        Action<PresetExportProfile>? saveProfileCallback = null)
    {
        InitializeComponent();
        ThemeManager.UpdateWindowChromeCaption(this, 40, ThemeManager.CurrentScalePercent);
        _gameRoot = gameRoot;
        _activePresetName = activePresetName;
        _savedProfile = savedProfile;
        _saveProfileCallback = saveProfileCallback;

        NoteBox.TextChanged += (_, _) =>
            NotePlaceholder.Visibility = string.IsNullOrEmpty(NoteBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        Loaded += async (_, _) => await LoadTreeAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _exportCts?.Cancel();
        _exportCts?.Dispose();
        base.OnClosed(e);
    }

    private ExportPreset CurrentPreset =>
        RadioModsAndLang.IsChecked == true ? ExportPreset.ModsAndLang
        : RadioPluginsOnly.IsChecked == true ? ExportPreset.PluginsOnly
        : ExportPreset.FullPack;

    private async Task LoadTreeAsync()
    {
        LoadingTreeText.Visibility = Visibility.Visible;
        ExportBtn.IsEnabled = false;
        SaveProfileOnlyBtn.IsEnabled = false;
        ExportPreset initialPreset = _savedProfile?.PresetType ?? CurrentPreset;

        var built = await Task.Run(() => ModPackExporter.BuildExportTree(_gameRoot, initialPreset));
        _roots = built;

        if (_savedProfile != null)
        {
            _suppressPresetEvent = true;
            try
            {
                RadioFullPack.IsChecked = _savedProfile.PresetType == ExportPreset.FullPack;
                RadioModsAndLang.IsChecked = _savedProfile.PresetType == ExportPreset.ModsAndLang;
                RadioPluginsOnly.IsChecked = _savedProfile.PresetType == ExportPreset.PluginsOnly;
                WriteManifestCheck.IsChecked = _savedProfile.WriteManifest;
                NoteBox.Text = _savedProfile.Note ?? "";
                ModPackExporter.ApplyExportProfile(_roots, _savedProfile);
                SavedProfileBanner.Visibility = Visibility.Visible;
                string ownerName = string.IsNullOrWhiteSpace(_activePresetName) ? "默认" : _activePresetName;
                SavedProfileBannerText.Text = $"已自动载入「{ownerName}」上次导出文件配置（排除 {_savedProfile.ExcludedPaths.Count} 项）";
            }
            finally
            {
                _suppressPresetEvent = false;
            }
        }

        foreach (var root in _roots) AttachPropertyChanged(root);

        ExportTree.ItemsSource = _roots;
        LoadingTreeText.Visibility = _roots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_roots.Count == 0) LoadingTreeText.Text = "未在当前游戏目录发现可导出的 BepInEx 或语言文件。";
        ExportBtn.IsEnabled = _roots.Count > 0;
        SaveProfileOnlyBtn.IsEnabled = _roots.Count > 0 && _saveProfileCallback != null;
        RefreshStatsAndToggleLabels();
    }

    private void AttachPropertyChanged(ExportTreeNode node)
    {
        node.PropertyChanged += OnNodePropertyChanged;
        foreach (var child in node.Children) AttachPropertyChanged(child);
    }

    private void OnNodePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ExportTreeNode.IsChecked)) return;
        if (_statsUpdateQueued) return;
        _statsUpdateQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _statsUpdateQueued = false;
            RefreshStatsAndToggleLabels();
            if (OnlyCheckedBox.IsChecked == true) ApplyFilter();
        });
    }

    private void OnPresetChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressPresetEvent || _roots.Count == 0) return;
        _suppressPresetEvent = true;
        try
        {
            ModPackExporter.ApplyPreset(_roots, CurrentPreset);
            RefreshStatsAndToggleLabels();
            if (OnlyCheckedBox.IsChecked == true) ApplyFilter();
        }
        finally
        {
            _suppressPresetEvent = false;
        }
    }

    private void OnFilterTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        FilterPlaceholder.Visibility = string.IsNullOrEmpty(FilterBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void OnFilterCheckChanged(object sender, RoutedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string query = (FilterBox.Text ?? "").Trim();
        bool onlyChecked = OnlyCheckedBox.IsChecked == true;
        bool hasQuery = !string.IsNullOrEmpty(query);

        foreach (var root in _roots)
            UpdateNodeVisibility(root, query, hasQuery, onlyChecked);
    }

    private static bool UpdateNodeVisibility(ExportTreeNode node, string query, bool hasQuery, bool onlyChecked)
    {
        if (!node.IsDirectory)
        {
            bool matchQuery = !hasQuery
                || node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || node.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase);
            bool matchCheck = !onlyChecked || node.IsChecked == true;
            bool visible = matchQuery && matchCheck;
            node.IsVisible = visible;
            return visible;
        }

        bool anyChildVisible = false;
        foreach (var child in node.Children)
        {
            if (UpdateNodeVisibility(child, query, hasQuery, onlyChecked))
                anyChildVisible = true;
        }
        node.IsVisible = anyChildVisible;
        if (hasQuery && anyChildVisible)
            node.IsExpanded = true;
        return anyChildVisible;
    }

    private void OnToggleSkinsClick(object sender, RoutedEventArgs e)
    {
        bool anySkinChecked = AnyMatchingFileChecked(n =>
            n.RelativePath.StartsWith("BepInEx/plugins/CustomSprites", StringComparison.OrdinalIgnoreCase));
        ModPackExporter.SetCategoryOrPathChecked(_roots, "BepInEx/plugins/CustomSprites", !anySkinChecked);
        RefreshStatsAndToggleLabels();
    }

    private void OnToggleCfgClick(object sender, RoutedEventArgs e)
    {
        bool anyCfgChecked = AnyMatchingFileChecked(n =>
            n.Category == "Config" || n.Name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase));
        ModPackExporter.SetCategoryOrPathChecked(_roots, "BepInEx/config", !anyCfgChecked);
        ModPackExporter.SetExtensionChecked(_roots, ".cfg", !anyCfgChecked);
        RefreshStatsAndToggleLabels();
    }

    private void OnSelectAllClick(object sender, RoutedEventArgs e)
    {
        ModPackExporter.SetAllChecked(_roots, true);
        RefreshStatsAndToggleLabels();
    }

    private void OnSelectNoneClick(object sender, RoutedEventArgs e)
    {
        ModPackExporter.SetAllChecked(_roots, false);
        RefreshStatsAndToggleLabels();
    }

    private void OnResetDefaultClick(object sender, RoutedEventArgs e)
    {
        ModPackExporter.ApplyPreset(_roots, CurrentPreset);
        SavedProfileBanner.Visibility = Visibility.Collapsed;
        RefreshStatsAndToggleLabels();
    }

    private void OnSaveProfileOnlyClick(object sender, RoutedEventArgs e)
    {
        PersistCurrentProfile();
        string ownerName = string.IsNullOrWhiteSpace(_activePresetName) ? "默认" : _activePresetName;
        SavedProfileBanner.Visibility = Visibility.Visible;
        SavedProfileBannerText.Text = $"已将当前文件勾选配置保存至预设「{ownerName}」";
    }

    private void PersistCurrentProfile()
    {
        if (_saveProfileCallback == null || _roots.Count == 0) return;
        var profile = ModPackExporter.CaptureExportProfile(
            _roots,
            CurrentPreset,
            WriteManifestCheck.IsChecked == true,
            NoteBox.Text ?? "");
        _saveProfileCallback(profile);
    }

    private bool AnyMatchingFileChecked(Func<ExportTreeNode, bool> predicate)
    {
        foreach (var root in _roots)
        {
            if (ScanMatch(root, predicate)) return true;
        }
        return false;
    }

    private static bool ScanMatch(ExportTreeNode node, Func<ExportTreeNode, bool> predicate)
    {
        if (!node.IsDirectory) return node.IsChecked == true && predicate(node);
        foreach (var c in node.Children)
        {
            if (ScanMatch(c, predicate)) return true;
        }
        return false;
    }

    private void RefreshStatsAndToggleLabels()
    {
        int totalFiles = 0, selectedFiles = 0;
        long selectedBytes = 0;
        foreach (var root in _roots) CountStats(root, ref totalFiles, ref selectedFiles, ref selectedBytes);

        StatsText.Text = $"已选 {selectedFiles} / {totalFiles} 个文件 · 压缩前约 {ExportTreeNode.FormatBytes(selectedBytes)}";

        bool hasSkins = AnyMatchingFileChecked(n =>
            n.RelativePath.StartsWith("BepInEx/plugins/CustomSprites", StringComparison.OrdinalIgnoreCase));
        ToggleSkinsBtn.Content = hasSkins ? "排除 CustomSprites 皮肤" : "包含 CustomSprites 皮肤";

        bool hasCfg = AnyMatchingFileChecked(n =>
            n.Category == "Config" || n.Name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase));
        ToggleCfgBtn.Content = hasCfg ? "排除 .cfg 配置" : "包含 .cfg 配置";
    }

    private static void CountStats(ExportTreeNode node, ref int total, ref int selected, ref long bytes)
    {
        if (!node.IsDirectory)
        {
            total++;
            if (node.IsChecked == true)
            {
                selected++;
                bytes += node.SizeBytes;
            }
            return;
        }
        foreach (var c in node.Children) CountStats(c, ref total, ref selected, ref bytes);
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        var selected = ModPackExporter.CollectSelectedFiles(_roots);
        if (selected.Count == 0)
        {
            MessageBox.Show("请至少勾选一个需要导出的文件。", "DDEN 导出整合包", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string tag = CurrentPreset switch
        {
            ExportPreset.FullPack => "FullPack",
            ExportPreset.ModsAndLang => "ModsLang",
            ExportPreset.PluginsOnly => "PluginsOnly",
            _ => "Pack"
        };
        string presetSlug = string.IsNullOrWhiteSpace(_activePresetName) ? "" : _activePresetName + "-";
        foreach (char c in Path.GetInvalidFileNameChars()) presetSlug = presetSlug.Replace(c, '_');

        var dlg = new SaveFileDialog
        {
            Title = "选择整合包保存位置",
            Filter = "ZIP 整合包 (*.zip)|*.zip",
            FileName = $"CU-{presetSlug}{tag}-{DateTime.Now:yyyyMMdd-HHmm}.zip"
        };
        if (dlg.ShowDialog() != true) return;

        // Persist user's export file selection into the active preset right away
        PersistCurrentProfile();

        ExportBtn.IsEnabled = false;
        SaveProfileOnlyBtn.IsEnabled = false;
        CancelBtn.Content = "取消导出";
        ExportProgressBar.Value = 0;

        _exportCts?.Dispose();
        _exportCts = new CancellationTokenSource();
        var ct = _exportCts.Token;

        bool writeManifest = WriteManifestCheck.IsChecked == true;
        string note = NoteBox.Text ?? "";
        ExportPreset preset = CurrentPreset;
        string outPath = dlg.FileName;

        var progress = new Progress<(int Done, int Total, string Current)>(p =>
        {
            double pct = p.Total > 0 ? p.Done * 100.0 / p.Total : 0;
            ExportProgressBar.Value = pct;
            StatsText.Text = $"正在打包 ({p.Done}/{p.Total}) · {p.Current}";
        });

        var result = await Task.Run(() =>
            ModPackExporter.ExportToZip(_gameRoot, _roots, outPath, preset, writeManifest, note, progress, ct));

        ExportBtn.IsEnabled = true;
        SaveProfileOnlyBtn.IsEnabled = _saveProfileCallback != null;
        CancelBtn.Content = "关闭";
        RefreshStatsAndToggleLabels();

        if (!result.Success)
        {
            MessageBox.Show(result.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ExportProgressBar.Value = 100;
        var openConfirm = MessageBox.Show(
            $"{result.Message}\n输出路径：{result.OutputPath}\n\n已记忆本次导出的文件勾选列表（保存在预设中，下次导出自动应用）。\n是否打开所在文件夹？",
            "导出完成",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);
        if (openConfirm == MessageBoxResult.Yes && File.Exists(result.OutputPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{result.OutputPath}\"") { UseShellExecute = true });
        }
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_exportCts != null && !ExportBtn.IsEnabled)
        {
            _exportCts.Cancel();
            return;
        }
        Close();
    }
}
