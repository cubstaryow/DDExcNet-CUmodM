// SPDX-License-Identifier: MPL-2.0
using BepInEx;
using BepInEx.Configuration;
using CUCharacterLib;
using HarmonyLib;
using UnityEngine;

namespace WhiteDragon;

[BepInPlugin(Id, "白龙", "1.2.0")]
[BepInDependency("net.cucharacterlib", "0.5.0")]
[BepInDependency("net.cucorelib")]
public sealed class Plugin : BaseUnityPlugin
{
    internal const string Id = "com.cumod.whitedragon";
    public static ConfigFile DdenConfig { get; private set; }
    public static string DdenTitle => DragonText.Name.Resolve();
    public static string DdenSummary => string.Format(DragonText.Summary.Resolve(), Key.Value, Cooldown.Value);
    internal static ConfigEntry<KeyboardShortcut> Key;
    internal static ConfigEntry<int> Cooldown;

    private void Awake()
    {
        DdenConfig = Config;
        Key = Config.Bind("龙焰", "召唤按键", new KeyboardShortcut(KeyCode.L), "按下后获得龙焰，双手占用时落在身边。");
        Cooldown = Config.Bind("龙焰", "冷却秒数", 300,
            new ConfigDescription("下一次召唤起生效。", new AcceptableValueRange<int>(1, 3600)));

        DragonText.Refresh();
        Flame.Register();
        Dragon.Register(Cooldown.Value);
        CharacterAbilities.Register(Id, "dragon", () => new Dragon());
        CharacterRegistry.Register(new CharacterDefinition
        {
            Id = Id, Template = "milky",
            Name = DragonText.Name,
            ShortName = DragonText.Name,
            Description = DragonText.Description,
            Quirks = DragonText.Traits,
            Presentation = new CharacterPresentation
            {
                MedicalBars = new[]
                {
                    new CharacterMedicalBar
                    {
                        Label = DragonText.Breath, Color = new Color(.25f, .83f, 1f),
                        Fraction = body => Dragon.Reserve(body) / Growth.Capacity
                    }
                }
            },
            Stats = new CharacterStats
            {
                Strength = 6, Resilience = 6, Intelligence = 10,
                StrengthGain = .8f, ResilienceGain = .8f, IntelligenceGain = 1.4f
            },
            Modifiers = new CharacterModifierProfile
            {
                MoveSpeedMultiplier = 1.15f, JumpSpeedMultiplier = 1.15f,
                HungerRateMultiplier = .8f, ThirstRateMultiplier = .8f,
                StaminaDrainMultiplier = .9f, StaminaRecoveryMultiplier = 1.2f
            }
        });
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

}
