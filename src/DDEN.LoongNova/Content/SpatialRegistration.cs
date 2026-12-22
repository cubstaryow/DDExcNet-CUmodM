using System;
using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal static Sprite RechargerActiveSprite, RechargerInactiveSprite;
        private static void RegisterSpatialItems()
        {
            ItemRegistry.Register(SpatialCatalog.MembraneId, (ItemInfo)new CustomItemInfo
            {
                fullName = Text("membraneName"), description = Text("membraneDescription"),
                category = "custom", tags = "material", weight = 0.01f, value = 0, untradeable = true,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0
            }, LoadSprite("spatial-membrane.png", "flexiglass", widthScale: 0.8f, pixelWidth: 8, preserveFrame: true), 0);
            ItemRegistry.Register(SpatialCatalog.ComponentId, (ItemInfo)new CustomItemInfo
            {
                fullName = Text("spatialComponentName"), description = Text("spatialComponentDescription"),
                category = "custom", tags = "material", weight = 0.1f, value = 0, untradeable = true,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0
            }, LoadSprite("dual-space-component.png", "flexiglass", widthScale: 0.8f, pixelWidth: 8, preserveFrame: true), 0);
            var crate = new CustomItemInfo
            {
                fullName = Text("spatialCrateName"), description = Text("spatialCrateDescription"),
                category = "container", tags = "container", weight = 2.4f,
                usable = true, useAction = MicroSpaceCrate.Unload, destroyAtZeroCondition = false,
                value = 0, untradeable = true, decayMinutes = 0, decayInfo = 0, rotSpeed = 0,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = 50, MaxWeightPerItem = SupplyCrateRules.MaxItemWeight,
                    EncumbranceReduction = 0.9f, ItemsVisible = false, TagRestriction = Array.Empty<string>()
                }
            };
            crate.AddSpawnComponent<MicroSpaceCrate>();
            ItemRegistry.Register(SpatialCatalog.CrateId, (ItemInfo)crate,
                LoadSprite("micro-space-supply-crate.png", "duffelbag", pixelWidth: 32, worldLength: 2, preserveFrame: true), 0);
            var recharger = new CustomItemInfo
            {
                fullName = Text("rechargerName"), description = Text("rechargerDescription"),
                category = "container", tags = "container", weight = 1.5f, value = 60, untradeable = false,
                usable = true, useAction = MicroSpaceCrate.Unload, destroyAtZeroCondition = false,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = 1, MaxWeightPerItem = 1, EncumbranceReduction = 0,
                    ItemsVisible = false, TagRestriction = new[] { "battery" }
                }
            };
            var reference = RechargerPlaceholder();
            RechargerActiveSprite = LoadSprite("spatial-recharger.png", "handcrank", reference, pixelWidth: 16, preserveFrame: true);
            RechargerInactiveSprite = LoadSprite("spatial-recharger-inactive.png", "handcrank", reference, pixelWidth: 16, preserveFrame: true);
            recharger.AddSpawnComponent<MicroSpaceCrate>();
            ItemRegistry.Register(SpatialCatalog.ChargerId, (ItemInfo)recharger, RechargerInactiveSprite, 0);
            RegisterMaterialStorageCrate();
            RegisterMaterialStorageCrateV2();
        }
        private static void RegisterMaterialStorageCrate()
        {
            var crate = new CustomItemInfo
            {
                fullName = Text("materialCrateName"), description = Text("materialCrateDescription"),
                category = "container", tags = "container", weight = SpatialCatalog.MaterialCrateWeight,
                // 穿戴栏位对齐原版材料袋（materialpouch）：ThighB / thighback，视觉偏移 -5。
                usable = false, wearable = true, desiredWearLimb = "ThighB", wearSlotId = "thighback",
                wearableVisualOffset = -5, wearableArmor = SpatialCatalog.MaterialCrateArmor, value = 0, untradeable = true,
                decayMinutes = SpatialCatalog.MaterialCrateDecayMinutes,
                decayInfo = SpatialCatalog.MaterialCrateDecayInfo,
                rotSpeed = 1.666f / SpatialCatalog.MaterialCrateDecayMinutes,
                destroyAtZeroCondition = true,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = SpatialCatalog.MaterialCrateCapacity,
                    MaxWeightPerItem = SpatialCatalog.MaterialCrateMaxItemWeight,
                    EncumbranceReduction = SpatialCatalog.MaterialCrateEncumbranceMult,
                    ItemsVisible = false,
                    TagRestriction = MaterialPouchTagRestrictions()
                }
            };
            ItemRegistry.Register(SpatialCatalog.MaterialCrateId, (ItemInfo)crate,
                LoadSprite("material-storage-crate.png", "materialpouch", pixelWidth: 12, preserveFrame: true), 0);
        }
        private static void RegisterMaterialStorageCrateV2()
        {
            var crate = new CustomItemInfo
            {
                fullName = Text("materialCrateV2Name"), description = Text("materialCrateV2Description"),
                category = "container", tags = "container", weight = SpatialCatalog.MaterialCrateV2Weight,
                // 穿戴栏位对齐原版材料袋（materialpouch）：ThighB / thighback，视觉偏移 -5。
                usable = false, wearable = true, desiredWearLimb = "ThighB", wearSlotId = "thighback",
                wearableVisualOffset = -5, wearableArmor = SpatialCatalog.MaterialCrateV2Armor,
                wearableHitDurabilityLossMultiplier = 0, value = 0, untradeable = true,
                decayMinutes = 0, decayInfo = 0, rotSpeed = 0, destroyAtZeroCondition = false,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = SpatialCatalog.MaterialCrateV2Capacity,
                    MaxWeightPerItem = SpatialCatalog.MaterialCrateV2MaxItemWeight,
                    EncumbranceReduction = SpatialCatalog.MaterialCrateV2EncumbranceMult,
                    ItemsVisible = false,
                    TagRestriction = MaterialPouchTagRestrictions()
                }
            };
            ItemRegistry.Register(SpatialCatalog.MaterialCrateV2Id, (ItemInfo)crate,
                LoadSprite("material-storage-crate-v2.png", "materialpouch", pixelWidth: 12, preserveFrame: true), 0);
        }
        private static string[] _materialPouchTags;
        internal static string[] MaterialPouchTagRestrictions()
        {
            if (_materialPouchTags == null)
            {
                var prefab = Resources.Load<GameObject>("materialpouch");
                var container = prefab != null ? prefab.GetComponent<Container>() : null;
                _materialPouchTags = container != null && container.tagRestriction != null && container.tagRestriction.Length > 0
                    ? (string[])container.tagRestriction.Clone()
                    : new[] { "material", "bullet" };
            }
            return (string[])_materialPouchTags.Clone();
        }
        private static Sprite RechargerPlaceholder()
        {
            if (ItemRegistry.TryGetIcon("autocharger", out var icon) && icon != null) return icon;
            var prefab = Resources.Load<GameObject>("autocharger") ?? Resources.Load<GameObject>("rechargingstation") ?? Resources.Load<GameObject>("handcrank");
            return prefab != null && prefab.TryGetComponent<SpriteRenderer>(out var renderer) && renderer.sprite != null ? renderer.sprite : NativeSprite("smallbattery");
        }
        private static void RegisterSpatialRecipes()
        {
            AddRecipe(SpatialCatalog.ComponentId, new List<RecipeItem>
            { Material(SpatialCatalog.MembraneId), Material(SpatialCatalog.MembraneId), Tool(DragonQuality), Material(MatterId) });
        }
        private static void RegisterMaterialStorageRecipes()
        {
            AddRecipe(SpatialCatalog.MaterialCrateId, new List<RecipeItem>
            {
                Material("materialpouch"), Material("materialpouch"),
                Material("dden.loongnova.heavy-engineering-component"),
                Material("scrappanel"), Material("scrappanel"),
                Material(SpatialCatalog.MembraneId), Material(SpatialCatalog.MembraneId),
                Material(DisposableSupplyRules.Id), Tool(DragonQuality)
            }, 14);
        }
        private static void RegisterMaterialStorageV2Recipes()
        {
            AddRecipe(SpatialCatalog.MaterialCrateV2Id, new List<RecipeItem>
            {
                Material("dden.loongnova.heavy-engineering-component"), Material("dden.loongnova.heavy-engineering-component"),
                Material(SpatialCatalog.ComponentId), Material(SpatialCatalog.ComponentId),
                Material("materialpouch"), Material("materialpouch"),
                Material(SupplyCrateRules.OpenId),
                Material("flexiglass"), Material("flexiglass"),
                Tool(DragonQuality)
            }, 18);
        }
    }
}
