using System;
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
            if (string.IsNullOrWhiteSpace(id)) return null;
            // condition 必须是 0..1 的有限值，否则物品生成后耐久会变成 NaN。
            if (float.IsNaN(condition) || float.IsInfinity(condition)) condition = 0f;
            condition = Mathf.Clamp01(condition);
            try
            {
                GameObject go = CustomInstantiate.InstantiateReturn(
                    id, position, Quaternion.identity, condition);
                if (go == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 生成自定义物品失败：" + id);
                    return null;
                }
                Item item = go.GetComponent<Item>();
                if (item == null)
                {
                    UnityEngine.Object.Destroy(go);
                    Plugin.LogWarning("[DS Tool Extension] 自定义物品没有 Item 组件：" + id);
                    return null;
                }
                return item;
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
            Item owner = __instance.GetComponent<Item>();
            if (owner == null || float.IsNaN(info.maxCharge) || float.IsInfinity(info.maxCharge) ||
                info.maxCharge <= 0f || float.IsNaN(battery.condition) || float.IsInfinity(battery.condition))
                return true;

            // 复刻原版流程，跳过 maxCharge > maxAllowedCharge 的比较。
            try { Sound.Play("batteryinsert", __instance.transform.position); }
            catch { }
            __instance.batteryType = battery.id;
            __instance.maxCharge = info.maxCharge;
            owner.condition = battery.condition;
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
            if (owner == null) return true;

            if (!skipSpawn)
            {
                // 先成功生成电池，再清空钻机状态；生成失败时保留已安装电池，避免资源丢失。
                if (float.IsNaN(owner.condition) || float.IsInfinity(owner.condition)) return false;

                Item cell = DawnDrillBatteryCompat.SpawnCustomItem(
                    Plugin.DragonCellId, __instance.transform.position, owner.condition);
                if (cell == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 龙源心量卡未能生成，已保留钻机内电池状态。");
                    return false;
                }

                cell.favourited = __instance.batteryWasFavourited;

                // 必须使用这件钻机所属玩家，而不是 PlayerCamera.main（主机处理远端请求时会指向主机）。
                Body body = owner.GetComponentInParent<Body>();
                if (body != null)
                {
                    try { body.AutoPickUpItem(cell); }
                    catch
                    {
                        if (cell != null && cell.GetComponentInParent<Body>() != body)
                            cell.transform.position = __instance.transform.position;
                    }
                }
                else
                {
                    cell.transform.position = __instance.transform.position;
                }

                try { Sound.Play("batteryinsert", __instance.transform.position); }
                catch { }
            }

            // 与原版一致地清空状态；skipSpawn 用于游戏内部明确要求不生成电池的路径。
            __instance.batteryWasFavourited = false;
            owner.condition = 0f;
            __instance.maxCharge = 0f;
            __instance.batteryType = "";
            return false;

        }
    }
}