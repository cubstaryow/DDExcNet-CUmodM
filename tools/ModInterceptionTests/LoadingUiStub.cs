using System;

namespace DDEN.ModLoader
{
    // A hard safety boundary for offline tests: never compile or call the native window.
    internal static class NativeLoadingWindow
    {
        internal static int Attempts;
        internal static void Run(Func<LoadingProgressSnapshot> capture) { Attempts++; }
    }
}
