using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;

namespace EnhancedTools;

internal static class RecipeComponents
{
    internal static void Register()
    {
        // Register identities even with the override off so saved components remain loadable.
        // Embedded 20x20 compositions preserve native source pixels; no world drops.
        foreach (RecipeOverrides.Kit kit in RecipeOverrides.Kits)
        {
            var sprite = AssetLoader.LoadEmbeddedSprite("EnhancedTools.Components." + kit.IconId,
                8f, typeof(RecipeComponents).Assembly);
            if (sprite == null) throw new System.InvalidOperationException("Missing ET component icon: " + kit.IconId);
            sprite.texture.filterMode = FilterMode.Point;
            ItemRegistry.Register(kit.Id, new CustomItemInfo
            {
                fullName = kit.Name, description = kit.Description,
                // Vanilla material pouches filter tags, not the inventory category.
                category = "material", tags = "material", weight = kit.Weight, value = 5,
                rec = new Recognition(kit.Intelligence), destroyAtZeroCondition = false,
                rotSpeed = 0f, decayMinutes = 0f, decayInfo = 0, scaleWeightWithCondition = false,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0, SpawnFrequency = 0
            }, sprite);
        }
    }
}
