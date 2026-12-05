using System;
using System.Collections.Generic;
using System.Linq;

namespace DDEN.LoongNova
{
    internal static class SupplyLootCatalog
    {
        private static readonly HashSet<string> Medical = new HashSet<string>(StringComparer.Ordinal)
        { "medicalsuture", "tourniquet", "splint", "medkit", "disinfectant", "painkillers", "antibiotics", "antiserum" };
        private static readonly HashSet<string> Bandages = new HashSet<string>(StringComparer.Ordinal)
        { "bandage", "rippeddressing", "bruisekit", "analgesicgauze", "alginate" };
        private static readonly HashSet<string> Equipment = new HashSet<string>(StringComparer.Ordinal)
        { "bikehelmet", "riothelmet", "makeshifthelmet", "dustmask", "autozoomgoggles", "latexgloves", "tacticalgloves", "tacticalboots", "bellyarmor" };
        private static readonly HashSet<string> Materials = new HashSet<string>(StringComparer.Ordinal)
        { Registration.ComputeChipId, Registration.EnergyComponentId, Registration.QuantumRegisterId, Registration.ElectromagneticDriveId };
        internal static IReadOnlyList<SupplyCandidate> Build()
        {
            var result = new List<SupplyCandidate>();
            foreach (var pair in Item.GlobalItems.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string id = pair.Key; var info = pair.Value;
                if (id == SupplyCrateRules.SealedId || id == SupplyCrateRules.OpenId || id == Registration.TacticalGogglesId || (id == SpatialCatalog.CrateId || id == SpatialCatalog.ChargerId) || info == null
                    || info.category == "unobtainable" || info.category == "nospawn"
                    || float.IsNaN(info.weight) || float.IsInfinity(info.weight) || info.weight < 0 || !SupplyCrateRules.FitsItem(id, info.weight)) continue;
                SupplyPool pools = SupplyPool.None;
                if (Bandages.Contains(id)) pools |= SupplyPool.Bandage;
                if (Medical.Contains(id)) pools |= SupplyPool.Medical;
                if (Equipment.Contains(id)) pools |= SupplyPool.Equipment;
                if (Materials.Contains(id)) pools |= SupplyPool.Material;
                result.Add(new SupplyCandidate(id, info.weight, pools));
            }
            return result;
        }
    }
}
