using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace EnhancedTools;

// Only repair impossible upward INT changes on recipes owned by this build.
internal static class RecipeIntCompatibility
{
    private static readonly Dictionary<string, int> ceilings = new Dictionary<string, int>();
    internal static void Reset() => ceilings.Clear();
    private static string N(float value) => value.ToString("R", CultureInfo.InvariantCulture);
    internal static string Key(Recipe r) => r?.result == null ? null : new JArray(
        r.result.id, r.isRepair, r.result.amount, r.result.isLiquid, N(r.result.resultCondition),
        new JArray((r.items ?? new List<RecipeItem>()).Select(i => new JArray(
            i.specificId ?? "", i.isLiquid, i.destroyItem, N(i.minimumCondition), i.noMaxCondition,
            i.quality?.id ?? "", N(i.quality?.amount ?? 0f))).OrderBy(x => x.ToString(Newtonsoft.Json.Formatting.None), StringComparer.Ordinal))
    ).ToString(Newtonsoft.Json.Formatting.None);
    internal static void Track(Recipe recipe) => ceilings[Key(recipe)] = recipe.INT;
    internal static bool TryGetLimit(Recipe recipe, out int limit)
    {
        var key = Key(recipe);
        limit = 0;
        return key != null && ceilings.TryGetValue(key, out limit);
    }
    internal static int Repair()
    {
        int changed = 0;
        if (Recipes.recipes == null) return changed;
        foreach (var r in Recipes.recipes)
            if (r != null && Key(r) is string key && ceilings.TryGetValue(key, out int max) && r.INT > max)
            { r.INT = max; changed++; }
        return changed;
    }
    internal static JObject Capture()
    {
        Repair();
        var values = new JObject();
        if (Recipes.recipes != null)
            foreach (var r in Recipes.recipes)
                if (r != null && Key(r) is string key && ceilings.ContainsKey(key)) values[key] = r.INT;
        return values;
    }
    internal static void Apply(JObject values)
    {
        if (values == null || Recipes.recipes == null) return;
        foreach (var r in Recipes.recipes)
        {
            var key = Key(r);
            if (key == null || !ceilings.TryGetValue(key, out int max)) continue;
            var token = values[key];
            if (token?.Type != JTokenType.Integer) continue;
            long value = token.Value<long>();
            if (value >= 0 && value <= max) r.INT = (int)value;
        }
    }
}
