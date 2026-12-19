using System;
using System.Collections.Generic;
using System.Linq;

namespace CUCharacterLib
{
    public sealed class CharacterAbilityInfo
    {
        public string Id;
        public string Description;
    }

    public sealed class CharacterCapabilityInfo
    {
        public string CharacterId;
        public string Name;
        public bool IsPlaceholder;
        public string Template;
        public List<string> AuthorityOperations = new List<string>();
        public List<string> StateKeys = new List<string>();
        public List<string> BoundItems = new List<string>();
        public List<CharacterAbilityInfo> Abilities = new List<CharacterAbilityInfo>();
    }

    /// <summary>
    /// Overview of what every registered custom character can do: declared abilities, authority operations,
    /// synced state keys and bound item ids. The library itself maintains these catalogs; character mods
    /// contribute entries through CharacterAuthority / CharacterStates / CharacterBoundItems / RegisterAbility.
    /// </summary>
    public static class CharacterCapabilities
    {
        private static readonly Dictionary<string, List<CharacterAbilityInfo>> ByCharacter =
            new Dictionary<string, List<CharacterAbilityInfo>>(StringComparer.OrdinalIgnoreCase);

        public static bool RegisterAbility(string characterId, string abilityId, string description = null)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(abilityId)) return false;
            characterId = characterId.Trim();
            abilityId = abilityId.Trim();
            if (!ByCharacter.TryGetValue(characterId, out var list))
                ByCharacter[characterId] = list = new List<CharacterAbilityInfo>();
            foreach (var ability in list)
            {
                if (!string.Equals(ability.Id, abilityId, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(description)) ability.Description = description;
                return true;
            }
            list.Add(new CharacterAbilityInfo { Id = abilityId, Description = description ?? string.Empty });
            return true;
        }

        public static IReadOnlyList<CharacterAbilityInfo> GetAbilities(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId) || !ByCharacter.TryGetValue(characterId.Trim(), out var list))
                return Array.Empty<CharacterAbilityInfo>();
            var result = new List<CharacterAbilityInfo>(list.Count);
            foreach (var ability in list)
                result.Add(new CharacterAbilityInfo { Id = ability.Id, Description = ability.Description });
            return result;
        }

        public static CharacterCapabilityInfo Get(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId)) return null;
            characterId = characterId.Trim();
            CharacterDefinition definition = null;
            CharacterRegistry.TryGet(characterId, out definition);
            if (definition == null && !ByCharacter.ContainsKey(characterId) && !CharacterBoundItems.HasRegistrations(characterId)) return null;
            var info = new CharacterCapabilityInfo
            {
                CharacterId = definition != null ? definition.Id : characterId,
                Name = definition != null && definition.Name != null ? definition.Name.Resolve() : string.Empty,
                IsPlaceholder = definition != null && definition.IsNetworkPlaceholder,
                Template = definition != null ? definition.Template : string.Empty
            };
            if (definition != null)
            {
                info.AuthorityOperations.AddRange(CharacterAuthority.GetOperations(definition.Id));
                info.StateKeys.AddRange(CharacterStates.GetDeclaredKeys(definition.Id));
                foreach (var bound in CharacterBoundItems.GetRegistrations(definition.Id))
                    info.BoundItems.Add(bound.ItemId);
                info.Abilities.AddRange(GetAbilities(definition.Id));
                foreach (var abilityId in CharacterAbilities.GetRegistered(definition.Id))
                    if (!info.Abilities.Any(a => string.Equals(a.Id, "ability:" + abilityId, StringComparison.OrdinalIgnoreCase)))
                        info.Abilities.Add(new CharacterAbilityInfo { Id = "ability:" + abilityId, Description = "CharacterAbility lifecycle (library-ticked)" });
            }
            else
            {
                info.AuthorityOperations.AddRange(CharacterAuthority.GetOperations(characterId));
                info.StateKeys.AddRange(CharacterStates.GetDeclaredKeys(characterId));
                foreach (var bound in CharacterBoundItems.GetRegistrations(characterId)) info.BoundItems.Add(bound.ItemId);
                info.Abilities.AddRange(GetAbilities(characterId));
            }
            return info;
        }

        public static List<CharacterCapabilityInfo> GetAll()
        {
            var result = new List<CharacterCapabilityInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in CharacterRegistry.All)
            {
                if (definition == null || string.IsNullOrEmpty(definition.Id) || !seen.Add(definition.Id)) continue;
                var info = Get(definition.Id);
                if (info != null) result.Add(info);
            }
            // Bound/authority/ability registrations may exist before the character itself is registered.
            foreach (var id in CollectKnownIds())
            {
                if (!seen.Add(id)) continue;
                var info = Get(id);
                if (info != null) result.Add(info);
            }
            return result;
        }

        private static IEnumerable<string> CollectKnownIds()
        {
            foreach (var ability in ByCharacter.Keys) yield return ability;
            foreach (var op in CharacterAuthority.GetKnownCharacterIds()) yield return op;
            foreach (var key in CharacterStates.GetKnownCharacterIds()) yield return key;
            foreach (var item in CharacterBoundItems.GetKnownCharacterIds()) yield return item;
        }
    }
}
