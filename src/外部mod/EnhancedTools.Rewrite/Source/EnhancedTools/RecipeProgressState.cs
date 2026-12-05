using Newtonsoft.Json.Linq;

namespace EnhancedTools;

// Native savedRecipeData has positions only. Persist our progress by recipe content,
// including separate upgrade/direct routes, so changed mod registration order cannot alias it.
internal static class RecipeProgressState
{
    internal static JObject Capture()
    {
        RecipeIntCompatibility.Repair();
        var entries = new JObject();
        if (Recipes.recipes != null)
            foreach (var recipe in Recipes.recipes)
                if (RecipeIntCompatibility.TryGetLimit(recipe, out _))
                    entries[RecipeIntCompatibility.Key(recipe)] = new JObject
                    {
                        ["int"] = recipe.INT, ["made"] = recipe.hasMadeBefore
                    };
        return new JObject { ["schema"] = 1, ["override"] = RecipeOverrides.Applied,
            ["deep"] = RecipeOverrides.DeepRequested, ["entries"] = entries };
    }

    internal static int Restore(JToken payload)
    {
        if (!(payload is JObject root) || root["schema"]?.Type != JTokenType.Integer
            || root["schema"].ToString() != "1" || !(root["entries"] is JObject entries)
            || entries.Count > 512 || Recipes.recipes == null) return 0;
        int restored = 0;
        foreach (var recipe in Recipes.recipes)
        {
            if (!RecipeIntCompatibility.TryGetLimit(recipe, out int limit)) continue;
            var row = entries[RecipeIntCompatibility.Key(recipe)];
            if (!(row is JObject) || row["int"]?.Type != JTokenType.Integer
                || row["made"]?.Type != JTokenType.Boolean) continue;
            if (!long.TryParse(row["int"].ToString(), out long value) || value < 0 || value > limit) continue;
            recipe.INT = (int)value;
            recipe.hasMadeBefore = row.Value<bool>("made");
            restored++;
        }
        return restored;
    }
}
