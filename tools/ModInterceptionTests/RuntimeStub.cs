#if !NETFX_RUNTIME
namespace DDEN.ModLoader
{
    // The portable suite validates Cecil/state code only. Runtime detours are covered separately on NetFx.
    internal static class RuntimeHooks
    { internal static void InstallBootstrap(bool verifyIdentity = true) { Bootstrap.Registered = false; throw new System.NotSupportedException("portable-owned-loader"); } }
    internal static class RuntimeConflictMonitor
    { internal static void Install() { } }
}
#endif
