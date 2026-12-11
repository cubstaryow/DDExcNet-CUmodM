using System;

namespace DDEN.LoongNova
{
    // Chance per successful draw of the matching category, not per container or per generated loot pool.
    internal static class LootRules
    {
        internal const double DragonChance = 0.01;
        internal const double ShieldChance = 0.008;
        internal const double WrenchChance = 0.002;
        internal const double PickaxeChance = 0.01;
        internal const double SmelterChance = 0.0075, ChargerChance = 0.001;
        internal const double NutritionChance = 0.003;
        internal const double BeltChance = 0.001;
        internal const double InjectorChance = 0.007;
        internal const double MedicalChance = 0.004;
        internal const double RegenerationChance = 0.002;
        internal const double RevivalMedicalChance = 0.001;
        internal const double RevivalAmmoChance = 0.001;
        internal const double GunChance = 0.001;
        internal const double CellChance = 0.002;
        internal const double AmmoChance = 0.005;
        internal const double CrateDragonChance = 0.005;
        internal static bool IsTrader(int source) => source == 16 || source == 32 || source == 64 || source == 112;
        internal static bool IsContainer(int source) => source == 8 || source == 128 || source == 256;
        internal static bool Eligible(int source, string category) => (IsTrader(source) || IsContainer(source) || source == 2 && category == "medical")
            && (category == "tool" || category == "utility" || category == "container" || category == "ammo" || category == "medical");

        internal const int RoundCount = 7;
        internal static string BonusRound(int index) => index == 0 ? CannonAmmoState.BioId
            : index == 1 ? CannonAmmoState.DemolitionId : index == 2 ? CannonAmmoState.ExplosiveId : index == 3 ? CannonAmmoState.DrillId
            : index == 4 ? CannonAmmoState.DrainId : index == 5 ? CannonAmmoState.BreachId : index == 6 ? CannonAmmoState.RevivalId : null;
    }

    internal sealed class BossDropGate
    {
        private bool _used;
        internal bool TryClaim()
        {
            if (_used) return false;
            _used = true;
            return true;
        }
    }
}
