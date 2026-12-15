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
            return AnalyzeStagedPackage(gameRoot, tempStage, packagePath, Path.GetFileNameWithoutExtension(packagePath), isSingleBareDll, existingMods);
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
        var inspection = AnalyzeStagedPackage(gameRoot, stageRoot, sourcePath, fallbackName, isSingleBareDll, existingMods);
        if (!inspection.Success)
            return new InstallResult { Success = false, Message = inspection.ErrorMessage };

        var filtered = inspection.Mappings.Where(m => ShouldIncludeMapping(m, options)).ToList();
        if (filtered.Count == 0)
            return new InstallResult { Success = false, PackageKind = inspection.Kind, Message = "没有符合当前勾选项的文件可部署。" };

        bool preferHardlink = options.DeployMode == DeployMode.HardlinkLibrary;
        int written = 0, configsPreserved = 0;
        bool anyHardlink = false;
        var targets = new List<string>();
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
                    // In HardlinkLibrary mode, disabled mods stay archived in mirror library (unlinked from game folder)
                    if (File.Exists(dest))
                    {
                        try { File.Delete(dest); } catch { }
                    }
                    written++;
                    targets.Add(libFile);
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
        }

        string msg = inspection.ReplacedExisting
            ? $"已完成替换更新（{inspection.LayoutDescription}，写入 {written} 个文件）"
            : $"安装完成（{inspection.LayoutDescription}，写入 {written} 个文件）";
        if (configsPreserved > 0) msg += $"，已保留 {configsPreserved} 份现有配置";

        return new InstallResult
        {
            Success = true,
            Message = msg,
            PackageKind = inspection.Kind,
            LayoutDetected = inspection.LayoutDescription,
            ReplacedExisting = inspection.ReplacedExisting,
            UsedHardlinks = anyHardlink,
            FilesWritten = written,
            ConfigsPreserved = configsPreserved,
            TargetPaths = targets
        };
    }

    private static bool ShouldIncludeMapping(PlannedFileMapping map, InstallOptions options)
    {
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
        List<ModEntry> existingMods)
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

            bool exists = !string.IsNullOrWhiteSpace(gameRoot)
                && File.Exists(ResolveTargetFullPath(gameRoot, raw.TargetRelPath));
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

            if ((cat == "Plugins" || cat == "Patchers") && raw.SourceFullPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                var meta = ModScanner.InspectAssembly(raw.SourceFullPath);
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
            }

            planned.Add(new PlannedFileMapping
            {
                SourceFullPath = raw.SourceFullPath,
                TargetRelPath = raw.TargetRelPath,
                Category = cat,
                SizeBytes = len,
                TargetExists = exists,
                IsConfig = isConfig
            });
        }

        PackageKind kind;
        if (isSingleBareDll)
            kind = PackageKind.SingleDll;
        else if (manifest != null || hasCore || hasDoorstop || (hasPlugins && hasLang))
            kind = PackageKind.FullBepInExPack;
        else if (distinctPluginIds.Count > 1)
            kind = PackageKind.MultiModBundle;
        else if (hasPlugins && !hasSprites || hasPatchers)
            kind = PackageKind.SingleModArchive;
        else if (hasLang)
            kind = PackageKind.LanguagePack;
        else if (hasSprites)
            kind = PackageKind.AssetPack;
        else
            kind = PackageKind.SingleModArchive;

        var warnings = new List<string>();
        if (kind == PackageKind.FullBepInExPack && (hasCore || hasDoorstop))
            warnings.Add("包含 BepInEx 核心框架或 Doorstop 引导文件，建议关闭游戏后再导入，或按需取消勾选框架项。");
        if (configConflicts > 0)
            warnings.Add($"检测到 {configConflicts} 份本地已有配置文件（默认会保留您的现有配置，可在下方勾选覆盖）。");
        if (replaced)
            warnings.Add("检测到同 GUID 或同名模组已存在，将执行文件夹内原地替换升级。");

        return new PackageInspectionResult
        {
            Success = true,
            SourcePath = sourcePath,
            PackageName = Path.GetFileName(sourcePath),
            Kind = kind,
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
            Mappings = planned
        };
    }

    private sealed record RawFileMapping(string SourceFullPath, string TargetRelPath);

    private static List<RawFileMapping> DetectMappings(
        List<(string Full, string Rel)> files,
        string fallbackName,
        List<ModEntry> existingMods,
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
                    string mapped = RemapDisabledMatchIfNeeded(f.Full, relUnderGame, existingMods, ref replaced);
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
            if (result.Count > 0) return result;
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
            if (result.Count > 0) return result;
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
            var meta = ModScanner.InspectAssembly(fullSourcePath);
            string fileName = Path.GetFileName(relUnderGame);
            ModEntry? existing = existingMods.FirstOrDefault(m =>
                (!string.IsNullOrWhiteSpace(meta.Guid) && string.Equals(m.Guid, meta.Guid, StringComparison.OrdinalIgnoreCase))
                || string.Equals(m.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                replaced = true;
                if (existing.IsLegacyDisabledSuffix && File.Exists(existing.FullPath))
                {
                    try { File.Delete(existing.FullPath); } catch { }
                }
                if (!existing.Enabled && !existing.IsLegacyDisabledSuffix && relUnderGame.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase))
                {
                    return "DDENCUmodM/disabled_mods/" + relUnderGame["BepInEx/".Length..];
                }
            }
        }
        return relUnderGame;
    }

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
