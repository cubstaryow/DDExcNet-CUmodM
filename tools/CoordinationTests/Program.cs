using System;
using System.Threading.Tasks;
using DDEN.MPreducer;
using DDEN.MPreducer.Integration;
using DDEN.NetPerfTracker;
using UnityEngine;

internal static class Program
{
    private static int _checks;
    private static void Check(bool value, string message)
    { if (!value) throw new Exception(message); _checks++; }

    private static void Main()
    {
        ResolutionChecks();
        LifecycleChecks();
        Console.WriteLine("Coordination bridge/consumer boundary: " + _checks + " checks passed.");
    }

    private static void ResolutionChecks()
    {
        double now = 0;
        int resolutions = 0, slices = 0;
        Type available = null;
        var client = new CoordinationClient(name => { resolutions++; return available; }, () => now);
        Action<double> work = _ => slices++;
        Check(!client.TryRun("perf.items", .4, work), "Absent service permits native scheduling");
        Check(!client.TryRun("perf.items", .4, work) && resolutions == 1 && slices == 0, "Failed resolution is rate-limited and never runs work");
        available = typeof(FakeBridge); now = 1;
        FakeBridge.Mode = 1;
        Check(client.TryRun("perf.items", .4, work) && slices == 1 && resolutions == 2, "A late-loaded v1 bridge is used");
        now = 100;
        Check(client.TryRun("perf.items", .4, work) && resolutions == 2, "Resolved delegate is cached without per-call reflection");
        FakeBridge.Mode = 0;
        int before = slices;
        if (!client.TryRun("perf.items", .4, work)) work(.4);
        Check(slices == before + 1, "Disabled bridge executes exactly one native fallback");
        FakeBridge.Mode = 2;
        before = slices;
        if (!client.TryRun("perf.items", .4, work)) work(.4);
        Check(slices == before, "Deferred request is not replayed as a native fallback");
        FakeBridge.Mode = 1;
        var failure = new InvalidOperationException("partial-census");
        before = slices;
        Exception caught = null;
        try
        {
            if (!client.TryRun("perf.items", .4, _ => { slices++; throw failure; })) work(.4);
        }
        catch (Exception ex) { caught = ex; }
        Check(ReferenceEquals(caught, failure) && slices == before + 1, "Callback failure identity is preserved without wrapping or replay");
        foreach (Type bad in new[] { typeof(WrongVersion), typeof(WrongReturn), typeof(GenericBridge), typeof(ThrowingVersion) })
        {
            var incompatible = new CoordinationClient(_ => bad, () => 0);
            Check(!incompatible.TryRun("perf.items", .4, work), "Incompatible bridge stays on native path: " + bad.Name);
        }
        int attempts = 0;
        var throwing = new CoordinationClient(_ => { attempts++; throw failure; }, () => 0);
        Check(!throwing.TryRun("perf.items", .4, work) && !throwing.TryRun("perf.items", .4, work) && attempts == 1,
            "Resolution exceptions permit fallback with bounded retries");
    }

    private static void LifecycleChecks()
    {
        int calls = 0;
        var client = new CoordinationClient(_ => typeof(CoordinationBridge), () => 0);
        Action<double> work = budget => { Check(budget > 0 && budget <= .4, "Consumer receives a bounded positive grant"); calls++; };
        Check(!client.TryRun("perf.items", .4, work), "Public bridge is inert before Awake");
        using (var service = new CoordinationService())
        {
            Check(!service.Enabled && !client.TryRun("perf.items", .4, work), "Service defaults to original scheduling");
            service.Configure(true, .4);
            Check(service.Enabled && client.TryRun("perf.items", .4, work) && calls == 1, "Enabled service runs main-thread callback");
            if (!client.TryRun("perf.items", .4, work)) work(.4);
            Check(calls == 1 && service.Snapshot.Deferrals == 1, "Same-frame duplicate remains owned without replay");
            int reads = Time.Reads;
            bool workerResult = Task.Run(() => client.TryRun("perf.scene", .4, work)).GetAwaiter().GetResult();
            Check(!workerResult && calls == 1 && Time.Reads == reads, "Worker is rejected before touching Unity clocks or callback");
            bool duplicateRejected = false;
            try { using var duplicate = new CoordinationService(); }
            catch (InvalidOperationException) { duplicateRejected = true; }
            Check(duplicateRejected && service.Enabled, "Duplicate owner cannot displace the live service");
            Time.Next();
            bool nestedHandled = false;
            Check(client.TryRun("perf.items", .4, _ =>
            {
                calls++;
                service.Configure(false, .4);
                nestedHandled = client.TryRun("perf.scene", .4, work);
            }), "Callback can disable coordination");
            Check(nestedHandled && calls == 2 && !service.Enabled, "Disable during callback cannot escape through recursive native fallback");
            Check(service.Snapshot.Runs == 1, "Disabling discards stale learning from the in-flight callback");
            if (!client.TryRun("perf.items", .4, work)) work(.4);
            Check(calls == 3, "A later ordinary disabled request uses native scheduling once");
            service.Configure(true, .4);
            service.ResetLearning();
            Check(service.Snapshot.Runs == 0 && service.Snapshot.Deferrals == 0, "Learning can be reset independently");
            Time.Next();
            var failure = new Exception("partial-work");
            Exception caught = null;
            try { client.TryRun("perf.items", .4, _ => { calls++; throw failure; }); }
            catch (Exception ex) { caught = ex; }
            Check(ReferenceEquals(caught, failure) && service.Snapshot.Failures == 1, "Service records failure and preserves original exception");
            int before = calls;
            if (!client.TryRun("perf.items", .4, work)) work(.4);
            Check(calls == before, "Failed callback cannot be executed twice in one frame");
            Time.Next();
            client.TryRun("perf.items", .4, _ =>
            {
                service.Dispose();
                nestedHandled = client.TryRun("perf.scene", .4, work);
            });
            Check(nestedHandled && calls == before && !service.Enabled, "Disposal during a callback also prevents recursive fallback");
        }
        Check(!client.TryRun("perf.items", .4, work), "Cached consumer delegate falls back after disposal");
        Time.Next();
        using (var replacement = new CoordinationService())
        {
            replacement.Configure(true, .4);
            int before = calls;
            Check(client.TryRun("perf.items", .4, work) && calls == before + 1, "Cached consumer finds a new owner after lifecycle restart");
        }
        Check(!CoordinationBridge.TryRun("perf.items", .4, work), "Final teardown releases static service reference");
    }

    public static class FakeBridge
    {
        public static int Mode;
        public static int ApiVersion => 1;
        public static bool TryRun(string key, double budget, Action<double> work)
        { if (Mode == 0) return false; if (Mode == 1) work(budget); return true; }
    }
    public static class WrongVersion
    { public static int ApiVersion => 2; public static bool TryRun(string key, double budget, Action<double> work) => true; }
    public static class WrongReturn
    { public static int ApiVersion => 1; public static int TryRun(string key, double budget, Action<double> work) => 1; }
    public static class GenericBridge
    { public static int ApiVersion => 1; public static bool TryRun<T>(string key, double budget, Action<double> work) => true; }
    public static class ThrowingVersion
    { public static int ApiVersion => throw new Exception("version getter"); }
}
