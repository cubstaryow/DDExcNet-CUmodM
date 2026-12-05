using CUCoreLib.Registries;
using CUCoreLib.Saving;
using EnhancedTools.Fixes;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Rewrite;

// Mode belongs to the run. ConfigEntry values remain the preference for the next
// new run; recursive MP character loads must never replace the world's choice.
internal static class SavedRecipeMode
{
    internal const string Key = "com.a4kk.enhancedtools.recipe-mode.v1";
    private static int depth, priority;
    private static bool requested, playerOnly, locked, leftMenu;
    private static bool previousLocked, previousLeftMenu, previousOverride, previousDeep;
    private static bool selectedOverride, selectedDeep;

    internal static bool ControlsRecipes => !HostRecipeAuthority.IsClient &&
        (locked || depth > 0 && requested && !playerOnly);

    internal static void InstallProvider() => SaveRegistry.RegisterWorldProvider(Key, new Provider());

    internal static JObject Capture() => new JObject
    {
        ["schema"] = 1, ["override"] = RecipeOverrides.Applied, ["deep"] = RecipeOverrides.DeepRequested,
        ["catalog"] = HostRecipeAuthority.Revision
    };

    internal static void BeginLoad(bool loadRequested = true, bool characterOnly = false)
    {
        if (depth++ > 0) return;
        requested = loadRequested && !HostRecipeAuthority.IsClient;
        playerOnly = characterOnly;
        priority = 0;
        previousLocked = locked;
        previousLeftMenu = leftMenu;
        previousOverride = RecipeOverrides.Applied;
        previousDeep = RecipeOverrides.DeepRequested;
    }

    // payload is the CCL root, already read from the exact file chosen by QoL/MP.
    internal static void ObservePrepared(string scope, JObject payload)
    {
        if (!CanChoose || payload == null) return;
        bool worldScope = scope == "Shared" || scope == "NotActive";
        if (!worldScope && scope != "Player") return;
        if (worldScope && TryWorld(ProviderPayload(payload, "world", Key, 1, 1), out bool enabled, out bool deep))
        {
            Choose(enabled, deep, 3);
            return;
        }
        // A copied host body payload is a useful legacy root fallback. Individual
        // player payloads are considered only until the first valid choice.
        var body = ProviderPayload(payload, "body", RecipeProgressSaveProvider.Key, 1, 2);
        if (TryLegacy(body, out enabled, out deep)) Choose(enabled, deep, worldScope ? 2 : 1);
    }

    internal static void EndLoad(bool loaded)
    {
        if (depth <= 0 || --depth > 0) return;
        if (!requested || playerOnly || HostRecipeAuthority.IsClient) return;
        if (!loaded)
        {
            if (FixedRecipeCatalog.Initialized) FixedRecipeCatalog.Switch(previousOverride, previousDeep);
            locked = previousLocked; leftMenu = previousLeftMenu;
            selectedOverride = previousOverride; selectedDeep = previousDeep;
            return;
        }
        if (priority == 0)
        {
            selectedOverride = FixSettings.DdenOverride?.Value ?? previousOverride;
            selectedDeep = FixSettings.DeepRecipeOptimization?.Value ?? previousDeep;
            if (FixedRecipeCatalog.Initialized) FixedRecipeCatalog.Switch(selectedOverride, selectedDeep);
            Plugin.Logger?.LogWarning("ET saved recipe mode: this save has no readable mode metadata. The current new-run preference was selected once; the historical mode cannot be inferred automatically. Future saves will record this choice.");
        }
        locked = true;
        leftMenu = !RecipeMenuControl.CanEdit;
    }

    private static bool CanChoose => depth > 0 && requested && !playerOnly && !HostRecipeAuthority.IsClient;

    private static void Choose(bool enabled, bool deep, int sourcePriority)
    {
        if (!CanChoose || sourcePriority <= priority || !FixedRecipeCatalog.Initialized) return;
        FixedRecipeCatalog.Switch(enabled, deep);
        selectedOverride = enabled; selectedDeep = deep; priority = sourcePriority;
    }

    private static JObject ProviderPayload(JObject root, string section, string key, int minVersion, int maxVersion)
    {
        var providers = root?[section] as JObject;
        var wrapper = providers?[key] as JObject;
        if (wrapper?["version"]?.Type != JTokenType.Integer
            || !int.TryParse(wrapper["version"].ToString(), out int version) || version < minVersion || version > maxVersion)
            return null;
        return wrapper["payload"] as JObject;
    }

    private static bool TryWorld(JObject payload, out bool enabled, out bool deep)
    {
        enabled = deep = false;
        return payload?["schema"]?.Type == JTokenType.Integer && payload["schema"].ToString() == "1"
            && ReadBooleans(payload, out enabled, out deep);
    }

    private static bool TryLegacy(JObject payload, out bool enabled, out bool deep)
    {
        enabled = deep = false;
        return payload?["schema"]?.Type == JTokenType.Integer &&
            (payload["schema"].ToString() == "1" || payload["schema"].ToString() == "2")
            && ReadBooleans(payload, out enabled, out deep);
    }

    private static bool ReadBooleans(JObject payload, out bool enabled, out bool deep)
    {
        enabled = deep = false;
        if (payload?["override"]?.Type != JTokenType.Boolean || payload["deep"]?.Type != JTokenType.Boolean) return false;
        enabled = payload.Value<bool>("override"); deep = payload.Value<bool>("deep");
        return true;
    }

    internal static void Tick()
    {
        if (depth > 0 || !locked || HostRecipeAuthority.IsClient) return;
        // The first post-load frame can still use the PreGen scene. Wait until
        // the run has left that menu before accepting a subsequent menu return.
        if (!RecipeMenuControl.CanEdit) { leftMenu = true; return; }
        if (!leftMenu) return;
        locked = false; priority = 0; leftMenu = false;
        if (FixedRecipeCatalog.Initialized) FixedRecipeCatalog.Switch(
            FixSettings.DdenOverride?.Value ?? false, FixSettings.DeepRecipeOptimization?.Value ?? false);
    }

    internal static string Status(bool english)
    {
        if (!ControlsRecipes) return null;
        if (depth > 0) return english ? "Loading recipe settings from save" : "正在读取存档配方设置";
        string mode = !selectedOverride ? (english ? "Original" : "原始") : selectedDeep
            ? (english ? "Deep optimization" : "深度优化") : (english ? "DDEN override" : "DDEN覆写");
        return english ? "Save controls recipes: " + mode + ". Settings apply to new runs."
            : "配方由存档控制：" + mode + "；设置仅影响新存档。";
    }

    internal static void ResetForTests()
    {
        depth = priority = 0;
        requested = playerOnly = locked = leftMenu = false;
        previousLocked = previousLeftMenu = previousOverride = previousDeep = selectedOverride = selectedDeep = false;
    }

    private sealed class Provider : IWorldSaveProvider
    {
        public int GetVersion() => 1;
        public JToken Capture(WorldSaveContext context) => HostRecipeAuthority.IsClient ? null : SavedRecipeMode.Capture();
        public void Restore(WorldSaveContext world, JToken payload, int version, SaveRestoreContext context)
        {
            // Usually already applied by PrepareRestore; retain this as a bounded
            // fallback for CCL's normal world provider dispatch.
            if (version == 1 && payload is JObject data && TryWorld(data, out bool enabled, out bool deep))
                Choose(enabled, deep, 3);
        }
    }
}
