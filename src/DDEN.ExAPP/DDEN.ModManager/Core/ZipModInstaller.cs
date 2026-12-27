using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace DDEN.ModManager.Core;

public static class ZipModInstaller
{
    public static PackageInspectionResult InspectPackage(string gameRoot, string packagePath)
    {
        string pkgName = Path.GetFileName(packagePath ?? "");
        if (string.IsNullOrWhiteSpace(packagePath) || (!File.Exists(packagePath) && !Directory.Exists(packagePath)))
        {
            return new PackageInspectionResult
            {
                Success = false,
                SourcePath = packagePath ?? "",
                PackageName = pkgName,
                ErrorMessage = "安装包或文件不存在。"
            };
        }

        string tempStage = Path.Combine(Path.GetTempPath(), "dden-mm-inspect-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempStage);
            bool isSingleBareDll = false;

            if (Directory.Exists(packagePath))
            {
                CopyDirectory(packagePath, tempStage);
            }
            else if (packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                ExtractZipSafely(packagePath, tempStage);
            }
            else if (packagePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                isSingleBareDll = true;
                File.Copy(packagePath, Path.Combine(tempStage, Path.GetFileName(packagePath)), overwrite: true);
            }
            else
            {
                return new PackageInspectionResult
                {
                    Success = false,
                    SourcePath = packagePath,
                    PackageName = pkgName,
                    ErrorMessage = "目前仅支持识别 .zip 压缩包、.dll 文件或模组文件夹。"
                };
            }

            var existingMods = string.IsNullOrWhiteSpace(gameRoot) ? new List<ModEntry>() : ModScanner.ScanAll(gameRoot);
            return AnalyzeStagedPackage(gameRoot, tempStage, packagePath, Path.GetFileNameWithoutExtension(packagePath), isSingleBareDll, existingMods, fullReplaceDden: true);
        }
        catch (Exception ex)
        {
            return new PackageInspectionResult
            {
                Success = false,
                SourcePath = packagePath,
                PackageName = pkgName,
                ErrorMessage = "解析压缩包失败：" + ex.Message
            };
        }
        finally
        {
            try { if (Directory.Exists(tempStage)) Directory.Delete(tempStage, recursive: true); } catch { }
        }
    }

    public static InstallResult InstallFromPath(string gameRoot, string packagePath, DeployMode deployMode)
        => InstallFromPath(gameRoot, packagePath, new InstallOptions { DeployMode = deployMode });

    public static InstallResult InstallFromPath(string gameRoot, string packagePath, InstallOptions options)
    {
        options ??= new InstallOptions();
        if (string.IsNullOrWhiteSpace(gameRoot))
            return new InstallResult { Success = false, Message = "未选择有效的游戏目录。" };
        if (string.IsNullOrWhiteSpace(packagePath) || (!File.Exists(packagePath) && !Directory.Exists(packagePath)))
            return new InstallResult { Success = false, Message = "安装包或文件不存在。" };

        string tempStage = Path.Combine(Path.GetTempPath(), "dden-mm-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempStage);
            bool isSingleBareDll = false;

            if (Directory.Exists(packagePath))
            {
                CopyDirectory(packagePath, tempStage);
            }
            else if (packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                ExtractZipSafely(packagePath, tempStage);
            }
            else if (packagePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                isSingleBareDll = true;
                File.Copy(packagePath, Path.Combine(tempStage, Path.GetFileName(packagePath)), overwrite: true);
            }
            else
            {
                return new InstallResult { Success = false, Message = "目前仅支持导入 .zip 压缩包、.dll 文件或模组文件夹。" };
            }

            return DeployStagedPackage(gameRoot, tempStage, packagePath, Path.GetFileNameWithoutExtension(packagePath), isSingleBareDll, options);
        }
        catch (Exception ex)
        {
            return new InstallResult { Success = false, Message = "安装失败：" + ex.Message };
        }
        finally
        {
            try { if (Directory.Exists(tempStage)) Directory.Delete(tempStage, recursive: true); } catch { }
        }
    }

    private static InstallResult DeployStagedPackage(
        string gameRoot,
        string stageRoot,
        string sourcePath,
        string fallbackName,
        bool isSingleBareDll,
        InstallOptions options)
    {
        var existingMods = ModScanner.ScanAll(gameRoot);
        var inspection = AnalyzeStagedPackage(gameRoot, stageRoot, sourcePath, fallbackName, isSingleBareDll, existingMods, options.FullReplaceOnDdenExport);
        if (!inspection.Success)
            return new InstallResult { Success = false, Message = inspection.ErrorMessage };

        var filtered = inspection.Mappings.Where(m => ShouldIncludeMapping(m, options)).ToList();
        int skipped = inspection.Mappings.Count - filtered.Count;
        if (filtered.Count == 0)
            return new InstallResult { Success = false, PackageKind = inspection.Kind, SkippedFiles = skipped, Message = "没有符合当前勾选项的文件可部署。" };

        bool preferHardlink = options.DeployMode == DeployMode.HardlinkLibrary;
        int written = 0, configsPreserved = 0, removedDuplicates = 0, retiredExtraMods = 0;
        bool anyHardlink = false;
        var targets = new List<string>();
        var writtenFullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var writtenMappings = new List<PlannedFileMapping>(filtered.Count);
        var includedGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string libRoot = GameLocator.GetLibraryRoot(gameRoot);

        foreach (var map in filtered)
        {
            string dest = ResolveTargetFullPath(gameRoot, map.TargetRelPath);
            if (map.IsConfig && !options.OverwriteExistingConfigs && File.Exists(dest))
            {
                configsPreserved++;
                continue;
            }

            bool canHardlink = preferHardlink
                && !map.IsConfig
                && (map.Category == "Plugins" || map.Category == "Patchers" || map.Category == "CustomSprites");

            if (canHardlink)
            {
                const string disabledPrefix = "DDENCUmodM/disabled_mods/";
                bool isDisabledTarget = map.TargetRelPath.StartsWith(disabledPrefix, StringComparison.OrdinalIgnoreCase);
                string libRel = isDisabledTarget
                    ? "BepInEx/" + map.TargetRelPath[disabledPrefix.Length..]
                    : map.TargetRelPath;
                string libFile = Path.Combine(libRoot, libRel.Replace('/', Path.DirectorySeparatorChar));
                string? libDir = Path.GetDirectoryName(libFile);
                if (!string.IsNullOrEmpty(libDir)) Directory.CreateDirectory(libDir);
                File.Copy(map.SourceFullPath, libFile, overwrite: true);

                if (isDisabledTarget)
                {
                    if (File.Exists(dest))
                    {
                        try { File.Delete(dest); } catch { }
                    }
                    written++;
                    targets.Add(libFile);
                    writtenFullPaths.Add(NormalizeFullPath(libFile));
                    writtenMappings.Add(map);
                    if (!string.IsNullOrWhiteSpace(map.PluginGuid)) includedGuids.Add(map.PluginGuid);
                    continue;
                }

                HardlinkUtil.DeployFile(libFile, dest, preferHardlink: true, out bool usedLink);
                if (usedLink) anyHardlink = true;
            }
            else
            {
                string? destDir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
                File.Copy(map.SourceFullPath, dest, overwrite: true);
            }

            written++;
            targets.Add(dest);
            writtenFullPaths.Add(NormalizeFullPath(dest));
            writtenMappings.Add(map);
            if (!string.IsNullOrWhiteSpace(map.PluginGuid)) includedGuids.Add(map.PluginGuid);
        }

        // Step 3A: Clean up old duplicate mod files/folders when replaced across different filenames or folders
        var processedOldPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var map in writtenMappings)
        {
            foreach (var oldMod in map.ReplacedExistingMods)
            {
                string oldFull = NormalizeFullPath(oldMod.FullPath);
                if (!processedOldPaths.Add(oldFull)) continue;
                if (writtenFullPaths.Contains(oldFull)) continue;

                if (oldMod.IsFolderUnit && !string.IsNullOrWhiteSpace(oldMod.UnitPath))
                {
                    string oldDir = NormalizeDir(oldMod.UnitPath);
                    bool wroteIntoSameDir = writtenFullPaths.Any(w => w.StartsWith(oldDir, StringComparison.OrdinalIgnoreCase));
                    if (!wroteIntoSameDir)
                    {
                        ModToggleService.DeleteMod(gameRoot, oldMod);
                        removedDuplicates++;
                    }
                    else
                    {
                        if (DeleteSingleModFileAndMirror(gameRoot, oldMod))
                            removedDuplicates++;
                    }
                }
                else
                {
                    if (DeleteSingleModFileAndMirror(gameRoot, oldMod))
                        removedDuplicates++;
                }
            }
        }

        // Step 3B: DDEN full export package completely replaces enabled mod set (moves extra enabled mods to disabled/library)
        if (inspection.HasManifest && options.FullReplaceOnDdenExport && options.IncludePluginsAndPatchers)
        {
            bool coversPlugins = inspection.ContainsPlugins
                || (inspection.Manifest?.Sections?.Any(s => s.Equals("Plugins", StringComparison.OrdinalIgnoreCase)) == true);
            bool coversPatchers = inspection.ContainsPatchers
                || (inspection.Manifest?.Sections?.Any(s => s.Equals("Patchers", StringComparison.OrdinalIgnoreCase)) == true);

            var activeAfterDeploy = ModScanner.ScanAll(gameRoot).Where(m => m.Enabled).ToList();
            foreach (var m in activeAfterDeploy)
            {
                if ((m.Kind == ModKind.Plugin && !coversPlugins) || (m.Kind == ModKind.Patcher && !coversPatchers))
                    continue;
                string activeFull = NormalizeFullPath(m.FullPath);
                if (writtenFullPaths.Contains(activeFull)) continue;
                if (!string.IsNullOrWhiteSpace(m.Guid) && includedGuids.Contains(m.Guid)) continue;

                ModToggleService.SetEnabled(gameRoot, m, enable: false, options.DeployMode);
                retiredExtraMods++;
            }
        }

        string msg = inspection.ReplacedExisting || removedDuplicates > 0
            ? $"已完成替换更新（{inspection.LayoutDescription}，写入 {written} 个文件）"
            : $"安装完成（{inspection.LayoutDescription}，写入 {written} 个文件）";
        if (configsPreserved > 0) msg += $"，已保留 {configsPreserved} 份现有配置";
        if (skipped > 0) msg += $"，已忽略 {skipped} 个文件";
        if (removedDuplicates > 0) msg += $"，已清理 {removedDuplicates} 个旧版重复文件";
        if (retiredExtraMods > 0) msg += $"，已将 {retiredExtraMods} 个包体外已启用模组移至停用/镜像库";

        return new InstallResult
        {
            Success = true,
            Message = msg,
            PackageKind = inspection.Kind,
            LayoutDetected = inspection.LayoutDescription,
            ReplacedExisting = inspection.ReplacedExisting || removedDuplicates > 0,
            UsedHardlinks = anyHardlink,
            FilesWritten = written,
            ConfigsPreserved = configsPreserved,
            SkippedFiles = skipped,
            RemovedDuplicateFiles = removedDuplicates,
            RetiredExtraMods = retiredExtraMods,
            TargetPaths = targets
        };
    }

    private static bool ShouldIncludeMapping(PlannedFileMapping map, InstallOptions options)
    {
        if (options.ExcludedTargetPaths != null && options.ExcludedTargetPaths.Contains(NormalizeRel(map.TargetRelPath)))
            return false;

        return map.Category switch
        {
            "Doorstop" or "BepInExCore" => options.IncludeBepInExCoreAndDoorstop,
            "Plugins" or "Patchers" => options.IncludePluginsAndPatchers,
            "Lang" => options.IncludeLanguageFiles,
            "CustomSprites" => options.IncludeAssets,
            "Config" => options.IncludeBepInExCoreAndDoorstop || options.IncludePluginsAndPatchers,
            _ => true
        };
    }

    private static PackageInspectionResult AnalyzeStagedPackage(
        string gameRoot,
        string stageRoot,
        string sourcePath,
        string fallbackName,
        bool isSingleBareDll,
        List<ModEntry> existingMods,
        bool fullReplaceDden)
    {
        var files = Directory.GetFiles(stageRoot, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Rel: Path.GetRelativePath(stageRoot, f).Replace('\\', '/')))
            .ToList();

        if (files.Count == 0)
        {
            return new PackageInspectionResult
            {
                Success = false,
                SourcePath = sourcePath,
                PackageName = Path.GetFileName(sourcePath),
                ErrorMessage = "压缩包或目录内未找到任何有效文件。"
            };
        }

        var rawMappings = DetectMappings(
            files,
            fallbackName,
            existingMods,
            fullReplaceDden,
            out string layout,
            out bool replaced,
            out ExportManifest? manifest);

        if (rawMappings.Count == 0)
        {
            return new PackageInspectionResult
            {
                Success = false,
                SourcePath = sourcePath,
                PackageName = Path.GetFileName(sourcePath),
                ErrorMessage = "未识别出 BepInEx 插件/核心、语言文件或皮肤资源包。"
            };
        }

        var planned = new List<PlannedFileMapping>(rawMappings.Count);
        var detectedPlugins = new List<string>();
        var distinctPluginIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasDoorstop = false, hasCore = false, hasPatchers = false, hasPlugins = false, hasConfig = false, hasLang = false, hasSprites = false;
        int overwriteCount = 0, configConflicts = 0;
        long totalBytes = 0;

        foreach (var raw in rawMappings)
        {
            string cat = ClassifyTargetCategory(raw.TargetRelPath);
            bool isConfig = cat == "Config";
            long len = 0;
            try { len = new FileInfo(raw.SourceFullPath).Length; } catch { }
            totalBytes += len;

            string targetFullPath = string.IsNullOrWhiteSpace(gameRoot)
                ? ""
                : NormalizeFullPath(ResolveTargetFullPath(gameRoot, raw.TargetRelPath));
            bool exists = !string.IsNullOrWhiteSpace(targetFullPath) && File.Exists(targetFullPath);
            if (exists)
            {
                overwriteCount++;
                if (isConfig) configConflicts++;
            }

            switch (cat)
            {
                case "Doorstop": hasDoorstop = true; break;
                case "BepInExCore": hasCore = true; break;
                case "Patchers": hasPatchers = true; break;
                case "Plugins": hasPlugins = true; break;
                case "Config": hasConfig = true; break;
                case "Lang": hasLang = true; break;
                case "CustomSprites": hasSprites = true; hasPlugins = true; break;
            }

            string pluginGuid = "";
            string installedVersion = "";
            string incomingVersion = "";
            bool replacesDifferentPath = false;
            var replacedModPaths = new List<string>();
            var replacedExistingMods = new List<ModEntry>();

            if ((cat == "Plugins" || cat == "Patchers") && raw.SourceFullPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                var meta = ModScanner.InspectAssembly(raw.SourceFullPath);
                pluginGuid = meta.Guid;
                incomingVersion = meta.Version ?? "";
                if (meta.IsPlugin)
                {
                    string id = !string.IsNullOrWhiteSpace(meta.Guid) ? meta.Guid : Path.GetFileName(raw.SourceFullPath);
                    distinctPluginIds.Add(id);
                    string label = string.IsNullOrWhiteSpace(meta.Version)
                        ? meta.Name
                        : $"{meta.Name} v{meta.Version}";
                    if (!detectedPlugins.Contains(label, StringComparer.OrdinalIgnoreCase))
                        detectedPlugins.Add(label);
                }
                else if (cat == "Patchers")
                {
                    string file = Path.GetFileNameWithoutExtension(raw.SourceFullPath);
                    if (!detectedPlugins.Contains(file + " [Patcher]", StringComparer.OrdinalIgnoreCase))
                        detectedPlugins.Add(file + " [Patcher]");
                }

                ModKind kind = cat == "Patchers" ? ModKind.Patcher : ModKind.Plugin;
                var matches = FindAllExistingMatches(raw.SourceFullPath, kind, Path.GetFileName(raw.TargetRelPath), existingMods);
                if (matches.Count > 0)
                {
                    replaced = true;
                    replacedExistingMods = matches;
                    installedVersion = matches[0].Version ?? "";
                    foreach (var m in matches)
                    {
                        string mFull = NormalizeFullPath(m.FullPath);
                        if (string.IsNullOrWhiteSpace(targetFullPath) || !string.Equals(mFull, targetFullPath, StringComparison.OrdinalIgnoreCase))
                        {
                            replacesDifferentPath = true;
                            string disp = FormatModDisplayPath(gameRoot, m);
                            if (!replacedModPaths.Contains(disp, StringComparer.OrdinalIgnoreCase))
                                replacedModPaths.Add(disp);
                        }
                    }
                }
            }

            planned.Add(new PlannedFileMapping
            {
                SourceFullPath = raw.SourceFullPath,
                TargetRelPath = raw.TargetRelPath,
                Category = cat,
                SizeBytes = len,
                TargetExists = exists,
                IsConfig = isConfig,
                PluginGuid = pluginGuid,
                InstalledVersion = installedVersion,
                IncomingVersion = incomingVersion,
                ReplacesDifferentPath = replacesDifferentPath,
                ReplacedModPaths = replacedModPaths,
                ReplacedExistingMods = replacedExistingMods
            });
        }

        // Propagate folder-level replacement display info to sibling files in the same single-plugin folder
        var folderReplacements = planned
            .Where(p => p.ReplacesDifferentPath && p.ReplacedModPaths.Count > 0)
            .Select(p => (Folder: GetModSubfolderKey(p.TargetRelPath), Paths: p.ReplacedModPaths))
            .Where(x => !string.IsNullOrEmpty(x.Folder))
            .GroupBy(x => x.Folder!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.SelectMany(x => x.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);

        if (folderReplacements.Count > 0)
        {
            for (int i = 0; i < planned.Count; i++)
            {
                var p = planned[i];
                if (p.ReplacesDifferentPath || p.TargetExists || p.IsConfig) continue;
                string? folder = GetModSubfolderKey(p.TargetRelPath);
                if (!string.IsNullOrEmpty(folder) && folderReplacements.TryGetValue(folder, out var repPaths))
                {
                    planned[i] = new PlannedFileMapping
                    {
                        SourceFullPath = p.SourceFullPath,
                        TargetRelPath = p.TargetRelPath,
                        Category = p.Category,
                        SizeBytes = p.SizeBytes,
                        TargetExists = p.TargetExists,
                        IsConfig = p.IsConfig,
                        PluginGuid = p.PluginGuid,
                        InstalledVersion = p.InstalledVersion,
                        IncomingVersion = p.IncomingVersion,
                        ReplacesDifferentPath = true,
                        ReplacedModPaths = repPaths,
                        ReplacedExistingMods = p.ReplacedExistingMods
                    };
                }
            }
        }

        var replacedOldDescriptions = planned
            .SelectMany(p => p.ReplacedModPaths)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        PackageKind kindPkg;
        if (isSingleBareDll)
            kindPkg = PackageKind.SingleDll;
        else if (manifest != null || hasCore || hasDoorstop || (hasPlugins && hasLang))
            kindPkg = PackageKind.FullBepInExPack;
        else if (distinctPluginIds.Count > 1)
            kindPkg = PackageKind.MultiModBundle;
        else if (hasPlugins && !hasSprites || hasPatchers)
            kindPkg = PackageKind.SingleModArchive;
        else if (hasLang)
            kindPkg = PackageKind.LanguagePack;
        else if (hasSprites)
            kindPkg = PackageKind.AssetPack;
        else
            kindPkg = PackageKind.SingleModArchive;

        var extraToRetire = new List<ModEntry>();
        if (manifest != null && fullReplaceDden)
        {
            bool coversPlugins = hasPlugins || (manifest.Sections?.Any(s => s.Equals("Plugins", StringComparison.OrdinalIgnoreCase)) == true);
            bool coversPatchers = hasPatchers || (manifest.Sections?.Any(s => s.Equals("Patchers", StringComparison.OrdinalIgnoreCase)) == true);
            var incomingTargets = planned
                .Where(p => !string.IsNullOrWhiteSpace(gameRoot))
                .Select(p => NormalizeFullPath(ResolveTargetFullPath(gameRoot, p.TargetRelPath)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var m in existingMods)
            {
                if (!m.Enabled) continue;
                if ((m.Kind == ModKind.Plugin && !coversPlugins) || (m.Kind == ModKind.Patcher && !coversPatchers))
                    continue;
                if (incomingTargets.Contains(NormalizeFullPath(m.FullPath)))
                    continue;
                if (!string.IsNullOrWhiteSpace(m.Guid) && distinctPluginIds.Contains(m.Guid))
                    continue;
                extraToRetire.Add(m);
            }
        }

        var warnings = new List<string>();
        if (kindPkg == PackageKind.FullBepInExPack && (hasCore || hasDoorstop))
            warnings.Add("包含 BepInEx 核心框架或 Doorstop 引导文件，建议关闭游戏后再导入，或按需取消勾选框架项。");
        if (configConflicts > 0)
            warnings.Add($"检测到 {configConflicts} 份本地已有配置文件（默认会保留您的现有配置，可在下方勾选覆盖）。");
        if (replacedOldDescriptions.Count > 0)
            warnings.Add($"检测到重复模组（不同文件名/目录），部署时将自动替换并清理旧文件：{string.Join("、", replacedOldDescriptions.Take(4))}{(replacedOldDescriptions.Count > 4 ? $" 等 {replacedOldDescriptions.Count} 项" : "")}。");
        else if (replaced)
            warnings.Add("检测到同 GUID 或同名模组已存在，将执行原地替换升级。");
        if (extraToRetire.Count > 0)
            warnings.Add($"DDEN 完整导出包完全替换：包体外 {extraToRetire.Count} 个已启用模组将自动移至停用目录/镜像库（不删除）。");

        return new PackageInspectionResult
        {
            Success = true,
            SourcePath = sourcePath,
            PackageName = Path.GetFileName(sourcePath),
            Kind = kindPkg,
            LayoutDescription = layout,
            HasManifest = manifest != null,
            Manifest = manifest,
            ContainsDoorstopRoot = hasDoorstop,
            ContainsBepInExCore = hasCore,
            ContainsPatchers = hasPatchers,
            ContainsPlugins = hasPlugins,
            ContainsConfig = hasConfig,
            ContainsLanguageFiles = hasLang,
            ContainsCustomSprites = hasSprites,
            ReplacedExisting = replaced,
            TotalFileCount = planned.Count,
            TotalBytes = totalBytes,
            OverwriteCount = overwriteCount,
            ConfigConflictCount = configConflicts,
            DetectedPlugins = detectedPlugins,
            Warnings = warnings,
            Mappings = planned,
            ExtraEnabledModsToRetire = extraToRetire,
            ReplacedOldModDescriptions = replacedOldDescriptions
        };
    }

    private sealed record RawFileMapping(string SourceFullPath, string TargetRelPath);

    private static List<RawFileMapping> DetectMappings(
        List<(string Full, string Rel)> files,
        string fallbackName,
        List<ModEntry> existingMods,
        bool fullReplaceDden,
        out string layout,
        out bool replaced,
        out ExportManifest? manifest)
    {
        replaced = false;
        manifest = null;

        // 1. Standard or wrapped ".../BepInEx/..." root (including full BepInEx + Doorstop + Lang exported packs)
        string? bepPrefix = FindBepInExPrefix(files.Select(f => f.Rel));
        if (bepPrefix != null)
        {
            string strip = bepPrefix;
            var manifestEntry = files.FirstOrDefault(f =>
                string.Equals(f.Rel, strip + ModPackExporter.ManifestRelPath, StringComparison.OrdinalIgnoreCase));
            if (manifestEntry.Full != null)
            {
                try { manifest = JsonSerializer.Deserialize<ExportManifest>(File.ReadAllText(manifestEntry.Full)); }
                catch { }
            }

            bool keepActive = manifest != null && fullReplaceDden;
            layout = manifest != null
                ? $"DDEN 完整导出包 ({manifest.Preset})"
                : strip.Length == 0 ? "标准 BepInEx/ 目录结构" : $"包装目录 ({strip}BepInEx/)";

            var result = new List<RawFileMapping>();
            foreach (var f in files)
            {
                if (string.Equals(f.Rel, strip + ModPackExporter.ManifestRelPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (f.Rel.StartsWith(strip + "BepInEx/", StringComparison.OrdinalIgnoreCase))
                {
                    string relUnderGame = f.Rel[strip.Length..];
                    string mapped = keepActive
                        ? relUnderGame
                        : RemapDisabledMatchIfNeeded(f.Full, relUnderGame, existingMods, ref replaced);
                    result.Add(new RawFileMapping(f.Full, mapped));
                }
                else if (f.Rel.StartsWith(strip + "CasualtiesUnknown_Data/Lang/", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(new RawFileMapping(f.Full, f.Rel[strip.Length..]));
                }
                else if (f.Rel.Length > strip.Length)
                {
                    string tail = f.Rel[strip.Length..];
                    if (!tail.Contains('/') && GameLocator.DoorstopRootFiles.Any(d => string.Equals(d, tail, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.Add(new RawFileMapping(f.Full, tail));
                    }
                }
            }
            if (result.Count > 0) return keepActive ? result : RemapDisabledFolderSiblings(result);
        }

        // 2. Top-level or 1-level wrapped "plugins/...", "patchers/...", plus optional sibling Lang/
        string? subPrefix = FindSegmentPrefix(files.Select(f => f.Rel), "plugins")
            ?? FindSegmentPrefix(files.Select(f => f.Rel), "patchers");
        if (subPrefix != null)
        {
            layout = "BepInEx 子目录结构 (plugins/patchers)";
            var result = new List<RawFileMapping>();
            foreach (var f in files)
            {
                if (f.Rel.StartsWith(subPrefix + "plugins/", StringComparison.OrdinalIgnoreCase)
                    || f.Rel.StartsWith(subPrefix + "patchers/", StringComparison.OrdinalIgnoreCase)
                    || f.Rel.StartsWith(subPrefix + "config/", StringComparison.OrdinalIgnoreCase))
                {
                    string relUnderGame = "BepInEx/" + f.Rel[subPrefix.Length..];
                    string mapped = RemapDisabledMatchIfNeeded(f.Full, relUnderGame, existingMods, ref replaced);
                    result.Add(new RawFileMapping(f.Full, mapped));
                }
                else if (f.Rel.StartsWith(subPrefix + "CasualtiesUnknown_Data/Lang/", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(new RawFileMapping(f.Full, f.Rel[subPrefix.Length..]));
                }
                else if (f.Rel.StartsWith(subPrefix + "Lang/", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(new RawFileMapping(f.Full, "CasualtiesUnknown_Data/Lang/" + f.Rel[(subPrefix.Length + "Lang/".Length)..]));
                }
            }
            if (result.Count > 0) return RemapDisabledFolderSiblings(result);
        }

        // 3. Language-only package (CasualtiesUnknown_Data/Lang/... or Lang/... or standalone .json lang packs)
        var dllFiles = files.Where(f => f.Rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
        if (dllFiles.Count == 0)
        {
            string? fullLangPrefix = FindSegmentPathPrefix(files.Select(f => f.Rel), "CasualtiesUnknown_Data/Lang");
            if (fullLangPrefix != null)
            {
                layout = "游戏语言包 (CasualtiesUnknown_Data/Lang)";
                return files
                    .Where(f => f.Rel.StartsWith(fullLangPrefix + "CasualtiesUnknown_Data/Lang/", StringComparison.OrdinalIgnoreCase))
                    .Select(f => new RawFileMapping(f.Full, f.Rel[fullLangPrefix.Length..]))
                    .ToList();
            }

            string? langPrefix = FindSegmentPrefix(files.Select(f => f.Rel), "Lang");
            if (langPrefix != null)
            {
                layout = "游戏语言包 (Lang/)";
                return files
                    .Where(f => f.Rel.StartsWith(langPrefix + "Lang/", StringComparison.OrdinalIgnoreCase))
                    .Select(f => new RawFileMapping(f.Full, "CasualtiesUnknown_Data/Lang/" + f.Rel[(langPrefix.Length + "Lang/".Length)..]))
                    .ToList();
            }

            string? spritesPrefix = FindSegmentPrefix(files.Select(f => f.Rel), "CustomSprites");
            if (spritesPrefix != null)
            {
                layout = "CustomSprites 皮肤 / 资源包";
                return files
                    .Where(f => f.Rel.StartsWith(spritesPrefix + "CustomSprites/", StringComparison.OrdinalIgnoreCase))
                    .Select(f => new RawFileMapping(f.Full, "BepInEx/plugins/" + f.Rel[spritesPrefix.Length..]))
                    .ToList();
            }

            var topLangJsons = files.Where(f => !f.Rel.Contains('/') && f.Rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !LooksLikeMetadataJson(f.Rel)).ToList();
            if (topLangJsons.Count > 0 && topLangJsons.Count == files.Count)
            {
                layout = "独立 JSON 语言包";
                return topLangJsons
                    .Select(f => new RawFileMapping(f.Full, "CasualtiesUnknown_Data/Lang/" + f.Rel))
                    .ToList();
            }

            layout = "未知";
            return new List<RawFileMapping>();
        }

        // 4. No explicit BepInEx root: inspect DLL metadata to replace existing targets in-place or normalize into plugins/
        var topDirs = files.Select(f => f.Rel.Split('/')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool hasSingleRootDir = topDirs.Count == 1 && files.All(f => f.Rel.Contains('/'));

        ModEntry? match = FindExistingMatch(dllFiles.Select(d => d.Full), existingMods);
        if (match != null)
        {
            replaced = true;
            string activeBase = match.Kind == ModKind.Patcher ? "BepInEx/patchers/" : "BepInEx/plugins/";
            string targetSubRoot;
            if (match.IsFolderUnit)
            {
                string firstSeg = match.RelativePath.Replace('\\', '/').Split('/')[0];
                targetSubRoot = activeBase + firstSeg + "/";
            }
            else
            {
                string? relDir = Path.GetDirectoryName(match.RelativePath)?.Replace('\\', '/');
                if (string.IsNullOrEmpty(relDir) && hasSingleRootDir && files.Count > 1)
                    targetSubRoot = activeBase + topDirs[0] + "/";
                else if (string.IsNullOrEmpty(relDir) && !hasSingleRootDir && files.Count > 1)
                    targetSubRoot = activeBase + SanitizeFolderName(fallbackName) + "/";
                else
                    targetSubRoot = string.IsNullOrEmpty(relDir) ? activeBase : activeBase + relDir.TrimEnd('/') + "/";
            }

            if (!match.Enabled && !match.IsLegacyDisabledSuffix)
                targetSubRoot = "DDENCUmodM/disabled_mods/" + targetSubRoot["BepInEx/".Length..];

            layout = hasSingleRootDir ? "单模组文件夹（原地替换）" : "散装模组（原地替换）";
            string trimPrefix = hasSingleRootDir ? topDirs[0] + "/" : "";
            return files.Select(f =>
            {
                string sub = trimPrefix.Length > 0 && f.Rel.StartsWith(trimPrefix, StringComparison.OrdinalIgnoreCase)
                    ? f.Rel[trimPrefix.Length..]
                    : f.Rel;
                return new RawFileMapping(f.Full, targetSubRoot + sub);
            }).ToList();
        }

        bool allTopLevelDlls = files.All(f => !f.Rel.Contains('/') && f.Rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        if (allTopLevelDlls)
        {
            layout = dllFiles.Count == 1 ? "单文件 DLL 插件" : "散装多 DLL 插件";
            return files.Select(f =>
            {
                bool isPatcher = LooksLikePatcher(f.Full);
                return new RawFileMapping(f.Full, (isPatcher ? "BepInEx/patchers/" : "BepInEx/plugins/") + f.Rel);
            }).ToList();
        }

        if (hasSingleRootDir)
        {
            layout = "单模组文件夹";
            return files.Select(f => new RawFileMapping(f.Full, "BepInEx/plugins/" + f.Rel)).ToList();
        }

        layout = "模组散装包（自动归整目录）";
        string folderName = SanitizeFolderName(fallbackName);
        return files.Select(f => new RawFileMapping(f.Full, $"BepInEx/plugins/{folderName}/{f.Rel}")).ToList();
    }

    private static string ResolveTargetFullPath(string gameRoot, string relPath)
    {
        const string disabledPrefix = "DDENCUmodM/disabled_mods/";
        if (relPath.StartsWith(disabledPrefix, StringComparison.OrdinalIgnoreCase))
            return Path.Combine(GameLocator.GetDisabledRoot(gameRoot), relPath[disabledPrefix.Length..].Replace('/', Path.DirectorySeparatorChar));
        return Path.Combine(gameRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string ClassifyTargetCategory(string relPath)
    {
        if (GameLocator.DoorstopRootFiles.Any(d => string.Equals(d, relPath, StringComparison.OrdinalIgnoreCase)))
            return "Doorstop";
        if (relPath.StartsWith("BepInEx/core/", StringComparison.OrdinalIgnoreCase))
            return "BepInExCore";
        if (relPath.StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase)
            || relPath.StartsWith("BepInEx/_disabled_mods/patchers/", StringComparison.OrdinalIgnoreCase)
            || relPath.StartsWith("DDENCUmodM/disabled_mods/patchers/", StringComparison.OrdinalIgnoreCase))
            return "Patchers";
        if (relPath.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase)
            || relPath.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase))
            return "Config";
        if (relPath.StartsWith("CasualtiesUnknown_Data/Lang/", StringComparison.OrdinalIgnoreCase))
            return "Lang";
        if (relPath.StartsWith("BepInEx/plugins/CustomSprites/", StringComparison.OrdinalIgnoreCase)
            || relPath.StartsWith("DDENCUmodM/disabled_mods/plugins/CustomSprites/", StringComparison.OrdinalIgnoreCase))
            return "CustomSprites";
        return "Plugins";
    }

    private static bool LooksLikeMetadataJson(string fileName)
        => fileName.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
        || fileName.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase);

    private static string RemapDisabledMatchIfNeeded(string fullSourcePath, string relUnderGame, List<ModEntry> existingMods, ref bool replaced)
    {
        if (relUnderGame.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            ModKind kind = relUnderGame.StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase)
                ? ModKind.Patcher
                : ModKind.Plugin;
            var matches = FindAllExistingMatches(fullSourcePath, kind, Path.GetFileName(relUnderGame), existingMods);
            if (matches.Count > 0)
            {
                replaced = true;
                var existing = matches[0];
                if (!existing.Enabled && !existing.IsLegacyDisabledSuffix && relUnderGame.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase))
                {
                    return "DDENCUmodM/disabled_mods/" + relUnderGame["BepInEx/".Length..];
                }
            }
        }
        return relUnderGame;
    }

    private static List<RawFileMapping> RemapDisabledFolderSiblings(List<RawFileMapping> mappings)
    {
        const string disPrefix = "DDENCUmodM/disabled_mods/";
        var disabledFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mappings)
        {
            if (m.TargetRelPath.StartsWith(disPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string? folder = GetModSubfolderKey("BepInEx/" + m.TargetRelPath[disPrefix.Length..]);
                if (!string.IsNullOrEmpty(folder)) disabledFolders.Add(folder);
            }
        }
        if (disabledFolders.Count == 0) return mappings;

        return mappings.Select(m =>
        {
            string? folder = GetModSubfolderKey(m.TargetRelPath);
            if (!string.IsNullOrEmpty(folder) && disabledFolders.Contains(folder)
                && m.TargetRelPath.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase))
            {
                return new RawFileMapping(m.SourceFullPath, disPrefix + m.TargetRelPath["BepInEx/".Length..]);
            }
            return m;
        }).ToList();
    }

    private static List<ModEntry> FindAllExistingMatches(string dllFullPath, ModKind kind, string incomingFileName, List<ModEntry> existingMods)
    {
        var meta = ModScanner.InspectAssembly(dllFullPath);
        return existingMods.Where(m =>
            m.Kind == kind
            && ((!string.IsNullOrWhiteSpace(meta.Guid) && string.Equals(m.Guid, meta.Guid, StringComparison.OrdinalIgnoreCase))
                || ((string.IsNullOrWhiteSpace(meta.Guid) || string.IsNullOrWhiteSpace(m.Guid))
                    && string.Equals(m.FileName, incomingFileName, StringComparison.OrdinalIgnoreCase))))
            .ToList();
    }

    private static bool DeleteSingleModFileAndMirror(string gameRoot, ModEntry oldMod)
    {
        bool deleted = false;
        if (File.Exists(oldMod.FullPath))
        {
            File.SetAttributes(oldMod.FullPath, FileAttributes.Normal);
            File.Delete(oldMod.FullPath);
            deleted = true;
        }
        string pdb = Path.ChangeExtension(oldMod.FullPath, ".pdb");
        if (File.Exists(pdb))
        {
            try { File.Delete(pdb); } catch { }
        }
        string mirrorFile = HardlinkLibraryService.GetMirrorFilePath(gameRoot, oldMod.Kind, oldMod.RelativePath);
        if (File.Exists(mirrorFile))
        {
            try
            {
                File.SetAttributes(mirrorFile, FileAttributes.Normal);
                File.Delete(mirrorFile);
                deleted = true;
            }
            catch { }
        }
        return deleted;
    }

    private static string? GetModSubfolderKey(string relPath)
    {
        string norm = NormalizeRel(relPath);
        foreach (string prefix in new[]
        {
            "BepInEx/plugins/",
            "BepInEx/patchers/",
            "DDENCUmodM/disabled_mods/plugins/",
            "DDENCUmodM/disabled_mods/patchers/"
        })
        {
            if (norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = norm[prefix.Length..];
                int slash = rest.IndexOf('/');
                if (slash > 0)
                {
                    string kindSeg = prefix.Contains("patchers", StringComparison.OrdinalIgnoreCase) ? "patchers" : "plugins";
                    return kindSeg + "/" + rest[..slash];
                }
            }
        }
        return null;
    }

    private static string FormatModDisplayPath(string gameRoot, ModEntry entry)
    {
        if (string.IsNullOrWhiteSpace(gameRoot))
            return entry.RelativePath.Replace('\\', '/');
        string normGame = Path.GetFullPath(gameRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(entry.FullPath);
        string rel = full.StartsWith(normGame, StringComparison.OrdinalIgnoreCase)
            ? full[normGame.Length..].Replace('\\', '/')
            : (entry.Enabled ? "BepInEx/" : "DDENCUmodM/disabled_mods/")
                + (entry.Kind == ModKind.Patcher ? "patchers/" : "plugins/")
                + entry.RelativePath.Replace('\\', '/');
        return rel;
    }

    private static string NormalizeRel(string path)
        => (path ?? "").Replace('\\', '/').TrimStart('/');

    private static string NormalizeFullPath(string path)
        => Path.GetFullPath(path).TrimEnd('\\', '/');

    private static string NormalizeDir(string path)
        => Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;

    private static ModEntry? FindExistingMatch(IEnumerable<string> dllPaths, List<ModEntry> existingMods)
    {
        foreach (string dll in dllPaths)
        {
            var meta = ModScanner.InspectAssembly(dll);
            if (!string.IsNullOrWhiteSpace(meta.Guid))
            {
                var byGuid = existingMods.FirstOrDefault(m => string.Equals(m.Guid, meta.Guid, StringComparison.OrdinalIgnoreCase));
                if (byGuid != null) return byGuid;
            }
        }
        foreach (string dll in dllPaths)
        {
            string file = Path.GetFileName(dll);
            var byFile = existingMods.FirstOrDefault(m => string.Equals(m.FileName, file, StringComparison.OrdinalIgnoreCase));
            if (byFile != null) return byFile;
        }
        return null;
    }

    private static string? FindBepInExPrefix(IEnumerable<string> relPaths)
    {
        string? best = null;
        foreach (string rel in relPaths)
        {
            if (rel.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase)) return "";
            int idx = rel.IndexOf("/BepInEx/", StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
            {
                string prefix = rel[..(idx + 1)];
                if (best == null || prefix.Length < best.Length) best = prefix;
            }
        }
        return best;
    }

    private static string? FindSegmentPrefix(IEnumerable<string> relPaths, string segment)
    {
        string? best = null;
        foreach (string rel in relPaths)
        {
            if (rel.StartsWith(segment + "/", StringComparison.OrdinalIgnoreCase)) return "";
            int idx = rel.IndexOf("/" + segment + "/", StringComparison.OrdinalIgnoreCase);
            if (idx > 0 && rel[..idx].IndexOf('/') < 0)
            {
                string prefix = rel[..(idx + 1)];
                if (best == null || prefix.Length < best.Length) best = prefix;
            }
        }
        return best;
    }

    private static string? FindSegmentPathPrefix(IEnumerable<string> relPaths, string subPath)
    {
        string? best = null;
        foreach (string rel in relPaths)
        {
            if (rel.StartsWith(subPath + "/", StringComparison.OrdinalIgnoreCase)) return "";
            int idx = rel.IndexOf("/" + subPath + "/", StringComparison.OrdinalIgnoreCase);
            if (idx > 0 && rel[..idx].IndexOf('/') < 0)
            {
                string prefix = rel[..(idx + 1)];
                if (best == null || prefix.Length < best.Length) best = prefix;
            }
        }
        return best;
    }

    private static bool LooksLikePatcher(string dllPath)
    {
        var meta = ModScanner.InspectAssembly(dllPath);
        if (meta.IsPlugin) return false;
        string name = Path.GetFileName(dllPath);
        return name.Contains("Patcher", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ModLoader", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Bootstrap", StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeFolderName(string name)
    {
        string clean = string.IsNullOrWhiteSpace(name) ? "ImportedMod" : name.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) clean = clean.Replace(c, '_');
        return clean;
    }

    public static void ExtractZipSafely(string zipPath, string destinationDir)
    {
        string destFull = Path.GetFullPath(destinationDir);
        if (!destFull.EndsWith(Path.DirectorySeparatorChar)) destFull += Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name) && (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")))
                continue;

            string targetPath = Path.GetFullPath(Path.Combine(destFull, entry.FullName));
            if (!targetPath.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"检测到不安全的压缩包路径（Zip-Slip）：{entry.FullName}");

            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    private static void CopyDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (string file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, file);
            string target = Path.Combine(destDir, rel);
            string? dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(file, target, overwrite: true);
        }
    }
}
