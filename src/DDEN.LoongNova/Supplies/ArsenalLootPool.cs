using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class ArsenalLootPool
    {
        internal const double AwardChance = 0.4;
        // Dilute only these four trader equipment awards; all other items keep their original result.
        internal static bool PermissionCardCandidate(int source, string selected) => LootRules.IsTrader(source)
            && (selected == Registration.WrenchId || selected == Registration.NutritionId
                || selected == SpatialCatalog.ChargerId || selected == Registration.SmelterId);
        internal static bool UsePermissionCard(int source, string selected, double roll) => PermissionCardCandidate(source, selected)
            && !double.IsNaN(roll) && roll >= 0 && roll < 0.6;
        // Reference weight 1 maps to 1% at the native category size; added candidates dilute it.
        internal const double RarityScale = 1;
        internal static double EntryChance(int source, string category, int ordinaryEntries = 0)
        {
            double total = 0;
            foreach (var entry in Entries(source, category)) total += entry.Chance;
            // Compensate for the retained 40% award gate; do not multiply rarity twice.
            return Math.Min(1, total * Dilution(category, ordinaryEntries) / AwardChance);
        }
        internal static int BaselineEntries(string category)
        {
            // Game 1.0.2 Item.InitializeItems / ItemLootPool counts. Native has no ammo category.
            switch (category)
            {
                case "tool": return 22;
                case "utility": return 57;
                case "medical": return 28;
                case "container": return 17;
                default: return 1;
            }
        }
        internal static double Dilution(string category, int ordinaryEntries)
        {
            int baseline = BaselineEntries(category);
            return (double)baseline / Math.Max(baseline, ordinaryEntries);
        }
        internal static string TryPick(int source, string category, double awardRoll, double weightRoll)
        {
            if (double.IsNaN(awardRoll) || awardRoll < 0 || awardRoll > 1 || (AwardChance < 1 && awardRoll >= AwardChance)) return null;
            return Pick(source, category, weightRoll);
        }
        internal readonly struct Entry
        {
            internal readonly string Id;
            internal readonly double Weight;
            internal double Chance => Weight * RarityScale;
            internal Entry(string id, double weight) { Id = id; Weight = weight; }
        }

        // Source/category restrictions also apply to the bonus pool; crafting-only items have no entries.
        internal static IEnumerable<Entry> Entries(int source, string category)
        {
            if (!LootRules.Eligible(source, category)) yield break;
            if (category == "tool")
            {
                if (LootRules.IsTrader(source)) yield return new Entry(Registration.DragonId, LootRules.DragonChance);
                else if (source == 8) yield return new Entry(Registration.DragonId, LootRules.CrateDragonChance);
                yield return new Entry(Registration.WrenchId, LootRules.WrenchChance);
                yield return new Entry(Registration.PickaxeId, LootRules.PickaxeChance);
                yield return new Entry(Registration.SmelterId, LootRules.SmelterChance);
                yield return new Entry(Registration.ShieldId, LootRules.ShieldChance);
            }
            else if (category == "container") yield return new Entry(Registration.BeltId, LootRules.BeltChance);
            else if (category == "medical")
            {
                yield return new Entry(MedicalCatalog.InjectorId, LootRules.InjectorChance);
                if (source == 2 || LootRules.IsTrader(source)) yield return new Entry(MedicalCatalog.RegenerationId, LootRules.RegenerationChance);
                yield return new Entry(MedicalCatalog.MedicalId, LootRules.MedicalChance);
                yield return new Entry(MedicalCatalog.CirculationId,LootRules.MedicalChance);
                yield return new Entry(MedicalCatalog.AwakeningId,LootRules.MedicalChance);
                if(source==2 || LootRules.IsTrader(source))yield return new Entry(MedicalCatalog.ResilienceId,LootRules.RegenerationChance);
                yield return new Entry(CannonAmmoState.RevivalId, LootRules.RevivalMedicalChance);
            }
            else
            {
                if (category == "utility")
                {
                    yield return new Entry(Registration.GunId, LootRules.GunChance);
                    yield return new Entry(Registration.ChargeGunId, LootRules.GunChance);
                    yield return new Entry(Registration.CellId, LootRules.CellChance);
                    yield return new Entry(SpatialCatalog.ChargerId, LootRules.ChargerChance);
                    yield return new Entry(Registration.NutritionId, 0.008);
                }
                for (int i = 0; i < 6; i++) yield return new Entry(LootRules.BonusRound(i), LootRules.AmmoChance);
                yield return new Entry(CannonAmmoState.RevivalId, LootRules.RevivalAmmoChance);
            }
        }

        internal static string Pick(int source, string category, double roll)
        {
            if (double.IsNaN(roll) || roll < 0 || roll > 1) return null;
            double total = 0;
            foreach (var entry in Entries(source, category)) total += entry.Chance;
            if (total <= 0) return null;
            double cursor = roll * total;
            string last = null;
            foreach (var entry in Entries(source, category))
            {
                last = entry.Id;
                if (cursor < entry.Chance) return entry.Id;
                cursor -= entry.Chance;
            }
            return last; // Unity Random.value can equal one.
        }
    }
}
