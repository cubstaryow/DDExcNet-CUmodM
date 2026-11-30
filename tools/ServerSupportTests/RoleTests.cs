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
        enabled = false; check(RoleFixture.Prefix(ref state),"disabled root original retained");
        RoleFixture.Camera = RoleFixture.Dummy; RoleFixture.Load(); RoleFixture.Tick();
        check(RoleFixture.Camera == RoleFixture.Remote && RoleFixture.Disabled == 2,"disabled load and tick unchanged");
    }
}
