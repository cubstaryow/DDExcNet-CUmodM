using System;
using System.Runtime.CompilerServices;
using CUCoreLib.Saving;
using Newtonsoft.Json.Linq;

namespace CUCharacterLib
{
    /// <summary>
    /// CCL body save provider. Vanilla `character` stays the template species;
    /// the custom character id is stored in the CCL payload and restored after vanilla load.
    /// </summary>
    internal sealed class CharacterSaveProvider : IBodySaveProvider
    {
        // Preserve opaque mod data if a save is opened without its character package.
        private static readonly ConditionalWeakTable<Body, JObject> Missing = new ConditionalWeakTable<Body, JObject>();

        internal static void ForgetMissing(Body body) => Missing.Remove(body);

        public int GetVersion()
        {
            return 1;
        }

        public JToken Capture(Body body)
        {
            if (body == null) return null;
            var identity = body.GetComponent<CharacterIdentity>();
            if (identity == null || string.IsNullOrWhiteSpace(identity.CharacterId))
                return Missing.TryGetValue(body, out var orphan) ? orphan.DeepClone() : null;
            string definitionTemplateId = null;
            if (CharacterRegistry.TryGet(identity.CharacterId, out var definition)) definitionTemplateId = definition.TemplateId;
            var payload = new JObject
            {
                ["id"] = identity.CharacterId,
                ["selected"] = identity.SelectionRecorded,
                ["instanceId"] = identity.InstanceId,
                ["slotId"] = string.IsNullOrWhiteSpace(identity.SlotId) ? identity.CharacterId : identity.SlotId,
                ["templateId"] = string.IsNullOrEmpty(definitionTemplateId) ? string.Empty : definitionTemplateId,
                ["template"] = identity.TemplateIndex
            };
            var states = CharacterStates.CaptureForSave(body);
            if (states != null) payload["states"] = states;
            return payload;
        }

        public void Restore(Body body, JToken payload, int version, SaveRestoreContext context)
        {
            if (body == null || payload == null) return;

            string id = null;
            if (payload.Type == JTokenType.Object) id = payload.Value<string>("id");
            else if (payload.Type == JTokenType.String) id = payload.Value<string>();
            if (string.IsNullOrWhiteSpace(id)) return;

            if (!CharacterRegistry.TryGet(id, out var definition))
            {
                if (CharacterRuntime.TryGetId(body, out _)) CharacterRuntime.Clear(body);
                if (IsLocalBody(body)) CharacterSession.Clear();
                Missing.Remove(body);
                Missing.Add(body, payload is JObject data ? (JObject)data.DeepClone() : new JObject { ["id"] = id });
                CharacterNetwork.NotifyBodyRestored(body);
                CharacterLibPlugin.Log?.LogWarning(
                    "[CUCharacterLib] save references unknown character '" + id + "'; keeping template species on body '" + body.name + "'.");
                return;
            }

            try
            {
                CharacterRuntime.ApplyRestored(definition, body, (payload as JObject)?["states"] as JObject,
                    (payload as JObject)?.Value<string>("instanceId"),
                    (payload as JObject)?["selected"]?.Type == JTokenType.Boolean && payload.Value<bool>("selected"));
                if (IsLocalBody(body))
                {
                    CharacterSession.LocalId = definition.Id;
                    CharacterRuntime.RefreshWoundView(definition, body);
                    CharacterNetwork.NotifyLocalSelectionChanged(definition);
                }
                CharacterNetwork.NotifyBodyRestored(body);
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib] restored character '" + id + "' from save on body '" + body.name + "'.");
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] failed to restore character '" + id + "': " + ex);
            }
        }

        /// <summary>
        /// During Together's per-player MP load, PlayerCamera.main.body is temporarily swapped to the
        /// player being loaded. Use CCL's local-body resolver and skip dedicated servers.
        /// </summary>
        internal static bool IsLocalBody(Body body)
        {
            return body != null && CharacterRuntime.TryGetLocalBody(out var local) && local == body;
        }
    }
}
