using System;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    // Use Together's own persistent-in-layer registration (also used by native landmark entities).
    // One stationary beacon per station; no coordinate polling or custom packet stream.
    public sealed class RelicBeacon : MonoBehaviour
    {
        internal static bool IsWorldInstance(BuildingEntity building,WorldGeneration world)
        {
            if(building==null || world==null) return false;
            return RelicSites.IsWorldInstance(building.gameObject.scene==world.gameObject.scene,
                CUCoreLib.Registries.BuildingEntityRegistry.TryGetPrefab(RelicPlan.BeaconId,out var template) && template==building.gameObject);
        }
        private static Type _placed, _keep;
        private static MethodInfo _register;
        internal static void CheckNetwork()
        {
            if (!Mp.IsRunning) return;
            _placed = _placed ?? Reflect.Type("Together.LayerPlaced");
            _keep = _keep ?? Reflect.Type("Together.KeepForJoiners");
            _register = _register ?? Reflect.Type("Together.NetObjectRegistry")?.GetMethod("NewGO", new[] { typeof(GameObject) });
            if (_placed == null || _keep == null || _register == null)
                throw new MissingMethodException("Together relay landmark registration");
        }
        private void Start()
        {
            if (!Mp.IsRunning || !Mp.IsServer) return;
            try
            {
                CheckNetwork();
                if (GetComponent(_placed) == null) gameObject.AddComponent(_placed);
                if (GetComponent(_keep) == null) gameObject.AddComponent(_keep);
                _register.Invoke(null, new object[] { gameObject });
            }
            catch (Exception error) { LoongNovaPlugin.Log.Exception(error, "Relay landmark synchronization"); }
        }
    }
}
