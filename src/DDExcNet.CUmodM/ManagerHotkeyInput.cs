using System;
using BepInEx.Configuration;
using UnityEngine;

namespace DDExcNet.CUmodM
{
    // The manager is a global UI shortcut. Unrelated movement or controller keys
    // must not veto it; explicitly configured keys and keyboard modifiers still do.
    internal sealed class ManagerHotkeyInput
    {
        private static readonly KeyCode[] Modifiers =
        {
            KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftCommand, KeyCode.RightCommand,
            KeyCode.LeftWindows, KeyCode.RightWindows, KeyCode.AltGr
        };
        private bool _latched, _sawHeld;
        private int _lastFrame = -1;
        private double _lastAt = double.NegativeInfinity;
        internal bool HandledPress { get; private set; }

        internal static bool Matches(KeyboardShortcut shortcut, KeyCode pressed, Func<KeyCode, bool> held)
        {
            if (shortcut.MainKey == KeyCode.None || pressed != shortcut.MainKey) return false;
            foreach (KeyCode modifier in shortcut.Modifiers)
                if (!held(modifier)) return false;
            foreach (KeyCode modifier in Modifiers)
            {
                if (!held(modifier) || modifier == shortcut.MainKey) continue;
                bool configured = false;
                foreach (KeyCode required in shortcut.Modifiers)
                    if (required == modifier) { configured = true; break; }
                if (!configured) return false;
            }
            return true;
        }

        internal void ObserveHeld(bool held, bool focused)
        {
            if (!focused) { Release(); return; }
            if (!_latched) return;
            if (held) _sawHeld = true;
            else if (_sawHeld) Release();
            // A GUI-only key press can arrive without the polling backend seeing it.
            // Keep that latch until its KeyUp event, rather than accepting auto-repeat.
        }

        internal bool TryTrigger(KeyboardShortcut shortcut, KeyCode pressed, Func<KeyCode, bool> held,
            bool blocked, int frame, double now, bool freshPress = false)
        {
            // A polled down edge is a new press, even if another GUI consumed the
            // previous KeyUp event. GUI auto-repeat has no such edge.
            if (freshPress) Release();
            if (shortcut.MainKey == KeyCode.None || pressed != shortcut.MainKey || _latched) return false;
            _latched = true; _sawHeld = held(shortcut.MainKey); HandledPress = false;
            if (blocked || !Matches(shortcut, pressed, held) || frame == _lastFrame || now - _lastAt <= .25) return false;
            _lastFrame = frame; _lastAt = now; HandledPress = true;
            return true;
        }

        internal void Release() { _latched = _sawHeld = HandledPress = false; }
    }
}
