using System;
using System.Collections.Generic;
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
            if (crate._opening.TryOpen(() => new List<Item>(), rewards =>
            {
                Func<string,bool> registered = candidate => ItemRegistry.TryGetCustomInfo(candidate, out _);
                string selected = DisposableSupplyRules.Pick(DisposableSupplyRules.Candidates(registered), UnityEngine.Random.value);
                var contents = DisposableSupplyRules.Contents(selected, registered, () => UnityEngine.Random.value);
                if (contents.Count == 0) throw new InvalidOperationException("No registered supply reward");
                foreach (string id in contents)
                {
                    var made = CustomInstantiate.InstantiateReturn(id, body.transform.position, Quaternion.identity, 1);
                    var reward = made != null ? made.GetComponent<Item>() : null;
                    if (reward == null)
                    {
                        if (made != null) UnityEngine.Object.Destroy(made);
                        throw new InvalidOperationException("Supply reward creation failed: " + id);
                    }
                    // Track before initialization, so any failure rolls back the whole pair.
                    rewards.Add(reward);
                    if (reward.id == MedicalCatalog.InjectorId) MedicalInjector.For(reward).GrantSpawnDose();
                    if (reward.GetComponent<FreshItemDrop>() == null) reward.gameObject.AddComponent<FreshItemDrop>();
                }
            }, rewards =>
            {
                foreach (var reward in rewards)
                    if (reward != null) try { UnityEngine.Object.Destroy(reward.gameObject); } catch { }
            }, () => UnityEngine.Object.Destroy(item.gameObject), out var error)) return;
            if (error != null)
            {
                LoongNovaPlugin.Log.Warn("Disposable supply crate: " + error.GetBaseException().Message);
                if (PlayerCamera.main != null && PlayerCamera.main.body == body) PlayerCamera.main.DoAlert(Registration.Text("supplyFailed"));
            }
        }
    }
}
