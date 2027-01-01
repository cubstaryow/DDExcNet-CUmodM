using System;

namespace DDEN.LoongNova
{
    // Presentation only: no polling, state writes or network requests.
    internal static class EquipmentStatusText
    {
        internal enum Tone { Neutral, Ready, Low, Empty }
        internal static Tone Reserve(double amount, double capacity, double minimum = 0)
        {
            if (double.IsNaN(amount) || double.IsInfinity(amount) || capacity <= 0) return Tone.Neutral;
            if (amount <= 0 || amount < minimum) return Tone.Empty;
            return amount <= capacity * 0.2 ? Tone.Low : Tone.Ready;
        }
        internal static string Line(string text, Tone tone, int icon = -1)
        {
            string color = tone == Tone.Ready ? "90d488" : tone == Tone.Low ? "ffd166" : tone == Tone.Empty ? "ff7f7f" : "b6bec9";
            return "<color=#" + color + ">" + (icon < 0 ? "" : "<sprite index=" + icon + " tint=1>") + text + "</color>";
        }
        internal static string Card(bool known, bool loaded, double energy, Func<string,string> text, double minimum = 0, bool loose = false)
        {
            if (!known) return Line(text("waiting"), Tone.Neutral, 16);
            if (!loaded) return Line(text("beltSocketEmpty"), Tone.Neutral, 16);
            var tone = Reserve(energy, EnergyState.Capacity, minimum);
            string key = loose ? "cellEnergy" : energy <= 0 ? "cellSocketDepleted"
                : energy < minimum ? "cellSocketInsufficient" : tone == Tone.Low ? "cellSocketLow" : "beltSocketLoaded";
            string result = Line(string.Format(text(key), energy, energy / EnergyState.Capacity * 100), tone, 15);
            if (loose && tone != Tone.Ready)
                result += "\n" + Line(text(energy <= 0 ? "statusDepleted" : "statusLow"), tone);
            return result;
        }
        internal static string Nutrition(bool known, double amount, Func<string,string> text)
        {
            if (!known) return Line(text("waiting"), Tone.Neutral);
            var tone = Reserve(amount, 1000);
            string key = tone == Tone.Empty ? "nutritionStoredEmpty" : tone == Tone.Low ? "nutritionStoredLow" : "nutritionStored";
            return Line(string.Format(text(key), amount), tone);
        }
        internal static string Cannon(CannonAmmoState ammo, Func<string,string> text, Func<string,string> roundName)
        {
            string chamber = ammo.Spent ? Line(text("cannonChamberSpent"), Tone.Low, 16)
                : ammo.Ready ? Line(string.Format(text("cannonChamberLoaded"), roundName(ammo.Id)), Tone.Ready, 15)
                : Line(text("cannonChamberEmpty"), Tone.Neutral, 16);
            string magazine = ammo.MagazineLoaded
                ? Line(string.Format(text("cannonMagazineLoaded"), roundName(ammo.MagazineId)), Tone.Low, 15)
                : Line(text("cannonMagazineEmpty"), Tone.Neutral, 16);
            return chamber + "\n" + magazine;
        }
    }
}
