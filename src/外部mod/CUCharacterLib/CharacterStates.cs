using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CUCoreLib.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Host-authoritative key/value state attached to a custom-character Body. Values are saved together with
    /// the character identity (CharacterSaveProvider payload "states") and pushed by the authority to the owning
    /// client when Set() succeeds. Clients request a snapshot after their local character is applied/restored.
    /// Mods should Declare(characterId, key) for overview/diagnostics; values are JSON tokens.
    /// </summary>
    public static class CharacterStates
    {
        public const string Channel = "cucharacterlib.states.v1";
        private sealed class StateBag
        {
            internal readonly Dictionary<string, JToken> Values = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);
        }
        private static readonly ConditionalWeakTable<Body, StateBag> Bags = new ConditionalWeakTable<Body, StateBag>();
        private static readonly ConditionalWeakTable<Body, object> SyncRequested = new ConditionalWeakTable<Body, object>();
        private static readonly Dictionary<string, List<string>> Declared = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                MultiplayerBridge.RegisterClientHandler(Channel, OnStateFromServer);
                MultiplayerBridge.RegisterServerHandler(Channel + ".get", OnSyncRequest);
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][States] character state sync ready: " + Channel + ".");
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] registration failed: " + ex.GetBaseException().Message);
            }
        }

        public static bool Declare(string characterId, string key)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(key)) return false;
            characterId = characterId.Trim();
            key = key.Trim();
            if (!Declared.TryGetValue(characterId, out var keys)) Declared[characterId] = keys = new List<string>();
            if (!keys.Contains(key)) keys.Add(key);
            return true;
        }

        public static IReadOnlyList<string> GetDeclaredKeys(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId) || !Declared.TryGetValue(characterId.Trim(), out var keys))
                return Array.Empty<string>();
            return keys.ToArray();
        }

        internal static IEnumerable<string> GetKnownCharacterIds() => Declared.Keys;

        public static bool TryGet(Body body, string key, out JToken value)
        {
            value = null;
            if (body == null || string.IsNullOrWhiteSpace(key)) return false;
            if (!Bags.TryGetValue(body, out var bag)) return false;
            return bag.Values.TryGetValue(key.Trim(), out value);
        }

        /// <summary>Returns a deep clone of the stored value (or null).</summary>
        public static JToken Get(Body body, string key)
        {
            return TryGet(body, key, out var value) && value != null ? value.DeepClone() : null;
        }

        /// <summary>Authority-only write; broadcasts the new value to the owning client when applicable.</summary>
        public static bool Set(Body body, string key, JToken value)
        {
            if (body == null || string.IsNullOrWhiteSpace(key)) return false;
            if (!CharacterRuntime.IsAuthoritative()) return false;
            if (!CharacterRuntime.TryGetId(body, out var characterId)) return false;
            key = key.Trim();
            var bag = Bags.GetValue(body, _ => new StateBag());
            bag.Values[key] = value != null ? value.DeepClone() : JValue.CreateNull();
            if (CharacterRuntime.IsMultiplayerActive)
            {
                if (CharacterRuntime.TryGetClientIdForBody(body, out var clientId) && clientId != 0)
                {
                    try
                    {
                        MultiplayerBridge.SendToClient(clientId, Channel, new JObject
                        {
                            ["characterId"] = characterId,
                            ["key"] = key,
                            ["value"] = bag.Values[key].DeepClone()
                        });
                    }
                    catch (Exception ex)
                    {
                        CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] broadcast failed for '" + key + "': " + ex.GetBaseException().Message);
                    }
                }
            }
            return true;
        }

        public static bool Remove(Body body, string key)
        {
            if (body == null || string.IsNullOrWhiteSpace(key) || !CharacterRuntime.IsAuthoritative()) return false;
            if (!Bags.TryGetValue(body, out var bag) || !bag.Values.Remove(key.Trim())) return false;
            if (CharacterRuntime.IsMultiplayerActive && CharacterRuntime.TryGetId(body, out var characterId) &&
                CharacterRuntime.TryGetClientIdForBody(body, out var clientId) && clientId != 0)
            {
                try { MultiplayerBridge.SendToClient(clientId, Channel, new JObject { ["characterId"] = characterId, ["key"] = key.Trim(), ["removed"] = true }); } catch { }
            }
            return true;
        }

        internal static void Clear(Body body)
        {
            if (body == null) return;
            Bags.Remove(body);
            SyncRequested.Remove(body);
        }

        internal static JObject CaptureForSave(Body body)
        {
            if (body == null || !Bags.TryGetValue(body, out var bag) || bag.Values.Count == 0) return null;
            var result = new JObject();
            foreach (var pair in bag.Values) result[pair.Key] = pair.Value != null ? pair.Value.DeepClone() : JValue.CreateNull();
            return result;
        }

        internal static void RestoreFromSave(Body body, JToken token)
        {
            if (body == null || !(token is JObject obj)) return;
            var bag = Bags.GetValue(body, _ => new StateBag());
            bag.Values.Clear();
            foreach (var property in obj.Properties())
                bag.Values[property.Name] = property.Value != null ? property.Value.DeepClone() : JValue.CreateNull();
        }

        private static void ApplyValue(Body body, string characterId, JObject payload)
        {
            if (body == null || payload == null || !CharacterRuntime.Is(body, characterId)) return;
            string key = payload.Value<string>("key");
            if (string.IsNullOrWhiteSpace(key)) return;
            if (payload.Value<bool?>("removed") == true)
            {
                if (Bags.TryGetValue(body, out var existing)) existing.Values.Remove(key);
                return;
            }
            var bag = Bags.GetValue(body, _ => new StateBag());
            var value = payload["value"];
            bag.Values[key] = value != null ? value.DeepClone() : JValue.CreateNull();
        }

        private static void OnStateFromServer(JToken token)
        {
            try
            {
                var payload = token as JObject;
                if (payload == null || !CharacterRuntime.IsMultiplayerActive || MultiplayerBridge.IsServer) return;
                string characterId = payload.Value<string>("characterId");
                Body local = null;
                CharacterRuntime.TryGetLocalBody(out local);
                ApplyValue(local, characterId, payload);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] receive failed: " + ex.GetBaseException().Message);
            }
        }

        private static JToken OnSyncRequest(uint sender, JToken packet)
        {
            try
            {
                if (!MultiplayerBridge.IsRunning || !MultiplayerBridge.IsServer) return new JObject { ["ok"] = false, ["reason"] = "not-server" };
                Body body = null;
                if (sender == 0) CharacterRuntime.TryGetLocalBody(out body);
                else CharacterRuntime.TryGetBodyForClientId(sender, out body);
                if (body == null) return new JObject { ["ok"] = false, ["reason"] = "no-body-for-client" };
                return new JObject { ["ok"] = true, ["states"] = CaptureForSave(body) ?? new JObject() };
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] snapshot request failed: " + ex.GetBaseException().Message);
                return new JObject { ["ok"] = false, ["reason"] = "exception" };
            }
        }

        internal static void MaybeRequestSync(Body localBody)
        {
            if (localBody == null || !CharacterRuntime.IsMultiplayerActive || MultiplayerBridge.IsServer) return;
            if (!CharacterRuntime.IsLocalBody(localBody) || !CharacterRuntime.TryGetId(localBody, out _)) return;
            if (SyncRequested.TryGetValue(localBody, out _)) return;
            bool sent = false;
            try
            {
                sent = MultiplayerApi.RequestServer(Channel + ".get", new JObject(), token =>
                {
                    var reply = token as JObject;
                    if (reply == null || reply.Value<bool?>("ok") != true) { SyncRequested.Remove(localBody); return; }
                    var states = reply["states"] as JObject;
                    if (states == null) return;
                    var bag = Bags.GetValue(localBody, _ => new StateBag());
                    foreach (var property in states.Properties())
                        bag.Values[property.Name] = property.Value != null ? property.Value.DeepClone() : JValue.CreateNull();
                });
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] sync request failed: " + ex.GetBaseException().Message);
            }
            if (sent) SyncRequested.AddOrUpdate(localBody, new object());
        }
    }
}
