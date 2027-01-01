using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DDEN.ModManager.Core;

public static class ModToggleService
{
    public static void SetEnabled(
        string gameRoot,
        ModEntry entry,
        bool enable,
        DeployMode deployMode = DeployMode.StandardReplace)
    {
        if (entry.Enabled == enable) return;

        if (entry.IsLegacyDisabledSuffix && enable && entry.FullPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
        {
            string targetFile = entry.FullPath[..^".disabled".Length];
            MoveFileOverwrite(entry.FullPath, targetFile);
            if (deployMode == DeployMode.HardlinkLibrary)
            {
                string kindName = entry.Kind == ModKind.Patcher ? "patchers" : "plugins";
                string activeBase = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), kindName);
                string rel = Path.GetRelativePath(activeBase, targetFile);
                string mirrorFile = HardlinkLibraryService.GetMirrorFilePath(gameRoot, entry.Kind, rel);
                HardlinkUtil.EnsureMirroredHardlink(targetFile, mirrorFile, out _);
            }
            return;
        }

        string kindFolder = entry.Kind == ModKind.Patcher ? "patchers" : "plugins";
        string activeRoot = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), kindFolder);
        string disabledRoot = Path.Combine(GameLocator.GetDisabledRoot(gameRoot), kindFolder);
        string legacyDisabledRoot = Path.Combine(GameLocator.GetLegacyDisabledRoot(gameRoot), kindFolder);
        string mirrorRoot = HardlinkLibraryService.GetMirrorKindRoot(gameRoot, entry.Kind);

        string sourcePath = entry.IsFolderUnit ? entry.UnitPath : entry.FullPath;
        string sourceBaseRoot = entry.Enabled
            ? activeRoot
            : ResolveDisabledRootForPath(sourcePath, mirrorRoot, disabledRoot, legacyDisabledRoot);
        string relative = Path.GetRelativePath(sourceBaseRoot, sourcePath);

        if (deployMode == DeployMode.HardlinkLibrary)
        {
            string activeTarget = Path.Combine(activeRoot, relative);
            string mirrorTarget = Path.Combine(mirrorRoot, relative);

            if (!enable)
            {
                if (entry.IsFolderUnit && Directory.Exists(sourcePath))
                {
                    foreach (string gameFile in Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories))
                    {
                        string subRel = Path.GetRelativePath(sourcePath, gameFile);
                        string libFile = Path.Combine(mirrorTarget, subRel);
                        HardlinkUtil.EnsureMirroredHardlink(gameFile, libFile, out _);
                        File.SetAttributes(gameFile, FileAttributes.Normal);
                        File.Delete(gameFile);
                    }
                    HardlinkLibraryService.CleanupEmptyDirs(sourcePath);
                    if (Directory.Exists(sourcePath) && Directory.GetFileSystemEntries(sourcePath).Length == 0)
                        Directory.Delete(sourcePath);
                    CleanupEmptyParents(Path.GetDirectoryName(sourcePath)!, activeRoot);
                }
                else if (File.Exists(sourcePath))
                {
                    HardlinkUtil.EnsureMirroredHardlink(sourcePath, mirrorTarget, out _);
                    File.SetAttributes(sourcePath, FileAttributes.Normal);
                    File.Delete(sourcePath);
                    CleanupEmptyParents(Path.GetDirectoryName(sourcePath)!, activeRoot);
                }
            }
            else
            {
                // Move disabled source into mirrorRoot first if it came from disabled_mods or legacy _disabled_mods
                if (!PathsEqual(sourceBaseRoot, mirrorRoot))
                {
                    if (entry.IsFolderUnit)
                        MoveDirectoryMerge(sourcePath, mirrorTarget);
                    else
                        MoveFileOverwrite(sourcePath, mirrorTarget);
                    CleanupEmptyParents(entry.IsFolderUnit ? sourcePath : Path.GetDirectoryName(sourcePath)!, sourceBaseRoot);
                }

                if (entry.IsFolderUnit && Directory.Exists(mirrorTarget))
                {
                    foreach (string libFile in Directory.GetFiles(mirrorTarget, "*", SearchOption.AllDirectories))
                    {
                        string subRel = Path.GetRelativePath(mirrorTarget, libFile);
                        string gameDest = Path.Combine(activeTarget, subRel);
                        HardlinkUtil.DeployFile(libFile, gameDest, preferHardlink: true, out _);
                    }
                }
                else if (File.Exists(mirrorTarget))
                {
                    HardlinkUtil.DeployFile(mirrorTarget, activeTarget, preferHardlink: true, out _);
                }
            }
            return;
        }

        // StandardReplace mode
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

    private static string ResolveDisabledRootForPath(string sourcePath, string mirrorRoot, string primaryDisabled, string legacyDisabled)
    {
        string normSource = Path.GetFullPath(sourcePath);
        if (IsUnderRoot(normSource, mirrorRoot)) return mirrorRoot;
        if (IsUnderRoot(normSource, legacyDisabled)) return legacyDisabled;
        return primaryDisabled;
    }

    private static bool IsUnderRoot(string fullPath, string rootDir)
    {
        string normRoot = Path.GetFullPath(rootDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathsEqual(string a, string b)
        => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    public static void DeleteMod(string gameRoot, ModEntry entry, bool useRecycleBin = true)
    {
        if (entry.IsFolderUnit)
        {
            if (Directory.Exists(entry.UnitPath))
                DeletePath(entry.UnitPath, isDirectory: true, useRecycleBin);

            string? topSeg = entry.RelativePath.Replace('\\', '/').Split('/')[0];
            if (!string.IsNullOrEmpty(topSeg))
            {
                string mirrorDir = HardlinkLibraryService.GetMirrorFilePath(gameRoot, entry.Kind, topSeg);
                if (Directory.Exists(mirrorDir))
                {
                    try { Directory.Delete(mirrorDir, recursive: true); } catch { }
                }
            }
        }
        else
        {
            if (File.Exists(entry.FullPath))
            {
                File.SetAttributes(entry.FullPath, FileAttributes.Normal);
                DeletePath(entry.FullPath, isDirectory: false, useRecycleBin);
            }
            string pdb = Path.ChangeExtension(entry.FullPath, ".pdb");
            if (File.Exists(pdb)) DeletePath(pdb, isDirectory: false, useRecycleBin);

            string mirrorFile = HardlinkLibraryService.GetMirrorFilePath(gameRoot, entry.Kind, entry.RelativePath);
            if (File.Exists(mirrorFile))
            {
                try
                {
                    File.SetAttributes(mirrorFile, FileAttributes.Normal);
                    File.Delete(mirrorFile);
                    CleanupEmptyParents(Path.GetDirectoryName(mirrorFile)!, HardlinkLibraryService.GetMirrorKindRoot(gameRoot, entry.Kind));
                }
                catch { }
            }
        }
    }

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT fileOp);

    internal static void DeletePath(string path, bool isDirectory, bool useRecycleBin)
    {
        if (useRecycleBin && OperatingSystem.IsWindows())
        {
            try
            {
                var op = new SHFILEOPSTRUCT
                {
                    wFunc = FO_DELETE,
                    pFrom = Path.GetFullPath(path) + "\0\0",
                    fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
                };
                if (SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted
                    && !(isDirectory ? Directory.Exists(path) : File.Exists(path)))
                {
                    return;
                }
            }
            catch { }
        }

        if (isDirectory)
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        else
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void MoveFileOverwrite(string source, string dest)
        => HardlinkLibraryService.MoveFileOverwrite(source, dest);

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
