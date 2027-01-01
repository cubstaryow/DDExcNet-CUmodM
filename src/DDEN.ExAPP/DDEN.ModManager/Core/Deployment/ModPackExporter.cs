using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace DDEN.ModManager.Core;

public static class ModPackExporter
{
    public const string ManifestRelPath = "BepInEx/.dden-pack.json";

    public static List<ExportTreeNode> BuildExportTree(string gameRoot, ExportPreset preset)
    {
        var roots = new List<ExportTreeNode>();
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return roots;

        // 1. Doorstop root files
        var doorstopFiles = new List<ExportTreeNode>();
        foreach (string fileName in GameLocator.DoorstopRootFiles)
        {
            string full = Path.Combine(gameRoot, fileName);
            if (!File.Exists(full)) continue;
            var fi = new FileInfo(full);
            doorstopFiles.Add(new ExportTreeNode
            {
                Name = fileName,
                RelativePath = fileName,
                FullPath = full,
                Category = "Doorstop",
                IsDirectory = false,
                SizeBytes = fi.Length
            });
        }
        if (doorstopFiles.Count > 0)
        {
            var root = new ExportTreeNode
            {
                Name = "Doorstop 引导文件 (游戏根目录)",
                RelativePath = "__doorstop__",
                FullPath = gameRoot,
                Category = "Doorstop",
                IsDirectory = true,
                IsExpanded = true
            };
            foreach (var f in doorstopFiles) { f.Parent = root; root.Children.Add(f); }
            roots.Add(root);
        }

        // 2. BepInEx/core
        AddDirectorySection(roots, Path.Combine(gameRoot, "BepInEx", "core"), "BepInEx/core", "BepInEx/core (框架核心)", "BepInExCore", expandTop: true);

        // 3. BepInEx/patchers
        AddDirectorySection(roots, Path.Combine(gameRoot, "BepInEx", "patchers"), "BepInEx/patchers", "BepInEx/patchers (预加载补丁)", "Patchers", expandTop: true);

        // 4. BepInEx/plugins (mods + CustomSprites + etc.)
        AddDirectorySection(roots, Path.Combine(gameRoot, "BepInEx", "plugins"), "BepInEx/plugins", "BepInEx/plugins (模组与私有皮肤/资源)", "Plugins", expandTop: true);

        // 5. BepInEx/config
        AddDirectorySection(roots, Path.Combine(gameRoot, "BepInEx", "config"), "BepInEx/config", "BepInEx/config (配置文件)", "Config", expandTop: false);

        // 6. CasualtiesUnknown_Data/Lang
        AddDirectorySection(roots, GameLocator.GetLangDir(gameRoot), "CasualtiesUnknown_Data/Lang", "CasualtiesUnknown_Data/Lang (游戏语言文件)", "Lang", expandTop: true);

        ApplyPreset(roots, preset);
        return roots;
    }

    public static void ApplyPreset(IList<ExportTreeNode> roots, ExportPreset preset)
    {
        foreach (var root in roots)
        {
            bool enableCategory = IsCategoryIncludedByPreset(root.Category, preset);
            ApplyCheckRecursive(root, enableCategory);
        }
    }

    public static bool IsCategoryIncludedByPreset(string category, ExportPreset preset)
        => preset switch
        {
            ExportPreset.FullPack => true,
            ExportPreset.ModsAndLang => category is "Patchers" or "Plugins" or "Lang",
            ExportPreset.PluginsOnly => category is "Plugins",
            _ => true
        };

    public static PresetExportProfile CaptureExportProfile(
        IList<ExportTreeNode> roots,
        ExportPreset preset,
        bool writeManifest,
        string note)
    {
        var excluded = new List<string>();
        var included = new List<string>();
        foreach (var root in roots)
        {
            bool defaultCatOn = IsCategoryIncludedByPreset(root.Category, preset);
            CollectProfileDiff(root, defaultCatOn, excluded, included);
        }

        return new PresetExportProfile
        {
            PresetType = preset,
            WriteManifest = writeManifest,
            Note = note?.Trim() ?? "",
            ExcludedPaths = excluded,
            ExplicitlyIncludedPaths = included,
            UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
    }

    public static void ApplyExportProfile(IList<ExportTreeNode> roots, PresetExportProfile? profile)
    {
        if (profile == null) return;
        ApplyPreset(roots, profile.PresetType);
        foreach (string path in profile.ExcludedPaths ?? Enumerable.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(path))
                SetCategoryOrPathChecked(roots, path, false);
        }
        foreach (string path in profile.ExplicitlyIncludedPaths ?? Enumerable.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(path))
                SetExactFileChecked(roots, path, true);
        }
    }

    private static void CollectProfileDiff(
        ExportTreeNode node,
        bool defaultCategoryEnabled,
        List<string> excluded,
        List<string> included)
    {
        if (!node.IsDirectory)
        {
            if (defaultCategoryEnabled)
            {
                if (node.IsChecked == false && !node.IsDisabledByDefault)
                    excluded.Add(node.RelativePath.Replace('\\', '/'));
            }
            else
            {
                if (node.IsChecked == true)
                    included.Add(node.RelativePath.Replace('\\', '/'));
            }
            return;
        }

        if (defaultCategoryEnabled && node.IsChecked == false)
        {
            // Entire folder excluded (e.g. CustomSprites/PrivateSkin)
            excluded.Add(node.RelativePath.Replace('\\', '/'));
            return;
        }

        foreach (var child in node.Children)
            CollectProfileDiff(child, defaultCategoryEnabled, excluded, included);
    }

    public static void SetAllChecked(IList<ExportTreeNode> roots, bool isChecked)
    {
        foreach (var root in roots)
            root.IsChecked = isChecked;
    }

    public static void SetCategoryOrPathChecked(IList<ExportTreeNode> roots, string relPrefix, bool isChecked)
    {
        string clean = relPrefix.Replace('\\', '/').TrimEnd('/');
        foreach (var node in EnumerateNodes(roots))
        {
            string nodeRel = node.RelativePath.Replace('\\', '/').TrimEnd('/');
            if (string.Equals(nodeRel, clean, StringComparison.OrdinalIgnoreCase)
                || nodeRel.StartsWith(clean + "/", StringComparison.OrdinalIgnoreCase))
            {
                node.IsChecked = isChecked;
            }
        }
    }

    public static void SetExactFileChecked(IList<ExportTreeNode> roots, string relPath, bool isChecked)
    {
        string clean = relPath.Replace('\\', '/');
        foreach (var node in EnumerateNodes(roots))
        {
            if (!node.IsDirectory && string.Equals(node.RelativePath.Replace('\\', '/'), clean, StringComparison.OrdinalIgnoreCase))
            {
                node.IsChecked = isChecked;
                break;
            }
        }
    }

    public static void SetExtensionChecked(IList<ExportTreeNode> roots, string extension, bool isChecked)
    {
        foreach (var node in EnumerateNodes(roots))
        {
            if (!node.IsDirectory && node.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                node.IsChecked = isChecked;
        }
    }

    public static List<(string FullPath, string RelativePath, long SizeBytes, string Category)> CollectSelectedFiles(IList<ExportTreeNode> roots)
    {
        var selected = new List<(string, string, long, string)>();
        foreach (var node in EnumerateNodes(roots))
        {
            if (!node.IsDirectory && node.IsChecked == true && File.Exists(node.FullPath))
                selected.Add((node.FullPath, node.RelativePath.Replace('\\', '/'), node.SizeBytes, node.Category));
        }
        return selected;
    }

    public static ExportResult ExportToZip(
        string gameRoot,
        IList<ExportTreeNode> roots,
        string outputZipPath,
        ExportPreset preset,
        bool writeManifest = true,
        string note = "",
        IProgress<(int Done, int Total, string Current)>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return new ExportResult { Success = false, Message = "游戏目录无效，无法导出。" };
        if (string.IsNullOrWhiteSpace(outputZipPath))
            return new ExportResult { Success = false, Message = "未指定导出路径。" };

        var files = CollectSelectedFiles(roots);
        if (files.Count == 0)
            return new ExportResult { Success = false, Message = "请至少勾选一个要导出的文件。" };

        string? outDir = Path.GetDirectoryName(outputZipPath);
        if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

        string tempZip = outputZipPath + ".tmp." + Guid.NewGuid().ToString("N");
        long uncompressed = 0;

        try
        {
            using (var fs = new FileStream(tempZip, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                for (int i = 0; i < files.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = files[i];
                    progress?.Report((i, files.Count, item.RelativePath));

                    var entry = zip.CreateEntry(item.RelativePath, CompressionLevel.Optimal);
                    using (var src = new FileStream(item.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var dst = entry.Open())
                    {
                        src.CopyTo(dst);
                    }
                    uncompressed += item.SizeBytes;
                }

                if (writeManifest)
                {
                    var manifest = new ExportManifest
                    {
                        CreatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        Preset = preset.ToString(),
                        Note = note?.Trim() ?? "",
                        FileCount = files.Count,
                        Sections = files.Select(f => f.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList()
                    };
                    string json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
                    var manifestEntry = zip.CreateEntry(ManifestRelPath, CompressionLevel.Optimal);
                    using var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false));
                    writer.Write(json);
                }

                progress?.Report((files.Count, files.Count, "正在封装压缩包..."));
            }

            if (File.Exists(outputZipPath))
                File.Move(tempZip, outputZipPath, overwrite: true);
            else
                File.Move(tempZip, outputZipPath);

            long archiveLen = new FileInfo(outputZipPath).Length;
            return new ExportResult
            {
                Success = true,
                Message = $"导出成功：共 {files.Count} 个文件（压缩包 {ExportTreeNode.FormatBytes(archiveLen)}）。",
                OutputPath = outputZipPath,
                FileCount = files.Count,
                UncompressedBytes = uncompressed,
                ArchiveBytes = archiveLen
            };
        }
        catch (OperationCanceledException)
        {
            TryDeleteQuiet(tempZip);
            return new ExportResult { Success = false, Message = "导出已取消。" };
        }
        catch (Exception ex)
        {
            TryDeleteQuiet(tempZip);
            return new ExportResult { Success = false, Message = "导出失败：" + ex.Message };
        }
    }

    private static void ApplyCheckRecursive(ExportTreeNode node, bool enableCategory)
    {
        if (!node.IsDirectory)
        {
            bool check = enableCategory && !node.IsDisabledByDefault;
            node.SetCheckedInternal(check, updateChildren: false, updateParent: false);
            return;
        }

        foreach (var child in node.Children)
            ApplyCheckRecursive(child, enableCategory);

        if (node.Children.Count == 0)
            node.SetCheckedInternal(false, updateChildren: false, updateParent: false);
        else
            node.RecomputeFromChildren();
    }

    private static void AddDirectorySection(
        List<ExportTreeNode> roots,
        string dirPath,
        string relRoot,
        string displayName,
        string category,
        bool expandTop)
    {
        if (!Directory.Exists(dirPath)) return;
        var section = BuildDirNode(dirPath, relRoot, displayName, category, expand: expandTop, expandChildren: false);
        if (section.Children.Count > 0)
            roots.Add(section);
    }

    private static ExportTreeNode BuildDirNode(
        string dirPath,
        string relPath,
        string displayName,
        string category,
        bool expand,
        bool expandChildren)
    {
        var dirNode = new ExportTreeNode
        {
            Name = displayName,
            RelativePath = relPath.Replace('\\', '/'),
            FullPath = dirPath,
            Category = category,
            IsDirectory = true,
            IsExpanded = expand
        };

        try
        {
            foreach (string subDir in Directory.GetDirectories(dirPath).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                string subName = Path.GetFileName(subDir);
                if (ShouldSkipDirectory(subName)) continue;

                string subRel = relPath.Replace('\\', '/') + "/" + subName;
                var childDir = BuildDirNode(subDir, subRel, subName, category, expand: expandChildren, expandChildren: false);
                if (childDir.Children.Count == 0) continue;
                childDir.Parent = dirNode;
                dirNode.Children.Add(childDir);
            }

            foreach (string file in Directory.GetFiles(dirPath).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                string fileName = Path.GetFileName(file);
                if (ShouldSkipFile(fileName)) continue;

                var fi = new FileInfo(file);
                bool disabledByDefault = fileName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                    || fileName.EndsWith(".noload", StringComparison.OrdinalIgnoreCase)
                    || fileName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase);

                var fileNode = new ExportTreeNode
                {
                    Name = fileName,
                    RelativePath = relPath.Replace('\\', '/') + "/" + fileName,
                    FullPath = file,
                    Category = category,
                    IsDirectory = false,
                    SizeBytes = fi.Length,
                    IsDisabledByDefault = disabledByDefault,
                    Parent = dirNode
                };
                dirNode.Children.Add(fileNode);
            }
        }
        catch { }

        return dirNode;
    }

    private static bool ShouldSkipDirectory(string dirName)
        => dirName.Equals("_disabled_mods", StringComparison.OrdinalIgnoreCase)
        || dirName.Equals("_mod_library", StringComparison.OrdinalIgnoreCase)
        || dirName.Equals("cache", StringComparison.OrdinalIgnoreCase)
        || dirName.Equals(".git", StringComparison.OrdinalIgnoreCase);

    private static bool ShouldSkipFile(string fileName)
        => fileName.Equals(".dden-pack.json", StringComparison.OrdinalIgnoreCase)
        || fileName.Equals("LogOutput.log", StringComparison.OrdinalIgnoreCase)
        || fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<ExportTreeNode> EnumerateNodes(IEnumerable<ExportTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            if (node.Children.Count > 0)
            {
                foreach (var child in EnumerateNodes(node.Children))
                    yield return child;
            }
        }
    }

    private static void TryDeleteQuiet(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
