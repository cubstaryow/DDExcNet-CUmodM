using TMPro;
using UnityEngine;
using HarmonyLib;

namespace CUCharacterLib
{
    /// <summary>Applies CharacterDefinition.TalkerStyle (bubble color/font/font size) to a character's Talker.</summary>
    public static class CharacterTalkerStyles
    {
        public static void ApplyTo(Body body)
        {
            if (body == null) return;
            var talker = body.talker != null ? body.talker : body.GetComponent<Talker>();
            ApplyTo(talker);
        }

        public static void ApplyTo(Talker talker)
        {
            if (talker == null || talker.text == null) return;
            var body = talker.body != null ? talker.body : talker.GetComponent<Body>();
            if (body == null || !CharacterRuntime.TryGetDefinition(body, out var definition) || definition.TalkerStyle == null) return;
            var style = definition.TalkerStyle;
            if (style.Color.HasValue) talker.text.color = style.Color.Value;
            if (style.Font != null) talker.text.font = style.Font;
            if (style.FontSize > 0f) talker.text.fontSize = style.FontSize;
        }
    }

    [HarmonyPatch(typeof(Talker), "Start")]
    internal static class CharacterTalkerStyleStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Talker __instance)
        {
            try { CharacterTalkerStyles.ApplyTo(__instance); }
            catch (System.Exception ex) { CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Talker] style apply failed: " + ex.GetBaseException().Message); }
        }
    }
}
