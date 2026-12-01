using HarmonyLib;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.SteamBridge
{
    public sealed partial class BridgePlugin
    {
        private Harmony _menuHarmony;
        private static BridgePlugin _menuOwner;
        private int _menuChoice = -1;
        private int _pendingMenuChoice = -1;
        private bool _originalMenuOnly;
        private static string[] MenuTypes => new[] { DDEN.ExAPP.ExText.Get("IP 直连"), "Steam", DDEN.ExAPP.ExText.Get("Steam 转接专服") };

        private void InstallLocalMenu()
        {
            if (_role.Value != "Gateway") return;
            _menuOwner = this;
            _menuHarmony = new Harmony(Guid + ".localmenu");
            _menuHarmony.Patch(Mp.Method("UIMainMenu", "_GUI__DirectConnect"),
                prefix: new HarmonyMethod(typeof(BridgePlugin), nameof(LocalMenu)));
        }

        // Local UI choice only: never change MP transport enums or advertise a new server type.
        private static bool LocalMenu(Rect __0)
        {
            var owner = _menuOwner;
            if (owner == null || owner.Mp == null) return true;
            var steamMenu = owner.Mp.Type("UIMainMenu").GetField("_USE_STEAM_MENU", MpAdapter.All);
            if (owner._menuChoice < 0) owner._menuChoice = (bool)steamMenu.GetValue(null) ? 1 : 0;
            if (Event.current.type == EventType.Layout)
            {
                if (owner._pendingMenuChoice >= 0)
                {
                    owner._menuChoice = owner._pendingMenuChoice; owner._pendingMenuChoice = -1;
                    if (owner._menuChoice < 2) steamMenu.SetValue(null, owner._menuChoice == 1);
                }
                if (owner.Gateway != null) owner._menuChoice = 2;
                owner._originalMenuOnly = owner.Gateway == null && owner.Mp.Running;
            }
            if (owner._originalMenuOnly) return true;
            GUILayout.Label(DDEN.ExAPP.ExText.Get("服务器类型 · 仅本机显示"), DdenUI.Row, GUILayout.Height(24));
            float minimumWidth = DdenUI.Center.CalcSize(new GUIContent(MenuTypes[2])).x + 24;
            bool stacked = __0.width < minimumWidth * 3 + 16;
            float choicesHeight = stacked ? 112 : 32;
            Rect choices = GUILayoutUtility.GetRect(1, choicesHeight, GUILayout.ExpandWidth(true));
            bool enabled = GUI.enabled;
            int choice = owner._menuChoice;
            try
            {
                GUI.enabled = enabled && !owner.Mp.Running && owner.Gateway == null;
                float buttonWidth = stacked ? choices.width : (choices.width - 16) / 3;
                for (int i = 0; i < MenuTypes.Length; i++)
                {
                    var button = new Rect(choices.x + (stacked ? 0 : i * (buttonWidth + 8)),
                        choices.y + (stacked ? i * 40 : 0), buttonWidth, 32);
                    if (DdenUI.Button(button, MenuTypes[i], owner._menuChoice == i)) choice = i;
                }
            }
            finally { GUI.enabled = enabled; }
            if (choice != owner._menuChoice)
            {
                owner._pendingMenuChoice = choice;
            }
            if (owner._menuChoice != 2)
            {
                owner._menuChoice = (bool)steamMenu.GetValue(null) ? 1 : 0;
                return true;
            }
            GUILayout.Space(8);
            Rect content = GUILayoutUtility.GetRect(1, Mathf.Max(100, __0.height - 24 - choicesHeight - 16), GUILayout.ExpandWidth(true));
            owner.DrawPage(content);
            return false;
        }
    }
}
