using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    // Classify changes to the victim, not names of attacking creatures or traps.
    internal static class ShieldDamageRules
    {
        internal const int Feedback = 2, Temperature = 3, StunDecrease = -2, StunIncrease = 4;
        private static readonly HashSet<string> Decrease = new HashSet<string>
        { "skinHealth", "muscleHealth", "brainHealth", "clawHealth", "consciousness", "bloodVolume", "bloodOxygen" };
        private static readonly HashSet<string> Increase = new HashSet<string>
        { "bleedAmount", "pain", "infectionAmount", "infected", "internalBleeding", "shock", "hearingLoss",
          "venomTotal", "septicShock", "radiationSickness", "fibrillationProgress", "shrapnel", "slowdownAmount",
          "liquidSlipTime", "liquidRagdollBar", "sicknessAmount", "strokeAmount", "dismembered", "broken", "dislocated",
          "bothEyesGone", "eyeGone", "disfigured", "hemothorax", "traumaAmount", "barotrauma", "venomCurrent", "hasPulmonaryEmbolism" };
        private static readonly HashSet<string> Secondary = new HashSet<string>
        { "eyeScareTime", "eyePanicTime", "eyeCloseTime", "adrenaline", "stamina", "happiness", "respiratoryRate", "snowAmount" };
        internal static int Rule(string field) => field == "consciousness" ? StunDecrease
            : field == "shock" || field == "liquidRagdollBar" || field == "eyeCloseTime" ? StunIncrease
            : Decrease.Contains(field) ? -1 : Increase.Contains(field) ? 1
            : Secondary.Contains(field) ? Feedback : field == "temperature" ? Temperature : 0;
        internal static bool Harmful(float before, float after, int rule)
        {
            if (float.IsNaN(before) || float.IsNaN(after) || before == after) return false;
            if (rule == Temperature) return after < 35 && after < before || after > 40 && after > before;
            return rule < 0 ? after < before : rule == 1 || rule == StunIncrease ? after > before : rule == Feedback;
        }
    }
}
