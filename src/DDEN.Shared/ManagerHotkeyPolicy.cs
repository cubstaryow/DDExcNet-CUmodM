using System;
using UnityEngine;

namespace DDEN.Shared
{
    public static class ManagerHotkeyPolicy
    {
        // 顺序 = 「不撞全屏/系统键」优先：F11 是 Windows/Unity 的全屏·最大化键，
        // 放在最后仅作兜底；F12 是调试器/录屏常用键，不参与自动挑选。
        private static readonly KeyCode[] Candidates =
        {
            KeyCode.F10, KeyCode.F9, KeyCode.F8, KeyCode.F7, KeyCode.F6,
            KeyCode.F5, KeyCode.F4, KeyCode.F3, KeyCode.F2, KeyCode.F1, KeyCode.F11
        };

        /// <summary>
        /// 管理器热键策略。三条硬约束：
        /// · 只绑单键（组合键一律收敛成主键）；
        /// · 绝不为空（None 自动落到一个空闲键，通常是 F10）；
        /// · 自动换键跳过 F12，并优先避开被系统占用的 F11。
        /// </summary>
        public static KeyCode Choose(KeyCode current, bool modified, bool autoFix, Func<KeyCode, bool> occupied)
        {
            Func<KeyCode> pickFree = () =>
            {
                foreach (KeyCode candidate in Candidates)
                    if (!occupied(candidate)) return candidate;
                return KeyCode.F10;      // 全都占用时宁可用 F10，也不写空
            };

            if (current == KeyCode.None) return pickFree();
            if (modified) return current;                       // 组合键收敛为主键，修饰键由上层丢弃
            if (current == KeyCode.F12) return pickFree();       // F12 留给调试器/录屏，即便关掉自动换键也不留
            if (!occupied(current) || !autoFix) return current;
            return pickFree();
        }
    }
}
