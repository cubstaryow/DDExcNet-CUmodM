// SPDX-License-Identifier: MPL-2.0
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CUCharacterLib;
using HarmonyLib;

namespace WhiteDragon;

[HarmonyPatch(typeof(Item), nameof(Item.SetupItems))]
internal static class Cocoa
{
    private static readonly HashSet<MethodInfo> Patched = new();

    // Resolve the actual vanilla callbacks after setup instead of relying on lambda numbers.
    [HarmonyPriority(Priority.First)]
    private static void Postfix()
    {
        if (Item.GlobalItems.TryGetValue("chocolatebar", out var bar))
            Install(bar.useAction?.Method, typeof(Item));
        if (Liquids.Registry.TryGetValue("chocolatemilk", out var milk))
            Install(milk.onDrink?.Method, typeof(Liquids));
    }

    private static void Install(MethodInfo method, System.Type owner)
    {
        if (method?.DeclaringType?.DeclaringType != owner || Patched.Contains(method)) return;
        new Harmony(Plugin.Id).Patch(method, transpiler: new HarmonyMethod(typeof(Cocoa), nameof(FilterCocoa)));
        Patched.Add(method);
    }

    private static IEnumerable<CodeInstruction> FilterCocoa(IEnumerable<CodeInstruction> instructions)
    {
        // Only suppress the direct cocoa penalty. Body.Eat still handles overeating and injuries.
        var sickness = AccessTools.Field(typeof(Body), nameof(Body.sicknessAmount));
        foreach (var code in instructions)
        {
            if (code.opcode == OpCodes.Stfld && sickness.Equals(code.operand))
            {
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(Cocoa), nameof(ApplySickness));
            }
            yield return code;
        }
    }

    private static void ApplySickness(Body body, float value)
    {
        if (!CharacterRuntime.Is(body, Plugin.Id))
        {
            body.sicknessAmount = value;
            return;
        }
        // Vanilla adds 20 per bite or 120 per litre. Reward only the consumed portion.
        if (CharacterRuntime.IsAuthoritative())
            body.happiness += Growth.Cocoa(value - body.sicknessAmount);
    }
}
