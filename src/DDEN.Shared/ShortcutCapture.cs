using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace DDEN.Shared
{
    internal sealed class ShortcutCapture
    {
        private static readonly KeyCode[] Modifiers =
        {
            KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftCommand, KeyCode.RightCommand,
            KeyCode.LeftWindows, KeyCode.RightWindows, KeyCode.AltGr
        };
        private static readonly KeyCode[] MainKeys = Array.FindAll((KeyCode[])Enum.GetValues(typeof(KeyCode)),
            key => key != KeyCode.None && (key < KeyCode.Mouse0 || key > KeyCode.Mouse6)
                && Array.IndexOf(Modifiers, key) < 0);

        private readonly List<KeyCode> _pressed = new List<KeyCode>();

        // A held flag alone can be stale after switching windows. Require a fresh
        // press during this capture, including presses in the main key's frame.
        internal bool TryRead(Func<KeyCode, bool> down, Func<KeyCode, bool> held, out KeyboardShortcut shortcut)
        {
            foreach (var modifier in Modifiers)
            {
                if (!held(modifier)) _pressed.Remove(modifier);
                else if (down(modifier) && !_pressed.Contains(modifier)) _pressed.Add(modifier);
            }
            foreach (var key in MainKeys)
            {
                if (!down(key)) continue;
                shortcut = new KeyboardShortcut(key, _pressed.ToArray());
                return true;
            }
            shortcut = default;
            return false;
        }
    }
}
