using System;
using System.Collections.Generic;
using CUCoreLib.Networking;
using Newtonsoft.Json.Linq;

namespace CUCharacterLib
{
    /// <summary>
    /// Static custom-character definitions published through CCL's MultiplayerSyncRegistry snapshot module.
    /// Clients that have the library but not the character mod can still learn the id/name/stats as placeholder
    /// definitions; a real local registration later replaces the placeholder. Runtime hooks/assets remain
    /// owned by the character mod.
    /// </summary>
    internal static class CharacterDefinitionSync
    {
        internal const string ModuleKey = "cucharacterlib.characters.v1";
        private static bool _initialized;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                MultiplayerSyncRegistry.RegisterModule(ModuleKey, Capture, Apply);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Definitions] snapshot module registration failed: " + ex.GetBaseException().Message);
            }
        }

        private static JObject Capture()
        {
            var characters = new JArray();
            foreach (var definition in CharacterRegistry.All)
            {
                if (definition == null || definition.IsNetworkPlaceholder) continue;
                var stats = definition.Stats ?? new CharacterStats();
                characters.Add(new JObject
                {
                    ["id"] = definition.Id,
                    ["template"] = definition.Template,
                    ["nameZh"] = definition.Name != null ? definition.Name.Chinese : null,
                    ["nameEn"] = definition.Name != null ? definition.Name.English : null,
                    ["shortZh"] = definition.ShortName != null ? definition.ShortName.Chinese : null,
                    ["shortEn"] = definition.ShortName != null ? definition.ShortName.English : null,
                    ["descZh"] = definition.Description != null ? definition.Description.Chinese : null,
                    ["descEn"] = definition.Description != null ? definition.Description.English : null,
                    ["quirksZh"] = definition.Quirks != null ? definition.Quirks.Chinese : null,
                    ["quirksEn"] = definition.Quirks != null ? definition.Quirks.English : null,
                    ["str"] = stats.Strength,
                    ["res"] = stats.Resilience,
                    ["int"] = stats.Intelligence,
                    ["strGain"] = stats.StrengthGain,
                    ["resGain"] = stats.ResilienceGain,
                    ["intGain"] = stats.IntelligenceGain
                });
            }
            return new JObject { ["characters"] = characters };
        }

        private static void Apply(JObject data)
        {
            try
            {
                if (data == null || !MultiplayerBridge.IsRunning || MultiplayerBridge.IsServer) return;
                var array = data["characters"] as JArray;
                if (array == null) return;
                foreach (var token in array)
                {
                    var item = token as JObject;
                    if (item == null) continue;
                    string id = item.Value<string>("id");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (CharacterRegistry.TryGet(id, out _)) continue;
                    var definition = new CharacterDefinition
                    {
                        Id = id,
                        Template = item.Value<string>("template") ?? "experiment",
                        Name = Localized(item, "nameZh", "nameEn"),
                        ShortName = Localized(item, "shortZh", "shortEn"),
                        Description = Localized(item, "descZh", "descEn"),
                        Quirks = Localized(item, "quirksZh", "quirksEn"),
                        AlwaysUnlocked = true,
                        Stats = new CharacterStats
                        {
                            Strength = item.Value<int?>("str") ?? 9,
                            Resilience = item.Value<int?>("res") ?? 8,
                            Intelligence = item.Value<int?>("int") ?? 7,
                            StrengthGain = item.Value<float?>("strGain") ?? 1f,
                            ResilienceGain = item.Value<float?>("resGain") ?? 1f,
                            IntelligenceGain = item.Value<float?>("intGain") ?? 1f
                        }
                    };
                    if (CharacterRegistry.RegisterRemotePlaceholder(definition))
                        CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][Definitions] learned remote character '" + id + "' from host snapshot (placeholder; local character mod not installed).");
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Definitions] snapshot apply failed: " + ex.GetBaseException().Message);
            }
        }

        private static LocalizedText Localized(JObject item, string zhKey, string enKey)
        {
            return new LocalizedText(item.Value<string>(zhKey) ?? string.Empty, item.Value<string>(enKey) ?? string.Empty);
        }
    }
}
