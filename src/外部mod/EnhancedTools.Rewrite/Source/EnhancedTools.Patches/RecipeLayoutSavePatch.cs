using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EnhancedTools.Rewrite;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Patches;

// Installed as one guarded group. Nothing patches JSON globally or modifies save
// files: the two substitutions act only inside the verified recipe-load callers.
internal static class RecipeLayoutSavePatch
{
    internal static bool Installed { get; private set; }

    internal static bool Install(Harmony harmony)
    {
        var attached = new List<(MethodBase Target, MethodInfo Patch)>();
        try
        {
            Attach(AccessTools.Method(typeof(Recipes), "SetUpRecipes"), nameof(AfterSetup), false);
            Attach(AccessTools.Method(typeof(SaveSystem), "TryLoadGame"), nameof(NativeLoad), true);
            var checkpoint = AccessTools.TypeByName("Together.PlayerCheckpoint");
            if (checkpoint != null) Attach(AccessTools.Method(checkpoint, "ReadCrafted", new[] { typeof(string) }), nameof(MpCrafted), true);
            Installed = true;
            RecipeLayoutState.CaptureDefinitions();
            return true;
        }
        catch (Exception error)
        {
            foreach (var entry in attached) harmony.Unpatch(entry.Target, entry.Patch);
            Installed = false;
            Plugin.Logger?.LogError("ET recipe layout protection unavailable: exact load hook did not match. " + error.GetBaseException().Message);
            return false;
        }

        void Attach(MethodBase target, string method, bool transpiler)
        {
            if (target == null) throw new MissingMethodException("Recipe layout target missing: " + method);
            var patch = AccessTools.Method(typeof(RecipeLayoutSavePatch), method);
            var hm = new HarmonyMethod(patch) { after = new[] { "net.cucorelib", "CasualtiesMP" }, priority = Priority.Last };
            attached.Add((target, patch));
            if (transpiler) harmony.Patch(target, transpiler: hm);
            else harmony.Patch(target, postfix: hm);
        }
    }

    private static void AfterSetup() => RecipeLayoutState.CaptureDefinitions();

    internal static IEnumerable<CodeInstruction> NativeLoad(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var matches = code.Where(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt)
            && i.operand is MethodInfo method && method.DeclaringType == typeof(JToken)
            && method.Name == "ToObject" && method.IsGenericMethod
            && method.GetGenericArguments().Length == 1 && method.GetGenericArguments()[0] == typeof(SavedRecipeData)
            && method.GetParameters().Length == 0).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Expected exactly one SavedRecipeData conversion; found " + matches.Length + ".");
        matches[0].opcode = OpCodes.Call;
        matches[0].operand = AccessTools.Method(typeof(RecipeLayoutState), nameof(RecipeLayoutState.ReadProgress));
        return code;
    }

    internal static IEnumerable<CodeInstruction> MpCrafted(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var parse = AccessTools.Method(typeof(JObject), nameof(JObject.Parse), new[] { typeof(string) });
        var matches = code.Where(i => i.Calls(parse)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Expected exactly one ReadCrafted JSON parse; found " + matches.Length + ".");
        matches[0].opcode = OpCodes.Call;
        matches[0].operand = AccessTools.Method(typeof(RecipeLayoutState), nameof(RecipeLayoutState.ReadCrafted));
        return code;
    }
}
