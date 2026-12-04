using System;
using System.Collections.Generic;
using System.Reflection;
using EnhancedTools.Rewrite;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Patches;

internal static class SavedRecipeModePatch
{
    private static FieldInfo preparedScope, preparedPayload, forcePlayerLoad, pendingMpLoad;

    internal static bool Install(Harmony harmony)
    {
        var attached = new List<(MethodBase Target, MethodInfo Patch)>();
        try
        {
            var coordinator = AccessTools.TypeByName("CUCoreLib.Saving.SaveCoordinator");
            var prepare = coordinator == null ? null : AccessTools.Method(coordinator, "PrepareRestoreFromSaveFile");
            var state = prepare?.ReturnType;
            preparedScope = state == null ? null : AccessTools.Field(state, "Scope");
            preparedPayload = state == null ? null : AccessTools.Field(state, "Payload");
            if (preparedScope == null || !preparedScope.FieldType.IsEnum || preparedPayload?.FieldType != typeof(JObject))
                throw new MissingMemberException("CCL prepared save scope/payload contract changed.");

            var mpLoad = AccessTools.TypeByName("Together.SaveSystem_LoadGame_MultiplayerPatch");
            if (mpLoad != null)
            {
                forcePlayerLoad = AccessTools.Field(mpLoad, "force");
                pendingMpLoad = AccessTools.Field(AccessTools.TypeByName("Together.SavesystemPatch"), "PendingLoadMpSave");
                if (forcePlayerLoad?.FieldType != typeof(bool) || pendingMpLoad?.FieldType != typeof(bool))
                    throw new MissingMemberException("MP recursive save-load contract changed.");
            }

            var load = AccessTools.Method(typeof(SaveSystem), "TryLoadGame");
            Attach(load, nameof(BeginLoad), prefix: true);
            Attach(prepare, nameof(Prepared));
            Attach(load, nameof(EndLoad), finalizer: true);
            return true;
        }
        catch (Exception error)
        {
            foreach (var entry in attached) harmony.Unpatch(entry.Target, entry.Patch);
            Plugin.Logger?.LogError("ET saved recipe mode protection unavailable: " + error.GetBaseException().Message);
            return false;
        }

        void Attach(MethodBase target, string name, bool prefix = false, bool finalizer = false)
        {
            if (target == null) throw new MissingMethodException("Saved recipe mode target missing: " + name);
            var method = AccessTools.Method(typeof(SavedRecipeModePatch), name);
            var patch = new HarmonyMethod(method) { priority = prefix ? Priority.First : Priority.Last };
            if (prefix) patch.before = new[] { "CasualtiesMP", "net.cucorelib" };
            else patch.after = new[] { "CasualtiesMP", "net.cucorelib" };
            attached.Add((target, method));
            if (prefix) harmony.Patch(target, prefix: patch);
            else if (finalizer) harmony.Patch(target, finalizer: patch);
            else harmony.Patch(target, postfix: patch);
        }
    }

    private static void BeginLoad() => SavedRecipeMode.BeginLoad(SaveSystem.loadedRun ||
        pendingMpLoad?.GetValue(null) is bool pending && pending, forcePlayerLoad?.GetValue(null) is bool forced && forced);

    private static void Prepared(object __result)
    {
        if (__result == null) return;
        SavedRecipeMode.ObservePrepared(preparedScope.GetValue(__result)?.ToString(), preparedPayload.GetValue(__result) as JObject);
    }

    private static Exception EndLoad(Exception __exception)
    {
        SavedRecipeMode.EndLoad(__exception == null && SaveSystem.loadedRun);
        return __exception;
    }
}
