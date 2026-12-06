using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 自动装填子弹带：只收三种子弹与手枪/步枪弹夹。
    /// </summary>
    public class AmmoBeltRules : MonoBehaviour
    {
        internal static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "9mmround", "556round", "12gauge",
            "smallmagazine", "riflemagazine"
        };

        /// <summary>容量判定容差：浮点误差与 UI 四舍五入的余量（等同约一颗霰弹重量）。</summary>
        internal const float CapacityTolerance = 0.05f;

        internal static bool IsAllowed(Item item)
        {
            return item != null && item.Stats != null && Allowed.Contains(item.id);
        }
    }

    internal static class ContainerItemCache
    {
        private static readonly ConditionalWeakTable<Container, Item> Cache =
            new ConditionalWeakTable<Container, Item>();

        internal static Item Get(Container container)
        {
            if (container == null) return null;
            if (Cache.TryGetValue(container, out Item item)) return item;
            item = container.GetComponent<Item>();
            if (item != null) Cache.Add(container, item);
            return item;
        }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.CanHoldItem))]
    internal static class AmmoBeltCanHoldPatch
    {
        // Together 5.5.x 的 FixInvDrag 也用 Prefix 接管 CanHoldItem（默认优先级）。
        // 显式提高优先级，保证白名单总先于它生效，不依赖插件加载顺序。
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool AmmoBeltOnly(Container __instance, Item item, ref bool __result)
        {
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;

            bool allowed = item != null && AmmoBeltRules.IsAllowed(item);
            bool fits = allowed
                && item.totalWeight <= __instance.maxWeightPerItem
                && __instance.GetHoldingWeight() + item.totalWeight <= __instance.maxWeight + AmmoBeltRules.CapacityTolerance;
            __result = fits;
            if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] CanHold check: item=" + (item != null ? item.id : "null")
                    + " fits=" + fits + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            return false;
        }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.LoadItem))]
    internal static class AmmoBeltLoadPatch
    {
        // 同上：确保拒绝先于 Together 的 SnapOntoContainer 与其它容器的 Prefix 生效。
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool OnlyAllowed(Container __instance, Item item)
        {
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;

            bool allowed = item != null && AmmoBeltRules.IsAllowed(item);
            bool fits = allowed
                && item.totalWeight <= __instance.maxWeightPerItem
                && __instance.GetHoldingWeight() + item.totalWeight <= __instance.maxWeight + AmmoBeltRules.CapacityTolerance;
            if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] LoadItem check: item=" + (item != null ? item.id : "null")
                    + " fits=" + fits + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            return fits;
        }
    }
}