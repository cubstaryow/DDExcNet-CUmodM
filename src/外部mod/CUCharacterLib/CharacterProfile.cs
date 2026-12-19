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
    /// Standard character-level modifier profile. Move/jump multipliers are applied by the library;
    /// the remaining values are the shared data contract for character rule extensions (they can read
    /// CharacterModifiers.Get(body) in their own patches). Defaults are neutral.
    /// </summary>
    public sealed class CharacterModifierProfile
    {
        public float MoveSpeedMultiplier = 1f;
        public float JumpSpeedMultiplier = 1f;
        public float SkinHealMultiplier = 1f;
        public float ImmunityBonus = 0f;
        public float BloodVolumeMax = 100f;
        public float HeatResistance = 0f;
        public float ColdResistance = 0f;
        public float WeightCapacityBonus = 0f;
        public float HungerThirstRateMultiplier = 1f;
    }

    /// <summary>Optional per-character Talker bubble style. FontSize &lt;= 0 keeps the prefab's size.</summary>
    public sealed class CharacterTalkerStyle
    {
        public Color? Color;
        public float FontSize = 0f;
        public TMP_FontAsset Font;
    }
}
