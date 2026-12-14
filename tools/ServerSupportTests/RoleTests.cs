using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using DDEN.ServerManager.Support;

public static class RoleFixture
{
    public static object Camera, Remote = new object(), Dummy = new object();
    public static bool Force, Fail, Nested;
    public static int Disabled;
    [MethodImpl(MethodImplOptions.NoInlining)] public static bool Prefix(ref bool state) { state = true; return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void Load()
    {
        Camera = Remote;
        if (Nested) { Nested = false; Load(); if (Camera != Remote) throw new Exception("nested context lost"); }
        if (Fail) throw new Exception("load failed");
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void Tick() { if (Camera != null) Disabled++; }
    public static int ForcedResets, ContinuedLoads;
    public static bool AllowLoad = true;
    [MethodImpl(MethodImplOptions.NoInlining)] public static void OnStartOrLoadClicked(bool loadSave) { if (loadSave) ForcedResets++; else ContinuedLoads += 100; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void HostBeginLoadRun() { ForcedResets++; }
    public static void HostContinueDirectly() { ContinuedLoads++; }
}
public static class RoleTests
{
    public static void Run(Harmony h, Action<bool,string> check, Action<Action,string> reject)
    {
        bool enabled = true;
        DedicatedRoleGuard.Active = () => enabled;
        DedicatedRoleGuard.ForcedLoad = () => RoleFixture.Force;
        DedicatedRoleGuard.GetCameraBody = () => RoleFixture.Camera;
        DedicatedRoleGuard.SetCameraBody = body => RoleFixture.Camera = body;
        DedicatedRoleGuard.IsRemoteBody = body => body == RoleFixture.Remote;
        DedicatedRoleGuard.Report = message => { };
        DedicatedRoleGuard.Install(h, AccessTools.Method(typeof(RoleFixture),"Prefix"), AccessTools.Method(typeof(RoleFixture),"Load"), AccessTools.Method(typeof(RoleFixture),"Tick"));
        DedicatedRoleGuard.InstallDedicatedLoadGuard(h, AccessTools.Method(typeof(RoleFixture), "OnStartOrLoadClicked"),
            AccessTools.Method(typeof(RoleFixture), "HostBeginLoadRun"), () => RoleFixture.AllowLoad, RoleFixture.HostContinueDirectly);
        bool state = false;
        check(!RoleFixture.Prefix(ref state) && state,"root body skipped with MP world-load state retained");
        RoleFixture.Force = true; check(RoleFixture.Prefix(ref state),"per-player forced load still runs"); RoleFixture.Force = false;
        RoleFixture.Camera = RoleFixture.Dummy; RoleFixture.Nested = true; RoleFixture.Load();
        check(RoleFixture.Camera == RoleFixture.Dummy,"nested load restores camera");
        RoleFixture.Fail = true; reject(RoleFixture.Load,"load exception propagated"); RoleFixture.Fail = false;
        check(RoleFixture.Camera == RoleFixture.Dummy,"failed load restores camera");
        RoleFixture.Camera = RoleFixture.Remote; RoleFixture.Tick();
        check(RoleFixture.Camera == null && RoleFixture.Disabled == 0,"remote player excluded from dummy disable");
        RoleFixture.Camera = RoleFixture.Dummy; RoleFixture.Tick();
        check(RoleFixture.Camera == RoleFixture.Dummy && RoleFixture.Disabled == 1,"dummy behavior unchanged");
        RoleFixture.ForcedResets = 0; RoleFixture.ContinuedLoads = 0;
        RoleFixture.OnStartOrLoadClicked(true);
        check(RoleFixture.ForcedResets == 0 && RoleFixture.ContinuedLoads == 1, "dedicated load click preserves save and calls HostContinueDirectly");
        RoleFixture.OnStartOrLoadClicked(false);
        check(RoleFixture.ForcedResets == 0 && RoleFixture.ContinuedLoads == 101, "dedicated new-run click retains original flow");
        RoleFixture.HostBeginLoadRun();
        check(RoleFixture.ForcedResets == 0 && RoleFixture.ContinuedLoads == 102, "dedicated HostBeginLoadRun preserves save");
        enabled = false; check(RoleFixture.Prefix(ref state),"disabled root original retained");
        RoleFixture.Camera = RoleFixture.Dummy; RoleFixture.Load(); RoleFixture.Tick();
        check(RoleFixture.Camera == RoleFixture.Remote && RoleFixture.Disabled == 2,"disabled load and tick unchanged");
        RoleFixture.OnStartOrLoadClicked(true); RoleFixture.HostBeginLoadRun();
        check(RoleFixture.ForcedResets == 2 && RoleFixture.ContinuedLoads == 102, "disabled dedicated load guard retains original behavior");
    }
}
