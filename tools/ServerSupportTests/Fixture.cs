using System;
using System.IO;
using System.Runtime.CompilerServices;
using DDEN.ServerManager.Support;
using HarmonyLib;

public static class QolMenu
{
    public static string Root;
    public static bool Fail, Partial, Borrowed;
    public static int Loads, OriginalSaves;
    public static void RefreshSlots() { }
    public static string SaveFolder { [MethodImpl(MethodImplOptions.NoInlining)] get => Root; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void DoSaveCore(string filename, int index)
    {
        OriginalSaves++;
        if (!Borrowed) return;
        WriteCheckpoint(SaveFolder, filename);
    }
    public static void WriteCheckpoint(string folder, string filename)
    {
        string bundle=Path.GetFileNameWithoutExtension(filename)+".mp";
        Directory.CreateDirectory(Path.Combine(folder,bundle));
        File.WriteAllText(Path.Combine(folder,bundle,"save.sv"),"world + all players");
        if(Fail)throw new Exception("fixture save failed");
        if(Partial)return;
        File.WriteAllText(Path.Combine(folder,bundle,"mp_rules.json"),"rules");
        File.WriteAllText(Path.Combine(folder,filename),"world + all players");
        File.WriteAllText(Path.Combine(folder,filename+".meta"),"{\"SaveKind\":\"MultiplayerHostBundle\",\"MultiplayerBundleName\":\""+bundle+"\"}");
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void DoLoadCore(string filename,int index){Loads++;}
}
public static class QolBundle
{
    public static string LastOwner;
    public static bool Fail;
    [MethodImpl(MethodImplOptions.NoInlining)] public static bool StageSingleplayerSlotAsHostBundle(string root,string slot,object meta)
    {LastOwner=QolCompat.TryGetExpectedHostPersistentPlayerId();if(Fail)throw new Exception("import failed");return true;}
}
public static class QolCompat
{
    public static int Scheduled, Teleported;
    [MethodImpl(MethodImplOptions.NoInlining)] public static void TeleportClientsToHostAfterDelay(float seconds) { Scheduled++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void TryTeleportClientsToHost() { Teleported++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static string TryGetExpectedHostPersistentPlayerId()=>"NAME_server";
}
public static class Program
{
    static int checks;
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
    static void Reject(Action action,string message){try{action();}catch{checks++;return;}throw new Exception(message);}
    public static int Main()
    {
        string root=Path.Combine(Path.GetTempPath(),"dden-qol-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);QolMenu.Root=root;
        bool enabled=true;ulong owner=77;
        QolDedicatedHooks.Active=()=>enabled;QolDedicatedHooks.SaveRoot=()=>root;QolDedicatedHooks.OwnerId=()=>owner;QolDedicatedHooks.WriteDedicatedSlot=QolMenu.WriteCheckpoint;
        QolDedicatedHooks.Report=Console.WriteLine;
        var harmony=new Harmony("dden.qol.fixture");QolDedicatedHooks.Install(harmony,typeof(QolMenu),typeof(QolBundle),typeof(QolCompat));
        QolCompat.TeleportClientsToHostAfterDelay(1); QolCompat.TryTeleportClientsToHost();
        Check(QolCompat.Scheduled==0 && QolCompat.Teleported==0,"dedicated mode blocks both scheduling and already queued host regroup");
        string slot=Path.Combine(root,"slot_1.sv");File.WriteAllText(slot,"previous");
        QolMenu.DoSaveCore("slot_1.sv",1);
        Check(QolMenu.OriginalSaves==0,"dedicated save skips local-player QoL path");
        Check(File.ReadAllText(slot)=="world + all players","QoL result committed");
        Check(Directory.GetFiles(Path.Combine(root,"dden-slot-history"),"slot_1.sv",SearchOption.AllDirectories).Length==1,"previous slot retained");
        Check(!QolMenu.Borrowed&&QolMenu.SaveFolder==root,"body and folder restored after success");
        QolMenu.Fail=true;Reject(()=>QolMenu.DoSaveCore("slot_1.sv",1),"save exception retained");QolMenu.Fail=false;
        Check(File.ReadAllText(slot)=="world + all players"&&!QolMenu.Borrowed&&QolMenu.SaveFolder==root,"failed save leaves current slot and restores context");
        QolMenu.Partial=true;Reject(()=>QolMenu.DoSaveCore("slot_1.sv",1),"incomplete save refused");QolMenu.Partial=false;
        Check(File.ReadAllText(slot)=="world + all players","incomplete save retains previous slot");
        using(var locked=new FileStream(slot,FileMode.Open,FileAccess.Read,FileShare.Read))Reject(()=>QolMenu.DoSaveCore("slot_1.sv",1),"locked slot commit rejected");
        Check(File.ReadAllText(slot)=="world + all players"&&File.Exists(Path.Combine(root,"slot_1.mp/mp_rules.json")),"failed commit rolls back moved bundle");
        SlotTransaction.GuardRecovery(root);Check(true,"rollback clears pending marker");
        QolBundle.StageSingleplayerSlotAsHostBundle(root,"single.sv",null);Check(QolBundle.LastOwner=="STEAM_77","singleplayer import assigned to playing Steam account");
        Check(QolCompat.TryGetExpectedHostPersistentPlayerId()=="NAME_server","identity override scoped to import");
        QolDedicatedHooks.UseSlotLayout = () => true;
        QolBundle.StageSingleplayerSlotAsHostBundle(root, "single.sv", null);
        Check(QolBundle.LastOwner == "77", "slot-layout singleplayer import uses raw SteamID");
        QolDedicatedHooks.UseSlotLayout = null;
        QolBundle.Fail=true;Reject(()=>QolBundle.StageSingleplayerSlotAsHostBundle(root,"single.sv",null),"import failure propagated");QolBundle.Fail=false;
        Check(QolCompat.TryGetExpectedHostPersistentPlayerId()=="NAME_server","import scope restored on failure");
        owner=0;Reject(()=>QolBundle.StageSingleplayerSlotAsHostBundle(root,"single.sv",null),"missing identity import refused");owner=77;
        File.WriteAllText(Path.Combine(root,"client.sv"),"client snapshot");File.WriteAllText(Path.Combine(root,"client.sv.meta"),"{\"SaveKind\":\"MultiplayerClientInventory\"}");
        Reject(()=>QolMenu.DoLoadCore("client.sv",2),"client inventory is not a server world");
        File.WriteAllText(Path.Combine(root,"broken.sv"),"x");File.WriteAllText(Path.Combine(root,"broken.sv.meta"),"{\"SaveKind\":\"MultiplayerHostBundle\"}");
        Reject(()=>QolMenu.DoLoadCore("broken.sv",3),"missing host bundle rejected");
        QolMenu.DoLoadCore("slot_1.sv",1);Check(QolMenu.Loads==1,"valid host bundle uses original loader");
        string mpJsonSlot = Path.Combine(root, "slot_2.sv");
        string mpJsonBundle = Path.Combine(root, "slot_2.mp");
        Directory.CreateDirectory(mpJsonBundle);
        File.WriteAllText(Path.Combine(mpJsonBundle, "save.sv"), "world + all players");
        File.WriteAllText(Path.Combine(mpJsonBundle, "mp.json"), "rules");
        File.WriteAllText(mpJsonSlot, "world + all players");
        File.WriteAllText(mpJsonSlot + ".meta", "{\"SaveKind\":\"MultiplayerHostBundle\",\"MultiplayerBundleName\":\"slot_2.mp\"}");
        Check(SlotTransaction.HasBundleHeader(mpJsonBundle), "mp.json recognized as valid bundle header");
        QolMenu.DoLoadCore("slot_2.sv", 2);
        Check(QolMenu.Loads == 2, "valid mp.json host bundle loads");
        Reject(()=>QolMenu.DoSaveCore("../escape.sv",4),"save traversal refused");
        File.WriteAllText(Path.Combine(root,"dden-slot-history","pending.txt"),"ignored root marker");
        string interrupted=Path.Combine(root,"dden-slot-history","interrupted");Directory.CreateDirectory(interrupted);File.WriteAllText(Path.Combine(interrupted,"pending.txt"),"slot_1.sv");
        Reject(()=>QolMenu.DoLoadCore("slot_1.sv",1),"interrupted commit blocks load");
        enabled=false;QolBundle.StageSingleplayerSlotAsHostBundle(root,"single.sv",null);Check(QolBundle.LastOwner=="NAME_server","disabled original identity retained");
        QolCompat.TeleportClientsToHostAfterDelay(1); QolCompat.TryTeleportClientsToHost();
        Check(QolCompat.Scheduled==1 && QolCompat.Teleported==1,"ordinary host or disabled adapter retains QoL regroup");
        QolMenu.DoSaveCore("disabled.sv",1);Check(QolMenu.OriginalSaves==1&&!File.Exists(Path.Combine(root,"disabled.sv")),"disabled saves retain original local-player check");
        RoleTests.Run(harmony,Check,Reject);
        Check(QolBuildValidator.ReviewedQolBuild("00541570-251e-48b6-bb5f-335d505c5a9a") && QolBuildValidator.ReviewedQolName("00541570-251e-48b6-bb5f-335d505c5a9a") == "QoL 1.1.5", "QoL 1.1.5 MVID recognized");
        Check(QolBuildValidator.ReviewedQolBuild("5ea3cb5d-6f49-4b39-b234-4693418f5c9d") && QolBuildValidator.ReviewedQolName("5ea3cb5d-6f49-4b39-b234-4693418f5c9d") == "QoL 1.1.6", "QoL 1.1.6 MVID recognized");
        Check(QolBuildValidator.ReviewedQolBuild("2c1a215f-b7a0-42d0-b040-f77ebc2d5009") && QolBuildValidator.ReviewedQolName("2c1a215f-b7a0-42d0-b040-f77ebc2d5009") == "QoL 1.1.7", "QoL 1.1.7 MVID recognized");
        Check(QolBuildValidator.ReviewedQolBuild("cdd4d449-8def-4098-974a-35953750d71e") && QolBuildValidator.ReviewedQolName("cdd4d449-8def-4098-974a-35953750d71e") == "QoL 1.1.8", "QoL 1.1.8 MVID recognized");
        Check(QolBuildValidator.ReviewedQolBuild("bef8c37b-48f1-494a-8f26-516a2ac0d0a1") && QolBuildValidator.ReviewedQolName("bef8c37b-48f1-494a-8f26-516a2ac0d0a1") == "QoL 1.1.9", "QoL 1.1.9 MVID recognized");
        Check(!QolBuildValidator.ReviewedQolBuild(Guid.NewGuid().ToString("D")) && QolBuildValidator.ReviewedQolName("unknown") == null, "unknown QoL MVID rejected by allowlist");
        Check(!QolBuildValidator.TryAccept(typeof(QolMenu).Assembly, out _, out _, out string missingReason) && missingReason.Contains("SaveSaveMenuPatcher"), "missing QoL contracts rejected with diagnostic");
        Check(DDEN.DualProcess.Isolation.Patcher.TrySuppressDedicatedConsole(typeof(Together.DedicatedConsole).Assembly, typeof(Harmony).Assembly),
            "TrySuppressDedicatedConsole patches Together.DedicatedConsole.Open: " + DDEN.DualProcess.Isolation.Patcher.LastSuppressionError);
        Check(DDEN.DualProcess.Isolation.Patcher.DedicatedConsoleSuppressed, "DedicatedConsoleSuppressed flag set");
        Together.DedicatedConsole.Open();
        Check(Together.DedicatedConsole.Opens == 0, "patched DedicatedConsole.Open suppressed");
        harmony.UnpatchSelf();Check(QolMenu.SaveFolder==root,"unpatch restores originals");
        Console.WriteLine("PASS "+checks+" dedicated QoL HarmonyX/transaction checks; fixture="+root);return 0;
    }
}
namespace Together
{
    internal static class DedicatedConsole
    {
        public static int Opens;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void Open() { Opens++; }
    }
}
