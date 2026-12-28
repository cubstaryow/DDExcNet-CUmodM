using System;
using BepInEx;
using BepInEx.Configuration;
using CUCharacterLib;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    [BepInPlugin(Guid, "DDEN.LoongNovaCharacter", Version)]
    [BepInDependency("net.cucharacterlib", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.dden.loongnova", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class LoongNovaCharacterPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.dden.loongnovacharacter";
        public const string Version = "0.1.27";

        internal static bool AutoUnlockRecipes = true;
        internal static bool UnchippedInSinglePlayer = true;

        private Harmony _harmony;
        private ConfigEntry<string> _skinDirectory;
        private ConfigEntry<string> _extraRawIds;
        private ConfigEntry<float> _ordinaryMoodGainEntry;
        private ConfigEntry<float> _creatureKillMoodEntry;
        private ConfigEntry<float> _negativeMoodLossEntry;
        private WorldGeneration _unchippedWorld;
        private bool _unchippedSavedBefore;
        private bool _unchippedForced;

        private void Awake()
        {
            Traits.Log = Logger;
            _skinDirectory = Config.Bind("Appearance", "SkinDirectory", "",
                "可选的外部皮肤目录覆盖（Body/Head PNG，医疗头像可选 WoundView/headoutline.png 和 headMiddle.png）。留空则使用内嵌的幼龙云皮肤资源。");
            _autoUnlockRecipesEntry = Config.Bind("Rules", "AutoUnlockRecipes", true,
                "龙裔自动解锁并可见全部龙域武库配方（含熔炼/供应箱配方）。");
            _unchippedEntry = Config.Bind("Rules", "UnchippedInSinglePlayer", true,
                "单机中龙裔自动进入无芯片模式；切换回其它角色时恢复原状态。");
            _extraRawIds = Config.Bind("Rules", "ExtraRawFoodIds", "",
                "额外视为“肉食”的食物 ID，用逗号分隔（用于其它模组肉食；机制已由生食改为肉食）。");
            _ordinaryMoodGainEntry = Config.Bind("Rules", "OrdinaryMoodGainFactor", 0.5f,
                "嗜血下非生食/非营养/非长老来源的正面心情保留比例（0=全部回滚，1=完全保留）；生食、营养满足、长老奖励仍完整保留。");
            _creatureKillMoodEntry = Config.Bind("Rules", "CreatureKillMoodReward", 5f,
                "龙裔在附近时击杀普通活体生物的完整心情奖励（长老另有 +40 专属奖励；0=关闭）。");
            _negativeMoodLossEntry = Config.Bind("Rules", "NegativeMoodLossFactor", 0.5f,
                "龙裔负面心情损失倍率（默认 0.5，即只掉原版一半；0=不掉，1=原版）；心情下限固定为 -50（原版范围为 -100~100）。");
            AutoUnlockRecipes = _autoUnlockRecipesEntry.Value;
            UnchippedInSinglePlayer = _unchippedEntry.Value;
            DragonTuning.OrdinaryMoodGainMultiplier = Mathf.Clamp(_ordinaryMoodGainEntry.Value, 0f, 1f);
            CreatureKillMoodPatch.Reward = Mathf.Clamp(_creatureKillMoodEntry.Value, 0f, 100f);
            DragonTuning.NegativeMoodLossMultiplier = Mathf.Clamp01(_negativeMoodLossEntry.Value);
            FoodTraits.ConfigureExtraRaw(_extraRawIds.Value);
            AppearanceTicks.Configure(_skinDirectory.Value);
            BreathTool.Register();

            try
            {
                _harmony = new Harmony(Guid);
                _harmony.PatchAll(typeof(LoongNovaCharacterPlugin).Assembly);
                PatchOptional();
                FoodActionHooks.Install(_harmony);
            }
            catch (Exception ex)
            {
                // A broken optional patch must never hide the character from CUCharacterLib's gallery.
                Logger.LogError("[DDEN.LoongNovaCharacter] Harmony patch installation failed; some traits may be inactive: " + ex);
            }
            try
            {
                CharacterAbilities.Register(Content.CharacterId, "dragon-body", () => new DragonBodyAbility());
                CharacterRegistry.Register(Content.Create());
                RegisterDragonkinCapabilities();
                Logger.LogInfo("[DDEN.LoongNovaCharacter] " + Version + " registered '" + Content.CharacterId + "' (CUCharacterLib API v" +
                               CharacterRegistry.ApiVersion + ").");
            }
            catch (Exception ex)
            {
                Logger.LogError("[DDEN.LoongNovaCharacter] character registration failed: " + ex);
            }
        }

        private static void RegisterDragonkinCapabilities()
        {
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "bloodthirst", "[嗜血] 肉食与生物之死令吾心潮澎湃；其余来源有限。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "dragon-constitution", "[龙之体质] 万物皆可食，食之无害。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "dragon-mind", "[龙之心智] 精神抹除于吾无效。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "dragon-plasma", "[龙化原液处理] 原液饮而无害，初始半效，随智力增强，再生等待缩短。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "dragon-claws", "[龙之爪] 力量提升爪击与挖掘伤害，不复磨损；撬锁不磨损爪甲但保留疼痛。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "unchipped", "[无芯片] 单机强制无芯片并恢复原状态。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "adaptive-body", "[适应之龙躯] 龙终会拿到属于祂的力量...");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "scale-cleaning", "[龙鳞自洁] 体质 12 时沾污减半，停止沾污 5 秒后每秒清除 0.5 点脏度。体质越高，自洁越快。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "homeotherm", "[恒温物种] 龙裔专属规则：恒温 37°C，不受任何温度影响（由本扩展维护，不改变 CUCharacterLib 的通用耐受度边界）。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "dune-immunity", "反胃按沙丘方式清零；仍可食用果实、叶片与餐食。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "stamina-economy", "移动、跳跃和攻击的体力消耗为原版 20%。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "weight-regulation", "[龙族代谢] 58～62 kg 内自然波动。偏瘦时缓慢增重，偏重时缓慢减重。偏离越远、体质越高，调节越快。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "corpse-mood-immunity", "挖掘/目击尸体不掉心情、不增反胃（沙丘同款）。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "draconic-pride", "[龙之傲慢] 不屑于使用人类工具，即使祂的力量被世界压制。");
            CharacterCapabilities.RegisterAbility(Content.CharacterId, "mundane-tool-refusal", "[龙之傲慢] 手持非龙域武库的工具/枪械无法攻击、挖掘或开枪：取消攻击并说“吾不屑于使用人类的小玩意。”；医疗、物品使用与拾取穿戴不受影响。");
        }

        private ConfigEntry<bool> _autoUnlockRecipesEntry;
        private ConfigEntry<bool> _unchippedEntry;

        private void PatchOptional()
        {
            try
            {
                var plasma = AccessTools.TypeByName("DDEN.LoongNova.RawDragonPlasmaEffects");
                var applyDrink = plasma != null ? AccessTools.Method(plasma, "ApplyDrink", new[] { typeof(float), typeof(Body) }) : null;
                if (applyDrink != null)
                {
                    _harmony.Patch(applyDrink, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(FluidDrinker), nameof(FluidDrinker.ApplyDrinkPrefix))));
                    Logger.LogInfo("[DDEN.LoongNovaCharacter] raw plasma drink hook installed.");
                }
                else Logger.LogWarning("[DDEN.LoongNovaCharacter] RawDragonPlasmaEffects.ApplyDrink not found; fluid trait disabled.");
            }
            catch (Exception ex) { Logger.LogWarning("[DDEN.LoongNovaCharacter] plasma hook failed: " + ex); }

            try
            {
                var nutrition = AccessTools.TypeByName("DDEN.LoongNova.NutritionPatches");
                var satisfied = nutrition != null ? AccessTools.Method(nutrition, "Satisfied", new[] { typeof(Body) }) : null;
                if (satisfied != null)
                {
                    _harmony.Patch(satisfied,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(MoodAllowedHooks), nameof(MoodAllowedHooks.NutritionPrefix))),
                        postfix: new HarmonyMethod(AccessTools.Method(typeof(MoodAllowedHooks), nameof(MoodAllowedHooks.NutritionPostfix))));
                    Logger.LogInfo("[DDEN.LoongNovaCharacter] LoongNova nutrition mood allowance installed.");
                }
                else Logger.LogWarning("[DDEN.LoongNovaCharacter] LoongNova NutritionPatches.Satisfied not found; nutrition mood may be clamped.");
            }
            catch (Exception ex) { Logger.LogWarning("[DDEN.LoongNovaCharacter] nutrition hook failed: " + ex); }

            try
            {
                var recipeUnlocks = AccessTools.TypeByName("DDEN.LoongNova.RecipeUnlocks");
                var allows = recipeUnlocks != null ? AccessTools.Method(recipeUnlocks, "Allows", new[] { typeof(Recipe), typeof(Body) }) : null;
                if (allows != null)
                {
                    _harmony.Patch(allows, postfix: new HarmonyMethod(
                        AccessTools.Method(typeof(RecipeAccessPatches), nameof(RecipeAccessPatches.AllowsPostfix))));
                    Logger.LogInfo("[DDEN.LoongNovaCharacter] LoongNova recipe unlock hook installed.");
                }
                else Logger.LogWarning("[DDEN.LoongNovaCharacter] LoongNova RecipeUnlocks.Allows not found; recipe auto-unlock may be limited to knowledge state.");
            }
            catch (Exception ex) { Logger.LogWarning("[DDEN.LoongNovaCharacter] recipe hook failed: " + ex); }

            try
            {
                var useType = AccessTools.TypeByName("Together.Body_UseItemInHand_MultiplayerPatch");
                var usePostfix = useType != null ? AccessTools.Method(useType, "Postfix", new[] { typeof(Body) }) : null;
                if (usePostfix != null)
                {
                    _harmony.Patch(usePostfix, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(TogetherRefuseUseHooks), nameof(TogetherRefuseUseHooks.ClearPendingPrefix))));
                    Logger.LogInfo("[DDEN.LoongNovaCharacter] Together UseItemInHand refusal announcement hook installed.");
                }
                else Logger.LogWarning("[DDEN.LoongNovaCharacter] Together UseItemInHand postfix not found; refused tools may still announce predicted use.");
            }
            catch (Exception ex) { Logger.LogWarning("[DDEN.LoongNovaCharacter] Together refusal hook failed: " + ex); }

        }

        private void Update()
        {
            try
            {
                if (UnchippedInSinglePlayer && !CharacterRuntime.IsMultiplayerActive)
                    HandleUnchipped(CharacterRuntime.TryGetLocalBody(out var local) && Traits.IsOurs(local));
            }
            catch (Exception ex)
            {
                Traits.Once("update-error", "update failed: " + ex.GetBaseException().Message);
            }
        }

        private void HandleUnchipped(bool ours)
        {
            var world = WorldGeneration.world;
            var main = PlayerCamera.main;
            if (world == null || main == null) return;
            if (!ReferenceEquals(_unchippedWorld, world))
            {
                _unchippedWorld = world;
                _unchippedForced = false;
            }
            if (ours)
            {
                if (!_unchippedForced) _unchippedSavedBefore = WorldGeneration.unchipped;
                if (!WorldGeneration.unchipped) world.SetUnchipped(true);
                _unchippedForced = true;
                Traits.Once("unchipped", "spirit without chip: single-player world switched to unchipped mode for dragonkin.");
            }
            else if (_unchippedForced)
            {
                if (WorldGeneration.unchipped != _unchippedSavedBefore) world.SetUnchipped(_unchippedSavedBefore);
                _unchippedForced = false;
            }
        }

        private void RestoreUnchipped()
        {
            if (!_unchippedForced) return;
            try
            {
                if (_unchippedWorld != null && ReferenceEquals(WorldGeneration.world, _unchippedWorld) &&
                    WorldGeneration.unchipped != _unchippedSavedBefore)
                    _unchippedWorld.SetUnchipped(_unchippedSavedBefore);
            }
            catch { /* scene teardown */ }
            _unchippedForced = false;
        }

        private void OnDestroy()
        {
            try { RestoreUnchipped(); } catch { }
            try { AppearanceTicks.Release(); } catch { }
            try { _harmony?.UnpatchSelf(); } catch { }
        }
    }
}
