using System;
using System.IO;
using System.Text.Json;

namespace DDEN.ModManager.Core;

public static class SettingsStore
{
    private static string LegacyLocalAppDataPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DDEN", "ModManager", "settings.json");

    public static ManagerSettings Load()
    {
        try
        {
            string target = ManagerPaths.SettingsFilePath;
            if (File.Exists(target))
            {
                string json = File.ReadAllText(target);
                var loaded = JsonSerializer.Deserialize<ManagerSettings>(json);
                if (loaded != null) return loaded;
            }

            if (string.IsNullOrWhiteSpace(ManagerPaths.OverrideDataRoot) && File.Exists(LegacyLocalAppDataPath))
            {
                string legacyJson = File.ReadAllText(LegacyLocalAppDataPath);
                var legacy = JsonSerializer.Deserialize<ManagerSettings>(legacyJson);
                if (legacy != null)
                {
                    Save(legacy);
                    return legacy;
                }
            }
        }
        catch { }
        return new ManagerSettings();
    }

    public static void Save(ManagerSettings settings)
    {
        try
        {
            ManagerPaths.EnsureDataRoot();
            string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ManagerPaths.SettingsFilePath, json);
        }
        catch { }
    }
}
