using System;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 游戏内可见的两处槽位反馈：
    /// ① 转移滑条的颜色取“选中槽液体自身的颜色”，而不是整罐混合液的平均色；
    /// ② 物品信息里追加一行槽位摘要，格式沿用原版液体行（同色域、同液体图标、同 mL 单位）。
    /// </summary>
    internal static class FluidVisualPatches
    {
        [HarmonyPatch(typeof(LiquidTransfer), "Update")]
        internal static class TransferBarColor
        {
            [HarmonyPostfix, HarmonyPriority(Priority.Last)]
            private static void Postfix(LiquidTransfer __instance)
            {
                if (__instance == null || __instance.amountBar == null) return;
                string liquidId = FluidSlots.Selected(FluidSlots.Carrier(__instance.transferFrom));
                if (string.IsNullOrEmpty(liquidId)) return;
                __instance.amountBar.color = FluidSlots.LiquidColor(liquidId);
                // 原版的 ml 按「整罐总量 × 滑条比例」算，选槽后可能超过该槽实际量；
                // 这里收到该槽可倒的量，并同步改掉滑条旁的数字，避免「显示能倒 300、实际只倒 120」。
                float available = __instance.transferFrom != null ? __instance.transferFrom.AmountOf(liquidId) : 0f;
                if (__instance.ml > available)
                {
                    __instance.ml = available;
                    if (__instance.amountText != null) __instance.amountText.text = ">" + Mathf.RoundToInt(available) + "mL";
                }
            }
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ItemHoverDescription))]
        internal static class SlotLine
        {
            [HarmonyPostfix, HarmonyPriority(Priority.Last)]
            private static void Postfix(Item item, ref (string, string) __result)
            {
                if (!FluidSlots.IsCarrier(item) || item.Stats == null || !item.Stats.rec.recognizable) return;
                string lines = FluidSlots.SlotLines(item);
                if (string.IsNullOrEmpty(lines)) return;
                __result.Item2 = lines + "\n\n" + __result.Item2;
            }
        }
    }
}
