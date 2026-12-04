using CUCoreLib.Networking;
using CUCoreLib.Registries;
using EnhancedTools;
using EnhancedTools.Fixes;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;
using UnityEngine.SceneManagement;

internal static class SavedRecipeModeChecks
{
    private static JObject World(bool enabled, bool deep) => new JObject { ["world"] = new JObject {
        [SavedRecipeMode.Key] = new JObject { ["version"] = 1, ["payload"] = new JObject {
            ["schema"] = 1, ["override"] = enabled, ["deep"] = deep, ["catalog"] = HostRecipeAuthority.Revision } } } };
    private static JObject Body(bool enabled, bool deep) => new JObject { ["body"] = new JObject {
        [RecipeProgressSaveProvider.Key] = new JObject { ["version"] = 1,
            ["payload"] = new JObject { ["schema"] = 1, ["override"] = enabled, ["deep"] = deep } } } };
    internal static void Run(Action<bool, string> check)
    {
        MultiplayerBridge.IsRunning = MultiplayerBridge.IsClient = MultiplayerBridge.IsServer = false;
        MultiplayerAuthority.IsRunning = false; WorldGeneration.world = null; SceneManager.Current.name = "PreGen";
        HostRecipeAuthority.Tick(); SavedRecipeMode.ResetForTests(); FixedRecipeCatalog.ResetForTests(); RecipeRegistry.Reset();
        FixSettings.DdenOverride.Value = false; FixSettings.DeepRecipeOptimization.Value = false;
        FixedRecipeCatalog.Initialize(false);
        var table = Recipes.recipes.ToArray();
        var keys = table.Select(RecipeRegistry.BuildRecipeKey).ToArray();

        SavedRecipeMode.BeginLoad();
        SavedRecipeMode.ObservePrepared("Shared", World(true, true));
        check(RecipeOverrides.DeepApplied && SavedRecipeMode.ControlsRecipes, "Saved world mode not applied during load");
        RecipeMenuControl.Tick();
        check(RecipeOverrides.DeepApplied && !FixSettings.DdenOverride.Value && !FixSettings.DeepRecipeOptimization.Value,
            "Menu tick overwrote saved mode or local preference during restore");
        SavedRecipeMode.EndLoad(true); RecipeMenuControl.Tick();
        check(SavedRecipeMode.ControlsRecipes && RecipeOverrides.DeepApplied, "PreGen post-load frame released saved mode too early");
        check(SavedRecipeMode.Status(true).Contains("Save controls") && SavedRecipeMode.Status(false).Contains("存档"), "Saved-mode status missing");
        WorldGeneration.world = new WorldGeneration { worldExists = true }; SceneManager.Current.name = "SampleScene";
        FixSettings.DdenOverride.Value = true; FixSettings.DeepRecipeOptimization.Value = false;
        RecipeMenuControl.Tick();
        check(RecipeOverrides.DeepApplied && FixSettings.DdenOverride.Value && !FixSettings.DeepRecipeOptimization.Value,
            "Running saved mode rewrote next-run settings");
        var capture = SavedRecipeMode.Capture();
        check(capture.Value<bool>("override") && capture.Value<bool>("deep"), "Saving recorded menu preference instead of active run mode");

        // A late join is a character restore, never a replacement for the world's choice.
        SavedRecipeMode.BeginLoad(true, true);
        SavedRecipeMode.ObservePrepared("Player", Body(false, false));
        SavedRecipeMode.ObservePrepared("Shared", World(false, false));
        SavedRecipeMode.EndLoad(true);
        check(RecipeOverrides.DeepApplied, "Late player load replaced world recipe mode");

        // Failed QoL slot reads roll back both selected mode and the existing latch.
        SavedRecipeMode.BeginLoad(); SavedRecipeMode.ObservePrepared("Shared", World(false, false));
        check(!RecipeOverrides.Applied, "Candidate mode was not observed");
        SavedRecipeMode.EndLoad(false);
        check(SavedRecipeMode.ControlsRecipes && RecipeOverrides.DeepApplied, "Failed restore failed to roll back saved mode");

        // Nested MP loads choose shared metadata over the first player fallback.
        SavedRecipeMode.BeginLoad();
        SavedRecipeMode.ObservePrepared("Player", Body(true, true));
        SavedRecipeMode.BeginLoad();
        SavedRecipeMode.ObservePrepared("Player", Body(false, false)); SavedRecipeMode.EndLoad(false);
        check(RecipeOverrides.DeepApplied, "Later same-priority character replaced first legacy fallback");
        SavedRecipeMode.ObservePrepared("Shared", Body(false, false));
        check(!RecipeOverrides.Applied, "Shared legacy mode did not override player fallback");
        SavedRecipeMode.ObservePrepared("Shared", World(true, false));
        SavedRecipeMode.ObservePrepared("Shared", World(false, false));
        SavedRecipeMode.EndLoad(true);
        check(RecipeOverrides.Applied && !RecipeOverrides.DeepApplied && SavedRecipeMode.ControlsRecipes,
            "World priority or first-valid-world handling failed");
        check(FixSettings.DdenOverride.Value && !FixSettings.DeepRecipeOptimization.Value, "Nested restore wrote cfg");

        // A second slot's opposite mode must take effect without moving physical positions.
        SavedRecipeMode.BeginLoad(); SavedRecipeMode.ObservePrepared("NotActive", World(false, false)); SavedRecipeMode.EndLoad(true);
        RecipeMenuControl.Tick();
        check(!RecipeOverrides.Applied && FixSettings.DdenOverride.Value, "Second slot inherited prior slot/menu mode");
        WorldGeneration.world = null; SceneManager.Current.name = "PreGen"; RecipeMenuControl.Tick();
        check(!SavedRecipeMode.ControlsRecipes && RecipeOverrides.Applied && !RecipeOverrides.DeepApplied,
            "Return to menu did not recover next-new-run preference");
        check(SavedRecipeMode.Status(true) == null && SavedRecipeMode.Status(false) == null,
            "Inactive saved-mode status masks the normal DDEN summary");
        SavedRecipeMode.BeginLoad(false); SavedRecipeMode.ObservePrepared("Shared", World(false, true)); SavedRecipeMode.EndLoad(true);
        check(!SavedRecipeMode.ControlsRecipes && RecipeOverrides.Applied && !RecipeOverrides.DeepApplied,
            "New run inherited previous save mode");

        // A catalog revision is diagnostic; a compatible mode schema survives mod updates.
        SavedRecipeMode.BeginLoad();
        var bad = World(false, false); bad["world"][SavedRecipeMode.Key]["payload"]["catalog"] = "unknown";
        SavedRecipeMode.ObservePrepared("Shared", bad);
        SavedRecipeMode.EndLoad(true);
        check(!RecipeOverrides.Applied && SavedRecipeMode.ControlsRecipes && FixSettings.DdenOverride.Value,
            "New catalog revision overrode a compatible saved recipe mode");
        SavedRecipeMode.ResetForTests();
        FixedRecipeCatalog.Switch(true, false);

        // An unknown schema cannot be interpreted as valid saved settings.
        SavedRecipeMode.BeginLoad();
        bad = World(false, false); bad["world"][SavedRecipeMode.Key]["payload"]["schema"] = 99;
        SavedRecipeMode.ObservePrepared("Shared", bad);
        SavedRecipeMode.ObservePrepared("Item", World(false, false));
        SavedRecipeMode.EndLoad(true);
        check(RecipeOverrides.Applied && !RecipeOverrides.DeepApplied && SavedRecipeMode.ControlsRecipes,
            "Missing legacy mode did not choose current preference once");
        SavedRecipeMode.ResetForTests();
        MultiplayerBridge.IsRunning = MultiplayerBridge.IsClient = true;
        SavedRecipeMode.BeginLoad(); SavedRecipeMode.ObservePrepared("Shared", World(false, false)); SavedRecipeMode.EndLoad(true);
        check(!SavedRecipeMode.ControlsRecipes && RecipeOverrides.Applied, "Client local save mode overrode host settings");
        MultiplayerBridge.IsRunning = MultiplayerBridge.IsClient = false;
        check(Recipes.recipes.SequenceEqual(table) && Recipes.recipes.Select(RecipeRegistry.BuildRecipeKey).SequenceEqual(keys),
            "Saved mode changes rebuilt or mutated the fixed recipe table");
        SavedRecipeMode.ResetForTests();
        Console.WriteLine("PASS saved world mode priority, cfg preservation, PreGen handoff, nested/failed/QoL loads, late join isolation, new-run preference and immutable catalog");
    }
}
