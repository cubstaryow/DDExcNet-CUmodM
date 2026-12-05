using System;
using System.Collections.Generic;
using System.Linq;
using CUCoreLib.Registries;

namespace EnhancedTools;

internal static class RecipeOverrides
{
    internal sealed class Kit
    {
        internal readonly string Id, Name, Description, IconId;
        internal readonly string[] Ingredients, Replaces;
        internal readonly int Intelligence;
        internal readonly float Weight;
        internal bool IsMkII => Id.EndsWith(".mk2", StringComparison.Ordinal);
        internal Kit(string id, string name, string description, string icon, int intelligence, float weight, string[] ingredients, string[] replaces)
        { Id = id; Name = name; Description = description; IconId = icon; Intelligence = intelligence; Weight = weight; Ingredients = ingredients; Replaces = replaces; }
    }
    internal static readonly Kit[] Kits =
    {
        new Kit("dden.et.structure", "ET-Structural Kit", "Crafting material for ET equipment. Combines panels, tubing, nails and plastic.", "ET-structure.png", 6, .35f,
            new[] { "scrappanel", "scraptube", "nails", "plasticchunk" }, new[] { "scrappanel", "scraptube", "nails", "plasticchunk" }),
        new Kit("dden.et.textile", "ET-Sewing Kit", "Crafting material for ET equipment. Combines canvas, string and rope.", "ET-textile.png", 5, .265f,
            new[] { "canvas", "string", "rope" }, new[] { "canvas", "string", "rope" }),
        new Kit("dden.et.electrical", "ET-Electrical Kit", "Crafting material for ET equipment. Combines a circuit board and two wire bundles.", "ET-electrical.png", 10, .08f,
            new[] { "circuitboard", "bundleofwires", "bundleofwires" }, new[] { "circuitboard", "bundleofwires" }),
        new Kit("dden.et.precision", "ET-Precision Kit", "Crafting material for advanced ET equipment. Combines titanium sheet, titanium rod, processed copper and flexiglass.", "ET-precision.png", 15, .75f,
            new[] { "titaniumsheet", "titaniumrod", "processedcopper", "flexiglass" }, new[] { "titaniumsheet", "titaniumrod", "processedcopper", "flexiglass" }),
        new Kit("dden.et.structure.mk2", "ET-Structural Kit MKII", "Reinforced crafting kit. Combines a structural kit, scrap cube, nails and plastic.", "ET-structure.png", 11, .625f,
            new[] { "dden.et.structure", "scrapcube", "nails", "plasticchunk" }, new string[0]),
        new Kit("dden.et.textile.mk2", "ET-Sewing Kit MKII", "Reinforced crafting kit. Combines two sewing kits and canvas.", "ET-textile.png", 11, .355f,
            new[] { "dden.et.textile", "dden.et.textile", "canvas" }, new string[0]),
        new Kit("dden.et.electrical.mk2", "ET-Electrical Kit MKII", "Powered crafting kit. Combines an electrical kit, processed copper and a small battery.", "ET-electrical.png", 11, .49f,
            new[] { "dden.et.electrical", "processedcopper", "smallbattery" }, new string[0]),
        new Kit("dden.et.precision.mk2", "ET-Precision Kit MKII", "Advanced assembly. Combines a precision kit, an electrical kit MKII and a titanium slab.", "ET-precision.png", 15, 1.12f,
            new[] { "dden.et.precision", "dden.et.electrical.mk2", "titaniumslab" }, new string[0])
    };
    internal static bool Applied { get; private set; }
    internal static readonly HashSet<string> ResultIds = new HashSet<string>();
    internal static bool DeepRequested { get; private set; }
    internal static bool DeepApplied => Applied && DeepRequested;
    internal static int ChangedRecipes { get; private set; }
    private static bool kitRecipesRegistered;
    private static List<Recipe> collecting;
    internal const string Owner = "com.a4kk.enhancedtools";
    internal static void Initialize(bool enabled, bool deep = false)
    {
        Applied = enabled; DeepRequested = deep; ChangedRecipes = 0; kitRecipesRegistered = false; DeepRecipes.Reset(); RecipeIntCompatibility.Reset();
        foreach (Kit kit in Kits) ResultIds.Add(kit.Id);
    }

    // Build each mode without touching CCL or the live recipe table. Startup will
    // register the union once; changing modes must never clear/reappend entries.
    internal static List<Recipe> CollectMode(bool enabled, bool deep = false)
    {
        if (collecting != null) throw new InvalidOperationException("Nested ET recipe collection.");
        collecting = new List<Recipe>();
        try
        {
            Initialize(enabled, deep);
            CustomRecipes.RegisterCustomRecipes();
            RegisterKitRecipes();
            return collecting;
        }
        finally { collecting = null; }
    }

    internal static void SetMode(bool enabled, bool deep, int changed)
    {
        Applied = enabled;
        DeepRequested = deep;
        ChangedRecipes = changed;
    }

    internal static void Register(Recipe recipe)
    {
        ResultIds.Add(recipe.result.id);
        if (DeepApplied) DeepRecipes.Track(recipe);
        Recipe replacement = DeepApplied ? DeepRecipes.Build(recipe) : Applied ? Compact(recipe) : recipe;
        if (!ReferenceEquals(replacement, recipe)) ChangedRecipes++;
        using (RecipeRegistry.BeginOwnerRegistration(Owner)) RegisterTracked(replacement);
    }

    // Replace only long groups in ET manufacturing recipes. Repairs and existing equipment inputs stay intact.
    internal static Recipe Compact(Recipe original)
    {
        if (original.isRepair || original.items == null) return original;
        var items = new List<RecipeItem>(original.items);
        bool changed = false;
        foreach (Kit kit in Kits)
        {
            var group = items.Where(i => i.specific && !i.isLiquid && i.destroyItem && !i.noMaxCondition &&
                string.IsNullOrEmpty(i.ignoredId) && kit.Replaces.Contains(i.specificId)).ToList();
            if (group.Count < 2) continue;
            int count = (group.Count + kit.Ingredients.Length - 1) / kit.Ingredients.Length;
            int insertAt = items.IndexOf(group[0]);
            items.RemoveAll(i => group.Contains(i));
            for (int n = 0; n < count; n++) items.Insert(insertAt + n, Ingredient(kit.Id));
            changed = true;
        }
        return !changed ? original : new Recipe { INT = original.INT, category = original.category,
            specialKnown = original.specialKnown, hasMadeBefore = original.hasMadeBefore, isRepair = original.isRepair,
            index = original.index, result = original.result, items = items };
    }
    private static void RegisterTracked(Recipe recipe)
    {
        if (collecting != null) { collecting.Add(recipe); return; }
        RecipeIntCompatibility.Track(recipe);
        RecipeRegistry.Register(recipe);
    }
    private static RecipeItem Ingredient(string id) => new RecipeItem(0f) { specific = true, specificId = id };
    internal static void RegisterKitRecipes()
    {
        if (!Applied || kitRecipesRegistered) return;
        using (RecipeRegistry.BeginOwnerRegistration(Owner))
        foreach (Kit kit in Kits.Where(k => !k.IsMkII || DeepApplied))
        {
            ResultIds.Add(kit.Id);
            var inputs = kit.Ingredients.Select(id => new RecipeItem(0f) { specific = true, specificId = id }).ToList();
            if (kit.IsMkII)
            {
                inputs.Add(new RecipeItem(0f) { quality = new CraftingQuality("modification", kit.Intelligence >= 15 ? 4f : 2f), destroyItem = false });
                if (kit.Id == "dden.et.precision.mk2") inputs.Add(new RecipeItem(0f) { quality = new CraftingQuality("engineering", 0.5f), destroyItem = false });
            }
            RegisterTracked(new Recipe { INT = kit.Intelligence, category = Recipes.RecipeCategory.Materials,
                result = new RecipeResult { id = kit.Id, amount = 1, resultCondition = 1f },
                items = inputs });
        }
        if (DeepApplied)
            using (RecipeRegistry.BeginOwnerRegistration(Owner))
                foreach (Recipe route in DeepRecipes.DirectRoutes()) RegisterTracked(route);
        kitRecipesRegistered = true;
    }
}
