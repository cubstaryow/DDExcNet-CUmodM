using System;
using UnityEngine;

namespace DDExcNet.CUmodM
{
    internal struct PanelMouseState
    {
        private bool _modal;
        private int _held;
        public bool Active => _modal || _held != 0;

        // 关闭后只等待面板内按下的鼠标键释放，避免按住鼠标关窗后连续挖掘。
        public void Observe(bool modal, Func<KeyCode, bool> held)
        {
            int mask = 0;
            for (int i = 0; i <= KeyCode.Mouse6 - KeyCode.Mouse0; i++)
                if ((modal || (_held & (1 << i)) != 0) && held(KeyCode.Mouse0 + i))
                    mask |= 1 << i;
            _held = mask;
            _modal = modal;
        }

        public bool Blocks(KeyCode key) => key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6
            && (_modal || (_held & (1 << (key - KeyCode.Mouse0))) != 0);
    }
}
