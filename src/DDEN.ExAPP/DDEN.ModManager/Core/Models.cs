using System.Collections.Generic;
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

public sealed class ModDependencyInfo
{
    public string Guid { get; init; } = "";
    public bool IsSoft { get; init; }
    public string MinVersion { get; init; } = "";
}

public sealed class ModEntry
{
    public string Key { get; init; } = "";
    public string Name { get; set; } = "";
    public string Guid { get; set; } = "";
    public string Version { get; set; } = "";
    public ModKind Kind { get; init; }
    public bool Enabled { get; set; }
    public bool IsLegacyDisabledSuffix { get; init; }
    public bool IsFolderUnit { get; init; }
    public bool IsHardlinked { get; set; }
    public string RelativePath { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string UnitPath { get; init; } = "";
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
    public List<string> InvolvedModKeys { get; init; } = new();
    public List<string> InvolvedModNames { get; init; } = new();
}

public sealed class InstallResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public string LayoutDetected { get; init; } = "";
    public bool ReplacedExisting { get; init; }
    public bool UsedHardlinks { get; init; }
    public int FilesWritten { get; init; }
    public int ConfigsPreserved { get; init; }
    public List<string> TargetPaths { get; init; } = new();
}

public sealed class ManagerSettings
{
    public string GameRoot { get; set; } = "";
    public DeployMode DeployMode { get; set; } = DeployMode.StandardReplace;
    public bool SuppressNativeSplashWhenLaunched { get; set; } = true;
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
