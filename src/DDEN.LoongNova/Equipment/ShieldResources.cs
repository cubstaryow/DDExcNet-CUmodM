using System.Runtime.CompilerServices;
using CUCoreLib.Helpers;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ShieldResources
    {
        private static readonly ConditionalWeakTable<Item, Marker> LastSpend = new ConditionalWeakTable<Item, Marker>();

        private sealed class Marker
        {
            internal float NextAt;
        }

        internal static bool Powered(Item item)
        {
            if (!item || item.condition <= 0) return false;
            var device = MicroSpaceCrate.For(item);
            return (!Mp.IsRunning || Mp.IsServer || device.Known)
                && ShieldRules.Powered(device.State.Cell.Loaded, device.State.Energy);
        }

        /// <summary>
        /// 受击结算。两条约束：
        /// ① 同一面盾每 <see cref="ShieldRules.SpendInterval"/> 秒最多结算一次（持续伤害/辐射不会逐帧清空电量与耐久）；
        /// ② 守护模式下拦截辐射不扣电、也不占用上面的结算间隔。
        /// </summary>
        internal static void Spend(Item item, bool powered, bool radiation = false)
        {
            if (!item || Mp.IsRunning && !Mp.IsServer) return;
            if (radiation && powered) return;
            if (LastSpend.TryGetValue(item, out var marker) && Time.unscaledTime < marker.NextAt) return;
            LastSpend.Remove(item);
            LastSpend.Add(item, new Marker { NextAt = Time.unscaledTime + ShieldRules.SpendInterval });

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
