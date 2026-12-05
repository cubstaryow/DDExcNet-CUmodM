using System.Reflection;
using CUCoreLib.Networking;
using EnhancedTools.Rewrite;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Patches;

[HarmonyPatch]
internal static class HostRecipeSnapshotPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(MultiplayerSyncRegistry), "ApplySnapshotInternal", new[] { typeof(JObject) });
    [HarmonyPrefix]
    private static bool Prefix(JObject __0) => HostRecipeAuthority.BeforeSnapshot(__0);
    [HarmonyPostfix]
    private static void Postfix(JObject __0, bool __runOriginal)
    {
        if (!__runOriginal || !HostRecipeAuthority.Confirmed || __0 == null) return;
        var modules = __0["modules"] as JObject ?? __0;
        RecipeIntCompatibility.Apply(modules[HostRecipeAuthority.Module]?["recipeInt"] as JObject);
    }
}

[HarmonyPatch(typeof(Recipe), "TryMake")]
internal static class WaitForHostRecipeSettingsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Recipe __instance) => !HostRecipeAuthority.IsClient || HostRecipeAuthority.Confirmed ||
        !RecipeOverrides.ResultIds.Contains(__instance.result.id);
}

[HarmonyPatch(typeof(SaveSystem), "TryLoadGame")]
[HarmonyAfter("net.cucorelib", "CasualtiesMP")]
internal static class RestoreRecipeIntAfterLoadPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        int count = RecipeIntCompatibility.Repair();
        if (count > 0) Plugin.Logger.LogWarning($"ET restored {count} recipe INT values above their definitions after loading; lower values and crafting history retained.");
    }
}
