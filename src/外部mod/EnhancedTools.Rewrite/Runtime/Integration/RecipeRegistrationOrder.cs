using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Registries;

namespace EnhancedTools.Rewrite;

// Native saves identify recipes by list position. A menu rebuild must not move the
// entire ET block behind other mods, including in CCL's source for the next setup.
internal sealed class RecipeRegistrationOrder
{
    private static readonly FieldInfo RegisteredField = typeof(RecipeRegistry).GetField("RegisteredRecipes",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
    private static bool warnedUnavailable;
    private readonly List<Recipe> registered;
    private readonly int registeredAnchor, liveAnchor;
    private readonly bool hadLiveList;

    private RecipeRegistrationOrder(List<Recipe> source)
    {
        registered = source;
        registeredAnchor = Anchor(source);
        hadLiveList = Recipes.recipes != null;
        liveAnchor = Anchor(Recipes.recipes);
    }

    internal static RecipeRegistrationOrder Capture()
    {
        // Reject before clearing anything if a future CCL build changes this API.
        // Restoring only the live list would reintroduce the bug on the next setup.
        var source = RegisteredField?.GetValue(null) as List<Recipe>;
        if (source == null)
        {
            if (!warnedUnavailable)
            {
                warnedUnavailable = true;
                Plugin.Logger.LogWarning("ET recipe mode switch unavailable: CCL registered recipe order could not be read. Existing recipes retained.");
            }
            throw new InvalidOperationException("CCL registered recipe list unavailable; ET mode was not changed.");
        }
        return new RecipeRegistrationOrder(source);
    }

    private static bool Owned(Recipe recipe) => recipe != null
        && RecipeRegistry.TryGetOwnerModGuid(recipe, out var owner)
        && string.Equals(owner, RecipeOverrides.Owner, StringComparison.OrdinalIgnoreCase);

    // Count only foreign entries before ET. Their relative order remains untouched,
    // even when optional component recipes change the size of the ET block.
    private static int Anchor(List<Recipe> list)
    {
        if (list == null) return -1;
        int before = 0;
        foreach (var recipe in list)
        {
            if (Owned(recipe)) return before;
            before++;
        }
        return -1;
    }

    internal void Restore()
    {
        Restore(registered, registeredAnchor);
        if (hadLiveList) Restore(Recipes.recipes, liveAnchor);
        if (Recipes.recipes != null)
            for (int i = 0; i < Recipes.recipes.Count; i++) Recipes.recipes[i].index = i;
    }

    private static void Restore(List<Recipe> list, int anchor)
    {
        if (list == null || anchor < 0) return;
        var owned = new List<Recipe>();
        foreach (var recipe in list) if (Owned(recipe)) owned.Add(recipe);
        list.RemoveAll(Owned);
        list.InsertRange(Math.Min(anchor, list.Count), owned);
    }
}
