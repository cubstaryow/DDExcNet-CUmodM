using System;
using System.IO;

namespace DDEN.ModManager.Core;

public static class ManagerPaths
{
    public const string DataFolderName = "DDENCUmodM";

    /// <summary>
    /// Optional override used by automated tests so test suites do not touch the real EXE folder.
    /// </summary>
    public static string? OverrideDataRoot { get; set; }

    public static string ExeDirectory
    {
        get
        {
            string? exeDir = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
                    exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            }
            catch { }

            if (string.IsNullOrWhiteSpace(exeDir))
                exeDir = AppContext.BaseDirectory;

            return exeDir.TrimEnd('\\', '/');
        }
    }

    public static string DataRoot
        => !string.IsNullOrWhiteSpace(OverrideDataRoot)
            ? Path.GetFullPath(OverrideDataRoot.Trim())
            : Path.Combine(ExeDirectory, DataFolderName);

    public static string SettingsFilePath => Path.Combine(DataRoot, "settings.json");
    public static string PresetsFilePath => Path.Combine(DataRoot, "presets.json");
    public static string LibraryRoot => Path.Combine(DataRoot, "library");
    public static string DisabledModsRoot => Path.Combine(DataRoot, "disabled_mods");

    public static void EnsureDataRoot()
    {
        Directory.CreateDirectory(DataRoot);
    }
}
