using System;
using System.Collections;
using System.Reflection;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.MPfix
{
    /// <summary>
    /// 防止 Together 5.5.8 的 CpuAdv（<c>Together.CullWorld</c>）在单人沙盒 / 教程 / 调试图中误卸载物品：
    /// <list type="bullet">
    /// <item>单人模式且处于非普通洞层（<c>WorldGeneration.biomeOverride != None</c>）时绕过 <c>CullWorld</c>，并立刻唤醒已隐藏物体；</item>
    /// <item>在 <c>CullWorld.Flip</c> 准备停用物体前二次拦截：只要物体当前在角色手持/穿戴、容器内、或教程机械臂抓取中，绝不允许被 <c>SetActive(false)</c>。</item>
    /// </list>
    /// </summary>
    internal static class CpuAdvSandboxFix
    {
        internal const string PatchLabel = "单人沙盒 CpuAdv 卸载防护";

        private static MethodInfo _watchingMethod;
        private static MethodInfo _tickMethod;
        private static MethodInfo _flipMethod;
        private static MethodInfo _restoreMethod;
        private static FieldInfo _entriesField;
        private static FieldInfo _scannedField;
        private static FieldInfo _entryGoField;
        private static bool _loggedInstallMiss;

        private static bool FeatureEnabled =>
            MPfixPlugin.Active
            && MPfixPlugin.CfgFixCpuAdvSandbox != null
            && MPfixPlugin.CfgFixCpuAdvSandbox.Value;

        internal static void Install(Harmony harmony)
        {
            if (harmony == null) return;
            try
            {
                Type cullType = Reflect.Type("Together.CullWorld");
                if (cullType == null)
                {
                    if (!_loggedInstallMiss)
                    {
                        _loggedInstallMiss = true;
                        MPfixPlugin.Log.Debug("[单人沙盒] 当前 Together 未包含 CullWorld（CpuAdv），跳过卸载防护补丁。");
                    }
                    MPfixPlugin.ClearPatchError(PatchLabel);
                    return;
                }

                const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                _watchingMethod = cullType.GetMethod("Watching", Flags, null, new[] { typeof(WorldGeneration) }, null);
                _tickMethod = cullType.GetMethod("Tick", Flags, null, Type.EmptyTypes, null);
                _flipMethod = cullType.GetMethod("Flip", Flags);
                _restoreMethod = cullType.GetMethod("RestoreAndClear", Flags, null, new[] { typeof(string) }, null);
                _entriesField = cullType.GetField("Entries", Flags);
                _scannedField = cullType.GetField("_scanned", Flags);

                Type entryType = Reflect.Type("Together.CullWorld+Entry")
                    ?? cullType.GetNestedType("Entry", BindingFlags.NonPublic | BindingFlags.Public);
                _entryGoField = entryType?.GetField("Go", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                if (_watchingMethod == null || _tickMethod == null || _flipMethod == null
                    || _flipMethod.GetParameters().Length != 3 || _entryGoField == null)
                {
                    MPfixPlugin.NotePatchError(PatchLabel, "Together.CullWorld 签名不匹配");
                    MPfixPlugin.Log.Warn("[单人沙盒] Together.CullWorld 签名不匹配，卸载防护未启用。");
                    return;
                }

                harmony.Patch(_watchingMethod, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(WatchingPrefix)));
                harmony.Patch(_tickMethod, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(TickPrefix)));
                harmony.Patch(_flipMethod, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(FlipPrefix)));

                MPfixPlugin.ClearPatchError(PatchLabel);
                MPfixPlugin.Log.Info("已启用补丁：" + PatchLabel);
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Exception(ex, "补丁失败：" + PatchLabel);
                MPfixPlugin.NotePatchError(PatchLabel, ex.GetType().Name + " · " + ex.Message);
            }
        }

        private static bool BypassWorld(WorldGeneration world)
        {
            return CpuAdvSandboxRules.ShouldBypassCullWorld(
                FeatureEnabled,
                Mp.IsRunning,
                world != null && world.worldExists,
                world != null && world.generatingWorld,
                world != null ? (int)world.biomeOverride : 0);
        }

        /// <summary>若沙盒/教程世界里已有被 CullWorld 接管或隐藏的物体，立即全部唤醒并清空跟踪表。</summary>
        internal static void RestoreIfNeeded()
        {
            try
            {
                if (!BypassWorld(WorldGeneration.world)) return;
                int count = (_entriesField?.GetValue(null) as ICollection)?.Count ?? 0;
                if (count <= 0) return;

                _restoreMethod?.Invoke(null, new object[] { "mpfix sandbox" });
                _scannedField?.SetValue(null, false);
                MPfixPlugin.Log.Info($"[单人沙盒] 已恢复 {count} 个被 CpuAdv 托管的物体，防止沙盒物品误卸载。");
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] 恢复 CpuAdv 物体失败：" + ex.Message);
            }
        }

        private static bool WatchingPrefix(WorldGeneration world, ref bool __result)
        {
            try
            {
                if (!BypassWorld(world)) return true;
                __result = false;
                return false;
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] WatchingPrefix 异常：" + ex.Message);
                return true;
            }
        }

        private static bool TickPrefix()
        {
            try
            {
                if (!BypassWorld(WorldGeneration.world)) return true;
                RestoreIfNeeded();
                return false;
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] TickPrefix 异常：" + ex.Message);
                return true;
            }
        }

        private static bool FlipPrefix(object __0, bool __1, ref bool __result)
        {
            try
            {
                if (!FeatureEnabled || __1 || __0 == null) return true;
                var go = _entryGoField?.GetValue(__0) as GameObject;
                if (go == null) return true;

                bool hasBodyOrLimb = false;
                bool hasContainer = false;
                Transform root = go.transform;
                for (Transform p = root; p != null; p = p.parent)
                {
                    if (p.GetComponent<Body>() != null || p.GetComponent<Limb>() != null)
                    {
                        hasBodyOrLimb = true;
                        break;
                    }
                    if (p != root && p.GetComponent<Container>() != null)
                    {
                        hasContainer = true;
                    }
                }

                bool tutorialGrabbed = TutorialHandler.main != null && TutorialHandler.main.grabInfo.grabbed == root;
                if (CpuAdvSandboxRules.ShouldBlockDeactivate(
                    FeatureEnabled,
                    BypassWorld(WorldGeneration.world),
                    __1,
                    hasBodyOrLimb,
                    hasContainer,
                    tutorialGrabbed))
                {
                    __result = false;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] FlipPrefix 异常：" + ex.Message);
                return true;
            }
        }
    }
}
