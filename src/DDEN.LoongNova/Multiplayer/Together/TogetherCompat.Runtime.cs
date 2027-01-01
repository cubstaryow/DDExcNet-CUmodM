using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// Full runtime Together / CasualtiesMP compatibility adapters.
    /// Consolidates all Harmony hooks, network object lookups, container sync, landmark/climbable sync,
    /// server sound broadcasts, and startup symbol diagnostics inside Multiplayer/.
    /// </summary>
    internal static partial class TogetherCompat
    {
        private const BindingFlags StaticFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private static bool _setHealthLookupDone;
        private static MethodInfo _mpSetHealth;

        private static Type _syncType;
        private static Type _knetIdType;
        private static Type _syncTrackerType;
        private static MethodInfo _registryByObject;
        private static MethodInfo _registryById;

        private static bool _containerSyncLookupDone;
        private static MethodInfo _forceLoadMethod;
        private static MethodInfo _tryGetSyncInfoMethod;
        private static MethodInfo _writeContainerInfoMethod;

        private static Type _layerPlacedType;
        private static Type _keepForJoinersType;
        private static MethodInfo _netObjNewGo;

        private static MethodInfo _announceSoundMethod;
        private static PropertyInfo _soundRecipientsProp;

        internal static Type TrapClaimType => Reflect.Type(TogetherSymbols.TrapClaim);
        internal static Type ShootPatchType => Reflect.Type(TogetherSymbols.ShootPatch);
        internal static Type BodyAttackPatchType => Reflect.Type(TogetherSymbols.BodyAttackPatch);

        internal static void SetBuildingHealth(BuildingEntity building, float nextHealth)
        {
            if (Mp.IsRunning && Mp.IsServer)
            {
                EnsureSetHealthLookup();
                if (_mpSetHealth != null)
                {
                    try
                    {
                        _mpSetHealth.Invoke(null, new object[] { building, nextHealth, true });
                        return;
                    }
                    catch { }
                }
            }
            building.health = nextHealth;
        }

        private static void EnsureSetHealthLookup()
        {
            if (_setHealthLookupDone) return;
            _setHealthLookupDone = true;
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    var asm = assemblies[i];
                    var name = asm.GetName().Name;
                    if (name != TogetherSymbols.AssemblyTogether && name != TogetherSymbols.AssemblyCasualtiesMp) continue;
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch { continue; }
                    for (int t = 0; t < types.Length; t++)
                    {
                        var methods = types[t].GetMethods(StaticFlags);
                        for (int m = 0; m < methods.Length; m++)
                        {
                            var method = methods[m];
                            if (method.Name != TogetherSymbols.SetHealth) continue;
                            var ps = method.GetParameters();
                            if (ps.Length == 3 && ps[0].ParameterType == typeof(BuildingEntity)
                                && ps[1].ParameterType == typeof(float) && ps[2].ParameterType == typeof(bool))
                            {
                                _mpSetHealth = method;
                                return;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        internal static object TryGetNetObjectSyncInfo(GameObject target)
        {
            if (target == null) return null;
            _syncType = _syncType ?? Reflect.Type(TogetherSymbols.SyncInfo);
            if (_syncType == null) return null;
            _registryByObject = _registryByObject ?? Reflect.Type(TogetherSymbols.NetObjectRegistry)?.GetMethod(
                "TryGetSyncInfo", StaticFlags, null, new[] { typeof(GameObject), _syncType.MakeByRefType() }, null);
            var args = new object[] { target, null };
            return _registryByObject?.Invoke(null, args) is bool found && found ? args[1] : null;
        }

        internal static BuildingEntity TryGetNetObjectBuildingById(int id)
        {
            if (!Mp.CoreReady || !Mp.IsServer || id <= 0 || id > ushort.MaxValue) return null;
            _syncType = _syncType ?? Reflect.Type(TogetherSymbols.SyncInfo);
            _knetIdType = _knetIdType ?? Reflect.Type(TogetherSymbols.KnetId);
            if (_syncType == null || _knetIdType == null) return null;
            _registryById = _registryById ?? Reflect.Type(TogetherSymbols.NetObjectRegistry)?.GetMethod(
                "TryGetSyncInfo", StaticFlags, null, new[] { _knetIdType, _syncType.MakeByRefType() }, null);
            var args = new object[] { Activator.CreateInstance(_knetIdType, (ushort)id), null };
            return _registryById?.Invoke(null, args) is bool found && found
                ? Reflect.GetInstance(args[1], "building") as BuildingEntity
                : null;
        }

        internal static bool HasDestroyMethod(object syncInfo) =>
            syncInfo?.GetType().GetMethod(TogetherSymbols.DestroyMethod, Type.EmptyTypes) != null;

        internal static bool TryDestroyNetworkObject(GameObject target)
        {
            if (target == null) return false;
            _syncTrackerType = _syncTrackerType ?? Reflect.Type(TogetherSymbols.SyncInfoGameObjectTracker);
            var tracker = _syncTrackerType != null ? target.GetComponent(_syncTrackerType) : null;
            var sync = Reflect.GetInstance(tracker, "syncInfo") ?? TryGetNetObjectSyncInfo(target);
            var destroy = sync?.GetType().GetMethod(TogetherSymbols.DestroyMethod, Type.EmptyTypes);
            if (destroy == null) return false;
            destroy.Invoke(sync, null);
            return true;
        }

        internal static bool SyncContainerForceLoad(Item item, Container container)
        {
            if (item == null || container == null) return false;
            EnsureContainerSyncMethods();
            if (_forceLoadMethod == null) return false;
            _forceLoadMethod.Invoke(null, new object[] { item, container });
            bool loaded = item.transform.parent == container.transform;
            if (loaded && _tryGetSyncInfoMethod != null && _writeContainerInfoMethod != null)
            {
                var args = new object[] { item, null };
                if (_tryGetSyncInfoMethod.Invoke(null, args) is bool ok && ok && args[1] != null)
                    _writeContainerInfoMethod.Invoke(args[1], null);
            }
            return loaded;
        }

        private static void EnsureContainerSyncMethods()
        {
            if (_containerSyncLookupDone) return;
            _containerSyncLookupDone = true;
            try
            {
                var itemSync = Reflect.Type(TogetherSymbols.ItemSync);
                if (itemSync == null) return;
                _forceLoadMethod = itemSync.GetMethod(TogetherSymbols.ContainerForceLoadItem, StaticFlags);
                _tryGetSyncInfoMethod = itemSync.GetMethod(TogetherSymbols.TryGetItemSyncInfo, StaticFlags);
                var syncInfo = Reflect.Type(TogetherSymbols.ItemSyncInfoNested) ?? Reflect.Type(TogetherSymbols.ItemSyncInfoSlash);
                if (syncInfo != null)
                    _writeContainerInfoMethod = syncInfo.GetMethod(TogetherSymbols.WriteContainerInfo, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch (Exception ex)
            {
                LoongNovaPlugin.Log?.Warn("TogetherCompat container sync lookup failed: " + ex.Message);
            }
        }

        internal static void CheckRelayLandmarkSupport()
        {
            if (!Mp.IsRunning) return;
            _layerPlacedType = _layerPlacedType ?? Reflect.Type(TogetherSymbols.LayerPlaced);
            _keepForJoinersType = _keepForJoinersType ?? Reflect.Type(TogetherSymbols.KeepForJoiners);
            _netObjNewGo = _netObjNewGo ?? Reflect.Type(TogetherSymbols.NetObjectRegistry)?.GetMethod("NewGO", new[] { typeof(GameObject) });
            if (_layerPlacedType == null || _keepForJoinersType == null || _netObjNewGo == null)
                throw new MissingMethodException("Together relay landmark registration");
        }

        internal static void RegisterPersistentLandmark(GameObject target)
        {
            if (target == null || !Mp.IsRunning || !Mp.IsServer) return;
            CheckRelayLandmarkSupport();
            if (target.GetComponent(_layerPlacedType) == null) target.AddComponent(_layerPlacedType);
            if (target.GetComponent(_keepForJoinersType) == null) target.AddComponent(_keepForJoinersType);
            _netObjNewGo.Invoke(null, new object[] { target });
        }

        internal static void AnnounceClimbable(GameObject ladder)
        {
            if (ladder == null || !Mp.IsRunning || !Mp.IsServer) return;
            try
            {
                var trackerType = Reflect.Type(TogetherSymbols.TrackerClimbableEntity);
                if (trackerType == null) return;
                Component tracker = ladder.GetComponent(trackerType) ?? ladder.AddComponent(trackerType);
                if (tracker == null) return;
                var announce = trackerType.GetMethod(TogetherSymbols.ServerAnnounce, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                announce?.Invoke(tracker, null);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("Relay ladder sync failed: " + error.GetBaseException().Message);
            }
        }

        internal static void AnnounceServerSound(Vector2 position, string soundName)
        {
            if (!Mp.IsRunning || !Mp.IsServer) return;
            try
            {
                if (_announceSoundMethod == null || _soundRecipientsProp == null)
                {
                    var server = Reflect.Type(TogetherSymbols.ServerMain);
                    _announceSoundMethod = Reflect.Method(server, TogetherSymbols.ServerAnnounceSound, 3);
                    _soundRecipientsProp = Reflect.Prop(server, TogetherSymbols.AllClientIdsExceptHost);
                }
                var recipients = _soundRecipientsProp?.GetValue(null, null);
                if (_announceSoundMethod == null || recipients == null)
                {
                    LoongNovaPlugin.Log?.Warn("Relay terminal sound: native MP sound bridge unavailable.");
                    return;
                }
                _announceSoundMethod.Invoke(null, new object[] { position, soundName, recipients });
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("Relay terminal sound sync: " + error.GetBaseException().Message);
            }
        }

        internal static bool TryPatchRecipeUnlocks(Harmony harmony, MethodInfo beginPrefix, MethodInfo endFinalizer, MethodInfo matchPrefix)
        {
            var commit = AccessTools.Method(Reflect.Type(TogetherSymbols.CraftCommit), "Commit");
            var match = AccessTools.Method(Reflect.Type(TogetherSymbols.TryCraftPatch), "CheckIfTheseItemsAreEnoughForTheRecipe");
            if (commit == null || match == null || commit.GetParameters().Length != 5
                || commit.GetParameters()[3].ParameterType != typeof(Recipe)
                || match.ReturnType != typeof(List<Item>))
                throw new MissingMethodException("MP recipe commit/matcher unavailable");
            harmony.Patch(commit, prefix: new HarmonyMethod(beginPrefix), finalizer: new HarmonyMethod(endFinalizer));
            harmony.Patch(match, prefix: new HarmonyMethod(matchPrefix));
            return true;
        }

        internal static void LogDiagnostics()
        {
            if (!IsTogetherLoaded) return;
            string[] coreSymbols =
            {
                TogetherSymbols.Multiplayer,
                TogetherSymbols.ScavPlayer,
                TogetherSymbols.NetBody,
                TogetherSymbols.ItemSync,
                TogetherSymbols.MedicalSync,
                TogetherSymbols.NetObjectRegistry,
                TogetherSymbols.WorldChunkSync,
                TogetherSymbols.TrapClaim,
                TogetherSymbols.ShootPatch,
                TogetherSymbols.GunFirePatch,
                TogetherSymbols.SetBlockPatch,
                TogetherSymbols.ItemHandleDecayPatch,
                TogetherSymbols.BodyAttackPatch,
                TogetherSymbols.CraftCommit
            };
            var missing = new List<string>();
            for (int i = 0; i < coreSymbols.Length; i++)
            {
                if (Reflect.Type(coreSymbols[i]) == null)
                    missing.Add(coreSymbols[i]);
            }
            if (missing.Count > 0)
                LoongNovaPlugin.Log?.Warn("Together compatibility check: missing symbols: " + string.Join(", ", missing));
        }
    }
}
