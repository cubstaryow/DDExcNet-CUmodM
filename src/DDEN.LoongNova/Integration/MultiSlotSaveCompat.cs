using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CUCoreLib.Saving;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 修复 Together 5.5.8–5.5.9 多槽位（mp_host_save / mp_debug_save / PinFolder / UsesSlotLayout）及 QoL 1.1.9 多存档槽位下
    /// 龙源心量卡等通过 CUCoreLib <see cref="IItemSaveProvider"/> 持久化的数据丢失问题。
    /// </summary>
    internal static class MultiSlotSaveCompat
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private static Type _netType;
        private static Type _savesystemPatchType;
        private static Type _scavPlayerType;
        private static Type _krokScopeType;
        private static MethodInfo _replacementPathMethod;
        private static PropertyInfo _netIsRunning;
        private static PropertyInfo _netIsClient;
        private static PropertyInfo _sessionSaveFolder;
        private static PropertyInfo _mpSaveFolder;
        private static PropertyInfo _hostSaveFolder;
        private static PropertyInfo _vanillaSaveFolder;
        private static FieldInfo _saveDataPathReplacement;
        private static FieldInfo _inDebugMap;
        private static FieldInfo _localPlayerField;
        private static MethodInfo _getPersistentIdMethod;

        private static Type _mpSaveBundleType;
        private static Type _qolMpCompatType;
        private static MethodInfo _getBundlePathMethod;
        private static MethodInfo _tryGetExpectedHostIdMethod;
        private static MethodInfo _captureItemProvidersMethod;
        private static MethodInfo _applyItemProvidersMethod;
        private static MethodInfo _executeDeferredMethod;
        private static ConstructorInfo _restoreContextCtor;

        internal static void Install(Harmony harmony)
        {
            if (harmony == null) return;
            try
            {
                ResolveCUCoreLib();
                ResolveTogether();
                PatchCUCoreLibScope(harmony);
                PatchQoLMultiSlot(harmony);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("MultiSlotSaveCompat unavailable: " + error.GetBaseException().Message);
            }
        }

        private static void ResolveCUCoreLib()
        {
            var coordinatorType = Reflect.Type("CUCoreLib.Saving.SaveCoordinator");
            var bridgeType = Reflect.Type("CUCoreLib.Networking.MultiplayerBridge");
            _krokScopeType = bridgeType?.Assembly.GetType("CUCoreLib.Networking.KrokMpSaveScope", false);
            _captureItemProvidersMethod = coordinatorType?.GetMethod("CaptureItemProviders", All);
            _applyItemProvidersMethod = coordinatorType?.GetMethod("ApplyItemProviders", All);
            _executeDeferredMethod = typeof(SaveRestoreContext).GetMethod("ExecuteDeferred", All);
            _restoreContextCtor = typeof(SaveRestoreContext).GetConstructor(All, null,
                new[] { typeof(Body), typeof(PlayerCamera), typeof(WorldGeneration) }, null);
        }

        private static void ResolveTogether()
        {
            _netType = Reflect.Type("Together.Net");
            _savesystemPatchType = Reflect.Type("Together.SavesystemPatch");
            _scavPlayerType = Reflect.Type("Together.ScavPlayer");
            _netIsRunning = _netType?.GetProperty("IsRunning", All);
            _netIsClient = _netType?.GetProperty("IsClient", All);
            _replacementPathMethod = _savesystemPatchType?.GetMethod("ReplacementFor_Application_persistentDataPath", All);
            _sessionSaveFolder = _savesystemPatchType?.GetProperty("SessionSaveFolder", All);
            _mpSaveFolder = _savesystemPatchType?.GetProperty("mpsavefolder", All);
            _hostSaveFolder = _savesystemPatchType?.GetProperty("HostSaveFolder", All);
            _vanillaSaveFolder = _savesystemPatchType?.GetProperty("vanillasavefolder", All);
            _saveDataPathReplacement = _savesystemPatchType?.GetField("savedatapathreplacement", All);
            _inDebugMap = _savesystemPatchType?.GetField("InDebugMap", All);
            _localPlayerField = _scavPlayerType?.GetField("LocalPlayer", All);
            _getPersistentIdMethod = _scavPlayerType?.GetMethod("GetPersistentId", All, null, Type.EmptyTypes, null);
        }

        private static void PatchCUCoreLibScope(Harmony harmony)
        {
            if (_netType == null || _savesystemPatchType == null || _krokScopeType == null) return;
            var bridgeType = Reflect.Type("CUCoreLib.Networking.MultiplayerBridge");
            var getScope = bridgeType?.GetMethod("GetKrokMpSaveScope", All);
            if (getScope == null) return;
            harmony.Patch(getScope, postfix: new HarmonyMethod(typeof(MultiSlotSaveCompat), nameof(AfterGetKrokMpSaveScope)));
        }

        private static void PatchQoLMultiSlot(Harmony harmony)
        {
            _mpSaveBundleType = Reflect.Type("QoL_Unknown.MultiplayerSaveBundle");
            _qolMpCompatType = Reflect.Type("QoL_Unknown.MultiplayerCompat");
            if (_mpSaveBundleType != null)
            {
                _getBundlePathMethod = _mpSaveBundleType.GetMethod("GetBundlePath", All);
                _tryGetExpectedHostIdMethod = _qolMpCompatType?.GetMethod("TryGetExpectedHostPersistentPlayerId", All);

                var getLivePath = _mpSaveBundleType.GetMethod("GetLiveMpSavePath", All);
                if (getLivePath != null)
                    harmony.Patch(getLivePath, postfix: new HarmonyMethod(typeof(MultiSlotSaveCompat), nameof(AfterGetLiveMpSavePath)));

                var saveHostBundle = _mpSaveBundleType.GetMethods(All)
                    .FirstOrDefault(m => m.Name == "SaveHostBundle" && m.GetParameters().Length == 4);
                if (saveHostBundle != null)
                    harmony.Patch(saveHostBundle, postfix: new HarmonyMethod(typeof(MultiSlotSaveCompat), nameof(AfterSaveHostBundle)));
            }

            var transitionCompat = Reflect.Type("QoL_Unknown.CuCoreLibTransitionCompat");
            if (transitionCompat != null)
            {
                var captureBody = transitionCompat.GetMethod("CaptureBodyState", All);
                if (captureBody != null)
                    harmony.Patch(captureBody, postfix: new HarmonyMethod(typeof(MultiSlotSaveCompat), nameof(AfterCaptureBodyState)));

                var restoreBody = transitionCompat.GetMethod("RestoreBodyState", All);
                if (restoreBody != null)
                    harmony.Patch(restoreBody, postfix: new HarmonyMethod(typeof(MultiSlotSaveCompat), nameof(AfterRestoreBodyState)));
            }
        }

        private static bool GetBool(PropertyInfo prop) => prop?.GetValue(null) is bool value && value;
        private static bool GetBool(FieldInfo field) => field?.GetValue(null) is bool value && value;
        private static string GetString(PropertyInfo prop) => prop?.GetValue(null) as string;
        private static string GetString(FieldInfo field) => field?.GetValue(null) as string;

        private static string ActiveTogetherPath()
        {
            string pinned = _replacementPathMethod?.Invoke(null, null) as string;
            if (!string.IsNullOrWhiteSpace(pinned)) return pinned;
            return GetString(_saveDataPathReplacement);
        }

        private static void AfterGetKrokMpSaveScope(ref string directory, ref object __result)
        {
            if (_savesystemPatchType == null || _netType == null || _krokScopeType == null || __result == null) return;
            try
            {
                bool isRunning = GetBool(_netIsRunning);
                bool isClient = GetBool(_netIsClient);
                string activePath = ActiveTogetherPath();
                int raw = Convert.ToInt32(__result);
                string normalizedActive = MultiSlotSaveRules.NormalizeDir(activePath);
                string normalizedDir = MultiSlotSaveRules.NormalizeDir(directory);
                bool stalePinned = isRunning && !isClient && normalizedActive != null
                    && !string.Equals(normalizedActive, normalizedDir, StringComparison.OrdinalIgnoreCase);

                if (raw != (int)ResolvedSaveScope.Unsupported && !stalePinned) return;

                string vanilla = GetString(_vanillaSaveFolder) ?? Application.persistentDataPath;
                var resolved = MultiSlotSaveRules.ResolveMpScope(
                    isRunning,
                    isClient,
                    activePath,
                    GetString(_sessionSaveFolder),
                    GetString(_mpSaveFolder),
                    GetString(_hostSaveFolder),
                    vanilla,
                    out string resolvedDir);

                if (resolved == ResolvedSaveScope.Unsupported) return;
                directory = resolvedDir;
                __result = Enum.ToObject(_krokScopeType, (int)resolved);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("AfterGetKrokMpSaveScope failed: " + error.GetBaseException().Message);
            }
        }

        private static void AfterGetLiveMpSavePath(ref string __result)
        {
            if (_savesystemPatchType == null || _netType == null) return;
            try
            {
                __result = MultiSlotSaveRules.ResolveLiveMpFolder(
                    __result,
                    GetString(_sessionSaveFolder),
                    GetString(_mpSaveFolder),
                    GetBool(_netIsRunning),
                    GetBool(_inDebugMap));
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("AfterGetLiveMpSavePath failed: " + error.GetBaseException().Message);
            }
        }

        private static void AfterSaveHostBundle(bool __result, string saveFolder, string slotFileName, ref string sourceRootSave)
        {
            if (!__result || _getBundlePathMethod == null) return;
            try
            {
                string bundlePath = _getBundlePathMethod.Invoke(null, new object[] { saveFolder, slotFileName }) as string;
                if (string.IsNullOrEmpty(bundlePath)) return;

                string hostId = TryGetLocalHostPersistentId();
                if (string.IsNullOrEmpty(hostId)) return;

                string bundleRoot = Path.Combine(bundlePath, "save.sv");
                string hostSave = ResolveHostSavePath(bundlePath, hostId);
                if (!File.Exists(bundleRoot) || string.IsNullOrEmpty(hostSave)) return;

                var rootObj = JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(bundleRoot)));
                var hostObj = JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(hostSave)));
                if (!MultiSlotSaveRules.MergeHostPlayerDataIntoRoot(rootObj, hostObj)) return;

                File.WriteAllBytes(bundleRoot, SaveSystem.Zip(JsonConvert.SerializeObject(rootObj, Formatting.None)));
                sourceRootSave = bundleRoot;
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("AfterSaveHostBundle merge failed: " + error.GetBaseException().Message);
            }
        }

        private static string ResolveHostSavePath(string bundlePath, string hostId)
        {
            string legacy = Path.Combine(bundlePath, hostId, "save.sv");
            if (File.Exists(legacy)) return legacy;

            string flat = Path.Combine(bundlePath, hostId + ".sv");
            if (File.Exists(flat)) return flat;

            if (hostId.StartsWith("STEAM_", StringComparison.Ordinal))
            {
                string rawSteam = Path.Combine(bundlePath, hostId.Substring(6) + ".sv");
                if (File.Exists(rawSteam)) return rawSteam;
            }
            return null;
        }

        private static string TryGetLocalHostPersistentId()
        {
            object localPlayer = _localPlayerField?.GetValue(null);
            if (localPlayer != null && _getPersistentIdMethod != null)
            {
                string id = _getPersistentIdMethod.Invoke(localPlayer, null) as string;
                if (!string.IsNullOrWhiteSpace(id)) return id;
            }
            return _tryGetExpectedHostIdMethod?.Invoke(null, null) as string;
        }

        private static void AfterCaptureBodyState(Body body, JObject save)
        {
            if (body == null || save == null || _captureItemProvidersMethod == null) return;
            try
            {
                var captured = _captureItemProvidersMethod.Invoke(null, new object[] { body }) as JObject;
                MultiSlotSaveRules.MergeCapturedItemsIntoSnapshot(save, captured);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("AfterCaptureBodyState item providers failed: " + error.GetBaseException().Message);
            }
        }

        private static void AfterRestoreBodyState(Body body, JObject save)
        {
            if (body == null || save == null || _applyItemProvidersMethod == null || _restoreContextCtor == null) return;
            try
            {
                var items = MultiSlotSaveRules.ExtractSnapshotItems(save);
                if (items == null) return;
                PlayerCamera cam = PlayerCamera.main != null ? PlayerCamera.main : null;
                WorldGeneration world = WorldGeneration.world != null ? WorldGeneration.world : null;
                object context = _restoreContextCtor.Invoke(new object[] { body, cam, world });
                _applyItemProvidersMethod.Invoke(null, new object[] { body, items, context });
                _executeDeferredMethod?.Invoke(context, null);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("AfterRestoreBodyState item providers failed: " + error.GetBaseException().Message);
            }
        }
    }
}
