using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using HarmonyLib;

namespace DDEN.LoongNova
{
    // Resolve the legacy name before CCL creates a template. The resulting item's ID,
    // prefab name and next save all use the canonical ID, without replacing the item
    // or interfering with restored condition, contents, wear slots or custom data.
    [HarmonyPatch]
    internal static class JiahaoItemAlias
    {
        internal const string LegacyId = "dden.loongnova.jiahao-outfit";
        internal const string CanonicalId = "dden.loongnova.magic-beeper";

        internal static string Resolve(string id)
        {
            if (id == null) return null;
            // Match CCL's optional $ spawn suffix, but leave every other ID untouched.
            string candidate = id.Trim();
            int suffix = candidate.IndexOf('$');
            if (suffix > 0) candidate = candidate.Substring(0, suffix);
            return string.Equals(candidate, LegacyId, StringComparison.OrdinalIgnoreCase) ? CanonicalId : id;
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CustomInstantiate), nameof(CustomInstantiate.ResolvePrefab));
            yield return AccessTools.Method(typeof(CustomInstantiate), nameof(CustomInstantiate.ResolveSavedResource));
            yield return AccessTools.Method(typeof(CustomInstantiate), nameof(CustomInstantiate.GetOrCreateTemplate));
            // MP checks metadata before resolving the prefab; redirect that lookup too.
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(ItemRegistry)))
            {
                if (method.Name != "TryGetCustomInfo" && method.Name != "TryGetItemInfo" && method.Name != "TryGetIcon") continue;
                var parameters = method.GetParameters();
                if (parameters.Length == 2 && parameters[0].ParameterType == typeof(string)) yield return method;
            }
        }

        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Redirect(ref string __0) => __0 = Resolve(__0);
    }
}
