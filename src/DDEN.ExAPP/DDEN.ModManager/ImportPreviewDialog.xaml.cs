using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;

namespace DDEN.ModManager;

public partial class ImportPreviewDialog : Window
{
    private static Brush BrushCyan => ThemeManager.AccentPrimary;
    private static Brush BrushMint => ThemeManager.AccentMint;
    private static Brush BrushAmber => ThemeManager.AccentAmber;
    private static Brush BrushCrimson => ThemeManager.AccentCrimson;
    private static Brush BrushMuted => ThemeManager.TextMuted;
    private static Brush BrushCyanBg => ThemeManager.MintSoftBg;
    private static Brush BrushMintBg => ThemeManager.MintSoftBg;
    private static Brush BrushAmberBg => ThemeManager.ConflictBgWarn;
    private static Brush BrushErrBg => ThemeManager.ConflictBgErr;

    private readonly List<PackageImportPlan> _plans;
    private readonly bool _proMode;
    private List<MappingRowViewModel> _currentRows = new();
    private bool _syncingOptions;
    private bool _isInitialized;

    public IReadOnlyList<PackageImportPlan> SelectedPlans => _plans.Where(p => p.SelectedForImport && p.Inspection.Success).ToList();

    public ImportPreviewDialog(IReadOnlyList<PackageInspectionResult> inspections, DeployMode deployMode, bool proMode = false)
    {
        InitializeComponent();
        _proMode = proMode;
        ThemeManager.UpdateWindowChromeCaption(this, 40, ThemeManager.CurrentScalePercent);
        _plans = inspections.Select(i => new PackageImportPlan(i, deployMode)).ToList();

        if (_plans.Count > 1)
        {
            MultiPackageBar.Visibility = Visibility.Visible;
            MultiCountText.Text = $"已鉴别 {_plans.Count} 个导入包体（点击卡片查看详情并按需调整选项）：";
            PackageSelectorList.ItemsSource = _plans;
        }

        PackageSelectorList.SelectedIndex = 0;
        if (_plans.Count == 1)
            ShowPlan(_plans[0]);

        UpdateFooterState();
        _isInitialized = true;
    }

    private PackageImportPlan? ActivePlan
        => PackageSelectorList.SelectedItem as PackageImportPlan ?? _plans.FirstOrDefault();

    private void OnSelectedPackageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        if (ActivePlan != null) ShowPlan(ActivePlan);
    }

    private void OnPackageIncludeCheckClick(object sender, RoutedEventArgs e) => UpdateFooterState();

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _syncingOptions || ActivePlan == null) return;
        var opt = ActivePlan.Options;
        opt.IncludeBepInExCoreAndDoorstop = OptCoreCheck.IsChecked == true;
        opt.IncludePluginsAndPatchers = OptPluginsCheck.IsChecked == true;
        opt.IncludeLanguageFiles = OptLangCheck.IsChecked == true;
        opt.IncludeAssets = OptAssetsCheck.IsChecked == true;
        opt.OverwriteExistingConfigs = OptOverwriteCfgCheck.IsChecked == true;
        opt.FullReplaceOnDdenExport = OptFullReplaceCheck.IsChecked == true;
        RefreshWarnings(ActivePlan);
        RefreshMappingsPreview(ActivePlan);
        UpdateFooterState();
    }

    private void OnMappingFileCheckClick(object sender, RoutedEventArgs e)
    {
        UpdateFileSelectionCount();
        UpdateFooterState();
    }

    private void OnSelectAllFilesClick(object sender, RoutedEventArgs e)
    {
        if (ActivePlan == null) return;
        foreach (var row in _currentRows)
        {
            ActivePlan.Options.ExcludedTargetPaths.Remove(NormalizeRel(row.TargetRelPath));
            row.NotifyIncludedChanged();
        }
        UpdateFileSelectionCount();
        UpdateFooterState();
    }

    private void OnSelectNoneFilesClick(object sender, RoutedEventArgs e)
    {
        if (ActivePlan == null) return;
        foreach (var row in _currentRows)
        {
            ActivePlan.Options.ExcludedTargetPaths.Add(NormalizeRel(row.TargetRelPath));
            row.NotifyIncludedChanged();
        }
        UpdateFileSelectionCount();
        UpdateFooterState();
    }

    private void OnIgnoreDocsClick(object sender, RoutedEventArgs e)
    {
        if (ActivePlan == null) return;
        foreach (var row in _currentRows)
        {
            if (row.TargetRelPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                || row.TargetRelPath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                ActivePlan.Options.ExcludedTargetPaths.Add(NormalizeRel(row.TargetRelPath));
                row.NotifyIncludedChanged();
            }
        }
        UpdateFileSelectionCount();
        UpdateFooterState();
    }

    private void ShowPlan(PackageImportPlan plan)
    {
        var ins = plan.Inspection;
        bool isSingleModClean = !_proMode
            && ins.Success
            && ins.Kind is PackageKind.SingleModArchive or PackageKind.SingleDll
            && ins.DetectedPlugins.Count == 1;

        PkgKindText.Text = plan.KindLabel;
        PkgKindBadge.Background = plan.KindBg;
        PkgKindBadge.BorderBrush = plan.KindBorder;
        PkgKindText.Foreground = plan.KindFg;

        if (!ins.Success)
        {
            PkgTitleText.Text = ins.PackageName;
            PkgSubtitleText.Visibility = Visibility.Collapsed;
            PkgVersionDeltaBadge.Visibility = Visibility.Collapsed;
            PkgStatsText.Text = "无法识别";
            PkgLayoutText.Text = ins.ErrorMessage;
            PkgPluginsText.Visibility = Visibility.Collapsed;
            ComponentChipsPanel.Children.Clear();
            ComponentChipsPanel.Visibility = Visibility.Collapsed;
            WarningsCard.Visibility = Visibility.Visible;
            WarningsText.Text = ins.ErrorMessage;
            OptCoreCheck.Visibility = OptPluginsCheck.Visibility = OptLangCheck.Visibility = OptAssetsCheck.Visibility = OptOverwriteCfgCheck.Visibility = OptFullReplaceCheck.Visibility = Visibility.Collapsed;
            OptionsBar.Visibility = Visibility.Collapsed;
            TargetPrefixText.Visibility = Visibility.Collapsed;
            _currentRows = new List<MappingRowViewModel>();
            MappingsList.ItemsSource = _currentRows;
            FileSelectionCountText.Text = "0/0 已选";
            return;
        }

        if (isSingleModClean)
        {
            var (cleanName, parsedVer) = SplitPluginNameAndVersion(ins.DetectedPlugins[0]);
            PkgTitleText.Text = cleanName;
            PkgSubtitleText.Text = $"来源：{ins.PackageName}";
            PkgSubtitleText.Visibility = Visibility.Visible;
            PkgPluginsText.Visibility = Visibility.Collapsed;
            ComponentChipsPanel.Children.Clear();
            ComponentChipsPanel.Visibility = Visibility.Collapsed;
            ApplyVersionDeltaBadge(ins, parsedVer);
        }
        else
        {
            PkgTitleText.Text = ins.PackageName;
            PkgSubtitleText.Visibility = Visibility.Collapsed;
            PkgVersionDeltaBadge.Visibility = Visibility.Collapsed;
            ComponentChipsPanel.Visibility = Visibility.Visible;

            if (ins.DetectedPlugins.Count > 0)
            {
                PkgPluginsText.Visibility = Visibility.Visible;
                PkgPluginsText.Text = "包含插件：" + string.Join("、", ins.DetectedPlugins);
            }
            else
            {
                PkgPluginsText.Visibility = Visibility.Collapsed;
            }

            BuildComponentChips(ins);
        }

        PkgStatsText.Text = $"{ins.TotalFileCount} 文件 · {ExportTreeNode.FormatBytes(ins.TotalBytes)}";
        string manifestNote = ins.Manifest != null && !string.IsNullOrWhiteSpace(ins.Manifest.Note)
            ? $"  |  导出备注：{ins.Manifest.Note}"
            : "";
        PkgLayoutText.Text = $"识别布局：{ins.LayoutDescription}{manifestNote}";

        RefreshWarnings(plan);

        _syncingOptions = true;
        try
        {
            OptCoreCheck.Visibility = (ins.ContainsBepInExCore || ins.ContainsDoorstopRoot) ? Visibility.Visible : Visibility.Collapsed;
            OptPluginsCheck.Visibility = (ins.ContainsPlugins || ins.ContainsPatchers) ? Visibility.Visible : Visibility.Collapsed;
            OptLangCheck.Visibility = ins.ContainsLanguageFiles ? Visibility.Visible : Visibility.Collapsed;
            OptAssetsCheck.Visibility = ins.ContainsCustomSprites ? Visibility.Visible : Visibility.Collapsed;
            OptOverwriteCfgCheck.Visibility = (ins.ContainsConfig || ins.ConfigConflictCount > 0) ? Visibility.Visible : Visibility.Collapsed;
            OptFullReplaceCheck.Visibility = ins.HasManifest ? Visibility.Visible : Visibility.Collapsed;

            int visibleOpts = 0;
            if (OptCoreCheck.Visibility == Visibility.Visible) visibleOpts++;
            if (OptPluginsCheck.Visibility == Visibility.Visible) visibleOpts++;
            if (OptLangCheck.Visibility == Visibility.Visible) visibleOpts++;
            if (OptAssetsCheck.Visibility == Visibility.Visible) visibleOpts++;
            if (OptOverwriteCfgCheck.Visibility == Visibility.Visible) visibleOpts++;
            if (OptFullReplaceCheck.Visibility == Visibility.Visible) visibleOpts++;
            OptionsBar.Visibility = (isSingleModClean && visibleOpts <= 1) ? Visibility.Collapsed : Visibility.Visible;

            OptCoreCheck.IsChecked = plan.Options.IncludeBepInExCoreAndDoorstop;
            OptPluginsCheck.IsChecked = plan.Options.IncludePluginsAndPatchers;
            OptLangCheck.IsChecked = plan.Options.IncludeLanguageFiles;
            OptAssetsCheck.IsChecked = plan.Options.IncludeAssets;
            OptOverwriteCfgCheck.IsChecked = plan.Options.OverwriteExistingConfigs;
            OptFullReplaceCheck.IsChecked = plan.Options.FullReplaceOnDdenExport;
        }
        finally
        {
            _syncingOptions = false;
        }

        RefreshMappingsPreview(plan);
    }

    private void ApplyVersionDeltaBadge(PackageInspectionResult ins, string fallbackVersion)
    {
        var verMapping = ins.Mappings.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m.IncomingVersion));
        string incoming = verMapping?.IncomingVersion?.Trim() ?? fallbackVersion;
        string installed = verMapping?.InstalledVersion?.Trim() ?? "";

        if (string.IsNullOrEmpty(incoming) && string.IsNullOrEmpty(installed))
        {
            PkgVersionDeltaBadge.Visibility = Visibility.Collapsed;
            return;
        }

        string text;
        Brush fg;
        Brush bg;
        if (string.IsNullOrEmpty(installed))
        {
            text = $"新增安装 v{incoming}";
            fg = BrushMint;
            bg = BrushMintBg;
        }
        else if (TryParseVersion(incoming, out var vNew) && TryParseVersion(installed, out var vOld))
        {
            int cmp = vNew.CompareTo(vOld);
            if (cmp > 0)
            {
                text = $"版本升级 v{installed} → v{incoming}";
                fg = BrushMint;
                bg = BrushMintBg;
            }
            else if (cmp < 0)
            {
                text = $"⚠ 版本降级 v{installed} → v{incoming}";
                fg = BrushAmber;
                bg = BrushAmberBg;
            }
            else
            {
                text = $"覆盖同版本 v{incoming}";
                fg = BrushCyan;
                bg = BrushCyanBg;
            }
        }
        else
        {
            text = $"覆盖 v{installed} → v{incoming}";
            fg = BrushAmber;
            bg = BrushAmberBg;
        }

        PkgVersionDeltaText.Text = text;
        PkgVersionDeltaText.Foreground = fg;
        PkgVersionDeltaBadge.BorderBrush = fg;
        PkgVersionDeltaBadge.Background = bg;
        PkgVersionDeltaBadge.Visibility = Visibility.Visible;
    }

    private static (string Name, string Version) SplitPluginNameAndVersion(string raw)
    {
        string s = (raw ?? "").Trim();
        int idx = s.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
        if (idx > 0 && idx + 2 < s.Length)
        {
            string candidate = s.Substring(idx + 2).Trim();
            if (candidate.Length > 0 && char.IsDigit(candidate[0]))
                return (s.Substring(0, idx).Trim(), candidate);
        }
        return (s, "");
    }

    private static bool TryParseVersion(string? raw, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim().TrimStart('v', 'V');
        int dash = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (dash >= 0) s = s.Substring(0, dash);
        return Version.TryParse(s, out version!);
    }

    private static string GetCommonDirectoryPrefix(IReadOnlyList<PlannedFileMapping> mappings)
    {
        if (mappings.Count == 0) return "";
        var dirs = mappings
            .Select(m =>
            {
                string norm = NormalizeRel(m.TargetRelPath);
                int last = norm.LastIndexOf('/');
                return last >= 0 ? norm.Substring(0, last + 1) : "";
            })
            .ToList();

        string prefix = dirs[0];
        for (int i = 1; i < dirs.Count; i++)
        {
            string d = dirs[i];
            int len = Math.Min(prefix.Length, d.Length);
            int k = 0;
            while (k < len && char.ToUpperInvariant(prefix[k]) == char.ToUpperInvariant(d[k]))
                k++;
            prefix = prefix.Substring(0, k);
            int lastSlash = prefix.LastIndexOf('/');
            prefix = lastSlash >= 0 ? prefix.Substring(0, lastSlash + 1) : "";
            if (prefix.Length == 0) break;
        }
        return prefix;
    }

    private void RefreshWarnings(PackageImportPlan plan)
    {
        var ins = plan.Inspection;
        var lines = ins.Warnings
            .Where(w => plan.Options.FullReplaceOnDdenExport || !w.StartsWith("DDEN 完整导出包完全替换", StringComparison.Ordinal))
            .ToList();

        if (ins.HasManifest && plan.Options.FullReplaceOnDdenExport && ins.ExtraEnabledModsToRetire.Count > 0)
        {
            string names = string.Join("、", ins.ExtraEnabledModsToRetire.Take(6).Select(m => m.Name));
            if (ins.ExtraEnabledModsToRetire.Count > 6) names += $" 等 {ins.ExtraEnabledModsToRetire.Count} 个";
            lines.Add($"将移入停用/镜像库的额外已启用模组：{names}");
        }

        if (lines.Count > 0)
        {
            WarningsCard.Visibility = Visibility.Visible;
            WarningsText.Text = string.Join("\n", lines.Select(w => "• " + w));
        }
        else
        {
            WarningsCard.Visibility = Visibility.Collapsed;
        }
    }

    private void BuildComponentChips(PackageInspectionResult ins)
    {
        ComponentChipsPanel.Children.Clear();
        if (ins.ContainsDoorstopRoot) AddChip("Doorstop 引导", BrushAmber, BrushAmberBg);
        if (ins.ContainsBepInExCore) AddChip("BepInEx Core", BrushAmber, BrushAmberBg);
        if (ins.ContainsPatchers) AddChip("Patchers", BrushCyan, BrushCyanBg);
        if (ins.ContainsPlugins) AddChip("Plugins 模组", BrushMint, BrushMintBg);
        if (ins.ContainsConfig) AddChip($"Config ({ins.ConfigConflictCount} 冲突)", BrushAmber, BrushAmberBg);
        if (ins.ContainsLanguageFiles) AddChip("Lang 语言包", BrushCyan, BrushCyanBg);
        if (ins.ContainsCustomSprites) AddChip("CustomSprites 皮肤", BrushMint, BrushMintBg);
    }

    private void AddChip(string text, Brush fg, Brush bg)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontFamily = (FontFamily)FindResource("MonoFont"),
            FontSize = 10.5,
            Foreground = fg
        };
        var border = new Border
        {
            Background = bg,
            BorderBrush = fg,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 6, 4),
            Child = tb
        };
        ComponentChipsPanel.Children.Add(border);
    }

    private void RefreshMappingsPreview(PackageImportPlan plan)
    {
        var ins = plan.Inspection;
        var opt = plan.Options;
        bool isSingleModClean = !_proMode
            && ins.Kind is PackageKind.SingleModArchive or PackageKind.SingleDll
            && ins.DetectedPlugins.Count == 1;

        var filtered = ins.Mappings.Where(m => IsCategorySelected(m.Category, opt)).ToList();
        string stripPrefix = isSingleModClean ? GetCommonDirectoryPrefix(filtered) : "";
        bool hideCategory = isSingleModClean && filtered.Select(m => m.Category).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1;

        if (!string.IsNullOrEmpty(stripPrefix))
        {
            TargetPrefixText.Text = $"目标目录：{stripPrefix}";
            TargetPrefixText.Visibility = Visibility.Visible;
        }
        else
        {
            TargetPrefixText.Visibility = Visibility.Collapsed;
        }

        var rows = new List<MappingRowViewModel>(filtered.Count);
        foreach (var m in filtered)
            rows.Add(new MappingRowViewModel(m, opt, stripPrefix, hideCategory));
        _currentRows = rows;
        MappingsList.ItemsSource = _currentRows;
        UpdateFileSelectionCount();
    }

    private static bool IsCategorySelected(string category, InstallOptions opt) => category switch
    {
        "Doorstop" or "BepInExCore" => opt.IncludeBepInExCoreAndDoorstop,
        "Plugins" or "Patchers" => opt.IncludePluginsAndPatchers,
        "Lang" => opt.IncludeLanguageFiles,
        "CustomSprites" => opt.IncludeAssets,
        "Config" => opt.IncludeBepInExCoreAndDoorstop || opt.IncludePluginsAndPatchers,
        _ => true
    };

    private void UpdateFileSelectionCount()
    {
        int included = _currentRows.Count(r => r.IsIncluded);
        FileSelectionCountText.Text = $"{included}/{_currentRows.Count} 已选";
    }

    private void UpdateFooterState()
    {
        int ready = 0;
        int files = 0;
        foreach (var plan in _plans.Where(p => p.SelectedForImport && p.Inspection.Success))
        {
            int count = plan.Inspection.Mappings.Count(m =>
                IsCategorySelected(m.Category, plan.Options)
                && !plan.Options.ExcludedTargetPaths.Contains(NormalizeRel(m.TargetRelPath)));
            if (count > 0) ready++;
            files += count;
        }
        FooterSummaryText.Text = $"将导入 {ready}/{_plans.Count} 个包体 · 涉及 {files} 个目标文件";
        ConfirmInstallBtn.IsEnabled = ready > 0 && files > 0;
    }

    private static string NormalizeRel(string path)
        => (path ?? "").Replace('\\', '/').TrimStart('/');

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    public sealed class PackageImportPlan : INotifyPropertyChanged
    {
        private bool _selectedForImport;
        public event PropertyChangedEventHandler? PropertyChanged;

        public PackageImportPlan(PackageInspectionResult inspection, DeployMode deployMode)
        {
            Inspection = inspection;
            _selectedForImport = inspection.Success;
            Options = new InstallOptions { DeployMode = deployMode };
        }

        public PackageInspectionResult Inspection { get; }
        public InstallOptions Options { get; }
        public string PackageName => Inspection.PackageName;

        public bool SelectedForImport
        {
            get => _selectedForImport;
            set
            {
                if (_selectedForImport == value) return;
                _selectedForImport = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedForImport)));
            }
        }

        public string KindLabel => Inspection.Kind switch
        {
            PackageKind.SingleDll => "单文件 DLL",
            PackageKind.SingleModArchive => "单 Mod 压缩包",
            PackageKind.MultiModBundle => "多 Mod 整合包",
            PackageKind.FullBepInExPack => Inspection.HasManifest ? "DDEN 完整导出包" : "完整 BepInEx 整合包",
            PackageKind.LanguagePack => "语言文件包",
            PackageKind.AssetPack => "皮肤 / 资源包",
            _ => "未识别包体"
        };

        public Brush KindFg => Inspection.Kind switch
        {
            PackageKind.SingleDll or PackageKind.LanguagePack => BrushCyan,
            PackageKind.FullBepInExPack => BrushAmber,
            PackageKind.Unknown => BrushCrimson,
            _ => BrushMint
        };

        public Brush KindBorder => KindFg;

        public Brush KindBg => Inspection.Kind switch
        {
            PackageKind.SingleDll or PackageKind.LanguagePack => BrushCyanBg,
            PackageKind.FullBepInExPack => BrushAmberBg,
            PackageKind.Unknown => BrushErrBg,
            _ => BrushMintBg
        };
    }

    private sealed class MappingRowViewModel : INotifyPropertyChanged
    {
        private readonly PlannedFileMapping _m;
        private readonly InstallOptions _options;
        private readonly string _displayPath;
        private readonly bool _hideCategory;
        public event PropertyChangedEventHandler? PropertyChanged;

        public MappingRowViewModel(PlannedFileMapping m, InstallOptions options, string stripPrefix = "", bool hideCategory = false)
        {
            _m = m;
            _options = options;
            _hideCategory = hideCategory;
            string norm = NormalizeRel(m.TargetRelPath);
            _displayPath = !string.IsNullOrEmpty(stripPrefix) && norm.StartsWith(stripPrefix, StringComparison.OrdinalIgnoreCase)
                ? norm.Substring(stripPrefix.Length)
                : m.TargetRelPath;
        }

        public string Category => _m.Category;
        public Visibility CategoryColVisibility => _hideCategory ? Visibility.Collapsed : Visibility.Visible;
        public string TargetRelPath => _m.TargetRelPath;
        public string DisplayPath => _displayPath;
        public string SizeText => ExportTreeNode.FormatBytes(_m.SizeBytes);

        public bool IsIncluded
        {
            get => !_options.ExcludedTargetPaths.Contains(NormalizeRel(_m.TargetRelPath));
            set
            {
                string key = NormalizeRel(_m.TargetRelPath);
                bool changed = value
                    ? _options.ExcludedTargetPaths.Remove(key)
                    : _options.ExcludedTargetPaths.Add(key);
                if (changed) NotifyIncludedChanged();
            }
        }

        public void NotifyIncludedChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIncluded)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowOpacity)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionFg)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionBorder)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionBg)));
        }

        public double RowOpacity => IsIncluded ? 1.0 : 0.45;

        public string RowToolTip => _m.ReplacedModPaths.Count > 0
            ? $"{_m.TargetRelPath}\n将替换并移除旧模组：{string.Join("、", _m.ReplacedModPaths)}"
            : _m.TargetRelPath;

        public string ActionLabel => !IsIncluded ? "已忽略"
            : _m.IsConfig && !_options.OverwriteExistingConfigs && _m.TargetExists ? "保留本地"
            : _m.ReplacesDifferentPath ? "替换旧版"
            : _m.TargetExists ? "覆盖替换"
            : "新增";

        public Brush ActionFg => !IsIncluded ? BrushMuted
            : _m.IsConfig && !_options.OverwriteExistingConfigs && _m.TargetExists ? BrushCyan
            : _m.ReplacesDifferentPath || _m.TargetExists ? BrushAmber
            : BrushMint;

        public Brush ActionBorder => ActionFg;

        public Brush ActionBg => !IsIncluded ? Brushes.Transparent
            : _m.IsConfig && !_options.OverwriteExistingConfigs && _m.TargetExists ? BrushCyanBg
            : _m.ReplacesDifferentPath || _m.TargetExists ? BrushAmberBg
            : BrushMintBg;
    }
}
