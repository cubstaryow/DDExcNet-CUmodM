using System.Collections.Generic;
using System.Linq;

namespace EnhancedTools;

/// <summary>Explicit opt-in recipes. No edits to the original registration source.</summary>
internal static class DeepRecipes
{
    private static readonly Dictionary<string, Recipe> originals = new Dictionary<string, Recipe>();
    internal static void Reset() => originals.Clear();
    internal static void Track(Recipe recipe) { if (!recipe.isRepair) originals[recipe.result.id] = recipe; }
    private const string S = "dden.et.structure", T = "dden.et.textile", E = "dden.et.electrical", P = "dden.et.precision";
    private const string S2 = S + ".mk2", T2 = T + ".mk2", E2 = E + ".mk2", P2 = P + ".mk2";
    internal static readonly HashSet<string> ExperimentalItems = new HashSet<string> { "labmaterialpouch", "labbelt" };
    // Lowest audited non-repair manufacturing thresholds in game 1.0.2, including metal prerequisites.
    private static readonly Dictionary<string, int> MaterialInt = new Dictionary<string, int>
    {
        ["titaniumsheet"] = 15, ["titaniumrod"] = 15, ["titaniumslab"] = 15,
        ["processedcopper"] = 10, ["bundleofwires"] = 10, ["flexiglass"] = 9,
        ["smallbattery"] = 11, ["mediumbattery"] = 12, ["largebattery"] = 13,
        ["titaniummachete"] = 16, ["titaniumpickaxe"] = 16
    };
    // Each list is reviewed as an equipment recipe, not a count-based exchange of raw materials.
    private static readonly Dictionary<string, string[]> Materials = new Dictionary<string, string[]>
    {
        ["liquidcentrifugev2"] = new[] { "liquidcentrifuge", S2, E2, "titaniumsheet", "titaniumsheet", "flexiglass" },
        ["motorcyclehelmet"] = new[] { "bikehelmet", S2, P },
        ["hardwraps"] = new[] { "doublewraps", "largecarcass", T },
        ["doublewraps"] = new[] { "limbwraps", T },
        ["aru"] = new[] { "autopump", "aed", "makeshiftlrd", "autoinjector", "lcdscreen", "medicalsuture", E2, P2 },
        ["advtourniquet"] = new[] { "tourniquet", "largecarcass", S, T },
        ["rehabicepack"] = new[] { "icepack", "turbulentcrystalshard", E, T, "titaniumsheet" },
        ["improvedmaterialpouch"] = new[] { "materialpouch", S },
        ["materialpouchadvanced"] = new[] { "improvedmaterialpouch", "largecarcass", S, T },
        ["militarymaterialpouch"] = new[] { "materialpouchadvanced", S2, T2 },
        ["labmaterialpouch"] = new[] { "militarymaterialpouch", S2, P2, "titaniumrod", "flexiglass" },
        ["wovenpack"] = new[] { "slingbag", T, T },
        ["explopack"] = new[] { "bigpack", S2, T2 },
        ["operpack"] = new[] { "explopack", "gravbag", "mediumbattery", E2, P2, "titaniumslab" },
        ["expandedbelt"] = new[] { "belt", S, T },
        ["lightarmordbelt"] = new[] { "expandedbelt", "largecarcass", S2 },
        ["labbelt"] = new[] { "lightarmordbelt", S2, P2, T },
        ["ivlegpouch"] = new[] { "saline", "canteen", "flexiglass", T, S },
        ["camolegpouch"] = new[] { "legpouch", "foliagebag", T, S },
        ["opslegpouch"] = new[] { "camolegpouch", "largecarcass", S2, T2 },
        ["opshydrationlegpouch"] = new[] { "opslegpouch", "liquidpouch", "standardcanteen", S2, T },
        ["medfanny"] = new[] { "fannypack", "medkit", T, S },
        ["reinforcedmedpack"] = new[] { "medfanny", "bellyarmor", S2, T2 },
        ["surgicalrig"] = new[] { "reinforcedmedpack", T2, S2, "titaniumsheet", "titaniumsheet", "flexiglass" },
        ["clothslipones"] = new[] { "woodsandals", T },
        ["trailrunners"] = new[] { "sneakers", T, S },
        ["refittedwrench1"] = new[] { "wrench", "flimsyknife", "tweezers", "flammablepowder", "casing", "casing", "largecarcass", S },
        ["standardcanteen"] = new[] { "canteen", "titaniumsheet", T },
        ["bushwhacker"] = new[] { "machete", "flimsyknife", S },
        ["mattock"] = new[] { "pickaxe", "flimsyknife", S },
        ["enhancedmachete"] = new[] { "titaniummachete", "smallbattery", "lightbulb", E2, P2 },
        ["enhancedpickaxe"] = new[] { "titaniumpickaxe", "smallbattery", "lightbulb", E2, P2 },
        ["autocharger"] = new[] { "handcrank", "smallbattery", "mediumbattery", E2, S },
        ["gravbagv2"] = new[] { "gravbag", "largebattery", E, "flexiglass", "flexiglass", "flexiglass", "plasticchunk", "plasticchunk", "nails" },
        ["heatingcage"] = new[] { "lantern", "titaniumsheet", S, E },
        ["rapidchestdrain"] = new[] { "chestdrain", "syringe", E2, "flexiglass" },
        ["diverope"] = new[] { "climbingrope", "largecarcass", "glowplantfruit", T }
    };

    // Optional direct routes skip repetitive storage tiers. Existing equipment retains its cheaper upgrade route.
    private static readonly Dictionary<string, string[]> Routes = new Dictionary<string, string[]>
    {
        ["militarymaterialpouch"] = new[] { "materialpouch", S, "largecarcass" },
        ["lightarmordbelt"] = new[] { "belt", S, T },
        ["opslegpouch"] = new[] { "legpouch", S, "foliagebag" },
        ["reinforcedmedpack"] = new[] { "fannypack", S, "medkit" },
        ["hardwraps"] = new[] { "limbwraps", T }
    };
    private static readonly Dictionary<string, string[]> Skipped = new Dictionary<string, string[]>
    {
        ["militarymaterialpouch"] = new[] { "improvedmaterialpouch", "materialpouchadvanced" },
        ["lightarmordbelt"] = new[] { "expandedbelt" },
        ["opslegpouch"] = new[] { "camolegpouch" },
        ["reinforcedmedpack"] = new[] { "medfanny" },
        ["hardwraps"] = new[] { "doublewraps" }
    };

    internal static Recipe Build(Recipe source)
    {
        if (source.isRepair || !Materials.TryGetValue(source.result.id, out var materials)) return source;
        return WithMaterials(source, materials);
    }

    // Registration order is not dependency order (hardwraps precedes doublewraps).
    // Build extra routes only once every original recipe has been captured.
    internal static IEnumerable<Recipe> DirectRoutes()
    {
        return Routes.Keys.Select(id => DirectRoute(originals[id], Build(originals[id]))).ToArray();
    }

    private static Recipe DirectRoute(Recipe source, Recipe optimized)
    {
        if (ReferenceEquals(source, optimized) || !Routes.TryGetValue(source.result.id, out var route)) return null;
        var materials = optimized.items.Where(i => i.destroyItem && !i.isLiquid).Select(i => i.specificId).ToList();
        materials[0] = route[0];
        materials.AddRange(route.Skip(1));
        var result = WithMaterials(source, materials);
        foreach (string id in Skipped[source.result.id])
        {
            Recipe stage = originals[id];
            result.INT = System.Math.Max(result.INT, stage.INT);
            foreach (RecipeItem input in stage.items.Where(i => !i.destroyItem || i.isLiquid))
            {
                // A shortcut must not introduce modification where the original target had none.
                if (input.quality?.id == "modification" && !source.items.Any(i => i.quality?.id == "modification")) continue;
                var same = result.items.FirstOrDefault(i => i.specific == input.specific && i.isLiquid == input.isLiquid &&
                    i.destroyItem == input.destroyItem && i.specificId == input.specificId && i.quality?.id == input.quality?.id &&
                    i.noMaxCondition == input.noMaxCondition);
                if (same == null) result.items.Add(Clone(input));
                else if (input.isLiquid) same.minimumCondition += input.minimumCondition;
                else
                {
                    same.minimumCondition = System.Math.Max(same.minimumCondition, input.minimumCondition);
                    if (same.quality != null) same.quality.amount = System.Math.Max(same.quality.amount, input.quality.amount);
                }
            }
        }
        return result;
    }

    private static Recipe WithMaterials(Recipe source, IEnumerable<string> materials)
    {
        var items = materials.Select(id => new RecipeItem(0f) { specific = true, specificId = id }).ToList();
        // Liquids and all original tool thresholds remain literal requirements.
        items.AddRange(source.items.Where(i => !i.destroyItem || i.isLiquid).Select(Clone));
        int intelligence = source.INT;
        foreach (RecipeItem item in items.Where(i => i.destroyItem && !i.isLiquid))
        {
            var kit = RecipeOverrides.Kits.FirstOrDefault(k => k.Id == item.specificId);
            if (kit != null) intelligence = System.Math.Max(intelligence, kit.Intelligence);
            if (MaterialInt.TryGetValue(item.specificId, out int minimum)) intelligence = System.Math.Max(intelligence, minimum);
        }
        // Both override modes use the same water-bottle ingredients. Keep their
        // shared registered recipe at the user-selected INT 10 in either mode.
        if (source.result.id == "standardcanteen") intelligence = 10;
        return new Recipe { INT = intelligence, category = source.category, specialKnown = source.specialKnown,
            hasMadeBefore = source.hasMadeBefore, isRepair = source.isRepair, result = source.result, items = items };
    }

    private static RecipeItem Clone(RecipeItem i) => new RecipeItem(i.minimumCondition) { specific = i.specific,
        specificId = i.specificId, destroyItem = i.destroyItem, isLiquid = i.isLiquid, noMaxCondition = i.noMaxCondition,
        ignoredId = i.ignoredId, quality = i.quality == null ? null : new CraftingQuality(i.quality.id, i.quality.amount) };
}
