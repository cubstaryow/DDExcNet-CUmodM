using System;
using System.IO;

namespace DDEN.ModManager.Core;

public static class ModToggleService
{
    public static void SetEnabled(string gameRoot, ModEntry entry, bool enable)
    {
        if (entry.Enabled == enable) return;

        if (entry.IsLegacyDisabledSuffix && enable && entry.FullPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
        {
            string targetFile = entry.FullPath[..^".disabled".Length];
            MoveFileOverwrite(entry.FullPath, targetFile);
            return;
        }

        string kindFolder = entry.Kind == ModKind.Patcher ? "patchers" : "plugins";
        string activeRoot = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), kindFolder);
        string disabledRoot = Path.Combine(GameLocator.GetDisabledRoot(gameRoot), kindFolder);
        string legacyDisabledRoot = Path.Combine(GameLocator.GetLegacyDisabledRoot(gameRoot), kindFolder);

        string sourcePath = entry.IsFolderUnit ? entry.UnitPath : entry.FullPath;
        string sourceDisabledRoot = ResolveDisabledRootForPath(sourcePath, disabledRoot, legacyDisabledRoot);
        string sourceBaseRoot = entry.Enabled ? activeRoot : sourceDisabledRoot;

        string relative = Path.GetRelativePath(sourceBaseRoot, sourcePath);
        string destPath = Path.Combine(enable ? activeRoot : disabledRoot, relative);

        if (entry.IsFolderUnit)
        {
            MoveDirectoryMerge(sourcePath, destPath);
            CleanupEmptyParents(sourcePath, sourceBaseRoot);
        }
        else
        {
            MoveFileOverwrite(sourcePath, destPath);
            CleanupEmptyParents(Path.GetDirectoryName(sourcePath)!, sourceBaseRoot);
        }
    }

    private static string ResolveDisabledRootForPath(string sourcePath, string primaryDisabled, string legacyDisabled)
    {
        string normSource = Path.GetFullPath(sourcePath);
        string normLegacy = Path.GetFullPath(legacyDisabled).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (normSource.StartsWith(normLegacy, StringComparison.OrdinalIgnoreCase))
            return legacyDisabled;
        return primaryDisabled;
    }

    public static void DeleteMod(string gameRoot, ModEntry entry)
    {
        if (entry.IsFolderUnit)
        {
            if (Directory.Exists(entry.UnitPath))
                Directory.Delete(entry.UnitPath, recursive: true);
        }
        else
        {
            if (File.Exists(entry.FullPath))
            {
                File.SetAttributes(entry.FullPath, FileAttributes.Normal);
                File.Delete(entry.FullPath);
            }
            string pdb = Path.ChangeExtension(entry.FullPath, ".pdb");
            if (File.Exists(pdb)) File.Delete(pdb);
        }

        string libCandidate = Path.Combine(GameLocator.GetLibraryRoot(gameRoot), SanitizeKey(entry));
        if (Directory.Exists(libCandidate))
        {
            try { Directory.Delete(libCandidate, recursive: true); } catch { }
        }
    }

    private static string SanitizeKey(ModEntry entry)
    {
        string raw = !string.IsNullOrWhiteSpace(entry.Guid) ? entry.Guid : Path.GetFileNameWithoutExtension(entry.FileName);
        foreach (char c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
        return raw;
    }

    private static void MoveFileOverwrite(string source, string dest)
    {
        if (!File.Exists(source)) return;
        string? dir = Path.GetDirectoryName(dest);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(dest))
        {
            File.SetAttributes(dest, FileAttributes.Normal);
            File.Delete(dest);
        }

        try
        {
            File.Move(source, dest);
        }
        catch (IOException)
        {
            File.Copy(source, dest, overwrite: true);
            File.SetAttributes(source, FileAttributes.Normal);
            File.Delete(source);
        }
    }

    private static void MoveDirectoryMerge(string sourceDir, string destDir)
    {
        if (!Directory.Exists(sourceDir)) return;
        Directory.CreateDirectory(destDir);

        foreach (string file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, file);
            string target = Path.Combine(destDir, rel);
            MoveFileOverwrite(file, target);
        }

        if (Directory.Exists(sourceDir))
            Directory.Delete(sourceDir, recursive: true);
    }

    private static void CleanupEmptyParents(string dir, string stopRoot)
    {
        try
        {
            string fullStop = Path.GetFullPath(stopRoot).TrimEnd('\\', '/');
            var current = new DirectoryInfo(dir);
            while (current != null && !string.Equals(current.FullName.TrimEnd('\\', '/'), fullStop, StringComparison.OrdinalIgnoreCase))
            {
                if (current.Exists && current.GetFileSystemInfos().Length == 0)
                {
                    var parent = current.Parent;
                    current.Delete();
                    current = parent;
                }
                else break;
            }
        }
        catch { }
    }
}
