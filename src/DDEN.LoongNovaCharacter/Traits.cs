using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using CUCharacterLib;
using CUCoreLib.Helpers;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    /// <summary>Shared runtime state and cached reflection helpers for the LoongNova character.</summary>
    internal static class Traits
    {
        internal static ManualLogSource Log;
        private static readonly HashSet<string> LoggedOnce = new HashSet<string>();
        internal const BindingFlags AllInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        internal const BindingFlags AllStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private static Assembly _loongAssembly;
        private static readonly Dictionary<string, Type> TypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> FieldCache = new Dictionary<Type, Dictionary<string, FieldInfo>>();
        private static readonly Dictionary<string, MethodInfo> BodyStatusMethods = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MethodInfo> LimbStatusMethods = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);

        internal static bool IsOurs(Body body)
        {
            // O(1) lookup through CUCharacterLib's active CharacterIdentity index.
            return body != null && CharacterRuntime.Is(body, Content.CharacterId);
        }

        internal static bool Adaptive(Body body)
        {
            return IsOurs(body) && body.skills != null && body.skills.RES > DragonTuning.LastGrowthLevel;
        }

        internal static bool Authority() => CharacterRuntime.IsAuthoritative();

        internal static void Once(string key, string message)
        {
            if (!LoggedOnce.Add(key)) return;
            Log?.LogInfo("[DDEN.LoongNovaCharacter] " + message);
        }

        // ------------------------------------------------------------ cached LoongNova reflection bridge

        internal static Assembly LoongAssembly()
        {
            if (_loongAssembly != null) return _loongAssembly;
            _loongAssembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DDEN.LoongNova");
            return _loongAssembly;
        }

        internal static Type LoongType(string name)
        {
            if (TypeCache.TryGetValue(name, out var cached)) return cached;
            var found = LoongAssembly()?.GetType("DDEN.LoongNova." + name, false);
            if (found != null) TypeCache[name] = found;
            return found;
        }

        internal static FieldInfo Field(Type type, string name)
        {
            if (type == null) return null;
            if (!FieldCache.TryGetValue(type, out var map)) FieldCache[type] = map = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
            if (map.TryGetValue(name, out var field)) return field;
            field = type.GetField(name, AllInstance);
            if (field != null) map[name] = field;
            return field;
        }

        internal static object BodyStatus(Body body, string typeName)
        {
            try
            {
                if (body == null) return null;
                if (!BodyStatusMethods.TryGetValue(typeName, out var method))
                {
                    var type = LoongType(typeName);
                    if (type == null) return null;
                    method = typeof(StatusExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "GetStatus" && m.IsGenericMethodDefinition &&
                                              m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Body));
                    if (method == null) return null;
                    method = method.MakeGenericMethod(type);
                    BodyStatusMethods[typeName] = method;
                }
                return method.Invoke(null, new object[] { body });
            }
            catch (Exception ex)
            {
                Once("status-" + typeName, "status bridge failed for " + typeName + ": " + ex.GetBaseException().Message);
                return null;
            }
        }

        internal static object LimbStatus(Limb limb, string typeName)
        {
            try
            {
                if (limb == null) return null;
                if (!LimbStatusMethods.TryGetValue(typeName, out var method))
                {
                    var type = LoongType(typeName);
                    if (type == null) return null;
                    method = typeof(StatusExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "GetStatus" && m.IsGenericMethodDefinition &&
                                              m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Limb));
                    if (method == null) return null;
                    method = method.MakeGenericMethod(type);
                    LimbStatusMethods[typeName] = method;
                }
                return method.Invoke(null, new object[] { limb });
            }
            catch (Exception ex)
            {
                Once("status-" + typeName, "limb status bridge failed for " + typeName + ": " + ex.GetBaseException().Message);
                return null;
            }
        }

        internal static float GetFloat(object target, string field)
        {
            if (target == null) return 0f;
            var f = Field(target.GetType(), field);
            return f != null ? Convert.ToSingle(f.GetValue(target)) : 0f;
        }

        internal static void SetFloat(object target, string field, float value)
        {
            if (target == null) return;
            var f = Field(target.GetType(), field);
            if (f != null && f.FieldType == typeof(float)) f.SetValue(target, value);
        }

        internal static void SetBool(object target, string field, bool value)
        {
            if (target == null) return;
            var f = Field(target.GetType(), field);
            if (f != null && f.FieldType == typeof(bool)) f.SetValue(target, value);
        }
    }

    /// <summary>Configurable dragonkin rule values copied into CharacterModifierProfile when Content.Create runs.</summary>
    internal static class DragonTuning
    {
        internal const int BaseLevel = 12;
        internal const int LastGrowthLevel = 22;
        internal const float BaseArmor = 1.25f;
        internal const int GrowthCap = 100;
        private static int Early(int level) => Mathf.Clamp(level, 0, BaseLevel);
        private static int Middle(int level) => Mathf.Clamp(level, BaseLevel, LastGrowthLevel) - BaseLevel;
        private static int Late(int level) => Mathf.Clamp(level, LastGrowthLevel, GrowthCap) - LastGrowthLevel;
        private static float PowerGain(int level) => 0.01f * Early(level) + 0.05f * Middle(level) + 0.005f * Late(level);
        internal static float ClawPower(int level) => 1.5f + PowerGain(level);
        internal static float PlasmaPower(int level) => 1f + PowerGain(level);
        internal static float PlasmaWait(int level) => 1f - 0.005f * Early(level) - 0.03f * Middle(level) - 0.002f * Late(level);
        internal static float RecoveryFactor(int level) => level > LastGrowthLevel
            ? 1f + 0.005f * Late(level) : 0.01f * Early(level) + 0.06f * Middle(level);

        internal static float DirtGain(int level) =>
            0.75f - Early(level) / 48f - 0.025f * Middle(level) - 0.0025f * Late(level);
        internal static float CleaningSpeed(int level) =>
            0.2f + 0.025f * Early(level) + 0.05f * Middle(level) + 0.005f * Late(level);

        // Preserve small corrections lost when writing the native float at high frame rates.
        internal static float RegulateWeight(float offset, int level, float seconds, ref double remainder)
        {
            const float kgPerUnit = 0.34f;
            const float boundary = 2f / kgPerUnit;
            float excess = Mathf.Abs(offset) - boundary;
            if (excess <= 0f)
            {
                remainder = 0;
                return offset;
            }
            float kgPerMinute = 0.03f + Early(level) * (0.03f / BaseLevel)
                + Middle(level) * (0.06f / (LastGrowthLevel - BaseLevel))
                + Late(level) * (0.12f / (GrowthCap - LastGrowthLevel));
            float strength = Mathf.Min(1f, excess * kgPerUnit / 3f);
            double step = kgPerMinute * strength * seconds / (60.0 * kgPerUnit);
            double next = offset > 0f
                ? Math.Max(boundary, offset + remainder - step)
                : Math.Min(-boundary, offset + remainder + step);
            float result = (float)next;
            remainder = next - result;
            return result;
        }

        // Keep the 20% armor floor. Early RES improves wounds, then armor rises to 52.5% at 22.
        internal static float ArmorBonus(int level)
        {
            float remaining = level > LastGrowthLevel
                ? 0.4f - 0.001f * (Late(level) - 1)
                : 0.8f - 0.0325f * Middle(level);
            return 1f / (BaseArmor * remaining);
        }

        // Vanilla Body.happiness spans -100..+100 (spawn ~10); -50 prevents deep depression without jumping start mood to +50.
        internal const float MoodFloor = -50f;
        internal const float StaminaDrainMultiplier = 0.2f;
        internal const float HungerRateMultiplier = 1.6f;
        internal const float ThirstRateMultiplier = 0.8f;
        internal static float NegativeMoodLossMultiplier = 0.5f;
        internal static float OrdinaryMoodGainMultiplier = 0.5f;
    }

    internal sealed class FoodSnapshot
    {
        internal float Happiness, Sickness, Radiation, VenomCurrent, VenomTotal, Septic, InternalBleeding, BrainHealth;
        internal float BloodVolume, Stamina, Energy;
        internal float[] Skin = new float[32], Muscle = new float[32], Pain = new float[32], Bleed = new float[32], Infection = new float[32];
        internal bool[] Broken = new bool[32], Dismembered = new bool[32];
        internal bool[] Infected = new bool[32];
        internal Limb[] Limbs = new Limb[32];
        internal int Count;
        internal bool Meat;
        internal float Condition, Hunger, Thirst, Oxygen, Respiration, Consciousness, Stroke;
        internal float Slowdown, Cooldown, Shock, Dirtyness, Viscosity, Snow;
        internal Body Owner;
        internal FoodSnapshot Previous;

        internal void Ensure(int count)
        {
            if (Skin.Length >= count) return;
            int size = Math.Max(count, Skin.Length * 2);
            Skin = new float[size]; Muscle = new float[size]; Pain = new float[size]; Bleed = new float[size]; Infection = new float[size];
            Infected = new bool[size]; Limbs = new Limb[size];
            Broken = new bool[size]; Dismembered = new bool[size];
        }
    }

    /// <summary>Dragon constitution + bloodthirst food handling around food callbacks.</summary>
    internal static class FoodTraits
    {
        internal const float RawMoodBonus = 1.5f;
        [ThreadStatic] private static FoodSnapshot _active;
        [ThreadStatic] private static FoodSnapshot _free;
        private delegate bool TryNutrition(Item item, out float value);
        private static TryNutrition _nutritionTryValue;
        private static bool _nutritionLookupDone;

        private static readonly HashSet<string> FoodIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "bloodsac", "venomgland", "geofruit", "bread", "cake", "frigiantfruit", "popfruit", "spicevineleaf",
            "helluce", "heatfernsponge", "stonefruitopen", "banana", "foliagemeal", "burger", "pancake",
            "pizzaslice", "bucketofchicken", "popcorn", "steak", "pemmican", "cookies", "chips", "cereal",
            "dogfood", "hardcandy", "fleshchunk", "candybar", "chocolatebar", "paprikash", "foliage", "redfoliage",
            "exposedcore", "browncap", "funguschunk", "dryfoliage", "nutrientbar", "experimentflesh", "animalflesh",
            "cookedanimalflesh", "internalorgans", "blobflesh", "cactusflesh", "mushpear"
        };

        private static readonly HashSet<string> ExtraRawIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static bool IsEating(Body body)
        {
            for (var s = _active; s != null; s = s.Previous)
                if (ReferenceEquals(s.Owner, body)) return true;
            return false;
        }

        internal static void ConfigureExtraRaw(string csv)
        {
            ExtraRawIds.Clear();
            if (string.IsNullOrWhiteSpace(csv)) return;
            foreach (var piece in csv.Split(',', ';', ' '))
            {
                var id = piece.Trim();
                if (id.Length > 0) ExtraRawIds.Add(id);
            }
        }

        internal static bool IsKnownFood(string id, ItemInfo info) =>
            FoodIds.Contains(id) || ExtraRawIds.Contains(id) || info?.category == "food";

        internal static bool IsFood(Item item)
        {
            if (item == null) return false;
            if (IsKnownFood(item.id, item.Stats)) return true;
            try
            {
                if (!_nutritionLookupDone)
                {
                    _nutritionLookupDone = true;
                    var type = Traits.LoongType("SolidFoodNutrition");
                    var method = type?.GetMethod("TryValue", Traits.AllStatic, null, new[] { typeof(Item), typeof(float).MakeByRefType() }, null);
                    if (method != null) _nutritionTryValue = (TryNutrition)Delegate.CreateDelegate(typeof(TryNutrition), method);
                }
                return _nutritionTryValue != null && _nutritionTryValue(item, out _);
            }
            catch (Exception ex)
            {
                Traits.Once("food-il-fail", "SolidFoodNutrition bridge unavailable: " + ex.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>Meat = raw or cooked flesh: vanilla meat quality, or an extra food id configured by the user.</summary>
        internal static bool IsMeat(Item item)
        {
            if (item == null) return false;
            string id = item.id ?? string.Empty;
            if (ExtraRawIds.Contains(id)) return true;
            var qualities = item.Stats?.qualities;
            if (qualities != null)
            {
                foreach (var q in qualities)
                    if (q != null && q.id == "meat") return true;
            }
            return false;
        }

        internal static FoodSnapshot Capture(Body body, Item item)
        {
            if (!IsFood(item) || IsEating(body)) return null;
            var s = _free ?? new FoodSnapshot();
            _free = s.Previous;
            s.Meat = IsMeat(item);
            s.Condition = item.condition;
            s.Hunger = body.hunger; s.Thirst = body.thirst; s.Oxygen = body.bloodOxygen;
            s.Respiration = body.respiratoryRate; s.Consciousness = body.consciousness; s.Stroke = body.strokeAmount;
            s.Slowdown = body.temporarySlowdown; s.Cooldown = body.attackCooldown; s.Shock = body.shock;
            s.Dirtyness = body.dirtyness; s.Viscosity = body.bloodViscosity; s.Snow = body.snowAmount;
            s.Happiness = body.happiness; s.Sickness = body.sicknessAmount; s.Radiation = body.radiationSickness;
            s.VenomCurrent = body.venomCurrent; s.VenomTotal = body.venomTotal; s.Septic = body.septicShock;
            s.InternalBleeding = body.internalBleeding; s.BrainHealth = body.brainHealth;
            s.BloodVolume = body.bloodVolume; s.Stamina = body.stamina; s.Energy = body.energy;
            s.Count = body.limbs?.Length ?? 0;
            if (body.limbs != null)
            {
                s.Ensure(body.limbs.Length);
                for (int i = 0; i < body.limbs.Length; i++)
                {
                    var limb = body.limbs[i];
                    s.Limbs[i] = limb;
                    if (limb == null) continue;
                    s.Infected[i] = limb.infected;
                    s.Skin[i] = limb.skinHealth; s.Muscle[i] = limb.muscleHealth; s.Pain[i] = limb.pain;
                    s.Bleed[i] = limb.bleedAmount; s.Infection[i] = limb.infectionAmount;
                    s.Broken[i] = limb.broken; s.Dismembered[i] = limb.dismembered;
                }
            }
            s.Owner = body;
            s.Previous = _active;
            _active = s;
            return s;
        }

        internal static void After(Body body, Item item, FoodSnapshot snap, bool success)
        {
            _active = snap.Previous;
            try
            {
                if (!Traits.IsOurs(body)) return;
                Restore(body, snap);
                if (!success || !snap.Meat || (item != null && !(item.condition < snap.Condition))) return;
                body.happiness += RawMoodBonus;
                CharacterMood.AllowGain(body, body.happiness - snap.Happiness);
            }
            finally
            {
                Array.Clear(snap.Limbs, 0, snap.Count);
                snap.Owner = null;
                snap.Previous = _free;
                _free = snap;
            }
        }

        private static void Restore(Body body, FoodSnapshot snap)
        {
            body.happiness = Mathf.Max(body.happiness, snap.Happiness);
            body.hunger = Mathf.Max(body.hunger, snap.Hunger);
            body.thirst = Mathf.Max(body.thirst, snap.Thirst);
            body.bloodOxygen = Mathf.Max(body.bloodOxygen, snap.Oxygen);
            body.respiratoryRate = Mathf.Max(body.respiratoryRate, snap.Respiration);
            body.consciousness = Mathf.Max(body.consciousness, snap.Consciousness);
            body.strokeAmount = Mathf.Min(body.strokeAmount, snap.Stroke);
            body.temporarySlowdown = Mathf.Min(body.temporarySlowdown, snap.Slowdown);
            body.attackCooldown = Mathf.Min(body.attackCooldown, snap.Cooldown);
            body.shock = Mathf.Min(body.shock, snap.Shock);
            body.dirtyness = Mathf.Min(body.dirtyness, snap.Dirtyness);
            body.snowAmount = Mathf.Min(body.snowAmount, snap.Snow);
            if (Mathf.Abs(body.bloodViscosity) > Mathf.Abs(snap.Viscosity)) body.bloodViscosity = snap.Viscosity;
            body.sicknessAmount = Mathf.Min(body.sicknessAmount, snap.Sickness);
            body.radiationSickness = Mathf.Min(body.radiationSickness, snap.Radiation);
            body.venomCurrent = Mathf.Min(body.venomCurrent, snap.VenomCurrent);
            body.venomTotal = Mathf.Min(body.venomTotal, snap.VenomTotal);
            body.septicShock = Mathf.Min(body.septicShock, snap.Septic);
            body.internalBleeding = Mathf.Min(body.internalBleeding, snap.InternalBleeding);
            body.brainHealth = Mathf.Max(body.brainHealth, snap.BrainHealth);
            body.bloodVolume = Mathf.Max(body.bloodVolume, snap.BloodVolume);
            body.stamina = Mathf.Max(body.stamina, snap.Stamina);
            body.energy = Mathf.Max(body.energy, snap.Energy);
            if (body.limbs != null)
            {
                for (int i = 0; i < body.limbs.Length && i < snap.Count; i++)
                {
                    var limb = body.limbs[i];
                    if (limb == null || !ReferenceEquals(limb, snap.Limbs[i])) continue;
                    if (!snap.Infected[i]) limb.infected = false;
                    limb.skinHealth = Mathf.Max(limb.skinHealth, snap.Skin[i]);
                    limb.muscleHealth = Mathf.Max(limb.muscleHealth, snap.Muscle[i]);
                    limb.pain = Mathf.Min(limb.pain, snap.Pain[i]);
                    limb.bleedAmount = Mathf.Min(limb.bleedAmount, snap.Bleed[i]);
                    limb.infectionAmount = Mathf.Min(limb.infectionAmount, snap.Infection[i]);
                    if (!snap.Broken[i] && limb.broken) limb.broken = false;
                    if (!snap.Dismembered[i] && limb.dismembered) limb.dismembered = false;
                }
            }
        }
    }

    internal sealed class DragonBodyAbility : CharacterBodyAbility
    {
        private readonly CharacterEffect _armor = new CharacterEffect
        {
            Id = "loongnova.adaptive-armor",
            Attribute = nameof(CharacterModifierProfile.ArmorMultiplier),
            Operation = ModifierOperation.Multiply, Stacking = EffectStacking.Replace, Persistent = false
        };
        private static readonly CharacterModifierProfile AdaptiveRecovery = new CharacterModifierProfile
        {
            SkinRecovery = 2f, MuscleRecovery = 2f, BleedingRecovery = 1.5f, InfectionRecovery = 1.5f,
            PainRecovery = 6f, BoneRecovery = 1f, BloodRecovery = 1f, OxygenRecovery = 1f,
            BrainRecovery = 0.3f, InternalBleedingRecovery = 0.5f, SepsisRecovery = 0.5f,
            RadiationRecovery = 0.5f, VenomRecovery = 0.5f
        };
        private float _originalWeight;
        private static readonly CharacterModifierProfile WoundRecovery = new CharacterModifierProfile
        {
            SkinRecovery = 2f, MuscleRecovery = 2f, BleedingRecovery = 1.5f, PainRecovery = 6f
        };
        private bool _retryArmor;
        private DragonScaleCleaning _scales;
        private double _weightRemainder;
        private static int Level(Body body) => Mathf.Clamp(body.skills?.RES ?? DragonTuning.BaseLevel,
            0, DragonTuning.GrowthCap);

        public override void OnAttached(Body body)
        {
            _originalWeight = body.weightVisualOffset;
            _weightRemainder = 0;
            body.weightVisualOffset = HiddenTraits.WeightBaselineOffset;
            _scales.Reset(body.dirtyness);
            HiddenTraits.EnsureRecipes(body);
            if (Traits.Authority()) SyncArmor(body);
        }

        public override void OnStateRestored(Body body)
        {
            _weightRemainder = 0;
            _scales.Reset(body.dirtyness);
            if (Traits.Authority()) SyncArmor(body);
        }

        public override void OnDetached(Body body)
        {
            body.weightVisualOffset = _originalWeight;
        }

        private void SyncArmor(Body body)
        {
            int level = Level(body);
            if (level <= DragonTuning.BaseLevel)
                CharacterEffects.Remove(body, _armor.Id);
            else
            {
                _armor.Value = DragonTuning.ArmorBonus(level);
                if (!CharacterEffects.Apply(body, _armor)) { _retryArmor = true; return; }
            }
            _retryArmor = false;
        }

        public override void OnLevelsChanged(Body body, CharacterLevels previous, CharacterLevels current)
        {
            if (previous.Resilience != current.Resilience) SyncArmor(body);
        }

        private static void Maintain(Body body, CharacterUpdateContext context)
        {
            body.weightVisualOffset = HiddenTraits.WeightBaselineOffset;
            body.clawHealth = 100f;
            body.temperature = HiddenTraits.FixedTemperature;
            if (context.IsAuthority) body.strokeAmount = 0f;
        }

        public override void BeforeBodyUpdate(Body body, CharacterUpdateContext context)
        {
            Maintain(body, context);
            if (context.IsAuthority && context.DeltaTime > 0)
                _scales.Before(ref body.dirtyness, Level(body));
        }

        public override void AfterBodyUpdate(Body body, CharacterUpdateContext context)
        {
            Maintain(body, context);
            if (!context.IsAuthority) return;
            int level = Level(body);
            if (context.DeltaTime > 0)
            {
                _scales.After(ref body.dirtyness, level, context.DeltaTime);
                body.weightOffset = DragonTuning.RegulateWeight(body.weightOffset, level, context.DeltaTime, ref _weightRemainder);
            }
            if (_retryArmor) SyncArmor(body);
            bool awakened = level > DragonTuning.LastGrowthLevel;
            CharacterRecovery.Apply(body, awakened ? AdaptiveRecovery : WoundRecovery,
                context.DeltaTime * DragonTuning.RecoveryFactor(level));
            if (!awakened) return;
            body.disfigured = false;
            body.eyeGone = false;
            body.bothEyesGone = false;
        }
    }
}
