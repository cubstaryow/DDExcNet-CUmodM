using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    public sealed class CharacterCalculationContext
    {
        public Body Body;
        public CharacterDefinition Definition;
        public string SlotId;
        public bool IsAuthority;
        public bool IsLocal;
    }

    public delegate float CharacterCalculation(CharacterCalculationContext context, float baseValue);

    public enum CharacterCalculationScope
    {
        /// <summary>Only the authority peer evaluates it (default; host writes the result into CharacterStates).</summary>
        Authority,
        /// <summary>Only the owning local client evaluates it for prediction/UI; never published as authority.</summary>
        Local,
        /// <summary>Both peers may evaluate it independently.</summary>
        Both
    }

    /// <summary>
    /// Per-character named calculations. Registration is local content; authority results are published into
    /// CharacterStates (key "calc:&lt;name&gt;"), which CCL syncs to clients and the save provider persists.
    /// Clients should read TryGetPublished for Authority calculations; Evaluate falls back to baseValue there.
    /// </summary>
    public static class CharacterCalculations
    {
        private sealed class Entry
        {
            internal string Key;
            internal CharacterCalculationScope Scope;
            internal CharacterCalculation Calculation;
        }

        private const string StatePrefix = "calc:";
        private static readonly Dictionary<string, List<Entry>> ByCharacter =
            new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);

        public static bool Register(string characterId, string key, CharacterCalculation calculation, CharacterCalculationScope scope = CharacterCalculationScope.Authority)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(key) || calculation == null) return false;
            string id = characterId.Trim();
            if (!ByCharacter.TryGetValue(id, out var list)) ByCharacter[id] = list = new List<Entry>();
            list.RemoveAll(e => string.Equals(e.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
            list.Add(new Entry { Key = key.Trim(), Scope = scope, Calculation = calculation });
            return true;
        }

        public static IReadOnlyList<string> GetRegistered(string characterId)
        {
            var result = new List<string>();
            if (!string.IsNullOrWhiteSpace(characterId) && ByCharacter.TryGetValue(characterId.Trim(), out var list))
                foreach (var entry in list) result.Add(entry.Key);
            return result;
        }

        private static bool TryGetEntry(string characterId, string key, out Entry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(key)) return false;
            if (!ByCharacter.TryGetValue(characterId.Trim(), out var list)) return false;
            foreach (var candidate in list)
                if (string.Equals(candidate.Key, key.Trim(), StringComparison.OrdinalIgnoreCase)) { entry = candidate; return true; }
            return false;
        }

        /// <summary>Evaluate the registered calculation if its scope permits this peer; otherwise returns baseValue.</summary>
        public static float Evaluate(Body body, string key, float baseValue)
        {
            if (!CharacterRuntime.TryGetDefinition(body, out var definition)) return baseValue;
            if (!TryGetEntry(definition.Id, key, out var entry)) return baseValue;
            bool authority = CharacterRuntime.IsAuthoritative();
            bool local = CharacterRuntime.IsLocalBody(body);
            if (entry.Scope == CharacterCalculationScope.Authority && !authority) return baseValue;
            if (entry.Scope == CharacterCalculationScope.Local && !local) return baseValue;
            try
            {
                return entry.Calculation(new CharacterCalculationContext
                {
                    Body = body, Definition = definition, SlotId = CharacterRuntime.GetSlotId(body),
                    IsAuthority = authority, IsLocal = local
                }, baseValue);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Calc] '" + key + "' for '" + definition.Id + "' threw: " + ex.GetBaseException().Message);
                return baseValue;
            }
        }

        /// <summary>Authority-only evaluate + publish into CharacterStates (CCL-synced and saved with the body).</summary>
        public static bool EvaluateAndPublish(Body body, string key, float baseValue, out float result)
        {
            result = baseValue;
            if (body == null || !CharacterRuntime.IsAuthoritative() || !CharacterRuntime.TryGetDefinition(body, out var definition)) return false;
            if (!TryGetEntry(definition.Id, key, out var entry) || entry.Scope == CharacterCalculationScope.Local) return false;
            result = Evaluate(body, key, baseValue);
            return CharacterStates.Set(body, StatePrefix + key.Trim(), JToken.FromObject(result));
        }

        public static void Publish(Body body, string key, float value)
        {
            if (body == null || string.IsNullOrWhiteSpace(key) || !CharacterRuntime.IsAuthoritative()) return;
            CharacterStates.Set(body, StatePrefix + key.Trim(), JToken.FromObject(value));
        }

        public static bool TryGetPublished(Body body, string key, out float value)
        {
            value = 0f;
            if (body == null || string.IsNullOrWhiteSpace(key)) return false;
            if (!CharacterStates.TryGet(body, StatePrefix + key.Trim(), out var token) || token == null) return false;
            try
            {
                if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)
                {
                    value = token.Value<float>();
                    return true;
                }
                if (token.Type == JTokenType.String && float.TryParse(token.Value<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
            }
            catch { }
            return false;
        }
    }
}
