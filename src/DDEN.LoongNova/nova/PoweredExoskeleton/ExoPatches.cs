using System;
using System.Collections.Generic;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class ExoPatches
    {
        private static bool Assisted(Body body, bool carrying = false)
        {
            if (!ExoFeature.Available) return false;
            try
            {
                var exo = PoweredExoskeleton.Worn(body);
                return exo != null && (carrying ? exo.CarryAssisting(body) : exo.Assisting(body));
            }
            catch (Exception error) { ExoFeature.Fail(error); return false; }
        }

        [HarmonyPatch(typeof(Body), nameof(Body.GetTotalEncumberance)), HarmonyPostfix]
        internal static void Encumbrance(Body __instance, ref float __result)
            => __result = ExoRules.Encumbrance(__result, Assisted(__instance, true));

        /// <summary>
        /// 外骨骼原型作为内置测试物品：耐久恒为 100%。
        /// 受击扣耐久已由 wearableHitDurabilityLossMultiplier=0、爪保护自扣也已在 ExoClawWear 里去掉，
        /// 这里再兜住其它任何会写 condition 的路径（存档读入、模组交互、原版磨损）。
        /// </summary>
        [HarmonyPatch(typeof(Item), "Update"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void PinDurability(Item __instance)
        {
            if (__instance == null || __instance.id != PoweredExoskeleton.ItemId) return;
            if (__instance.condition < 1f) __instance.condition = 1f;
        }

        [HarmonyPatch(typeof(Body), "get_actualMaxSpeed"), HarmonyPostfix]
        internal static void Movement(Body __instance, ref float __result)
            => __result = ExoRules.Movement(__result, Assisted(__instance));

        [HarmonyPatch(typeof(Body), "get_actualMoveForce"), HarmonyPostfix]
        internal static void Force(Body __instance, ref float __result)
            => __result = ExoRules.Movement(__result, Assisted(__instance));

        [HarmonyPatch(typeof(InventorySlot), "get_armPowerMult"), HarmonyPostfix]
        internal static void MuscleForce(InventorySlot __instance, ref float __result)
            // Native arm output caps totalForce at 1. Apply after that cap, once, retaining injuries.
            => __result = ExoRules.MuscleForce(__result, Assisted(__instance.limb != null ? __instance.limb.body : null, true));

        [HarmonyPatch(typeof(Body), nameof(Body.Jump)), HarmonyPrefix]
        internal static void BeforeJump(float ___jumpCooldown, out float __state) => __state = ___jumpCooldown;

        [HarmonyPatch(typeof(Body), nameof(Body.Jump)), HarmonyPostfix]
        internal static void AfterJump(Body __instance, float ___jumpCooldown, float __state)
        {
            // A failed/repeated native jump must not add an impulse. Do not alter the shared
            // actualJumpSpeed getter, which the game also uses for throwing and fall thresholds.
            if (!(___jumpCooldown > __state) || __instance.rb == null || !Assisted(__instance)) return;
            var velocity = __instance.rb.velocity;
            __instance.rb.velocity = new Vector2(velocity.x, ExoRules.JumpSpeed(velocity.y, true));
        }

        [HarmonyPatch(typeof(Limb), nameof(Limb.GetArmorReduction)), HarmonyPostfix]
        private static void BrokenArmor(Limb __instance, ref float __result)
        {
            var exo = PoweredExoskeleton.Worn(__instance.body);
            if (exo == null || exo.Item == null || exo.Item.condition > 0) return;
            // Keep the broken suit so its energy card is recoverable, but do not grant immortal armour.
            // Native wearable extensions define coverage for the whole suit, including hands and feet.
            foreach (var worn in __instance.GetLimbWearables())
                if (worn == exo.Item)
                    __result = ExoRules.Armor(__result, worn.Stats.wearableArmor, true);
        }

        private static Item Exoskeleton(Item a, Item b) => a?.id == PoweredExoskeleton.ItemId ? a
            : b?.id == PoweredExoskeleton.ItemId ? b : null;
        private static bool Compatible(PoweredExoskeleton exo, Item other) => other != null &&
            (other.id == Registration.CellId ? !exo.State.Cell.Loaded : exo.State.Cell.Loaded && WeaponPatches.IsTool(other));

        [HarmonyPatch(typeof(Body), nameof(Body.CanCombine)), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool CanCombine(Item it1, Item it2, ref bool __result)
        {
            var item = Exoskeleton(it1, it2);
            if (item == null) return true;
            __result = Compatible(PoweredExoskeleton.For(item), item == it1 ? it2 : it1);
            return false;
        }
        [HarmonyPatch(typeof(Body), nameof(Body.CombineItems)), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Combine(Body __instance, Item it1, Item it2)
        {
            var item = Exoskeleton(it1, it2);
            if (item == null) return true;
            Interact(PoweredExoskeleton.For(item), item == it1 ? it2 : it1, __instance);
            return false;
        }
        private static void Interact(PoweredExoskeleton exo, Item other, Body body)
        {
            if (!Compatible(exo, other)) return;
            exo.Request(other.id == Registration.CellId ? "load" : "eject", body, other);
        }

        [HarmonyPatch(typeof(PlayerCamera), "TryPerformInventoryAction"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool InventoryAction(PlayerCamera __instance, RaycastResult hit,
            List<RaycastResult> uiCasts, ref bool __result)
        {
            if (__instance.body == null || __instance.dragItem == null || hit.gameObject == null
                || !hit.gameObject.TryGetComponent<InvButton>(out var button) || !button.Overlaps(uiCasts)) return true;
            var target = button.GetItem();
            var dragged = __instance.dragItem;
            if (target == null || target == dragged || target.id != PoweredExoskeleton.ItemId) return true;
            var exo = PoweredExoskeleton.For(target);
            if (!Compatible(exo, dragged)) return true;
            Interact(exo, dragged, __instance.body);
            InventoryActionGuard.MarkHandled();
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ItemHoverDescription)), HarmonyPostfix]
        private static void Hint(Item item, ref (string, string) __result)
        {
            if (item == null || item.id != PoweredExoskeleton.ItemId || !item.Stats.rec.recognizable) return;
            var exo = PoweredExoskeleton.For(item);
            string hint = EquipmentStatusText.Card(!Mp.IsRunning || Mp.IsServer || exo.Known,
                exo.State.Cell.Loaded, exo.State.Cell.Energy, Registration.Text);
            string mode = item.condition <= 0 ? "broken" : exo.Assisting(exo.Owner) ? "active" : "passive";
            __result.Item2 = hint + "\n" + ExoRegistration.Text(mode) + "\n"
                + ExoRegistration.Text("help") + "\n\n" + __result.Item2;
            if (!string.IsNullOrEmpty(exo.Status))
                __result.Item2 = Registration.Text(exo.Status == "timeout" ? "unavailable" : exo.Status) + "\n" + __result.Item2;
        }

        [HarmonyPatch(typeof(Item), nameof(Item.GetItem)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void ItemText(string id, ref ItemInfo __result)
        {
            if (id != PoweredExoskeleton.ItemId || __result == null) return;
            __result.fullName = ExoRegistration.Text("name");
            __result.description = ExoRegistration.Text("description");
        }

        [HarmonyPatch(typeof(Locale), nameof(Locale.LoadLanguage)), HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("net.cucorelib")]
        private static void LanguageLoaded() => ExoRegistration.RefreshText();
    }
}
