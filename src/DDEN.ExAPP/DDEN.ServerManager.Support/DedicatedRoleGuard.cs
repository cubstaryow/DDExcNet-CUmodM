using System;
using System.Reflection;
using HarmonyLib;

namespace DDEN.ServerManager.Support
{
    internal static class DedicatedRoleGuard
    {
        internal static Func<bool> Active, ForcedLoad, AllowLoadRun;
        internal static Func<object> GetCameraBody;
        internal static Action<object> SetCameraBody;
        internal static Action HostContinueDirectly;
        internal static Func<object, bool> IsRemoteBody;
        internal static Action<string> Report;
        private sealed class Scope { internal object Previous; }
        internal static void Install(Harmony harmony, MethodInfo loadPrefix, MethodInfo loadGame, MethodInfo fixedUpdate)
        {
            harmony.Patch(loadPrefix, postfix: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(SkipRootBody)));
            harmony.Patch(loadGame, prefix: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(BeginLoad)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(EndLoad)) { priority = Priority.Last });
            harmony.Patch(fixedUpdate, prefix: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(ProtectRemoteBody)) { priority = Priority.First });
        }
        internal static void InstallDedicatedLoadGuard(Harmony harmony, MethodInfo onStartOrLoadClicked, MethodInfo hostBeginLoadRun,
            Func<bool> allowLoadRun, Action hostContinueDirectly)
        {
            AllowLoadRun = allowLoadRun;
            HostContinueDirectly = hostContinueDirectly;
            if (onStartOrLoadClicked != null)
                harmony.Patch(onStartOrLoadClicked, prefix: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(AllowDedicatedLoadClick)));
            if (hostBeginLoadRun != null)
                harmony.Patch(hostBeginLoadRun, prefix: new HarmonyMethod(typeof(DedicatedRoleGuard), nameof(AllowDedicatedHostBeginLoad)));
        }
        private static bool AllowDedicatedLoadClick(bool __0)
        {
            if (Active?.Invoke() != true || !__0) return true;
            if (AllowLoadRun?.Invoke() == true) HostContinueDirectly?.Invoke();
            return false;
        }
        private static bool AllowDedicatedHostBeginLoad()
        {
            if (Active?.Invoke() != true) return true;
            if (AllowLoadRun?.Invoke() == true) HostContinueDirectly?.Invoke();
            return false;
        }
        private static void SkipRootBody(bool __0, ref bool __result)
        {
            // Root save supplies world metadata, not a dedicated host character. MP's original
            // postfix still reads world metadata and loads each STEAM_* character with force=true.
            if (Active() && !ForcedLoad() && __0) __result = false;
        }
        private static void BeginLoad(out Scope __state)
        { __state = Active() ? new Scope { Previous = GetCameraBody() } : null; }
        private static Exception EndLoad(Exception __exception, Scope __state)
        {
            if (__state != null) SetCameraBody(__state.Previous);
            return __exception;
        }
        private static void ProtectRemoteBody()
        {
            if (!Active()) return;
            object body = GetCameraBody();
            if (body != null && IsRemoteBody(body))
            {
                SetCameraBody(null);
                Report?.Invoke(DDEN.ExAPP.ExText.Get("已阻止专服占位角色清理作用于远端玩家；清除遗留相机关联。"));
            }
        }
    }
}
