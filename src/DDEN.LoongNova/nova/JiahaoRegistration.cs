using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal const string JiahaoId = JiahaoItemAlias.CanonicalId;
        private static void RegisterJiahao()
        {
            var hoodie = Resources.Load<GameObject>("hoodie");
            var native = hoodie.GetComponent<Wearable>();
            var info = new CustomItemInfo
            {
                fullName = Text("jiahaoName"), description = Text("jiahaoDescription"),
                category = "nospawn", tags = "equipment,container", weight = 0.8f, value = 60,
                wearable = true, desiredWearLimb = "UpTorso", wearSlotId = "outertorso",
                wearableVisualOffset = 8, wearableIsolation = 0.6f, wearableArmor = 0.25f,
                wearableHitDurabilityLossMultiplier = 0, destroyAtZeroCondition = false,
                rotSpeed = 0, decayMinutes = 0, decayInfo = 0,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0,
                Container = new ContainerProperties
                {
                    Capacity = 20, MaxWeightPerItem = 20, EncumbranceReduction = 0.9f,
                    ItemsVisible = false
                }
            };
            // Keep each native limb's pivot/scale; user-editable files never get resized.
            var sprites = new Dictionary<string, Sprite>();
            var files = new Dictionary<string, string>
            {
                ["hoodieup"] = "hoodie/dden-hoodieup.png", ["hoodiedown"] = "hoodie/dden-hoodiedown.png",
                ["hoodiearmup"] = "hoodie/dden-hoodiearmup.png", ["hoodiearmdown"] = "hoodie/dden-hoodiearmdown.png",
                ["hoodiehand"] = "hoodie/dden-hoodiehand.png", ["hoodiethigh"] = "hoodie/dden-hoodiethigh.png"
            };
            for (int i = 0; i < native.secondaryLimbs.Length; i++)
            {
                var reference = native.secondaryLimbSprites[i];
                if (!sprites.TryGetValue(reference.name, out var sprite))
                {
                    sprite = LoadSprite(files[reference.name], "hoodie", reference,
                        pivot: reference.pivot / reference.rect.size,
                        pixelWidth: (int)reference.rect.width, preserveFrame: true);
                    sprites.Add(reference.name, sprite);
                }
                if (native.secondaryLimbs[i] == info.desiredWearLimb) info.WornSprite = sprite;
                else info.MultiWornSprites[native.secondaryLimbs[i]] = sprite;
            }
            info.AddSpawnComponent<JiahaoOutfit>();
            ItemRegistry.Register(JiahaoId, (ItemInfo)info,
                LoadSprite("hoodie/dden-hoodie-item.png", "hoodie", preserveFrame: true), 0);
        }
    }
}
