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
        internal static void CheckNetwork() => TogetherCompat.CheckRelayLandmarkSupport();
        private void Start()
        {
            if (!Mp.IsRunning || !Mp.IsServer) return;
            try { TogetherCompat.RegisterPersistentLandmark(gameObject); }
            catch (Exception error) { LoongNovaPlugin.Log.Exception(error, "Relay landmark synchronization"); }
        }
    }
}
