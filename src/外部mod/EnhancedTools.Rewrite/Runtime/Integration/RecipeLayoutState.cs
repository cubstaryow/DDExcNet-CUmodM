using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Rewrite;

// The native array and MP craftedBefore both contain positions, not recipe IDs.
// Annotate new saves with the actual table; map state only, never reorder the table.
internal static class RecipeLayoutState
{
    internal const string Key = "com.a4kk.enhancedtools.recipe-layout.v1";
    private const int MaximumRecipes = 32768;
    private static readonly ConditionalWeakTable<Recipe, Definition> definitions = new ConditionalWeakTable<Recipe, Definition>();
    private static readonly HashSet<string> warnings = new HashSet<string>(StringComparer.Ordinal);
    private sealed class Definition
    {
        internal string Identity;
        internal int Intelligence;
        internal bool Made;
    }

    internal static void RegisterProvider() => SaveRegistry.RegisterBodyProvider(Key, new Provider());

    // Reused CCL Recipe objects must retain their first definition, rather than the
    // learned values left behind by another character or a previous QoL slot.
    internal static void CaptureDefinitions()
    {
        if (Recipes.recipes == null) return;
        foreach (var recipe in Recipes.recipes)
            if (recipe != null) DefinitionFor(recipe);
    }

    private static Definition DefinitionFor(Recipe recipe)
    {
        string identity = Identity(recipe);
        if (definitions.TryGetValue(recipe, out var value) && value.Identity == identity) return value;
        definitions.Remove(recipe);
        value = new Definition { Identity = identity, Intelligence = recipe.INT, Made = recipe.hasMadeBefore };
        definitions.Add(recipe, value);
        return value;
    }

    // Exclude mutable progress (INT, made, known) and numerical index. Include
    // ingredient semantics so different routes to the same item do not alias.
    internal static string Identity(Recipe recipe)
    {
        if (recipe?.result == null || string.IsNullOrEmpty(recipe.result.id)) return null;
        string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        var ingredients = (recipe.items ?? new List<RecipeItem>()).Select(item => item == null ? "null" :
            new JArray(item.specific, item.specificId ?? "", item.isLiquid, item.destroyItem,
                Number(item.minimumCondition), item.noMaxCondition, item.ignoredId ?? "",
                item.quality?.id ?? "", Number(item.quality?.amount ?? 0f)).ToString(Formatting.None));
        var content = new JArray(recipe.result.id, recipe.isRepair, recipe.result.amount,
            recipe.result.isLiquid, Number(recipe.result.resultCondition), recipe.result.dontDrainResultLiquid,
            new JArray(ingredients)).ToString(Formatting.None);
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(content))).Replace("-", "");
    }

    internal static JObject CaptureManifest()
    {
        if (Recipes.recipes == null || Recipes.recipes.Count > MaximumRecipes) return null;
        CaptureDefinitions();
        return new JObject { ["schema"] = 1, ["order"] = new JArray(Recipes.recipes.Select(Identity)) };
    }

    private static bool TryOrder(JObject root, out string[] order)
    {
        order = null;
        var wrapper = BodyProvider(root, Key);
        var nativeData = root?["savedRecipeData"] as JObject;
        if (wrapper?["version"]?.Type != JTokenType.Integer || wrapper["version"].ToString() != "1"
            || !(wrapper["payload"] is JObject payload) || payload["schema"]?.Type != JTokenType.Integer
            || payload["schema"].ToString() != "1" || !(payload["order"] is JArray array)
            || array.Count > MaximumRecipes || !(nativeData?["saved"] is JArray rows)
            || rows.Count != array.Count) return false;
        var result = new string[array.Count];
        for (int i = 0; i < array.Count; i++)
        {
            if (array[i] == null || array[i].Type == JTokenType.Null) continue;
            if (array[i].Type != JTokenType.String) return false;
            string identity = array[i].Value<string>();
            if (identity.Length != 64 || identity.Any(c => !(c >= '0' && c <= '9') && !(c >= 'A' && c <= 'F'))) return false;
            result[i] = identity;
        }
        order = result;
        return true;
    }

    private static JObject BodyProvider(JObject root, string key)
    {
        var ccl = root?["CUCoreLib"] as JObject;
        var body = ccl?["body"] as JObject;
        return body?[key] as JObject;
    }

    private static Dictionary<string, int> UniqueIndices(IEnumerable<string> identities)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        int index = 0;
        foreach (string identity in identities)
        {
            if (identity != null) result[identity] = result.ContainsKey(identity) ? -1 : index;
            index++;
        }
        return result;
    }

    private static int[] Map(string[] savedOrder)
    {
        var oldIndices = UniqueIndices(savedOrder);
        var current = UniqueIndices((Recipes.recipes ?? new List<Recipe>()).Select(Identity));
        var result = new int[savedOrder.Length];
        for (int i = 0; i < result.Length; i++)
        {
            string key = savedOrder[i];
            result[i] = key != null && oldIndices[key] == i && current.TryGetValue(key, out int index) && index >= 0 ? index : -1;
        }
        return result;
    }

    // Called only instead of ToObject<SavedRecipeData> inside native TryLoadGame.
    // Using token.Root follows the file selected by QoL/MP without path guessing.
    internal static SavedRecipeData ReadProgress(JToken token)
    {
        int count = Recipes.recipes?.Count ?? 0;
        var output = new SavedRecipeData { saved = new (bool, int)[count] };
        for (int i = 0; i < count; i++)
        {
            var recipe = Recipes.recipes[i];
            if (recipe == null) continue;
            var baseline = DefinitionFor(recipe);
            output.saved[i] = (baseline.Made, baseline.Intelligence);
        }
        if (!(token?.Root is JObject root) || !TryOrder(root, out var order))
        {
            WarnOnce("legacy", "ET recipe layout: this save has no compatible recipe identity table. Positional recipe progress was not applied; recipe definitions were retained. Old learned INT/crafting history cannot be recovered automatically. Known ET identity data may still restore its own entries.");
            return output;
        }
        var rows = (token as JObject)?["saved"] as JArray;
        if (rows == null || rows.Count != order.Length) return output;
        int[] mapping = Map(order);
        int skipped = 0;
        for (int i = 0; i < mapping.Length; i++)
        {
            int target = mapping[i];
            var row = rows[i] as JObject;
            if (target < 0 || row?["Item1"]?.Type != JTokenType.Boolean
                || row["Item2"]?.Type != JTokenType.Integer
                || !int.TryParse(row["Item2"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level < 0)
            { skipped++; continue; }
            output.saved[target] = (row.Value<bool>("Item1"), level);
        }
        if (skipped > 0) WarnOnce("unmatched", "ET recipe layout: unmatched, duplicate or invalid saved recipe entries were skipped; matching entries were restored by identity.");
        return output;
    }

    // Called only instead of JObject.Parse(string) inside MP ReadCrafted. The
    // parsed object is private to that method; its source file stays untouched.
    internal static JObject ReadCrafted(string json)
    {
        var root = JObject.Parse(json);
        var mapped = new JArray();
        if (root["craftedBefore"] == null)
        {
            RestoreKnownLegacyCrafted(root, mapped);
            if (mapped.Count > 0) root["craftedBefore"] = mapped;
            return root;
        }
        if (root["craftedBefore"] is JArray crafted && crafted.Count <= MaximumRecipes && TryOrder(root, out var order))
        {
            int[] mapping = Map(order);
            var emitted = new HashSet<int>();
            foreach (var row in crafted)
                if (row?.Type == JTokenType.Integer
                    && int.TryParse(row.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                    && index >= 0 && index < mapping.Length && mapping[index] >= 0 && emitted.Add(mapping[index]))
                    mapped.Add(mapping[index]);
        }
        else
        {
            RestoreKnownLegacyCrafted(root, mapped);
            WarnOnce("legacy-crafted", "ET recipe layout: old or invalid MP crafting indices were not applied. Only uniquely matched ET identity records could be recovered; other recipe identities are unavailable.");
        }
        root["craftedBefore"] = mapped;
        return root;
    }

    private static void RestoreKnownLegacyCrafted(JObject root, JArray mapped)
    {
        var wrapper = BodyProvider(root, RecipeProgressSaveProvider.Key);
        if (wrapper?["version"]?.Type != JTokenType.Integer || wrapper["version"].ToString() != "1"
            || !(wrapper["payload"] is JObject payload) || payload["schema"]?.Type != JTokenType.Integer
            || payload["schema"].ToString() != "1" || !(payload["entries"] is JObject entries)
            || entries.Count > 512 || Recipes.recipes == null) return;
        var identities = Recipes.recipes.Select(recipe => RecipeIntCompatibility.TryGetLimit(recipe, out _)
            ? RecipeIntCompatibility.Key(recipe) : null).ToArray();
        var unique = UniqueIndices(identities);
        for (int i = 0; i < identities.Length; i++)
        {
            string identity = identities[i];
            if (identity == null || unique[identity] != i || !(entries[identity] is JObject row)
                || row["made"]?.Type != JTokenType.Boolean || !row.Value<bool>("made")
                || row["int"]?.Type != JTokenType.Integer
                || !int.TryParse(row["int"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level)
                || !RecipeIntCompatibility.TryGetLimit(Recipes.recipes[i], out int limit) || level < 0 || level > limit) continue;
            mapped.Add(i);
        }
    }

    private static void WarnOnce(string key, string text)
    {
        if (warnings.Add(key)) Plugin.Logger?.LogWarning(text);
    }

    private sealed class Provider : IBodySaveProvider
    {
        public int GetVersion() => 1;
        public JToken Capture(Body body) => body != null && !HostRecipeAuthority.IsClient ? CaptureManifest() : null;
        // Restoration is performed before native positional writes, not afterward.
        public void Restore(Body body, JToken payload, int version, SaveRestoreContext context) { }
    }
}
