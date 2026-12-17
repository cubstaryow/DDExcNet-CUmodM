using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal static Sprite DroneBodySprite { get; private set; }

        private static void RegisterCompanionDrone()
        {
            DroneBodySprite = LoadSprite("utility-drone.png", "autozoomgoggles", worldLength: DroneCatalog.WorldSize, preserveFrame: true);

            var armPrefab = Resources.Load<GameObject>("armwarmers");
            Sprite wornRef = null;
            if (armPrefab != null)
            {
                var armWearable = armPrefab.GetComponent<Wearable>();
                if (armWearable != null && armWearable.secondaryLimbSprites != null)
                {
                    for (int i = 0; i < armWearable.secondaryLimbSprites.Length; i++)
                    {
                        var candidate = armWearable.secondaryLimbSprites[i];
                        if (candidate != null && candidate.name == "warmerdown")
                        {
                            wornRef = candidate;
                            break;
                        }
                    }
                    if (wornRef == null && armWearable.secondaryLimbs != null)
                    {
                        for (int i = 0; i < armWearable.secondaryLimbs.Length && i < armWearable.secondaryLimbSprites.Length; i++)
                        {
                            if ((armWearable.secondaryLimbs[i] == DroneCatalog.WearLimb || armWearable.secondaryLimbs[i] == "DownArmB")
                                && armWearable.secondaryLimbSprites[i] != null)
                            {
                                wornRef = armWearable.secondaryLimbSprites[i];
                                break;
                            }
                        }
                    }
                }
            }

            Sprite wornSprite = wornRef != null
                ? LoadSprite("utility-drone-worn.png", "armwarmers", wornRef, pivot: wornRef.pivot / wornRef.rect.size, pixelWidth: (int)wornRef.rect.width, preserveFrame: true)
                : LoadSprite("utility-drone-worn.png", "armwarmers", pivot: new Vector2(0.5f, 0.5f), pixelWidth: 4, worldPixelsPerUnit: 8f, preserveFrame: true);

            var info = new CustomItemInfo
            {
                fullName = Text("utilityDroneName"),
                description = Text("utilityDroneDescription"),
                category = "nospawn",
                tags = "equipment,container",
                weight = 1.4f,
                value = 0,
                untradeable = true,
                wearable = true,
                desiredWearLimb = DroneCatalog.WearLimb,
                wearSlotId = DroneCatalog.WearSlotId,
                wearableVisualOffset = 4,
                WornSprite = wornSprite,
                wearableHitDurabilityLossMultiplier = 0,
                destroyAtZeroCondition = false,
                decayInfo = 0,
                rotSpeed = 0,
                usable = false,
                rec = new Recognition(0),
                DropPool = DropPool.None,
                WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = DroneCatalog.Capacity,
                    MaxWeightPerItem = DroneCatalog.MaxWeightPerItem,
                    EncumbranceReduction = 0.5f,
                    ItemsVisible = false,
                    TagRestriction = System.Array.Empty<string>()
                }
            };
            info.AddSpawnComponent<CompanionDrone>();
            ItemRegistry.Register(DroneCatalog.Id, (ItemInfo)info, DroneBodySprite, 0);
        }

        private static void RegisterDroneRecipes()
        {
            AddRecipe(DroneCatalog.Id, new List<RecipeItem>
            {
                Material(ComputeChipId),
                Material(ComputeChipId),
                Material(ElectromagneticDriveId),
                Material(ElectromagneticDriveId),
                Material(EnergyComponentId),
                Material(QuantumRegisterId),
                Material("dden.loongnova.heavy-engineering-component"),
                Material("dden.loongnova.heavy-engineering-component"),
                Tool(DragonQuality)
            }, intelligence: 18);
        }
    }
}
