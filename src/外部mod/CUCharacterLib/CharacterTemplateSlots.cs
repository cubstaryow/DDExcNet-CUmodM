using System;
using System.Collections.Generic;

namespace CUCharacterLib
{
    /// <summary>
    /// Logical custom character slots. A slot is keyed by CharacterDefinition.SlotId (defaults to CharacterId),
    /// independent of Body.charType (which stays a physical base 0/1/2 because game/Together clamp charType).
    /// Registering a character needs only a unique Id; a slot may optionally declare its physical base template.
    /// </summary>
    public static class CharacterTemplateSlots
    {
        private static readonly Dictionary<string, string> BaseBySlot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static bool Register(string slotId, string baseTemplate = "experiment")
        {
            if (string.IsNullOrWhiteSpace(slotId)) return false;
            string baseName = NormalizeBase(baseTemplate);
            if (baseName == null) return false;
            BaseBySlot[slotId.Trim()] = baseName;
            return true;
        }

        public static bool TryGetBase(string slotId, out string baseTemplate)
        {
            baseTemplate = null;
            if (string.IsNullOrWhiteSpace(slotId)) return false;
            return BaseBySlot.TryGetValue(slotId.Trim(), out baseTemplate);
        }

        internal static string ResolveBase(string slotId)
        {
            return !string.IsNullOrWhiteSpace(slotId) && BaseBySlot.TryGetValue(slotId.Trim(), out var found)
                ? found
                : "experiment";
        }

        internal static string NormalizeBase(string value)
        {
            string name = (value ?? string.Empty).Trim().ToLowerInvariant();
            return name == "experiment" || name == "milky" || name == "dune" ? name : null;
        }
    }
}
