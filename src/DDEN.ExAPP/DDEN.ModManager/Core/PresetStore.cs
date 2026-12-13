using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DDEN.ModManager.Core;

public static class PresetStore
{
    public static PresetStoreData Load()
    {
        try
        {
            string path = ManagerPaths.PresetsFilePath;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<PresetStoreData>(json);
                if (data != null) return data;
            }
        }
        catch { }
        return new PresetStoreData();
    }

    public static void Save(PresetStoreData data)
    {
        try
        {
            ManagerPaths.EnsureDataRoot();
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ManagerPaths.PresetsFilePath, json);
        }
        catch { }
    }

    public static ModPreset CreateFromCurrent(string name, string description, IEnumerable<ModEntry> mods)
    {
        var all = mods.ToList();
        return new ModPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "未命名预设" : name.Trim(),
            Description = description?.Trim() ?? "",
            ProtectModLoader = true,
            EnabledModKeys = all.Where(m => m.Enabled).Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            KnownModKeys = all.Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
    }

    public static void UpdateFromMods(ModPreset preset, IEnumerable<ModEntry> mods, Func<ModEntry, bool> enabledSelector)
    {
        var all = mods.ToList();
        preset.EnabledModKeys = all.Where(enabledSelector).Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        preset.KnownModKeys = all.Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        preset.UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
    }

    public static bool IsProtectedModLoader(ModEntry entry)
        => entry.Kind == ModKind.Patcher
        && entry.FileName.Equals("DDEN.ModLoader.dll", StringComparison.OrdinalIgnoreCase);

    public static PresetDiffPlan ComputePresetStage(ModPreset preset, IReadOnlyList<ModEntry> scannedMods)
    {
        var enabledSet = new HashSet<string>(preset.EnabledModKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var knownSet = new HashSet<string>(preset.KnownModKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        knownSet.UnionWith(enabledSet);

        var staged = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var newlyInstalled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int toEnable = 0, toDisable = 0;

        foreach (var mod in scannedMods)
        {
            bool targetEnabled;
            if (preset.ProtectModLoader && IsProtectedModLoader(mod))
            {
                targetEnabled = true;
            }
            else if (!knownSet.Contains(mod.Key))
            {
                // Newly installed mod not tracked by this preset -> pinned at top, disabled by default
                newlyInstalled.Add(mod.Key);
                targetEnabled = false;
            }
            else
            {
                targetEnabled = enabledSet.Contains(mod.Key);
            }

            staged[mod.Key] = targetEnabled;
            if (targetEnabled && !mod.Enabled) toEnable++;
            else if (!targetEnabled && mod.Enabled) toDisable++;
        }

        var presentKeys = scannedMods.Select(m => m.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = enabledSet.Where(k => !presentKeys.Contains(k)).ToList();

        return new PresetDiffPlan
        {
            StagedStates = staged,
            NewlyInstalledKeys = newlyInstalled,
            MissingPresetKeys = missing,
            ToEnableCount = toEnable,
            ToDisableCount = toDisable
        };
    }

    public static PresetDeployResult DeployStagedPlan(
        string gameRoot,
        IReadOnlyList<ModEntry> scannedMods,
        IReadOnlyDictionary<string, bool> stagedStates,
        ModPreset? presetToUpdate,
        DeployMode deployMode = DeployMode.StandardReplace)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return new PresetDeployResult { Success = false, Message = "游戏目录无效，无法部署预设。" };

        int enabledCount = 0;
        int disabledCount = 0;

        foreach (var mod in scannedMods)
        {
            if (!stagedStates.TryGetValue(mod.Key, out bool target)) continue;
            if (target == mod.Enabled) continue;

            ModToggleService.SetEnabled(gameRoot, mod, target, deployMode);
            if (target) enabledCount++;
            else disabledCount++;
        }

        if (presetToUpdate != null)
        {
            UpdateFromMods(presetToUpdate, scannedMods, m =>
                stagedStates.TryGetValue(m.Key, out bool target) ? target : m.Enabled);
        }

        return new PresetDeployResult
        {
            Success = true,
            EnabledCount = enabledCount,
            DisabledCount = disabledCount,
            Message = enabledCount == 0 && disabledCount == 0
                ? "当前目录状态已与所选预设一致，无需改动文件。"
                : $"部署完成：启用 {enabledCount} 项，停用 {disabledCount} 项。"
        };
    }
}
