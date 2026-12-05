using System.Collections.Generic;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 拖动本模组流体容器时，滚轮切换选中槽位，并把当前槽位显示在原版液体提示条上。
    /// 游戏自身不消费滚轮（全程序集没有 mouseScrollDelta / IScrollHandler），
    /// 只有在指针落到可滚动区域（合成面板）时才让路。
    /// </summary>
    [HarmonyPatch(typeof(PlayerCamera), "HandleWhileDragging")]
    internal static class FluidSlotScroll
    {
        private static Item _sessionItem;
        private static float _lastDragAt;

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerCamera __instance, List<RaycastResult> uiCasts)
        {
            if (__instance == null || __instance != PlayerCamera.main) return;
            var held = __instance.dragItem;
            if (!FluidSlots.IsCarrier(held)) { _sessionItem = null; return; }
            // 一次拖动 = 一个会话：倒空当前槽后 Selection 会失效并停住，重新拖动时才落到下一槽
            // （用 0.3s 无调用判为拖拽中断，避免多加一个“拖动开始”补丁）。
            bool newDrag = !ReferenceEquals(_sessionItem, held) || Time.unscaledTime - _lastDragAt > 0.3f;
            _sessionItem = held;
            _lastDragAt = Time.unscaledTime;
            if (newDrag) FluidSlots.EnsureSelection(held);
            if (LiquidTransfer.instance != null || PauseHandler.paused || DdenHub.AnyPanelVisible) return;
            if (OverScrollable(uiCasts)) return;
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) >= 0.1f)
            {
                string picked = FluidSlots.Cycle(held, wheel > 0f ? 1 : -1);
                if (!string.IsNullOrEmpty(picked))
                {
                    __instance.PlayUISound(PlayerCamera.UISoundType.MiniClick);
                    FluidSlotSync.Push(held);
                }
            }
            string text = FluidSlots.Describe(held);
            if (!string.IsNullOrEmpty(text) && __instance.radialText != null) __instance.radialText.text = text;
        }

        private static bool OverScrollable(List<RaycastResult> casts)
        {
            if (casts == null) return false;
            foreach (var cast in casts)
            {
                if (cast.gameObject == null) continue;
                if (cast.gameObject.GetComponentInParent<ScrollRect>() != null) return true;
            }
            return false;
        }
    }
}
