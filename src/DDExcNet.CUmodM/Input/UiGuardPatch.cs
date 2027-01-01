using System;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDExcNet.CUmodM
{
    // 原版 HandleAttacks 和 Together 本地输入采样都通过此入口读取攻击键。
    [HarmonyPatch(typeof(KeyBinds), nameof(KeyBinds.GetBind))]
    internal static class PanelAttackGuard
    {
        private static PanelMouseState _state;

        internal static void Update(bool modal)
        {
            if (!modal && !_state.Active) return;
            _state.Observe(modal, Input.GetKey);
        }

        internal static void Reset() => _state = default;

        private static void Postfix(string __0, ref KeyCode __result)
        {
            if (_state.Active && __0 == "attack" && _state.Blocks(__result))
                __result = KeyCode.None;
        }
    }

    /// <summary>
    /// 主菜单的按钮不是 uGUI Button，而是 <c>AdaptiveButton.Update()</c> 里直接读
    /// <c>Input.GetMouseButtonDown(0)</c> 再调 <c>Clicked()</c> —— 这条路既不经过 EventSystem，
    /// 也不吃 uGUI 遮罩，所以之前两种拦截都拦不住。
    /// 这里在 <c>Clicked()</c> 上加前缀：DDEN 面板显示期间直接返回 false，点不到「开始 / 退出」。
    /// </summary>
    [HarmonyPatch(typeof(AdaptiveButton), "Clicked")]
    internal static class AdaptiveButton_ClickGuard
    {
        private static float _lastLogAt = -99f;

        private static bool Prefix(AdaptiveButton __instance)
        {
            try
            {
                if (!DdenHub.AnyPanelVisible) return true;
                if (!HubPlugin.CfgModalBlocker.Value) return true;

                // 只有「这一下确实点在面板里」才拦。面板若被误开（例如系统合成的 F11
                // 把面板打开），绝不能因此把主菜单按钮整片打死 —— 那会表现成
                // 「卡在开始画面点不动」。点在面板外时照常放行。
                Rect panel = HubPlugin.PanelScreenRect;
                if (panel.width <= 0f || panel.height <= 0f) return true;
                Vector3 mouse = Input.mousePosition;
                if (mouse.x < panel.xMin || mouse.x > panel.xMax) return true;
                float y = Screen.height - mouse.y;      // Input 原点在左下，IMGUI 在左上
                if (y < panel.yMin || y > panel.yMax) return true;

                if (Time.unscaledTime - _lastLogAt > 1f)
                {
                    _lastLogAt = Time.unscaledTime;
                    string action = "?";
                    try { action = __instance.action.ToString(); } catch { /* ignored */ }
                    HubPlugin.Log.Info($"[UIGuard] 点击落在面板内，已拦截菜单按钮（{action}）");
                }
                return false;
            }
            catch (Exception ex)
            {
                HubPlugin.Log.Debug("UIGuard 前缀异常：" + ex.Message);
                return true;
            }
        }
    }
}
