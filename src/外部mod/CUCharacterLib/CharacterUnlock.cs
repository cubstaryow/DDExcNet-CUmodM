using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUCharacterLib
{
    public sealed class CharacterUnlockContext
    {
        public string CharacterId;
        public CharacterDefinition Definition;
    }

    /// <summary>
    /// Generic character unlock persistence/rules. A character with AlwaysUnlocked=false can register a predicate
    /// (which may read GetCount counters recorded by Record); unlocked state is stored in PlayerPrefs. The library
    /// does not automatically hook game kill/craft events yet: extensions call Record or the predicate directly.
    /// </summary>
    public static class CharacterUnlock
    {
        private const string UnlockPrefix = "net.cucharacterlib.unlock.";
        private const string CountPrefix = "net.cucharacterlib.count.";
        private static readonly Dictionary<string, Func<CharacterUnlockContext, bool>> Rules =
            new Dictionary<string, Func<CharacterUnlockContext, bool>>(StringComparer.OrdinalIgnoreCase);

        public static bool RegisterRule(string characterId, Func<CharacterUnlockContext, bool> rule)
        {
            if (string.IsNullOrWhiteSpace(characterId) || rule == null) return false;
            Rules[characterId.Trim()] = rule;
            return true;
        }

        public static bool IsUnlocked(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId)) return false;
            characterId = characterId.Trim();
            if (!CharacterRegistry.TryGet(characterId, out var definition)) return false;
            if (definition.AlwaysUnlocked) return true;
            if (PlayerPrefs.GetInt(UnlockPrefix + characterId, 0) != 0) return true;
            if (Rules.TryGetValue(characterId, out var rule))
            {
                try
                {
                    if (rule(new CharacterUnlockContext { CharacterId = characterId, Definition = definition }))
                    {
                        MarkUnlocked(characterId);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Unlock] rule for '" + characterId + "' threw: " + ex.GetBaseException().Message);
                }
            }
            return false;
        }

        public static void MarkUnlocked(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId)) return;
            PlayerPrefs.SetInt(UnlockPrefix + characterId.Trim(), 1);
        }

        public static void ResetUnlocked(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId)) return;
            PlayerPrefs.DeleteKey(UnlockPrefix + characterId.Trim());
        }

        public static void Record(string category, string key, int amount = 1)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(key) || amount == 0) return;
            string fullKey = CountPrefix + category.Trim() + "." + key.Trim();
            PlayerPrefs.SetInt(fullKey, Mathf.Max(0, PlayerPrefs.GetInt(fullKey, 0) + amount));
        }

        public static int GetCount(string category, string key)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(key)) return 0;
            return PlayerPrefs.GetInt(CountPrefix + category.Trim() + "." + key.Trim(), 0);
        }

    }
}
