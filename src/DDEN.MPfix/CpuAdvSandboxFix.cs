using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.MPfix
{
    /// <summary>
    /// 防止 Together 5.5.8 的 CpuAdv（<c>Together.CullWorld</c>）及独立版 <c>CpuOptimizationAdv.CullWorld</c>
    /// 在单人沙盒 / 教程 / 调试图中误卸载物品，并修复 Together 5.5.8 单人模式下
    /// <c>SharedMain.WorldInSimRange</c> 恒返 <c>false</c> 导致地面物品物理关闭、无法拾取互动的问题：
    /// <list type="bullet">
    /// <item>单人模式且处于非普通洞层（<c>WorldGeneration.biomeOverride != None</c>）时绕过 <c>CullWorld</c>，并立刻唤醒已隐藏物体；</item>
    /// <item>在 <c>CullWorld.Flip</c> 准备停用物体前二次拦截：只要物体当前在角色手持/穿戴、容器内、或教程机械臂抓取中，绝不允许被 <c>SetActive(false)</c>；</item>
    /// <item>单人模式下为 <c>Together.SharedMain.WorldInSimRange</c> 提供本地模拟区兜底，并同步恢复沙盒 <c>BuildingEntity</c> 刚体激活状态。</item>
    /// </list>
    /// </summary>
    internal static class CpuAdvSandboxFix
    {
        internal const string PatchLabel = "单人沙盒 CpuAdv 卸载防护";

        private sealed class CullTarget
        {
            internal string TypeName;
            internal MethodInfo RestoreMethod;
            internal FieldInfo EntriesField;
            internal FieldInfo ScannedField;
            internal Type EntryType;
            internal FieldInfo EntryGoField;
        }

        private const float SandboxFallbackRadiusSqr = 128f * 128f;

        private static readonly List<CullTarget> _cullTargets = new List<CullTarget>(2);
        private static Func<Vector2, bool> _posInSimChunk;
        private static Action _noteWindowMoved;
        private static AccessTools.FieldRef<BuildingEntity, Rigidbody2D> _buildingRb;
        private static bool _simRangeHooked;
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
                _cullTargets.Clear();
                _posInSimChunk = null;
                _noteWindowMoved = null;
                _simRangeHooked = false;

                bool error = false;
                TryHookCullWorld(harmony, "Together.CullWorld", ref error);
                TryHookCullWorld(harmony, "CpuOptimizationAdv.CullWorld", ref error);
                if (error) return;

                HookSingleplayerSimRange(harmony);
                HookBuildingEntityUpdate(harmony);

                if (_cullTargets.Count == 0 && !_simRangeHooked)
                {
                    if (!_loggedInstallMiss)
                    {
                        _loggedInstallMiss = true;
                        MPfixPlugin.Log.Debug("[单人沙盒] 当前 Together 未包含 CullWorld（CpuAdv），跳过卸载防护补丁。");
                    }
                    MPfixPlugin.ClearPatchError(PatchLabel);
                    return;
                }

                MPfixPlugin.ClearPatchError(PatchLabel);
                MPfixPlugin.Log.Info("已启用补丁：" + PatchLabel);
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Exception(ex, "补丁失败：" + PatchLabel);
                MPfixPlugin.NotePatchError(PatchLabel, ex.GetType().Name + " · " + ex.Message);
            }
        }

        private static void TryHookCullWorld(Harmony harmony, string typeName, ref bool error)
        {
            Type cullType = Reflect.Type(typeName);
            if (cullType == null) return;

            const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo watching = cullType.GetMethod("Watching", Flags, null, new[] { typeof(WorldGeneration) }, null);
            MethodInfo tick = cullType.GetMethod("Tick", Flags, null, Type.EmptyTypes, null);
            MethodInfo flip = cullType.GetMethod("Flip", Flags);
            MethodInfo restore = cullType.GetMethod("RestoreAndClear", Flags, null, new[] { typeof(string) }, null);
            FieldInfo entries = cullType.GetField("Entries", Flags);
            FieldInfo scanned = cullType.GetField("_scanned", Flags);

            Type entryType = Reflect.Type(typeName + "+Entry")
                ?? cullType.GetNestedType("Entry", BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo entryGo = entryType?.GetField("Go", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            if (watching == null || tick == null || flip == null || flip.GetParameters().Length != 3 || entryGo == null)
            {
                MPfixPlugin.NotePatchError(PatchLabel, typeName + " 签名不匹配");
                MPfixPlugin.Log.Warn("[单人沙盒] " + typeName + " 签名不匹配，卸载防护未启用。");
                error = true;
                return;
            }

            harmony.Patch(watching, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(WatchingPrefix)));
            harmony.Patch(tick, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(TickPrefix)));
            harmony.Patch(flip, prefix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(FlipPrefix)));

            _cullTargets.Add(new CullTarget
            {
                TypeName = typeName,
                RestoreMethod = restore,
                EntriesField = entries,
                ScannedField = scanned,
                EntryType = entryType,
                EntryGoField = entryGo
            });
        }

        private static void HookSingleplayerSimRange(Harmony harmony)
        {
            Type sharedMain = Reflect.Type("Together.SharedMain");
            if (sharedMain == null) return;

            const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo worldInSimRange = sharedMain.GetMethod("WorldInSimRange", Flags, null, new[] { typeof(Vector2) }, null);
            MethodInfo posInSimChunk = sharedMain.GetMethod("PositionIsInSimulatedChunk", Flags, null, new[] { typeof(Vector2) }, null);
            if (worldInSimRange == null || posInSimChunk == null) return;

            _posInSimChunk = (Func<Vector2, bool>)Delegate.CreateDelegate(typeof(Func<Vector2, bool>), posInSimChunk, false);
            if (_posInSimChunk == null) return;

            Type buildingPatch = Reflect.Type("Together.BuildingEntity_Update_MultiplayerPatch");
            MethodInfo noteMoved = buildingPatch?.GetMethod("NoteWindowMoved", Flags, null, Type.EmptyTypes, null);
            if (noteMoved != null)
            {
                _noteWindowMoved = (Action)Delegate.CreateDelegate(typeof(Action), noteMoved, false);
            }

            harmony.Patch(worldInSimRange, postfix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(WorldInSimRangePostfix)));
            _simRangeHooked = true;
        }

        private static void HookBuildingEntityUpdate(Harmony harmony)
        {
            MethodInfo update = typeof(BuildingEntity).GetMethod(
                "Update",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                Type.EmptyTypes,
                null);
            if (update == null) return;

            _buildingRb = AccessTools.FieldRefAccess<BuildingEntity, Rigidbody2D>("rb");
            harmony.Patch(update, postfix: new HarmonyMethod(typeof(CpuAdvSandboxFix), nameof(BuildingEntityUpdatePostfix)));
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

        private static bool IsInSingleplayerSimRange(WorldGeneration world, Vector2 pos)
        {
            if (_posInSimChunk != null && _posInSimChunk(pos)) return true;
            if (world == null || world.biomeOverride == WorldGeneration.OverrideSceneType.None) return false;

            Transform anchor = PlayerCamera.main != null && PlayerCamera.main.body != null
                ? PlayerCamera.main.body.transform
                : (Camera.main != null ? Camera.main.transform : null);
            if (anchor == null) return true;

            Vector3 anchorPos = anchor.position;
            float dx = pos.x - anchorPos.x;
            float dy = pos.y - anchorPos.y;
            return dx * dx + dy * dy <= SandboxFallbackRadiusSqr;
        }

        private static FieldInfo ResolveEntryGoField(object entry)
        {
            Type type = entry.GetType();
            for (int i = 0; i < _cullTargets.Count; i++)
            {
                if (_cullTargets[i].EntryType == type) return _cullTargets[i].EntryGoField;
            }
            return null;
        }

        /// <summary>若沙盒/教程世界里已有被 CullWorld 接管或隐藏的物体，立即全部唤醒并清空跟踪表。</summary>
        internal static void RestoreIfNeeded()
        {
            try
            {
                if (FeatureEnabled && !Mp.IsRunning)
                {
                    _noteWindowMoved?.Invoke();
                }

                if (!BypassWorld(WorldGeneration.world)) return;

                for (int i = 0; i < _cullTargets.Count; i++)
                {
                    CullTarget target = _cullTargets[i];
                    int count = (target.EntriesField?.GetValue(null) as ICollection)?.Count ?? 0;
                    if (count <= 0) continue;

                    target.RestoreMethod?.Invoke(null, new object[] { "mpfix sandbox" });
                    target.ScannedField?.SetValue(null, false);
                    MPfixPlugin.Log.Info($"[单人沙盒] 已恢复 {count} 个被 {target.TypeName} 托管的物体，防止沙盒物品误卸载。");
                }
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
                var go = ResolveEntryGoField(__0)?.GetValue(__0) as GameObject;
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

        private static void WorldInSimRangePostfix(Vector2 pos, ref bool __result)
        {
            try
            {
                WorldGeneration world = WorldGeneration.world;
                if (!CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(
                    FeatureEnabled,
                    Mp.IsRunning,
                    __result,
                    world != null && world.worldExists,
                    world != null && world.generatingWorld))
                {
                    return;
                }

                __result = IsInSingleplayerSimRange(world, pos);
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] WorldInSimRangePostfix 异常：" + ex.Message);
            }
        }

        private static void BuildingEntityUpdatePostfix(BuildingEntity __instance)
        {
            try
            {
                WorldGeneration world = WorldGeneration.world;
                if (__instance == null || !CpuAdvSandboxRules.ShouldSyncSandboxBuildingBody(BypassWorld(world), __instance.ignoreBodyOptimize))
                {
                    return;
                }

                Rigidbody2D rb = _buildingRb != null ? _buildingRb(__instance) : null;
                if (rb == null) return;

                bool inSim = Time.timeScale <= 5f && IsInSingleplayerSimRange(world, (Vector2)__instance.transform.position);
                RigidbodyType2D want = inSim ? RigidbodyType2D.Dynamic : RigidbodyType2D.Static;
                if (rb.bodyType != want) rb.bodyType = want;
                if (inSim && !rb.simulated) rb.simulated = true;
            }
            catch (Exception ex)
            {
                MPfixPlugin.Log.Debug("[单人沙盒] BuildingEntityUpdatePostfix 异常：" + ex.Message);
            }
        }
    }
}
