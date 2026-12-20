using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CUCharacterLib;
using CUCoreLib.Networking;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DDEN.LoongNovaCharacter
{
    // ---------------------------------------------------------------- bloodthirst + dragon constitution

    // LoongNova reads useAction.Method's original IL to value solid foods.
    // Patch the callbacks in place so direct Together calls also run the guards.
    [HarmonyPatch(typeof(Item), "SetupItems")]
    internal static class FoodActionHooks
    {
        private static readonly HashSet<MethodInfo> Installed = new HashSet<MethodInfo>();
        private static Harmony _harmony;

        internal static void Install(Harmony harmony)
        {
            _harmony = harmony;
            PatchFoods();
        }

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void PatchFoods()
        {
            if (_harmony == null || Item.GlobalItems == null) return;
            foreach (var pair in Item.GlobalItems)
            {
                var info = pair.Value;
                var method = info?.useAction?.Method;
                if (method == null || Installed.Contains(method)) continue;
                try
                {
                    if (!FoodTraits.IsKnownFood(pair.Key, info))
                    {
                        // Only probe uncategorised mod callbacks capable of direct solid-food nutrition.
                        if (method.Module == typeof(Item).Module || !CallsEat(method)) continue;
                    }
                    var args = method.GetParameters();
                    if (args.Length != 2 || args[0].ParameterType != typeof(Body) || args[1].ParameterType != typeof(Item)) continue;
                    _harmony.Patch(method,
                        prefix: new HarmonyMethod(typeof(FoodActionHooks), nameof(BeginFood)),
                        finalizer: new HarmonyMethod(typeof(FoodActionHooks), nameof(FinishFood)));
                    Installed.Add(method);
                }
                catch (Exception ex)
                {
                    Traits.Once("food-hook-" + pair.Key, "cannot hook " + pair.Key + ": " + ex.GetBaseException().Message);
                }
            }
        }

        // Harmony's ILGenerator signature is unavailable in the game's compile-time facade.
        private static readonly MethodInfo ReadInstructions = Array.Find(typeof(PatchProcessor).GetMethods(),
            m => m.Name == "GetOriginalInstructions" && m.GetParameters().Length == 2 &&
                 !m.GetParameters()[1].ParameterType.IsByRef);

        private static bool CallsEat(MethodInfo method)
        {
            if (ReadInstructions == null) return false;
            var instructions = (IEnumerable<CodeInstruction>)ReadInstructions.Invoke(null, new object[] { method, null });
            foreach (var instruction in instructions)
                if (instruction.operand is MethodInfo call && call.DeclaringType == typeof(Body) && call.Name == nameof(Body.Eat))
                    return true;
            return false;
        }

        private static void BeginFood(Body __0, Item __1, out FoodSnapshot __state)
        {
            __state = Traits.IsOurs(__0) && (Traits.Authority() || CharacterRuntime.IsLocalBody(__0))
                ? FoodTraits.Capture(__0, __1) : null;
        }

        private static void FinishFood(Body __0, Item __1, FoodSnapshot __state, Exception __exception)
        {
            if (__state != null) FoodTraits.After(__0, __1, __state, __exception == null);
        }
    }

    internal static class MoodAllowedHooks
    {
        internal static void NutritionPrefix(Body __instance, out float __state)
        {
            __state = __instance != null ? __instance.happiness : 0f;
        }

        internal static void NutritionPostfix(Body __instance, float __state)
        {
            if (__instance == null) return;
            float delta = __instance.happiness - __state;
            if (delta > 0f && Traits.IsOurs(__instance)) CharacterMood.AllowGain(__instance, delta);
        }
    }

    [HarmonyPatch(typeof(ElderThornbackBehaviour), "OnDestroy")]
    internal static class ElderMoodAllowedPatch
    {
        internal sealed class ElderState
        {
            internal bool Valid;
            internal Vector3 Position;
        }

        [HarmonyPrefix]
        private static void Before(ElderThornbackBehaviour __instance, out ElderState __state)
        {
            __state = null;
            if (__instance == null || WorldGeneration.world == null) return; // scene teardown / menu unload
            var build = __instance.GetComponent<BuildingEntity>();
            if (build == null || build.health > 0f) return; // only actual death at zero health
            var local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (local == null) return;
            __state = new ElderState { Valid = true, Position = __instance.transform.position };
        }

        [HarmonyPostfix]
        private static void After(ElderState __state)
        {
            if (__state == null || !__state.Valid || !Traits.Authority()) return;
            const float reward = 40f;
            const float range = 45f;
            var local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            foreach (var body in CharacterRuntime.GetActiveBodies(Content.CharacterId))
            {
                if (body == null || !Traits.IsOurs(body)) continue;
                if (Vector3.Distance(body.transform.position, __state.Position) > range) continue;
                CharacterMood.Track(body);
                if (!ReferenceEquals(body, local)) body.happiness += reward; // remote dragonkin on the authority peer
                CharacterMood.AllowGain(body, reward);
                Traits.Once("elder", "elder death mood reward allowed for in-range dragonkin.");
            }
        }
    }

    /// <summary>
    /// Bloodthirst: a living creature's death near a dragonkin feeds full mood (authority peer only).
    /// Guards are indestructible BuildingEntities and do not pass CheckDamage's death path, so they are
    /// intentionally left to their own code; the Elder keeps its dedicated +40 reward and is excluded here.
    /// </summary>
    [HarmonyPatch(typeof(BuildingEntity), "CheckDamage")]
    internal static class CreatureKillMoodPatch
    {
        internal static float Reward = 5f;
        private const float Range = 45f;
        private static readonly object Marker = new object();
        private static readonly ConditionalWeakTable<BuildingEntity, object> Rewarded = new ConditionalWeakTable<BuildingEntity, object>();

        [HarmonyPrefix]
        private static void Before(BuildingEntity __instance)
        {
            if (__instance == null || !Traits.Authority() || !__instance.animal || __instance.indestructible || __instance.health >= 0.5f) return;
            try
            {
                if (Rewarded.TryGetValue(__instance, out _)) return;
                Rewarded.Add(__instance, Marker);
            }
            catch { return; }
            if (__instance.GetComponent<ElderThornbackBehaviour>() != null) return;
            float reward = Mathf.Clamp(Reward, 0f, 100f);
            if (!(reward > 0f)) return;
            Vector3 position = __instance.transform.position;
            foreach (var body in CharacterRuntime.GetActiveBodies(Content.CharacterId))
            {
                if (body == null || !body.alive || !Traits.IsOurs(body)) continue;
                if (Vector3.Distance(body.transform.position, position) > Range) continue;
                CharacterMood.Track(body);
                body.happiness += reward;
                CharacterMood.AllowGain(body, reward);
                Traits.Once("creature-kill", "living creature death granted full mood +" + reward.ToString("0.##") + " to nearby dragonkin.");
            }
        }
    }

    // ---------------------------------------------------------------- dragon mind: mind wipe immunity

    internal static class MindwipeSuppressor
    {
        internal static bool Suppress(MindwipeScript script)
        {
            var body = script != null ? script.GetComponent<Body>() : null;
            if (!Traits.IsOurs(body)) return true;
            body.mindWipe = null;
            UnityEngine.Object.Destroy(script);
            Traits.Once("mindwipe", "mind wipe suppressed.");
            return false;
        }
    }

    [HarmonyPatch(typeof(MindwipeScript), "Start")]
    internal static class MindwipeStartPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(MindwipeScript __instance) => MindwipeSuppressor.Suppress(__instance);
    }

    [HarmonyPatch(typeof(MindwipeScript), "Update")]
    internal static class MindwipeUpdatePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(MindwipeScript __instance) => MindwipeSuppressor.Suppress(__instance);
    }

    [HarmonyPatch(typeof(MindwipeScript), "WipeRoutine")]
    internal static class MindwipeRoutinePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(MindwipeScript __instance) => MindwipeSuppressor.Suppress(__instance);
    }

    // ---------------------------------------------------------------- claws and adaptive dragon body

    [HarmonyPatch(typeof(Body), nameof(Body.Attack))]
    internal static class DragonClawAttackPatch
    {
        internal sealed class ClawState
        {
            internal float Damage, Structural, Cooldown, ClawHealth;
        }

        [HarmonyPrefix]
        private static void Before(Body __instance, AttackInfo atk, out ClawState __state)
        {
            __state = null;
            if (__instance == null || atk == null || !atk.unarmed || !Traits.IsOurs(__instance)) return;
            __state = new ClawState { Damage = atk.damage, Structural = atk.structuralDamage, Cooldown = atk.cooldown, ClawHealth = __instance.clawHealth };
            float power = DragonTuning.ClawPower(__instance.skills?.STR ?? DragonTuning.BaseLevel);
            atk.damage *= power;
            atk.structuralDamage *= power;
            atk.cooldown *= 0.75f;
            Traits.Once("claws", "dragon claws: STR-scaled damage and digging, cooldown x0.75.");
        }

        [HarmonyPostfix]
        private static void After(Body __instance, AttackInfo atk, ClawState __state)
        {
            RestoreAttackInfo(__instance, atk, __state);
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Body __instance, AttackInfo atk, ClawState __state, Exception __exception)
        {
            // Postfix does not run when the original Attack throws; a shared AttackInfo must not keep 1.5x.
            RestoreAttackInfo(__instance, atk, __state);
            return __exception;
        }

        private static void RestoreAttackInfo(Body __instance, AttackInfo atk, ClawState __state)
        {
            if (__instance == null || atk == null) return;
            // Restore the shared AttackInfo if another mod reuses a cached instance (prevents 1.5^N compounding).
            if (__state != null)
            {
                atk.damage = __state.Damage;
                atk.structuralDamage = __state.Structural;
                atk.cooldown = __state.Cooldown;
            }
            if (Traits.IsOurs(__instance))
            {
                // No clawHealth wear: never lower than before the hit.
                if (__state != null && __instance.clawHealth < __state.ClawHealth) __instance.clawHealth = __state.ClawHealth;
            }
        }
    }

    [HarmonyPatch(typeof(Limb), nameof(Limb.Dismember))]
    internal static class AdaptiveDismemberPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Limb __instance)
        {
            if (__instance == null || !Traits.Adaptive(__instance.body)) return true;
            Traits.Once("adaptive-limbs", "amputation prevented by adaptive dragon body.");
            return false;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.RemoveEye))]
    internal static class AdaptiveEyePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance)
        {
            if (!Traits.Adaptive(__instance)) return true;
            Traits.Once("adaptive-eyes", "eye loss prevented by adaptive dragon body.");
            return false;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Disfigure))]
    internal static class AdaptiveJawPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance)
        {
            if (!Traits.Adaptive(__instance)) return true;
            Traits.Once("adaptive-jaw", "jaw loss prevented by adaptive dragon body.");
            return false;
        }
    }

    // ---------------------------------------------------------------- raw dragon plasma handling (drink only)

    internal static class FluidDrinker
    {
        private const string CarrierId = "dden.loongnova.fluid-carrier";
        private static readonly Dictionary<Body, Queue<string>> PendingByBody = new Dictionary<Body, Queue<string>>();
        private static MethodInfo _pushHealth;
        private static bool _pushHealthLookedUp;

        internal static bool IsLnFluid(string id)
        {
            return id == "dden.loongnova.medical-fluid" || id == "dden.loongnova.circulation-fluid" ||
                   id == "dden.loongnova.regeneration-fluid" || id == "dden.loongnova.awakening-fluid" ||
                   id == "dden.loongnova.neural-resilience-fluid";
        }

        private static Queue<string> QueueFor(Body body)
        {
            if (!PendingByBody.TryGetValue(body, out var queue))
            {
                queue = new Queue<string>();
                PendingByBody[body] = queue;
            }
            return queue;
        }

        internal static void Begin(WaterContainerItem container, Body body)
        {
            if (body == null || !Traits.IsOurs(body)) return;
            var queue = QueueFor(body);
            queue.Clear();
            if (container == null) return;
            var item = container.GetComponent<Item>();
            if (item != null && item.id == CarrierId)
            {
                try
                {
                    var type = Traits.LoongType("FluidSlots");
                    var method = type?.GetMethod("Selected", Traits.AllStatic);
                    string selected = method?.Invoke(null, new object[] { item }) as string;
                    if (IsLnFluid(selected)) queue.Enqueue(selected);
                }
                catch (Exception ex)
                {
                    Traits.Once("fluid-slot", "carrier slot read failed: " + ex.GetBaseException().Message);
                }
                return;
            }
            if (container.stack == null) return;
            foreach (var stack in container.stack)
                if (stack != null && stack.amount > 0f && IsLnFluid(stack.liquidId)) queue.Enqueue(stack.liquidId);
        }

        internal static void End(Body body)
        {
            if (body != null) PendingByBody.Remove(body);
        }

        internal static bool ApplyDrinkPrefix(float amount, Body body)
        {
            if (body == null || !Traits.IsOurs(body)) return true;
            string id = null;
            if (PendingByBody.TryGetValue(body, out var queue) && queue.Count > 0) id = queue.Dequeue();
            if (!Traits.Authority()) return false; // host applies; client suppresses the raw negative path and waits for sync
            if (IsLnFluid(id) && amount > 0f)
            {
                float dose = Mathf.Clamp(amount / 100f, 0.05f, 2f); // 100 mL = standard half-effect dose
                ApplyHalf(id, body, dose);
                PushHealth(body);
            }
            return false; // suppress RawDragonPlasmaEffects.ApplyDrink: no vomit, no raw aftereffect
        }

        private static void PushHealth(Body body)
        {
            try
            {
                if (!_pushHealthLookedUp)
                {
                    _pushHealthLookedUp = true;
                    var type = Traits.LoongType("MedicalEffects");
                    _pushHealth = type?.GetMethod("PushHealth", Traits.AllStatic, null, new[] { typeof(Body) }, null);
                }
                _pushHealth?.Invoke(null, new object[] { body });
            }
            catch (Exception ex)
            {
                Traits.Once("fluid-push-fail", "MedicalEffects.PushHealth failed: " + ex.GetBaseException().Message);
            }
        }

        private static void ApplyHalf(string id, Body body, float dose)
        {
            int intelligence = body.skills?.INT ?? DragonTuning.BaseLevel;
            float benefit = dose * DragonTuning.PlasmaPower(intelligence);
            float wait = DragonTuning.PlasmaWait(intelligence);
            switch (id)
            {
                case "dden.loongnova.medical-fluid":
                {
                    var status = Traits.BodyStatus(body, "DragonLifeBlessing");
                    if (status == null) break;
                    float remaining = Traits.GetFloat(status, "Remaining");
                    if (remaining <= 0f) Traits.SetFloat(status, "Delay", 5f * dose * wait);
                    Traits.SetFloat(status, "RapidRemaining", Mathf.Max(Traits.GetFloat(status, "RapidRemaining"), 5f * benefit));
                    Traits.SetFloat(status, "Remaining", Mathf.Max(remaining, 60f * benefit));
                    Traits.Once("fluid-medical", "medical plasma: dose- and INT-scaled DragonLifeBlessing (base 100mL => 60s, rapid 5s).");
                    break;
                }
                case "dden.loongnova.circulation-fluid":
                {
                    var status = Traits.BodyStatus(body, "CirculationSupport");
                    if (status == null) break;
                    Traits.SetFloat(status, "Remaining", Mathf.Max(Traits.GetFloat(status, "Remaining"), 30f * benefit));
                    Traits.SetFloat(status, "Recovery", 0f);
                    Traits.Once("fluid-circulation", "circulation plasma: dose- and INT-scaled support (base 100mL => 30s, no recovery coma).");
                    break;
                }
                case "dden.loongnova.awakening-fluid":
                {
                    var status = Traits.BodyStatus(body, "NeuralAwakening");
                    if (status == null) break;
                    Traits.SetFloat(status, "Remaining", Mathf.Max(Traits.GetFloat(status, "Remaining"), 90f * benefit));
                    Traits.SetFloat(status, "Sleep", 0f);
                    Traits.SetBool(status, "OwnsSleep", false);
                    Traits.Once("fluid-awakening", "awakening plasma: dose- and INT-scaled NeuralAwakening (base 100mL => 90s, no sleep phase).");
                    break;
                }
                case "dden.loongnova.neural-resilience-fluid":
                    body.brainGrowSickness = 0f;
                    body.brainHealth = Mathf.Min(100f, body.brainHealth + 5f * benefit);
                    Traits.Once("fluid-resilience", "resilience plasma: cleared brainGrowSickness, no NeuralResilience charge.");
                    break;
                case "dden.loongnova.regeneration-fluid":
                    RegrowHalf(body, dose, wait);
                    break;
            }
        }

        private static void RegrowHalf(Body body, float dose, float wait)
        {
            try
            {
                var type = Traits.LoongType("DelayedRegrowth");
                var schedule = type?.GetMethod("Schedule", Traits.AllStatic);
                if (schedule == null || body.limbs == null) return;
                Limb anchor = null;
                bool face = body.eyeGone || body.bothEyesGone || body.disfigured;
                if (face && body.limbs.Length > 0) anchor = body.limbs[0];
                if (anchor == null)
                {
                    foreach (var limb in body.limbs)
                    {
                        if (limb == null || limb.dismembered || limb.prostheticInfo.hasProsthetic ||
                            limb.isHead || limb.isVital || limb.isAbdomen) continue;
                        bool missing = false;
                        foreach (var neighbor in limb.connectedLimbs)
                            if (neighbor != null && neighbor.dismembered && !neighbor.prostheticInfo.hasProsthetic &&
                                !neighbor.isHead && !neighbor.isVital && !neighbor.isAbdomen &&
                                neighbor.distanceToHeart > limb.distanceToHeart) { missing = true; break; }
                        if (!missing) continue;
                        anchor = limb;
                        break;
                    }
                }
                if (anchor == null) return;
                int maximum = dose >= 1.5f ? 2 : 1;
                bool scheduled = (bool)schedule.Invoke(null, new object[] { anchor, maximum });
                if (!scheduled) return;
                var status = Traits.LimbStatus(anchor, "LimbGrowth");
                Traits.SetFloat(status, "Remaining", 22.5f * dose * wait);
                Traits.Once("fluid-regeneration", "regeneration plasma: dose- and INT-scaled regrowth (base 100mL => 22.5s, one limb, no coma).");
            }
            catch (Exception ex)
            {
                Traits.Once("fluid-regeneration-fail", "regeneration plasma half-effect failed: " + ex.GetBaseException().Message);
            }
        }
    }

    [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.Drink))]
    internal static class FluidDrinkPatch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Before(WaterContainerItem __instance, Body body)
        {
            FluidDrinker.Begin(__instance, body);
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Body body, Exception __exception)
        {
            // Also runs when Drink throws: the per-body queue must never leak into a later unrelated drink.
            FluidDrinker.End(body);
            return __exception;
        }
    }

    // ---------------------------------------------------------------- hidden Dragon Stomach / Dragon Body and [Poikilotherm]

    [HarmonyPatch(typeof(Vomiter), "Update")]
    internal static class DragonStomachPatch
    {
        private static AccessTools.FieldRef<Vomiter, float> _vomitTime;
        private static bool _initialized;

        private static bool EnsureField()
        {
            if (_initialized) return _vomitTime != null;
            _initialized = true;
            try { _vomitTime = AccessTools.FieldRefAccess<Vomiter, float>("vomitTime"); }
            catch (Exception ex) { Traits.Once("stomach-field", "Vomiter.vomitTime unavailable: " + ex.GetBaseException().Message); }
            return _vomitTime != null;
        }

        private static bool IsOurs(Vomiter v) => v != null && Traits.IsOurs(v.GetComponent<Body>());

        [HarmonyPrefix]
        private static void Before(Vomiter __instance)
        {
            if (EnsureField() && IsOurs(__instance)) _vomitTime(__instance) = 0f;
        }

        [HarmonyPostfix]
        private static void After(Vomiter __instance)
        {
            if (EnsureField() && IsOurs(__instance)) _vomitTime(__instance) = 0f;
        }
    }

    [HarmonyPatch(typeof(Recipe), "get_visible")]
    internal static class LoongRecipeVisibilityPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Recipe __instance, ref bool __result)
        {
            if (!LoongNovaCharacterPlugin.AutoUnlockRecipes) return true;
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (!Traits.IsOurs(body) || !RecipeAccess.IsLoongNovaRecipe(__instance)) return true;
            HiddenTraits.EnsureRecipes(body);
            __result = true;
            return false;
        }
    }

    internal static class RecipeAccessPatches
    {
        internal static void AllowsPostfix(Body body, ref bool __result)
        {
            if (!LoongNovaCharacterPlugin.AutoUnlockRecipes || !Traits.IsOurs(body)) return;
            HiddenTraits.EnsureRecipes(body);
            __result = true;
        }
    }

    // Corpse sight/dig penalty immunity is now a generic library rule
    // (CharacterModifierProfile.CorpsePenaltyImmunity -> CUCharacterLib.CharacterCorpseGuard).
    // The guard snapshots only happiness/sicknessAmount/eyeScareTime and rolls them back for this
    // character; it never writes Body.charType and keeps comments, desensitisation, sounds and drops.
    // Together's CorpseScriptMultiplayerRewrite is hooked by the library by reflection.

    // ---------------------------------------------------------------- food must not trigger direct vomiting either

    [HarmonyPatch(typeof(Vomiter), nameof(Vomiter.Vomit))]
    internal static class FoodVomitGuardPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Vomiter __instance)
        {
            var body = __instance != null ? __instance.GetComponent<Body>() : null;
            return !(Traits.IsOurs(body) && FoodTraits.IsEating(body));
        }
    }

    [HarmonyPatch(typeof(Vomiter), nameof(Vomiter.VomitBlood))]
    internal static class FoodBloodVomitGuardPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Vomiter __instance)
        {
            var body = __instance != null ? __instance.GetComponent<Body>() : null;
            return !(Traits.IsOurs(body) && FoodTraits.IsEating(body));
        }
    }

    // Stamina drain / metabolism / nausea immunity are consumed automatically from CharacterModifierProfile
    // by CUCharacterLib 0.4.3 (HandleBody/Jump/Attack, BaseHungerRate/BaseThirstRate). Dragonkin-specific
    // rules below (claw wear, tool refusal, corpse handling, homeotherm) stay in this extension.

    // Lockpicking (opening crates/doors): restore claw wear for the dragonkin, but keep the hand pain feedback intact.
    [HarmonyPatch(typeof(LockpingMinigame), "Update", new[] { typeof(List<RaycastResult>) })]
    internal static class LockpickClawWearPatch
    {
        [HarmonyPrefix]
        private static void Before(LockpingMinigame __instance, out float __state)
        {
            __state = float.NaN;
            var body = Minigame.game != null ? Minigame.game.body : null;
            if (body != null && Traits.IsOurs(body)) __state = body.clawHealth;
        }

        [HarmonyPostfix]
        private static void After(LockpingMinigame __instance, float __state)
        {
            if (float.IsNaN(__state)) return;
            var body = Minigame.game != null ? Minigame.game.body : null;
            if (body == null || !Traits.IsOurs(body)) return;
            if (body.clawHealth < __state)
            {
                body.clawHealth = __state;
                Traits.Once("lockpick-claw-restore", "lockpicking claw durability loss restored; hand pain feedback left untouched.");
            }
        }
    }

    // ---------------------------------------------------------------- dragonkin disdains mundane held tools/guns
    // Only intercepts the held-item UseItemInHand path (attacks, digging, firing) for non-LoongNova tools/guns.
    // Inventory/medical UseItem, useLimbAction, pickups, wearables and other items stay untouched.

    [HarmonyPatch(typeof(Body), nameof(Body.UseItemInHand))]
    internal static class DragonkinRefusesMundaneToolsPatch
    {
        private const float RefusalCooldownSeconds = 2f;
        private sealed class Cooldown { internal float NextSayAt; }
        private static readonly ConditionalWeakTable<Body, Cooldown> Cooldowns = new ConditionalWeakTable<Body, Cooldown>();
        private static readonly HashSet<string> NaturalToolItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "claws" };

        [HarmonyPrefix]
        private static bool Prefix(Body __instance)
        {
            try
            {
                if (__instance == null || !__instance.conscious || !Traits.IsOurs(__instance)) return true;
                int slot = __instance.handSlot;
                if (!__instance.HoldingItem(slot)) return true;
                var item = __instance.GetItem(slot);
                if (item == null || item.Stats == null || !item.Stats.usable || !item.Stats.usableWithLMB) return true;
                if (!IsMundaneToolOrGun(item)) return true;

                Traits.Once("refuse-tool-" + item.id, "dragonkin refuses mundane held tool/gun '" + item.id + "'; attack cancelled and quote spoken.");
                float now = Time.unscaledTime;
                var cooldown = Cooldowns.GetValue(__instance, _ => new Cooldown());
                if (now >= cooldown.NextSayAt)
                {
                    cooldown.NextSayAt = now + RefusalCooldownSeconds;
                    try
                    {
                        bool zh = (Locale.currentLangName ?? string.Empty).StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                        __instance.talker?.Talk(zh ? "吾不屑于使用人类的小玩意" : "I disdain these little human trinkets");
                    }
                    catch (Exception ex)
                    {
                        Traits.Once("refuse-tool-talk", "refusal speech failed: " + ex.GetBaseException().Message);
                    }
                }
                return false; // cancel this attack/dig/shoot; do NOT fall back to claws
            }
            catch (Exception ex)
            {
                Traits.Once("refuse-tool-error", "dragonkin tool refusal failed: " + ex.GetBaseException().Message);
                return true;
            }
        }

        internal static bool RefusesHeldNow(Body body)
        {
            if (body == null || !body.conscious || !Traits.IsOurs(body)) return false;
            int slot = body.handSlot;
            if (!body.HoldingItem(slot)) return false;
            var item = body.GetItem(slot);
            return item != null && item.Stats != null && item.Stats.usable && item.Stats.usableWithLMB && IsMundaneToolOrGun(item);
        }

        internal static bool IsMundaneToolOrGun(Item item)
        {
            string id = item.id ?? string.Empty;
            if (NaturalToolItems.Contains(id)) return false; // vanilla natural claws are not a man-made tool
            if (IsLoongNovaItem(item)) return false;
            var stats = item.Stats;
            if (stats == null) return false;
            if (stats.HasTag("gun") || stats.HasTag("tool")) return true;
            if (string.Equals(stats.category, "tool", StringComparison.OrdinalIgnoreCase)) return true;
            if (stats.autoAttack) return true; // custom-category tools/guns without the usual tags
            return false;
        }

        private static bool IsLoongNovaItem(Item item)
        {
            string id = item.id ?? string.Empty;
            if (id.StartsWith("dden.loongnova.", StringComparison.OrdinalIgnoreCase)) return true;
            try
            {
                if (ItemRegistry.TryGetOwnerModGuid(id, out var owner) && !string.IsNullOrEmpty(owner) &&
                    (string.Equals(owner, "com.dden.loongnova", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(owner, "com.dden.loongnovacharacter", StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            catch { }
            return false;
        }
    }

    /// <summary>Together still announces a predicted held-item use in its UseItemInHand postfix even when
    /// our prefix cancelled the action. Clear that pending announcement for a refusing dragonkin so other
    /// peers never execute the useAction/play its sound, and the use does not stay half-finished.</summary>
    internal static class TogetherRefuseUseHooks
    {
        internal static void ClearPendingPrefix()
        {
            try
            {
                var local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (!DragonkinRefusesMundaneToolsPatch.RefusesHeldNow(local)) return;
                var type = AccessTools.TypeByName("Together.Body_UseItemInHand_MultiplayerPatch");
                if (type == null) return;
                var pendingField = AccessTools.Field(type, "_pending");
                if (pendingField != null)
                {
                    var pending = pendingField.GetValue(null);
                    var onField = pending != null ? pending.GetType().GetField("on", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) : null;
                    if (onField != null)
                    {
                        onField.SetValue(pending, false);
                        pendingField.SetValue(null, pending);
                    }
                }
                var lightField = AccessTools.Field(type, "_hostLight");
                if (lightField != null) lightField.SetValue(null, false);
            }
            catch (Exception ex)
            {
                Traits.Once("together-refuse-clear", "Together use-item announcement clear failed: " + ex.GetBaseException().Message);
            }
        }
    }

}
