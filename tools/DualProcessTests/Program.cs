using DDEN.DualProcess.Isolation;
using DdenDualProcess;
using Mono.Cecil;
using Mono.Cecil.Cil;

int checks = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
void Refuses(Action action, string name) { try { action(); } catch { checks++; return; } throw new Exception(name); }
ServerFiles.CheckServerPath(@"E:\DDEN Server\server"); Check(true,"ASCII server path accepts spaces");
Refuses(()=>ServerFiles.CheckServerPath(@"E:\游戏\DDEN\server"),"Chinese ancestor rejected");
Refuses(()=>ServerFiles.CheckServerPath(@"E:\DDEN\服务器"),"Chinese server folder rejected");
string root = Path.Combine(Path.GetTempPath(), "dden-dual-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Refuses(()=>BridgeSetup.KillServer(root),"kill refuses unmarked folder before process lookup");
Refuses(()=>BridgeSetup.KillServer(""),"kill refuses empty target");
string a = Path.Combine(root, "a"), b = Path.Combine(root, "b");
Directory.CreateDirectory(a); Directory.CreateDirectory(b);
ProfileRuntime.Initialize(a);
ProfileRuntime.SetInt("int", 42); ProfileRuntime.SetFloat("float", 1.25f); ProfileRuntime.SetString("str", "中文<&>"); ProfileRuntime.Save();
ProfileRuntime.Initialize(b); Check(!ProfileRuntime.HasKey("int"), "profiles separate");
ProfileRuntime.SetInt("int", 99); ProfileRuntime.Save();
ProfileRuntime.Initialize(a); Check(ProfileRuntime.GetInt("int") == 42, "int roundtrip");
Check(ProfileRuntime.GetFloat("float") == 1.25f, "float roundtrip");
Check(ProfileRuntime.GetString("str") == "中文<&>", "xml roundtrip");
Check(ProfileRuntime.GetString("int", "default") == "default", "typed default");
ProfileRuntime.DeleteKey("int"); ProfileRuntime.Save(); ProfileRuntime.Initialize(a); Check(!ProfileRuntime.HasKey("int"), "delete persisted");
ProfileRuntime.DeleteAll(); ProfileRuntime.Save(); ProfileRuntime.Initialize(a); Check(!ProfileRuntime.HasKey("str"), "clear persisted");
string game = args[0];
using (var core = AssemblyDefinition.ReadAssembly(Path.Combine(game, "CasualtiesUnknown_Data/Managed/UnityEngine.CoreModule.dll")))
{
    Patcher.Rewrite(core);
    var methods = core.MainModule.Types.Single(t => t.FullName == "UnityEngine.PlayerPrefs").Methods.Where(m => m.IsStatic)
        .Append(core.MainModule.Types.Single(t => t.FullName == "UnityEngine.Application").Methods.Single(m => m.Name == "get_persistentDataPath")).ToArray();
    Check(methods.Length == 17, "all entry points");
    foreach (var method in methods)
    {
        Check(!method.IsInternalCall && method.HasBody, "managed body " + method.Name);
        Check(method.Body.Instructions.Single(i => i.OpCode == OpCodes.Call).Operand is MethodReference m && m.DeclaringType.FullName == typeof(ProfileRuntime).FullName, "redirect " + method.Name);
    }
    using var stream = new MemoryStream(); core.Write(stream); stream.Position = 0;
    using var readback = AssemblyDefinition.ReadAssembly(stream); Check(readback.Name.Name == core.Name.Name, "Cecil roundtrip");
    core.Name.Name = "UnknownEngine";
    Refuses(() => Patcher.Rewrite(core), "unknown engine refused");
    core.Name.Name = "UnityEngine.CoreModule";
    core.MainModule.GetType("UnityEngine.PlayerPrefs").Methods.First(m => m.IsStatic).Name = "UnknownPreference";
    Refuses(() => Patcher.Rewrite(core), "unknown PlayerPrefs method refused");
}
using (var isolation = AssemblyDefinition.ReadAssembly(typeof(ProfileRuntime).Assembly.Location))
    Check(!isolation.MainModule.AssemblyReferences.Any(r => r.Name.StartsWith("Unity") || r.Name.Contains("Harmony")), "preloader cold dependency graph");
var session = new Session(game, Path.Combine(root, "copies"), 7790, typeof(ProfileRuntime).Assembly.Location);
foreach (string role in new[] { "server", "client" })
{
    var info = session.StartInfo(role);
    Check(info.ArgumentList.Contains("--mp-nosteam") && info.ArgumentList.Contains("127.0.0.1:7790"), "loopback " + role);
    Check(info.ArgumentList.Contains(role == "server" ? "--mp-startserver" : "--mp-startclient"), "role " + role);
    Check(info.Environment["DDEN_DUAL_PROCESS"] == "1" && !info.UseShellExecute, "opt in " + role);
    Check(info.WorkingDirectory == session.Folder(role), "working directory " + role);
}
Refuses(() => new Session(game, Path.Combine(game, "child"), 7790, "x"), "nested destination");
Refuses(() => new Session(game, game, 7790, "x"), "equal destination");
Refuses(() => new Session(game, root, 0, "x"), "invalid port");
// Exercise real copy policy using tiny fixtures, never commercial game copies or launches.
string fake = Path.Combine(root, "fake");
foreach (string file in new[] { "CasualtiesUnknown.exe", "UnityPlayer.dll", "winhttp.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/plugins/Together/CasualtiesMP.dll", "BepInEx/patchers/old.dll", "BepInEx/cache/old.dll", "Player.log" })
{ string p = Path.Combine(fake, file); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, "fixture"); }
File.WriteAllText(Path.Combine(fake, "doorstop_config.ini"), "[General]\nenabled=false\ntarget_assembly=elsewhere\n");
var copy = new Session(fake, Path.Combine(root, "prepared"), 7790, typeof(ProfileRuntime).Assembly.Location);
copy.Prepare(_ => { });
foreach (string role in new[] { "server", "client" })
{
    Check(File.Exists(Path.Combine(copy.Folder(role), "BepInEx/patchers/DDEN.DualProcess.Isolation.dll")), "own patcher " + role);
    Check(!File.Exists(Path.Combine(copy.Folder(role), "BepInEx/patchers/old.dll")), "old patcher excluded " + role);
    Check(!File.Exists(Path.Combine(copy.Folder(role), "Player.log")), "old log excluded " + role);
    Check(File.Exists(Path.Combine(copy.Folder(role), "BepInEx/plugins/Together/CasualtiesMP.dll")), "plugins retained " + role);
}
Check(File.ReadAllText(Path.Combine(fake, "doorstop_config.ini")).Contains("enabled=false"), "original config untouched");
Refuses(() => copy.Prepare(_ => { }), "existing copy refused");
string installedIsolation = Path.Combine(copy.Folder("server"), "BepInEx/patchers/DDEN.DualProcess.Isolation.dll");
string readyMarker = Path.Combine(copy.Folder("server"), "DDEN-Profile/isolation-ready.txt");
File.WriteAllText(installedIsolation, "older build"); File.WriteAllText(readyMarker, "old readiness");
using (var held = new FileStream(installedIsolation, FileMode.Open, FileAccess.Read, FileShare.Read))
    Refuses(() => copy.ValidateRole("server"), "locked isolation replacement refused");
Check(File.ReadAllText(installedIsolation) == "older build" && File.Exists(readyMarker), "failed isolation replacement preserves prior files");
using (var held = new FileStream(Path.Combine(copy.Folder("server"), "DDEN-Profile/instance.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    Refuses(() => copy.ValidateRole("server"), "running profile cannot update isolation");
copy.ValidateRole("server");
Check(File.ReadAllBytes(installedIsolation).SequenceEqual(File.ReadAllBytes(typeof(ProfileRuntime).Assembly.Location)), "existing copy isolation upgraded");
Check(!File.Exists(readyMarker), "readiness renewed on next launch");
File.Delete(installedIsolation); copy.ValidateRole("server");
Check(File.Exists(installedIsolation), "missing isolation repaired");
Check(Directory.GetFiles(Path.GetDirectoryName(installedIsolation)!, "*.tmp").Length == 0, "isolation staging cleaned");
string managedRoot = Path.Combine(root, "server-only");
var manager = new ServerFiles(fake, managedRoot, typeof(ProfileRuntime).Assembly.Location);
Directory.CreateDirectory(Path.Combine(fake, "BepInEx/config"));
File.WriteAllText(Path.Combine(fake, "BepInEx/config/test.cfg"), "client config");
File.WriteAllText(Path.Combine(fake, "old-mod.dll"), "old mod");
manager.Create(_ => { });
Check(!Directory.Exists(Path.Combine(managedRoot, "client")), "server-only creation");
string server = manager.Server;
File.WriteAllText(Path.Combine(server, "BepInEx/config/test.cfg"), "server config");
File.WriteAllText(Path.Combine(server, "DDEN-Profile/world.save"), "precious save");
File.WriteAllText(Path.Combine(fake, "CasualtiesUnknown.exe"), "game update");
File.WriteAllText(Path.Combine(fake, "BepInEx/plugins/Together/CasualtiesMP.dll"), "mod update");
File.WriteAllText(Path.Combine(fake, "new-mod.dll"), "new mod");
File.Delete(Path.Combine(fake, "old-mod.dll"));
manager.Sync(_ => { });
Check(File.ReadAllText(Path.Combine(server, "CasualtiesUnknown.exe")) == "game update", "game sync");
Check(File.ReadAllText(Path.Combine(server, "BepInEx/plugins/Together/CasualtiesMP.dll")) == "mod update", "mod sync");
Check(File.Exists(Path.Combine(server, "new-mod.dll")), "new mod sync");
Check(!File.Exists(Path.Combine(server, "old-mod.dll")), "removed mod retired");
Check(Directory.GetFiles(Path.Combine(managedRoot, "sync-history"), "old-mod.dll", SearchOption.AllDirectories).Length == 1, "removed mod recoverable");
Check(File.ReadAllText(Path.Combine(server, "BepInEx/config/test.cfg")) == "server config", "server settings preserved");
Check(File.ReadAllText(Path.Combine(server, "DDEN-Profile/world.save")) == "precious save", "server save preserved");
Check(File.ReadAllText(Path.Combine(fake, "BepInEx/config/test.cfg")) == "client config", "client settings untouched");
int histories = Directory.GetDirectories(Path.Combine(managedRoot, "sync-history")).Length;
File.WriteAllText(Path.Combine(server, "BepInEx/patchers/DDEN.DualProcess.Isolation.dll"), "old sync build");
manager.Sync(_ => { }); Check(Directory.GetDirectories(Path.Combine(managedRoot, "sync-history")).Length == histories, "idempotent sync");
Check(File.ReadAllBytes(Path.Combine(server, "BepInEx/patchers/DDEN.DualProcess.Isolation.dll")).SequenceEqual(File.ReadAllBytes(typeof(ProfileRuntime).Assembly.Location)), "no-change sync updates isolation");
using (var held = new FileStream(Path.Combine(server, "DDEN-Profile/instance.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    Refuses(() => manager.Sync(_ => { }), "running server refused");
File.WriteAllText(Path.Combine(server, "new-mod.dll"), "server customization");
File.WriteAllText(Path.Combine(fake, "new-mod.dll"), "client new version");
File.WriteAllText(Path.Combine(server,"untracked-extra.dll"),"stale mod");
manager.Sync(_ => { });
Check(File.ReadAllText(Path.Combine(server, "new-mod.dll")) == "client new version", "modified server aligned to client hash");
Check(!File.Exists(Path.Combine(server,"untracked-extra.dll")),"untracked extra removed from server");
Check(Directory.GetFiles(Path.Combine(managedRoot,"sync-history"),"untracked-extra.dll",SearchOption.AllDirectories).Length==1,"untracked extra retained in history");
File.WriteAllText(Path.Combine(fake, "a-added.dll"), "new file before failing move");
File.WriteAllText(Path.Combine(fake, "new-mod.dll"), "another update");
using (var held = new FileStream(Path.Combine(server, "new-mod.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
    Refuses(() => manager.Sync(_ => { }), "locked commit rolls back");
Check(!File.Exists(Path.Combine(server, "a-added.dll")), "rollback removes applied addition");
Check(File.ReadAllText(Path.Combine(server, "new-mod.dll")) == "client new version", "rollback retains prior file");
Check(!File.Exists(Path.Combine(managedRoot, "sync-pending.txt")), "rollback clears pending only after success");
manager.Sync(_ => { }); Check(File.Exists(Path.Combine(server, "a-added.dll")), "retry after rollback");
File.WriteAllText(Path.Combine(managedRoot, "sync-pending.txt"), "interrupted");
Refuses(() => manager.Sync(_ => { }), "interrupted transaction refused");
File.Delete(Path.Combine(managedRoot, "sync-pending.txt"));
File.WriteAllText(Path.Combine(managedRoot, "server-files.json"), "{\"../escape.dll\":\"hash\"}");
Refuses(() => manager.Sync(_ => { }), "manifest traversal refused");
Check(ServerFiles.Managed("BepInEx/plugins/mod/localization.json") && !ServerFiles.Managed("BepInEx/config/a.cfg"), "resources sync and config policy");
var legacy = new ServerFiles(fake, Path.Combine(root, "prepared"), typeof(ProfileRuntime).Assembly.Location);
File.WriteAllText(Path.Combine(copy.Folder("server"), "DDEN-Profile/legacy.save"), "legacy");
legacy.Sync(_ => { });
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), "DDEN-Profile/legacy.save")) == "legacy", "legacy save retained");
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), "CasualtiesUnknown.exe")) == "game update", "legacy server updated");
Check(File.ReadAllText(Path.Combine(copy.Folder("client"), "CasualtiesUnknown.exe")) == "fixture", "legacy client untouched");
string binaries = Path.Combine(root, "binaries"); Directory.CreateDirectory(binaries);
File.WriteAllText(Path.Combine(binaries, "DDEN.SteamBridge.dll"), "owned bridge fixture");
File.WriteAllText(Path.Combine(binaries, "DDEN.Shared.dll"), "shared fixture");
File.WriteAllText(Path.Combine(binaries, "DDEN.ServerManager.Support.dll"), "server support fixture");
BridgeSetup.Install(fake, Path.Combine(root, "prepared"), binaries, true);
string cfgName = "BepInEx/config/com.dden.steambridge.cfg";
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), cfgName)).Contains("Role = Server"), "server role provisioned");
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), cfgName)).Contains("Enabled = true"), "server automatic enable");
Check(File.ReadAllText(Path.Combine(fake, cfgName)).Contains("Role = Gateway"), "gateway role provisioned");
Check(File.ReadAllText(Path.Combine(fake, cfgName)).Contains("Enabled = false"), "gateway manual button start");
Check(File.Exists(Path.Combine(copy.Folder("server"), "BepInEx/plugins/DDEN/DDEN.SteamBridge.dll")), "owned plugin installed");
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), "BepInEx/plugins/DDENServerManager/DDEN.ServerManager.Support.dll")) == "server support fixture", "dedicated fixes installed in requested folder");
Check(!Directory.Exists(Path.Combine(fake, "BepInEx/plugins/DDENServerManager")), "dedicated fixes not installed on playing client");
Check(!ServerFiles.Managed("BepInEx/plugins/DDENServerManager/DDEN.ServerManager.Support.dll"), "client synchronization preserves dedicated fixes");
File.WriteAllText(Path.Combine(fake, "BepInEx/plugins/DDEN/DDEN.Shared.dll"), "existing newer shared");
BridgeSetup.Install(fake, Path.Combine(root, "prepared"), binaries, true);
Check(File.ReadAllText(Path.Combine(fake, "BepInEx/plugins/DDEN/DDEN.Shared.dll")) == "existing newer shared", "shared not downgraded");
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), cfgName)).Split("[Bridge]").Length == 2, "idempotent configuration section");
Check(File.ReadAllText(Path.Combine(root, "prepared/StartDedicatedServer.cmd")).Contains("--mp-startserver"), "dedicated launch script");
string serverSupportBin = Path.Combine(binaries, "DDEN.ServerManager.Support.dll");
File.WriteAllText(serverSupportBin, "updated support fixture");
BridgeSetup.RefreshSupport(copy.Folder("server"), binaries);
Check(File.ReadAllText(Path.Combine(copy.Folder("server"), "BepInEx/plugins/DDENServerManager/DDEN.ServerManager.Support.dll")) == "updated support fixture", "RefreshSupport updates support DLL on launch");
string cfgServer = Path.Combine(root, "cfg-server");
Check(Patcher.ShouldSuppressDedicatedConsole(cfgServer), "console suppressed by default when config missing");
string supportCfgDir = Path.Combine(cfgServer, "BepInEx", "config");
Directory.CreateDirectory(supportCfgDir);
string supportCfg = Path.Combine(supportCfgDir, "com.dden.servermanager.support.cfg");
File.WriteAllText(supportCfg, "[Console]\r\nSuppressDedicatedConsole = false\r\n");
Check(!Patcher.ShouldSuppressDedicatedConsole(cfgServer), "console allowed when SuppressDedicatedConsole = false");
File.WriteAllText(supportCfg, "[Console]\r\nSuppressDedicatedConsole = true\r\n");
Check(Patcher.ShouldSuppressDedicatedConsole(cfgServer), "console suppressed when SuppressDedicatedConsole = true");
File.WriteAllText(supportCfg, "[Other]\r\nSuppressDedicatedConsole = false\r\n");
Check(Patcher.ShouldSuppressDedicatedConsole(cfgServer), "unrelated section does not disable console suppression");
Check(!Patcher.TrySuppressDedicatedConsole(typeof(Program).Assembly, typeof(Program).Assembly), "TrySuppressDedicatedConsole returns false when DedicatedConsole or 0Harmony absent");
Console.WriteLine($"PASS {checks} checks; no game launched. Fixtures: {root}");
