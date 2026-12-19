using System;
using System.Collections.Generic;
using CUCoreLib.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Authority-side handler for one character-scoped operation. The body is the sending player's dragonkin/custom-character body.</summary>
    public delegate JObject CharacterAuthorityHandler(Body body, JObject request);

    /// <summary>
    /// Character-scoped authority RPC for custom characters. Mods register handlers per (characterId, operation);
    /// clients call Request(), the host resolves the sender's Body, checks its character identity, and dispatches.
    /// Single-player and the host's own body execute synchronously without a network round trip.
    /// </summary>
    public static class CharacterAuthority
    {
        public const int ProtocolVersion = 1;
        public const string Channel = "cucharacterlib.authority.v1";
        internal const string BoundEnsureOperation = "@bound.ensure";
        private const int MaxPayloadChars = 16384;
        private const int MaxRequestsPerSecond = 32;

        private sealed class Window
        {
            internal float Since;
            internal int Count;
        }

        private static readonly Dictionary<string, Dictionary<string, CharacterAuthorityHandler>> Handlers =
            new Dictionary<string, Dictionary<string, CharacterAuthorityHandler>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<uint, Window> Windows = new Dictionary<uint, Window>();
        private static bool _initialized;
        private static bool _handlerInstalled;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                MultiplayerBridge.RegisterServerHandler(Channel, OnServerRequest);
                _handlerInstalled = true;
                CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][Authority] character RPC channel ready: " + Channel + " (protocol v" + ProtocolVersion + ").");
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Authority] handler registration failed: " + ex.GetBaseException().Message);
            }
        }

        /// <summary>Register a host-authoritative operation for a registered custom character.</summary>
        public static bool RegisterHandler(string characterId, string operation, CharacterAuthorityHandler handler)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(operation) || handler == null) return false;
            characterId = characterId.Trim();
            operation = operation.Trim();
            if (!Handlers.TryGetValue(characterId, out var ops))
                Handlers[characterId] = ops = new Dictionary<string, CharacterAuthorityHandler>(StringComparer.OrdinalIgnoreCase);
            ops[operation] = handler;
            return true;
        }

        public static bool UnregisterHandler(string characterId, string operation)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(operation)) return false;
            return Handlers.TryGetValue(characterId.Trim(), out var ops) && ops.Remove(operation.Trim());
        }

        /// <summary>Operations registered for a character (includes the library's built-in bound-item ensure op).</summary>
        public static IReadOnlyList<string> GetOperations(string characterId)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(characterId)) return result;
            if (Handlers.TryGetValue(characterId.Trim(), out var ops)) result.AddRange(ops.Keys);
            if (CharacterBoundItems.HasRegistrations(characterId) && !result.Contains(BoundEnsureOperation)) result.Add(BoundEnsureOperation);
            return result;
        }

        internal static IEnumerable<string> GetKnownCharacterIds() => Handlers.Keys;

        /// <summary>Request an authority operation. In single-player/host this runs immediately for the local body.</summary>
        public static bool Request(string characterId, string operation, JObject payload = null, Action<JObject> onReply = null)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(operation)) return false;
            characterId = characterId.Trim();
            operation = operation.Trim();
            payload = payload ?? new JObject();

            if (!CharacterRuntime.IsMultiplayerActive)
            {
                var localReply = InvokeForLocal(characterId, operation, payload);
                Deliver(onReply, localReply);
                return IsOk(localReply);
            }

            if (MultiplayerBridge.IsServer)
            {
                var hostReply = InvokeForLocal(characterId, operation, payload);
                Deliver(onReply, hostReply);
                return IsOk(hostReply);
            }

            var packet = new JObject
            {
                ["v"] = ProtocolVersion,
                ["characterId"] = characterId,
                ["op"] = operation,
                ["payload"] = payload.DeepClone()
            };
            bool sent;
            try
            {
                sent = MultiplayerApi.RequestServer(Channel, packet, token =>
                {
                    var reply = token as JObject;
                    if (reply == null) reply = Fail("bad-reply");
                    Deliver(onReply, reply);
                });
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Authority] request '" + operation + "' failed: " + ex.GetBaseException().Message);
                sent = false;
            }
            if (!sent) Deliver(onReply, Fail("send-failed"));
            return sent;
        }

        public static JObject Reply(bool ok, JObject result = null, string reason = null)
        {
            var reply = new JObject { ["ok"] = ok };
            if (result != null) reply["result"] = result;
            if (!ok && !string.IsNullOrEmpty(reason)) reply["reason"] = reason;
            return reply;
        }

        public static JObject Ok(JObject result = null) => Reply(true, result);
        public static JObject Fail(string reason) => Reply(false, null, reason);

        /// <summary>Invoke a handler directly on this authority peer for the local body.</summary>
        private static JObject InvokeForLocal(string characterId, string operation, JObject payload)
        {
            Body body = null;
            CharacterRuntime.TryGetLocalBody(out body);
            if (body == null) return Fail("no-local-body");
            return InvokeForBody(body, characterId, operation, payload);
        }

        private static JObject InvokeForBody(Body body, string characterId, string operation, JObject payload)
        {
            if (body == null || !CharacterRuntime.Is(body, characterId)) return Fail("not-character");
            if (operation == BoundEnsureOperation)
                return CharacterBoundItems.HandleAuthorityEnsure(body);
            if (!Handlers.TryGetValue(characterId, out var ops) || !ops.TryGetValue(operation, out var handler))
                return Fail("unsupported-operation");
            try
            {
                var reply = handler(body, payload ?? new JObject());
                if (reply == null) return Ok();
                if (reply["ok"] == null) reply["ok"] = true;
                return reply;
            }
            catch (Exception ex)
            {
                LogOnce("handler-" + characterId + "-" + operation, "handler '" + operation + "' for '" + characterId + "' threw: " + ex.GetBaseException().Message);
                return Fail("exception");
            }
        }

        private static JToken OnServerRequest(uint sender, JToken packet)
        {
            try
            {
                if (!_handlerInstalled) return Fail("no-handler");
                if (!MultiplayerBridge.IsRunning || !MultiplayerBridge.IsServer) return Fail("not-server");
                var obj = packet as JObject;
                if (obj == null) return Fail("bad-packet");
                if (obj.Value<int?>("v") != ProtocolVersion) return Fail("protocol-mismatch");
                string characterId = obj.Value<string>("characterId");
                string operation = obj.Value<string>("op");
                if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(operation)) return Fail("bad-request");
                var payload = obj["payload"] as JObject ?? new JObject();
                if (payload.ToString(Newtonsoft.Json.Formatting.None).Length > MaxPayloadChars) return Fail("payload-too-large");
                if (!AllowRequest(sender)) return Fail("rate-limited");

                Body body = null;
                if (sender == 0)
                {
                    var cam = PlayerCamera.main;
                    body = cam != null ? cam.body : null;
                }
                else
                {
                    CharacterRuntime.TryGetBodyForClientId(sender, out body);
                }
                if (body == null) return Fail("no-body-for-client");
                return InvokeForBody(body, characterId.Trim(), operation.Trim(), payload);
            }
            catch (Exception ex)
            {
                LogOnce("server-request", "authority request failed: " + ex.GetBaseException().Message);
                return Fail("exception");
            }
        }

        private static bool AllowRequest(uint sender)
        {
            var now = Time.unscaledTime;
            if (!Windows.TryGetValue(sender, out var window))
            {
                if (Windows.Count >= 128) Windows.Clear();
                Windows[sender] = window = new Window { Since = now };
            }
            if (now - window.Since >= 1f)
            {
                window.Since = now;
                window.Count = 0;
            }
            return ++window.Count <= MaxRequestsPerSecond;
        }

        private static bool IsOk(JObject reply) => reply != null && reply.Value<bool?>("ok") == true;

        private static void Deliver(Action<JObject> callback, JObject reply)
        {
            if (callback == null) return;
            try { callback(reply ?? Fail("no-reply")); }
            catch (Exception ex) { CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Authority] reply callback threw: " + ex.GetBaseException().Message); }
        }

        internal static void RecordCapability(string characterId, string operation)
        {
            // Reserved for capability overview aggregation; operations are read live from Handlers.
        }

        private static void LogOnce(string key, string message)
        {
            CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Authority] " + message);
        }
    }
}
