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

        /// <summary>
        /// 白名单 + 单体重量 + 总重量三项判定（CanHoldItem 与 LoadItem 共用）。
        /// 任一数值为 NaN/Infinity/负数时按"装不下"处理，避免污染容器重量计算。
        /// </summary>
        internal static bool Fits(Container container, Item item)
        {
            if (container == null || item == null) return false;
            if (!IsAllowed(item)) return false;

            float itemWeight = item.totalWeight;
            float maxItemWeight = container.maxWeightPerItem;
            float holdingWeight = container.GetHoldingWeight();
            float maxWeight = container.maxWeight;

            if (float.IsNaN(itemWeight) || float.IsInfinity(itemWeight) || itemWeight < 0f) return false;
            if (float.IsNaN(maxItemWeight) || float.IsInfinity(maxItemWeight) || maxItemWeight < 0f) return false;
            if (float.IsNaN(holdingWeight) || float.IsInfinity(holdingWeight) || holdingWeight < 0f) return false;
            if (float.IsNaN(maxWeight) || float.IsInfinity(maxWeight) || maxWeight < 0f) return false;

            return itemWeight <= maxItemWeight
                && holdingWeight + itemWeight <= maxWeight + CapacityTolerance;
        }
    }

    /// <summary>
    /// 容器 → 其自身 Item 的缓存。
    /// ConditionalWeakTable 在并发 Add 同 key 时会抛异常，故用 GetValue（天然幂等）。
    /// </summary>
    internal static class ContainerItemCache
    {
        private sealed class CacheEntry
        {
            internal Item Item;
        }

        private static readonly ConditionalWeakTable<Container, CacheEntry> Cache =
            new ConditionalWeakTable<Container, CacheEntry>();

        internal static Item Get(Container container)
        {
            if (container == null) return null;

            // CWT 的 value 必须是非 null 对象；缓存失效（Unity 对象被销毁）时重新解析。
            CacheEntry entry = Cache.GetValue(container,
                c => new CacheEntry { Item = c.GetComponent<Item>() });

            if (entry.Item == null)
                entry.Item = container.GetComponent<Item>();

            return entry.Item;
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
            if (!Plugin.IsOn) return true;
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;

            __result = AmmoBeltRules.Fits(__instance, item);
            if (Plugin.IsDebug)
                Plugin.LogInfo("[DS Tool Extension] CanHold check: item=" + (item != null ? item.id : "null")
                    + " fits=" + __result + " total=" + (item != null ? item.totalWeight : 0f)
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
            if (!Plugin.IsOn) return true;
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;

            bool fits = AmmoBeltRules.Fits(__instance, item);
            if (Plugin.IsDebug)
                Plugin.LogInfo("[DS Tool Extension] LoadItem check: item=" + (item != null ? item.id : "null")
                    + " fits=" + fits + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            return fits;
        }
    }
}