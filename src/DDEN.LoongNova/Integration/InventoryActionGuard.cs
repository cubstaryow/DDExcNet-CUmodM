using System;
using HarmonyLib;

namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class InventoryActionGuard
    {
        [ThreadStatic] private static bool _handled;

        internal static bool Handled => _handled;
        internal static void MarkHandled() => _handled = true;
        internal static void Reset() => _handled = false;

        [HarmonyPatch(typeof(PlayerCamera), "TryPerformInventoryAction"), HarmonyFinalizer]
        private static void Finalizer() => _handled = false;
    }
}
