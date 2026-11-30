using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using LiteNetLib;
using LiteNetLib.Utils;
using Steamworks;
using UnityEngine;

namespace DDEN.SteamBridge
{
    internal sealed class SteamGateway : IDisposable
    {
        private readonly BridgePlugin _owner;
        private readonly Dictionary<uint, Link> _links = new Dictionary<uint, Link>();
        private readonly SteamReceiveBuffer _receiveBuffers = new SteamReceiveBuffer();
        private readonly PersonaExchange _personas = new PersonaExchange();
        private Callback<SteamNetConnectionStatusChangedCallback_t> _connections;
        private CallResult<LobbyCreated_t> _created;
        private HSteamListenSocket _listen;
        private CSteamID _lobby;
        private bool _opening, _disposed;
        private double _started = Time.realtimeSinceStartupAsDouble, _nextMetadata;
        private Snapshot _snapshot;
        private int _cursor;
        private long _receivedBytes, _sentBytes;
        private LobbyVisibility _appliedVisibility;
        private static ELobbyType LobbyType(LobbyVisibility mode) => mode == LobbyVisibility.FriendsOnly ? ELobbyType.k_ELobbyTypeFriendsOnly
            : mode == LobbyVisibility.InviteOnly ? ELobbyType.k_ELobbyTypePrivate : mode == LobbyVisibility.Public ? ELobbyType.k_ELobbyTypePublic
            : throw new ArgumentOutOfRangeException(nameof(mode));
        internal void SetVisibility(LobbyVisibility mode)
        {
            if (!LobbyReady) return;
            if (!SteamMatchmaking.SetLobbyType(_lobby, LobbyType(mode))) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 房间可见性设置失败，请稍后重试。"));
            _appliedVisibility = mode;
        }
        internal bool LobbyReady => _lobby != CSteamID.Nil;
        internal string Status => LobbyReady ? DDEN.ExAPP.ExText.Get("Steam 房间已开启 · 转发连接 ") + _links.Count + DDEN.ExAPP.ExText.Get(" · 收/发 ") + (_receivedBytes / 1048576d).ToString("F1") + "/" + (_sentBytes / 1048576d).ToString("F1") + " MB" : DDEN.ExAPP.ExText.Get("正在连接本机专服 / 建立 Steam 房间");
        internal SteamGateway(BridgePlugin owner) { _owner = owner; }
        internal void Invite() { if (LobbyReady) SteamFriends.ActivateGameOverlayInviteDialog(_lobby); }
        internal void Update()
        {
            if (_disposed) return;
            if (Error != null) throw new InvalidOperationException(Error);
            if (LobbyReady && _appliedVisibility != _owner.Visibility) SetVisibility(_owner.Visibility);
            double now = Time.realtimeSinceStartupAsDouble;
            if (!_owner.Mp.LocalConnected(_owner.Port))
            {
                if (_opening || now - _started > 30) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("本机客户端已断开或连接超时，Steam 转发已关闭。"));
                return;
            }
            if (now >= _nextMetadata)
            {
                _nextMetadata = now + 2;
                _snapshot = BridgeProtocol.RefreshSnapshot(_owner.Folder, _owner.Port, _snapshot);
                _personas.Gateway(_owner.Folder, DateTime.UtcNow, ReadPersonas, _owner.Note, SteamUser.GetSteamID().m_SteamID);
                var latency = new Dictionary<ulong,int>();
                foreach (var link in _links.Values)
                {
                    var status = new SteamNetConnectionRealTimeStatus_t();
                    var lane = new SteamNetConnectionRealTimeLaneStatus_t();
                    if (!link.Closed && SteamNetworkingSockets.GetConnectionRealTimeStatus(link.Connection, ref status, 0, ref lane) == EResult.k_EResultOK && status.m_nPing >= 0)
                        latency[link.SteamId] = status.m_nPing + Math.Max(0, link.Peer?.Ping ?? 0);
                }
                try { RelayLatency.Write(_owner.Folder, latency); } catch (System.IO.IOException) { }
                if (LobbyReady) Publish();
            }
            if (!_opening) Open();
            if (!LobbyReady && now - _started > 60) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 房间创建超时。"));
            Link[] links = _links.Values.ToArray();
            int remainingMessages = 128, remainingBytes = 4 * 1024 * 1024;
            for (int n = 0; n < links.Length; n++)
            {
                var link = links[(_cursor + n) % links.Length];
                if (link.Closed) continue;
                if (now - link.Started > 30 && (link.Peer == null || link.Peer.ConnectionState != ConnectionState.Connected)) { Close(link, "Local server connection timeout"); continue; }
                if (LobbyReady && !IsMember(link.SteamId)) { Close(link, "Left lobby"); continue; }
                link.Manager?.PollEvents();
                if (link.Closed) continue;
                try { link.Outgoing.Drain(now, bytes => TrySendSteam(link, bytes, true)); }
                catch (Exception e) { Close(link, "Steam backlog: " + e.Message); continue; }
                if (remainingMessages <= 0 || remainingBytes <= 0) continue;
                int take = Math.Min(32, Math.Min(remainingMessages, Math.Max(1, remainingBytes / BridgeProtocol.MaxPacket)));
                IntPtr[] messages = _receiveBuffers.ForCount(take);
                int count = SteamNetworkingSockets.ReceiveMessagesOnConnection(link.Connection, messages, messages.Length);
                remainingMessages -= Math.Max(0, count);
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        if (link.Closed) continue;
                        var message = Marshal.PtrToStructure<SteamNetworkingMessage_t>(messages[i]);
                        if (message.m_cbSize <= 0 || message.m_cbSize > BridgeProtocol.MaxPacket) { Close(link, "Invalid message size"); continue; }
                        byte[] bytes = new byte[message.m_cbSize]; Marshal.Copy(message.m_pData, bytes, 0, bytes.Length);
                        remainingBytes -= bytes.Length;
                        _receivedBytes += bytes.Length;
                        bool reliable = (message.m_nFlags & Constants.k_nSteamNetworkingSend_Reliable) != 0;
                        Receive(link, bytes, reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable);
                    }
                    catch { Close(link, "Bridge message processing failed"); }
                    finally { SteamNetworkingMessage_t.Release(messages[i]); messages[i] = IntPtr.Zero; }
                }
                if (!link.Closed) SteamNetworkingSockets.FlushMessagesOnConnection(link.Connection);
            }
            if (links.Length > 0) _cursor = (_cursor + 1) % links.Length;
        }
        private void Open()
        {
            _opening = true; SteamNetworkingUtils.InitRelayNetworkAccess();
            _connections = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(ConnectionChanged);
            _listen = SteamNetworkingSockets.CreateListenSocketP2P(0, 0, Array.Empty<SteamNetworkingConfigValue_t>());
            if (_listen == HSteamListenSocket.Invalid) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 游戏端口已占用，请退出其他 Steam 联机。"));
            _created = CallResult<LobbyCreated_t>.Create((result, failed) =>
            {
                if (_disposed) { if (!failed && result.m_eResult == EResult.k_EResultOK) SteamMatchmaking.LeaveLobby(new CSteamID(result.m_ulSteamIDLobby)); return; }
                if (failed || result.m_eResult != EResult.k_EResultOK) { Error = DDEN.ExAPP.ExText.Get("Steam 创建房间失败：") + result.m_eResult; return; }
                _lobby = new CSteamID(result.m_ulSteamIDLobby);
                _owner.Note("Steam lobby created: " + _lobby + "; simulation remains on dedicated server");
                try { Publish(); } catch (Exception e) { Error = e.Message; }
            });
            _appliedVisibility = _owner.Visibility;
            _created.Set(SteamMatchmaking.CreateLobby(LobbyType(_appliedVisibility), Math.Max(2, Math.Min(_snapshot.Limit, 16))));
        }
        private Dictionary<ulong, string> ReadPersonas()
        {
            var names = new Dictionary<ulong, string> { [SteamUser.GetSteamID().m_SteamID] = SteamFriends.GetPersonaName() };
            foreach (var link in _links.Values)
            {
                var id = new CSteamID(link.SteamId);
                SteamFriends.RequestUserInformation(id, true);
                names[link.SteamId] = SteamFriends.GetFriendPersonaName(id);
            }
            return names;
        }
        internal string Error;
        private void Publish()
        {
            if (SteamMatchmaking.GetLobbyOwner(_lobby) != SteamUser.GetSteamID()) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 房主身份改变，转发已停止。"));
            foreach (var pair in _snapshot.Data)
                if (!SteamMatchmaking.SetLobbyData(_lobby, pair.Key, pair.Value ?? "")) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 房间信息写入失败。"));
            SteamMatchmaking.SetLobbyData(_lobby, "DDEN_BRIDGE", "1");
            SteamMatchmaking.SetLobbyMemberLimit(_lobby, Math.Max(2, Math.Min(_snapshot.Limit, 16)));
            SteamFriends.SetRichPresence("connect", "+connect_lobby " + _lobby.m_SteamID);
            SteamFriends.SetRichPresence("steam_player_group", _lobby.ToString());
            SteamFriends.SetRichPresence("steam_player_group_size", (_links.Count + 1).ToString());
        }
        private bool IsMember(ulong id)
        {
            if (!LobbyReady) return false;
            for (int i = 0; i < SteamMatchmaking.GetNumLobbyMembers(_lobby); i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(_lobby, i).m_SteamID == id) return true;
            return false;
        }
        private void ConnectionChanged(SteamNetConnectionStatusChangedCallback_t change)
        {
            try { HandleConnectionChange(change); }
            catch (Exception error) { Error = "Steam connection callback: " + error.Message; }
        }
        private void HandleConnectionChange(SteamNetConnectionStatusChangedCallback_t change)
        {
            if (_disposed) return;
            if (change.m_info.m_hListenSocket != _listen && !_links.ContainsKey(change.m_hConn.m_HSteamNetConnection)) return;
            if (change.m_info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting)
            {
                ulong id = change.m_info.m_identityRemote.GetSteamID64();
                bool allowed = LobbyPolicy.Allows(_appliedVisibility, IsMember(id),
                    SteamFriends.GetFriendRelationship(new CSteamID(id)) == EFriendRelationship.k_EFriendRelationshipFriend, id == SteamUser.GetSteamID().m_SteamID)
                    && _links.Count < Math.Min(_snapshot.Limit - 1, 15) && !_links.Values.Any(p => p.SteamId == id);
                if (!allowed) { SteamNetworkingSockets.CloseConnection(change.m_hConn, 0, "Lobby admission required", false); return; }
                var link = new Link { SteamId = id, Connection = change.m_hConn, Started = Time.realtimeSinceStartupAsDouble };
                _links.Add(change.m_hConn.m_HSteamNetConnection, link);
                _owner.Note("Steam peer accepted for local relay: " + id);
                if (SteamNetworkingSockets.AcceptConnection(change.m_hConn) != EResult.k_EResultOK) Close(link, "Steam acceptance failed");
            }
            else if (change.m_info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer
                || change.m_info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
            {
                if (_links.TryGetValue(change.m_hConn.m_HSteamNetConnection, out var link)) Close(link, "Steam disconnected");
            }
        }
        private void Receive(Link link, byte[] data, DeliveryMethod delivery)
        {
            if (link.Manager == null)
            {
                if (data.Length > BridgeProtocol.MaxHello || delivery != DeliveryMethod.ReliableOrdered) { Close(link, "Invalid introduction"); return; }
                var listener = new EventBasedNetListener();
                listener.PeerConnectedEvent += peer =>
                {
                    if (link.Closed) return;
                    _owner.Note("Local relay connected to dedicated server: " + link.SteamId);
                    while (link.Pending.Count > 0 && !link.Closed) { var packet = link.Pending.Dequeue(); SendLocal(link, packet.Bytes); }
                    link.PendingBytes = 0;
                };
                listener.NetworkReceiveEvent += (peer, reader, channel, method) =>
                {
                    try { if (!link.Closed) SendSteam(link, reader.GetRemainingBytes(), method); }
                    catch (Exception e) { Close(link, "Bridge reply processing failed: " + e.Message); }
                    finally { reader.Recycle(); }
                };
                listener.PeerDisconnectedEvent += (peer, info) =>
                {
                    string detail = "";
                    try { info.AdditionalData?.TryGetString(out detail); } catch { }
                    if (detail != null && detail.Length > 120) detail = detail.Substring(0, 120);
                    Close(link, "Dedicated server: " + info.Reason + (string.IsNullOrEmpty(detail) ? "" : "; " + detail));
                };
                listener.NetworkErrorEvent += (endpoint, error) => Close(link, "Local network error");
                link.Manager = new NetManager(listener) { AutoRecycle = false, DisconnectTimeout = 30000, MaxConnectAttempts = 10 };
                if (!link.Manager.Start()) { Close(link, "Local socket unavailable"); return; }
                byte[] intro = BridgeProtocol.Wrap(_owner.Token, link.SteamId, data, SteamFriends.GetFriendPersonaName(new CSteamID(link.SteamId)));
                var writer = new NetDataWriter(); writer.Put(intro, 0, intro.Length);
                link.Peer = link.Manager.Connect("127.0.0.1", _owner.Port, writer); return;
            }
            if (link.Peer.ConnectionState == ConnectionState.Connected) SendLocal(link, data);
            else
            {
                if (link.Pending.Count >= 128 || link.PendingBytes + data.Length > 2 * 1024 * 1024) { Close(link, "Handshake queue exceeded"); return; }
                link.Pending.Enqueue(new Packet { Bytes = data, Delivery = delivery }); link.PendingBytes += data.Length;
            }
        }
        private void SendLocal(Link link, byte[] data)
        {
            // Local hop uses fragmentation-capable delivery; the friend's Steam wire format is unchanged.
            // Bounded queue: fail the connection rather than silently losing reliable combat events.
            if (link.Peer.GetPacketsCountInReliableQueue(true) > 2048) { Close(link, "Local bridge backpressure exceeded"); return; }
            link.Peer.Send(data, DeliveryMethod.ReliableOrdered);
        }
        private void SendSteam(Link link, byte[] bytes, DeliveryMethod method)
        {
            if (bytes.Length > BridgeProtocol.MaxPacket) { Close(link, "Message too large"); return; }
            bool reliable = method == DeliveryMethod.ReliableOrdered || method == DeliveryMethod.ReliableUnordered || method == DeliveryMethod.ReliableSequenced;
            if (reliable)
            {
                link.Outgoing.Enqueue(bytes, Time.realtimeSinceStartupAsDouble);
                return;
            }
            TrySendSteam(link, bytes, false);
        }
        private bool TrySendSteam(Link link, byte[] bytes, bool reliable)
        {
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            EResult result;
            try { result = SteamNetworkingSockets.SendMessageToConnection(link.Connection, handle.AddrOfPinnedObject(), (uint)bytes.Length,
                reliable ? Constants.k_nSteamNetworkingSend_Reliable : Constants.k_nSteamNetworkingSend_UnreliableNoNagle, out long _); }
            finally { handle.Free(); }
            if (result == EResult.k_EResultOK) _sentBytes += bytes.Length;
            if (result == EResult.k_EResultLimitExceeded) return false;
            if (result != EResult.k_EResultOK) throw new InvalidOperationException("Steam send failed: " + result);
            return true;
        }
        private void Close(Link link, string reason)
        {
            if (link.Closed) return; link.Closed = true; _links.Remove(link.Connection.m_HSteamNetConnection);
            _owner.Note("Relay disconnected: " + link.SteamId + "; " + reason);
            Cleanup(() => SteamNetworkingSockets.CloseConnection(link.Connection, 0, reason, false));
            Cleanup(() => link.Manager?.Stop()); link.Pending.Clear(); link.PendingBytes = 0;
            link.Outgoing.Clear();
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            foreach (var link in _links.Values.ToArray()) Close(link, "Gateway stopped");
            if (_listen != HSteamListenSocket.Invalid) Cleanup(() => SteamNetworkingSockets.CloseListenSocket(_listen));
            if (LobbyReady) Cleanup(() => SteamMatchmaking.LeaveLobby(_lobby));
            Cleanup(() => SteamFriends.SetRichPresence("connect", null)); Cleanup(() => SteamFriends.SetRichPresence("steam_player_group", null)); Cleanup(() => SteamFriends.SetRichPresence("steam_player_group_size", null));
            Cleanup(() => _created?.Dispose()); Cleanup(() => _connections?.Dispose());
        }
        private void Cleanup(Action action) { try { action(); } catch (Exception error) { _owner.Note("Relay cleanup: " + error.GetType().Name); } }
        private sealed class Link
        {
            internal ulong SteamId;
            internal HSteamNetConnection Connection;
            internal double Started;
            internal NetManager Manager;
            internal NetPeer Peer;
            internal bool Closed;
            internal int PendingBytes;
            internal readonly Queue<Packet> Pending = new Queue<Packet>();
            internal readonly ReliableBacklog Outgoing = new ReliableBacklog();
        }
        private sealed class Packet { internal byte[] Bytes; internal DeliveryMethod Delivery; }
    }
}
