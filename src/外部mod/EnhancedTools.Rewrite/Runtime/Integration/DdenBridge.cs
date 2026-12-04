using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EnhancedTools.Fixes;

namespace EnhancedTools.Rewrite;

/// <summary>Optional DDEN configuration convention; no DDEN assembly dependency.</summary>
public static class DdenBridge
{
    private static string language = "zh-CN";
    public static ConfigFile DdenConfig => Plugin.Instance?.Config;
    public static string DdenTitle => Plugin.ModName;
    public static void DdenSetLanguage(string value) => language = value;
    public static string DdenSummary => HostRecipeAuthority.Status(string.Equals(language, "en", StringComparison.OrdinalIgnoreCase))
        ?? SavedRecipeMode.Status(string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)) ?? DdenLocalize(
        FixSettings.DdenOverride != null && (FixSettings.DdenOverride.Value != RecipeOverrides.Applied ||
            FixSettings.DeepRecipeOptimization.Value != RecipeOverrides.DeepRequested)
            ? "正在应用主界面配方设置"
            : RecipeOverrides.DeepApplied ? "常驻修复；深度配方优化已启用" : RecipeOverrides.Applied ? "常驻修复；DDEN覆写已启用" : "常驻修复；DDEN覆写已关闭", language);
    public static string DdenUnavailable(ConfigEntryBase entry)
    {
        if (entry == null) return null;
        if (HostRecipeAuthority.IsClient) return HostRecipeAuthority.Status(string.Equals(language, "en", StringComparison.OrdinalIgnoreCase));
        if (SavedRecipeMode.ControlsRecipes) return DdenLocalize("本局使用存档配置；更换配方模式需要新建存档", language);
        if (!RecipeMenuControl.CanEdit) return DdenLocalize("仅可在未联机的主界面修改", language);
        return entry == FixSettings.DeepRecipeOptimization && !FixSettings.DdenOverride.Value ? DdenLocalize("请先开启 DDEN覆写", language) : null;
    }
    public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry) => entry == null ? null :
        new Dictionary<string, string> { ["needsRestart"] = "false", ["experimental"] = "true",
            ["experimentalNote"] = "仅新存档生效；读档以存档配置为准，切换需要新建存档" };
    public static string DdenLocalize(string original, string targetLanguage)
    {
        if (original == null || !string.Equals(targetLanguage, "en", StringComparison.OrdinalIgnoreCase)) return original;
        return English.TryGetValue(original, out string translated) ? translated : original;
    }
    private static readonly Dictionary<string, string> English = new Dictionary<string, string>
    {
        ["DDEN覆写"] = "DDEN Override",
        ["DDEN深度配方优化"] = "DDEN Deep Recipe Optimization",
        ["请先开启 DDEN覆写"] = "Enable DDEN Override first",
        ["常驻修复；深度配方优化已启用"] = "Built-in fixes; deep recipe optimization enabled",
        ["仅新建存档生效，不支持修改已有存档的配方模式；切换后需要新建存档。需要开启 DDEN覆写，调整组件用量并增加跨级路线。设置随存档保存，读档以存档配置为准；联机以主机本局配置为准，不改写本机偏好。"] = "New saves only. Changing an existing save's recipe mode is unsupported; start a new save to switch. Requires DDEN Override and adds balanced components and shortcut routes. The mode is stored in the save and takes priority on load. Multiplayer follows the host's run settings without rewriting local preferences.",
        ["仅可在未联机的主界面修改"] = "Change this setting only in the main menu while disconnected",
        ["仅新建存档生效，不支持修改已有存档的配方模式；切换后需要新建存档。用通用组件归并零散材料。设置随存档保存，读档以存档配置为准；联机以主机本局配置为准，不改写本机偏好。"] = "New saves only. Changing an existing save's recipe mode is unsupported; start a new save to switch. Groups loose materials into common components. The mode is stored in the save and takes priority on load. Multiplayer follows the host's run settings without rewriting local preferences.",
        ["本局使用存档配置；更换配方模式需要新建存档"] = "This run uses its saved recipe settings. Start a new save to change modes.",
        ["仅新存档生效；读档以存档配置为准，切换需要新建存档"] = "New saves only. Saved settings take priority on load; start a new save to change modes.",
        ["正在应用主界面配方设置"] = "Applying main-menu recipe settings",
        ["常驻修复；DDEN覆写已启用"] = "Built-in fixes; DDEN Override enabled",
        ["常驻修复；DDEN覆写已关闭"] = "Built-in fixes; DDEN Override disabled",
        ["联机采用主机设置；退出后恢复本机偏好"] = "Host settings apply during multiplayer; local preferences return after leaving"
    };
}
