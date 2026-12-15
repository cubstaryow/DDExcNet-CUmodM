using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;

namespace DDEN.ModManager.Core;

public static class ModScanner
{
    public sealed class AssemblyMetadata
    {
        public bool IsPlugin { get; set; }
        public string Guid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "";
        public List<ModDependencyInfo> Dependencies { get; } = new();
        public List<string> Incompatibilities { get; } = new();
        public List<string> HarmonyTargets { get; } = new();
    }

    public static List<ModEntry> ScanAll(string gameRoot)
    {
        var results = new List<ModEntry>();
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return results;

        var visitedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPluginsRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPatchersRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void ScanOnce(string dir, ModKind kind, bool enabled, HashSet<string>? skipRelSet = null, HashSet<string>? collectRelSet = null)
        {
            string norm = Path.GetFullPath(dir);
            if (visitedRoots.Add(norm)) ScanKindRoot(results, norm, kind, enabled, skipRelSet, collectRelSet);
        }

        ScanOnce(GameLocator.GetPluginsDir(gameRoot), ModKind.Plugin, enabled: true, collectRelSet: seenPluginsRel);
        ScanOnce(Path.Combine(GameLocator.GetDisabledRoot(gameRoot), "plugins"), ModKind.Plugin, enabled: false, collectRelSet: seenPluginsRel);
        ScanOnce(Path.Combine(GameLocator.GetLegacyDisabledRoot(gameRoot), "plugins"), ModKind.Plugin, enabled: false, collectRelSet: seenPluginsRel);
        ScanOnce(HardlinkLibraryService.GetMirrorKindRoot(gameRoot, ModKind.Plugin), ModKind.Plugin, enabled: false, skipRelSet: seenPluginsRel);

        ScanOnce(GameLocator.GetPatchersDir(gameRoot), ModKind.Patcher, enabled: true, collectRelSet: seenPatchersRel);
        ScanOnce(Path.Combine(GameLocator.GetDisabledRoot(gameRoot), "patchers"), ModKind.Patcher, enabled: false, collectRelSet: seenPatchersRel);
        ScanOnce(Path.Combine(GameLocator.GetLegacyDisabledRoot(gameRoot), "patchers"), ModKind.Patcher, enabled: false, collectRelSet: seenPatchersRel);
        ScanOnce(HardlinkLibraryService.GetMirrorKindRoot(gameRoot, ModKind.Patcher), ModKind.Patcher, enabled: false, skipRelSet: seenPatchersRel);

        // If a top-level folder (e.g. MultiSuite/) has entries in BOTH active and disabled/library states,
        // keep all its entries granular (IsFolderUnit = false) so toggling one doesn't swallow siblings.
        var splitTopFolders = results
            .Select(m => (Kind: m.Kind, Top: GetTopFolderSegment(m.RelativePath), Enabled: m.Enabled))
            .Where(x => !string.IsNullOrEmpty(x.Top))
            .GroupBy(x => (x.Kind, Top: x.Top!.ToLowerInvariant()))
            .Where(g => g.Any(x => x.Enabled) && g.Any(x => !x.Enabled))
            .Select(g => g.Key)
            .ToHashSet();

        foreach (var entry in results)
        {
            if (entry.IsFolderUnit)
            {
                string? top = GetTopFolderSegment(entry.RelativePath);
                if (!string.IsNullOrEmpty(top) && splitTopFolders.Contains((entry.Kind, top.ToLowerInvariant())))
                {
                    entry.IsFolderUnit = false;
                    entry.UnitPath = entry.FullPath;
                }
            }
        }

        var ordered = results
            .OrderByDescending(m => m.Enabled)
            .ThenBy(m => m.Kind)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ordered)
        {
            if (seenKeys.Add(entry.Key)) continue;

            string baseKey = entry.Key;
            string suffix = entry.RelativePath.Replace('\\', '/').ToLowerInvariant();
            string candidate = $"{baseKey}#{suffix}";
            if (!entry.Enabled)
            {
                string disabledCandidate = $"{candidate}#disabled";
                if (seenKeys.Add(disabledCandidate))
                {
                    entry.Key = disabledCandidate;
                    continue;
                }
            }

            if (seenKeys.Add(candidate))
            {
                entry.Key = candidate;
                continue;
            }

            int idx = 2;
            while (!seenKeys.Add($"{candidate}#{idx}")) idx++;
            entry.Key = $"{candidate}#{idx}";
        }

        return ordered;
    }

    private static string? GetTopFolderSegment(string relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath)) return null;
        string norm = relPath.Replace('\\', '/');
        int idx = norm.IndexOf('/');
        return idx > 0 ? norm[..idx] : null;
    }

    private static void ScanKindRoot(
        List<ModEntry> output,
        string rootDir,
        ModKind kind,
        bool enabled,
        HashSet<string>? skipRelSet = null,
        HashSet<string>? collectRelSet = null)
    {
        if (!Directory.Exists(rootDir)) return;

        foreach (string file in Directory.GetFiles(rootDir, "*", SearchOption.TopDirectoryOnly))
        {
            if (!IsModBinaryFile(file, out bool legacyDisabled)) continue;
            bool effectiveEnabled = enabled && !legacyDisabled;
            string rel = Path.GetFileName(file);
            collectRelSet?.Add(rel.Replace('\\', '/'));
            if (skipRelSet != null && skipRelSet.Contains(rel.Replace('\\', '/'))) continue;
            var meta = InspectAssembly(file);
            if (kind == ModKind.Plugin && !meta.IsPlugin && !legacyDisabled && IsLikelyLibraryFile(file))
                continue;

            output.Add(BuildEntry(kind, effectiveEnabled, legacyDisabled, isFolderUnit: false, rel, file, file, meta));
        }

        foreach (string subDir in Directory.GetDirectories(rootDir, "*", SearchOption.TopDirectoryOnly))
        {
            string dirName = Path.GetFileName(subDir);
            var dlls = Directory.GetFiles(subDir, "*", SearchOption.AllDirectories)
                .Where(f => IsModBinaryFile(f, out _))
                .ToList();
            if (dlls.Count == 0) continue;

            if (collectRelSet != null)
            {
                foreach (string d in dlls)
                    collectRelSet.Add(Path.GetRelativePath(rootDir, d).Replace('\\', '/'));
            }

            if (skipRelSet != null)
            {
                dlls = dlls.Where(d => !skipRelSet.Contains(Path.GetRelativePath(rootDir, d).Replace('\\', '/'))).ToList();
                if (dlls.Count == 0) continue;
            }

            var inspected = dlls.Select(path => (Path: path, Meta: InspectAssembly(path))).ToList();
            var pluginEntries = kind == ModKind.Plugin
                ? inspected.Where(x => x.Meta.IsPlugin).ToList()
                : inspected;

            if (pluginEntries.Count == 0)
            {
                // Keep non-empty directory only if there is one primary DLL (e.g. legacy plugin missing attribute).
                if (inspected.Count == 1)
                {
                    var only = inspected[0];
                    IsModBinaryFile(only.Path, out bool legacyDisabled);
                    string rel = Path.GetRelativePath(rootDir, only.Path);
                    output.Add(BuildEntry(kind, enabled && !legacyDisabled, legacyDisabled, isFolderUnit: true, rel, only.Path, subDir, only.Meta, dirName));
                }
                continue;
            }

            if (pluginEntries.Count == 1 && kind == ModKind.Plugin)
            {
                var main = pluginEntries[0];
                IsModBinaryFile(main.Path, out bool legacyDisabled);
                string rel = Path.GetRelativePath(rootDir, main.Path);
                output.Add(BuildEntry(kind, enabled && !legacyDisabled, legacyDisabled, isFolderUnit: true, rel, main.Path, subDir, main.Meta));
                continue;
            }

            // Multi-plugin directory (e.g. DDEN/, Together/): expose each plugin individually so toggling is granular.
            foreach (var item in pluginEntries)
            {
                IsModBinaryFile(item.Path, out bool legacyDisabled);
                string rel = Path.GetRelativePath(rootDir, item.Path);
                output.Add(BuildEntry(kind, enabled && !legacyDisabled, legacyDisabled, isFolderUnit: false, rel, item.Path, item.Path, item.Meta));
            }
        }
    }

    private static ModEntry BuildEntry(
        ModKind kind,
        bool enabled,
        bool legacyDisabled,
        bool isFolderUnit,
        string relativePath,
        string fullPath,
        string unitPath,
        AssemblyMetadata meta,
        string? fallbackName = null)
    {
        var fi = new FileInfo(fullPath);
        string rawFileName = StripDisabledSuffix(Path.GetFileName(fullPath));
        string displayName = !string.IsNullOrWhiteSpace(meta.Name)
            ? meta.Name
            : fallbackName ?? Path.GetFileNameWithoutExtension(rawFileName);
        string key = kind.ToString().ToLowerInvariant() + ":" + (!string.IsNullOrWhiteSpace(meta.Guid) ? meta.Guid : relativePath.Replace('\\', '/').ToLowerInvariant());

        return new ModEntry
        {
            Key = key,
            Name = displayName,
            Guid = meta.Guid,
            Version = string.IsNullOrWhiteSpace(meta.Version) ? "-" : meta.Version,
            Kind = kind,
            Enabled = enabled,
            IsLegacyDisabledSuffix = legacyDisabled,
            IsFolderUnit = isFolderUnit,
            IsHardlinked = HardlinkUtil.IsHardlinked(fullPath),
            RelativePath = relativePath,
            FullPath = fullPath,
            UnitPath = unitPath,
            FileName = rawFileName,
            Sha256 = ComputeSha256(fullPath),
            SizeBytes = fi.Exists ? fi.Length : 0,
            Dependencies = meta.Dependencies,
            Incompatibilities = meta.Incompatibilities,
            HarmonyTargets = meta.HarmonyTargets
        };
    }

    public static bool IsModBinaryFile(string path, out bool isLegacyDisabled)
    {
        isLegacyDisabled = false;
        string name = Path.GetFileName(path);
        if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".dll.disabled", StringComparison.OrdinalIgnoreCase))
        {
            isLegacyDisabled = true;
            return true;
        }
        return false;
    }

    public static string StripDisabledSuffix(string name)
        => name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
            ? name[..^".disabled".Length]
            : name;

    private static bool IsLikelyLibraryFile(string path)
    {
        string file = Path.GetFileName(path);
        return file.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            || file.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
            || file.StartsWith("Mono.", StringComparison.OrdinalIgnoreCase)
            || file.Equals("0Harmony.dll", StringComparison.OrdinalIgnoreCase);
    }

    public static AssemblyMetadata InspectAssembly(string filePath)
    {
        var meta = new AssemblyMetadata();
        try
        {
            using var module = ModuleDefinition.ReadModule(filePath, new ReaderParameters { InMemory = true });
            if (module.Assembly?.Name?.Version != null && meta.Version == "")
                meta.Version = module.Assembly.Name.Version.ToString();

            foreach (TypeDefinition type in EnumerateTypes(module.Types))
            {
                string? classPatchType = null;
                string? classPatchMethod = null;

                if (type.HasCustomAttributes)
                {
                    foreach (CustomAttribute attr in type.CustomAttributes)
                    {
                        string attrName = attr.AttributeType.FullName;
                        if (attrName == "BepInEx.BepInPlugin" && attr.ConstructorArguments.Count >= 3)
                        {
                            meta.IsPlugin = true;
                            meta.Guid = attr.ConstructorArguments[0].Value as string ?? "";
                            meta.Name = attr.ConstructorArguments[1].Value as string ?? "";
                            meta.Version = attr.ConstructorArguments[2].Value as string ?? meta.Version;
                        }
                        else if (attrName == "BepInEx.BepInDependency" && attr.ConstructorArguments.Count >= 1)
                        {
                            string depGuid = attr.ConstructorArguments[0].Value as string ?? "";
                            if (!string.IsNullOrWhiteSpace(depGuid))
                            {
                                bool soft = false;
                                string minVer = "";
                                if (attr.ConstructorArguments.Count >= 2)
                                {
                                    object? second = attr.ConstructorArguments[1].Value;
                                    if (second is int flags) soft = flags == 1;
                                    else if (second is string ver) minVer = ver;
                                }
                                meta.Dependencies.Add(new ModDependencyInfo { Guid = depGuid, IsSoft = soft, MinVersion = minVer });
                            }
                        }
                        else if (attrName == "BepInEx.BepInIncompatibility" && attr.ConstructorArguments.Count >= 1)
                        {
                            string badGuid = attr.ConstructorArguments[0].Value as string ?? "";
                            if (!string.IsNullOrWhiteSpace(badGuid)) meta.Incompatibilities.Add(badGuid);
                        }
                        else if (attrName == "HarmonyLib.HarmonyPatch")
                        {
                            ParseHarmonyArgs(attr, ref classPatchType, ref classPatchMethod);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(classPatchType) && !string.IsNullOrEmpty(classPatchMethod))
                    AddHarmonyTarget(meta.HarmonyTargets, classPatchType + "." + classPatchMethod);

                foreach (MethodDefinition method in type.Methods)
                {
                    if (!method.HasCustomAttributes) continue;
                    string? mType = classPatchType;
                    string? mMethod = classPatchMethod;
                    bool hasPatch = false;
                    foreach (CustomAttribute attr in method.CustomAttributes)
                    {
                        if (attr.AttributeType.FullName != "HarmonyLib.HarmonyPatch") continue;
                        hasPatch = true;
                        ParseHarmonyArgs(attr, ref mType, ref mMethod);
                    }
                    if (hasPatch && !string.IsNullOrEmpty(mType))
                    {
                        string target = string.IsNullOrEmpty(mMethod) ? mType : mType + "." + mMethod;
                        AddHarmonyTarget(meta.HarmonyTargets, target);
                    }
                }
            }
        }
        catch { }
        return meta;
    }

    private static void ParseHarmonyArgs(CustomAttribute attr, ref string? targetType, ref string? targetMethod)
    {
        var args = attr.ConstructorArguments;
        for (int i = 0; i < args.Count; i++)
        {
            object? val = args[i].Value;
            if (val is TypeReference tr)
            {
                targetType = tr.FullName;
            }
            else if (val is string s && !string.IsNullOrWhiteSpace(s))
            {
                if (targetType == null && (i == 0 && args.Count >= 2 && args[1].Value is string || s.Contains('.')))
                    targetType = s;
                else if (targetType == null)
                    targetType = s;
                else
                    targetMethod = s;
            }
        }
    }

    private static void AddHarmonyTarget(List<string> list, string target)
    {
        if (!list.Contains(target, StringComparer.OrdinalIgnoreCase))
            list.Add(target);
    }

    private static IEnumerable<TypeDefinition> EnumerateTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (TypeDefinition t in types)
        {
            yield return t;
            if (t.HasNestedTypes)
            {
                foreach (TypeDefinition nested in EnumerateTypes(t.NestedTypes))
                    yield return nested;
            }
        }
    }

    public static string ComputeSha256(string filePath)
    {
        try
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            return Convert.ToHexString(sha.ComputeHash(stream));
        }
        catch
        {
            return "";
        }
    }
}
