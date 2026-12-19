using System;
using System.Collections.Generic;
using CUCoreLib.Networking;
using CUCoreLib.Saving;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// CCL body save provider. Vanilla `character` stays the template species;
    /// the custom character id is stored in the CCL payload and restored after vanilla load.
    /// </summary>
    internal sealed class CharacterSaveProvider : IBodySaveProvider
    {
        public int GetVersion()
        {
            return 1;
        }

        public JToken Capture(Body body)
        {
            if (body == null) return null;
            var identity = body.GetComponent<CharacterIdentity>();
            if (identity == null || string.IsNullOrWhiteSpace(identity.CharacterId)) return null;
            var payload = new JObject
            {
                ["id"] = identity.CharacterId,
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
                CharacterLibPlugin.Log?.LogWarning(
                    "[CUCharacterLib] save references unknown character '" + id + "'; keeping template species on body '" + body.name + "'.");
                return;
            }

            try
            {
                CharacterRuntime.ApplyRestored(definition, body);
                if (payload is JObject obj && obj["states"] != null)
                    CharacterStates.RestoreFromSave(body, obj["states"]);
                if (IsLocalBody(body))
                {
                    CharacterSession.LocalId = definition.Id;
                    CharacterRuntime.RefreshWoundView(definition);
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
            if (body == null) return false;
            try
            {
                if (MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning)
                {
                    if (MultiplayerBridge.IsServer && !MultiplayerBridge.IsHost) return false;
                    Body localBody;
                    return MultiplayerApi.TryGetLocalBody(out localBody) && localBody == body;
                }
                return PlayerCamera.main != null && PlayerCamera.main.body == body;
            }
            catch
            {
                return PlayerCamera.main != null && PlayerCamera.main.body == body;
            }
        }
    }
}
