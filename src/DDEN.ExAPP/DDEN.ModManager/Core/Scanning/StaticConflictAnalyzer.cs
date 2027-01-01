using System;
using System.Collections.Generic;
using System.Linq;

namespace DDEN.ModManager.Core;

public static class StaticConflictAnalyzer
{
    public static List<ConflictIssue> Analyze(List<ModEntry> allMods, bool hasShared)
    {
        var issues = new List<ConflictIssue>();
        if (allMods == null || allMods.Count == 0) return issues;

        foreach (var mod in allMods)
        {
            mod.ConflictSeverity = ConflictSeverity.None;
            mod.ConflictSummary = "";
        }

        var enabled = allMods.Where(m => m.Enabled).ToList();
        var enabledPlugins = enabled.Where(m => m.Kind == ModKind.Plugin).ToList();

        // Shared is an assembly reference, not a BepInPlugin. ModLoader is optional.
        var needsShared = enabledPlugins.Where(m => m.RequiresShared).ToList();
        if (!hasShared && needsShared.Count > 0)
            AddIssue(issues, needsShared, ConflictSeverity.Error, "MISSING_SHARED",
                "DDEN.Shared.dll 缺失或无法读取",
                "以下插件直接引用公共库：" + string.Join("、", needsShared.Select(m => m.Name)),
                "请将匹配的 DDEN.Shared.dll 恢复到 BepInEx/plugins 下。");

        var tracker = enabledPlugins.FirstOrDefault(m => m.Guid.Equals("com.dden.perf", StringComparison.OrdinalIgnoreCase));
        var oldReducer = enabledPlugins.FirstOrDefault(m => m.Guid.Equals("com.dden.morethreadonmp", StringComparison.OrdinalIgnoreCase));
        if (oldReducer != null && tracker != null)
            AddIssue(issues, new[] { oldReducer, tracker }, ConflictSeverity.Info, "LEGACY_REDUCER",
                "性能跟踪器已集成减速器", "旧组件会阻止新调度页接管。", "请停用旧版减速器并重启游戏。");
        if (tracker != null && !enabled.Any(PresetStore.IsProtectedModLoader))
            AddIssue(issues, new[] { tracker }, ConflictSeverity.Info, "OPTIONAL_MODLOADER",
                "性能跟踪器未检测到可选 ModLoader",
                "线程观察可独立使用。模组入口观察与调度需要启用 ModLoader。",
                "如需观察模组入口，请将 DDEN.ModLoader.dll 安装到 BepInEx/patchers 并重启游戏。");

        // 1. Duplicate GUID among enabled plugins
        foreach (var group in enabledPlugins.Where(m => !string.IsNullOrWhiteSpace(m.Guid))
            .GroupBy(m => m.Guid, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1))
        {
            var items = group.ToList();
            var redundant = items[^1];
            AddIssue(issues, items, ConflictSeverity.Error, "DUP_GUID",
                $"重复模组 GUID：{group.Key}",
                "同一 GUID 被加载多次：" + string.Join(" | ", items.Select(m => m.RelativePath)),
                "停用或删除其中多余副本，只保留一份最新版本。",
                "DISABLE_MOD", redundant.Key, $"停用多余副本 ({redundant.FileName})");
        }

        // 2. Duplicate DLL filename in multiple subdirectories
        foreach (var group in enabled.GroupBy(m => m.FileName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var items = group.ToList();
            var redundant = items[^1];
            AddIssue(issues, items, ConflictSeverity.Error, "DUP_DLL",
                $"同名 DLL 重复存在：{group.Key}",
                "多个目录存在同名程序集：" + string.Join(" | ", items.Select(m => m.RelativePath)),
                "保留正确子目录中的一份，停用或移除另一份。",
                "DISABLE_MOD", redundant.Key, $"停用多余副本 ({redundant.FileName})");
        }

        // 3. Hard & Soft dependencies
        var byGuid = enabledPlugins.Where(m => !string.IsNullOrWhiteSpace(m.Guid))
            .GroupBy(m => m.Guid, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var disabledByGuid = allMods.Where(m => !m.Enabled && !string.IsNullOrWhiteSpace(m.Guid))
            .GroupBy(m => m.Guid, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var mod in enabledPlugins)
        {
            foreach (var dep in mod.Dependencies)
            {
                if (byGuid.ContainsKey(dep.Guid)) continue;
                bool hasDisabled = disabledByGuid.TryGetValue(dep.Guid, out var disabledMod);
                if (!dep.IsSoft)
                {
                    AddIssue(issues, hasDisabled ? new[] { mod, disabledMod! } : new[] { mod },
                        ConflictSeverity.Error, "MISSING_DEP",
                        $"缺少前置依赖：{mod.Name} -> {dep.Guid}",
                        hasDisabled
                            ? $"依赖模组「{disabledMod!.Name}」当前处于停用状态，可能导致 {mod.Name} 无法初始化。"
                            : $"未检测到必需前置 {dep.Guid}，{mod.Name} 将无法正常加载。",
                        hasDisabled ? $"请在模组列表启用「{disabledMod!.Name}」。" : $"请安装前置模组 {dep.Guid}。",
                        hasDisabled ? "ENABLE_MOD" : "",
                        hasDisabled ? disabledMod!.Key : "",
                        hasDisabled ? $"一键启用「{disabledMod!.Name}」" : "");
                }
            }
        }

        // 4. Explicit [BepInIncompatibility]
        foreach (var mod in enabledPlugins)
        {
            foreach (string badGuid in mod.Incompatibilities)
            {
                if (byGuid.TryGetValue(badGuid, out var other))
                {
                    AddIssue(issues, new[] { mod, other }, ConflictSeverity.Error, "INCOMPATIBLE",
                        $"显式声明不兼容：{mod.Name} × {other.Name}",
                        $"{mod.Name} 声明与 {other.Name} ({badGuid}) 互斥。",
                        "请停用二者之一后再启动游戏。",
                        "DISABLE_MOD", other.Key, $"停用「{other.Name}」");
                }
            }
        }

        // 5. Legacy CUmod.*.dll alongside DDEN.*.dll
        var dden = enabled.Where(m => m.FileName.StartsWith("DDEN.", StringComparison.OrdinalIgnoreCase)).ToList();
        var legacy = enabled.Where(m => m.FileName.StartsWith("CUmod.", StringComparison.OrdinalIgnoreCase)).ToList();
        if (dden.Count > 0 && legacy.Count > 0)
        {
            var old = legacy[0];
            AddIssue(issues, dden.Take(1).Concat(legacy).ToList(), ConflictSeverity.Error, "LEGACY_CUMOD",
                "检测到旧版 CUmod.*.dll 残留",
                "新旧版本同时存在会重复挂载菜单和补丁：" + string.Join(", ", legacy.Select(m => m.FileName)),
                "停用或删除旧版 CUmod.*.dll 文件。",
                "DISABLE_MOD", old.Key, $"停用旧版 ({old.FileName})");
        }

        // 6. CU-specific: Together >= 5.5.8 + standalone CpuOptimizationAdv
        if (byGuid.TryGetValue("CasualtiesMP", out var together)
            && Version.TryParse(NormalizeVersion(together.Version), out var mpVer)
            && mpVer >= new Version(5, 5, 8)
            && byGuid.TryGetValue("com.local.cpuoptimizationadv", out var cpuAdv))
        {
            AddIssue(issues, new[] { together, cpuAdv }, ConflictSeverity.Warning, "DUP_CPUADV",
                "Together 5.5.8+ 已内置 CpuAdv，存在重复优化冲突",
                $"Together {together.Version} 已集成新版 CullWorld（CpuAdv），与独立版「{cpuAdv.Name}」同时启用会导致双倍裁剪扫描、联机争夺物体激活状态及额外 Instantiation 钩子开销。",
                "建议停用或移除独立版 CpuOptimizationAdv.dll，仅保留 Together 内置版。",
                "DISABLE_MOD", cpuAdv.Key, "停用独立版 CpuAdv");
        }

        // 7. Static Harmony target overlap among >= 2 enabled mods (informational collaboration reference; never paints mod cards yellow)
        var targetMap = new Dictionary<string, List<ModEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in enabled)
        {
            foreach (string target in mod.HarmonyTargets)
            {
                if (!targetMap.TryGetValue(target, out var list))
                    targetMap[target] = list = new List<ModEntry>();
                if (!list.Contains(mod)) list.Add(mod);
            }
        }

        foreach (var kv in targetMap.Where(kv => kv.Value.Count >= 2).OrderByDescending(kv => kv.Value.Count).ThenBy(kv => kv.Key))
        {
            AddIssue(issues, kv.Value, ConflictSeverity.Info, "HARMONY_OVERLAP",
                $"多个模组协作修改：{kv.Key}",
                $"{kv.Value.Count} 个已启用模组静态声明了对 `{kv.Key}` 的 Harmony 补丁：" + string.Join("、", kv.Value.Select(m => m.Name)),
                "仅多方修改同一方法提示；无报错时无需处理，排障时可结合运行期监控判断。");
        }

        return issues
            .OrderByDescending(i => i.Severity)
            .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddIssue(
        List<ConflictIssue> issues,
        IReadOnlyList<ModEntry> mods,
        ConflictSeverity severity,
        string code,
        string title,
        string detail,
        string suggestion,
        string actionType = "",
        string actionTargetKey = "",
        string actionLabel = "")
    {
        issues.Add(new ConflictIssue
        {
            Severity = severity,
            Code = code,
            Title = title,
            Detail = detail,
            Suggestion = suggestion,
            ActionType = actionType,
            ActionTargetKey = actionTargetKey,
            ActionLabel = actionLabel,
            InvolvedModKeys = mods.Select(m => m.Key).Distinct().ToList(),
            InvolvedModNames = mods.Select(m => m.Name).Distinct().ToList()
        });

        // Only Warning/Error mark individual mod cards; Info (e.g. HARMONY_OVERLAP) stays quiet on Page 1.
        if (severity >= ConflictSeverity.Warning)
        {
            foreach (var m in mods)
            {
                if (severity > m.ConflictSeverity)
                {
                    m.ConflictSeverity = severity;
                    m.ConflictSummary = title;
                }
            }
        }
    }

    private static string NormalizeVersion(string v)
    {
        int dash = v.IndexOf('-');
        return dash > 0 ? v[..dash] : v;
    }
}
