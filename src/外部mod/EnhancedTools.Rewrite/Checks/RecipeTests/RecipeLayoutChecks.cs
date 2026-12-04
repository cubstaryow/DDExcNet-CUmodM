using CUCoreLib.Registries;
using EnhancedTools;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;

internal static class RecipeLayoutChecks
{
    private static Recipe Make(string id, int level, params string[] inputs) => new Recipe
    {
        INT = level, result = new RecipeResult { id = id, amount = 1, resultCondition = 1 },
        items = inputs.Select(input => new RecipeItem(0) { specific = true, specificId = input }).ToList()
    };

    private static JObject Save(params int[] crafted) => new JObject
    {
        ["savedRecipeData"] = new JObject { ["saved"] = new JArray(Recipes.recipes.Select(recipe => new JObject
            { ["Item1"] = recipe.hasMadeBefore, ["Item2"] = recipe.INT })) },
        ["craftedBefore"] = new JArray(crafted),
        ["CUCoreLib"] = new JObject { ["body"] = new JObject
            { [RecipeLayoutState.Key] = new JObject { ["version"] = 1, ["payload"] = RecipeLayoutState.CaptureManifest() } } }
    };

    private static SavedRecipeData Read(JObject root) => RecipeLayoutState.ReadProgress(root["savedRecipeData"]);
    private static void Apply(SavedRecipeData data)
    {
        for (int i = 0; i < data.saved.Length; i++)
        {
            Recipes.recipes[i].hasMadeBefore = data.saved[i].Item1;
            Recipes.recipes[i].INT = data.saved[i].Item2;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        var prior = RecipeRegistry.All;
        try
        {
            var a = Make("layout-a", 3, "nails");
            var b = Make("layout-b", 8, "string");
            var c = Make("layout-c", 21, "canvas");
            RecipeRegistry.All = new List<Recipe> { a, b, c };
            RecipeLayoutState.CaptureDefinitions();
            a.INT = 1; a.hasMadeBefore = true; c.INT = 17; c.hasMadeBefore = true;
            var saved = Save(0, 2);
            var savedText = saved.ToString();
            var d = Make("layout-new", 7, "nails");
            RecipeRegistry.All = new List<Recipe> { c, d, a };
            var restored = Read(saved);
            check(restored.saved.Length == 3 && restored.saved[0] == (true, 17)
                && restored.saved[1] == (false, 7) && restored.saved[2] == (true, 1), "Layout restore did not follow recipe identities across insertion/deletion/reorder");
            check(saved.ToString() == savedText, "Layout restore modified the saved input tree");
            var crafted = RecipeLayoutState.ReadCrafted(savedText);
            check(crafted["craftedBefore"].Values<int>().SequenceEqual(new[] { 2, 0 }), "MP crafted identities did not map to current positions");
            check(crafted["savedRecipeData"].ToString() == saved["savedRecipeData"].ToString(), "MP crafted remap changed unrelated data");

            // Switching another slot must not retain the prior slot's learned values.
            Apply(restored);
            var legacy = (JObject)saved.DeepClone(); legacy.Remove("CUCoreLib");
            var baseline = Read(legacy);
            check(baseline.saved[0] == (false, 21) && baseline.saved[1] == (false, 7)
                && baseline.saved[2] == (false, 3), "Missing layout inherited learned state from the previous loaded slot");
            RecipeLayoutState.CaptureDefinitions();
            check(Read(legacy).saved[0] == (false, 21), "Repeated setup recaptured mutated CCL objects as definitions");
            check(!RecipeLayoutState.ReadCrafted(legacy.ToString())["craftedBefore"].Any(), "Unknown legacy MP indices crossed recipe identities");

            var duplicateSaved = (JObject)saved.DeepClone();
            duplicateSaved["CUCoreLib"]["body"][RecipeLayoutState.Key]["payload"]["order"][1]
                = duplicateSaved["CUCoreLib"]["body"][RecipeLayoutState.Key]["payload"]["order"][0].DeepClone();
            check(Read(duplicateSaved).saved[2] == (false, 3), "Duplicate saved identity was guessed");
            var copyA = Make("layout-a", 3, "nails");
            RecipeRegistry.All.Add(copyA);
            var duplicateCurrent = Read(saved);
            check(duplicateCurrent.saved[2] == (false, 3) && duplicateCurrent.saved[3] == (false, 3), "Duplicate current identity was guessed");
            RecipeRegistry.All.Remove(copyA);
            var forward = Make("layout-route", 6, "nails", "canvas");
            var reverse = Make("layout-route", 6, "canvas", "nails");
            check(RecipeLayoutState.Identity(forward) != RecipeLayoutState.Identity(reverse), "Distinct ordered CCL recipes shared one layout identity");

            foreach (JToken invalid in new JToken[] { new JValue(-1), new JValue("2"), new JValue(long.MaxValue), new JObject() })
            {
                var damaged = (JObject)saved.DeepClone(); damaged["savedRecipeData"]["saved"][0]["Item2"] = invalid;
                var values = Read(damaged);
                check(values.saved[2] == (false, 3) && values.saved[0] == (true, 17), "Invalid progress overwrote defaults or damaged an independent valid entry");
            }
            var changedLayout = (JObject)saved.DeepClone();
            changedLayout["CUCoreLib"]["body"][RecipeLayoutState.Key]["payload"]["schema"] = 99;
            check(Read(changedLayout).saved[0] == (false, 21), "Unknown layout schema was applied positionally");
            var shortLayout = (JObject)saved.DeepClone();
            ((JArray)shortLayout["CUCoreLib"]["body"][RecipeLayoutState.Key]["payload"]["order"]).RemoveAt(0);
            check(Read(shortLayout).saved[0] == (false, 21), "Inconsistent saved-array/layout length was applied");

            var malformedShapes = new JToken[] { new JValue("invalid"), new JArray("invalid"), JValue.CreateNull() };
            var damageLayout = new Action<JObject, JToken>[]
            {
                (root, value) => root["CUCoreLib"] = value,
                (root, value) => root["CUCoreLib"]["body"] = value,
                (root, value) => root["CUCoreLib"]["body"][RecipeLayoutState.Key] = value,
                (root, value) => root["CUCoreLib"]["body"][RecipeLayoutState.Key]["payload"] = value,
                (root, value) => root["savedRecipeData"] = value,
                (root, value) => root["savedRecipeData"]["saved"] = value
            };
            foreach (var damage in damageLayout)
            foreach (var invalidShape in malformedShapes)
            {
                var damaged = (JObject)saved.DeepClone();
                damage(damaged, invalidShape.DeepClone());
                var values = Read(damaged);
                check(values.saved[0] == (false, 21) && values.saved[2] == (false, 3), "Malformed layout JSON shape bypassed definition fallback");
                check(!RecipeLayoutState.ReadCrafted(damaged.ToString())["craftedBefore"].Any(), "Malformed layout JSON shape retained unverified MP indices");
            }

            // Legacy ET v1 is independently identifiable even though old global positions are not.
            var et = Make("layout-et", 9, "nails");
            RecipeIntCompatibility.Reset(); RecipeIntCompatibility.Track(et);
            RecipeRegistry.All = new List<Recipe> { c, et };
            RecipeLayoutState.CaptureDefinitions();
            var oldEt = new JObject
            {
                ["savedRecipeData"] = legacy["savedRecipeData"].DeepClone(), ["craftedBefore"] = new JArray(999, 0),
                ["CUCoreLib"] = new JObject { ["body"] = new JObject { [RecipeProgressSaveProvider.Key] = new JObject
                    { ["version"] = 1, ["payload"] = new JObject { ["schema"] = 1, ["entries"] = new JObject
                        { [RecipeIntCompatibility.Key(et)] = new JObject { ["int"] = 7, ["made"] = true } } } } } }
            };
            check(RecipeLayoutState.ReadCrafted(oldEt.ToString())["craftedBefore"].Values<int>().SequenceEqual(new[] { 1 }), "Known ET legacy crafting history was not restored independently of invalid indices");
            var damageLegacy = new Action<JObject, JToken>[]
            {
                (root, value) => root["CUCoreLib"] = value,
                (root, value) => root["CUCoreLib"]["body"] = value,
                (root, value) => root["CUCoreLib"]["body"][RecipeProgressSaveProvider.Key] = value,
                (root, value) => root["CUCoreLib"]["body"][RecipeProgressSaveProvider.Key]["payload"] = value,
                (root, value) => root["CUCoreLib"]["body"][RecipeProgressSaveProvider.Key]["payload"]["entries"] = value
            };
            foreach (var damage in damageLegacy)
            foreach (var invalidShape in malformedShapes)
            {
                var damaged = (JObject)oldEt.DeepClone();
                damage(damaged, invalidShape.DeepClone());
                check(!RecipeLayoutState.ReadCrafted(damaged.ToString())["craftedBefore"].Any(), "Malformed legacy JSON shape bypassed the safe MP fallback");
            }
            oldEt["CUCoreLib"]["body"][RecipeProgressSaveProvider.Key]["payload"]["entries"][RecipeIntCompatibility.Key(et)]["int"] = 99;
            check(!RecipeLayoutState.ReadCrafted(oldEt.ToString())["craftedBefore"].Any(), "Invalid ET legacy INT was trusted for crafting history");
            Console.WriteLine("PASS identity layout migration, unique ordered routes, invalid/duplicate entries, repeated slot loads, immutable defaults and MP crafted history");
            Console.WriteLine("PASS malformed CUCoreLib/body/provider/payload/native recipe shapes use safe fallback without JSON indexing exceptions");
        }
        finally { RecipeRegistry.All = prior; }
    }
}
