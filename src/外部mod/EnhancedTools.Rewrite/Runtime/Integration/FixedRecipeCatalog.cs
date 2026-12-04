using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Registries;

namespace EnhancedTools.Rewrite;

// Every mode has the same physical table. Definitions stay immutable because CCL
// indexes ownership, duplicate registration and network IDs by recipe content.
internal static class FixedRecipeCatalog
{
    private sealed class Entry
    {
        internal Recipe Recipe;
        internal int Modes;
    }

    private static readonly List<Entry> entries = new List<Entry>();
    private static readonly Dictionary<Recipe, Entry> byReference = new Dictionary<Recipe, Entry>();
    private static readonly Dictionary<string, Entry> byKey = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Entry> byMeaning = new Dictionary<string, Entry>(StringComparer.Ordinal);
    private static readonly Func<Recipe, string> ContentKey = FindContentKey();
    private static readonly int[] changedCounts = new int[3];
    private static int activeMode = 1;
    internal static bool Initialized { get; private set; }
    internal static int Count => entries.Count;

    private static Func<Recipe, string> FindContentKey()
    {
        var method = typeof(RecipeRegistry).GetMethod("BuildRecipeKey", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
            null, new[] { typeof(Recipe) }, null);
        if (method == null || method.ReturnType != typeof(string))
            throw new MissingMethodException("CCL recipe content identity API unavailable; fixed ET recipe catalog cannot be registered safely.");
        return (Func<Recipe, string>)method.CreateDelegate(typeof(Func<Recipe, string>));
    }

    internal static void Initialize(bool enabled, bool deep = false)
    {
        if (Initialized) { Switch(enabled, deep); return; }
        var modes = new[] { RecipeOverrides.CollectMode(false), RecipeOverrides.CollectMode(true), RecipeOverrides.CollectMode(true, true) };
        // Interleave alternatives at each original product position. Filtering the
        // table therefore replaces a row in the same visible product order.
        int primaryCount = modes[0].Count;
        for (int i = 0; i < primaryCount; i++)
            for (int mode = 0; mode < modes.Length; mode++)
            {
                Recipe recipe = modes[mode][i];
                if (recipe.result.id != modes[0][i].result.id || recipe.isRepair != modes[0][i].isRepair)
                    throw new InvalidOperationException("ET recipe modes disagree about primary product order.");
                Add(recipe, mode);
                if (ContentKey(recipe) != ContentKey(modes[0][i])) changedCounts[mode]++;
            }
        // Components and optional shortcuts are reserved even when both settings
        // are off. No later mode can move another mod's numerical recipe index.
        for (int mode = 0; mode < modes.Length; mode++)
            for (int i = primaryCount; i < modes[mode].Count; i++) Add(modes[mode][i], mode);

        RecipeIntCompatibility.Reset();
        using (RecipeRegistry.BeginOwnerRegistration(RecipeOverrides.Owner))
            foreach (var entry in entries)
            {
                RecipeIntCompatibility.Track(entry.Recipe);
                RecipeRegistry.Register(entry.Recipe);
            }
        Initialized = true;
        Switch(enabled, deep);
        Plugin.Logger.LogInfo($"ET fixed recipe catalog registered: {entries.Count} slots; mode switches only change availability.");
    }

    private static void Add(Recipe recipe, int mode)
    {
        string key = ContentKey(recipe);
        string meaning = RecipeIntCompatibility.Key(recipe);
        if (byKey.TryGetValue(key, out var entry) || byMeaning.TryGetValue(meaning, out entry))
        {
            // CCL cannot distinguish these fields. Refuse incompatible aliases
            // instead of silently sharing a level or repair/unlock condition.
            if (entry.Recipe.INT != recipe.INT || entry.Recipe.isRepair != recipe.isRepair ||
                entry.Recipe.specialKnown != recipe.specialKnown || entry.Recipe.category != recipe.category ||
                entry.Recipe.result.dontDrainResultLiquid != recipe.result.dontDrainResultLiquid)
                throw new InvalidOperationException("ET recipe variants share a CCL key with different requirements: " + recipe.result.id);
            entry.Modes |= 1 << mode;
            // Merely listing the same ingredients in another order is not a new
            // recipe or learning record. Use the first immutable definition in
            // both modes instead of creating ambiguous saved progress aliases.
            if (!byKey.ContainsKey(key)) byKey.Add(key, entry);
            return;
        }
        entry = new Entry { Recipe = recipe, Modes = 1 << mode };
        entries.Add(entry);
        byKey.Add(key, entry);
        byMeaning.Add(meaning, entry);
        byReference.Add(recipe, entry);
    }

    internal static void Switch(bool enabled, bool deep = false)
    {
        if (!Initialized) throw new InvalidOperationException("ET fixed recipe catalog is not initialized.");
        int mode = !enabled ? 0 : deep ? 2 : 1;
        activeMode = 1 << mode;
        RecipeOverrides.SetMode(enabled, deep, changedCounts[mode]);
    }

    internal static bool IsEnabled(Recipe recipe)
    {
        if (!Initialized || recipe?.result == null) return true;
        if (byReference.TryGetValue(recipe, out var entry)) return Allowed(entry);
        // CCL can reconstruct an equivalent object when applying host snapshots.
        return !byKey.TryGetValue(ContentKey(recipe), out entry) || Allowed(entry);
    }

    private static bool Allowed(Entry entry) => (entry.Modes & activeMode) != 0
        && (!HostRecipeAuthority.IsClient || HostRecipeAuthority.Confirmed);

    internal static void ResetForTests()
    {
        entries.Clear(); byReference.Clear(); byKey.Clear(); byMeaning.Clear();
        Array.Clear(changedCounts, 0, changedCounts.Length);
        Initialized = false; activeMode = 1;
    }
}
