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
}

[HarmonyPatch(typeof(Recipe), "TryMake")]
internal static class WaitForHostRecipeSettingsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Recipe __instance) => !HostRecipeAuthority.IsClient || HostRecipeAuthority.Confirmed ||
        !RecipeOverrides.ResultIds.Contains(__instance.result.id);
}
