using System;
using System.Collections.Generic;
using EnhancedTools.Rewrite;
using HarmonyLib;

namespace EnhancedTools.Patches;

// Inactive recipes keep their registered slots. Visibility and crafting eligibility
// are separate from INT, which also stores the player's learned crafting progress.
[HarmonyPatch]
internal static class RecipeActivationPatch
{
    private static bool multiplayerInstalled;

    private static bool Enabled(Recipe recipe) => recipe == null || FixedRecipeCatalog.IsEnabled(recipe);

    [HarmonyPatch(typeof(Recipe), "get_visible"), HarmonyPostfix]
    private static void Visible(Recipe __instance, ref bool __result)
    {
        if (__result && !Enabled(__instance)) __result = false;
    }

    [HarmonyPatch(typeof(Recipes), nameof(Recipes.RandomRecipeIndex)), HarmonyPostfix]
    private static void RandomRecipe(ref int __result)
    {
        var recipes = Recipes.recipes;
        if (recipes == null || __result < 0 || __result >= recipes.Count || Enabled(recipes[__result])) return;
        int candidates = 0;
        foreach (var recipe in recipes) if (RandomCandidate(recipe)) candidates++;
        // Do not invent an invalid index if another mod removed every eligible
        // recipe. Normal game tables always contain eligible vanilla entries.
        if (candidates == 0) return;
        int selected = UnityEngine.Random.Range(0, candidates);
        for (int i = 0; i < recipes.Count; i++)
            if (RandomCandidate(recipes[i]) && selected-- == 0) { __result = i; return; }
    }

    private static bool RandomCandidate(Recipe recipe) => recipe?.result != null &&
        recipe.result.id != "mercscarf" && Enabled(recipe);

    [HarmonyPatch(typeof(Recipe), nameof(Recipe.GetItemsForRecipe)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Ingredients(Recipe __instance, ref List<Item> __result, bool __runOriginal)
    {
        if (Enabled(__instance)) return __runOriginal;
        __result = null;
        return false;
    }

    [HarmonyPatch(typeof(Recipe), nameof(Recipe.GetItemsForRecipeThorough)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool ThoroughIngredients(Recipe __instance, ref List<Item> __result, bool __runOriginal)
    {
        if (Enabled(__instance)) return __runOriginal;
        // A previously selected/pinned recipe can still reach the details panel.
        // That panel indexes one entry per ingredient, including missing items.
        __result = new List<Item>(new Item[__instance.items?.Count ?? 0]);
        return false;
    }

    [HarmonyPatch(typeof(Recipe), nameof(Recipe.TryMake)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Make(Recipe __instance) => Enabled(__instance);

    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.TryCraft)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool LocalCraft(PlayerCamera __instance) => SelectedRecipeEnabled(__instance);

    private static bool SelectedRecipeEnabled(PlayerCamera camera)
    {
        if (camera == null || Recipes.recipes == null) return true;
        int index = camera.selectedRecipe;
        return index < 0 || index >= Recipes.recipes.Count || Enabled(Recipes.recipes[index]);
    }

    // Together bypasses Recipe.TryMake. Its server matcher runs before lifting or
    // consuming ingredients, so returning null preserves its normal denial receipt.
    internal static bool InstallMultiplayer(Harmony harmony)
    {
        if (multiplayerInstalled) return true;
        var matcherType = AccessTools.TypeByName("Together.PlayerCamera_TryCraft_MultiplayerPatch");
        if (matcherType == null) return false;
        if (harmony == null) throw new ArgumentNullException(nameof(harmony));
        var matcher = AccessTools.Method(matcherType, "CheckIfTheseItemsAreEnoughForTheRecipe",
            new[] { typeof(Recipe), typeof(List<Item>) });
        var commitType = AccessTools.TypeByName("Together.CraftCommit");
        var click = commitType == null ? null : AccessTools.Method(commitType, "TryClick", new[] { typeof(PlayerCamera) });
        if (matcher == null || !matcher.IsStatic || matcher.ReturnType != typeof(List<Item>) ||
            click == null || !click.IsStatic || click.ReturnType != typeof(void))
            throw new MissingMethodException("Together recipe activation guards are incompatible with this build.");

        var serverGuard = AccessTools.Method(typeof(RecipeActivationPatch), nameof(ServerIngredients));
        var clickGuard = AccessTools.Method(typeof(RecipeActivationPatch), nameof(MultiplayerClick));
        try
        {
            harmony.Patch(matcher, prefix: new HarmonyMethod(serverGuard) { priority = Priority.First });
            // HarmonyX still invokes Together's TryCraft prefix when our native
            // prefix has rejected a click. Guard the delegated method as well.
            harmony.Patch(click, prefix: new HarmonyMethod(clickGuard) { priority = Priority.First });
            multiplayerInstalled = true;
            return true;
        }
        catch
        {
            harmony.Unpatch(matcher, serverGuard);
            harmony.Unpatch(click, clickGuard);
            throw;
        }
    }

    private static bool MultiplayerClick(PlayerCamera __0) => SelectedRecipeEnabled(__0);

    private static bool ServerIngredients(Recipe __0, ref List<Item> __result, bool __runOriginal)
    {
        if (Enabled(__0)) return __runOriginal;
        __result = null;
        return false;
    }
}
