using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;

namespace DDEN.ModManager.Core;

public static class ModScanner
{
    private static readonly ConcurrentDictionary<string, (long Length, long WriteTicksUtc, bool HasResolver, AssemblyMetadata Meta)> MetaCache
        = new(StringComparer.OrdinalIgnoreCase);

    public sealed class AssemblyMetadata
    {
        public bool IsPlugin { get; set; }
        public bool RequiresShared { get; set; }
        public string Guid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "";
        public List<ModDependencyInfo> Dependencies { get; } = new();
        public List<string> Incompatibilities { get; } = new();
        public List<string> HarmonyTargets { get; } = new();
    }

    public static List<ModEntry> ScanAll(string gameRoot) => ScanAll(gameRoot, out _);

    public static List<ModEntry> ScanAll(string gameRoot, out bool hasShared)
    {
        hasShared = false;
        var results = new List<ModEntry>();
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return results;

        var visitedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPluginsRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPatchersRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Cecil needs enum definitions in BepInEx/core, Managed, and plugins to decode attribute arguments.
        // Share their metadata for this scan, then release the game files.
        using var resolver = new DefaultAssemblyResolver();
        string coreDir = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), "core");
        if (Directory.Exists(coreDir)) resolver.AddSearchDirectory(coreDir);
        string managedDir = Path.Combine(gameRoot, "CasualtiesUnknown_Data", "Managed");
        if (Directory.Exists(managedDir)) resolver.AddSearchDirectory(managedDir);
        string pluginsDir = GameLocator.GetPluginsDir(gameRoot);
        if (Directory.Exists(pluginsDir)) resolver.AddSearchDirectory(pluginsDir);

        void ScanOnce(string dir, ModKind kind, bool enabled, HashSet<string>? skipRelSet = null, HashSet<string>? collectRelSet = null)
        {
            string norm = Path.GetFullPath(dir);
            if (visitedRoots.Add(norm)) ScanKindRoot(results, norm, kind, enabled, resolver, skipRelSet, collectRelSet);
        }

        string plugins = GameLocator.GetPluginsDir(gameRoot);
        ScanOnce(plugins, ModKind.Plugin, enabled: true, collectRelSet: seenPluginsRel);
        hasShared = seenPluginsRel.Any(rel => IsSharedFile(rel) && IsValidShared(Path.Combine(plugins, rel)));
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

    internal static string? GetTopFolderSegment(string relPath)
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
        IAssemblyResolver resolver,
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
            if (kind == ModKind.Plugin && IsSharedFile(StripDisabledSuffix(rel))) continue;
            var meta = InspectAssembly(file, resolver);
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

            // Check before filtering mirrors. A mirrored Shared can also serve plugins
            // outside this folder, so never manage the entire folder as one plugin.
            bool sharedFolder = kind == ModKind.Plugin && dlls.RemoveAll(path => IsSharedFile(StripDisabledSuffix(path))) > 0;
            if (skipRelSet != null)
            {
                dlls = dlls.Where(d => !skipRelSet.Contains(Path.GetRelativePath(rootDir, d).Replace('\\', '/'))).ToList();
                if (dlls.Count == 0) continue;
            }

            var inspected = dlls.Select(path => (Path: path, Meta: InspectAssembly(path, resolver))).ToList();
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
                    output.Add(BuildEntry(kind, enabled && !legacyDisabled, legacyDisabled, !sharedFolder, rel, only.Path, sharedFolder ? only.Path : subDir, only.Meta, dirName));
                }
                continue;
            }

            if (pluginEntries.Count == 1 && kind == ModKind.Plugin && !sharedFolder)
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
            RequiresShared = meta.RequiresShared,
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
            Sha256 = "",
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

    private static bool IsSharedFile(string path)
        => Path.GetFileName(path).Equals("DDEN.Shared.dll", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidShared(string path)
    {
        try { return string.Equals(System.Reflection.AssemblyName.GetAssemblyName(path).Name, "DDEN.Shared", StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsLikelyLibraryFile(string path)
    {
        string file = Path.GetFileName(path);
        return file.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            || file.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
            || file.StartsWith("Mono.", StringComparison.OrdinalIgnoreCase)
            || file.Equals("0Harmony.dll", StringComparison.OrdinalIgnoreCase);
    }

    public static AssemblyMetadata InspectAssembly(string filePath) => InspectAssembly(filePath, null);

    internal static AssemblyMetadata InspectAssembly(string filePath, IAssemblyResolver? resolver)
    {
        var fi = new FileInfo(filePath);
        string normPath = Path.GetFullPath(filePath);
        bool hasResolver = resolver != null;
        if (fi.Exists && MetaCache.TryGetValue(normPath, out var cached)
            && cached.Length == fi.Length
            && cached.WriteTicksUtc == fi.LastWriteTimeUtc.Ticks
            && (cached.HasResolver || !hasResolver))
        {
            return CloneMetadata(cached.Meta);
        }

        var meta = new AssemblyMetadata();
        try
        {
            using var module = ModuleDefinition.ReadModule(filePath, new ReaderParameters { InMemory = true, AssemblyResolver = resolver });
            try { meta.RequiresShared = module.AssemblyReferences.Any(a => a.Name.Equals("DDEN.Shared", StringComparison.OrdinalIgnoreCase)); } catch { }
            try
            {
                if (module.Assembly?.Name?.Version != null && meta.Version == "")
                    meta.Version = module.Assembly.Name.Version.ToString();
            }
            catch { }

            foreach (TypeDefinition type in EnumerateTypes(module.Types))
            {
                string? classPatchType = null;
                string? classPatchMethod = null;

                if (type.HasCustomAttributes)
                {
                    foreach (CustomAttribute attr in type.CustomAttributes)
                    {
                        try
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
                                        // BepInEx 5 DependencyFlags: HardDependency=1, SoftDependency=2.
                                        if (second is int flags) soft = flags == 2;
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
                        catch
                        {
                            // Skip undecodable attributes (e.g. external enums) without aborting plugin discovery.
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
                        try
                        {
                            if (attr.AttributeType.FullName != "HarmonyLib.HarmonyPatch") continue;
                            hasPatch = true;
                            ParseHarmonyArgs(attr, ref mType, ref mMethod);
                        }
                        catch
                        {
                            // Skip undecodable method attributes.
                        }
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

        if (fi.Exists)
            MetaCache[normPath] = (fi.Length, fi.LastWriteTimeUtc.Ticks, hasResolver, CloneMetadata(meta));

        return meta;
    }

    private static AssemblyMetadata CloneMetadata(AssemblyMetadata src)
    {
        var copy = new AssemblyMetadata
        {
            IsPlugin = src.IsPlugin,
            RequiresShared = src.RequiresShared,
            Guid = src.Guid,
            Name = src.Name,
            Version = src.Version
        };
        copy.Dependencies.AddRange(src.Dependencies);
        copy.Incompatibilities.AddRange(src.Incompatibilities);
        copy.HarmonyTargets.AddRange(src.HarmonyTargets);
        return copy;
    }

    private static void ParseHarmonyArgs(CustomAttribute attr, ref string? targetType, ref string? targetMethod)
    {
        try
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
        catch { }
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
