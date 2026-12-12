using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DDEN.ModManager.Core;

public static class GameLocator
{
    public const string ExeName = "CasualtiesUnknown.exe";
    private const string GameFolderName = "Casualties Unknown";

    public static readonly string[] DoorstopRootFiles =
    {
        "winhttp.dll",
        "doorstop_config.ini",
        ".doorstop_version"
    };

    public static bool IsValidGameRoot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Path.GetFullPath(path.Trim());
            if (!Directory.Exists(full)) return false;
            return File.Exists(Path.Combine(full, ExeName))
                || Directory.Exists(Path.Combine(full, "BepInEx"));
        }
        catch
        {
            return false;
        }
    }

    public static string? AutoDetect(string? savedPath = null)
    {
        foreach (string candidate in CandidateDirectories(savedPath))
        {
            if (IsValidGameRoot(candidate))
                return Path.GetFullPath(candidate);
        }
        return null;
    }

    public static IEnumerable<string> CandidateDirectories(string? savedPath = null)
    {
        if (!string.IsNullOrWhiteSpace(savedPath)) yield return savedPath!;

        string baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDir))
        {
            yield return baseDir;
            DirectoryInfo? parent = Directory.GetParent(baseDir.TrimEnd('\\', '/'));
            for (int i = 0; i < 3 && parent != null; i++, parent = parent.Parent)
                yield return parent.FullName;
        }

        foreach (string steamRoot in FindSteamLibraryRoots())
            yield return Path.Combine(steamRoot, "steamapps", "common", GameFolderName);

        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed) continue;
            string root = drive.RootDirectory.FullName;
            yield return Path.Combine(root, "SteamLibrary", "steamapps", "common", GameFolderName);
            yield return Path.Combine(root, "Program Files (x86)", "Steam", "steamapps", "common", GameFolderName);
            yield return Path.Combine(root, "Program Files", "Steam", "steamapps", "common", GameFolderName);
            yield return Path.Combine(root, "Games", GameFolderName);
        }
    }

    private static IEnumerable<string> FindSteamLibraryRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string;
            if (!string.IsNullOrWhiteSpace(steamPath) && Directory.Exists(steamPath))
            {
                roots.Add(steamPath);
                string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    string text = File.ReadAllText(vdf);
                    foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(lib)) roots.Add(lib);
                    }
                }
            }
        }
        catch { }
        return roots;
    }

    public static string GetBepInExRoot(string gameRoot) => Path.Combine(gameRoot, "BepInEx");
    public static string GetPluginsDir(string gameRoot) => Path.Combine(gameRoot, "BepInEx", "plugins");
    public static string GetPatchersDir(string gameRoot) => Path.Combine(gameRoot, "BepInEx", "patchers");
    public static string GetDisabledRoot(string gameRoot) => ManagerPaths.DisabledModsRoot;
    public static string GetLegacyDisabledRoot(string gameRoot) => Path.Combine(gameRoot, "BepInEx", "_disabled_mods");
    public static string GetLibraryRoot(string gameRoot) => ManagerPaths.LibraryRoot;
    public static string GetCacheDir(string gameRoot) => Path.Combine(gameRoot, "BepInEx", "cache");
    public static string GetConfigDir(string gameRoot) => Path.Combine(gameRoot, "BepInEx", "config");
    public static string GetLangDir(string gameRoot) => Path.Combine(gameRoot, "CasualtiesUnknown_Data", "Lang");
}
