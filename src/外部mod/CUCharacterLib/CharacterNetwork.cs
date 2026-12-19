using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Best-effort multiplayer sync on top of CCL's MultiplayerBridge.
    /// The template species is still what Together syncs; the custom character id rides a CCL channel.
    /// Local identity is also re-applied every tick because Together recreates client bodies after a world join.
    /// </summary>
    internal static class CharacterNetwork
    {
        private const string SelectChannel = "cucharacterlib.select";
        private const string StateChannel = "cucharacterlib.state";
        private const string HelloChannel = "cucharacterlib.hello";

        private static readonly Dictionary<uint, string> Assignments = new Dictionary<uint, string>();
        private static readonly List<Body> PendingRestoredBodies = new List<Body>();
        private static readonly List<KeyValuePair<uint, string>> AssignmentBuffer = new List<KeyValuePair<uint, string>>();
        private static bool _initialized;
        private static bool _wasRunning;
        private static string _lastSentLocal;
        private static bool _hostAnnounced;
        private static string _lastHostId;
        private static bool _helloSent;
        private static bool _explicitClear;
        private static float _nextTick;
        private static float _nextLocalTick;
        private static float _nextHello;
        private static float _nextFailureLog;
        private static float _nextDiscovery;
        private static string _lastNetState;

        private static MethodInfo _tryGetBodyMethod;
        private static MethodInfo _tryGetClientIdMethod;
        private static MethodInfo _enumeratePlayersMethod;
        private delegate bool TryGetBodyDelegate(uint clientId, out Body body);
        private delegate bool TryGetClientIdDelegate(Body body, out uint clientId);
        private static TryGetBodyDelegate _tryGetBodyFast;
        private static TryGetClientIdDelegate _tryGetClientIdFast;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                MultiplayerBridge.RegisterServerHandler(SelectChannel, OnSelectFromClient);
                MultiplayerBridge.RegisterServerHandler(HelloChannel, OnHelloFromClient);
                MultiplayerBridge.RegisterClientHandler(StateChannel, OnStateFromServer);

                var api = typeof(MultiplayerApi);
                _tryGetBodyMethod = api.GetMethod("TryGetBodyFromClientId",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                _tryGetClientIdMethod = api.GetMethod("TryGetClientIdFromBody",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                _enumeratePlayersMethod = api.GetMethod("EnumeratePlayers",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (_tryGetBodyMethod != null)
                    try { _tryGetBodyFast = (TryGetBodyDelegate)Delegate.CreateDelegate(typeof(TryGetBodyDelegate), _tryGetBodyMethod); } catch { }
                if (_tryGetClientIdMethod != null)
                    try { _tryGetClientIdFast = (TryGetClientIdDelegate)Delegate.CreateDelegate(typeof(TryGetClientIdDelegate), _tryGetClientIdMethod); } catch { }

                if (_tryGetBodyMethod == null || _tryGetClientIdMethod == null)
                {
                    Warn("CCL internal player/body helpers were not found; multiplayer sync will stay inactive.");
                }
                else
                {
                    Log("CCL network handlers registered.");
                }
            }
            catch (Exception ex)
            {
                Warn("network initialization failed: " + ex);
            }
        }

        internal static void NotifyLocalSelectionChanged(CharacterDefinition definition)
        {
            if (!IsRunning) return;
            if (MultiplayerBridge.IsServer) _hostAnnounced = false;
            else
            {
                _lastSentLocal = null;
                _explicitClear = definition == null;
            }
        }

        internal static void NotifyBodyRestored(Body body)
        {
            if (body == null) return;
            if (!PendingRestoredBodies.Contains(body)) PendingRestoredBodies.Add(body);
        }

        internal static void Tick()
        {
            if (!_initialized) return;
            try
            {
                if (Time.unscaledTime >= _nextLocalTick)
                {
                    _nextLocalTick = Time.unscaledTime + 0.25f;
                    CharacterRuntime.RefreshLocalBody();
                }

                bool available = MultiplayerBridge.IsAvailable;
                bool running = available && MultiplayerBridge.IsRunning;
                LogNetState(available, running);
                if (!running)
                {
                    if (_wasRunning) ResetSession();
                    _wasRunning = false;
                    return;
                }

                if (Time.unscaledTime < _nextTick) return;
                _nextTick = Time.unscaledTime + 0.5f;

                if (!_wasRunning)
                {
                    _wasRunning = true;
                    _lastSentLocal = null;
                    _hostAnnounced = false;
                    _helloSent = false;
                    _nextHello = 0f;
                }

                Body localBody = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                string localId = CharacterSession.LocalId;
                if (string.IsNullOrEmpty(localId)) localId = CharacterRuntime.GetIdentityId(localBody);
                if (string.IsNullOrEmpty(localId)) localId = string.Empty;

                bool isServer = MultiplayerBridge.IsServer;
                if (isServer)
                {
                    uint localClientId;
                    if (MultiplayerBridge.IsHost && localBody != null && TryGetClientId(localBody, out localClientId))
                    {
                        if (!_hostAnnounced || !string.Equals(localId, _lastHostId, StringComparison.Ordinal))
                        {
                            _hostAnnounced = true;
                            _lastHostId = localId;
                            Assignments[localClientId] = localId;
                            ApplyAssignment(localClientId, localId, applyStats: true);
                            BroadcastState(localClientId, localId);
                            Log("host announced character '" + localId + "' for client " + localClientId + ".");
                        }
                    }

                    foreach (var pair in SnapshotAssignments())
                    {
                        ApplyAssignment(pair.Key, pair.Value, applyStats: true);
                    }

                    ProcessPendingRestoredBodies();
                    if (Time.unscaledTime >= _nextDiscovery)
                    {
                        _nextDiscovery = Time.unscaledTime + 2f;
                        DiscoverServerIdentities();
                    }
                }
                else
                {
                    bool hasLocal = !string.IsNullOrEmpty(localId);
                    bool needSend = hasLocal
                        ? !string.Equals(_lastSentLocal, localId, StringComparison.Ordinal)
                        : (_explicitClear && !string.Equals(_lastSentLocal, string.Empty, StringComparison.Ordinal));
                    if (needSend)
                    {
                        if (SendSelectionToServer(localId, _explicitClear))
                        {
                            _lastSentLocal = localId;
                            _explicitClear = false;
                        }
                    }

                    if (!_helloSent && Time.unscaledTime >= _nextHello)
                    {
                        if (MultiplayerBridge.SendToServer(HelloChannel, new JObject()))
                        {
                            _helloSent = true;
                            Log("sent state request to host.");
                        }
                        else
                        {
                            _nextHello = Time.unscaledTime + 2f;
                            LogSendFailure("hello");
                        }
                    }

                    foreach (var pair in SnapshotAssignments())
                    {
                        ApplyAssignment(pair.Key, pair.Value, applyStats: false);
                    }
                    CharacterStates.MaybeRequestSync(localBody);
                }
            }
            catch (Exception ex)
            {
                Warn("tick failed: " + ex);
            }
        }

        private static void LogNetState(bool available, bool running)
        {
            bool server = available && MultiplayerBridge.IsServer;
            bool client = available && MultiplayerBridge.IsClient;
            bool connected = available && MultiplayerBridge.IsConnected;
            string state = "available=" + available + ", running=" + running + ", server=" + server + ", client=" + client + ", connected=" + connected;
            if (state == _lastNetState) return;
            _lastNetState = state;
            Log("network state: " + state + ".");
        }

        private static List<KeyValuePair<uint, string>> SnapshotAssignments()
        {
            AssignmentBuffer.Clear();
            foreach (var pair in Assignments) AssignmentBuffer.Add(pair);
            return AssignmentBuffer;
        }

        private static void ResetSession()
        {
            Assignments.Clear();
            PendingRestoredBodies.Clear();
            _lastSentLocal = null;
            _explicitClear = false;
            _hostAnnounced = false;
            _lastHostId = null;
            _helloSent = false;
            _nextHello = 0f;
            _nextDiscovery = 0f;
        }

        private static void ProcessPendingRestoredBodies()
        {
            if (PendingRestoredBodies.Count == 0) return;
            for (int i = PendingRestoredBodies.Count - 1; i >= 0; i--)
            {
                var body = PendingRestoredBodies[i];
                if (body == null)
                {
                    PendingRestoredBodies.RemoveAt(i);
                    continue;
                }

                string id = CharacterRuntime.GetIdentityId(body);
                uint clientId;
                if (string.IsNullOrEmpty(id) || !TryGetClientId(body, out clientId)) continue;

                PendingRestoredBodies.RemoveAt(i);
                string existing;
                if (Assignments.TryGetValue(clientId, out existing) && string.Equals(existing, id, StringComparison.Ordinal)) continue;
                Assignments[clientId] = id;
                BroadcastState(clientId, id);
                Log("host synced restored character '" + id + "' for client " + clientId + ".");
            }
        }

        private static void DiscoverServerIdentities()
        {
            if (_enumeratePlayersMethod == null) return;
            try
            {
                var players = _enumeratePlayersMethod.Invoke(null, null) as IEnumerable;
                if (players == null) return;
                var activeClientIds = new HashSet<uint>();
                foreach (object entry in players)
                {
                    if (entry == null) continue;
                    var valueProperty = entry.GetType().GetProperty("Value");
                    var body = valueProperty != null ? valueProperty.GetValue(entry, null) as Body : null;
                    if (body == null) continue;

                    uint clientId;
                    if (!TryGetClientId(body, out clientId)) continue;
                    activeClientIds.Add(clientId);
                    string id = CharacterRuntime.GetIdentityId(body);
                    if (string.IsNullOrEmpty(id)) continue;

                    string existing;
                    if (Assignments.TryGetValue(clientId, out existing) && string.Equals(existing, id, StringComparison.Ordinal)) continue;
                    Assignments[clientId] = id;
                    BroadcastState(clientId, id);
                    Log("host discovered character '" + id + "' on body '" + body.name + "' for client " + clientId + ".");
                }
                Body localBody = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (localBody != null && TryGetClientId(localBody, out var localClientId)) activeClientIds.Add(localClientId);
                if (activeClientIds.Count > 0 && Assignments.Count > 0)
                {
                    List<uint> stale = null;
                    foreach (var key in Assignments.Keys)
                        if (!activeClientIds.Contains(key))
                        {
                            stale ??= new List<uint>();
                            stale.Add(key);
                        }
                    if (stale != null)
                        foreach (var key in stale)
                        {
                            Assignments.Remove(key);
                            Log("host pruned offline client " + key + " from character assignments.");
                        }
                }
            }
            catch (Exception ex)
            {
                Warn("DiscoverServerIdentities failed: " + ex.GetBaseException().Message);
            }
        }

        private static bool SendSelectionToServer(string id, bool explicitClear)
        {
            if (!IsRunning || MultiplayerBridge.IsServer) return false;
            bool ok = MultiplayerBridge.SendToServer(SelectChannel, new JObject { ["id"] = id ?? string.Empty, ["explicitClear"] = explicitClear });
            if (ok) Log("sent selection to host: '" + id + "'" + (explicitClear ? " (explicit clear)" : "") + ".");
            else LogSendFailure("selection '" + id + "'");
            return ok;
        }

        private static void LogSendFailure(string what)
        {
            if (Time.unscaledTime < _nextFailureLog) return;
            _nextFailureLog = Time.unscaledTime + 5f;
            Warn("failed to send " + what + " (available=" + MultiplayerBridge.IsAvailable +
                 ", client=" + MultiplayerBridge.IsClient + ", connected=" + MultiplayerBridge.IsConnected +
                 ", running=" + MultiplayerBridge.IsRunning + ").");
        }

        private static JToken OnSelectFromClient(uint sender, JToken payload)
        {
            if (!MultiplayerBridge.IsServer) return new JObject { ["ok"] = false };
            string id = payload != null ? (payload.Value<string>("id") ?? string.Empty) : string.Empty;
            bool explicitClear = payload != null && payload.Value<bool?>("explicitClear") == true;
            string existing;
            if (id.Length == 0 && !explicitClear && Assignments.TryGetValue(sender, out existing) && !string.IsNullOrEmpty(existing))
            {
                // Join/menu initialisation may briefly report an empty local id before Hello/State completes.
                // Never let that implicit empty value overwrite a character restored by the host.
                Log("host ignored implicit empty selection from client " + sender + "; keeping '" + existing + "'.");
                MultiplayerBridge.SendToClient(sender, StateChannel, MakeState(sender, existing));
                return new JObject { ["ok"] = true, ["kept"] = existing };
            }
            if (id.Length > 0 && !CharacterRegistry.TryGet(id, out _))
            {
                Warn("client " + sender + " requested unknown character '" + id + "'; falling back to template species.");
                id = string.Empty;
            }
            Assignments[sender] = id;
            ApplyAssignment(sender, id, applyStats: true);
            BroadcastState(sender, id);
            Log("host accepted character '" + id + "' for client " + sender + ".");
            return new JObject { ["ok"] = true };
        }

        private static JToken OnHelloFromClient(uint sender, JToken payload)
        {
            if (!MultiplayerBridge.IsServer) return new JObject { ["ok"] = false };
            foreach (var pair in SnapshotAssignments())
            {
                MultiplayerBridge.SendToClient(sender, StateChannel, MakeState(pair.Key, pair.Value));
            }
            Log("sent " + Assignments.Count + " character assignment(s) to client " + sender + ".");
            return new JObject { ["ok"] = true };
        }

        private static void BroadcastState(uint clientId, string id)
        {
            if (!MultiplayerBridge.IsServer) return;
            MultiplayerBridge.Broadcast(StateChannel, MakeState(clientId, id), includeHost: false);
        }

        private static JObject MakeState(uint clientId, string id)
        {
            return new JObject
            {
                ["clientId"] = clientId,
                ["id"] = id ?? string.Empty
            };
        }

        private static void OnStateFromServer(JToken payload)
        {
            if (payload == null) return;
            try
            {
                uint clientId = payload.Value<uint?>("clientId") ?? 0u;
                if (clientId == 0u) return;
                string id = payload.Value<string>("id") ?? string.Empty;
                Assignments[clientId] = id;
                ApplyAssignment(clientId, id, applyStats: false);
            }
            catch (Exception ex)
            {
                Warn("state receive failed: " + ex);
            }
        }

        private static void ApplyAssignment(uint clientId, string id, bool applyStats)
        {
            Body body;
            if (!TryGetBody(clientId, out body) || body == null) return;
            bool isLocal = CharacterSaveProvider.IsLocalBody(body);
            if (isLocal) CharacterSession.LocalId = string.IsNullOrEmpty(id) ? null : id;
            if (isLocal && !MultiplayerBridge.IsServer)
            {
                _lastSentLocal = id ?? string.Empty;
                _explicitClear = false;
            }

            if (string.IsNullOrEmpty(id))
            {
                if (body.GetComponent<CharacterIdentity>() != null) CharacterRuntime.Clear(body);
                return;
            }

            if (!CharacterRegistry.TryGet(id, out var definition))
            {
                Warn("character '" + id + "' is not registered on this peer; keeping template species.");
                return;
            }

            var current = body.GetComponent<CharacterIdentity>();
            if (current != null && string.Equals(current.CharacterId, id, StringComparison.Ordinal))
            {
                if (isLocal) CharacterRuntime.RefreshWoundView(definition);
                return;
            }

            bool fresh = CharacterRuntime.Apply(definition, body, applyStats);
            if (isLocal) CharacterRuntime.RefreshWoundView(definition);
            if (fresh)
            {
                Log("applied character '" + id + "' to body '" + body.name + "' (client " + clientId + ", stats=" + applyStats + ").");
            }
        }

        private static bool TryGetBody(uint clientId, out Body body)
        {
            body = null;
            if (_tryGetBodyFast != null)
            {
                try { return _tryGetBodyFast(clientId, out body) && body != null; }
                catch (Exception ex) { Warn("TryGetBodyFromClientId failed: " + ex.GetBaseException().Message); return false; }
            }
            if (_tryGetBodyMethod == null) return false;
            try
            {
                object[] args = { clientId, null };
                if ((bool)_tryGetBodyMethod.Invoke(null, args))
                {
                    body = args[1] as Body;
                    return body != null;
                }
            }
            catch (Exception ex)
            {
                Warn("TryGetBodyFromClientId failed: " + ex.GetBaseException().Message);
            }
            return false;
        }

        internal static bool TryResolveBody(uint clientId, out Body body)
        {
            return TryGetBody(clientId, out body);
        }

        internal static bool TryResolveClientId(Body body, out uint clientId)
        {
            return TryGetClientId(body, out clientId);
        }

        internal static List<Body> SnapshotPlayerBodies()
        {
            var result = new List<Body>();
            try
            {
                var local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (local != null) result.Add(local);
                if (_enumeratePlayersMethod != null)
                {
                    if (_enumeratePlayersMethod.Invoke(null, null) is IEnumerable players)
                    {
                        foreach (object entry in players)
                        {
                            if (entry == null) continue;
                            var valueProperty = entry.GetType().GetProperty("Value");
                            var body = valueProperty != null ? valueProperty.GetValue(entry, null) as Body : null;
                            if (body != null && !result.Contains(body)) result.Add(body);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Warn("SnapshotPlayerBodies failed: " + ex.GetBaseException().Message);
            }
            return result;
        }

        private static bool TryGetClientId(Body body, out uint clientId)
        {
            clientId = 0u;
            if (_tryGetClientIdFast != null)
            {
                if (body == null) return false;
                try { return _tryGetClientIdFast(body, out clientId); }
                catch (Exception ex) { Warn("TryGetClientIdFromBody failed: " + ex.GetBaseException().Message); return false; }
            }
            if (_tryGetClientIdMethod == null || body == null) return false;
            try
            {
                object[] args = { body, null };
                if ((bool)_tryGetClientIdMethod.Invoke(null, args))
                {
                    clientId = (uint)args[1];
                    return true;
                }
            }
            catch (Exception ex)
            {
                Warn("TryGetClientIdFromBody failed: " + ex.GetBaseException().Message);
            }
            return false;
        }

        private static bool IsRunning
        {
            get { return MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning; }
        }

        private static void Log(string message)
        {
            CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][MP] " + message);
        }

        private static void Warn(string message)
        {
            CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][MP] " + message);
        }
    }
}
