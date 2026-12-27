using Mono.Cecil;

// Offline audit for the Steam bridge and dedicated save hooks. This does not
// authorize any runtime patch or certify a Together/LES version pair.
internal static class TogetherContracts
{
    internal static string ReviewedVersion(string mvid) => mvid switch
    {
        "b3b58466-cc0d-42b6-910c-d744dd135db2" => "5.5.5",
        "bc7fb9ce-a635-410e-87b8-006459d9580a" => "5.5.6",
        "a7ff0e26-0642-4ca2-92d6-660abe5130ce" => "5.5.8",
        "d98d46bf-d556-4f1d-8163-0a97ad081a09" => "5.5.9",
        "471e82bf-11b1-410d-b252-0ec5f1c422ec" => "5.5.11",
        _ => null
    };

    internal static void Check5511(ModuleDefinition mp, Action<bool, string> check)
    {
        void Method(string owner, string name, bool isStatic, string result, params string[] args)
        {
            var methods = mp.GetType("Together." + owner)?.Methods.Where(m => m.Name == name).ToArray();
            check(methods?.Length == 1 && methods[0].IsStatic == isStatic && methods[0].HasBody
                && !methods[0].HasGenericParameters && methods[0].ReturnType.FullName == result
                && methods[0].Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(args),
                $"Together 5.5.11 signature mismatch: {owner}.{name} (MVID {mp.Mvid})");
        }

        Method("BasePlayer", "ServerCreatePlayer", true, "Together.BasePlayer", "System.String", "System.UInt64", "Together.Color24", "System.Boolean");
        Method("Net", "ValidateNewClientHandshake", true, "System.Boolean", "LiteNetLib.Utils.NetDataReader",
            "System.Boolean", "System.Boolean", "Together.Multiplayer/IntroductionPlayerInfo&", "System.String&", "System.UInt64");
        Method("Multiplayer", "GetClientConnectIntroductionPacket", true, "LiteNetLib.Utils.NetDataWriter", "LiteNetLib.Utils.NetDataWriter");
        Method("Multiplayer", "GetModGUIDs", true, "System.String[]");
        Method("Multiplayer", "SanitizeTextInput", true, "System.String", "System.String");
        Method("TransportLiteNetLib", "LiteNetLib.INetEventListener.OnConnectionRequest", false, "System.Void", "LiteNetLib.ConnectionRequest");
        Method("TransportLiteNetLib", "OnWantToConnect", true, "System.Boolean", "System.String", "Together.Net/NetType");
        Method("TransportSteamworks", "OnWantToHostLobby", true, "System.Boolean", "Together.Net/NetType", "Steamworks.ELobbyType");
        Method("TransportSteamworks", "OnWantToJoinLobby", true, "System.Boolean", "System.UInt64");
        Method("UIMainMenu", "_GUI__DirectConnect", true, "System.Void", "UnityEngine.Rect");
        Method("ScavPlayer", "ApplyNameAndColor", false, "System.Void", "System.String", "Together.Color24");
        Method("ScavPlayer", "GetPersistentId", false, "System.String");
        Method("KSteam", "GetSteamUsername", true, "System.String", "System.UInt64", "System.Boolean");
        Method("KSteam", "UpdateRichPresence", true, "System.Void");
        foreach (string callback in new[] { "LobbyEnter", "LobbyDataUpdate", "LobbyChatUpdate", "LobbyChatMsg",
            "LobbyKicked", "LobbyGameCreated", "GameLobbyJoinRequested", "GameRichPresenceJoinRequested" })
            Method("KSteam", "On" + callback, true, "System.Void", "Steamworks." + callback + "_t");
        Method("ServerMain", "SecondUpdateSyncClients", false, "System.Void");
        Method("ServerMain", "FixedUpdate", false, "System.Void");
        Method("PlayerCheckpoint", "WriteOne", true, "System.Void", "Together.ScavPlayer", "System.Boolean");
        Method("PlayerCheckpoint", "WriteRules", true, "System.Void", "System.Boolean");
        Method("SaveSystem_LoadGame_MultiplayerPatch", "Prefix", true, "System.Boolean", "System.Boolean&");
        Method("CharacterSelectWait", "OnStartOrLoadClicked", true, "System.Void", "System.Boolean");
        Method("CharacterSelectWait", "HostBeginLoadRun", true, "System.Void");
        Method("CharacterSelectWait", "HostContinueDirectly", true, "System.Void");
        Method("LobbyHostTransfer", "AllowRun", true, "System.Boolean", "System.Boolean");
    }
}
