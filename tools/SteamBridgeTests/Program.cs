using DDEN.SteamBridge;
using LiteNetLib;
using LiteNetLib.Utils;
using Mono.Cecil;
using Newtonsoft.Json;
int count = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); count++; }
void Reject(Action a, string name) { try { a(); } catch { count++; return; } throw new Exception(name); }
foreach (string original in new string[] { null, "", "泷", "AB", "中文昵称", "ValidName" })
{
    string current = original;
    LocalJoinName.Connect(() => current, v => current = v,
        v => System.Text.RegularExpressions.Regex.Replace(v, "[^a-zA-Z0-9_]", ""), () =>
        {
            Check(current.Length >= 3 && current.All(c => c < 128), "local IP validation receives valid name");
            LocalJoinName.BeforeIntroduction();
            Check(current == original, "handshake sees original nickname, not placeholder");
        });
    Check(current == original, "local join preserves original preference");
}
string failedName = "";
Reject(() => LocalJoinName.Connect(() => failedName, v => failedName = v, v => v,
    () => throw new Exception("connection failed")), "local join exception propagated");
Check(failedName == "", "failed join restores nickname");
failedName = "normal"; LocalJoinName.BeforeIntroduction();
Check(failedName == "normal", "ordinary introduction has no pending override");
DDEN.ExAPP.ExText.English=()=>true;
Check(DDEN.ExAPP.ExText.Get("启动服务器")=="Start server","English server UI");
Check(DDEN.ExAPP.ExText.Get("SERVER FILES    ·    1.0.3-beta    ·    本机独立专服").EndsWith("Local dedicated server"),"updated tool version retains English title");
Check(DDEN.ExAPP.ExText.Format("复制 {0}：{1}/{2}","中文目录",3,10)=="Copying 中文目录: 3/10","English progress preserves user data");
Check(DDEN.ExAPP.ExText.Get("专服 QoL 槽位保存完成，旧槽位已保留在 dden-slot-history。").StartsWith("Dedicated QoL slot saved"),"English support log");
Check(DDEN.ExAPP.ExText.Get("同步完成。被替换或移出的文件保留在 sync-history，服务器配置与存档未覆盖。").StartsWith("Sync complete"),"English sync completion log");
DDEN.ExAPP.ExText.English=()=>false;
Check(DDEN.ExAPP.ExText.Get("Start server")=="启动服务器","language switching restores Chinese");
var backlog = new ReliableBacklog();
backlog.Enqueue(new byte[] {1}, 0); backlog.Enqueue(new byte[] {2}, 0);
backlog.Drain(1, _ => false); Check(backlog.Count == 2, "congestion preserves reliable messages");
var sent = new List<byte>(); backlog.Drain(2, b => { sent.Add(b[0]); return true; });
Check(sent.SequenceEqual(new byte[] {1,2}) && backlog.Count == 0, "retry preserves order without duplicates");
backlog.Enqueue(new byte[] {3}, 0); Reject(() => backlog.Drain(16, _ => true), "stalled reliable queue expires");
backlog.Clear(); backlog.Enqueue(new byte[8 * 1024 * 1024], 0);
Reject(() => backlog.Enqueue(new byte[1], 0), "reliable memory bound"); backlog.Clear();
// Exercise the actual adapter against owned transport fixtures, without creating a socket/game.
var adapter = (MpAdapter)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MpAdapter));
typeof(MpAdapter).GetField("Assembly", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(adapter, typeof(Together.Net).Assembly);
Together.Net.Transport = new Together.TransportLiteNetLib(); Together.Net.IsClient = true;
adapter.DisconnectLocal(7790);
Check(Together.Multiplayer.Disconnects == 1 && Together.Net.Transport == null, "closing relay disconnects even connecting local client");
adapter.DisconnectLocal(7790); Check(Together.Multiplayer.Disconnects == 1, "already disconnected stop is idempotent");
Together.Net.Transport = new Together.TransportLiteNetLib { port = 7791 }; adapter.DisconnectLocal(7790);
Check(Together.Multiplayer.Disconnects == 1 && Together.Net.Transport != null, "unrelated port untouched");
Together.Net.Transport = new Together.TransportLiteNetLib { ip = "192.0.2.1" }; adapter.DisconnectLocal(7790);
Check(Together.Multiplayer.Disconnects == 1, "unrelated server untouched");
Together.Net.Transport = new Together.TransportLiteNetLib(); Together.Net.IsClient = false; adapter.DisconnectLocal(7790);
Check(Together.Multiplayer.Disconnects == 1, "dedicated server not shut down");
Together.Net.IsClient = true; Together.Multiplayer.Throw = true;
Reject(() => adapter.DisconnectLocal(7790), "menu return failure surfaced");
Check(Together.Net.Transport == null && Together.Net.Resets == 2, "menu failure still releases network connection");
Together.Multiplayer.Throw = false;
string dir = Path.Combine(Path.GetTempPath(), "dden-bridge-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
RelayLatency.Write(dir,new Dictionary<ulong,int>{{123,87},{124,-1}});
Check(RelayLatency.Read(dir)[123]==87&&!RelayLatency.Read(dir).ContainsKey(124),"relay RTT mailbox and invalid sample filter");
File.WriteAllText(Path.Combine(dir,"latency.json"),JsonConvert.SerializeObject(new RelayLatency {UtcTicks=DateTime.UtcNow.AddSeconds(-7).Ticks,Samples=new(){{123,87}}}));
Check(RelayLatency.Read(dir).Count==0,"stale relay RTT not reused");
var receiveBuffers = new SteamReceiveBuffer();
foreach (LobbyVisibility mode in Enum.GetValues<LobbyVisibility>())
{
    Check(!LobbyPolicy.Allows(mode, false, true, false), "non-member refused " + mode);
    Check(!LobbyPolicy.Allows(mode, true, true, true), "self refused " + mode);
    Check(LobbyPolicy.Allows(mode, true, true, false), "friend member accepted " + mode);
    Check(LobbyPolicy.Allows(mode, true, false, false) == (mode != LobbyVisibility.FriendsOnly), "nonfriend membership policy " + mode);
}
Check(!LobbyPolicy.Allows((LobbyVisibility)99, true, true, false), "unknown visibility refused");
for (int n = 1; n <= 32; n++) Check(receiveBuffers.ForCount(n).Length == n, "Steam exact receive count " + n);
Check(ReferenceEquals(receiveBuffers.ForCount(8), receiveBuffers.ForCount(8)), "receive buffer reused");
Check(receiveBuffers.ForCount(1).Length == 1 && receiveBuffers.ForCount(32).Length == 32 && receiveBuffers.ForCount(8).Length == 8, "changing receive budgets");
Reject(() => receiveBuffers.ForCount(0), "zero receive rejected");
Reject(() => receiveBuffers.ForCount(33), "oversized receive rejected");
// Inspect the installed wrapper rather than invoking it: its availability check calls native Steam first.
using (var sdk = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "CasualtiesUnknown_Data/Managed/com.rlabrecque.steamworks.net.dll")))
{
    var receive = sdk.MainModule.Types.Single(t => t.FullName == "Steamworks.SteamNetworkingSockets").Methods.Single(m => m.Name == "ReceiveMessagesOnConnection");
    Check(receive.Body.Instructions.Any(i => i.Operand is string s && s.Contains("ppOutMessages must be the same size as nMaxMessages")), "installed SDK exact-length guard");
}
byte[] token = BridgeProtocol.LoadToken(dir);
Check(token.SequenceEqual(BridgeProtocol.LoadToken(dir)), "stable pairing");
byte[] payload = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();
byte[] frame = BridgeProtocol.Wrap(token, 76561190000000001, payload);
Check(BridgeProtocol.Unwrap(token, frame, out ulong id).SequenceEqual(payload) && id == 76561190000000001, "identity and exact bytes");
byte[] namedFrame = BridgeProtocol.Wrap(token, id, payload, "玩家<color=red>\n名");
Check(BridgeProtocol.Unwrap(token, namedFrame, out ulong namedId, out string persona).SequenceEqual(payload) && namedId == id && persona == "玩家＜color=red＞名", "persona and exact payload");
Check(BridgeProtocol.DisplayName(id, " \n") == id.ToString(), "empty persona fallback");
Check(BridgeProtocol.DisplayName(id, new string('a', 63) + "😀").Length == 63, "surrogate truncation safe");
Check(BridgeProtocol.DisplayName(id, new string('中', 300)).Length == 64, "bounded persona");
Reject(() => BridgeProtocol.Unwrap(token, namedFrame.Take(50).ToArray(), out _), "truncated persona");
Reject(() => BridgeProtocol.Unwrap(token, namedFrame.Concat(new byte[1]).ToArray(), out _), "v2 trailing bytes");
byte[] invalidName = (byte[])namedFrame.Clone(); invalidName[48] = 255;
Reject(() => BridgeProtocol.Unwrap(token, invalidName, out _), "invalid UTF8");
Check(BridgeProtocol.PersistentId(id) == "STEAM_76561190000000001", "canonical MP Steam save key");
byte[] badToken = (byte[])token.Clone(); badToken[0] ^= 1;
Reject(() => BridgeProtocol.Unwrap(badToken, frame, out _), "wrong token");
Reject(() => BridgeProtocol.Unwrap(token, frame.Concat(new byte[1]).ToArray(), out _), "trailing injection");
Reject(() => BridgeProtocol.Unwrap(token, frame.Take(47).ToArray(), out _), "truncated header");
Reject(() => BridgeProtocol.Wrap(token, 0, payload), "zero identity");
Reject(() => BridgeProtocol.Wrap(token, 1, new byte[BridgeProtocol.MaxHello + 1]), "oversized hello");
for (int i = 0; i < 48; i++)
{
    byte[] mutation = (byte[])frame.Clone(); mutation[i] ^= 0x80;
    if (i >= 36 && i < 44) continue; // Identity is supplied by the trusted authenticated gateway, not an HMAC field.
    Reject(() => BridgeProtocol.Unwrap(token, mutation, out _), "header corruption " + i);
}
BridgeProtocol.SaveSnapshot(dir, new Snapshot { Port = 7790, UtcTicks = DateTime.UtcNow.Ticks, Limit = 8, Data = new() { ["COOP_MOD_VERSION"] = "fixture" } });
var personaServer = new PersonaExchange(); var personaGateway = new PersonaExchange();
var knownNames = new Dictionary<ulong, string>(); var errors = new List<string>(); int lookups = 0;
DateTime clock = DateTime.UtcNow;
void ServerTick(int seconds) => personaServer.Server(dir, clock.AddSeconds(seconds), (key, value) => knownNames[key] = value, errors.Add);
void GatewayTick(int seconds, string name) => personaGateway.Gateway(dir, clock.AddSeconds(seconds), () => { lookups++; return new() { [77] = name, [88] = "[unknown]" }; }, errors.Add, 77);
ServerTick(0); string requestFile = Path.Combine(dir, "personas-request.json"); string replyFile = Path.Combine(dir, "personas-reply.json");
string firstRequest = File.ReadAllText(requestFile); ServerTick(1);
Check(File.ReadAllText(requestFile) == firstRequest, "persona requests throttled");
GatewayTick(2, "本机中文"); ServerTick(3);
Check(knownNames[77] == "本机中文" && !knownNames.ContainsKey(88), "bridge supplies server personas and filters unknown");
Check(personaServer.OwnerSteamId == 77, "dedicated save owner supplied by playing Steam process");
GatewayTick(4, "重复"); Check(lookups == 1, "request answered once");
ServerTick(20); Check(File.ReadAllText(requestFile) != firstRequest, "expired information requests refresh");
GatewayTick(21, "????"); ServerTick(22);
Check(knownNames[77] == "本机中文", "bad Steam response retains last good name");
personaServer.Needed = true; ServerTick(25); GatewayTick(26, "更新中文"); ServerTick(27);
Check(knownNames[77] == "更新中文", "explicit invalidation requests and accepts replacement");
personaServer.Needed = true; ServerTick(31); string pendingRequest = File.ReadAllText(requestFile); ServerTick(37);
Check(File.ReadAllText(requestFile) != pendingRequest && knownNames[77] == "更新中文", "unanswered request retries without erasing name");
File.WriteAllText(replyFile, "malformed reply"); ServerTick(43); GatewayTick(44, "恢复中文"); ServerTick(45);
Check(knownNames[77] == "恢复中文", "malformed reply recovers through new request");
Check(errors.Count == 0, "persona exchange completed without errors");
Check(BridgeProtocol.ReadSnapshot(dir, 7790).Limit == 8, "fresh server snapshot");
var cachedSnapshot = BridgeProtocol.ReadSnapshot(dir, 7790);
using (var lockedSnapshot = new FileStream(Path.Combine(dir,"server.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    Check(ReferenceEquals(BridgeProtocol.RefreshSnapshot(dir,7790,cachedSnapshot), cachedSnapshot), "sharing violation retains fresh snapshot");
    cachedSnapshot.UtcTicks = DateTime.UtcNow.AddSeconds(-16).Ticks;
    Reject(() => BridgeProtocol.RefreshSnapshot(dir,7790,cachedSnapshot), "expired cache does not hide server loss");
}
using (var readerLease = new FileStream(Path.Combine(dir,"server.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
{
    BridgeProtocol.SaveSnapshot(dir,new Snapshot { Port=7790, UtcTicks=DateTime.UtcNow.Ticks, Limit=8, Data=new() { ["COOP_MOD_VERSION"]="fixture" } });
    Check(BridgeProtocol.ReadSnapshot(dir,7790).Limit==8,"snapshot replacement works with shared reader");
}
Reject(() => BridgeProtocol.ReadSnapshot(dir, 7791), "wrong server port");
BridgeProtocol.SaveSnapshot(dir, new Snapshot { Port = 7790, UtcTicks = DateTime.UtcNow.AddMinutes(-1).Ticks, Data = new() { ["COOP_MOD_VERSION"] = "fixture" } });
Reject(() => BridgeProtocol.ReadSnapshot(dir, 7790), "stale server snapshot");
if (!args.Contains("--skip-loopback"))
{
// Real installed LiteNetLib loopback: distinct remote players, fragmented payloads, reply routing and disconnect.
// The connect request must fit one datagram. Fragmentation is tested after connection.
var hello = payload[..128];
var serverEvents = new EventBasedNetListener(); var server = new NetManager(serverEvents) { AutoRecycle = true };
var identities = new Dictionary<int, ulong>(); var received = new Dictionary<ulong, List<byte[]>>();
serverEvents.ConnectionRequestEvent += request =>
{
    try { var intro = BridgeProtocol.Unwrap(token, request.Data.GetRemainingBytes(), out ulong steam); Check(intro.SequenceEqual(hello), "exact handshake payload"); var peer = request.Accept(); identities[peer.Id] = steam; received[steam] = new(); }
    catch (Exception error) { Console.WriteLine("Handshake error: " + error); request.Reject(); }
};
serverEvents.NetworkReceiveEvent += (peer, reader, channel, delivery) =>
{
    byte[] data = reader.GetRemainingBytes(); received[identities[peer.Id]].Add(data); peer.Send(data, DeliveryMethod.ReliableOrdered);
};
var replies = new[] { new List<byte[]>(), new List<byte[]>() }; var clients = new List<NetManager>(); var peers = new List<NetPeer>();
Check(server.Start(System.Net.IPAddress.Loopback, System.Net.IPAddress.IPv6Loopback, 0), "loopback bind");
Console.WriteLine("Loopback test port: " + server.LocalPort);
serverEvents.NetworkErrorEvent += (endpoint,error) => Console.WriteLine("server network error " + error);
try
{
    for (int i = 0; i < 2; i++)
    {
        int slot = i; var events = new EventBasedNetListener(); var client = new NetManager(events) { AutoRecycle = true };
        events.NetworkReceiveEvent += (peer, reader, channel, delivery) => replies[slot].Add(reader.GetRemainingBytes());
        events.PeerDisconnectedEvent += (peer,info) => Console.WriteLine("local test disconnect " + info.Reason);
        Check(client.Start(), "client bind"); clients.Add(client);
        var writer = new NetDataWriter(); byte[] intro = BridgeProtocol.Wrap(token, (ulong)(100 + i), hello); writer.Put(intro, 0, intro.Length);
        peers.Add(client.Connect("127.0.0.1", server.LocalPort, writer));
    }
    void Pump(Func<bool> done)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && timer.ElapsedMilliseconds < 5000) { server.PollEvents(); foreach (var c in clients) c.PollEvents(); Thread.Sleep(2); }
        Check(done(), "bounded loopback completion");
    }
    Pump(() => peers.All(p => p.ConnectionState == ConnectionState.Connected));
    for (int n = 0; n < 4; n++) for (int i = 0; i < 2; i++)
    { byte[] bytes = Enumerable.Repeat((byte)(10 * i + n), 32000 + n).ToArray(); peers[i].Send(bytes, DeliveryMethod.ReliableOrdered); }
    Pump(() => replies.All(r => r.Count == 4));
    for (int i = 0; i < 2; i++) for (int n = 0; n < 4; n++)
    { Check(replies[i][n].Length == 32000 + n && replies[i][n].All(b => b == 10 * i + n), "separate ordered fragmented reply"); }
    Check(received[100].Count == 4 && received[101].Count == 4, "separate identities");
    peers[0].Disconnect(); Pump(() => server.ConnectedPeersCount == 1); Check(peers[1].ConnectionState == ConnectionState.Connected, "one disconnect preserves other");
}
finally { foreach (var client in clients) client.Stop(); server.Stop(); }
}
string game = args[0];
using var mp = AssemblyDefinition.ReadAssembly(Path.Combine(game, "BepInEx/plugins/Together/CasualtiesMP.dll"));
string mpMvid = mp.MainModule.Mvid.ToString("D");
string reviewed = TogetherContracts.ReviewedVersion(mpMvid);
Check(reviewed != null && reviewed == mp.Name.Version.ToString(3),
    $"Unreviewed or mismatched Together bridge build {mp.Name.Version} (MVID {mpMvid})");
Check(TogetherContracts.ReviewedVersion("b3b58466-cc0d-42b6-910c-d744dd135db2") == "5.5.5"
    && TogetherContracts.ReviewedVersion("bc7fb9ce-a635-410e-87b8-006459d9580a") == "5.5.6"
    && TogetherContracts.ReviewedVersion("a7ff0e26-0642-4ca2-92d6-660abe5130ce") == "5.5.8"
    && TogetherContracts.ReviewedVersion("d98d46bf-d556-4f1d-8163-0a97ad081a09") == "5.5.9"
    && TogetherContracts.ReviewedVersion("471e82bf-11b1-410d-b252-0ec5f1c422ec") == "5.5.11"
    && TogetherContracts.ReviewedVersion(System.Guid.NewGuid().ToString()) == null, "only audited MP binaries accepted");
if (reviewed == "5.5.11") TogetherContracts.Check5511(mp.MainModule, Check);
Console.WriteLine($"Together bridge contract checks: {reviewed} ({mpMvid})");
TypeDefinition T(string name) => mp.MainModule.Types.Single(t => t.FullName == "Together." + name);
foreach (var pair in new[] { ("BasePlayer","ServerCreatePlayer"), ("Net","ValidateNewClientHandshake"), ("Multiplayer","GetClientConnectIntroductionPacket"), ("Multiplayer","GetModGUIDs"), ("KSteam","CheckSteam"), ("KSteam","Server_UpdateLobbyData"), ("TransportLiteNetLib","OnWantToConnect"), ("TransportSteamworks","OnWantToHostLobby"), ("TransportSteamworks","OnWantToJoinLobby") })
    Check(T(pair.Item1).Methods.Count(m => m.Name == pair.Item2) == 1, "unique integration entry " + pair.Item2);
foreach (string name in new[] { "OnLobbyEnter", "OnLobbyDataUpdate", "OnLobbyChatUpdate", "OnLobbyChatMsg", "OnLobbyKicked", "OnLobbyGameCreated", "UpdateRichPresence", "OnGameLobbyJoinRequested", "OnGameRichPresenceJoinRequested" })
    Check(T("KSteam").Methods.Count(m => m.Name == name) == 1, "callback guard " + name);
Check(T("TransportLiteNetLib").Methods.Single(m => m.Name.EndsWith(".OnConnectionRequest")).Parameters.Single().ParameterType.FullName == "LiteNetLib.ConnectionRequest", "handshake hook shape");
Check(T("BasePlayer").Methods.Single(m => m.Name == "ServerCreatePlayer").Parameters[1].ParameterType.FullName == "System.UInt64", "Steam identity argument");
Check(T("Multiplayer").Methods.Single(m => m.Name == "GetModGUIDs").ReturnType.FullName == "System.String[]", "mod-list filter shape");
Check(T("Multiplayer").Methods.Single(m => m.Name == "GetClientConnectIntroductionPacket").ReturnType.FullName == "LiteNetLib.Utils.NetDataWriter", "introduction shape");
Check(T("ScavPlayer").Methods.Count(m => m.Name == "GetPersistentId") == 1, "unique save identity hook");
Check(T("ScavPlayer").Fields.Single(f => f.Name == "SteamId").FieldType.FullName == "System.UInt64", "save identity field");
Check(T("UIMainMenu").Fields.Single(f => f.Name == "_USE_STEAM_MENU").FieldType.FullName == "System.Boolean", "local menu toggle contract");
Check(T("UIMainMenu").Methods.Single(m => m.Name == "_GUI__DirectConnect").Parameters.Single().ParameterType.FullName == "UnityEngine.Rect", "local menu drawing contract");
using var plugin = AssemblyDefinition.ReadAssembly(Path.GetFullPath("src/DDEN.ExAPP/DDEN.ServerManager/SteamBridge/bin/Release/DDEN.SteamBridge.dll"));
Check(!plugin.MainModule.AssemblyReferences.Any(a => a.Name == "CasualtiesMP"), "no MP hard reference");
string qolPath = Path.Combine(game, "BepInEx/plugins/QoL.Unknown.dll");
if (!File.Exists(qolPath)) qolPath = Path.Combine(game, "BepInEx/plugins/QoL Unknown.dll");
if (!File.Exists(qolPath)) qolPath = Path.Combine(game, "BepInEx/plugins/QoL Unknown 1.1.5 - 实验剪切版.dll");
qolPath = Environment.GetEnvironmentVariable("CUMOD_QOL_PATH") ?? qolPath;
using (var qol = AssemblyDefinition.ReadAssembly(qolPath))
{
    string qolMvid = qol.MainModule.Mvid.ToString("D");
    foreach (var contract in QolContracts.Inspect(qol.MainModule))
        Check(contract.Found, "QoL contract " + contract.Name);
    Console.WriteLine(DDEN.ServerManager.Support.QolBuildValidator.ReviewedQolBuild(qolMvid)
        ? "Reviewed QoL build " + qolMvid : "QoL contract fallback for unreviewed MVID " + qolMvid);
    var compat = qol.MainModule.Types.Single(t => t.FullName == "QoL_Unknown.MultiplayerCompat");
    Check(compat.Methods.Single(m => m.Name == "TeleportClientsToHostAfterDelay").Parameters.Single().ParameterType.FullName == "System.Single", "QoL delayed regroup scheduling signature");
    var regroup = compat.Methods.Single(m => m.Name == "TryTeleportClientsToHost");
    Check(regroup.IsStatic && regroup.IsPrivate && regroup.Parameters.Count == 0 && regroup.ReturnType.FullName == "System.Void", "QoL actual regroup signature");
    foreach (var item in new[] { ("SaveSaveMenuPatcher", "DoSaveCore"), ("SaveSaveMenuPatcher", "DoLoadCore"), ("SaveSaveMenuPatcher", "get_SaveFolder"), ("SaveSaveMenuPatcher", "RefreshSlots"), ("MultiplayerSaveBundle", "StageSingleplayerSlotAsHostBundle"), ("MultiplayerCompat", "TryGetExpectedHostPersistentPlayerId") })
        Check(qol.MainModule.Types.Single(t => t.FullName == "QoL_Unknown." + item.Item1).Methods.Count(m => m.Name == item.Item2) == 1, "QoL integration entry " + item.Item2);
    foreach (var item in new[] { ("MultiplayerCompat", "TryCaptureHostWorldgenState"), ("TimerMenuPatcher", "GetIGT"), ("TimerMenuPatcher", "GetRTA"), ("ModManagementSettings", "CaptureLoadedMods") })
        Check(qol.MainModule.Types.Single(t => t.FullName == "QoL_Unknown." + item.Item1).Methods.Count(m => m.Name == item.Item2 && m.IsStatic) == 1, "dedicated metadata entry " + item.Item2);
    foreach (var item in new[] { ("SeedManager", "InputString"), ("SeedManager", "CurrentSeed"), ("SeedManager", "SeedFormatVersion"), ("SaveSystemPatcher", "LoadedFromMenu") })
    {
        var type = qol.MainModule.Types.Single(t => t.FullName == "QoL_Unknown." + item.Item1);
        Check(type.Fields.Any(f => f.Name == item.Item2 && f.IsStatic) || type.Properties.Any(p => p.Name == item.Item2 && p.GetMethod.IsStatic), "dedicated metadata value " + item.Item2);
    }
}
Check(T("ScavPlayer").Properties.Any(p => p.Name == "IsLocal"), "dedicated remote-role property");
Check(T("PlayerCheckpoint").Methods.Single(m => m.Name == "WriteOne").Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "Together.ScavPlayer", "System.Boolean" }), "per-player checkpoint signature");
Check(T("PlayerCheckpoint").Methods.Single(m => m.Name == "WriteRules").Parameters.Single().ParameterType.FullName == "System.Boolean", "rules checkpoint signature");
Check(T("SaveSystem_LoadGame_MultiplayerPatch").Fields.Any(f => f.Name == "force" && f.IsStatic), "forced character load flag");
Check(T("SaveSystem_LoadGame_MultiplayerPatch").Methods.Single(m => m.Name == "Prefix").Parameters.Single().ParameterType.FullName == "System.Boolean&", "root load state signature");
Check(T("ServerMain").Methods.Count(m => m.Name == "FixedUpdate") == 1, "dedicated dummy cleanup entry");
Check(T("ScavPlayer").Fields.Any(f => f.Name == "body") && T("ScavPlayer").Fields.Any(f => f.Name == "ClientIdToPlayerDict"), "dedicated save body lookup contract");
using (var support = AssemblyDefinition.ReadAssembly(Path.GetFullPath("src/DDEN.ExAPP/DDEN.ServerManager/Support/bin/Release/DDEN.ServerManager.Support.dll")))
    Check(!support.MainModule.AssemblyReferences.Any(a => a.Name == "CasualtiesMP" || a.Name.Contains("QoL")), "dedicated adapter has no MP or QoL hard reference");
Console.WriteLine($"PASS {count} bridge checks; loopback {(args.Contains("--skip-loopback") ? "SKIPPED (environment blocks UDP)" : "exercised")}; no Steam API/game started.");

namespace Together
{
    public sealed class TransportLiteNetLib { public string ip = "127.0.0.1"; public int port = 7790; public LiteNetLib.NetPeer CLIENT_PEER => null; }
    public static class Net
    {
        public static object Transport; public static bool IsClient; public static int Resets;
        public static void ShutdownReset() { Resets++; Transport = null; }
    }
    public static class Multiplayer
    {
        public static int Disconnects; public static bool Throw;
        public static void ShutdownNetwork() { Disconnects++; if (Throw) throw new InvalidOperationException("fixture menu failure"); Net.ShutdownReset(); }
    }
}
