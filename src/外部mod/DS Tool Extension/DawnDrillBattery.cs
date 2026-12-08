using System;
using System.Reflection;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using HarmonyLib;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 黎明重构钻机的龙源心量卡装卸支持。
    ///
    /// 两个必须处理的问题：
    /// 1) 装入：原版 BatteryItem.LoadBattery 会拒绝 maxCharge &gt; maxAllowedCharge 的电池，
    ///    而 Large 预设上限 300，龙源心量卡容量 1000 会被直接拒绝。
    /// 2) 取出：原版 UnloadBattery 用 Resources.Load(batteryType) 实例化电池，
    ///    而龙源心量卡是 CCL 自定义物品、没有 Resources 预制体，导致取不出来。
    ///    改用 CCL 的 CustomInstantiate.InstantiateReturn 生成。
    ///
    /// 两处都只对黎明钻机 + 龙源心量卡生效，其它电池仍走原版逻辑。
    /// </summary>
    internal static class DawnDrillBatteryCompat
    {
        internal static bool IsDawnDrill(BatteryItem battery)
        {
            if (battery == null) return false;
            Item owner = battery.GetComponent<Item>();
            return owner != null && owner.id == Plugin.DawnDrillItemId;
        }

        /// <summary>用 CCL 的方式生成一个指定 id 的物品实例（支持自定义物品）。</summary>
        internal static Item SpawnCustomItem(string id, Vector3 position, float condition)
        {
            try
            {
                GameObject go = CustomInstantiate.InstantiateReturn(
                    id, position, Quaternion.identity, condition);
                if (go == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 生成自定义物品失败：" + id);
                    return null;
                }
                return go.GetComponent<Item>();
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] 生成自定义物品异常 (" + id + ")：" + ex.Message);
                return null;
            }
        }
    }

    /// <summary>允许黎明钻机装入龙源心量卡（绕过原版容量上限校验）。</summary>
    [HarmonyPatch(typeof(BatteryItem), nameof(BatteryItem.LoadBattery))]
    internal static class DawnDrillLoadBatteryPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool AllowDragonCell(BatteryItem __instance, Item battery)
        {
            if (!Plugin.IsOn) return true;
            if (__instance == null || battery == null) return true;
            if (battery.id != Plugin.DragonCellId) return true;
            if (!DawnDrillBatteryCompat.IsDawnDrill(__instance)) return true;

            if (__instance.hasBattery) return true;
            if (!(battery.Stats is BatteryInfo info)) return true;

            // 复刻原版流程，跳过 maxCharge > maxAllowedCharge 的比较。
            Sound.Play("batteryinsert", __instance.transform.position);
            __instance.batteryType = battery.id;
            __instance.maxCharge = info.maxCharge;
            __instance.GetComponent<Item>().condition = battery.condition;
            __instance.batteryWasFavourited = battery.favourited;
            UnityEngine.Object.Destroy(battery.gameObject);
            return false;
        }
    }

    /// <summary>修复黎明钻机取出龙源心量卡：原版用 Resources.Load 找不到自定义物品。</summary>
    [HarmonyPatch(typeof(BatteryItem), nameof(BatteryItem.UnloadBattery))]
    internal static class DawnDrillUnloadBatteryPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool UnloadDragonCell(BatteryItem __instance, bool skipSpawn)
        {
            if (!Plugin.IsOn) return true;
            if (__instance == null) return true;
            if (__instance.batteryType != Plugin.DragonCellId) return true;
            if (!DawnDrillBatteryCompat.IsDawnDrill(__instance)) return true;
            if (!__instance.hasBattery) return true;

            Item owner = __instance.GetComponent<Item>();
            if (!skipSpawn)
            {
                // 用 CCL 生成，而不是 Resources.Load。
                Item cell = DawnDrillBatteryCompat.SpawnCustomItem(
                    Plugin.DragonCellId, __instance.transform.position, owner.condition);
                if (cell != null)
                {
                    cell.favourited = __instance.batteryWasFavourited;
                    Body body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                    if (body != null) body.AutoPickUpItem(cell);
                    else cell.transform.position = __instance.transform.position;
                }
                Sound.Play("batteryinsert", __instance.transform.position);
            }

            // 与原版一致地清空状态
            __instance.batteryWasFavourited = false;
            owner.condition = 0f;
            __instance.maxCharge = 0f;
            __instance.batteryType = "";
            return false;

        }
    }
}