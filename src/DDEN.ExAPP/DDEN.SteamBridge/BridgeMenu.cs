using HarmonyLib;
using UnityEngine;

namespace DDEN.SteamBridge
{
    public sealed partial class BridgePlugin
    {
        private Harmony _menuHarmony;
        private static BridgePlugin _menuOwner;
        private int _menuChoice = -1;
        private static readonly string[] MenuTypes = { "IP 直连", "Steam", "Steam 转接专服" };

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
            if (owner.Gateway != null) owner._menuChoice = 2;
            else if (owner.Mp.Running) return true;
            GUILayout.Label("服务器类型 · 仅本机显示");
            bool enabled = GUI.enabled;
            int choice;
            try
            {
                GUI.enabled = enabled && !owner.Mp.Running && owner.Gateway == null;
                choice = GUILayout.Toolbar(owner._menuChoice, MenuTypes, GUILayout.Height(30));
            }
            finally { GUI.enabled = enabled; }
            if (choice != owner._menuChoice)
            {
                owner._menuChoice = choice;
                if (choice < 2) steamMenu.SetValue(null, choice == 1);
            }
            if (owner._menuChoice != 2)
            {
                owner._menuChoice = (bool)steamMenu.GetValue(null) ? 1 : 0;
                return true;
            }
            Rect content = GUILayoutUtility.GetRect(1, Mathf.Max(100, __0.height - 65), GUILayout.ExpandWidth(true));
            owner.DrawPage(content);
            return false;
        }
    }
}
