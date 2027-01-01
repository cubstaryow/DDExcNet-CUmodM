using System;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    // A per-object guard remains until Unity's deferred destruction completes.
    public sealed class PodSalvageClaim : MonoBehaviour { internal bool Busy, Consumed; }

    internal static class PodSalvage
    {
        private static object Sync(GameObject target) => TogetherCompat.TryGetNetObjectSyncInfo(target);
        internal static int Id(GameObject target)
        {
            var sync = target != null ? Sync(target) : null;
            var id = Reflect.GetInstance(sync, "syncId");
            return Reflect.GetInstance(id, "id") is ushort value ? value : 0;
        }
        internal static BuildingEntity Building(int id) => TogetherCompat.TryGetNetObjectBuildingById(id);
        internal static PodSalvageClaim Begin(GameObject target)
        {
            if (target == null || Mp.IsRunning && !Mp.IsServer) return null;
            var claim = target.GetComponent<PodSalvageClaim>() ?? target.AddComponent<PodSalvageClaim>();
            if (claim.Busy || claim.Consumed) return null;
            if (Mp.IsRunning && !TogetherCompat.HasDestroyMethod(Sync(target))) return null;
            claim.Busy = true; return claim;
        }
        internal static bool Consume(GameObject target, PodSalvageClaim claim)
        {
            if (target == null || claim == null || !claim.Busy || claim.Consumed) return false;
            var building = target.GetComponent<BuildingEntity>();
            if (building == null) return false;
            if (Mp.IsRunning && !TogetherCompat.HasDestroyMethod(Sync(target))) return false;
            var drops = building.itemsDropOnDestroy; var always = building.alwaysDrop;
            int guaranteed = building.guaranteedDropAmount; float chance = building.dropChanceMultiplier;
            try
            {
                claim.Consumed = true;
                building.itemsDropOnDestroy = Array.Empty<ItemDrop>(); building.alwaysDrop = Array.Empty<ItemDrop>();
                building.guaranteedDropAmount = 0; building.dropChanceMultiplier = 0;
                // Do not set health to zero: that invokes native loot and death behavior.
                if (Mp.IsRunning)
                {
                    if (!TogetherCompat.TryDestroyNetworkObject(target))
                        throw new InvalidOperationException("Network pod destruction failed");
                }
                else
                {
                    UnityEngine.Object.Destroy(target);
                }
                return true;
            }
            catch (Exception error)
            {
                if (building != null) { building.itemsDropOnDestroy = drops; building.alwaysDrop = always; building.guaranteedDropAmount = guaranteed; building.dropChanceMultiplier = chance; }
                if (claim != null) claim.Consumed = false;
                LoongNovaPlugin.Log.Warn("Pod removal: " + error.GetBaseException().Message); return false;
            }
        }
        internal static Item HeldWrench(Body body)
        {
            var item = body != null ? body.GetItem(body.handSlot) : null;
            return item != null && item.id == Registration.WrenchId ? item : null;
        }
    }
}
