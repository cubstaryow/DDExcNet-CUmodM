using System;
using System.Collections.Generic;
using System.IO;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ExoRegistration
    {
        private const string ResourceRoot = "nova/PoweredExoskeleton/images/";
        private static bool _registered;
        private static Sprite _helmet, _helmetMilky, _helmetDune;

        internal static Sprite HelmetFor(string nativeName)
        {
            if (nativeName != null && nativeName.StartsWith("milky", StringComparison.OrdinalIgnoreCase)) return _helmetMilky;
            if (nativeName != null && nativeName.StartsWith("dune", StringComparison.OrdinalIgnoreCase)) return _helmetDune;
            return _helmet;
        }

        internal static void Register()
        {
            if (_registered) return;
            var hoodiePrefab = Resources.Load<GameObject>("hoodie");
            var native = hoodiePrefab != null ? hoodiePrefab.GetComponent<Wearable>() : null;
            if (native == null) throw new InvalidOperationException("Exoskeleton: native wearable geometry is unavailable.");
            var character = Resources.Load<GameObject>("Special/Characters/Experiment");
            var nativeBody = character != null ? character.GetComponentInChildren<Body>(true) : null;
            if (nativeBody == null) throw new InvalidOperationException("Exoskeleton: native body geometry is unavailable.");

            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            var info = new CustomItemInfo
            {
                fullName = Text("name"), description = Text("description"),
                category = "nospawn", tags = "equipment", weight = 4f, value = 0,
                rec = new Recognition(0), untradeable = true,
                wearable = true, desiredWearLimb = "UpTorso", wearSlotId = "outertorso",
                wearableVisualOffset = 8, wearableIsolation = 0.1f, wearableArmor = 1f,
                // 内置测试物品：受击不扣耐久（爪保护的自扣也在 ExoClawWear 里关掉，另有一道 condition 兜底）。
                wearableHitDurabilityLossMultiplier = 0f,
                destroyAtZeroCondition = false, decayInfo = 0, decayMinutes = 0, rotSpeed = 0,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0
            };
            info.WornSprite = LoadWorn("exo-torso.png", FindReference(native, "UpTorso"), textures);
            AddLimb(info, native, textures, "DownTorso", "exo-hips.png");
            AddLimb(info, native, textures, "UpArmF", "exo-upperarm.png");
            AddLimb(info, native, textures, "UpArmB", "exo-upperarm.png");
            AddLimb(info, native, textures, "DownArmF", "exo-forearm.png");
            AddLimb(info, native, textures, "DownArmB", "exo-forearm.png");
            // Use actual leg frames; the hoodie thigh canvas extends well beyond the thigh itself.
            // The game's lower-leg names are CrusF/CrusB, not ShinF/ShinB.
            AddBodyLimb(info, nativeBody, textures, "ThighF", "exo-thigh.png");
            AddBodyLimb(info, nativeBody, textures, "ThighB", "exo-thigh.png");
            AddBodyLimb(info, nativeBody, textures, "CrusF", "exo-shin.png");
            AddBodyLimb(info, nativeBody, textures, "CrusB", "exo-shin.png");
            var headReference = FindBodyReference(nativeBody, "Head");
            _helmet = LoadWorn("exo-helmet.png", headReference, textures);
            _helmetMilky = LoadWorn("exo-helmet-milky.png", headReference, textures);
            _helmetDune = LoadWorn("exo-helmet-dune.png", headReference, textures);
            info.MultiWornSprites.Add("Head", _helmet);
            // Claws belong to the native hand/foot limbs; there are no separate claw nodes.
            AddBodyLimb(info, nativeBody, textures, "HandF", "exo-claw.png");
            AddBodyLimb(info, nativeBody, textures, "HandB", "exo-claw.png");
            AddBodyLimb(info, nativeBody, textures, "FootF", "exo-boot.png");
            AddBodyLimb(info, nativeBody, textures, "FootB", "exo-boot.png");
            // One native item owns all extensions, so armor damage uses one shared durability.
            // UpTorso must not also appear in MultiWornSprites, which would count its armor twice.
            info.AddSpawnComponent<PoweredExoskeleton>();
            var iconTexture = LoadTexture("exo-item.png", textures);
            var icon = Sprite.Create(iconTexture, new Rect(0, 0, iconTexture.width, iconTexture.height),
                new Vector2(0.5f, 0.5f), 16f);
            icon.name = "loongnova-exoskeleton-item";
            using (ItemRegistry.BeginOwnerRegistration(LoongNovaPlugin.Guid))
                ItemRegistry.Register(PoweredExoskeleton.ItemId, (ItemInfo)info, icon, 0);
            _registered = true;
        }

        private static void AddLimb(CustomItemInfo info, Wearable native, Dictionary<string, Texture2D> textures,
            string limb, string file)
        {
            info.MultiWornSprites.Add(limb, LoadWorn(file, FindReference(native, limb), textures));
        }

        private static void AddBodyLimb(CustomItemInfo info, Body native, Dictionary<string, Texture2D> textures,
            string limb, string file)
        {
            info.MultiWornSprites.Add(limb, LoadWorn(file, FindBodyReference(native, limb), textures));
        }

        private static Sprite FindBodyReference(Body native, string limb)
        {
            var part = native.LimbByName(limb);
            var renderer = part != null ? part.GetComponent<SpriteRenderer>() : null;
            if (renderer == null || renderer.sprite == null)
                throw new InvalidOperationException("Exoskeleton: missing native body frame for " + limb);
            return renderer.sprite;
        }

        private static Sprite FindReference(Wearable native, string limb)
        {
            for (int i = 0; i < native.secondaryLimbs.Length && i < native.secondaryLimbSprites.Length; i++)
                if (native.secondaryLimbs[i] == limb && native.secondaryLimbSprites[i] != null)
                    return native.secondaryLimbSprites[i];
            throw new InvalidOperationException("Exoskeleton: missing native wearable frame for " + limb);
        }

        private static Sprite LoadWorn(string file, Sprite reference, Dictionary<string, Texture2D> textures)
        {
            var texture = LoadTexture(file, textures);
            // Preserve the native pivot and world-space height; sprite extensions follow native limbs.
            // All pixels are original; no native textures are read, recolored or shipped.
            float ppu = texture.height / reference.bounds.size.y;
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                reference.pivot / reference.rect.size, ppu);
            sprite.name = "loongnova-" + Path.GetFileNameWithoutExtension(file);
            return sprite;
        }

        private static Texture2D LoadTexture(string file, Dictionary<string, Texture2D> textures)
        {
            if (textures.TryGetValue(file, out var cached)) return cached;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            using (var stream = ContentResources.Open(typeof(ExoRegistration).Assembly, ResourceRoot + file))
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                if (!texture.LoadImage(buffer.ToArray())) throw new InvalidDataException(file);
            }
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.name = "loongnova-" + Path.GetFileNameWithoutExtension(file);
            textures.Add(file, texture);
            return texture;
        }

        internal static void RefreshText()
        {
            if (Item.GlobalItems != null && Item.GlobalItems.TryGetValue(PoweredExoskeleton.ItemId, out var global))
                SetText(global);
            if (ItemRegistry.TryGetCustomInfo(PoweredExoskeleton.ItemId, out var custom)) SetText(custom);
        }

        private static void SetText(ItemInfo info)
        {
            if (info == null) return;
            info.fullName = Text("name"); info.description = Text("description");
        }

        internal static string Text(string key)
        {
            bool en = DdenLocalization.Language == DdenLanguage.English;
            switch (key)
            {
                case "name": return en ? "Powered Exoskeleton Prototype" : "动力外骨骼原型";
                case "description": return en
                    ? "Outer-body equipment, 4u. Protects the whole body, including the head, hands, feet and claws. With power: 20u carrying assistance, +15% movement, +20% takeoff speed and +25% muscle output for melee and tools. While intact, takes claw wear from unarmed hits (0.3% durability per hit). Armor and claw protection remain when unpowered. Accepts Dragonheart Energy Cards only. Energy use: 0.1/s while idle, 0.8/s while moving."
                    : "外衣槽装备，自重4u。全身防护，覆盖头部、手足与爪。有电时提供20u承重助力、15%运动助力、20%起跳速度与25%近战及工具肌肉出力。完好时承担徒手命中的爪磨损，每次消耗0.3%耐久；断电仍保留护甲与爪防护。仅接受龙域-龙源心量卡。待机每秒消耗0.1单位能源，移动每秒0.8单位。";
                case "card": return en ? "20u assist · full armor\nJump & muscle assist"
                    : "20u承重 · 全身防护\n跳跃与力量助力";
                case "recipe": return en
                    ? "Prototype equipment; generate it with the item tool. Install a Dragonheart Energy Card; drag a tool onto it to eject the card. No natural drops or crafting recipe yet."
                    : "原型测试装备，使用物品工具生成；安装龙源心量卡，拖入工具卸下能源卡。暂无自然掉落或合成配方。";
                case "active": return en ? "Powered assistance is active" : "动力助力已开启";
                case "passive": return en ? "Passive armor: assistance is inactive" : "被动护甲：助力未启用";
                case "broken": return en ? "Suit broken: armor and assistance are inactive; the energy card can still be removed."
                    : "装备已损坏：护甲和助力失效，仍可卸下能源卡。";
                case "help": return en
                    ? "Drag a Dragonheart Energy Card onto the suit to install it; drag a tool to eject it."
                    : "拖入龙源心量卡安装；拖入工具卸下能源卡。";
                case "disabled": return en ? "Assistance is disabled; the multiplayer host controls this setting."
                    : "助力开关已关闭；多人由主机决定。";
                default: return key ?? string.Empty;
            }
        }
    }
}
