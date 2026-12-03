using CUCoreLib.Registries;
using EnhancedTools;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;

internal static class RoundtripChecks
{
    private static Action<bool, string> Check;
    private static bool IsEt(Recipe recipe) => RecipeRegistry.TryGetOwnerModGuid(recipe, out var owner) && owner == RecipeOverrides.Owner;
    private static Recipe[] Et() => Recipes.recipes.Where(IsEt).ToArray();
    private static string Identity(Recipe recipe) => RecipeIntCompatibility.Key(recipe);
    private static Recipe Foreign(string id, int intelligence) => new Recipe
    {
        result = new RecipeResult { id = id, amount = 1, resultCondition = 1 },
        items = new List<RecipeItem> { new RecipeItem(0) { specific = true, specificId = "nails" } },
        INT = intelligence
    };
    private static void Boot(bool enabled, bool deep)
    {
        RecipeRegistry.Reset();
        // Native recipes precede CCL registration and are not in RegisteredRecipes.
        Recipes.recipes.Add(Foreign("vanilla-a", 3));
        Recipes.recipes.Add(Foreign("vanilla-b", 7));
        RecipeOverrides.Initialize(enabled, deep);
        CustomRecipes.RegisterCustomRecipes();
        RecipeOverrides.RegisterKitRecipes();
        // The real log loads ETR before LoongNova. Its balanced/arsenal catalog contains a long INT=18 block.
        using (RecipeRegistry.BeginOwnerRegistration("com.dden.loongnova"))
            for (int i = 0; i < 30; i++) RecipeRegistry.Register(Foreign("ln-" + i, 18));
        using (RecipeRegistry.BeginOwnerRegistration("foreign.mod")) RecipeRegistry.Register(Foreign("foreign-tail", 6));
        Reindex();
    }
    private static void Reindex()
    {
        for (int i = 0; i < Recipes.recipes.Count; i++) Recipes.recipes[i].index = i;
    }
    private static void LegacyRebuild(bool enabled, bool deep)
    {
        RecipeRegistry.ClearOwnerEntries(RecipeOverrides.Owner, null);
        RecipeOverrides.Initialize(enabled, deep);
        CustomRecipes.RegisterCustomRecipes();
        RecipeOverrides.RegisterKitRecipes();
        Reindex();
    }
    // Exercise the documented native on-disk shape and position-based restore, not a blanket INT assignment.
    private static JArray SavePositions() => new JArray(Recipes.recipes.Select(r => new JObject
        { ["Item1"] = r.hasMadeBefore, ["Item2"] = r.INT }));
    private static void LoadPositions(JArray rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            Recipes.recipes[i].hasMadeBefore = rows[i].Value<bool>("Item1");
            Recipes.recipes[i].INT = rows[i].Value<int>("Item2");
        }
    }
    private static Dictionary<string, (int Level, bool Made)> Progress() => Et().ToDictionary(Identity, r => (r.INT, r.hasMadeBefore));
    private static void ExpectProgress(Dictionary<string, (int Level, bool Made)> expected, string context)
    {
        foreach (var recipe in Et())
        {
            Check(expected.TryGetValue(Identity(recipe), out var value), context + ": unknown recipe");
            Check(recipe.INT == value.Level && recipe.hasMadeBefore == value.Made, context + ": progress mismatch for " + recipe.result.id);
        }
    }
    internal static void Run(Action<bool, string> check)
    {
        Check = check;
        Boot(false, false);
        LegacyRebuild(true, true);
        var legacySaved = SavePositions();
        Boot(true, true);
        Check(Et().All(r => r.INT < 18), "ET definitions unexpectedly already 18");
        LoadPositions(legacySaved);
        int wrong18 = Et().Count(r => r.INT == 18);
        Check(wrong18 == 30, "Legacy startup/rebuild/save/restart sequence did not reproduce the foreign 18 block");
        Console.WriteLine($"REPRO old registration sequence: {wrong18} ETR recipes read INT=18 from foreign recipe positions");

        foreach (var mode in new[] { (false, false), (true, false), (true, true) })
        {
            Boot(false, false);
            var outsiders = Recipes.recipes.Where(r => !IsEt(r)).ToArray();
            var registeredOutsiders = RecipeRegistry.RegisteredRecipes.Where(r => !IsEt(r)).ToArray();
            RecipeMenuControl.Rebuild(mode.Item1, mode.Item2);
            Check(Recipes.recipes.Where(r => !IsEt(r)).SequenceEqual(outsiders), "Mode switch changed foreign live order or objects");
            Check(RecipeRegistry.RegisteredRecipes.Where(r => !IsEt(r)).SequenceEqual(registeredOutsiders), "Mode switch changed foreign registry order or objects");
            Check(Recipes.recipes.Select((r, i) => r.index == i).All(x => x), "Mode switch left invalid live indices");
            var liveOrder = Recipes.recipes.Select(Identity).ToArray();
            var registeredOrder = RecipeRegistry.RegisteredRecipes.Select(Identity).ToArray();
            var learned = Et().First(r => r.INT > 1);
            learned.INT--; learned.hasMadeBefore = true;
            var expected = Progress();
            for (int cycle = 0; cycle < 2; cycle++)
            {
                var rows = SavePositions();
                var named = RecipeProgressState.Capture();
                Boot(mode.Item1, mode.Item2);
                Check(Recipes.recipes.Select(Identity).SequenceEqual(liveOrder), "Restart changed live identities after mode switch");
                Check(RecipeRegistry.RegisteredRecipes.Select(Identity).SequenceEqual(registeredOrder), "Restart changed registry identities after mode switch");
                LoadPositions(rows);
                ExpectProgress(expected, "Positional roundtrip " + cycle);
                RecipeProgressState.Restore(named);
                ExpectProgress(expected, "Identity roundtrip " + cycle);
            }

            // Mode matching alone cannot protect against changed registration order of other mods.
            var identityPayload = RecipeProgressState.Capture();
            var positions = SavePositions();
            Recipes.recipes.Reverse(); Reindex();
            LoadPositions(positions);
            var foreignBefore = Recipes.recipes.Where(r => !IsEt(r)).ToDictionary(r => r, r => (r.INT, r.hasMadeBefore));
            RecipeProgressState.Restore(identityPayload);
            ExpectProgress(expected, "Identity restore after reversed table");
            Check(foreignBefore.All(p => p.Key.INT == p.Value.INT && p.Key.hasMadeBefore == p.Value.hasMadeBefore), "ET identity restore changed foreign recipes");
            var beforeMissing = Progress();
            RecipeProgressState.Restore(null);
            ExpectProgress(beforeMissing, "Missing legacy payload invented a match");

            // Malformed or out-of-range state must not partially overwrite a recipe's history.
            var target = Et().First(r => r.INT > 0);
            var key = Identity(target);
            foreach (JToken invalidInt in new JToken[] { new JValue(-1), new JValue(999), new JValue("1"), new JObject() })
            {
                var bad = (JObject)identityPayload.DeepClone();
                bad["entries"][key]["int"] = invalidInt;
                bad["entries"][key]["made"] = !target.hasMadeBefore;
                int level = target.INT; bool made = target.hasMadeBefore;
                RecipeProgressState.Restore(bad);
                Check(target.INT == level && target.hasMadeBefore == made, "Invalid INT changed one recipe partially");
            }
            var unknownVersion = (JObject)identityPayload.DeepClone(); unknownVersion["schema"] = 2;
            Check(RecipeProgressState.Restore(unknownVersion) == 0, "Unknown schema restored progress");
        }

        Boot(true, true);
        foreach (var recipe in Et()) { recipe.INT = Math.Max(0, recipe.INT - 1); recipe.hasMadeBefore = true; }
        var deepState = RecipeProgressState.Capture();
        var byIdentity = Progress();
        RecipeMenuControl.Rebuild(false, false);
        var plainDefaults = Progress();
        RecipeProgressState.Restore(deepState);
        foreach (var recipe in Et())
        {
            string key = Identity(recipe);
            var expected = byIdentity.TryGetValue(key, out var shared) ? shared : plainDefaults[key];
            Check(recipe.INT == expected.Level && recipe.hasMadeBefore == expected.Made,
                "Different recipe modes crossed progress by result ID instead of full content");
        }

        // A startup menu can rebuild before Recipes.SetUpRecipes creates the live list.
        Boot(true, true);
        var expectedRegistered = RecipeRegistry.RegisteredRecipes.Select(Identity).ToArray();
        Boot(false, false);
        RecipeRegistry.All = null;
        RecipeMenuControl.Rebuild(true, true);
        Check(RecipeRegistry.RegisteredRecipes.Select(Identity).SequenceEqual(expectedRegistered), "Deferred setup changed registry order");
        RecipeRegistry.All = new List<Recipe> { Foreign("vanilla-a", 3), Foreign("vanilla-b", 7) };
        RecipeRegistry.All.AddRange(RecipeRegistry.RegisteredRecipes); Reindex();
        var deferredLive = Recipes.recipes.Select(Identity).ToArray();
        Boot(true, true);
        Check(Recipes.recipes.Select(Identity).SequenceEqual(deferredLive), "Deferred native injection differs from fresh boot");

        // Failure after ClearOwnerEntries but before the first new registration must retain the old anchor.
        Boot(true, true);
        var beforeFailedLive = Recipes.recipes.Select(Identity).ToArray();
        var beforeFailedRegistry = RecipeRegistry.RegisteredRecipes.Select(Identity).ToArray();
        var beforeFailedForeign = Recipes.recipes.Where(r => !IsEt(r)).ToArray();
        RecipeRegistry.FailNextRegistration = true;
        bool failed = false;
        try { RecipeMenuControl.Rebuild(false, false); }
        catch (InvalidOperationException) { failed = true; }
        Check(failed && RecipeOverrides.DeepApplied, "Registration failure did not restore the previous recipe mode");
        Check(Recipes.recipes.Select(Identity).SequenceEqual(beforeFailedLive), "Rollback shifted the original live recipe anchor");
        Check(RecipeRegistry.RegisteredRecipes.Select(Identity).SequenceEqual(beforeFailedRegistry), "Rollback shifted the original CCL recipe anchor");
        Check(Recipes.recipes.Where(r => !IsEt(r)).SequenceEqual(beforeFailedForeign), "Rollback replaced or reordered foreign recipes");
        Check(Recipes.recipes.Select((r, i) => r.index == i).All(x => x), "Rollback left stale numerical indices");

        // A changed CCL API must refuse a rebuild before deleting any active recipes.
        var retainedLive = Recipes.recipes.ToArray();
        var retainedRegistry = RecipeRegistry.RegisteredRecipes;
        RecipeRegistry.RegisteredRecipes = null;
        bool refused = false;
        try { RecipeMenuControl.Rebuild(false, false); }
        catch (InvalidOperationException) { refused = true; }
        finally { RecipeRegistry.RegisteredRecipes = retainedRegistry; }
        Check(refused && RecipeOverrides.DeepApplied && Recipes.recipes.SequenceEqual(retainedLive), "Missing CCL list destroyed active recipes");
        Console.WriteLine("PASS three recipe modes; two save/restart cycles each; live and registry order; learned INT/history; identity restore after reorder; foreign isolation; absent-payload behavior");
        Console.WriteLine("PASS malformed progress; mode identity isolation; deferred native setup; unavailable CCL registry leaves active recipes intact");
        Console.WriteLine("PASS first-registration failure rolls back mode, counts, both recipe anchors and live indices without touching foreign recipes");
    }
}
