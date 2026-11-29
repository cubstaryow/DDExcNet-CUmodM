using System;

namespace DDEN.Shared
{
    internal static class Reflect { internal static Type Type(string name) => System.Type.GetType(name); }
}

namespace UnityEngine
{
    // Pure clock boundary; the test never loads Unity or the game.
    internal static class Time
    {
        internal static int Frame = 1, Reads;
        internal static double Now = 1;
        public static int frameCount { get { Reads++; return Frame; } }
        public static double realtimeSinceStartupAsDouble { get { Reads++; return Now; } }
        public static float unscaledDeltaTime { get { Reads++; return .016f; } }
        internal static void Next() { Frame++; Now += 1; }
    }
}
