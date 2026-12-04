using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

// Owned minimal fixtures: the installed game/MP assemblies are inspected as
// metadata only. No Unity objects or third-party game methods are executed.
public sealed class Item { }
public sealed class RecipeItem { }
public sealed class RecipeResult { public string id = "fixture"; }
public sealed class Recipe
{
    public bool NativeVisible = true, hasMadeBefore;
    public int INT = 8, index;
    public RecipeResult result = new RecipeResult();
    public List<RecipeItem> items = new List<RecipeItem> { new RecipeItem(), new RecipeItem(), new RecipeItem() };
    public int MatchCalls, ThoroughCalls, MakeCalls, Spent, Produced;
    public bool visible { [MethodImpl(MethodImplOptions.NoInlining)] get => NativeVisible; }
    [MethodImpl(MethodImplOptions.NoInlining)] public List<Item> GetItemsForRecipe()
    { MatchCalls++; return new List<Item> { new Item(), new Item(), new Item() }; }
    [MethodImpl(MethodImplOptions.NoInlining)] public List<Item> GetItemsForRecipeThorough()
    { ThoroughCalls++; return new List<Item> { new Item(), new Item(), new Item() }; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void TryMake()
    {
        MakeCalls++;
        if (GetItemsForRecipe() == null) return;
        Spent += 3; Produced++;
    }
    public void ResetCounters() { MatchCalls = ThoroughCalls = MakeCalls = Spent = Produced = 0; }
}
public static class Recipes
{
    public static List<Recipe> recipes = new List<Recipe>();
    public static int NativeDraw;
    [MethodImpl(MethodImplOptions.NoInlining)] public static int RandomRecipeIndex() => NativeDraw;
}
namespace UnityEngine
{
    public static class Random
    {
        public static int Calls;
        public static int Range(int min, int max) { Calls++; return min + (Calls - 1) % (max - min); }
    }
}
public sealed class PlayerCamera
{
    public int selectedRecipe, NativeClicks;
    [MethodImpl(MethodImplOptions.NoInlining)] public void TryCraft()
    {
        NativeClicks++;
        if (Recipes.recipes != null && selectedRecipe >= 0 && selectedRecipe < Recipes.recipes.Count)
            Recipes.recipes[selectedRecipe].TryMake();
    }
}
namespace EnhancedTools.Rewrite
{
    internal static class FixedRecipeCatalog
    {
        internal static readonly HashSet<Recipe> Disabled = new HashSet<Recipe>();
        internal static bool IsEnabled(Recipe recipe) => !Disabled.Contains(recipe);
    }
}
namespace Together
{
    public static class PlayerCamera_TryCraft_MultiplayerPatch
    {
        public static int MatcherCalls;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static List<Item> CheckIfTheseItemsAreEnoughForTheRecipe(Recipe recipe, List<Item> items)
        { MatcherCalls++; return items; }
    }
    public static class CraftCommit
    {
        public static int Clicks, Spent, Produced, Rejected;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void TryClick(PlayerCamera camera)
        { Clicks++; SimulateServer(Recipes.recipes[camera.selectedRecipe]); }
        [MethodImpl(MethodImplOptions.NoInlining)] public static void SimulateServer(Recipe recipe)
        {
            var items = new List<Item> { new Item(), new Item(), new Item() };
            if (PlayerCamera_TryCraft_MultiplayerPatch.CheckIfTheseItemsAreEnoughForTheRecipe(recipe, items) == null)
            { Rejected++; return; }
            Spent += items.Count; Produced++;
        }
        public static void Reset() { Clicks = Spent = Produced = Rejected = 0; PlayerCamera_TryCraft_MultiplayerPatch.MatcherCalls = 0; }
    }
}
[HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.TryCraft))]
internal static class SimulatedMultiplayerRedirect
{
    internal static bool Connected;
    internal static int PrefixCalls;
    [HarmonyPrefix]
    private static bool Prefix(PlayerCamera __instance)
    {
        PrefixCalls++;
        if (!Connected) return true;
        Together.CraftCommit.TryClick(__instance);
        return false;
    }
}
[HarmonyPatch]
internal static class SimulatedIngredientCache
{
    internal static bool Enabled;
    internal static int CacheWrites;
    [HarmonyPatch(typeof(Recipe), nameof(Recipe.GetItemsForRecipe)), HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static bool Match(ref List<Item> __result, bool __runOriginal)
    {
        if (!__runOriginal || !Enabled) return __runOriginal;
        CacheWrites++;
        __result = new List<Item> { new Item(), new Item(), new Item() };
        return false;
    }
    [HarmonyPatch(typeof(Recipe), nameof(Recipe.GetItemsForRecipeThorough)), HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static bool Thorough(ref List<Item> __result, bool __runOriginal) => Match(ref __result, __runOriginal);
}
