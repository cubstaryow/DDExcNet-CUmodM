using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    // Independent channels keep an unavailable exoskeleton bridge from disabling the older weapons.
    internal static class ExoNetwork
    {
        internal const int ProtocolVersion = 2;
        internal const string ActionChannel = "dden.loongnova.exoskeleton.action.v2";
        private const string StateChannel = "dden.loongnova.exoskeleton.state.v2";
        private static readonly List<PoweredExoskeleton> Items = new List<PoweredExoskeleton>();
        private static readonly List<PoweredExoskeleton> FrameItems = new List<PoweredExoskeleton>();
        private static readonly Dictionary<uint, PeerRequests> Peers = new Dictionary<uint, PeerRequests>();
        private static readonly Dictionary<Item, int> ClaimedCells = new Dictionary<Item, int>();
        private static readonly List<Item> ExpiredCells = new List<Item>();
        private static Func<bool> _enabled;
        private static Delegate _handler;
        private static object _connection;
        private static bool _running, _clientRegistered;
        private static float _retryAt;
        private static int _lastFrame = -1;
        internal static string Session { get; private set; } = Guid.NewGuid().ToString("N");
        internal static object Connection => NetworkAccess.Connection;
        internal static bool Running => _running;
        internal static bool Enabled
        {
            get
            {
                if (!_running) return false;
                try { return _enabled?.Invoke() ?? false; }
                catch (Exception error)
                {
                    _running = false;
                    LoongNovaPlugin.Log.Warn("Exoskeleton configuration disabled: " + error.GetBaseException().Message);
                    return false;
                }
            }
        }
        internal static bool Ready => _running && Mp.CoreReady && _handler != null && _clientRegistered;

        private sealed class PeerRequests
        {
            internal Body Body;
            internal string ClientSession;
            internal string Token = Guid.NewGuid().ToString("N");
            internal readonly Dictionary<string, JObject> Completed = new Dictionary<string, JObject>();
            internal readonly Queue<string> Order = new Queue<string>();
            internal readonly HashSet<string> Retired = new HashSet<string>();
            internal readonly Queue<string> RetiredOrder = new Queue<string>();
            internal float Window;
            internal float AssistUntil;
            internal int Count;
        }

        internal static void Initialize(Func<bool> enabled)
        {
            _enabled = enabled; _running = true; _retryAt = 0; _lastFrame = -1;
            Session = Guid.NewGuid().ToString("N"); Peers.Clear();
            foreach (var item in Items) if (item != null) item.ResetConnection(Connection);
        }
        internal static void Add(PoweredExoskeleton item) { if (item != null && !Items.Contains(item)) Items.Add(item); }
        internal static void Remove(PoweredExoskeleton item) { Items.Remove(item); }
        internal static bool ClaimCell(Item cell)
        {
            if (cell == null || ClaimedCells.ContainsKey(cell)) return false;
            ClaimedCells[cell] = Time.frameCount;
            return true;
        }
        internal static PoweredExoskeleton Worn(Body body)
        {
            if (body == null) return null;
            for (int i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                if (item != null && item.Owner == body) return item;
            }
            return null;
        }
        internal static bool HostOwnerAuthorized(Body body)
        {
            if (body == null) return false;
            if (!Mp.IsRunning) return true;
            if (!Mp.IsServer) return false;
            if (GravityBelt.Local(body)) return true;
            if (!Ready || !ReferenceEquals(_connection, Connection)) return false;
            // A matching protocol read is also the remote wearer's capability lease. Legacy clients stay passive.
            foreach (var entry in Peers)
                if (entry.Value.Body == body && Time.unscaledTime < entry.Value.AssistUntil) return true;
            return false;
        }
        internal static void Tick()
        {
            if (!_running || _lastFrame == Time.frameCount) return;
            _lastFrame = Time.frameCount;
            RefreshConnection(); Register();
            ExpiredCells.Clear();
            foreach (var entry in ClaimedCells) if (entry.Key == null || entry.Value < Time.frameCount) ExpiredCells.Add(entry.Key);
            foreach (var cell in ExpiredCells) ClaimedCells.Remove(cell);
            FrameItems.Clear(); FrameItems.AddRange(Items);
            foreach (var item in FrameItems)
            {
                if (item == null) continue;
                try { item.Tick(Time.deltaTime); }
                catch (Exception error)
                {
                    // A failed subsystem stops assistance for this item, without aborting the plugin update.
                    item.InvalidateLease();
                    LoongNovaPlugin.Log.Warn("Exoskeleton update: " + error.GetBaseException().Message);
                }
            }
        }
        private static void RefreshConnection()
        {
            var connection = Connection;
            if (ReferenceEquals(connection, _connection)) return;
            _connection = connection; Peers.Clear(); Session = Guid.NewGuid().ToString("N");
            foreach (var item in Items) if (item != null) item.ResetConnection(connection);
        }
        private static void Register()
        {
            if (!Mp.CoreReady || _handler != null && _clientRegistered || Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 2;
            try
            {
                if (_handler == null)
                {
                    var bridge = Reflect.Type("CUCoreLib.Networking.MultiplayerBridge");
                    if (bridge == null) return;
                    foreach (var method in bridge.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    {
                        var parameters = method.GetParameters();
                        if (method.Name != "RegisterServerHandler" || parameters.Length != 2 || parameters[0].ParameterType != typeof(string)) continue;
                        var signature = parameters[1].ParameterType.GetMethod("Invoke");
                        var args = signature?.GetParameters();
                        if (args == null || args.Length != 2 || args[0].ParameterType != typeof(uint)
                            || args[1].ParameterType != typeof(JToken) || signature.ReturnType != typeof(JToken)) continue;
                        var receiver = Delegate.CreateDelegate(parameters[1].ParameterType,
                            typeof(ExoNetwork).GetMethod(nameof(Receive), BindingFlags.NonPublic | BindingFlags.Static));
                        method.Invoke(null, new object[] { ActionChannel, receiver });
                        _handler = receiver; break;
                    }
                }
                if (!_clientRegistered) _clientRegistered = Mp.RegisterClientHandler(StateChannel, ReceiveState);
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton bridge: " + error.GetBaseException().Message); }
        }
        internal static void Publish(PoweredExoskeleton item)
        {
            if (!Ready || !Mp.IsRunning || !Mp.IsServer || item == null || NetworkAccess.Id(item.Item) == 0) return;
            Mp.Broadcast(StateChannel, item.Snapshot());
        }
        private static void ReceiveState(JToken packet)
        {
            if (!Ready || !Mp.IsRunning || Mp.IsServer) return;
            try
            {
                if (!(packet is JObject) || packet.Value<int?>("version") != ProtocolVersion) return;
                PoweredExoskeleton.For(NetworkAccess.Item(packet.Value<int>("item")))?.Receive(packet);
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton state: " + error.GetBaseException().Message); }
        }
        private static JToken Receive(uint sender, JToken packet)
        {
            string request = null;
            if (!Ready || !Mp.IsRunning || !Mp.IsServer || Connection == null) return new JObject { ["ok"] = false };
            RefreshConnection();
            PeerRequests peer = null;
            try
            {
                if (!(packet is JObject) || packet.ToString(Newtonsoft.Json.Formatting.None).Length > 2048
                    || packet.Value<int?>("version") != ProtocolVersion) return new JObject { ["ok"] = false };
                request = packet.Value<string>("request");
                if (!Guid.TryParseExact(request, "N", out _)) return new JObject { ["ok"] = false };
                string clientSession = packet.Value<string>("client");
                if (!Guid.TryParseExact(clientSession, "N", out _)) return Denied(request);
                string operation = packet.Value<string>("operation");
                var body = NetworkAccess.Body(sender);
                if (body == null) return Denied(request);
                if (!Peers.TryGetValue(sender, out peer) || peer.Body != body)
                {
                    if (peer == null && Peers.Count >= 64) return Denied(request);
                    // Session rotation invalidates authorization, but cannot reset the sender's rate window.
                    Peers[sender] = peer = new PeerRequests { Body = body, ClientSession = clientSession,
                        Window = peer?.Window ?? 0, Count = peer?.Count ?? 0 };
                }
                if (Time.unscaledTime - peer.Window >= 1) { peer.Window = Time.unscaledTime; peer.Count = 0; }
                if (++peer.Count > 12) return Denied(request);
                if (operation == "read" && peer.ClientSession != clientSession)
                {
                    if (peer.Retired.Contains(clientSession)) return Denied(request);
                    peer.Retired.Add(peer.ClientSession); peer.RetiredOrder.Enqueue(peer.ClientSession);
                    while (peer.RetiredOrder.Count > 16) peer.Retired.Remove(peer.RetiredOrder.Dequeue());
                    peer.ClientSession = clientSession; peer.Token = Guid.NewGuid().ToString("N");
                    peer.Completed.Clear(); peer.Order.Clear(); peer.AssistUntil = 0;
                }
                if (peer.Completed.TryGetValue(request, out var prior)) return prior;
                var exo = PoweredExoskeleton.For(NetworkAccess.Item(packet.Value<int>("item")));
                if (exo == null || operation != "read" && operation != "load" && operation != "eject") return Denied(request);
                JObject reply;
                string token = packet.Value<string>("peer");
                if (operation == "read" && !string.IsNullOrEmpty(token) && token != peer.Token)
                    reply = Denied(request);
                else if (operation != "read" && (packet.Value<string>("session") != Session
                    || clientSession != peer.ClientSession
                    || packet.Value<string>("instance") != exo.Instance || packet.Value<string>("epoch") != exo.State.Epoch
                    || token != peer.Token))
                    reply = Denied(request);
                else reply = exo.Execute(operation, body, NetworkAccess.Item(packet.Value<int>("cell")));
                if (operation == "read" && reply.Value<bool?>("ok") == true)
                {
                    peer.AssistUntil = Time.unscaledTime + PoweredExoskeleton.LeaseSeconds;
                    // The first authenticated read must report the newly authorized active state immediately.
                    reply["snapshot"] = exo.Snapshot();
                }
                reply["request"] = request; reply["peer"] = peer.Token;
                Remember(peer, request, reply); return reply;
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log.Warn("Exoskeleton request: " + error.GetBaseException().Message);
                var reply = Denied(request);
                if (peer != null && request != null) Remember(peer, request, reply);
                return reply;
            }
        }
        private static JObject Denied(string request) => new JObject { ["ok"] = false, ["request"] = request };
        private static void Remember(PeerRequests peer, string request, JObject reply)
        {
            if (!peer.Completed.ContainsKey(request)) peer.Order.Enqueue(request);
            peer.Completed[request] = reply;
            while (peer.Order.Count > 128) peer.Completed.Remove(peer.Order.Dequeue());
        }
        internal static void Shutdown()
        {
            // Broadcast the disabled snapshot before deactivating the channel. Missing peers lose their 3 s lease.
            _enabled = () => false;
            try
            {
                if (Ready && Mp.IsRunning && Mp.IsServer)
                    foreach (var item in Items) if (item != null) Publish(item);
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton stop: " + error.GetBaseException().Message); }
            finally
            {
                _running = false; Peers.Clear();
                foreach (var item in Items) if (item != null) item.InvalidateLease();
            }
        }
    }
}
