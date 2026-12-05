using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CUCoreLib.Networking;
using EnhancedTools.Fixes;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Rewrite;

/// <summary>Transient host settings carried by CCL's existing authenticated host snapshot.</summary>
internal static class HostRecipeAuthority
{
    internal const string Module = "enhancedtools.recipe-rules.v1";
    internal const string Revision = "20261204-fixed-recipe-slots-v1";
    private static PropertyInfo transportProperty;
    private static object transport;
    private static bool restorePending, confirmed;
    private static readonly ConditionalWeakTable<JObject, Stamp> snapshots = new ConditionalWeakTable<JObject, Stamp>();
    private sealed class Stamp { internal object Transport; }
    internal static bool IsClient => MultiplayerBridge.IsRunning && MultiplayerBridge.IsClient && !MultiplayerBridge.IsServer;
    internal static bool ControlsRecipes => IsClient || restorePending;
    internal static bool Confirmed => IsClient && confirmed;
    internal static string Problem { get; private set; }

    internal static void Install()
    {
        var netType = AccessTools.TypeByName("Together.Net");
        transportProperty = netType == null ? null : AccessTools.Property(netType, "Transport");
        // CCL captures host settings and recipes in the same snapshot. No extra per-frame network messages.
        MultiplayerSyncRegistry.RegisterModule(Module, Capture);
    }

    internal static JObject Capture() => new JObject
    {
        ["revision"] = Revision, ["override"] = RecipeOverrides.Applied, ["deep"] = RecipeOverrides.DeepRequested, ["recipeInt"] = RecipeIntCompatibility.Capture()
    };

    internal static void Tick()
    {
        if (IsClient)
        {
            object current = transportProperty?.GetValue(null);
            if (!ReferenceEquals(current, transport)) { transport = current; confirmed = false; Problem = null; }
            restorePending = true;
            return;
        }
        transport = null;
        confirmed = false;
        Problem = null;
        // Leave world teardown alone. Restore local recipes before starting the next game.
        if (restorePending && RecipeMenuControl.CanEdit)
        {
            RecipeMenuControl.Rebuild(FixSettings.DdenOverride.Value, FixSettings.DeepRecipeOptimization.Value);
            restorePending = false;
        }
    }

    internal static bool BeforeSnapshot(JObject snapshot)
    {
        if (!IsClient || snapshot == null) return true;
        Tick();
        object current = transportProperty?.GetValue(null);
        if (current == null) { Problem = "waiting"; return true; }
        if (snapshots.TryGetValue(snapshot, out var stamp))
        {
            if (!ReferenceEquals(stamp.Transport, current)) return false;
        }
        else snapshots.Add(snapshot, new Stamp { Transport = current });
        var modules = snapshot["modules"] as JObject ?? snapshot;
        var settings = modules[Module] as JObject;
        if (!TryRead(settings, out bool enabled, out bool deep))
        {
            confirmed = false;
            Problem = "incompatible";
            return true;
        }
        // Apply BEFORE CCL imports recipes and their host index map. Do not write local ConfigEntry values.
        if (!confirmed || RecipeOverrides.Applied != enabled || RecipeOverrides.DeepRequested != deep)
        {
            RecipeMenuControl.Rebuild(enabled, deep);
            Plugin.Logger.LogInfo($"ET host recipe settings applied: override={enabled}, deep={deep}; local configuration retained.");
        }
        confirmed = true;
        Problem = null;
        return true;
    }

    internal static bool TryRead(JObject settings, out bool enabled, out bool deep)
    {
        enabled = deep = false;
        if (settings == null || settings["revision"]?.Type != JTokenType.String || settings.Value<string>("revision") != Revision ||
            settings["override"]?.Type != JTokenType.Boolean || settings["deep"]?.Type != JTokenType.Boolean) return false;
        enabled = settings.Value<bool>("override");
        deep = settings.Value<bool>("deep");
        return true;
    }

    internal static string Status(bool english)
    {
        if (!IsClient) return null;
        if (!confirmed) return english
            ? (Problem == "incompatible" ? "Host recipe protocol unavailable/incompatible; ET crafting locked. Local preferences retained." : "Waiting for host recipe settings; ET crafting locked. Local preferences retained.")
            : (Problem == "incompatible" ? "主机未提供兼容配方设置；ET制作已锁定，本机偏好保留。" : "正在等待主机配方设置；ET制作已锁定，本机偏好保留。");
        return english ? $"Host controlled: Override={RecipeOverrides.Applied}, Deep={RecipeOverrides.DeepApplied}. Local preferences retained."
            : $"主机权威：覆写={(RecipeOverrides.Applied ? "开" : "关")}，深度优化={(RecipeOverrides.DeepApplied ? "开" : "关")}；此处保留本机偏好。";
    }
}
