using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;

namespace DDEN.ModManager;

public partial class PresetManagerDialog : Window
{
    private readonly PresetStoreData _store;
    private readonly IReadOnlyList<ModEntry> _liveMods;
    private readonly IReadOnlyDictionary<string, bool> _stagedStates;

    public string? RequestedSelectPresetId { get; private set; }

    public PresetManagerDialog(
        PresetStoreData store,
        IReadOnlyList<ModEntry> liveMods,
        IReadOnlyDictionary<string, bool> stagedStates,
        string activePresetId)
    {
        InitializeComponent();
        ThemeManager.UpdateWindowChromeCaption(this, 40, ThemeManager.CurrentScalePercent);
        _store = store;
        _liveMods = liveMods;
        _stagedStates = stagedStates;

        RefreshList(activePresetId);
    }

    private void RefreshList(string? selectId = null)
    {
        var items = _store.Presets.Select(p => new PresetRowViewModel(p)).ToList();
        PresetsListBox.ItemsSource = items;

        if (items.Count == 0)
        {
            UpdateButtonsState(null);
            return;
        }

        var match = items.FirstOrDefault(i => i.Preset.Id == selectId) ?? items[0];
        PresetsListBox.SelectedItem = match;
    }

    private ModPreset? SelectedPreset => (PresetsListBox.SelectedItem as PresetRowViewModel)?.Preset;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var preset = SelectedPreset;
        UpdateButtonsState(preset);
    }

    private void UpdateButtonsState(ModPreset? preset)
    {
        bool has = preset != null;
        SaveMetaBtn.IsEnabled = has;
        CloneBtn.IsEnabled = has;
        DeleteBtn.IsEnabled = has;
        SelectAndStageBtn.IsEnabled = has;
        ClearExportBtn.IsEnabled = preset?.ExportProfile != null;

        if (preset == null)
        {
            NameBox.Text = "";
            DescBox.Text = "";
            ProtectLoaderCheck.IsChecked = true;
            DetailInfoText.Text = "当前暂无已保存预设，可点击上方按钮新建。";
            return;
        }

        NameBox.Text = preset.Name;
        DescBox.Text = preset.Description;
        ProtectLoaderCheck.IsChecked = preset.ProtectModLoader;

        string expInfo = preset.ExportProfile == null
            ? "未保存导出配置（首次导出后将自动记忆）"
            : $"已记忆导出预设={preset.ExportProfile.PresetType} · 排除项 {preset.ExportProfile.ExcludedPaths.Count}";
        DetailInfoText.Text = $"ID: {preset.Id}\n启用模组: {preset.EnabledModKeys.Count} · 已知基线: {preset.KnownModKeys.Count}\n导出记忆: {expInfo}\n更新时间: {preset.UpdatedAtUtc}";
    }

    private void OnCreateFromCurrentClick(object sender, RoutedEventArgs e)
    {
        string rawName = string.IsNullOrWhiteSpace(NameBox.Text)
            ? $"预设 #{_store.Presets.Count + 1}"
            : NameBox.Text.Trim();
        var preset = new ModPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = EnsureUniqueName(rawName),
            Description = DescBox.Text?.Trim() ?? "",
            ProtectModLoader = ProtectLoaderCheck.IsChecked == true,
            EnabledModKeys = _liveMods.Where(m => _stagedStates.TryGetValue(m.Key, out bool en) ? en : m.Enabled)
                .Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            KnownModKeys = _liveMods.Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
        _store.Presets.Add(preset);
        PresetStore.Save(_store);
        RefreshList(preset.Id);
    }

    private void OnCreateVanillaClick(object sender, RoutedEventArgs e)
    {
        string name = EnsureUniqueName("纯原版（全停用）");
        var preset = new ModPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Description = "仅保留 ModLoader（若启用保护），停用全部 plugins",
            ProtectModLoader = ProtectLoaderCheck.IsChecked == true,
            EnabledModKeys = new List<string>(),
            KnownModKeys = _liveMods.Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
        _store.Presets.Add(preset);
        PresetStore.Save(_store);
        RefreshList(preset.Id);
    }

    private void OnSaveMetaClick(object sender, RoutedEventArgs e)
    {
        var preset = SelectedPreset;
        if (preset == null) return;
        string name = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("预设名称不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        preset.Name = name;
        preset.Description = (DescBox.Text ?? "").Trim();
        preset.ProtectModLoader = ProtectLoaderCheck.IsChecked == true;
        preset.UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        PresetStore.Save(_store);
        RefreshList(preset.Id);
    }

    private void OnCloneClick(object sender, RoutedEventArgs e)
    {
        var src = SelectedPreset;
        if (src == null) return;
        var clone = new ModPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = EnsureUniqueName(src.Name + " - 副本"),
            Description = src.Description,
            ProtectModLoader = src.ProtectModLoader,
            EnabledModKeys = new List<string>(src.EnabledModKeys),
            KnownModKeys = new List<string>(src.KnownModKeys),
            ExportProfile = src.ExportProfile == null ? null : new PresetExportProfile
            {
                PresetType = src.ExportProfile.PresetType,
                WriteManifest = src.ExportProfile.WriteManifest,
                Note = src.ExportProfile.Note,
                ExcludedPaths = new List<string>(src.ExportProfile.ExcludedPaths),
                ExplicitlyIncludedPaths = new List<string>(src.ExportProfile.ExplicitlyIncludedPaths),
                UpdatedAtUtc = src.ExportProfile.UpdatedAtUtc
            },
            UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
        _store.Presets.Add(clone);
        PresetStore.Save(_store);
        RefreshList(clone.Id);
    }

    private void OnClearExportProfileClick(object sender, RoutedEventArgs e)
    {
        var preset = SelectedPreset;
        if (preset == null) return;
        preset.ExportProfile = null;
        PresetStore.Save(_store);
        RefreshList(preset.Id);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        var preset = SelectedPreset;
        if (preset == null) return;
        if (_store.Presets.Count <= 1)
        {
            MessageBox.Show("请至少保留一套预设。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show($"确定删除预设「{preset.Name}」吗？（不会删除游戏内的模组文件）", "删除预设", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _store.Presets.Remove(preset);
        PresetStore.Save(_store);
        RefreshList();
    }

    private void OnSelectAndStageClick(object sender, RoutedEventArgs e)
    {
        var preset = SelectedPreset;
        if (preset == null) return;
        RequestedSelectPresetId = preset.Id;
        DialogResult = true;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private string EnsureUniqueName(string baseName)
    {
        string candidate = baseName;
        int n = 2;
        while (_store.Presets.Any(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseName} ({n++})";
        }
        return candidate;
    }

    private sealed class PresetRowViewModel
    {
        public PresetRowViewModel(ModPreset preset) => Preset = preset;
        public ModPreset Preset { get; }
        public string Name => Preset.Name;
        public string ModCountText => $"{Preset.EnabledModKeys.Count} MODS";
        public string SubText => string.IsNullOrWhiteSpace(Preset.Description)
            ? (Preset.ExportProfile != null ? $"已保存导出清单 ({Preset.ExportProfile.PresetType})" : "无备注")
            : Preset.Description + (Preset.ExportProfile != null ? "  ·  已记忆导出清单" : "");
    }
}
