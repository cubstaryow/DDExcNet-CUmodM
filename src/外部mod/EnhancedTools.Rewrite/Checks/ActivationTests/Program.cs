using System;
using System.IO;
using System.Linq;
using EnhancedTools.Patches;
using EnhancedTools.Rewrite;
using HarmonyLib;
using Mono.Cecil;

internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }

    private static void Signature(AssemblyDefinition assembly, string typeName, string methodName,
        bool isStatic, string returnType, params string[] arguments)
    {
        var type = assembly.MainModule.GetType(typeName);
        Check(type != null, "Missing target type: " + typeName);
        Check(type.Methods.Any(m => m.Name == methodName && m.IsStatic == isStatic &&
            m.ReturnType.FullName == returnType && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(arguments)),
            "Incompatible target: " + typeName + "." + methodName);
    }

    private static void CheckInstalledSignatures(string gameDirectory)
    {
        // Cecil reads metadata without loading Assembly-CSharp, Unity or Together.
        const string itemList = "System.Collections.Generic.List`1<Item>";
        using (var game = AssemblyDefinition.ReadAssembly(Path.Combine(gameDirectory, "CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll")))
        {
            Signature(game, "Recipe", "get_visible", false, "System.Boolean");
            Signature(game, "Recipe", "GetItemsForRecipe", false, itemList);
            Signature(game, "Recipe", "GetItemsForRecipeThorough", false, itemList);
            Signature(game, "Recipe", "TryMake", false, "System.Void");
            Signature(game, "PlayerCamera", "TryCraft", false, "System.Void");
            Signature(game, "Recipes", "RandomRecipeIndex", true, "System.Int32");
        }
        using (var mp = AssemblyDefinition.ReadAssembly(Path.Combine(gameDirectory, "BepInEx/plugins/Together/CasualtiesMP.dll")))
        {
            Signature(mp, "Together.PlayerCamera_TryCraft_MultiplayerPatch", "CheckIfTheseItemsAreEnoughForTheRecipe",
                true, itemList, "Recipe", itemList);
            Signature(mp, "Together.CraftCommit", "TryClick", true, "System.Void", "PlayerCamera");
            Console.WriteLine("Installed MP metadata checked: " + mp.Name.Version);
        }
        Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Assembly-CSharp" || a.GetName().Name == "CasualtiesMP"),
            "Game assemblies must not execute in this fixture");
    }

    private static void CheckNativeGuards(Recipe inactive, Recipe active, Recipe foreign)
    {
        Check(!inactive.visible, "Inactive recipe remained visible");
        Check(active.visible && foreign.visible, "Active/foreign recipe was hidden");
        active.NativeVisible = false;
        Check(!active.visible, "Guard revealed a recipe hidden by native conditions");
        active.NativeVisible = true;
        Check(inactive.GetItemsForRecipe() == null && inactive.MatchCalls == 0, "Inactive recipe matched materials");
        var details = inactive.GetItemsForRecipeThorough();
        Check(details.Count == inactive.items.Count && details.All(item => item == null) && inactive.ThoroughCalls == 0,
            "Inactive details must retain one empty entry per ingredient");
        inactive.TryMake();
        Check(inactive.MakeCalls == 0 && inactive.Spent == 0 && inactive.Produced == 0, "Inactive native craft consumed or spawned");
        foreach (var recipe in new[] { active, foreign })
        {
            Check(recipe.GetItemsForRecipe().Count == 3, "Allowed recipe matcher was blocked");
            Check(recipe.GetItemsForRecipeThorough().All(item => item != null), "Allowed details were altered");
            recipe.TryMake();
            Check(recipe.MakeCalls == 1 && recipe.Spent == 3 && recipe.Produced == 1, "Allowed native craft did not complete once");
        }
        SimulatedIngredientCache.Enabled = true;
        SimulatedIngredientCache.CacheWrites = 0;
        Check(inactive.GetItemsForRecipe() == null, "Late item-pool prefix resurrected inactive ingredients");
        Check(inactive.GetItemsForRecipeThorough().All(item => item == null), "Late item-pool prefix overwrote inactive details");
        Check(SimulatedIngredientCache.CacheWrites == 0, "Inactive recipe should not enter later cache matching");
        Check(active.GetItemsForRecipe() != null && SimulatedIngredientCache.CacheWrites == 1, "Active cache cooperation failed");
        SimulatedIngredientCache.Enabled = false;

        var camera = new PlayerCamera { selectedRecipe = 0 };
        camera.TryCraft();
        Check(camera.NativeClicks == 0 && inactive.Produced == 0, "Inactive selected recipe reached native TryCraft");
        camera.selectedRecipe = 1;
        camera.TryCraft();
        Check(camera.NativeClicks == 1 && active.Produced == 2, "Active selected recipe did not craft");
    }

    private static void CheckMultiplayerGuards(Recipe inactive, Recipe active, Recipe foreign)
    {
        SimulatedMultiplayerRedirect.Connected = true;
        SimulatedMultiplayerRedirect.PrefixCalls = 0;
        Together.CraftCommit.Reset();
        var camera = new PlayerCamera { selectedRecipe = 0 };
        camera.TryCraft();
        Check(SimulatedMultiplayerRedirect.PrefixCalls == 1, "Fixture must exercise HarmonyX executing the later MP prefix");
        Check(camera.NativeClicks == 0 && Together.CraftCommit.Clicks == 0 && Together.CraftCommit.Spent == 0,
            "MP redirect bypassed the inactive local click guard");

        // Simulate a direct/stale client request reaching the authoritative server.
        Together.CraftCommit.SimulateServer(inactive);
        Check(Together.CraftCommit.Rejected == 1 && Together.CraftCommit.Spent == 0 && Together.CraftCommit.Produced == 0,
            "Server did not reject inactive recipe before spending");
        Check(Together.PlayerCamera_TryCraft_MultiplayerPatch.MatcherCalls == 0, "Inactive server matcher ran its original body");
        for (int i = 1; i <= 2; i++)
        {
            camera.selectedRecipe = i;
            camera.TryCraft();
            Check(Together.CraftCommit.Clicks == i && Together.CraftCommit.Spent == i * 3 && Together.CraftCommit.Produced == i,
                "Active/foreign MP click did not commit exactly once");
        }
        Together.CraftCommit.SimulateServer(active);
        Together.CraftCommit.SimulateServer(foreign);
        Check(Together.CraftCommit.Spent == 12 && Together.CraftCommit.Produced == 4,
            "Active/foreign server requests were altered");
        Check(Together.PlayerCamera_TryCraft_MultiplayerPatch.MatcherCalls == 4, "Allowed server matcher count mismatch");
        SimulatedMultiplayerRedirect.Connected = false;
    }

    private static void CheckRandomGuards(Recipe inactive, Recipe active, Recipe foreign)
    {
        var originalTable = Recipes.recipes;
        var merc = new Recipe { result = new RecipeResult { id = "mercscarf" } };
        try
        {
            Recipes.recipes = new System.Collections.Generic.List<Recipe> { inactive, active, foreign, merc };
            UnityEngine.Random.Calls = 0;
            Recipes.NativeDraw = 0;
            Check(Recipes.RandomRecipeIndex() == 1, "Inactive random selection did not choose the first eligible candidate");
            Check(Recipes.RandomRecipeIndex() == 2, "Inactive random selection did not include foreign eligible recipes");
            for (int i = 0; i < 8; i++)
            {
                int selected = Recipes.RandomRecipeIndex();
                Check(selected == 1 || selected == 2, "Random replacement selected inactive recipe or mercscarf");
            }
            int calls = UnityEngine.Random.Calls;
            Recipes.NativeDraw = 1;
            Check(Recipes.RandomRecipeIndex() == 1 && UnityEngine.Random.Calls == calls,
                "Already active random result was changed or rerolled");
            Recipes.NativeDraw = 2;
            Check(Recipes.RandomRecipeIndex() == 2 && UnityEngine.Random.Calls == calls,
                "Foreign random result was changed or rerolled");
            Recipes.recipes = new System.Collections.Generic.List<Recipe> { inactive, merc };
            Recipes.NativeDraw = 0;
            Check(Recipes.RandomRecipeIndex() == 0 && UnityEngine.Random.Calls == calls,
                "Empty eligible pool must leave original index without an invalid RNG range");
            Recipes.NativeDraw = -1;
            Check(Recipes.RandomRecipeIndex() == -1, "Invalid upstream random index must not throw");
            Recipes.recipes = null;
            Check(Recipes.RandomRecipeIndex() == -1, "Unavailable recipe table must not throw");
        }
        finally { Recipes.recipes = originalTable; }
    }

    public static int Main(string[] args)
    {
        try
        {
            Check(args.Length == 1, "Expected game directory for metadata checks");
            CheckInstalledSignatures(args[0]);
            var guard = new Harmony("etr.activation.fixture.guard");
            var integration = new Harmony("etr.activation.fixture.integration");
            try
            {
                guard.CreateClassProcessor(typeof(RecipeActivationPatch)).Patch();
                Check(RecipeActivationPatch.InstallMultiplayer(guard), "MP guard was not installed");
                Check(RecipeActivationPatch.InstallMultiplayer(guard), "Repeated installation was not idempotent");
                integration.CreateClassProcessor(typeof(SimulatedMultiplayerRedirect)).Patch();
                integration.CreateClassProcessor(typeof(SimulatedIngredientCache)).Patch();
                var inactive = new Recipe { index = 0, INT = 7, hasMadeBefore = true };
                var active = new Recipe { index = 1, INT = 12 };
                var foreign = new Recipe { index = 2, INT = 18, hasMadeBefore = true };
                Recipes.recipes.AddRange(new[] { inactive, active, foreign });
                var slots = Recipes.recipes.ToArray();
                FixedRecipeCatalog.Disabled.Add(inactive);
                CheckNativeGuards(inactive, active, foreign);
                CheckMultiplayerGuards(inactive, active, foreign);
                CheckRandomGuards(inactive, active, foreign);
                FixedRecipeCatalog.Disabled.Remove(inactive);
                Check(inactive.visible, "Reactivate did not restore native visibility");
                inactive.TryMake();
                Check(inactive.Spent == 3 && inactive.Produced == 1, "Reactivate did not restore crafting");
                Check(Recipes.recipes.SequenceEqual(slots) && slots.Select((r, i) => r.index == i).All(v => v), "Guards changed recipe registration slots");
                Check(inactive.INT == 7 && inactive.hasMadeBefore && active.INT == 12 && foreign.INT == 18 && foreign.hasMadeBefore,
                    "Guards changed INT or learned history");
                Console.WriteLine("PASS " + checks + " recipe activation checks using " + typeof(Harmony).Assembly.FullName);
                return 0;
            }
            finally { integration.UnpatchSelf(); guard.UnpatchSelf(); }
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
