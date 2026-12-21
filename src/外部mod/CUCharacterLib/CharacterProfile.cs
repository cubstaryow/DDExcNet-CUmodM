using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>One item stack granted on a fresh run when the character is first applied.</summary>
    public sealed class CharacterStartItem
    {
        public string Id;
        public int Count = 1;
        public float Condition = 1f;
    }

    /// <summary>
    /// Neutral defaults preserve vanilla behaviour. Read CharacterModifiers.Get(body) for host overrides and active effects.
    /// Recovery fields are additive per second. Rate multipliers scale only their documented native paths.
    /// </summary>
    public sealed class CharacterModifierProfile
    {
        public float MoveSpeedMultiplier = 1f;
        public float JumpSpeedMultiplier = 1f;
        internal CharacterModifierProfile Copy() => (CharacterModifierProfile)MemberwiseClone();
        public float SkinHealMultiplier = 1f;
        public float MuscleHealMultiplier = 1f;
        public float ArmorMultiplier = 1f;
        public float ImpactArmorMultiplier = 1f;
        public float BiteArmorMultiplier = 1f;
        public float MeleeArmorMultiplier = 1f;
        public float ProjectileArmorMultiplier = 1f;
        public float ExplosionArmorMultiplier = 1f;
        public float SleepingRecoveryMultiplier = 1f;
        public float SicknessRecovery, HearingRecovery, TraumaRecovery, ShockRecovery, ClawRecovery;
        public float HemothoraxRecovery, StrokeRecovery, DryingRate, CleaningRate;
        public float HungerCapacity, ThirstCapacity;
        public float HugMoodMultiplier = 1f;
        public float HugReputationMultiplier = 1f;
        public float StaminaRecoveryMultiplier = 1f;
        public float EnergyDrainMultiplier = 1f;
        public float EnergyRecoveryMultiplier = 1f;
        public float BloodLossMultiplier = 1f;
        public float BloodCapacityLiters;
        public float BloodRegenerationMultiplier = 1f;
        public float OxygenLossMultiplier = 1f;
        public float BrainDamageMultiplier = 1f;
        public float TraumaGainMultiplier = 1f;
        public float ShockGainMultiplier = 1f;
        public float NutritionMultiplier = 1f;
        public float FoodWeightMultiplier = 1f;
        public float HydrationMultiplier = 1f;
        public float SkinRecovery, MuscleRecovery, BleedingRecovery, BoneRecovery, PainRecovery, InfectionRecovery;
        public float BloodRecovery, OxygenRecovery, BrainRecovery, InternalBleedingRecovery;
        public float SepsisRecovery, RadiationRecovery, VenomRecovery;
        public float ImmunityBonus = 0f;
        /// <summary>Ceiling for additive recovery only. Does not rescale vanilla circulation or death thresholds.</summary>
        public float BloodVolumeMax = 100f;
        public float HeatResistance = 0f;
        public float ColdResistance = 0f;
        public float WeightCapacityBonus = 0f;
        public float WeightCapacityMultiplier = 1f;
        public float LimbBleedRateMultiplier = 1f;
        public float HungerThirstRateMultiplier = 1f;

        // ---- 0.4.3 behavior knobs: consumed automatically by the library (neutral defaults keep vanilla). ----

        /// <summary>Extra hunger-rate multiplier on top of HungerThirstRateMultiplier (1 = vanilla).</summary>
        public float HungerRateMultiplier = 1f;
        /// <summary>Extra thirst-rate multiplier on top of HungerThirstRateMultiplier (1 = vanilla).</summary>
        public float ThirstRateMultiplier = 1f;
        /// <summary>Scales decreases of stamina in HandleBody/Jump/Attack; 1 = vanilla, 0 = no drain from those paths.</summary>
        public float StaminaDrainMultiplier = 1f;
        /// <summary>Lower bound applied to happiness on this peer and enforced on the authority (-100 = vanilla bound).</summary>
        public float MoodFloor = -100f;
        /// <summary>Fraction of a negative ordinary mood change kept (0..1; 1 = vanilla).</summary>
        public float NegativeMoodLossMultiplier = 1f;
        /// <summary>Fraction of an unapproved positive mood change kept (0..1; 1 = vanilla).</summary>
        public float OrdinaryMoodGainMultiplier = 1f;
        /// <summary>When true, HandleBody keeps sicknessAmount at zero (Dune-like nausea immunity).</summary>
        public bool NauseaImmunity = false;
        /// <summary>
        /// When true, corpse sight/dig mood, sickness and eye-scare penalties are rolled back for this character
        /// by CharacterCorpseGuard (vanilla CorpseScript + optional Together CorpseScriptMultiplayerRewrite).
        /// Comments, desensitisation, drops and animations still run; Body.charType is never modified.
        /// </summary>
        public bool CorpsePenaltyImmunity = false;
    }

    /// <summary>Optional per-character Talker bubble style. FontSize &lt;= 0 keeps the prefab's size.</summary>
    public sealed class CharacterTalkerStyle
    {
        public Color? Color;
        public float FontSize = 0f;
        public TMP_FontAsset Font;
    }
}
