using CUCoreLib.Helpers;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ShieldResources
    {
        internal static bool Powered(Item item)
        {
            if (!item || item.condition <= 0) return false;
            var device = MicroSpaceCrate.For(item);
            return (!Mp.IsRunning || Mp.IsServer || device.Known)
                && ShieldRules.Powered(device.State.Cell.Loaded, device.State.Energy);
        }
        internal static void Spend(Item item, bool powered)
        {
            if (!item || Mp.IsRunning && !Mp.IsServer) return;
            var device = MicroSpaceCrate.For(item);
            if (powered) device.State.TrySpend(ShieldRules.GuardCost);
            else item.condition = ShieldRules.Wear(item.condition, ShieldRules.BlockWear);
            device.CommitShield();
            BreakIfEmpty(item);
        }
        internal static void BreakIfEmpty(Item item)
        {
            if (!item || item.condition > 0 || Mp.IsRunning && !Mp.IsServer) return;
            var device = MicroSpaceCrate.For(item);
            if (device.State.Cell.Loaded)
            {
                var made = CustomInstantiate.InstantiateReturn(Registration.CellId, item.transform.position,
                    Quaternion.identity, (float)(device.State.Energy / EnergyState.Capacity));
                if (!made) return; // Preserve the installed card if creation failed; retry before another attack.
                var cell = made.GetComponent<Item>();
                if (!cell) { Object.Destroy(made); return; }
                cell.favourited = device.State.Cell.Favourite;
                made.AddComponent<FreshItemDrop>();
                device.State.Clear();
            }
            Object.Destroy(item.gameObject);
        }
    }
}
