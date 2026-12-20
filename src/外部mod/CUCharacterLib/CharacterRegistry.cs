using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Public registration entry point of CUCharacterLib (API v1, demo scope).</summary>
    public static class CharacterRegistry
    {
        public const int ApiVersion = 1;

        private static readonly List<CharacterDefinition> Definitions = new List<CharacterDefinition>();
        private static readonly Dictionary<string, CharacterDefinition> ById =
            new Dictionary<string, CharacterDefinition>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> TemplateIndexById =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<CharacterDefinition, Dictionary<string, CharacterDialogueLine>> DialogueByDefinition =
            new Dictionary<CharacterDefinition, Dictionary<string, CharacterDialogueLine>>();
        private static readonly Dictionary<CharacterDefinition, Dictionary<string, CharacterDialogueLine>> PauseByDefinition =
            new Dictionary<CharacterDefinition, Dictionary<string, CharacterDialogueLine>>();

        /// <summary>Incremented whenever a character is successfully registered (used for UI card cache keys).</summary>
        internal static int Version { get; private set; }

        public static IReadOnlyList<CharacterDefinition> All => Definitions;

        public static event Action<CharacterDefinition> Registered;

        public static void Register(CharacterDefinition definition)
        {
            RegisterInternal(definition, placeholder: false, quiet: false);
        }

        /// <summary>
        /// Register a definition learned from the host's static character snapshot. A later local Register()
        /// for the same id upgrades/replaces the placeholder with the real mod definition.
        /// </summary>
        internal static bool RegisterRemotePlaceholder(CharacterDefinition definition)
        {
            return RegisterInternal(definition, placeholder: true, quiet: true);
        }

        internal static void EndRemoteSession()
        {
            for (int i = Definitions.Count - 1; i >= 0; i--)
            {
                var definition = Definitions[i];
                bool changed = definition.HostModifiers != null;
                definition.HostModifiers = null;
                if (definition.IsNetworkPlaceholder)
                {
                    foreach (var body in CharacterIdentity.SnapshotActiveBodies(definition.Id))
                        CharacterRuntime.Clear(body);
                    if (string.Equals(CharacterSession.LocalId, definition.Id, StringComparison.OrdinalIgnoreCase))
                        CharacterSession.Clear();
                    Definitions.RemoveAt(i);
                    ById.Remove(definition.Id);
                    TemplateIndexById.Remove(definition.Id);
                    DialogueByDefinition.Remove(definition);
                    PauseByDefinition.Remove(definition);
                    Version++;
                }
                else if (changed) CharacterDefinitionSync.RefreshMood(definition.Id);
            }
        }

        private static bool RegisterInternal(CharacterDefinition definition, bool placeholder, bool quiet)
        {
            if (definition == null)
            {
                if (!quiet) Warn("Register ignored: definition is null.");
                return false;
            }

            string id = (definition.Id ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                if (!quiet) Warn("Register ignored: character id is empty.");
                return false;
            }

            definition.SlotId = string.IsNullOrWhiteSpace(definition.SlotId) ? id : definition.SlotId.Trim();
            string template = (definition.Template ?? string.Empty).Trim().ToLowerInvariant();
            if (template.Length == 0) template = CharacterTemplateSlots.ResolveBase(definition.SlotId);
            int templateIndex;
            switch (template)
            {
                case "experiment": templateIndex = 0; break;
                case "milky": templateIndex = 1; break;
                case "dune": templateIndex = 2; break;
                default:
                    if (!quiet) Warn("Register ignored: unknown template '" + definition.Template + "' for '" + id + "'.");
                    return false;
            }

            if (ById.TryGetValue(id, out var existing))
            {
                if (placeholder) return false;
                if (existing.IsNetworkPlaceholder)
                {
                    definition.HostModifiers = existing.HostModifiers;
                    Definitions.Remove(existing);
                    DialogueByDefinition.Remove(existing);
                    PauseByDefinition.Remove(existing);
                }
                else
                {
                    Warn("Register ignored: duplicate character id '" + id + "'.");
                    return false;
                }
            }

            definition.Id = id;
            definition.Template = template;
            definition.IsNetworkPlaceholder = placeholder;
            if (definition.Stats == null) definition.Stats = new CharacterStats();
            definition.Stats.Strength = Mathf.Clamp(definition.Stats.Strength, 0, 99);
            definition.Stats.Resilience = Mathf.Clamp(definition.Stats.Resilience, 0, 99);
            definition.Stats.Intelligence = Mathf.Clamp(definition.Stats.Intelligence, 0, 99);
            definition.Stats.StrengthGain = SanitizeGain(definition.Stats.StrengthGain);
            definition.Stats.ResilienceGain = SanitizeGain(definition.Stats.ResilienceGain);
            definition.Stats.IntelligenceGain = SanitizeGain(definition.Stats.IntelligenceGain);

            Definitions.Add(definition);
            ById[id] = definition;
            TemplateIndexById[id] = templateIndex;
            var dialogue = new Dictionary<string, CharacterDialogueLine>(StringComparer.OrdinalIgnoreCase);
            if (definition.Dialogue != null)
                foreach (var line in definition.Dialogue)
                {
                    if (line == null || string.IsNullOrWhiteSpace(line.Key) || dialogue.ContainsKey(line.Key)) continue;
                    dialogue[line.Key] = line;
                }
            DialogueByDefinition[definition] = dialogue;
            var pause = new Dictionary<string, CharacterDialogueLine>(StringComparer.OrdinalIgnoreCase);
            if (definition.PauseQuotes != null)
                foreach (var line in definition.PauseQuotes)
                {
                    if (line == null || string.IsNullOrWhiteSpace(line.Key) || pause.ContainsKey(line.Key)) continue;
                    pause[line.Key] = line;
                }
            PauseByDefinition[definition] = pause;
            Version++;

            if (!quiet)
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] registered '" + id + "' (slot " + definition.SlotId + ", physical template " + template + " #" + templateIndex +
                            ", STR/RES/INT " + definition.Stats.Strength + "/" + definition.Stats.Resilience + "/" + definition.Stats.Intelligence + ")");
            try
            {
                Registered?.Invoke(definition);
            }
            catch (Exception ex)
            {
                Warn("Registered event handler threw for '" + id + "': " + ex.Message);
            }
            return true;
        }

        public static bool TryGet(string id, out CharacterDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(id)) return false;
            return ById.TryGetValue(id.Trim(), out definition);
        }

        public static bool TryGetBySlot(string slotId, out CharacterDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(slotId)) return false;
            string key = slotId.Trim();
            foreach (var candidate in Definitions)
            {
                if (candidate != null && string.Equals(candidate.SlotId, key, StringComparison.OrdinalIgnoreCase))
                {
                    definition = candidate;
                    return true;
                }
            }
            return false;
        }

        internal static bool TryGetTemplate(CharacterDefinition definition, out int index)
        {
            index = -1;
            return definition != null && TemplateIndexById.TryGetValue(definition.Id, out index);
        }

        internal static int IndexOf(CharacterDefinition definition)
        {
            return definition == null ? -1 : Definitions.IndexOf(definition);
        }

        internal static bool TryGetDialogue(CharacterDefinition definition, string key, out CharacterDialogueLine line)
        {
            line = null;
            return definition != null && !string.IsNullOrEmpty(key) &&
                   DialogueByDefinition.TryGetValue(definition, out var map) && map.TryGetValue(key, out line);
        }

        internal static bool TryGetPauseQuote(CharacterDefinition definition, string type, out CharacterDialogueLine line)
        {
            line = null;
            if (definition == null) return false;
            return PauseByDefinition.TryGetValue(definition, out var map) && map.TryGetValue(type ?? "normal", out line);
        }

        private static float SanitizeGain(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 1f;
            return Mathf.Clamp(value, 0f, 10f);
        }

        private static void Warn(string message)
        {
            CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] " + message);
        }
    }
}
