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
        private static readonly Dictionary<uint, string> PendingChoices = new Dictionary<uint, string>();
        private static readonly Dictionary<uint, string> InstanceIds = new Dictionary<uint, string>();
        private sealed class PendingRestore
        {
            internal Body Body;
            internal float ExpiresAt;
        }

        private const float PendingRestoreLifetime = 60f;
        private static readonly List<PendingRestore> PendingRestoredBodies = new List<PendingRestore>();
        private static readonly List<KeyValuePair<uint, string>> AssignmentBuffer = new List<KeyValuePair<uint, string>>();
        private static bool _initialized;
        private static bool _wasRunning;
        private static string _lastSentLocal;
        private static bool _hostAnnounced;
        private static string _lastHostId;
        private static bool _helloSent;
        private static Body _helloBody;
        private static int _ownerRetries;
        private static bool _explicitClear;
        private static float _nextTick;
        private static float _nextLocalTick;
        private static float _nextHello;
        private static float _nextFailureLog;
        private static float _nextDiscovery;
        private static int _lastNetState = -1;
        private static readonly HashSet<uint> ActiveClients = new HashSet<uint>();
        private static readonly List<uint> StaleClients = new List<uint>();
        private delegate bool ResolveLocal(out Body body);
        private static ResolveLocal _resolveLocal;
        private static Func<List<KeyValuePair<string, Body>>> _players;

        private static MethodInfo _tryGetBodyMethod;
        private static MethodInfo _tryGetClientIdMethod;
        private static MethodInfo _enumeratePlayersMethod;
        private delegate bool TryGetBodyDelegate(uint clientId, out Body body);
        private delegate bool TryGetClientIdDelegate(Body body, out uint clientId);
        private static TryGetBodyDelegate _tryGetBodyFast;
        private static TryGetClientIdDelegate _tryGetClientIdFast;
        private static Type _netBodyType;
        private static PropertyInfo _syncBody;

        internal static void InitializeBodySync(Assembly mp)
        {
            _netBodyType = mp.GetType("Together.NetBody", false);
            _syncBody = _netBodyType?.GetProperty("syncBody", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (_syncBody == null) Warn("Together.NetBody.syncBody unavailable; network item grants suspended.");
        }

        internal static bool HasSyncBody(Body body)
        {
            // NetBody.netId throws while the owner is joining. Read the backing sync reference only.
            if (_syncBody == null) return false;
            var netBody = body.GetComponent(_netBodyType);
            return netBody != null && _syncBody.GetValue(netBody) != null;
        }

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
                var local = api.GetMethod("TryResolveLocalPlayerBody", BindingFlags.NonPublic | BindingFlags.Static);
                if (local != null)
                    _resolveLocal = Delegate.CreateDelegate(typeof(ResolveLocal), local, false) as ResolveLocal;
                _tryGetBodyMethod = api.GetMethod("TryGetBodyFromClientId",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                _tryGetClientIdMethod = api.GetMethod("TryGetClientIdFromBody",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                _enumeratePlayersMethod = api.GetMethod("EnumeratePlayers",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (_enumeratePlayersMethod != null)
                    _players = Delegate.CreateDelegate(typeof(Func<List<KeyValuePair<string, Body>>>), _enumeratePlayersMethod, false)
                        as Func<List<KeyValuePair<string, Body>>>;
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
            if (body == null || (IsRunning && !MultiplayerBridge.IsServer)) return;
            for (int i = 0; i < PendingRestoredBodies.Count; i++)
                if (ReferenceEquals(PendingRestoredBodies[i].Body, body)) return;
            PendingRestoredBodies.Add(new PendingRestore { Body = body, ExpiresAt = Time.unscaledTime + PendingRestoreLifetime });
        }

        internal static void Tick()
        {
            if (!_initialized) return;
            try
            {
                float now = Time.unscaledTime;
                if (now < _nextLocalTick) return;
                _nextLocalTick = now + 0.25f;
                bool available = MultiplayerBridge.IsAvailable;
                bool running = available && MultiplayerBridge.IsRunning;
                LogNetState(available, running);
                if (!running)
                {
                    if (_wasRunning) ResetSession();
                    _wasRunning = false;
                    CharacterRuntime.RefreshLocalBody();
                    return;
                }

                // Consume save results before local refresh or an old menu selection can replace them.
                if (PendingRestoredBodies.Count != 0 && MultiplayerBridge.IsServer) ProcessPendingRestoredBodies();
                CharacterRuntime.RefreshLocalBody();
                if (now < _nextTick) return;
                _nextTick = Time.unscaledTime + 0.5f;

                if (!_wasRunning)
                {
                    _wasRunning = true;
                    _lastSentLocal = null;
                    _hostAnnounced = false;
                    _helloSent = false;
                    _nextHello = 0f;
                }

                CharacterRuntime.TryGetLocalBody(out var localBody);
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
                            ApplyAssignment(localClientId, localId, applyStats: true, localBody);
                            BroadcastState(localClientId, localId);
                            Log("host announced character '" + localId + "' for client " + localClientId + ".");
                        }
                    }

                    foreach (var pair in SnapshotAssignments())
                    {
                        ApplyAssignment(pair.Key, pair.Value, applyStats: true, localBody);
                    }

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

                    // A lobby hello often precedes both player creation and checkpoint restoration.
                    if (!ReferenceEquals(localBody, _helloBody))
                    {
                        _helloBody = localBody;
                        _ownerRetries = localBody != null ? 4 : 0;
                        _nextHello = now;
                    }
                    bool ownerPending = localBody != null && _ownerRetries > 0 &&
                        (!CharacterIdentity.TryGetActive(localBody, out var localIdentity) ||
                         string.IsNullOrEmpty(localIdentity.InstanceId));
                    if ((!_helloSent || ownerPending) && MultiplayerBridge.IsConnected && now >= _nextHello)
                    {
                        bool ownerOnly = _helloSent;
                        if (MultiplayerBridge.SendToServer(HelloChannel, new JObject { ["ownerOnly"] = ownerOnly }))
                        {
                            _helloSent = true;
                            if (ownerPending) _ownerRetries--;
                            _nextHello = now + 2f;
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
                        ApplyAssignment(pair.Key, pair.Value, applyStats: false, localBody);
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
            int flags = (available ? 1 : 0) | (running ? 2 : 0) | (server ? 4 : 0) |
                        (client ? 8 : 0) | (connected ? 16 : 0);
            if (flags == _lastNetState) return;
            _lastNetState = flags;
            string state = "available=" + available + ", running=" + running + ", server=" + server + ", client=" + client + ", connected=" + connected;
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
            PendingChoices.Clear();
            InstanceIds.Clear();
            PendingRestoredBodies.Clear();
            CharacterStates.ResetSessionSync();
            CharacterRegistry.EndRemoteSession();
            _lastSentLocal = null;
            _explicitClear = false;
            _hostAnnounced = false;
            _lastHostId = null;
            _helloSent = false;
            _helloBody = null;
            _ownerRetries = 0;
            _nextHello = 0f;
            _nextDiscovery = 0f;
        }

        private static void ProcessPendingRestoredBodies()
        {
            if (PendingRestoredBodies.Count == 0) return;
            for (int i = PendingRestoredBodies.Count - 1; i >= 0; i--)
            {
                var pending = PendingRestoredBodies[i];
                var body = pending.Body;
                if (body == null || Time.unscaledTime > pending.ExpiresAt)
                {
                    PendingRestoredBodies.RemoveAt(i);
                    continue;
                }

                // A vanilla slot also supersedes the previous assignment for this player.
                string id = CharacterRuntime.GetIdentityId(body) ?? string.Empty;
                uint clientId;
                if (!CharacterRuntime.IsBodySyncReady(body) || !TryGetClientId(body, out clientId)) continue;
                if (clientId == 0)
                {
                    if (!MultiplayerBridge.IsHost || !CharacterRuntime.IsLocalBody(body)) continue;
                }
                else if (!TryGetBody(clientId, out var mapped) || mapped != body) continue;

                PendingRestoredBodies.RemoveAt(i);
                if (CharacterRuntime.IsLocalBody(body)) CharacterSession.LocalId = id.Length == 0 ? null : id;
                // Re-send even when the id is unchanged: the save may contain different ability state.
                PendingChoices.Remove(clientId);
                Assignments[clientId] = id;
                BroadcastState(clientId, id, restored: true);
                Log("host synced restored character '" + id + "' for client " + clientId + ".");
            }
        }

        private static void DiscoverServerIdentities()
        {
            if (_enumeratePlayersMethod == null) return;
            try
            {
                ActiveClients.Clear();
                StaleClients.Clear();
                foreach (var body in EnumerateBodies())
                {
                    if (body == null) continue;
                    uint clientId;
                    if (!TryGetClientId(body, out clientId)) continue;
                    ActiveClients.Add(clientId);
                    string id = CharacterRuntime.GetIdentityId(body);
                    if (string.IsNullOrEmpty(id)) continue;

                    string existing;
                    if (Assignments.TryGetValue(clientId, out existing) && string.Equals(existing, id, StringComparison.Ordinal)) continue;
                    Assignments[clientId] = id;
                    BroadcastState(clientId, id);
                    Log("host discovered character '" + id + "' on body '" + body.name + "' for client " + clientId + ".");
                }
                CharacterRuntime.TryGetLocalBody(out var localBody);
                if (localBody != null && TryGetClientId(localBody, out var localClientId)) ActiveClients.Add(localClientId);
                if (ActiveClients.Count > 0 && Assignments.Count > 0)
                {
                    foreach (var key in Assignments.Keys)
                        if (!ActiveClients.Contains(key)) StaleClients.Add(key);
                    foreach (var key in StaleClients)
                    {
                        Assignments.Remove(key);
                        PendingChoices.Remove(key);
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
            bool ok = MultiplayerBridge.SendToServer(SelectChannel, new JObject
            {
                ["id"] = id ?? string.Empty, ["explicitClear"] = explicitClear,
                ["menuChoice"] = !string.IsNullOrEmpty(id) && id == CharacterMenu.SelectedId
            });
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
            ProcessPendingRestoredBodies();
            if (!(explicitClear && id.Length == 0) && TryGetBody(sender, out var loaded) &&
                CharacterIdentity.TryGetActive(loaded, out var identity) && identity.RestoredFromSave &&
                !string.Equals(id, identity.CharacterId, StringComparison.OrdinalIgnoreCase))
            {
                // Menu selection can arrive after the host restored a different saved character.
                Assignments[sender] = identity.CharacterId;
                MultiplayerBridge.SendToClient(sender, StateChannel, MakeState(sender, identity.CharacterId));
                return new JObject { ["ok"] = true, ["kept"] = identity.CharacterId };
            }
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
            PendingChoices.Remove(sender);
            if (id.Length > 0 && (payload as JObject)?["menuChoice"]?.Type == JTokenType.Boolean &&
                payload.Value<bool>("menuChoice")) PendingChoices[sender] = id;
            Assignments[sender] = id;
            ApplyAssignment(sender, id, applyStats: true);
            BroadcastState(sender, id);
            Log("host accepted character '" + id + "' for client " + sender + ".");
            return new JObject { ["ok"] = true };
        }

        private static JToken OnHelloFromClient(uint sender, JToken payload)
        {
            if (!MultiplayerBridge.IsServer) return new JObject { ["ok"] = false };
            ProcessPendingRestoredBodies();
            if ((payload as JObject)?.Value<bool?>("ownerOnly") == true)
            {
                if (TryGetBody(sender, out var owner) && CharacterRuntime.TryGetId(owner, out var id))
                    MultiplayerBridge.SendToClient(sender, StateChannel, MakeState(sender, id));
                return new JObject { ["ok"] = true };
            }
            foreach (var pair in SnapshotAssignments())
            {
                MultiplayerBridge.SendToClient(sender, StateChannel, MakeState(pair.Key, pair.Value));
            }
            Log("sent " + Assignments.Count + " character assignment(s) to client " + sender + ".");
            return new JObject { ["ok"] = true };
        }

        private static void BroadcastState(uint clientId, string id, bool restored = false)
        {
            if (!MultiplayerBridge.IsServer) return;
            var state = MakeState(clientId, id);
            if (restored) state["restored"] = true;
            MultiplayerBridge.Broadcast(StateChannel, state, includeHost: false);
        }

        private static JObject MakeState(uint clientId, string id)
        {
            string instanceId = null;
            if (TryGetBody(clientId, out var owner) && CharacterIdentity.TryGetActive(owner, out var active) &&
                string.Equals(active.CharacterId, id, StringComparison.OrdinalIgnoreCase)) instanceId = active.InstanceId;
            string slotId = id ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(id) && CharacterRegistry.TryGet(id, out var definition) &&
                !string.IsNullOrWhiteSpace(definition.SlotId)) slotId = definition.SlotId;
            return new JObject
            {
                ["clientId"] = clientId,
                ["id"] = id ?? string.Empty,
                ["instanceId"] = instanceId,
                ["slotId"] = slotId
            };
        }

        private static void OnStateFromServer(JToken payload)
        {
            if (payload == null) return;
            try
            {
                // A listen host can have ID zero. A missing ID is never the host.
                if (!(payload.Value<uint?>("clientId") is uint clientId)) return;
                string id = payload.Value<string>("id") ?? string.Empty;
                Assignments[clientId] = id;
                InstanceIds[clientId] = payload.Value<string>("instanceId");
                ApplyAssignment(clientId, id, applyStats: false);
                if (payload.Value<bool?>("restored") == true && TryGetBody(clientId, out var body) &&
                    CharacterRuntime.IsLocalBody(body))
                {
                    CharacterStates.InvalidateSnapshot(body);
                    CharacterBoundItems.QueueEnsure(body);
                    if (CharacterRegistry.TryGet(id, out var definition)) CharacterRuntime.RefreshWoundView(definition, body);
                }
            }
            catch (Exception ex)
            {
                Warn("state receive failed: " + ex);
            }
        }

        private static void ApplyAssignment(uint clientId, string id, bool applyStats)
        {
            CharacterRuntime.TryGetLocalBody(out var localBody);
            ApplyAssignment(clientId, id, applyStats, localBody);
        }

        private static void ApplyAssignment(uint clientId, string id, bool applyStats, Body localBody)
        {
            Body body;
            if (!TryGetBody(clientId, out body) || body == null) return;
            bool isLocal = body == localBody;
            if (isLocal) CharacterSession.LocalId = string.IsNullOrEmpty(id) ? null : id;
            if (isLocal && !MultiplayerBridge.IsServer)
            {
                _lastSentLocal = id ?? string.Empty;
                _explicitClear = false;
            }

            if (string.IsNullOrEmpty(id))
            {
                if (CharacterRuntime.TryGetId(body, out _)) CharacterRuntime.Clear(body);
                return;
            }

            if (!CharacterRegistry.TryGet(id, out var definition))
            {
                if (CharacterRuntime.TryGetId(body, out _)) CharacterRuntime.Clear(body);
                Warn("character '" + id + "' is not registered on this peer; keeping template species.");
                return;
            }

            // Consume a menu choice once, including when the body is already active.
            bool selected = applyStats && (isLocal ? id == CharacterMenu.SelectedId :
                PendingChoices.TryGetValue(clientId, out var choice) && choice == id);
            if (applyStats && PendingChoices.Count != 0) PendingChoices.Remove(clientId);
            if (CharacterRuntime.Is(body, definition.Id))
            {
                if (selected && CharacterIdentity.TryGetActive(body, out var existing) && !existing.RestoredFromSave)
                    existing.SelectionRecorded = true;
                ApplyRemoteInstance(clientId, body);
                return;
            }

            bool fresh = CharacterRuntime.Apply(definition, body, applyStats, selected);
            ApplyRemoteInstance(clientId, body);
            if (isLocal) CharacterRuntime.RefreshWoundView(definition, body);
            if (fresh)
            {
                Log("applied character '" + id + "' to body '" + body.name + "' (client " + clientId + ", stats=" + applyStats + ").");
            }
        }

        private static void ApplyRemoteInstance(uint clientId, Body body)
        {
            if (InstanceIds.TryGetValue(clientId, out var instanceId) && !string.IsNullOrEmpty(instanceId) &&
                CharacterIdentity.TryGetActive(body, out var active) && active.InstanceId != instanceId)
            {
                if (!string.IsNullOrEmpty(active.InstanceId) && !CharacterRuntime.IsAuthoritative())
                    CharacterStates.Clear(body);
                active.InstanceId = instanceId;
                CharacterStates.InvalidateSnapshot(body);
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

        internal static bool TryResolveLocalBody(out Body body)
        {
            // CCL's public fallback reads the camera, which Together swaps during per-player loads.
            if (_resolveLocal != null && _resolveLocal(out body) && body != null) return true;
            body = null;
            if (CharacterSaveCompat.IsLoadingPlayer) return false;
            var main = PlayerCamera.main;
            body = main != null ? main.body : null;
            return body != null;
        }

        private static IEnumerable<Body> EnumerateBodies()
        {
            if (_players != null)
            {
                var players = _players();
                if (players != null)
                    foreach (var pair in players) yield return pair.Value;
                yield break;
            }
            if (_enumeratePlayersMethod?.Invoke(null, null) is IEnumerable entries)
                foreach (var entry in entries)
                    if (entry != null) yield return entry.GetType().GetProperty("Value")?.GetValue(entry, null) as Body;
        }

        internal static List<Body> SnapshotPlayerBodies()
        {
            var result = new List<Body>();
            try
            {
                if (CharacterRuntime.TryGetLocalBody(out var local)) result.Add(local);
                foreach (var body in EnumerateBodies())
                    if (body != null && !result.Contains(body)) result.Add(body);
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
