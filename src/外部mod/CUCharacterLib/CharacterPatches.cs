using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    [HarmonyPatch(typeof(PreRunScript), "Awake")]
    internal static class PreRunScriptAwakePatch
    {
        private static void Postfix(PreRunScript __instance)
        {
            try
            {
                CharacterMenu.OnMenuAwake(__instance);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogError("[CUCharacterLib] menu Awake patch failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(PreRunScript), "Start")]
    internal static class PreRunScriptStartPatch
    {
        [HarmonyPriority(0)]
        private static void Postfix(PreRunScript __instance)
        {
            try
            {
                CharacterMenu.OnMenuStart(__instance);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogError("[CUCharacterLib] menu Start patch failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(PreRunScript), "UpdateCharacterText")]
    internal static class PreRunScriptUpdateCharacterTextPatch
    {
        private static void Postfix(PreRunScript __instance)
        {
            try
            {
                CharacterMenu.OnUpdateCharacterText(__instance);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] UpdateCharacterText patch failed: " + ex.Message);
            }
        }
    }

    [HarmonyPatch(typeof(PreRunScript), "SelectCharacter")]
    internal static class PreRunScriptSelectCharacterPatch
    {
        private static void Prefix(int chr)
        {
            try
            {
                CharacterMenu.OnSelectCharacterPrefix(chr);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] SelectCharacter patch failed: " + ex.Message);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerCamera), "SpawnCharacter")]
    internal static class PlayerCameraSpawnCharacterPatch
    {
        private static void Postfix(int chr, ref GameObject __result)
        {
            try
            {
                if (__result == null) return;
                var body = __result.GetComponentInChildren<Body>(true);
                if (body == null) return;

                if (SaveSystem.loadedRun)
                {
                    CharacterSession.Clear();
                    CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] spawn during save load (template #" + chr + "); waiting for CCL body provider restore.");
                    return;
                }

                if (CharacterMenu.TryGetSelected(out var definition) &&
                    CharacterRegistry.TryGetTemplate(definition, out int template) &&
                    template == chr)
                {
                    CharacterSession.LocalId = definition.Id;
                    bool fresh = CharacterRuntime.Apply(definition, body, applyStats: true, selected: true);
                    CharacterRuntime.RefreshWoundView(definition, body);
                    CharacterLibPlugin.Log?.LogInfo(
                        "[CUCharacterLib] spawned custom character '" + definition.Id + "' (template #" + chr +
                        ", body.charType=" + body.charType + ", fresh=" + fresh + ", skills " +
                        body.skills?.STR + "/" + body.skills?.RES + "/" + body.skills?.INT + ").");
                }
                else if (!string.IsNullOrEmpty(CharacterMenu.SelectedId))
                {
                    CharacterLibPlugin.Log?.LogWarning(
                        "[CUCharacterLib] selected character '" + CharacterMenu.SelectedId + "' does not match spawned template #" + chr + "; leaving vanilla body.");
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogError("[CUCharacterLib] SpawnCharacter patch failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(Locale), "GetCharacter", new Type[] { typeof(string) })]
    internal static class LocaleGetCharacterPatch
    {
        private static bool Prefix(string str, ref List<string> __result)
        {
            try
            {
                var main = PlayerCamera.main;
                if (main == null || main.body == null) return true;
                if (!CharacterRuntime.TryGetId(main.body, out var id)) return true;
                if (!CharacterRegistry.TryGet(CharacterIdOrEmpty(id), out var definition)) return true;
                var resolved = ResolveDialogue(definition, str);
                if (resolved == null || resolved.Count == 0) return true;
                __result = resolved;
                return false;
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] Locale.GetCharacter patch failed: " + ex.Message);
            }
            return true;
        }

        private static string CharacterIdOrEmpty(string id) => id ?? string.Empty;

        internal static List<string> ResolveDialogue(CharacterDefinition definition, string key)
        {
            if (definition == null) return null;
            if (CharacterRegistry.TryGetDialogue(definition, key, out var line))
            {
                var resolved = line.ResolveShared();
                if (resolved != null && resolved.Count > 0) return resolved;
            }
            var fallback = definition.DefaultDialogue != null ? definition.DefaultDialogue.Resolve() : null;
            return string.IsNullOrEmpty(fallback) ? null : new List<string> { fallback };
        }
    }

    [HarmonyPatch(typeof(Locale), nameof(Locale.GetPauseQuote))]
    internal static class LocaleGetPauseQuotePatch
    {
        private static bool Prefix(string type, ref string __result)
        {
            try
            {
                var main = PlayerCamera.main;
                if (main == null || main.body == null) return true;
                if (!CharacterRuntime.TryGetId(main.body, out var id) || !CharacterRegistry.TryGet(id, out var definition)) return true;
                if (!CharacterRegistry.TryGetPauseQuote(definition, type, out var line) &&
                    !CharacterRegistry.TryGetPauseQuote(definition, "normal", out line)) return true;
                var resolved = LocaleGetCharacterPatch.ResolveDialogue(definition, line.Key);
                if (resolved == null || resolved.Count == 0) return true;
                __result = resolved[0];
                return false;
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] pause quote patch failed: " + ex.Message);
                return true;
            }
        }
    }

    [HarmonyPatch]
    internal static class TalkerRawTokenPatch
    {
        [HarmonyPatch(typeof(Talker), "Talk", new[] { typeof(string), typeof(Limb), typeof(bool), typeof(bool) })]
        private static void Prefix(Talker __instance, ref string text)
        {
            try
            {
                if (__instance == null || string.IsNullOrEmpty(text)) return;
                var body = __instance.GetComponent<Body>();
                var definition = CharacterRuntime.GetDefinition(body);
                if (definition == null || definition.TalkReplacements == null) return;
                if (definition.TalkReplacements.TryGetValue(text, out var replacement) && replacement != null)
                {
                    var value = replacement.Resolve();
                    if (!string.IsNullOrEmpty(value)) text = value;
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] Talker token patch failed: " + ex.Message);
            }
        }
    }
}
