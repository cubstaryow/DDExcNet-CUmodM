using System;
using System.Collections.Generic;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    /// <summary>
    /// Hidden traits kept in this extension: fast internal-bleeding recovery regardless of RES (Dragon Body);
    /// recipe knowledge is written event-driven from DragonBodyAbility.OnAttached / recipe access.
    /// Fixed 37°C homeotherm, claw/no-stroke/no-nausea maintenances live in DragonBodyAbility or in the
    /// library-consumed CharacterModifierProfile (default 37°C freezing is intentionally NOT in the library).
    /// </summary>
    internal static class HiddenTraits
    {
        internal const float FixedTemperature = 37f;
        internal const float InternalBleedingRecoveryPerSecond = 8f;
        internal const float WeightBaselineOffset = 60f - 50f; // Display only. Neutral weightOffset stays zero.

        /// <summary>Write LoongNova's own body recipe knowledge state to fully unlocked (only writes when needed).</summary>
        internal static void EnsureRecipes(Body body)
        {
            if (!LoongNovaCharacterPlugin.AutoUnlockRecipes || !Traits.IsOurs(body)) return;
            try
            {
                var type = Traits.LoongType("RecipeKnowledge");
                if (type == null) return;
                var component = body.GetComponent(type);
                if (component == null) component = body.gameObject.AddComponent(type);
                if (component == null) return;
                var stageField = Traits.Field(type, "Stage");
                var crateField = Traits.Field(type, "SupplyCrate");
                var smelterField = Traits.Field(type, "Smelter");
                bool changed = false;
                if (stageField != null && !(stageField.GetValue(component) is int stage && stage == 2)) { stageField.SetValue(component, 2); changed = true; }
                if (crateField != null && !(crateField.GetValue(component) is bool crate && crate)) { crateField.SetValue(component, true); changed = true; }
                if (smelterField != null && !(smelterField.GetValue(component) is bool smelter && smelter)) { smelterField.SetValue(component, true); changed = true; }
                if (changed) Traits.Once("recipes-unlocked", "LoongNova recipe knowledge forced to Stage=2, SupplyCrate=true, Smelter=true.");
            }
            catch (Exception ex)
            {
                Traits.Once("recipes-unlock-fail", "could not set LoongNova recipe knowledge: " + ex.GetBaseException().Message);
            }
        }
    }

    internal static class RecipeAccess
    {
        private static readonly Dictionary<Recipe, bool> LoongRecipeCache = new Dictionary<Recipe, bool>();

        internal static bool IsLoongNovaRecipe(Recipe recipe)
        {
            if (recipe == null) return false;
            if (LoongRecipeCache.TryGetValue(recipe, out var cached)) return cached;
            bool result = false;
            string id = recipe.result?.id;
            if (!string.IsNullOrEmpty(id) && id.StartsWith("dden.loongnova.", StringComparison.Ordinal)) result = true;
            else if (recipe.items != null)
            {
                foreach (var item in recipe.items)
                {
                    if (item == null) continue;
                    string q = item.quality?.id;
                    if (q == "loongnova.dragonization" || q == "loongnova.smelting") { result = true; break; }
                    if (!string.IsNullOrEmpty(item.specificId) && item.specificId.StartsWith("dden.loongnova.", StringComparison.Ordinal)) { result = true; break; }
                }
            }
            LoongRecipeCache[recipe] = result;
            return result;
        }
    }
}
