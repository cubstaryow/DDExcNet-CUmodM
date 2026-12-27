using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace DDEN.ModManager.Core;

public enum ModKind
{
    Plugin,
    Patcher
}

public enum DeployMode
{
    StandardReplace = 0,
    HardlinkLibrary = 1
}

public enum ConflictSeverity
{
    None = 0,
    Info = 1,
    Warning = 2,
    Error = 3
}

public enum PackageKind
{
    Unknown = 0,
    SingleDll = 1,
    SingleModArchive = 2,
    MultiModBundle = 3,
    FullBepInExPack = 4,
    LanguagePack = 5,
    AssetPack = 6
}

public enum ExportPreset
{
    FullPack = 0,
    ModsAndLang = 1,
    PluginsOnly = 2
}

public enum EventMonitorMode
{
    Off = 0,
    ErrorsOnly = 1,
    All = 2
}

public enum AppTheme
{
    TacticalCyan = 0,
    DeepCaveAmber = 1,
    CrimsonProtocol = 2,
    ArcticLight = 3
}

public sealed class ModDependencyInfo
{
    public string Guid { get; init; } = "";
    public bool IsSoft { get; init; }
    public string MinVersion { get; init; } = "";
}

public sealed class ModEntry
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Guid { get; set; } = "";
    public string Version { get; set; } = "";
    public ModKind Kind { get; init; }
    public bool Enabled { get; set; }
    public bool IsLegacyDisabledSuffix { get; init; }
    public bool RequiresShared { get; init; }
    public bool IsFolderUnit { get; set; }
    public bool IsHardlinked { get; set; }
    public string RelativePath { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string UnitPath { get; set; } = "";
    public string FileName { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long SizeBytes { get; init; }
    public List<ModDependencyInfo> Dependencies { get; init; } = new();
    public List<string> Incompatibilities { get; init; } = new();
    public List<string> HarmonyTargets { get; init; } = new();

    public ConflictSeverity ConflictSeverity { get; set; }
    public string ConflictSummary { get; set; } = "";
    public double? LiveLoadMs { get; set; }
    public string LiveStatus { get; set; } = "";

    public string KindBadge => Kind == ModKind.Patcher ? "PATCHER" : IsFolderUnit ? "BUNDLE" : "PLUGIN";
}

public sealed class ConflictIssue
{
    public ConflictSeverity Severity { get; init; }
    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Suggestion { get; init; } = "";
    public string ActionType { get; init; } = "";
    public string ActionTargetKey { get; init; } = "";
    public string ActionLabel { get; init; } = "";
    public List<string> InvolvedModKeys { get; init; } = new();
    public List<string> InvolvedModNames { get; init; } = new();
}

public sealed class InstallResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public PackageKind PackageKind { get; init; }
    public string LayoutDetected { get; init; } = "";
    public bool ReplacedExisting { get; init; }
    public bool UsedHardlinks { get; init; }
    public int FilesWritten { get; init; }
    public int ConfigsPreserved { get; init; }
    public int SkippedFiles { get; init; }
    public int RemovedDuplicateFiles { get; init; }
    public int RetiredExtraMods { get; init; }
    public List<string> TargetPaths { get; init; } = new();
}

public sealed class PlannedFileMapping
{
    public string SourceFullPath { get; init; } = "";
    public string TargetRelPath { get; init; } = "";
    public string Category { get; init; } = "Plugins";
    public long SizeBytes { get; init; }
    public bool TargetExists { get; init; }
    public bool IsConfig { get; init; }
    public string PluginGuid { get; init; } = "";
    public string InstalledVersion { get; init; } = "";
    public string IncomingVersion { get; init; } = "";
    public bool ReplacesDifferentPath { get; init; }
    public List<string> ReplacedModPaths { get; init; } = new();
    public List<ModEntry> ReplacedExistingMods { get; init; } = new();
}

public sealed class InstallOptions
{
    public DeployMode DeployMode { get; set; } = DeployMode.StandardReplace;
    public bool IncludeBepInExCoreAndDoorstop { get; set; } = true;
    public bool IncludePluginsAndPatchers { get; set; } = true;
    public bool IncludeLanguageFiles { get; set; } = true;
    public bool IncludeAssets { get; set; } = true;
    public bool OverwriteExistingConfigs { get; set; } = false;
    public HashSet<string> ExcludedTargetPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool FullReplaceOnDdenExport { get; set; } = true;
}

public sealed class ExportManifest
{
    [JsonPropertyName("formatVersion")]
    public int FormatVersion { get; set; } = 1;

    [JsonPropertyName("generator")]
    public string Generator { get; set; } = "DDEN.ModManager";

    [JsonPropertyName("createdAtUtc")]
    public string CreatedAtUtc { get; set; } = "";

    [JsonPropertyName("preset")]
    public string Preset { get; set; } = "";

    [JsonPropertyName("note")]
    public string Note { get; set; } = "";

    [JsonPropertyName("fileCount")]
    public int FileCount { get; set; }

    [JsonPropertyName("sections")]
    public List<string> Sections { get; set; } = new();
}

public sealed class PackageInspectionResult
{
    public bool Success { get; init; }
    public string ErrorMessage { get; init; } = "";
    public string SourcePath { get; init; } = "";
    public string PackageName { get; init; } = "";
    public PackageKind Kind { get; init; }
    public string LayoutDescription { get; init; } = "";
    public bool HasManifest { get; init; }
    public ExportManifest? Manifest { get; init; }
    public bool ContainsDoorstopRoot { get; init; }
    public bool ContainsBepInExCore { get; init; }
    public bool ContainsPatchers { get; init; }
    public bool ContainsPlugins { get; init; }
    public bool ContainsConfig { get; init; }
    public bool ContainsLanguageFiles { get; init; }
    public bool ContainsCustomSprites { get; init; }
    public bool ReplacedExisting { get; init; }
    public int TotalFileCount { get; init; }
    public long TotalBytes { get; init; }
    public int OverwriteCount { get; init; }
    public int ConfigConflictCount { get; init; }
    public List<string> DetectedPlugins { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
    public List<PlannedFileMapping> Mappings { get; init; } = new();
    public List<ModEntry> ExtraEnabledModsToRetire { get; init; } = new();
    public List<string> ReplacedOldModDescriptions { get; init; } = new();
}

public sealed class ExportResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public string OutputPath { get; init; } = "";
    public int FileCount { get; init; }
    public long UncompressedBytes { get; init; }
    public long ArchiveBytes { get; init; }
}

public sealed class ExportTreeNode : INotifyPropertyChanged
{
    private bool? _isChecked = true;
    private bool _isExpanded;
    private bool _isVisible = true;
    private bool _updating;
    private int _cachedFileCount = -1;
    private long _cachedTotalBytes = -1;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; init; } = "";
    public string RelativePath { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string Category { get; init; } = "";
    public bool IsDirectory { get; init; }
    public long SizeBytes { get; set; }
    public bool IsDisabledByDefault { get; init; }
    public ExportTreeNode? Parent { get; set; }
    public ObservableCollection<ExportTreeNode> Children { get; } = new();

    public string SizeText => IsDirectory
        ? $"{CountFiles()} 项 ({FormatBytes(SumBytes())})"
        : IsDisabledByDefault ? $"{FormatBytes(SizeBytes)} [停用]" : FormatBytes(SizeBytes);

    public bool? IsChecked
    {
        get => _isChecked;
        set
        {
            bool target = value ?? false;
            if (_isChecked == target) return;
            SetCheckedInternal(target, updateChildren: true, updateParent: true);
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            OnPropertyChanged();
        }
    }

    internal void SetCheckedInternal(bool? value, bool updateChildren, bool updateParent)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            _isChecked = value;
            OnPropertyChanged(nameof(IsChecked));

            if (updateChildren && value.HasValue)
            {
                foreach (var child in Children)
                    child.SetCheckedInternal(value.Value, updateChildren: true, updateParent: false);
            }
        }
        finally
        {
            _updating = false;
        }

        if (updateParent)
            Parent?.RecomputeFromChildren();
    }

    internal void RecomputeFromChildren()
    {
        if (Children.Count == 0) return;
        bool allTrue = true;
        bool allFalse = true;
        foreach (var child in Children)
        {
            if (child.IsChecked == true) allFalse = false;
            else if (child.IsChecked == false) allTrue = false;
            else { allTrue = false; allFalse = false; }
        }
        bool? next = allTrue ? true : allFalse ? false : (bool?)null;
        SetCheckedInternal(next, updateChildren: false, updateParent: true);
    }

    private int CountFiles()
    {
        if (!IsDirectory) return 1;
        if (_cachedFileCount >= 0) return _cachedFileCount;
        int n = 0;
        foreach (var c in Children) n += c.CountFiles();
        _cachedFileCount = n;
        return n;
    }

    private long SumBytes()
    {
        if (!IsDirectory) return SizeBytes;
        if (_cachedTotalBytes >= 0) return _cachedTotalBytes;
        long total = 0;
        foreach (var c in Children) total += c.SumBytes();
        _cachedTotalBytes = total;
        return total;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
        return (bytes / (1024.0 * 1024.0)).ToString("0.##") + " MB";
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ManagerSettings
{
    public string GameRoot { get; set; } = "";
    public DeployMode DeployMode { get; set; } = DeployMode.StandardReplace;
    public bool SuppressNativeSplashWhenLaunched { get; set; } = true;
    public string ActivePresetId { get; set; } = "";
    public bool EnableRuntimeMonitoring { get; set; } = true;
    public EventMonitorMode EventMonitorMode { get; set; } = EventMonitorMode.ErrorsOnly;
    public bool MonitorHarmonyOverlaps { get; set; } = true;
    public AppTheme Theme { get; set; } = AppTheme.TacticalCyan;
    public int UiScalePercent { get; set; } = 100;
    public bool ProMode { get; set; } = false;
    public bool GroupByFolder { get; set; } = true;
    public bool CollapseGroupsByDefault { get; set; } = false;
    public List<string> CollapsedFolders { get; set; } = new();
}

public sealed class PresetExportProfile
{
    public ExportPreset PresetType { get; set; } = ExportPreset.FullPack;
    public bool WriteManifest { get; set; } = true;
    public string Note { get; set; } = "";
    public List<string> ExcludedPaths { get; set; } = new();
    public List<string> ExplicitlyIncludedPaths { get; set; } = new();
    public string UpdatedAtUtc { get; set; } = "";
}

public sealed class ModPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool ProtectModLoader { get; set; } = true;
    public List<string> EnabledModKeys { get; set; } = new();
    public List<string> KnownModKeys { get; set; } = new();
    public PresetExportProfile? ExportProfile { get; set; }
    public string UpdatedAtUtc { get; set; } = "";
}

public sealed class PresetStoreData
{
    public List<ModPreset> Presets { get; set; } = new();
    public PresetExportProfile? DefaultExportProfile { get; set; }
}

public sealed class PresetDiffPlan
{
    public Dictionary<string, bool> StagedStates { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> NewlyInstalledKeys { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> MissingPresetKeys { get; init; } = new();
    public int ToEnableCount { get; init; }
    public int ToDisableCount { get; init; }
}

public sealed class PresetDeployResult
{
    public bool Success { get; init; }
    public int EnabledCount { get; init; }
    public int DisabledCount { get; init; }
    public string Message { get; init; } = "";
}

public sealed class PluginTimingSnapshot
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("durationMs")]
    public double DurationMs { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";
}

public sealed class RuntimeEventSnapshot
{
    [JsonPropertyName("timeUtc")]
    public string TimeUtc { get; set; } = "";

    [JsonPropertyName("level")]
    public string Level { get; set; } = "";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "";

    [JsonPropertyName("category")]
    public string Category { get; set; } = "";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("count")]
    public int Count { get; set; } = 1;
}

public sealed class RuntimeOverlapSnapshot
{
    [JsonPropertyName("target")]
    public string Target { get; set; } = "";

    [JsonPropertyName("owners")]
    public string[] Owners { get; set; } = System.Array.Empty<string>();

    [JsonPropertyName("prefixes")]
    public int Prefixes { get; set; }

    [JsonPropertyName("postfixes")]
    public int Postfixes { get; set; }

    [JsonPropertyName("transpilers")]
    public int Transpilers { get; set; }

    [JsonPropertyName("risk")]
    public string Risk { get; set; } = "info";
}

public sealed class TelemetrySnapshot
{
    [JsonPropertyName("pid")]
    public int Pid { get; set; }

    [JsonPropertyName("startedAtUtc")]
    public string StartedAtUtc { get; set; } = "";

    [JsonPropertyName("updatedAtUtc")]
    public string UpdatedAtUtc { get; set; } = "";

    [JsonPropertyName("gameRoot")]
    public string GameRoot { get; set; } = "";

    [JsonPropertyName("pipeName")]
    public string PipeName { get; set; } = "";

    [JsonPropertyName("stage")]
    public string Stage { get; set; } = "";

    [JsonPropertyName("currentPlugin")]
    public string CurrentPlugin { get; set; } = "";

    [JsonPropertyName("completed")]
    public int Completed { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("elapsedSec")]
    public double ElapsedSec { get; set; }

    [JsonPropertyName("stalled")]
    public bool Stalled { get; set; }

    [JsonPropertyName("error")]
    public string Error { get; set; } = "";

    [JsonPropertyName("pluginTimings")]
    public List<PluginTimingSnapshot> PluginTimings { get; set; } = new();

    [JsonPropertyName("runtimeEvents")]
    public List<RuntimeEventSnapshot> RuntimeEvents { get; set; } = new();

    [JsonPropertyName("runtimeOverlaps")]
    public List<RuntimeOverlapSnapshot> RuntimeOverlaps { get; set; } = new();
}
