namespace DDEN.ModLoader
{
    // Reflection-only bridge; the ordinary MPreducer plugin has no assembly reference to this patcher.
    public static class RuntimeBridge
    {
        public static int ApiVersion => 1;
        public static bool BootstrapRegistered => Bootstrap.Registered;
        public static void Configure(bool observe, bool scheduling, double budgetMs, int maxDeferredFrames)
            => RuntimeHooks.Configure(observe, scheduling, budgetMs, maxDeferredFrames);
        public static bool SetAllowed(string key, bool allowed) => RuntimeHooks.SetAllowed(key, allowed);
        public static string GetSnapshotJson() => RuntimeHooks.GetSnapshotJson();
        public static void ResetLearning() => RuntimeHooks.ResetLearning();
    }
}
