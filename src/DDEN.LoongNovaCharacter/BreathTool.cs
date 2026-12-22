using System;
using System.Collections.Generic;
using CUCharacterLib;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    /// <summary>
    /// LoongNova content for the dragonkin trait item: the real CCL item definition, qualities, tool stats and
    /// icon stay here (item registration belongs to CCL). Lifecycle (authority ensure/equip, owner-only use,
    /// deferred re-equipping, player-panel check, cleanup) is delegated to CUCharacterLib's CharacterBoundItems.
    /// </summary>
    internal static class BreathTool
    {
        internal const string Id = "dden.loongnova.character-breath";
        internal const string SlotId = "dragonkin_breath";
        private static bool _registered;
        private static Sprite _icon;

        internal static void Register()
        {
            if (_registered) return;
            try
            {
                _icon = ResolveDragonSprite();
                var info = new CustomItemInfo
                {
                    fullName = "龙裔特质 / Dragonkin Trait",
                    description = "龙裔自身即无尽的可龙化、可熔炼、热源、可捶打与可切割；龙的爪子向来如此。\nThe dragonkin's own trait: infinite dragonization, smelting, heat, hammering and cutting; a dragon's claws were always thus.\n仅龙裔本人可用，佩戴于专属槽位。\n可龙化 100000 / 可熔炼 500 / 热源 500 / 可捶打 100000 / 可切割 100000",
                    category = "tool",
                    tags = "tool",
                    slotRotation = 0f,
                    // Worn trait/tool item: never a right-click consumable. CCL's Tool defaults assign an attack
                    // useAction; keeping usable/usableWithLMB false prevents body.UseItem from firing it on the
                    // custom wear slot (right-click previously made the item vanish and be reissued by bound-item recovery).
                    usable = false,
                    usableOnLimb = false,
                    usableWithLMB = false,
                    autoAttack = false,
                    destroyAtZeroCondition = false,
                    combineable = false,
                    weight = 0f,
                    scaleWeightWithCondition = false,
                    value = 0,
                    untradeable = true,
                    rec = new Recognition(5),
                    wearable = true,
                    desiredWearLimb = "UpTorso",
                    wearSlotId = SlotId,
                    wearableVisualOffset = -1000,
                    wearableHitDurabilityLossMultiplier = 0f,
                    WornSprite = _icon,
                    Tool = new ToolProperties
                    {
                        Damage = 12f,
                        StructuralDamage = 12f,
                        AttackCooldownMultiplier = 0.8f,
                        Distance = 2.5f,
                        KnockBack = 150f,
                        Cooldown = 0.4f,
                        StaminaUse = 0.3f,
                        ConditionLossOnHit = 0f,
                        AttackAnimation = "SwingAnim",
                        PhysicalSwing = true,
                        Volume = 0.4f,
                        RotateAmount = 10f
                    },
                    qualities = new List<CraftingQuality>
                    {
                        new CraftingQuality("loongnova.dragonization", 100000f),
                        new CraftingQuality("loongnova.smelting", 500f),
                        new CraftingQuality("heatsource", 500f),
                        new CraftingQuality("hammering", 100000f),
                        new CraftingQuality("cutting", 100000f)
                    },
                    DropPool = DropPool.None,
                    WorldSpawnPerChunk = 0
                };
                ItemRegistry.Register(Id, info, _icon);
                if (!CharacterBoundItems.Register(new BoundItemDefinition
                {
                    CharacterId = Content.CharacterId, BindingId = "dragon-breath", ItemId = Id, SlotId = SlotId,
                    Kind = BindingKind.Intrinsic, AllowCrafting = true, AllowIngredientConsumption = false,
                    InfiniteDurability = true, PreventManualRemoval = true
                })) throw new InvalidOperationException("Duplicate dragon-breath binding or wearable slot.");
                CharacterCapabilities.RegisterAbility(Content.CharacterId, "bound-item:" + Id, "龙裔特质：真实 CCL 工具物品，自定义槽位佩戴，仅本人可用，专属槽位绑定（由 CUCharacterLib 管理）。");
                _registered = true;
                Traits.Once("breath-tool-register", "registered real dragonkin trait item '" + Id + "' with CCL; lifecycle delegated to CUCharacterLib.CharacterBoundItems.");
            }
            catch (Exception ex)
            {
                Traits.Log?.LogError("[DDEN.LoongNovaCharacter] dragonkin trait registration failed: " + ex);
            }
        }

        /// <summary>Use LoongNova's "龙" item sprite (dragon_cloud.png), embedded as fallback.</summary>
        private static Sprite ResolveDragonSprite()
        {
            try
            {
                var sprite = AssetLoader.GetCachedSprite("dden.loongnova.dragon");
                if (sprite == null)
                {
                    var prefab = Resources.Load<GameObject>("dden.loongnova.dragon");
                    if (prefab != null)
                    {
                        var renderer = prefab.GetComponent<SpriteRenderer>();
                        if (renderer != null) sprite = renderer.sprite;
                    }
                }
                if (sprite == null)
                    sprite = AssetLoader.LoadEmbeddedSprite("DDEN.LoongNovaCharacter.assets.dragon_cloud.png", 8f, typeof(BreathTool).Assembly);
                if (sprite != null) Traits.Once("breath-icon", "dragonkin trait icon uses LoongNova dragon sprite '" + sprite.name + "'.");
                return sprite;
            }
            catch (Exception ex)
            {
                Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] dragon sprite lookup failed: " + ex.GetBaseException().Message);
                return null;
            }
        }
    }
}
