using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// A real custom body template. Factory/ResourcePath may spawn a dedicated prefab instead of a vanilla
    /// Experiment/Milky/Dune body. BaseTemplate is only the fallback/vanilla physical skeleton until the
    /// custom spawn pipeline (host+client handshake) consumes this registration.
    /// </summary>
    public sealed class CharacterTemplateDefinition
    {
        public string Id;
        public string BaseTemplate = "experiment";
        public Func<GameObject> Factory;
        public string ResourcePath;
    }

    public static class CharacterTemplates
    {
        private static readonly Dictionary<string, CharacterTemplateDefinition> ById =
            new Dictionary<string, CharacterTemplateDefinition>(StringComparer.OrdinalIgnoreCase);

        public static bool Register(string templateId, Func<GameObject> factory, string baseTemplate = "experiment")
        {
            if (string.IsNullOrWhiteSpace(templateId) || factory == null) return false;
            string baseName = CharacterTemplateSlots.NormalizeBase(baseTemplate);
            if (baseName == null) return false;
            ById[templateId.Trim()] = new CharacterTemplateDefinition
            {
                Id = templateId.Trim(), BaseTemplate = baseName, Factory = factory
            };
            return true;
        }

        public static bool RegisterResource(string templateId, string resourcePath, string baseTemplate = "experiment")
        {
            if (string.IsNullOrWhiteSpace(templateId) || string.IsNullOrWhiteSpace(resourcePath)) return false;
            string baseName = CharacterTemplateSlots.NormalizeBase(baseTemplate);
            if (baseName == null) return false;
            ById[templateId.Trim()] = new CharacterTemplateDefinition
            {
                Id = templateId.Trim(), BaseTemplate = baseName, ResourcePath = resourcePath.Trim()
            };
            return true;
        }

        public static bool TryGet(string templateId, out CharacterTemplateDefinition template)
        {
            template = null;
            return !string.IsNullOrWhiteSpace(templateId) && ById.TryGetValue(templateId.Trim(), out template);
        }

        public static IReadOnlyList<string> GetRegistered()
        {
            return new List<string>(ById.Keys);
        }

        /// <summary>Spawn a registered custom template locally. Authority/network handshake is intentionally
        /// separate so single-player prefab spawning cannot silently diverge from multiplayer peers.</summary>
        public static GameObject Spawn(string templateId)
        {
            if (!TryGet(templateId, out var template)) return null;
            try
            {
                if (template.Factory != null) return template.Factory();
                if (!string.IsNullOrWhiteSpace(template.ResourcePath))
                {
                    var prefab = Resources.Load<GameObject>(template.ResourcePath);
                    return prefab != null ? UnityEngine.Object.Instantiate(prefab) : null;
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Templates] spawn '" + templateId + "' failed: " + ex.GetBaseException().Message);
            }
            return null;
        }
    }
}
