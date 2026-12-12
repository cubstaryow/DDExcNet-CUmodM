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
    private static Brush BrushCyanBg => ThemeManager.MintSoftBg;
    private static Brush BrushMintBg => ThemeManager.MintSoftBg;
    private static Brush BrushAmberBg => ThemeManager.ConflictBgWarn;
    private static Brush BrushErrBg => ThemeManager.ConflictBgErr;

    private readonly List<PackageImportPlan> _plans;
    private bool _syncingOptions;
    private bool _isInitialized;

    public IReadOnlyList<PackageImportPlan> SelectedPlans => _plans.Where(p => p.SelectedForImport && p.Inspection.Success).ToList();

    public ImportPreviewDialog(IReadOnlyList<PackageInspectionResult> inspections, DeployMode deployMode)
    {
        InitializeComponent();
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
        RefreshMappingsPreview(ActivePlan);
        UpdateFooterState();
    }

    private void ShowPlan(PackageImportPlan plan)
    {
        var ins = plan.Inspection;
        PkgTitleText.Text = ins.PackageName;
        PkgKindText.Text = plan.KindLabel;
        PkgKindBadge.Background = plan.KindBg;
        PkgKindBadge.BorderBrush = plan.KindBorder;
        PkgKindText.Foreground = plan.KindFg;

        if (!ins.Success)
        {
            PkgStatsText.Text = "无法识别";
            PkgLayoutText.Text = ins.ErrorMessage;
            PkgPluginsText.Visibility = Visibility.Collapsed;
            ComponentChipsPanel.Children.Clear();
            WarningsCard.Visibility = Visibility.Visible;
            WarningsText.Text = ins.ErrorMessage;
            OptCoreCheck.Visibility = OptPluginsCheck.Visibility = OptLangCheck.Visibility = OptAssetsCheck.Visibility = OptOverwriteCfgCheck.Visibility = Visibility.Collapsed;
            MappingsList.ItemsSource = Array.Empty<object>();
            return;
        }

        PkgStatsText.Text = $"{ins.TotalFileCount} 文件 · {ExportTreeNode.FormatBytes(ins.TotalBytes)}";
        string manifestNote = ins.Manifest != null && !string.IsNullOrWhiteSpace(ins.Manifest.Note)
            ? $"  |  导出备注：{ins.Manifest.Note}"
            : "";
        PkgLayoutText.Text = $"识别布局：{ins.LayoutDescription}{manifestNote}";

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

        if (ins.Warnings.Count > 0)
        {
            WarningsCard.Visibility = Visibility.Visible;
            WarningsText.Text = string.Join("\n", ins.Warnings.Select(w => "• " + w));
        }
        else
        {
            WarningsCard.Visibility = Visibility.Collapsed;
        }

        _syncingOptions = true;
        try
        {
            OptCoreCheck.Visibility = (ins.ContainsBepInExCore || ins.ContainsDoorstopRoot) ? Visibility.Visible : Visibility.Collapsed;
            OptPluginsCheck.Visibility = (ins.ContainsPlugins || ins.ContainsPatchers) ? Visibility.Visible : Visibility.Collapsed;
            OptLangCheck.Visibility = ins.ContainsLanguageFiles ? Visibility.Visible : Visibility.Collapsed;
            OptAssetsCheck.Visibility = ins.ContainsCustomSprites ? Visibility.Visible : Visibility.Collapsed;
            OptOverwriteCfgCheck.Visibility = (ins.ContainsConfig || ins.ConfigConflictCount > 0) ? Visibility.Visible : Visibility.Collapsed;

            OptCoreCheck.IsChecked = plan.Options.IncludeBepInExCoreAndDoorstop;
            OptPluginsCheck.IsChecked = plan.Options.IncludePluginsAndPatchers;
            OptLangCheck.IsChecked = plan.Options.IncludeLanguageFiles;
            OptAssetsCheck.IsChecked = plan.Options.IncludeAssets;
            OptOverwriteCfgCheck.IsChecked = plan.Options.OverwriteExistingConfigs;
        }
        finally
        {
            _syncingOptions = false;
        }

        RefreshMappingsPreview(plan);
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
        var opt = plan.Options;
        var rows = new List<MappingRowViewModel>();
        foreach (var m in plan.Inspection.Mappings)
        {
            bool included = m.Category switch
            {
                "Doorstop" or "BepInExCore" => opt.IncludeBepInExCoreAndDoorstop,
                "Plugins" or "Patchers" => opt.IncludePluginsAndPatchers,
                "Lang" => opt.IncludeLanguageFiles,
                "CustomSprites" => opt.IncludeAssets,
                "Config" => opt.IncludeBepInExCoreAndDoorstop || opt.IncludePluginsAndPatchers,
                _ => true
            };
            if (!included) continue;
            rows.Add(new MappingRowViewModel(m, opt.OverwriteExistingConfigs));
        }
        MappingsList.ItemsSource = rows;
    }

    private void UpdateFooterState()
    {
        int ready = _plans.Count(p => p.SelectedForImport && p.Inspection.Success);
        int files = _plans.Where(p => p.SelectedForImport && p.Inspection.Success).Sum(p => p.Inspection.TotalFileCount);
        FooterSummaryText.Text = $"将导入 {ready}/{_plans.Count} 个包体 · 最多涉及 {files} 个目标文件";
        ConfirmInstallBtn.IsEnabled = ready > 0;
    }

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

    private sealed class MappingRowViewModel
    {
        private readonly PlannedFileMapping _m;
        private readonly bool _overwriteCfg;

        public MappingRowViewModel(PlannedFileMapping m, bool overwriteCfg)
        {
            _m = m;
            _overwriteCfg = overwriteCfg;
        }

        public string Category => _m.Category;
        public string TargetRelPath => _m.TargetRelPath;
        public string SizeText => ExportTreeNode.FormatBytes(_m.SizeBytes);

        public string ActionLabel => !_m.TargetExists ? "新增"
            : _m.IsConfig && !_overwriteCfg ? "保留本地"
            : "覆盖替换";

        public Brush ActionFg => !_m.TargetExists ? BrushMint
            : _m.IsConfig && !_overwriteCfg ? BrushCyan
            : BrushAmber;

        public Brush ActionBorder => ActionFg;

        public Brush ActionBg => !_m.TargetExists ? BrushMintBg
            : _m.IsConfig && !_overwriteCfg ? BrushCyanBg
            : BrushAmberBg;
    }
}
