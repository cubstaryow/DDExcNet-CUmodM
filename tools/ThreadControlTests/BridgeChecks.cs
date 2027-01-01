using DDEN.NetPerfTracker.Integration;
using DDEN.Shared;
using System.Reflection;
using System.Reflection.Emit;

namespace DDEN.Shared
{
    // The shared type resolver is exercised without starting BepInEx.
    internal static class Log { internal static void Debug(string text) { } }
}

internal static partial class Program
{
    private static class Fixture
    {
        public static int ApiVersion { get; set; } = 1;
        public static bool BootstrapRegistered { get; set; }
        public static string BootstrapProblem => "entrypoint_not_injected";
        internal static bool Ignore, Observing, Scheduling, Corrupt;
        internal static int Writes, Reads, Permissions;
        public static void Configure(bool observe, bool schedule, double budget, int delay)
        {
            Writes++;
            if (Ignore) return;
            Observing = observe;
            Scheduling = schedule;
        }
        public static bool SetAllowed(string key, bool enabled) { Permissions++; return true; }
        public static void ResetLearning() { }
        public static string GetSnapshotJson()
        {
            Reads++;
            if (Corrupt) return "{}";
            return Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                registered = BootstrapRegistered, observe = Observing, scheduling = Scheduling,
                entries = new[] { new { key = "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa:06000001", @protected = false, allowed = false } }
            });
        }
    }

    private static void BridgeChecks()
    {
        var active = (true, true, .4f, 2);
        var idle = (false, false, .4f, 2);
        int probes = 0;
        var missing = new BootstrapClient(name => { probes++; return Reflect.Type(name); });
        for (int i = 0; i < 600; i++) missing.Poll(i / 60d, false, idle);
        Check(probes == 0, "idle controller does not probe even once");
        for (int i = 0; i < 600; i++) missing.Poll(i / 60d, false, active);
        Check(probes == 2 && !missing.Available && missing.Mode == null, "missing loader tolerates saved scheduling with bounded probes");
        missing.Stop();
        missing.ResetLearning();
        Check(!missing.SetAllowed("unknown", true), "missing loader never grants permissions");

        const string lateName = "Fixture.OptionalPlugin";
        Check(Reflect.Type(lateName) == null, "missing type");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("LateFixture"), AssemblyBuilderAccess.Run);
        var lateType = assembly.DefineDynamicModule("late").DefineType(lateName, TypeAttributes.Public).CreateType();
        Check(Reflect.Type(lateName) == lateType, "assembly load invalidates misses");
        Parallel.For(0, 256, i =>
        {
            if (Reflect.Type(lateName) != lateType || Reflect.Type("Missing." + i) != null)
                throw new Exception("concurrent type resolution");
        });

        var client = new BootstrapClient(_ => typeof(Fixture));
        Fixture.ApiVersion = 2;
        Check(client.Poll(0, false, active) == null && client.Problem == "bootstrap_api_mismatch", "unsupported API isolated");
        Fixture.ApiVersion = 1;
        var unregistered = client.Poll(5, false, active);
        Check(unregistered is { Registered: false, Problem: "entrypoint_not_injected" } && Fixture.Writes == 0 && Fixture.Reads == 0,
            "unregistered bridge reports startup errors without commands or runtime queries");
        Fixture.BootstrapRegistered = true;
        Fixture.Ignore = true;
        try { client.Poll(7, false, active); throw new Exception("expected rejected command"); }
        catch (InvalidOperationException error) { Check(error.Message == "bootstrap_mode_not_applied" && client.Mode == null, "ignored mode not cached"); }
        Fixture.Ignore = false;
        client.Stop();
        var snapshot = client.Poll(12, false, active);
        Check(snapshot.Observe && snapshot.Scheduling && client.Mode == active, "late registration allows retry");
        int reads = Fixture.Reads;
        Check(client.Poll(13, false, active) == null && reads == Fixture.Reads, "no background snapshot per second");
        client.Refresh();
        Check(client.Poll(13, true, active) != null && client.Poll(14, true, active) != null, "visible catalog updates once per second");

        var permissions = new InterceptionPermissions();
        var entry = snapshot.Entries.Single();
        permissions.Restore(snapshot, entry.Key, client.SetAllowed);
        entry.Allowed = false;
        permissions.Restore(snapshot, entry.Key, client.SetAllowed);
        Check(Fixture.Permissions == 1 && !entry.Allowed, "no automatic reauthorization after revocation");
        Fixture.Corrupt = true;
        try { client.Poll(15, true, active); throw new Exception("expected invalid snapshot"); }
        catch (Newtonsoft.Json.JsonException) { client.Stop(); }
        Check(!Fixture.Observing && !Fixture.Scheduling && client.Mode == null, "failed snapshot stops active control");
        int writes = Fixture.Writes;
        client.Stop();
        Check(Fixture.Writes == writes, "shutdown is idempotent");
        Fixture.Corrupt = false;
        Check(client.Poll(20, true, idle)?.Registered == true && Fixture.Writes == writes, "read-only directory needs no control");
        Check(client.Poll(21, true, idle) == null, "idle UI does not continuously scan the hook directory");
        var legacy = new BootstrapClient(_ => typeof(LegacyBridge));
        Fixture.BootstrapRegistered = false;
        Check(legacy.Poll(0, true, active)?.Registered == false && Fixture.Writes == writes, "older v1 snapshot gates requests");
        Fixture.BootstrapRegistered = true;
        Check(legacy.Poll(2, true, active)?.Scheduling == true, "older v1 can still start after registration");
        legacy.Stop();
    }

    private static class LegacyBridge
    {
        public static int ApiVersion => 1;
        public static void Configure(bool observe, bool schedule, double budget, int delay) => Fixture.Configure(observe, schedule, budget, delay);
        public static bool SetAllowed(string key, bool enabled) => Fixture.SetAllowed(key, enabled);
        public static void ResetLearning() { }
        public static string GetSnapshotJson() => Fixture.GetSnapshotJson();
    }
}
