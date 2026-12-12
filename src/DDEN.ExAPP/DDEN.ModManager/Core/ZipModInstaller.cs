using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace DDEN.ModManager.Core;

public static class ZipModInstaller
{
    public static InstallResult InstallFromPath(string gameRoot, string packagePath, DeployMode deployMode)
    {
        if (string.IsNullOrWhiteSpace(gameRoot))
            return new InstallResult { Success = false, Message = "未选择有效的游戏目录。" };
        if (string.IsNullOrWhiteSpace(packagePath) || (!File.Exists(packagePath) && !Directory.Exists(packagePath)))
            return new InstallResult { Success = false, Message = "安装包或文件不存在。" };

        string tempStage = Path.Combine(Path.GetTempPath(), "dden-mm-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempStage);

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
                File.Copy(packagePath, Path.Combine(tempStage, Path.GetFileName(packagePath)), overwrite: true);
            }
            else
            {
                return new InstallResult { Success = false, Message = "目前仅支持导入 .zip 压缩包、.dll 文件或模组文件夹。" };
            }

            return DeployStagedPackage(gameRoot, tempStage, Path.GetFileNameWithoutExtension(packagePath), deployMode);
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

    private static InstallResult DeployStagedPackage(string gameRoot, string stageRoot, string fallbackName, DeployMode deployMode)
    {
        var existingMods = ModScanner.ScanAll(gameRoot);
        var files = Directory.GetFiles(stageRoot, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Rel: Path.GetRelativePath(stageRoot, f).Replace('\\', '/')))
            .ToList();

        if (files.Count == 0)
            return new InstallResult { Success = false, Message = "压缩包内未找到任何有效文件。" };

        string layout;
        var mappings = DetectMappings(stageRoot, files, fallbackName, existingMods, out layout, out bool replaced);

        if (mappings.Count == 0)
            return new InstallResult { Success = false, Message = "未识别出 BepInEx 插件或补丁文件（*.dll）。" };

        bool preferHardlink = deployMode == DeployMode.HardlinkLibrary;
        int written = 0, configsPreserved = 0;
        bool anyHardlink = false;
        var targets = new List<string>();
        string libRoot = Path.Combine(GameLocator.GetLibraryRoot(gameRoot), SanitizeFolderName(fallbackName));

        foreach (var map in mappings)
        {
            string dest = Path.Combine(gameRoot, map.TargetRelPath.Replace('/', Path.DirectorySeparatorChar));
            if (IsConfigFile(map.TargetRelPath) && File.Exists(dest))
            {
                configsPreserved++;
                continue;
            }

            if (preferHardlink && !IsConfigFile(map.TargetRelPath))
            {
                string libFile = Path.Combine(libRoot, map.TargetRelPath.Replace('/', Path.DirectorySeparatorChar));
                string? libDir = Path.GetDirectoryName(libFile);
                if (!string.IsNullOrEmpty(libDir)) Directory.CreateDirectory(libDir);
                File.Copy(map.SourceFullPath, libFile, overwrite: true);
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

        string msg = replaced
            ? $"已完成替换更新（{layout}，写入 {written} 个文件）"
            : $"安装完成（{layout}，写入 {written} 个文件）";
        if (configsPreserved > 0) msg += $"，已保留 {configsPreserved} 份现有配置";

        return new InstallResult
        {
            Success = true,
            Message = msg,
            LayoutDetected = layout,
            ReplacedExisting = replaced,
            UsedHardlinks = anyHardlink,
            FilesWritten = written,
            ConfigsPreserved = configsPreserved,
            TargetPaths = targets
        };
    }

    private sealed record FileMapping(string SourceFullPath, string TargetRelPath);

    private static List<FileMapping> DetectMappings(
        string stageRoot,
        List<(string Full, string Rel)> files,
        string fallbackName,
        List<ModEntry> existingMods,
        out string layout,
        out bool replaced)
    {
        replaced = false;

        // 1. Check for ".../BepInEx/..." anywhere in path (e.g. BepInEx/plugins/... or mod/BepInEx/plugins/...)
        string? bepPrefix = FindBepInExPrefix(files.Select(f => f.Rel));
        if (bepPrefix != null)
        {
            layout = bepPrefix.Length == 0 ? "标准 BepInEx/ 目录结构" : $"包装目录 ({bepPrefix}BepInEx/)";
            string strip = bepPrefix;
            var result = new List<FileMapping>();
            foreach (var f in files)
            {
                if (!f.Rel.StartsWith(strip + "BepInEx/", StringComparison.OrdinalIgnoreCase)) continue;
                string relUnderGame = f.Rel[strip.Length..];
                string mapped = RemapDisabledMatchIfNeeded(f.Full, relUnderGame, existingMods, ref replaced);
                result.Add(new FileMapping(f.Full, mapped));
            }
            if (result.Count > 0) return result;
        }

        // 2. Check for top-level "plugins/..." or "patchers/..." or 1-level wrapper ".../plugins/..."
        string? subPrefix = FindSegmentPrefix(files.Select(f => f.Rel), "plugins")
            ?? FindSegmentPrefix(files.Select(f => f.Rel), "patchers");
        if (subPrefix != null)
        {
            layout = "BepInEx 子目录结构 (plugins/patchers)";
            var result = new List<FileMapping>();
            foreach (var f in files)
            {
                if (!f.Rel.StartsWith(subPrefix + "plugins/", StringComparison.OrdinalIgnoreCase)
                    && !f.Rel.StartsWith(subPrefix + "patchers/", StringComparison.OrdinalIgnoreCase)
                    && !f.Rel.StartsWith(subPrefix + "config/", StringComparison.OrdinalIgnoreCase))
                    continue;
                string relUnderGame = "BepInEx/" + f.Rel[subPrefix.Length..];
                string mapped = RemapDisabledMatchIfNeeded(f.Full, relUnderGame, existingMods, ref replaced);
                result.Add(new FileMapping(f.Full, mapped));
            }
            if (result.Count > 0) return result;
        }

        // 3. No explicit BepInEx root: inspect DLL metadata to locate plugins/patchers and replace existing targets in-place.
        var dllFiles = files.Where(f => f.Rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
        if (dllFiles.Count == 0)
        {
            layout = "未知";
            return new List<FileMapping>();
        }

        var topDirs = files.Select(f => f.Rel.Split('/')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool hasSingleRootDir = topDirs.Count == 1 && files.All(f => f.Rel.Contains('/'));

        // Try matching an existing installed mod by Plugin GUID or file name for in-place replacement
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

            // If replaced mod was disabled, preserve target active folder cleanly OR replace inside current folder?
            // Replace inside its current folder (active or _disabled_mods) so enable state stays predictable.
            if (!match.Enabled && !match.IsLegacyDisabledSuffix)
                targetSubRoot = "BepInEx/_disabled_mods/" + targetSubRoot["BepInEx/".Length..];

            layout = hasSingleRootDir ? "单模组文件夹（原地替换）" : "散装模组（原地替换）";
            string trimPrefix = hasSingleRootDir ? topDirs[0] + "/" : "";
            return files.Select(f =>
            {
                string sub = trimPrefix.Length > 0 && f.Rel.StartsWith(trimPrefix, StringComparison.OrdinalIgnoreCase)
                    ? f.Rel[trimPrefix.Length..]
                    : f.Rel;
                return new FileMapping(f.Full, targetSubRoot + sub);
            }).ToList();
        }

        // Fresh install without BepInEx wrapper:
        // - Single DLL with no assets -> BepInEx/plugins/<File>.dll (or patchers if Bootstrap/Patcher signature)
        // - Single root directory -> BepInEx/plugins/<DirName>/...
        // - Loose multi-files with assets -> BepInEx/plugins/<ArchiveName>/...
        bool allTopLevelDlls = files.All(f => !f.Rel.Contains('/') && f.Rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        if (allTopLevelDlls)
        {
            layout = dllFiles.Count == 1 ? "单文件 DLL 插件" : "散装多 DLL 插件";
            return files.Select(f =>
            {
                bool isPatcher = LooksLikePatcher(f.Full);
                return new FileMapping(f.Full, (isPatcher ? "BepInEx/patchers/" : "BepInEx/plugins/") + f.Rel);
            }).ToList();
        }

        if (hasSingleRootDir)
        {
            layout = "单模组文件夹";
            return files.Select(f => new FileMapping(f.Full, "BepInEx/plugins/" + f.Rel)).ToList();
        }

        layout = "模组散装包（自动归整目录）";
        string folderName = SanitizeFolderName(fallbackName);
        return files.Select(f => new FileMapping(f.Full, $"BepInEx/plugins/{folderName}/{f.Rel}")).ToList();
    }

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
                if (!existing.Enabled && !existing.IsLegacyDisabledSuffix && relUnderGame.StartsWith("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase))
                {
                    return "BepInEx/_disabled_mods/" + relUnderGame["BepInEx/".Length..];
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

    private static bool LooksLikePatcher(string dllPath)
    {
        var meta = ModScanner.InspectAssembly(dllPath);
        if (meta.IsPlugin) return false;
        string name = Path.GetFileName(dllPath);
        return name.Contains("Patcher", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ModLoader", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Bootstrap", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsConfigFile(string relPath)
        => relPath.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase)
        || relPath.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase);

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
