using HarmonyLib;
using System.Collections.Generic;
using System.Reflection.Emit;
using UnityEngine;

namespace CUCharacterLib
{
    public static class CharacterMetabolism
    {
        public static float HungerLimit(Body body) => Limit(CharacterModifiers.Get(body).HungerCapacity, 125f);
        public static float ThirstLimit(Body body) => Limit(CharacterModifiers.Get(body).ThirstCapacity, 250f);

        internal static float Limit(float value, float fallback) =>
            value > 0 && !float.IsInfinity(value) ? Mathf.Clamp(value, 1, 1000) : fallback;

        // Match both sides of Eat's cap together, or leave that method unchanged.
        internal static IEnumerable<CodeInstruction> ReplaceCaps(IEnumerable<CodeInstruction> instructions, bool eating)
        {
            var code = new List<CodeInstruction>(instructions);
            var hunger = AccessTools.Field(typeof(Body), nameof(Body.hunger));
            var thirst = AccessTools.Field(typeof(Body), nameof(Body.thirst));
            var clamp = AccessTools.Method(typeof(Mathf), nameof(Mathf.Clamp), new[] { typeof(float), typeof(float), typeof(float) });
            var indexes = new List<int>();
            for (int i = 1; i + 1 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldc_R4) continue;
                float value = (float)code[i].operand;
                if (eating)
                {
                    if (value == 125 && (code[i-1].LoadsField(hunger) || code[i+1].StoresField(hunger))) indexes.Add(i);
                }
                else if (i + 2 < code.Count && code[i+1].Calls(clamp) &&
                    ((value == 125 && code[i+2].StoresField(hunger)) || (value == 250 && code[i+2].StoresField(thirst)))) indexes.Add(i);
            }
            if (indexes.Count != 2)
            {
                CharacterLibPlugin.Log?.LogWarning("Metabolism limits unchanged: " + (eating ? "Eat" : "HandleBody"));
                return code;
            }
            for (int n = indexes.Count - 1; n >= 0; n--)
            {
                int i = indexes[n];
                var name = (float)code[i].operand == 125 ? nameof(HungerLimit) : nameof(ThirstLimit);
                code[i].opcode = OpCodes.Ldarg_0;
                code[i].operand = null;
                code.Insert(i+1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CharacterMetabolism), name)));
            }
            return code;
        }
    }

    public readonly struct CharacterIntake
    {
        public readonly bool IsDrink;
        public readonly int FoodType;
        public readonly float Nutrition, Weight, Hydration;

        internal CharacterIntake(bool drink, int type, float nutrition, float weight, float hydration)
        {
            IsDrink = drink;
            FoodType = type;
            Nutrition = nutrition;
            Weight = weight;
            Hydration = hydration;
        }
    }

    // Observe actual net changes after template restrictions and caps. Never replay an item action.
    internal struct IntakeFrame
    {
        private CharacterIdentity _identity;
        private string _instance;
        private float _hunger, _weight, _thirst, _thirstLimit;
        private int _type;

        internal CharacterModifierProfile Begin(Body body, int type)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity) || !body.alive ||
                CharacterBoundItems.Loading || !CharacterRuntime.IsAuthoritative()) return null;
            _identity = identity;
            _instance = identity.InstanceId;
            _type = type;
            _hunger = body.hunger;
            _weight = body.weightOffset;
            _thirst = body.thirst;
            var profile = CharacterModifiers.Get(body);
            _thirstLimit = CharacterMetabolism.Limit(profile.ThirstCapacity, 0);
            return profile;
        }

        internal void Finish(Body body, bool drink)
        {
            if (_identity == null || body == null || !body.alive || _instance != _identity.InstanceId ||
                !CharacterIdentity.TryGetActive(body, out var current) || current != _identity) return;
            if (drink && _thirstLimit > 0 && body.thirst > _thirst)
                body.thirst = Mathf.Min(body.thirst, Mathf.Max(_thirstLimit, _thirst));
            CharacterAbilities.DispatchIntake(body, new CharacterIntake(drink, _type,
                body.hunger - _hunger, body.weightOffset - _weight, body.thirst - _thirst));
        }

        internal static float Adjust(float original, float factor) =>
            original > 0 ? original * CharacterModifiers.SafeFactor(factor, 0, 10) : original;
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Eat), new[] { typeof(float), typeof(float), typeof(int) })]
    internal static class CharacterEating
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            CharacterMetabolism.ReplaceCaps(instructions, true);

        private static void Prefix(Body __instance, ref float __0, ref float __1, int __2, out IntakeFrame __state)
        {
            __state = default;
            var p = __state.Begin(__instance, __2);
            if (p == null) return;
            __0 = IntakeFrame.Adjust(__0, p.NutritionMultiplier);
            __1 = IntakeFrame.Adjust(__1, p.FoodWeightMultiplier);
        }

        private static void Postfix(Body __instance, IntakeFrame __state, bool __runOriginal)
        {
            if (__runOriginal) __state.Finish(__instance, false);
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Drink), new[] { typeof(float) })]
    internal static class CharacterDrinking
    {
        private static void Prefix(Body __instance, ref float __0, out IntakeFrame __state)
        {
            __state = default;
            var p = __state.Begin(__instance, 0);
            if (p != null) __0 = IntakeFrame.Adjust(__0, p.HydrationMultiplier);
        }

        private static void Postfix(Body __instance, IntakeFrame __state, bool __runOriginal)
        {
            if (__runOriginal) __state.Finish(__instance, true);
        }
    }
}
