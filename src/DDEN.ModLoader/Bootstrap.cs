using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Mono.Cecil;

namespace DDEN.ModLoader
{
    // BepInEx 5.x patcher contract. This type must not reference Unity in fields or signatures.
    public static class Bootstrap
    {
        private static bool _initialized;
        private static bool _injected, _engineReadyAttempted;
        private static BepInEx.Logging.ManualLogSource _log;
        internal static bool Registered;
        internal static string Problem = "";
        public static IEnumerable<string> TargetDLLs => new[] { "UnityEngine.CoreModule.dll" };
        public static void Patch(AssemblyDefinition assembly)
        {
            try
            {
                _injected = EntryPointInjector.TryInject(assembly, out string reason);
                if (!_injected) Problem = reason;
            }
            catch (Exception error) { Problem = "entrypoint_unavailable:" + error.GetType().Name; }
        }
        public static void Initialize()
        {
            _initialized = true;
            try { LoadingProgress.Start(); } catch { }
            try { LoadingLogListener.Attach(); } catch { }
        }

        // Loading managed Unity assemblies does NOT mean their native calls are ready.
        // Finish must remain metadata/state-only: no Harmony, Unity or RuntimeHooks access.
        public static void Finish()
        {
            if (!_initialized) Problem = "initializer_not_called";
            else if (!_injected && string.IsNullOrEmpty(Problem)) Problem = "entrypoint_not_injected";
        }

        // The Cecil trampoline invokes this only after Chainloader.Initialize returns successfully,
        // before Chainloader.Start creates the first plugin. Never inline runtime work into preloading.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void OnEngineReady()
        {
            if (!_initialized || !_injected || _engineReadyAttempted) return;
            _engineReadyAttempted = true;
            try { LoadingProgress.EngineReady(); } catch { }
            try { RuntimeConflictMonitor.Install(); } catch { }
            try { RuntimeHooks.InstallBootstrap(); }
            catch (Exception error)
            {
                Problem = "bootstrap_unavailable:" + error.GetType().Name;
                try { (_log ?? (_log = BepInEx.Logging.Logger.CreateLogSource("MPreducer Bootstrap"))).LogWarning(Problem); } catch { }
            }
        }
    }
}
