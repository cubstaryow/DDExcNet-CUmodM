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
        private sealed class SyncMarker
        {
            internal float Deadline = Time.unscaledTime + 10f;
            internal bool Complete;
            internal HashSet<string> Changed;
        }
        private static readonly ConditionalWeakTable<Body, StateBag> Bags = new ConditionalWeakTable<Body, StateBag>();
        private static ConditionalWeakTable<Body, SyncMarker> SyncRequested = new ConditionalWeakTable<Body, SyncMarker>();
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
            if (!bag.Values.TryGetValue(key.Trim(), out var stored)) return false;
            value = stored?.DeepClone();
            return true;
        }

        /// <summary>Returns a deep clone of the stored value (or null).</summary>
        public static JToken Get(Body body, string key)
        {
            return TryGet(body, key, out var value) ? value : null;
        }

        /// <summary>Authority-only write; broadcasts the new value to the owning client when applicable.</summary>
        public static bool Set(Body body, string key, JToken value)
        {
            if (body == null || string.IsNullOrWhiteSpace(key)) return false;
            if (!CharacterRuntime.IsAuthoritative()) return false;
            if (!CharacterRuntime.TryGetId(body, out var characterId)) return false;
            key = key.Trim();
            var bag = Bags.GetValue(body, _ => new StateBag());
            if (bag.Values.TryGetValue(key, out var old) &&
                (value == null ? old.Type == JTokenType.Null : JToken.DeepEquals(old, value))) return true;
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
                            ["instance"] = Instance(body),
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
                try { MultiplayerBridge.SendToClient(clientId, Channel, new JObject { ["characterId"] = characterId, ["instance"] = Instance(body), ["key"] = key.Trim(), ["removed"] = true }); } catch { }
            }
            return true;
        }

        internal static void Clear(Body body)
        {
            if (body == null) return;
            if (CharacterIdentity.TryGetActive(body, out var identity)) identity.Effects = null;
            Bags.Remove(body);
            SyncRequested.Remove(body);
        }

        /// <summary>Drop in-flight snapshot markers when a multiplayer session ends (next session requests a fresh snapshot).</summary>
        internal static void ResetSessionSync()
        {
            SyncRequested = new ConditionalWeakTable<Body, SyncMarker>();
        }

        internal static void InvalidateSnapshot(Body body)
        {
            if (body != null) SyncRequested.Remove(body);
        }

        internal static JObject CaptureForSave(Body body, bool network = false)
        {
            if (body == null) return null;
            var effects = CharacterEffects.Capture(body, !network);
            if (!Bags.TryGetValue(body, out var bag) && effects == null) return null;
            var result = new JObject();
            if (bag != null)
                foreach (var pair in bag.Values)
                    if (pair.Key != CharacterEffects.StateKey) result[pair.Key] = pair.Value.DeepClone();
            if (effects != null) result[CharacterEffects.StateKey] = effects;
            return result.Count == 0 ? null : result;
        }

        internal static void RestoreFromSave(Body body, JToken token)
        {
            if (body == null || !(token is JObject obj)) return;
            var bag = Bags.GetValue(body, _ => new StateBag());
            bag.Values.Clear();
            CharacterEffects.Restore(body, obj[CharacterEffects.StateKey]);
            foreach (var property in obj.Properties())
                bag.Values[property.Name] = property.Value != null ? property.Value.DeepClone() : JValue.CreateNull();
        }

        private static string Instance(Body body) =>
            CharacterRuntime.TryGetInstanceId(body, out var id) ? id : null;

        private static bool MatchesInstance(Body body, JObject packet)
        {
            string id = packet?.Value<string>("instance");
            return string.IsNullOrEmpty(id) || id == Instance(body);
        }

        private static void ApplyValue(Body body, string characterId, JObject payload)
        {
            if (body == null || payload == null || !CharacterRuntime.Is(body, characterId) || !MatchesInstance(body, payload)) return;
            string key = payload.Value<string>("key");
            if (string.IsNullOrWhiteSpace(key)) return;
            // A delayed full snapshot must not undo a newer push or resurrect a deleted key.
            if (SyncRequested.TryGetValue(body, out var pending) && !pending.Complete)
                (pending.Changed ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(key);
            if (key == CharacterEffects.StateKey) CharacterEffects.Restore(body, payload["value"]);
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
                if (!CharacterRuntime.TryResolveSender(sender, out var body)) return new JObject { ["ok"] = false, ["reason"] = "no-body-for-client" };
                var requested = (packet as JObject)?.Value<string>("characterId");
                if (!CharacterRuntime.TryGetId(body, out var id) ||
                    (!string.IsNullOrEmpty(requested) && !string.Equals(requested, id, StringComparison.OrdinalIgnoreCase)))
                    return new JObject { ["ok"] = false, ["reason"] = "character-not-ready" };
                return new JObject { ["ok"] = true, ["characterId"] = id, ["instance"] = Instance(body), ["states"] = CaptureForSave(body, network: true) ?? new JObject() };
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
            if (!CharacterRuntime.IsLocalBody(localBody) || !CharacterRuntime.TryGetId(localBody, out var requestedId) ||
                !CharacterRuntime.TryGetInstanceId(localBody, out var requestedInstance)) return;
            if (SyncRequested.TryGetValue(localBody, out var previous) &&
                (previous.Complete || Time.unscaledTime < previous.Deadline)) return;
            var marker = new SyncMarker();
            // Install the in-flight marker before sending: a synchronous failure callback removes it, and
            // the post-send code must not put a stale marker back (that would suppress all future retries).
            SyncRequested.Remove(localBody);
            SyncRequested.Add(localBody, marker);
            bool sent = false;
            try
            {
                sent = MultiplayerApi.RequestServer(Channel + ".get", new JObject { ["characterId"] = requestedId }, token =>
                {
                    var reply = token as JObject;
                    if (reply == null || reply.Value<bool?>("ok") != true) { RemoveMarker(localBody, marker); return; }
                    // Ignore a late reply from a previous session/reset as well as a stale character reply.
                    if (!SyncRequested.TryGetValue(localBody, out var current) || !ReferenceEquals(current, marker)) return;
                    // A reply that arrives after the body switched characters must not leak the old state.
                    if (!CharacterRuntime.Is(localBody, requestedId) || requestedInstance != Instance(localBody) || !MatchesInstance(localBody, reply)) { RemoveMarker(localBody, marker); return; }
                    var returnedId = reply.Value<string>("characterId");
                    if (returnedId != null && !string.Equals(returnedId, requestedId, StringComparison.OrdinalIgnoreCase))
                    { RemoveMarker(localBody, marker); return; }
                    var states = reply["states"] as JObject;
                    if (states == null) { RemoveMarker(localBody, marker); return; }
                    var bag = Bags.GetValue(localBody, _ => new StateBag());
                    if (marker.Changed == null) bag.Values.Clear();
                    else
                    {
                        foreach (var key in new List<string>(bag.Values.Keys))
                            if (!marker.Changed.Contains(key)) bag.Values.Remove(key);
                    }
                    foreach (var property in states.Properties())
                        if (marker.Changed == null || !marker.Changed.Contains(property.Name))
                            bag.Values[property.Name] = property.Value.DeepClone();
                    bag.Values.TryGetValue(CharacterEffects.StateKey, out var effects);
                    CharacterEffects.Restore(localBody, effects);
                    marker.Complete = true;
                    marker.Changed = null;
                    CharacterAbilities.NotifyRestored(localBody);
                });
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][States] sync request failed: " + ex.GetBaseException().Message);
            }
            if (!sent) RemoveMarker(localBody, marker);
        }

        private static void RemoveMarker(Body body, SyncMarker marker)
        {
            if (body == null) return;
            if (SyncRequested.TryGetValue(body, out var current) && ReferenceEquals(current, marker))
                SyncRequested.Remove(body);
        }
    }
}
