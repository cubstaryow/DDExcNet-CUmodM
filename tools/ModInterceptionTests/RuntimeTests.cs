using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using DDEN.ModLoader;
using HarmonyLib;
using MonoMod.Cil;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal static class RuntimeTests
{
    internal static double Clock;
    internal static int Awakes, OriginalCalls, LateCalls, FixedCalls, ForeignCalls;
    internal static bool SeenBeforeAwake, ThrowAwake;
    internal static readonly Exception Failure = new InvalidOperationException("owned-entry-exception");
    private static void Check(bool condition, string message) => Program.Check(condition, message);
    private static JObject Snapshot() => JObject.Parse(RuntimeBridge.GetSnapshotJson());
    private static JObject Row(string method, Type type = null) => (JObject)Snapshot()["entries"].Single(row => (string)row["type"] == (type ?? typeof(OwnedPlugin)).FullName && (string)row["method"] == method);
    private static string Key(string method, Type type = null) => (string)Row(method, type)["key"];
    private static void Next(int frame, double seconds = -1)
    { Time.frameCount = frame; Time.realtimeSinceStartupAsDouble = seconds < 0 ? frame * .016 : seconds; Time.unscaledDeltaTime = .016f; }
    internal static void Run()
    {
        RuntimeHooks.ClockMilliseconds = () => Clock;
        RuntimeHooks.Shutdown();
        var foreign = new Harmony("fixture.foreign-interception");
        var method = typeof(OwnedPlugin).GetMethod("Update");
        try
        {
            Bootstrap.Initialize();
            Check(Bootstrap.TargetDLLs.SequenceEqual(new[] { "UnityEngine.CoreModule.dll" }), "preloader targets only the in-memory Unity entrypoint assembly");
            Bootstrap.Finish();
            Check(!Bootstrap.Registered && Harmony.GetPatchInfo(typeof(BepInEx.Bootstrap.Chainloader).GetMethod("Start")) == null,
                "Initialize/Finish never install the loader Harmony patch before engine readiness");
            RuntimeHooks.InstallBootstrap();
            Check(Harmony.GetPatchInfo(typeof(BepInEx.Bootstrap.Chainloader).GetMethod("Start")) != null,
                "contract-first loader accepts valid Chainloader.Start contract regardless of MVID");
            RuntimeHooks.Shutdown();
            var loader = typeof(BepInEx.Bootstrap.Chainloader).GetMethod("Start");
            foreign.Patch(loader, prefix: new HarmonyMethod(typeof(RuntimeTests).GetMethod("Foreign", BindingFlags.Static | BindingFlags.NonPublic)));
            bool rejected = false;
            try { RuntimeHooks.InstallBootstrap(); } catch (NotSupportedException) { rejected = true; }
            Check(rejected && Harmony.GetPatchInfo(loader).Prefixes.Any(patch => patch.owner == "fixture.foreign-interception"),
                "existing foreign loader modifications reject interception without removing that owner");
            foreign.Unpatch(loader, HarmonyPatchType.All, "fixture.foreign-interception");
            RuntimeHooks.InstallBootstrap();
            BepInEx.Bootstrap.Chainloader.PluginTypes = new[] { typeof(OwnedPlugin) };
            Next(0); BepInEx.Bootstrap.Chainloader.Start();
            Check(Bootstrap.Registered && GameObject.AddCalls == 1 && Awakes == 1 && SeenBeforeAwake,
                "real Harmony loader wrapper catalogs an entry before its Awake and invokes AddComponent exactly once");
            var first = (OwnedPlugin)RuntimeHooks.CreatePlugin(new GameObject(), typeof(OwnedPlugin));
            var second = (OwnedPlugin)RuntimeHooks.CreatePlugin(new GameObject(), typeof(OwnedPlugin));
            first.Cost = .2; second.Cost = .2;
            Check(GameObject.AddCalls == 3 && Awakes == 3 && !(bool)Snapshot()["observe"] && Harmony.GetPatchInfo(method) == null,
                "default loader preparation remains catalog-only with no callback patches");
            first.Update(); second.Update();
            Check(first.Calls == 1 && second.Calls == 1 && (long)Row("Update")["calls"] == 0,
                "catalog-only mode preserves native calls without pretending it observed execution");
            Task.Run(() => RuntimeBridge.Configure(true, true, .1, 2)).GetAwaiter().GetResult();
            Check(!(bool)Snapshot()["observe"] && (string)Snapshot()["problem"] == "configuration_requires_main_thread",
                "a worker cannot start observation or scheduling");
            RuntimeBridge.Configure(true, false, .1, 2);
            Check((bool)Snapshot()["observe"] && (string)Snapshot()["problem"] == "",
                "successful main-thread retry clears the transient rejection");
            first.Update(); first.LateUpdate(); first.FixedUpdate(); first.FixedUpdate();
            Check((long)Row("Update")["calls"] == 1 && (long)Row("LateUpdate")["calls"] == 1 && (long)Row("FixedUpdate")["calls"] == 2,
                "real hooks independently observe Update/LateUpdate and multiple fixed steps in one rendered frame");
            Check(RuntimeBridge.SetAllowed(Key("Update"), true) && RuntimeBridge.SetAllowed(Key("LateUpdate"), true)
                && !RuntimeBridge.SetAllowed(Key("FixedUpdate"), true), "only explicitly allowed render callbacks can become schedulable");
            Check(!RuntimeBridge.SetAllowed(Key("Update", typeof(ProtectedPlugin)), true), "critical physics capability cannot be explicitly scheduled");
            int before = first.Calls; first.Update(); first.Update();
            Check(first.Calls == before + 2, "per-method permission alone cannot enable scheduling without the master switch");
            RuntimeBridge.Configure(true, true, .1, 2); RuntimeBridge.ResetLearning();
            Next(10); before = first.Calls; int secondBefore = second.Calls;
            first.Update(); second.Update();
            Check(first.Calls == before + 1 && second.Calls == secondBefore && (long)Row("Update")["deferrals"] == 1,
                "same-method instances share a budget while retaining independent identity and pending age");
            first.Update();
            Check(first.Calls == before + 2, "already-admitted additional native calls in one frame are not discarded as duplicates");
            int fixedBefore = FixedCalls; first.FixedUpdate(); first.FixedUpdate(); first.FixedUpdate();
            Check(FixedCalls == fixedBefore + 3, "scheduler never drops physical steps even after frame budget is exhausted");
            int lateBefore = LateCalls; first.LateUpdate();
            Check(LateCalls == lateBefore, "late-phase gate is distinct from this instance's already-admitted Update");
            Next(11); first.Update(); second.Update();
            Next(12); first.Update(); second.Update(); first.LateUpdate();
            Check(second.Calls > secondBefore && LateCalls == lateBefore + 1, "bounded deadlines advance both another instance and a separate late phase");
            Next(20); RuntimeBridge.Configure(true, false, .1, 2); first.Fail = true;
            Exception caught = null; before = first.Calls;
            try { first.Update(); } catch (Exception error) { caught = error; }
            first.Fail = false;
            Check(ReferenceEquals(caught, Failure) && first.Calls == before + 1 && (long)Row("Update")["failures"] == 1,
                "real finalizer preserves the original exception object and never replays a partially completed call");
            long observed = (long)Row("Update")["calls"];
            int timeReads = Time.Reads;
            Task.Run(() => first.Update()).GetAwaiter().GetResult();
            Check((long)Row("Update")["calls"] == observed && Time.Reads == timeReads, "worker invocations retain their native path before any Unity clock reads or scheduling");
            RuntimeHooks.ClockMilliseconds = () => throw new Exception("owned observer clock failure");
            before = first.Calls; first.Update();
            Check(first.Calls == before + 1 && (long)Row("Update")["calls"] == observed,
                "observer prefix failure falls through to exactly one original call");
            int clockReads = 0;
            RuntimeHooks.ClockMilliseconds = () => ++clockReads == 1 ? Clock : throw new Exception("owned finalizer clock failure");
            before = first.Calls; first.Update();
            Check(first.Calls == before + 1 && (long)Row("Update")["calls"] == observed,
                "observer finalizer failure never throws into business execution or replays it");
            RuntimeHooks.ClockMilliseconds = () => Clock;
            first.Update();
            Check((long)Row("Update")["calls"] == observed + 1, "observer failure restores the nesting guard for the next native invocation");
            RuntimeBridge.Configure(true, true, .1, 2);
            foreign.Patch(method, prefix: new HarmonyMethod(typeof(RuntimeTests).GetMethod("Foreign", BindingFlags.Static | BindingFlags.NonPublic)));
            Next(30); before = first.Calls; first.Update(); first.Update();
            Check(first.Calls == before + 2 && ForeignCalls == 2 && (bool)Row("Update")["protected"]
                && !RuntimeBridge.SetAllowed(Key("Update"), true), "a newly added foreign Harmony prefix immediately blocks scheduling and executes exactly once per native call");
            foreign.Unpatch(method, HarmonyPatchType.Prefix, "fixture.foreign-interception");
            foreign.Patch(method, ilmanipulator: new HarmonyMethod(typeof(RuntimeTests).GetMethod("ForeignIL", BindingFlags.Static | BindingFlags.NonPublic)));
            Next(31); before = first.Calls; first.Update(); first.Update();
            Check(first.Calls == before + 2 && !RuntimeBridge.SetAllowed(Key("Update"), true) && (bool)Row("Update")["protected"],
                "an external ILManipulator is also protected rather than bypassing the normal patch audit");
            RuntimeBridge.Configure(false, false, .1, 2);
            var patches = Harmony.GetPatchInfo(method);
            Check(patches != null && patches.ILManipulators.Any(patch => patch.owner == "fixture.foreign-interception")
                && !patches.Prefixes.Concat(patches.Finalizers).Any(patch => patch.owner == RuntimeHooks.Owner),
                "disabling observation removes only owned callbacks and preserves foreign patches");
            before = first.Calls; first.Update();
            Check(first.Calls == before + 1, "disabled interception returns to the original scheduling path");
            foreign.Unpatch(method, HarmonyPatchType.All, "fixture.foreign-interception");
            RuntimeBridge.Configure(true, true, .1, 0); RuntimeBridge.SetAllowed(Key("Update"), true);
            Next(40); before = first.Calls; secondBefore = second.Calls; first.Update(); second.Update();
            Check(first.Calls == before + 1 && second.Calls == secondBefore + 1, "zero maximum deferral disables gating even when scheduling is selected");
            Next(41); WeakReference ephemeral = CreateEphemeral();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Check(!ephemeral.IsAlive, "real runtime's ConditionalWeakTable and budget never retain a plugin instance");
            foreign.Unpatch(method, HarmonyPatchType.All, RuntimeHooks.Owner);
            observed = (long)Row("Update")["calls"]; before = first.Calls; first.Update();
            Check(first.Calls == before + 1 && (long)Row("Update")["calls"] == observed
                && (string)Row("Update")["status"] == "timing_hook_missing",
                "external removal is reported unavailable and never mistaken for zero execution or silently reinstalled");
            int addBefore = GameObject.AddCalls, awakeBefore = Awakes;
            ThrowAwake = true; caught = null;
            try { RuntimeHooks.CreatePlugin(new GameObject(), typeof(OwnedPlugin)); } catch (Exception error) { caught = error; }
            ThrowAwake = false;
            Check(ReferenceEquals(caught, Failure) && GameObject.AddCalls == addBefore + 1 && Awakes == awakeBefore + 1,
                "loader preparation never retries original creation when Awake throws");
            RuntimeHooks.Shutdown();
            var loaderPatches = Harmony.GetPatchInfo(typeof(BepInEx.Bootstrap.Chainloader).GetMethod("Start"));
            Check(!Bootstrap.Registered && (loaderPatches == null || !loaderPatches.Owners.Contains(RuntimeHooks.Owner)),
                "shutdown restores the loader and releases its own catalog/hooks");
        }
        finally
        {
            RuntimeHooks.Shutdown();
            foreign.Unpatch(method, HarmonyPatchType.All, "fixture.foreign-interception");
            ThrowAwake = false;
        }
    }
    private static void Foreign() { ForeignCalls++; }
    private static void ForeignIL(ILContext context) { }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateEphemeral()
    {
        var instance = (OwnedPlugin)RuntimeHooks.CreatePlugin(new GameObject(), typeof(OwnedPlugin));
        instance.Update(); return new WeakReference(instance);
    }
}

[BepInEx.BepInPlugin("owned.fixture.plugin", "Owned fixture", "1.0.0")]
internal sealed class OwnedPlugin : BepInEx.BaseUnityPlugin
{
    internal int Calls;
    internal double Cost = .1;
    internal bool Fail;
    private void Awake()
    {
        RuntimeTests.Awakes++;
        RuntimeTests.SeenBeforeAwake = RuntimeBridge.GetSnapshotJson().Contains(typeof(OwnedPlugin).FullName);
        if (RuntimeTests.ThrowAwake) throw RuntimeTests.Failure;
    }
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    public void Update()
    {
        Calls++; RuntimeTests.OriginalCalls++; RuntimeTests.Clock += Cost;
        if (Fail) throw RuntimeTests.Failure;
    }
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    public void LateUpdate() { RuntimeTests.LateCalls++; RuntimeTests.Clock += Cost; }
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    public void FixedUpdate() { RuntimeTests.FixedCalls++; RuntimeTests.Clock += Cost; }
}
internal sealed class ProtectedPlugin : BepInEx.BaseUnityPlugin
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Update() { Physics2D.SyncTransforms(); }
}
