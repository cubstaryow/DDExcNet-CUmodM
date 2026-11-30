using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal const string ShieldId = "dden.loongnova.blast-shield";
        internal static Sprite ShieldItemSprite, ShieldHeldSprite, ShieldGuardSprite;
        private static void RegisterShield()
        {
            // User artwork: 18x44 held/guard, grip at the left handle centre (6.5,19.5) from top left.
            ShieldHeldSprite = LoadSprite("blast-shield-held.png", "wrench", pivot: new Vector2(6.5f/18,24.5f/44),
                worldLength: 4.8f, preserveFrame: true);
            ShieldGuardSprite = LoadSprite("blast-shield-guard.png", "wrench", pivot: new Vector2(6.5f/18,24.5f/44), worldLength: 4.8f, preserveFrame: true);
            ShieldItemSprite = LoadSprite("blast-shield.png", "wrench", worldLength: 4.8f, preserveFrame: true);
            var info = new CustomItemInfo
            {
                fullName = Text("shieldName"), description = Text("shieldDescription"),
                category = "tool", tags = "tool", weight = 6, value = 50, untradeable = false,
                onlyHoldInHands = false, slotRotation = 0, usable = true, usableWithLMB = true,
                autoAttack = false, rotSpeed = 0, destroyAtZeroCondition = false,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0, useAction = BlastShield.Strike
            };
            info.AddSpawnComponent<BlastShield>();
            info.AddSpawnComponent<MicroSpaceCrate>();
            ItemRegistry.Register(ShieldId, (ItemInfo)info, ShieldItemSprite, 0);
        }
    }
}
