using System;
using System.IO;

namespace DDEN.ModManager.Core;

public sealed class ModeSwitchResult
{
    public bool Success { get; init; }
    public bool SameVolume { get; init; }
    public int MirroredFiles { get; init; }
    public int HardlinkedFiles { get; init; }
    public int DecoupledFiles { get; init; }
    public int MovedDisabledFiles { get; init; }
    public string Message { get; init; } = "";
}

public static class HardlinkLibraryService
{
    public static string GetMirrorKindRoot(string gameRoot, ModKind kind)
        => Path.Combine(GameLocator.GetLibraryRoot(gameRoot), "BepInEx", kind == ModKind.Patcher ? "patchers" : "plugins");

    public static string GetMirrorFilePath(string gameRoot, ModKind kind, string relativePath)
        => Path.Combine(GetMirrorKindRoot(gameRoot, kind), relativePath.Replace('/', Path.DirectorySeparatorChar));

    public static ModeSwitchResult SwitchMode(string gameRoot, DeployMode targetMode)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return new ModeSwitchResult { Success = false, Message = "未选择有效的游戏目录。" };

        string libRoot = GameLocator.GetLibraryRoot(gameRoot);
        bool sameVol = HardlinkUtil.IsSameVolume(gameRoot, libRoot);

        if (targetMode == DeployMode.HardlinkLibrary)
            return SwitchToHardlinkMirror(gameRoot, libRoot, sameVol);

        return SwitchToStandardReplace(gameRoot, libRoot, sameVol);
    }

    public static ModeSwitchResult SyncMirror(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return new ModeSwitchResult { Success = false, Message = "未选择有效的游戏目录。" };

        string libRoot = GameLocator.GetLibraryRoot(gameRoot);
        bool sameVol = HardlinkUtil.IsSameVolume(gameRoot, libRoot);
        return SwitchToHardlinkMirror(gameRoot, libRoot, sameVol);
    }

    private static ModeSwitchResult SwitchToHardlinkMirror(string gameRoot, string libRoot, bool sameVol)
    {
        int mirrored = 0, linked = 0, movedDisabled = 0;

        foreach (ModKind kind in new[] { ModKind.Plugin, ModKind.Patcher })
        {
            string kindName = kind == ModKind.Patcher ? "patchers" : "plugins";
            string activeRoot = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), kindName);
            string mirrorKindRoot = Path.Combine(libRoot, "BepInEx", kindName);

            // 1. Mirror all active game files into DDENCUmodM\library\BepInEx\<kind>\... preserving directory structure
            if (Directory.Exists(activeRoot))
            {
                foreach (string gameFile in Directory.GetFiles(activeRoot, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(activeRoot, gameFile);
                    string libFile = Path.Combine(mirrorKindRoot, rel);
                    HardlinkUtil.EnsureMirroredHardlink(gameFile, libFile, out bool usedLink);
                    mirrored++;
                    if (usedLink) linked++;
                }
            }

            // 2. Move disabled mods from DDENCUmodM\disabled_mods and legacy BepInEx\_disabled_mods into mirror library (unlinked!)
            foreach (string disabledSource in new[]
            {
                Path.Combine(GameLocator.GetDisabledRoot(gameRoot), kindName),
                Path.Combine(GameLocator.GetLegacyDisabledRoot(gameRoot), kindName)
            })
            {
                if (!Directory.Exists(disabledSource)) continue;
                foreach (string file in Directory.GetFiles(disabledSource, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(disabledSource, file);
                    string activeCounterpart = Path.Combine(activeRoot, rel);
                    if (File.Exists(activeCounterpart))
                    {
                        // Active copy wins; drop redundant disabled copy cleanly
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                        continue;
                    }

                    string libDest = Path.Combine(mirrorKindRoot, rel);
                    MoveFileOverwrite(file, libDest);
                    movedDisabled++;
                }
                CleanupEmptyDirs(disabledSource);
            }
        }

        string volNote = sameVol
            ? $"（NTFS 硬链接 {linked}/{mirrored}）"
            : "（跨磁盘仅镜像复制，启用时自动复制）";

        return new ModeSwitchResult
        {
            Success = true,
            SameVolume = sameVol,
            MirroredFiles = mirrored,
            HardlinkedFiles = linked,
            MovedDisabledFiles = movedDisabled,
            Message = $"已切换为硬链接镜像库模式{volNote}：已镜像 {mirrored} 个活动文件，归档停用文件 {movedDisabled} 个。"
        };
    }

    private static ModeSwitchResult SwitchToStandardReplace(string gameRoot, string libRoot, bool sameVol)
    {
        int decoupled = 0, movedDisabled = 0;

        foreach (ModKind kind in new[] { ModKind.Plugin, ModKind.Patcher })
        {
            string kindName = kind == ModKind.Patcher ? "patchers" : "plugins";
            string activeRoot = Path.Combine(GameLocator.GetBepInExRoot(gameRoot), kindName);
            string mirrorKindRoot = Path.Combine(libRoot, "BepInEx", kindName);
            string disabledKindRoot = Path.Combine(GameLocator.GetDisabledRoot(gameRoot), kindName);

            if (!Directory.Exists(mirrorKindRoot)) continue;

            foreach (string libFile in Directory.GetFiles(mirrorKindRoot, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(mirrorKindRoot, libFile);
                string gameFile = Path.Combine(activeRoot, rel);

                if (File.Exists(gameFile))
                {
                    HardlinkUtil.DecoupleHardlink(gameFile, libFile);
                    decoupled++;
                }
                else
                {
                    string disabledDest = Path.Combine(disabledKindRoot, rel);
                    MoveFileOverwrite(libFile, disabledDest);
                    movedDisabled++;
                }
            }

            CleanupEmptyDirs(mirrorKindRoot);
        }

        CleanupEmptyDirs(Path.Combine(libRoot, "BepInEx"));

        return new ModeSwitchResult
        {
            Success = true,
            SameVolume = sameVol,
            DecoupledFiles = decoupled,
            MovedDisabledFiles = movedDisabled,
            Message = $"已切换为常规目录替换模式：已解绑 {decoupled} 个镜像硬链接，迁回停用文件 {movedDisabled} 个。"
        };
    }

    internal static void MoveFileOverwrite(string source, string dest)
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

    internal static void CleanupEmptyDirs(string rootDir)
    {
        try
        {
            if (!Directory.Exists(rootDir)) return;
            foreach (string sub in Directory.GetDirectories(rootDir))
            {
                CleanupEmptyDirs(sub);
                if (Directory.GetFileSystemEntries(sub).Length == 0)
                    Directory.Delete(sub);
            }
        }
        catch { }
    }
}
