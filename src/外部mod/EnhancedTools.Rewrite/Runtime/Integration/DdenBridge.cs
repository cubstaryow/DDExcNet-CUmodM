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
    public static string DdenSummary => HostRecipeAuthority.Status(string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)) ?? DdenLocalize(
        FixSettings.DdenOverride != null && (FixSettings.DdenOverride.Value != RecipeOverrides.Applied ||
            FixSettings.DeepRecipeOptimization.Value != RecipeOverrides.DeepRequested)
            ? "正在应用主界面配方设置"
            : RecipeOverrides.DeepApplied ? "常驻修复；深度配方优化已启用" : RecipeOverrides.Applied ? "常驻修复；DDEN覆写已启用" : "常驻修复；DDEN覆写已关闭", language);
    public static string DdenUnavailable(ConfigEntryBase entry)
    {
        if (entry == null) return null;
        if (HostRecipeAuthority.IsClient) return HostRecipeAuthority.Status(string.Equals(language, "en", StringComparison.OrdinalIgnoreCase));
        if (!RecipeMenuControl.CanEdit) return DdenLocalize("仅可在未联机的主界面修改", language);
        return entry == FixSettings.DeepRecipeOptimization && !FixSettings.DdenOverride.Value ? DdenLocalize("请先开启 DDEN覆写", language) : null;
    }
    public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry) => entry == null ? null :
        new Dictionary<string, string> { ["needsRestart"] = "false", ["experimental"] = "true",
            ["experimentalNote"] = "联机采用主机设置；退出后恢复本机偏好" };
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
        ["需要开启 DDEN覆写。逐条调整组件用量，保留特色材料，并提供跳过重复升级的额外路线。仅主界面可切换；联机采用主机设置，不改写本机配置。"] = "Requires DDEN Override. Uses individually balanced component quantities, keeps signature ingredients and adds routes past repetitive upgrade tiers. Main menu only; multiplayer follows the host without rewriting local configuration.",
        ["仅可在未联机的主界面修改"] = "Change this setting only in the main menu while disconnected",
        ["用结构、缝制、电气和精密组件归并零散材料，保留装备前置、液体和工具要求。会调整材料配比；仅主界面可切换；联机采用主机设置，不改写本机配置。"] = "Groups loose materials into structural, sewing, electrical and precision kits. Keeps equipment prerequisites, liquids and tools. Changes material ratios. Switch only from the main menu; multiplayer follows the host without rewriting local configuration.",
        ["正在应用主界面配方设置"] = "Applying main-menu recipe settings",
        ["常驻修复；DDEN覆写已启用"] = "Built-in fixes; DDEN Override enabled",
        ["常驻修复；DDEN覆写已关闭"] = "Built-in fixes; DDEN Override disabled",
        ["联机采用主机设置；退出后恢复本机偏好"] = "Host settings apply during multiplayer; local preferences return after leaving"
    };
}
