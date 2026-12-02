using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class DisposableSupplyCrate : MonoBehaviour
    {
        private readonly SingleSupplyOpening _opening = new SingleSupplyOpening();
        internal static void Open(Body body, Item item)
        {
            // Same native UseItem relay as the ordinary supply crate: only authority spawns.
            if (Mp.IsRunning && !Mp.IsServer || body == null || !body.conscious || item == null
                || item.id != DisposableSupplyRules.Id || item.condition <= 0) return;
            var crate = item.GetComponent<DisposableSupplyCrate>() ?? item.gameObject.AddComponent<DisposableSupplyCrate>();
            string id = DisposableSupplyRules.Pick(DisposableSupplyRules.Candidates(candidate => ItemRegistry.TryGetCustomInfo(candidate, out _)), Random.value);
            if (crate._opening.TryOpen(() =>
            {
                if (id == null) return null;
                var made = CustomInstantiate.InstantiateReturn(id, body.transform.position, Quaternion.identity, 1);
                var reward = made != null ? made.GetComponent<Item>() : null;
                if (made != null && reward == null) Object.Destroy(made);
                return reward;
            }, reward =>
            {
                if (reward.id == Registration.ChargeGunId) CannonSpawnAmmo.Give(reward, true);
                else if (reward.id == MedicalCatalog.InjectorId) MedicalInjector.For(reward).GrantSpawnDose();
                if (reward.GetComponent<FreshItemDrop>() == null) reward.gameObject.AddComponent<FreshItemDrop>();
            }, reward => Object.Destroy(reward.gameObject), () => Object.Destroy(item.gameObject), out var error)) return;
            if (error != null)
            {
                LoongNovaPlugin.Log.Warn("Disposable supply crate: " + error.GetBaseException().Message);
                if (PlayerCamera.main != null && PlayerCamera.main.body == body) PlayerCamera.main.DoAlert(Registration.Text("supplyFailed"));
            }
        }
    }
}
