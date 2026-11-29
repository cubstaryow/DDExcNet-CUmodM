using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using HarmonyLib;
using LiteNetLib;
using LiteNetLib.Utils;
using Steamworks;

namespace DDEN.SteamBridge
{
    internal static class BridgeHooks
    {
        internal static BridgePlugin Owner;
        [ThreadStatic] private static ulong _steamId;
        internal static Dictionary<string, string> Capture;
        internal static int Limit;
        internal static void Install(Harmony harmony, MpAdapter mp)
        {
            void Patch(System.Reflection.MethodBase method, string prefix = null, string postfix = null, string finalizer = null)
                => harmony.Patch(method, prefix == null ? null : new HarmonyMethod(typeof(BridgeHooks), prefix), postfix == null ? null : new HarmonyMethod(typeof(BridgeHooks), postfix),
                    finalizer: finalizer == null ? null : new HarmonyMethod(typeof(BridgeHooks), finalizer));
            Patch(mp.Type("TransportLiteNetLib").GetMethods(MpAdapter.All).Single(m => m.Name.EndsWith(".OnConnectionRequest")), nameof(Request), finalizer: nameof(RequestDone));
            Patch(mp.Method("BasePlayer", "ServerCreatePlayer"), nameof(CreatePlayer));
            Patch(mp.Method("Net", "ValidateNewClientHandshake"), nameof(Validate));
            Patch(mp.Method("Multiplayer", "GetClientConnectIntroductionPacket"), postfix: nameof(Introduction));
            Patch(mp.Method("Multiplayer", "GetModGUIDs"), postfix: nameof(ModList));
            Patch(typeof(SteamMatchmaking).GetMethod(nameof(SteamMatchmaking.SetLobbyData)), nameof(Metadata));
            Patch(typeof(SteamMatchmaking).GetMethod(nameof(SteamMatchmaking.SetLobbyMemberLimit)), nameof(MemberLimit));
            foreach (string name in new[] { "OnLobbyEnter", "OnLobbyDataUpdate", "OnLobbyChatUpdate", "OnLobbyChatMsg", "OnLobbyKicked", "OnLobbyGameCreated", "UpdateRichPresence", "OnGameLobbyJoinRequested", "OnGameRichPresenceJoinRequested" })
                Patch(mp.Method("KSteam", name), nameof(AllowOrdinaryLobby));
            // Lobby and direct-IP transports must never be switched underneath the active gateway.
            Patch(mp.Method("TransportLiteNetLib", "OnWantToConnect"), nameof(AllowIpJoin));
            Patch(mp.Method("TransportSteamworks", "OnWantToHostLobby"), nameof(AllowOrdinaryLobby));
            Patch(mp.Method("TransportSteamworks", "OnWantToJoinLobby"), nameof(AllowOrdinaryLobby));
        }
        private static bool AllowOrdinaryLobby() => Owner?.Gateway == null;
        private static bool AllowIpJoin(string __0, object __1)
            => Owner?.Gateway == null || (__0 == "127.0.0.1:" + Owner.Port && __1.ToString() == "Client");
        private static bool Metadata(string __1, string __2, ref bool __result)
        { if (Capture == null) return true; Capture[__1] = __2; __result = true; return false; }
        private static bool MemberLimit(int __1, ref bool __result)
        { if (Capture == null) return true; Limit = __1; __result = true; return false; }
        private static void ModList(ref string[] __result)
        { if (Owner?.Active == true) __result = __result.Where(s => s != BridgePlugin.Guid).ToArray(); }
        private static void Introduction(ref NetDataWriter __result)
        {
            if (Owner?.Gateway == null) return;
            byte[] hello = __result.CopyData();
            byte[] frame = BridgeProtocol.Wrap(Owner.Token, SteamUser.GetSteamID().m_SteamID, hello);
            __result = new NetDataWriter(); __result.Put(frame, 0, frame.Length);
        }
        private static bool Request(ConnectionRequest __0, out ulong __state)
        {
            __state = _steamId; _steamId = 0;
            if (Owner?.ServerActive != true) return true;
            try
            {
                if (!Owner.Mp.Dedicated || !IPAddress.IsLoopback(__0.RemoteEndPoint.Address)) throw new InvalidOperationException("Local bridge only");
                byte[] inner = BridgeProtocol.Unwrap(Owner.Token, __0.Data.GetRemainingBytes(), out ulong id);
                if ((bool)Owner.Mp.Call("BanList", "IsBanned", id)) throw new InvalidOperationException("Banned");
                // Steam identity is established by the gateway's authenticated Steam connection, not the remote packet.
                _steamId = id; __0.Data.SetSource(inner); return true;
            }
            catch
            {
                var rejection = new NetDataWriter(); rejection.Put("DDEN bridge handshake rejected");
                __0.Reject(rejection.Data, 0, rejection.Length, false); return false;
            }
        }
        private static Exception RequestDone(Exception __exception, ulong __state) { _steamId = __state; return __exception; }
        private static void CreatePlayer(ref ulong __1) { if (_steamId != 0) __1 = _steamId; }
        private static void Validate(ref bool __1, ref bool __2)
        { if (_steamId != 0) { __1 = false; __2 = false; } }
        internal static Snapshot Export(MpAdapter mp, int port)
        {
            Capture = new Dictionary<string, string>(); Limit = 8;
            try
            {
                mp.Call("KSteam", "Server_UpdateLobbyData");
                return new Snapshot { Port = port, UtcTicks = DateTime.UtcNow.Ticks, Limit = Limit, Data = Capture };
            }
            finally { Capture = null; }
        }
    }
}
