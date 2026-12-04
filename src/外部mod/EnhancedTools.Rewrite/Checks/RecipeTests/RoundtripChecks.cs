using CUCoreLib.Registries;
using EnhancedTools;
using EnhancedTools.Fixes;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;

internal static class RoundtripChecks
{
    private static Action<bool, string> Check;
    private static readonly (bool Enabled, bool Deep)[] Modes = { (false, false), (true, false), (true, true) };
    private static bool IsEt(Recipe r) => RecipeRegistry.TryGetOwnerModGuid(r, out var owner) && owner == RecipeOverrides.Owner;
    private static string Key(Recipe r) => RecipeRegistry.BuildRecipeKey(r);
    private static Recipe Foreign(string id, int level) => new Recipe {
        result = new RecipeResult { id = id, amount = 1, resultCondition = 1 },
        items = new List<RecipeItem> { new(0) { specific = true, specificId = "nails" } }, INT = level };
    private static void Reset()
    {
        CUCoreLib.Networking.MultiplayerBridge.IsRunning = CUCoreLib.Networking.MultiplayerBridge.IsClient = CUCoreLib.Networking.MultiplayerBridge.IsServer = false;
        MultiplayerAuthority.IsRunning = false; WorldGeneration.world = null;
        UnityEngine.SceneManagement.SceneManager.Current.name = "PreGen";
        HostRecipeAuthority.Tick(); SavedRecipeMode.ResetForTests(); FixedRecipeCatalog.ResetForTests(); RecipeRegistry.Reset();
    }
    private static void AddForeign()
    {
        using (RecipeRegistry.BeginOwnerRegistration("com.dden.loongnova"))
            for (int i = 0; i < 30; i++) RecipeRegistry.Register(Foreign("ln-" + i, i < 20 ? 18 : 10 + i));
        using (RecipeRegistry.BeginOwnerRegistration("foreign.mod")) RecipeRegistry.Register(Foreign("foreign-tail", 6));
    }
    private static void Boot(bool enabled, bool deep)
    {
        Reset(); Recipes.recipes.Add(Foreign("vanilla-a", 3)); Recipes.recipes.Add(Foreign("vanilla-b", 7));
        FixedRecipeCatalog.Initialize(enabled, deep);
        FixSettings.DdenOverride.Value = enabled; FixSettings.DeepRecipeOptimization.Value = deep;
        AddForeign(); Reindex();
    }
    private static void Reindex() { for (int i = 0; i < Recipes.recipes.Count; i++) Recipes.recipes[i].index = i; }
    // Native save shape intentionally has no identity map. A mode switch alone
    // must preserve every position, including inactive variants and foreign mods.
    private static JArray SavePositions() => new(Recipes.recipes.Select(r => new JObject { ["Item1"] = r.hasMadeBefore, ["Item2"] = r.INT }));
    private static void LoadPositions(JArray rows)
    {
        for (int i = 0; i < rows.Count; i++) { Recipes.recipes[i].hasMadeBefore = rows[i].Value<bool>("Item1"); Recipes.recipes[i].INT = rows[i].Value<int>("Item2"); }
    }
    private static Dictionary<string, (int Level, bool Made)> Progress(bool etOnly = false) =>
        Recipes.recipes.Where(r => !etOnly || IsEt(r)).ToDictionary(Key, r => (r.INT, r.hasMadeBefore));
    private static void Expect(Dictionary<string, (int Level, bool Made)> expected, string context, bool etOnly = false)
    {
        foreach (var r in Recipes.recipes.Where(r => !etOnly || IsEt(r))) {
            Check(expected.TryGetValue(Key(r), out var value), context + ": unknown definition " + r.result.id);
            Check(r.INT == value.Level && r.hasMadeBefore == value.Made, context + ": progress mismatch " + r.result.id); }
    }
    private static void Learn() { foreach (var r in Recipes.recipes) { r.INT = Math.Max(0, r.INT - r.index % 3); r.hasMadeBefore = r.index % 2 == 0; } }
    internal static void Run(Action<bool, string> check)
    {
        Check = check;
        var variants = Modes.Select(m => RecipeOverrides.CollectMode(m.Enabled, m.Deep).ToArray()).ToArray();
        var aliases = variants.SelectMany((recipes, mode) => recipes.Select(r => (Recipe: r, Mode: mode)))
            .GroupBy(p => Key(p.Recipe), StringComparer.OrdinalIgnoreCase).Where(g => g.Select(p => (p.Recipe.INT, p.Recipe.isRepair, p.Recipe.specialKnown, p.Recipe.category)).Distinct().Count() > 1);
        foreach (var alias in aliases) Console.WriteLine("CCL ALIAS " + alias.First().Recipe.result.id + ": " + string.Join("; ", alias.Select(p => $"mode={p.Mode} INT={p.Recipe.INT} repair={p.Recipe.isRepair} known={p.Recipe.specialKnown} category={p.Recipe.category}")));
        var definitions = variants.Select(recipes => recipes.Select(RecipeIntCompatibility.Key).ToArray()).ToArray();
        string[] order = null, registeredOrder = null; int count = 0;
        foreach (var initial in Modes)
        {
            Boot(initial.Enabled, initial.Deep);
            if (order == null) { order = Recipes.recipes.Select(Key).ToArray(); registeredOrder = RecipeRegistry.RegisteredRecipes.Select(Key).ToArray(); count = FixedRecipeCatalog.Count; }
            Check(Recipes.recipes.Select(Key).SequenceEqual(order), "Startup configuration changed physical recipe identities");
            Check(RecipeRegistry.RegisteredRecipes.Select(Key).SequenceEqual(registeredOrder), "Startup configuration changed CCL source order");
            Check(FixedRecipeCatalog.Count == count && count > definitions[2].Length, "All mode alternatives were not reserved");
            Check(Recipes.recipes.Select(Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Recipes.recipes.Count, "CCL-equivalent duplicates registered");
            Check(Recipes.recipes.Where(IsEt).Select(RecipeIntCompatibility.Key).Distinct().Count() == FixedRecipeCatalog.Count, "Two fixed slots share legacy progress identity");
            Learn(); var original = Recipes.recipes.ToArray(); var registered = RecipeRegistry.RegisteredRecipes.ToArray();
            var progress = Progress(); var indices = original.Select(r => r.index).ToArray(); var ingredientLists = original.Select(r => r.items).ToArray();
            for (int cycle = 0; cycle < 4; cycle++) for (int mode = 0; mode < Modes.Length; mode++)
            {
                FixSettings.DdenOverride.Value = Modes[mode].Enabled; FixSettings.DeepRecipeOptimization.Value = Modes[mode].Deep;
                RecipeMenuControl.Tick();
                Check(RecipeOverrides.Applied == Modes[mode].Enabled && RecipeOverrides.DeepApplied == Modes[mode].Deep, "Menu mode not applied");
                Check(Recipes.recipes.SequenceEqual(original) && RecipeRegistry.RegisteredRecipes.SequenceEqual(registered), "Switch replaced/reordered live or CCL objects");
                Check(Recipes.recipes.Select(Key).SequenceEqual(order), "Switch mutated content/cache keys");
                Check(Recipes.recipes.Select(r => r.index).SequenceEqual(indices), "Switch moved absolute recipe indices");
                Check(Recipes.recipes.Select(r => r.items).SequenceEqual(ingredientLists), "Switch replaced ingredient lists");
                Expect(progress, "Switch preserves ET/LN progress");
                Check(Recipes.recipes.Where(r => IsEt(r) && FixedRecipeCatalog.IsEnabled(r)).Select(RecipeIntCompatibility.Key).SequenceEqual(definitions[mode]), "Enabled product order differs from mode semantics");
                Check(variants[mode].All(FixedRecipeCatalog.IsEnabled), "Equivalent variant content order is not recognized by CCL alias map");
                foreach (var r in Recipes.recipes.Where(r => !IsEt(r))) Check(FixedRecipeCatalog.IsEnabled(r), "Foreign recipe disabled");
                foreach (var r in Recipes.recipes.Where(IsEt)) {
                    var equivalent = new Recipe { result = r.result, items = r.items, isRepair = r.isRepair, category = r.category, INT = r.INT };
                    Check(FixedRecipeCatalog.IsEnabled(equivalent) == FixedRecipeCatalog.IsEnabled(r), "Reconstructed CCL object bypasses mask"); }
            }
            FixedRecipeCatalog.Initialize(false, true);
            Check(Recipes.recipes.SequenceEqual(original) && RecipeRegistry.RegisteredRecipes.SequenceEqual(registered), "Repeated startup duplicated registration");
            Check(!RecipeOverrides.Applied && !RecipeOverrides.DeepApplied && RecipeOverrides.DeepRequested, "Disabled parent failed to mask deep mode");
            Expect(progress, "Repeated initialize");
        }
        Console.WriteLine($"PASS {count} fixed slots: three startup modes, repeated switches, visible product order, immutable CCL keys, LN indices/INT/history, reconstructed objects");
        foreach (var savedMode in Modes) foreach (var loadedMode in Modes)
        {
            Boot(savedMode.Enabled, savedMode.Deep); Learn(); var expected = Progress(); var rows = SavePositions();
            for (int cycle = 0; cycle < 2; cycle++) { Boot(loadedMode.Enabled, loadedMode.Deep); LoadPositions(rows); Expect(expected, "Cross-mode native roundtrip"); rows = SavePositions(); }
        }
        Console.WriteLine("PASS all nine cross-mode save/restart/load pairs twice; dormant variants and LoongNova progress preserved");
        Boot(true, true); var expectedTable = Recipes.recipes.Select(Key).ToArray();
        Reset(); RecipeRegistry.All = null; FixedRecipeCatalog.Initialize(false); AddForeign(); RecipeMenuControl.Rebuild(true, true);
        RecipeRegistry.All = new List<Recipe> { Foreign("vanilla-a", 3), Foreign("vanilla-b", 7) };
        RecipeRegistry.All.AddRange(RecipeRegistry.RegisteredRecipes); Reindex();
        Check(Recipes.recipes.Select(Key).SequenceEqual(expectedTable), "Deferred native setup changed ordering");
        RecipeRegistry.FailNextRegistration = true; RecipeMenuControl.Rebuild(false);
        Check(RecipeRegistry.FailNextRegistration && Recipes.recipes.Select(Key).SequenceEqual(expectedTable), "Switch attempted CCL registration");
        RecipeRegistry.FailNextRegistration = false;
        CheckMenuLocks(); CheckHostAuthority(); CheckIdentityProgress();
    }
    private static void CheckMenuLocks()
    {
        Boot(true, true);
        foreach (var state in new[] { "world", "loading", "connected", "scene" })
        {
            WorldGeneration.world = state == "world" ? new WorldGeneration { worldExists = true } : state == "loading" ? new WorldGeneration { generatingWorld = true } : null;
            MultiplayerAuthority.IsRunning = state == "connected";
            UnityEngine.SceneManagement.SceneManager.Current.name = state == "scene" ? "SampleScene" : "PreGen";
            FixSettings.DdenOverride.Value = false; FixSettings.DeepRecipeOptimization.Value = false; RecipeMenuControl.Tick();
            Check(RecipeOverrides.DeepApplied && FixSettings.DdenOverride.Value && FixSettings.DeepRecipeOptimization.Value, "Unsafe switch allowed: " + state);
        }
        WorldGeneration.world = null; MultiplayerAuthority.IsRunning = false; UnityEngine.SceneManagement.SceneManager.Current.name = "PreGen";
        Console.WriteLine("PASS menu controls lock world/loading/connected/non-menu transitions");
    }
    private static void CheckHostAuthority()
    {
        Boot(true, true); HostRecipeAuthority.Install(); var rules = HostRecipeAuthority.Capture();
        var snapshot = new JObject { ["modules"] = new JObject { [HostRecipeAuthority.Module] = rules } }; var table = Recipes.recipes.ToArray();
        FixSettings.DdenOverride.Value = false; FixSettings.DeepRecipeOptimization.Value = false; RecipeMenuControl.Rebuild(false);
        CUCoreLib.Networking.MultiplayerBridge.IsRunning = CUCoreLib.Networking.MultiplayerBridge.IsClient = true; Together.Net.Transport = new object();
        HostRecipeAuthority.Tick();
        Check(Recipes.recipes.Where(IsEt).All(r => !FixedRecipeCatalog.IsEnabled(r)), "Unconfirmed client can use ET recipes");
        Check(Recipes.recipes.Where(r => !IsEt(r)).All(FixedRecipeCatalog.IsEnabled), "Unconfirmed client locked foreign recipes");
        Check(HostRecipeAuthority.BeforeSnapshot(snapshot) && HostRecipeAuthority.Confirmed && RecipeOverrides.DeepApplied, "Host mode not applied before recipe import");
        Check(Recipes.recipes.Where(IsEt).Any(FixedRecipeCatalog.IsEnabled), "Confirmed host failed to unlock current ET mode");
        RecipeMenuControl.Tick(); Check(!FixSettings.DdenOverride.Value && !FixSettings.DeepRecipeOptimization.Value, "Host changed local config");
        Check(Recipes.recipes.SequenceEqual(table), "Host settings rebuilt physical table");
        Check(HostRecipeAuthority.Status(true).Contains("Host controlled"), "Host status missing");
        CUCoreLib.Networking.MultiplayerBridge.IsRunning = false; UnityEngine.SceneManagement.SceneManager.Current.name = "SampleScene"; HostRecipeAuthority.Tick();
        Check(RecipeOverrides.DeepApplied, "Local mode restored during world teardown");
        UnityEngine.SceneManagement.SceneManager.Current.name = "PreGen"; HostRecipeAuthority.Tick();
        Check(!RecipeOverrides.Applied && !HostRecipeAuthority.ControlsRecipes && Recipes.recipes.SequenceEqual(table), "Local mode restore changed table");
        CUCoreLib.Networking.MultiplayerBridge.IsRunning = true; Together.Net.Transport = new object();
        Check(!HostRecipeAuthority.BeforeSnapshot(snapshot) && !HostRecipeAuthority.Confirmed, "Old connection snapshot reused");
        Check(HostRecipeAuthority.BeforeSnapshot((JObject)snapshot.DeepClone()) && HostRecipeAuthority.Confirmed, "Reconnect failed");
        Check(Recipes.recipes.SequenceEqual(table), "Reconnect rebuilt recipes");
        var bad = (JObject)rules.DeepClone(); bad["override"] = "true"; Check(!HostRecipeAuthority.TryRead(bad, out _, out _), "Malformed boolean accepted");
        bad = (JObject)rules.DeepClone(); bad["revision"] = "old"; Check(!HostRecipeAuthority.TryRead(bad, out _, out _), "Old protocol accepted");
        var incompatible = new JObject { ["modules"] = new JObject { [HostRecipeAuthority.Module] = bad } };
        HostRecipeAuthority.BeforeSnapshot(incompatible);
        Check(!HostRecipeAuthority.Confirmed && Recipes.recipes.Where(IsEt).All(r => !FixedRecipeCatalog.IsEnabled(r)), "Incompatible host left ET recipes unlocked");
        Check(Recipes.recipes.Where(r => !IsEt(r)).All(FixedRecipeCatalog.IsEnabled), "Incompatible host locked foreign recipes");
        Console.WriteLine("PASS host mask, unchanged local config/table, disconnect restore, reconnect and stale snapshot rejection");
    }
    private static void CheckIdentityProgress()
    {
        Boot(true, true); var defaults = Recipes.recipes.Where(IsEt).ToDictionary(r => r, r => r.INT);
        Check(defaults.Keys.Select(RecipeIntCompatibility.Key).Distinct().Count() == defaults.Count, "Progress identity aliases can merge learned requirements");
        foreach (var r in defaults.Keys) { r.INT += 100; r.hasMadeBefore = true; }
        var foreign = Recipes.recipes.First(r => r.result.id == "ln-0"); foreign.INT = 88;
        Check(RecipeIntCompatibility.Repair() == defaults.Count, "Impossible ET requirements not repaired");
        foreach (var pair in defaults) Check(pair.Key.INT == pair.Value && pair.Key.hasMadeBefore, "Repair damaged definition/history");
        Check(foreign.INT == 88, "ET repair touched LN requirement");
        Learn(); var expected = Progress(true); var payload = RecipeProgressState.Capture(); var rows = SavePositions();
        Recipes.recipes.Reverse(); Reindex(); LoadPositions(rows);
        var foreignBefore = Recipes.recipes.Where(r => !IsEt(r)).ToDictionary(r => r, r => (r.INT, r.hasMadeBefore));
        RecipeProgressState.Restore(payload); Expect(expected, "ET identity restore after reorder", true);
        Check(foreignBefore.All(p => p.Key.INT == p.Value.INT && p.Key.hasMadeBefore == p.Value.hasMadeBefore), "ET identity restore changed foreign recipes");
        RecipeProgressState.Restore(null); Expect(expected, "Missing payload", true);
        var target = Recipes.recipes.First(r => IsEt(r) && r.INT > 0); var key = RecipeIntCompatibility.Key(target);
        foreach (JToken invalid in new JToken[] { new JValue(-1), new JValue(999), new JValue("1"), new JObject() })
        {
            var malformed = (JObject)payload.DeepClone(); malformed["entries"][key]["int"] = invalid; malformed["entries"][key]["made"] = !target.hasMadeBefore;
            int level = target.INT; bool made = target.hasMadeBefore; RecipeProgressState.Restore(malformed);
            Check(target.INT == level && target.hasMadeBefore == made, "Malformed progress partially overwrote recipe");
        }
        var unknown = (JObject)payload.DeepClone(); unknown["schema"] = 2; Check(RecipeProgressState.Restore(unknown) == 0, "Unknown schema restored");
        var host = RecipeIntCompatibility.Capture(); int learned = target.INT; target.INT = 0; RecipeIntCompatibility.Apply(host);
        Check(target.INT == learned, "Host learned INT not applied by identity"); host[key] = 999; RecipeIntCompatibility.Apply(host);
        Check(target.INT == learned, "Invalid host INT accepted");
        Console.WriteLine("PASS ET ceilings, full-catalog identity progress, learned INT/history, malformed/absent payloads and foreign isolation");
    }
}
