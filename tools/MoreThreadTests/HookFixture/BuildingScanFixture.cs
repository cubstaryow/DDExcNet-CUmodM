using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using DDEN.MPreducer.Integration;
using HarmonyLib;

// A managed test world with observable effects. It does not load or execute Unity/game code.
namespace DDEN.Shared { internal static class Reflect { internal static Type Type(string name) => typeof(Reflect).Assembly.GetType(name); } }
namespace UnityEngine
{
    public enum FindObjectsInactive { Exclude, Include }
    public enum FindObjectsSortMode { None, InstanceID }
    public class Object
    {
        public int Id;
        public bool Active = true;
        [MethodImpl(MethodImplOptions.NoInlining)] public static T[] FindObjectsOfType<T>(bool includeInactive) where T : Object
            => BuildingScanFixture.Find<T>(includeInactive, false);
        [MethodImpl(MethodImplOptions.NoInlining)] public static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode sort) where T : Object
        {
            if (sort != FindObjectsSortMode.None) throw new InvalidOperationException("Unexpected sorting request");
            return BuildingScanFixture.Find<T>(inactive == FindObjectsInactive.Include, true);
        }
    }
}
public class BuildingEntity : UnityEngine.Object
{
    public string Name;
    public int Visits, Registrations, Markers;
    public bool Registered;
}
public sealed class CeilingTurret : BuildingEntity { }
public sealed class BloodSuckerScript : BuildingEntity { }
public sealed class BlueHeart : BuildingEntity { }
namespace Together
{
    public static class Net { public static bool IsRunning { get; set; } = true; public static bool IsServer { get; set; } = true; }
    public static class LayerBuildingStream
    {
        // Only the reviewed three search-call shape is reproduced. Processing is a tiny,
        // independent observable fixture, not a copy of the upstream implementation.
        [MethodImpl(MethodImplOptions.NoInlining)] public static void HostRegister()
        {
            if (!Net.IsServer || !BuildingScanFixture.WorldReady) return;
            var turrets = UnityEngine.Object.FindObjectsOfType<CeilingTurret>(true);
            foreach (var item in turrets) BuildingScanFixture.Process(item, "turret");
            var suckers = UnityEngine.Object.FindObjectsOfType<BloodSuckerScript>(true);
            foreach (var item in suckers) BuildingScanFixture.Process(item, "sucker");
            var hearts = UnityEngine.Object.FindObjectsOfType<BlueHeart>(true);
            foreach (var item in hearts) BuildingScanFixture.Process(item, "heart");
        }
    }
}
namespace DDEN.NetPerfTracker.Enhanced
{
    public struct CallStamp { }
    internal static class DeepHooks
    {
        internal static int BeforeCalls, AfterCalls;
        private static void Before(MethodBase __originalMethod, out CallStamp __state) { __state = default; BeforeCalls++; }
        private static void After(CallStamp __state, Exception __exception) { AfterCalls++; }
    }
}
internal static class WrongTimingHooks
{
    private static void Before(MethodBase __originalMethod, out int __state) { __state = 0; }
    private static void After(int __state, Exception __exception) { }
}
internal static class BrokenBuildingStream
{
    [MethodImpl(MethodImplOptions.NoInlining)] public static void HostRegister()
    { UnityEngine.Object.FindObjectsOfType<CeilingTurret>(true); }
}
internal static class BuildingScanFixture
{
    private static int _checks;
    private static readonly MethodInfo Register = typeof(Together.LayerBuildingStream).GetMethod("HostRegister");
    private static readonly Dictionary<Type, UnityEngine.Object[]> Objects = new Dictionary<Type, UnityEngine.Object[]>();
    private static readonly List<string> Searches = new List<string>();
    private static readonly List<int> Visits = new List<int>();
    private static readonly List<string> Categories = new List<string>();
    private static double _now;
    private static Type _failUnsorted, _failOriginal;
    private static Exception _searchFailure, _businessFailure;
    private static Action _duringProcess;
    internal static bool WorldReady = true;
    private static int _reports, _foreignCalls;
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); _checks++; }
    private static bool Close(double a, double b) => Math.Abs(a - b) < 0.00001;
    private static BuildingScanHooks New(bool pin = false, Func<string, Type> resolver = null)
        => new BuildingScanHooks(pin, resolver ?? DDEN.Shared.Reflect.Type, _ => _reports++, () => _now);
    private static void Reset()
    {
        _now = 0; _reports = 0; _foreignCalls = 0; _failUnsorted = _failOriginal = null;
        _searchFailure = _businessFailure = null; _duringProcess = null; WorldReady = true;
        Together.Net.IsRunning = Together.Net.IsServer = true;
        DDEN.NetPerfTracker.Enhanced.DeepHooks.BeforeCalls = DDEN.NetPerfTracker.Enhanced.DeepHooks.AfterCalls = 0;
        ResetObjects(); ClearCalls();
    }
    private static void ResetObjects()
    {
        Objects.Clear();
        Objects[typeof(CeilingTurret)] = new UnityEngine.Object[] { new CeilingTurret { Id = 2, Active = false }, new CeilingTurret { Id = 1, Registered = true } };
        Objects[typeof(BloodSuckerScript)] = new UnityEngine.Object[] { new BloodSuckerScript { Id = 4 }, new BloodSuckerScript { Id = 3, Active = false } };
        Objects[typeof(BlueHeart)] = new UnityEngine.Object[] { new BlueHeart { Id = 6, Registered = true }, new BlueHeart { Id = 5, Active = false } };
    }
    private static void ClearCalls() { Searches.Clear(); Visits.Clear(); Categories.Clear(); }
    internal static T[] Find<T>(bool includeInactive, bool unsorted) where T : UnityEngine.Object
    {
        Searches.Add((unsorted ? "new:" : "old:") + typeof(T).Name + ":" + includeInactive);
        _now += 0.005;
        if ((unsorted ? _failUnsorted : _failOriginal) == typeof(T)) throw _searchFailure;
        var rows = Objects[typeof(T)].Cast<T>().Where(item => includeInactive || item.Active);
        return (unsorted ? rows : rows.OrderBy(item => item.Id)).ToArray();
    }
    internal static void Process(BuildingEntity item, string category)
    {
        _now += 0.003;
        Visits.Add(item.Id); Categories.Add(category); item.Visits++;
        var callback = _duringProcess; _duringProcess = null; callback?.Invoke();
        if (_businessFailure != null) throw _businessFailure;
        if (item.Name == null) item.Name = category;
        if (category == "heart") item.Markers++;
        if (!item.Registered) { item.Registered = true; item.Registrations++; }
    }
    private static string State() => string.Join(";", Objects.Values.SelectMany(rows => rows).Cast<BuildingEntity>().OrderBy(item => item.Id)
        .Select(item => item.Id + ":" + item.Name + ":" + item.Visits + ":" + item.Registrations + ":" + item.Markers));
    private static void Main(string[] args)
    {
        try
        {
            string game = args.Length > 0 ? args[0] : @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
            int contract = BuildingScanBinaryContract.Verify(game, timingFixture: typeof(DDEN.NetPerfTracker.Enhanced.DeepHooks));
            Console.WriteLine("PASS " + contract + " actual DLL building scan contracts");
            ModesAndSamples(); Failures(); Compatibility(); Reentrancy(); Installation();
            Console.WriteLine("PASS " + _checks + " real Harmony building scan checks; no game process or saves");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL after " + _checks + " fixture checks: " + error.GetType().FullName + ": " + error.Message);
            for (Exception inner = error.InnerException; inner != null; inner = inner.InnerException)
                Console.Error.WriteLine("Caused by " + inner.GetType().FullName + ": " + inner.Message);
            Environment.ExitCode = 1;
        }
    }
    private static void ModesAndSamples()
    {
        Reset();
        Together.LayerBuildingStream.HostRegister(); string baseline = State(); int[] oldOrder = Visits.ToArray();
        Check(oldOrder.SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }), "fixture original search sorts each category by ID");
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(false, false); ResetObjects(); ClearCalls();
            Together.LayerBuildingStream.HostRegister();
            Check(State() == baseline && Searches.All(value => value.StartsWith("old:")) && hooks.Snapshot.Samples == 0,
                "both switches off preserve every native result and effect without samples");
            hooks.Configure(true, false); ResetObjects(); ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(hooks.OptimizationActive && !hooks.MeasurementActive && hooks.Snapshot.Samples == 0,
                "optimization operates independently with measurement off");
            Check(Searches.Count == 3 && Searches.All(value => value.StartsWith("new:") && value.EndsWith(":True")),
                "optimized search keeps all three categories including inactive objects");
            Check(Visits.SequenceEqual(new[] { 2, 1, 4, 3, 6, 5 }) && State() == baseline,
                "changed enumeration order retains result set, ID repair, marker and per-object effects");
            Check(Categories.SequenceEqual(new[] { "turret", "turret", "sucker", "sucker", "heart", "heart" }),
                "category loops retain their native sequence");
            hooks.Configure(false, true); ResetObjects(); ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(!hooks.OptimizationActive && hooks.MeasurementActive && Searches.All(value => value.StartsWith("old:")),
                "measurement-only mode uses the native sorted search");
            var measured = hooks.Snapshot;
            Check(measured.Samples == 1 && measured.Failures == 0 && Close(measured.LastTotalMs, 33),
                "one complete scan measures whole native call duration");
            Check(Close(measured.LastFindMs, 15) && Close(measured.LastOtherMs, 18)
                && measured.Parts.Length == 3 && measured.Parts.All(part => part.LastCount == 2 && Close(part.LastMs, 5)),
                "per-category timings and counts separate searches from remaining native work");
            Check(Close(measured.LastTotalMs, measured.LastFindMs + measured.LastOtherMs), "phase totals do not double count parent and child durations");
            _now += 30; hooks.Tick();
            Check(hooks.Snapshot.Samples == 1 && Close(hooks.Snapshot.LastTotalMs, 33), "idle update retains the last real scan instead of flashing zero");
            hooks.Configure(true, true);
            Check(hooks.Snapshot.Samples == 0 && hooks.Snapshot.PeakTotalMs == 0, "changing algorithm starts a new comparison sample set");
            ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 1 && Searches.All(value => value.StartsWith("new:")), "both switches cooperate without losing measurement");
            Together.Net.IsServer = false; ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(!hooks.OptimizationActive && !hooks.MeasurementActive && Searches.Count == 0 && hooks.Snapshot.Samples == 1,
                "client path preserves the native early return without a fake sample");
            Together.Net.IsServer = true; Together.Net.IsRunning = false; ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(Searches.Count == 3 && Searches.All(value => value.StartsWith("old:")) && hooks.Snapshot.Samples == 1,
                "non-running session queries remain native and do not add samples");
            Together.Net.IsRunning = true; ClearCalls();
            Exception threadFailure = null;
            var thread = new Thread(() => { try { Together.LayerBuildingStream.HostRegister(); } catch (Exception error) { threadFailure = error; } });
            thread.Start(); thread.Join();
            Check(threadFailure == null && Searches.Count == 3 && Searches.All(value => value.StartsWith("old:")) && hooks.Snapshot.Samples == 1,
                "off-main-thread call falls through to original query and cannot modify samples");
            hooks.Configure(false, false); ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(Searches.All(value => value.StartsWith("old:")) && hooks.Snapshot.Samples == 0, "disabling restores native calls and clears the previous mode statistics");
            hooks.Configure(false, true); WorldReady = false; Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 0, "world-not-ready native early return is not a completed scan");
            WorldReady = true;
            foreach (Type type in Objects.Keys.ToArray()) Objects[type] = new UnityEngine.Object[0];
            Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 1 && hooks.Snapshot.Parts.All(part => part.LastCount == 0), "a complete empty-world search is a valid zero-object sample");
        }
        Check(Harmony.GetPatchInfo(Register)?.Owners.Contains(BuildingScanHooks.Owner) != true, "dispose removes the building adapter hooks");
    }
    private static void Failures()
    {
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true);
            _businessFailure = new InvalidOperationException("fixture business failure");
            Exception seen = null; try { Together.LayerBuildingStream.HostRegister(); } catch (Exception error) { seen = error; }
            Check(ReferenceEquals(seen, _businessFailure) && Visits.Count == 1 && Searches.Count == 1,
                "business exception keeps identity and never replays previously processed entities");
            Check(hooks.Snapshot.Samples == 0 && hooks.Snapshot.Failures == 1, "failed business call is counted separately from completed timing samples");
            _businessFailure = null; Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 1 && hooks.Snapshot.Failures == 1, "next successful call recovers cleanly after a native business exception");
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(false, true); _failOriginal = typeof(CeilingTurret);
            _searchFailure = new InvalidOperationException("fixture original search failure");
            Exception seen = null; try { Together.LayerBuildingStream.HostRegister(); } catch (Exception error) { seen = error; }
            Check(ReferenceEquals(seen, _searchFailure) && Searches.Count == 1 && Visits.Count == 0,
                "native search exception is not swallowed or retried");
            Check(hooks.Snapshot.Samples == 0 && hooks.Snapshot.Failures == 1, "failed native search produces no completed timing sample");
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true); _failUnsorted = typeof(BloodSuckerScript);
            _searchFailure = new InvalidOperationException("fixture new API unavailable");
            Together.LayerBuildingStream.HostRegister();
            Check(Visits.Count == 6 && Visits.Distinct().Count() == 6 && Searches.Count(value => value.StartsWith("new:")) == 2
                && Searches.Count(value => value.StartsWith("old:")) == 2,
                "new search failure retries only that query and remaining queries fall back without replaying registration");
            Check(hooks.Problem != null && !hooks.OptimizationActive && _reports == 1, "search fallback latches a single reported optimization failure");
            ClearCalls(); Together.LayerBuildingStream.HostRegister();
            Check(Searches.Count == 3 && Searches.All(value => value.StartsWith("old:")) && _reports == 1,
                "latched search fault preserves later native scans without log flooding");
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true); _failUnsorted = _failOriginal = typeof(CeilingTurret);
            _searchFailure = new InvalidOperationException("fixture both APIs fail");
            Exception seen = null; try { Together.LayerBuildingStream.HostRegister(); } catch (Exception error) { seen = error; }
            Check(ReferenceEquals(seen, _searchFailure) && Searches.Count == 2 && Visits.Count == 0,
                "failed fallback preserves the original search exception and stops without replay");
        }
    }
    private static void Foreign() { _foreignCalls++; }
    private static bool Skip() { _foreignCalls++; return false; }
    private static void Compatibility()
    {
        Reset(); var timing = new Harmony("com.dden.perfdeep");
        try
        {
            timing.Patch(Register, prefix: new HarmonyMethod(typeof(DDEN.NetPerfTracker.Enhanced.DeepHooks), "Before"),
                finalizer: new HarmonyMethod(typeof(DDEN.NetPerfTracker.Enhanced.DeepHooks), "After"));
            using (var hooks = New())
            {
                hooks.Install(); hooks.Configure(true, true); Together.LayerBuildingStream.HostRegister();
                Check(hooks.Problem == null && hooks.Snapshot.Samples == 1 && DDEN.NetPerfTracker.Enhanced.DeepHooks.BeforeCalls == 1
                    && DDEN.NetPerfTracker.Enhanced.DeepHooks.AfterCalls == 1, "reviewed Enhanced timing pair coexists with search optimization");
            }
            Check(Harmony.GetPatchInfo(Register)?.Owners.Contains(timing.Id) == true, "adapter disposal preserves another owner's timing hooks");
        }
        finally { timing.UnpatchSelf(); }
        Reset(); var foreign = new Harmony("fixture.building.foreign");
        try
        {
            foreign.Patch(Register, prefix: new HarmonyMethod(typeof(BuildingScanFixture), nameof(Foreign)));
            using (var hooks = New())
            {
                hooks.Install(); hooks.Configure(true, true); Together.LayerBuildingStream.HostRegister();
                Check(hooks.Problem != null && !hooks.OptimizationActive && Searches.All(value => value.StartsWith("old:"))
                    && _foreignCalls == 1, "unknown pre-existing patch refuses optimization and preserves foreign behavior");
            }
        }
        finally { foreign.UnpatchSelf(); }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true); Together.LayerBuildingStream.HostRegister(); ClearCalls();
            try
            {
                foreign.Patch(Register, prefix: new HarmonyMethod(typeof(BuildingScanFixture), nameof(Foreign)));
                _now += 2; hooks.Tick(); Together.LayerBuildingStream.HostRegister();
                Check(hooks.Problem != null && !hooks.OptimizationActive && Searches.All(value => value.StartsWith("old:"))
                    && _foreignCalls == 1, "periodic audit restores native search after a late unknown patch");
            }
            finally { foreign.UnpatchSelf(); }
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true);
            try
            {
                // Exercise the interval before the next audit: a foreign skip cannot become a fake completed scan.
                foreign.Patch(Register, prefix: new HarmonyMethod(typeof(BuildingScanFixture), nameof(Skip)) { priority = Priority.First });
                Together.LayerBuildingStream.HostRegister();
                Check(Searches.Count == 0 && hooks.Snapshot.Samples == 0 && hooks.Snapshot.Failures == 0, "skipped native body never publishes a zero-time sample");
            }
            finally { foreign.UnpatchSelf(); }
        }
        Reset();
        try
        {
            timing.Patch(Register, prefix: new HarmonyMethod(typeof(BuildingScanFixture), nameof(Foreign)));
            using (var hooks = New())
            { hooks.Install(); hooks.Configure(true, true); Check(hooks.Problem != null && !hooks.OptimizationActive, "known timing owner alone does not authorize an arbitrary patch"); }
        }
        finally { timing.UnpatchSelf(); }
        Reset();
        try
        {
            timing.Patch(Register, prefix: new HarmonyMethod(typeof(WrongTimingHooks), "Before"), finalizer: new HarmonyMethod(typeof(WrongTimingHooks), "After"));
            using (var hooks = New(resolver: name => name == "DDEN.NetPerfTracker.Enhanced.DeepHooks" ? typeof(WrongTimingHooks) : DDEN.Shared.Reflect.Type(name)))
            { hooks.Install(); hooks.Configure(true, true); Check(hooks.Problem != null && !hooks.OptimizationActive, "changed timing state signature fails compatibility review"); }
        }
        finally { timing.UnpatchSelf(); }
    }
    private static void Reentrancy()
    {
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true);
            _duringProcess = () => hooks.Configure(false, true);
            Together.LayerBuildingStream.HostRegister();
            Check(Visits.Count == 6 && Visits.Distinct().Count() == 6 && Searches.Skip(1).All(value => value.StartsWith("old:")),
                "reentrant mode change falls through for subsequent searches without repeating business work");
            Check(hooks.Snapshot.Samples == 0 && hooks.Snapshot.Failures == 0, "reentrant mode change discards mixed-mode timing");
            Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 1, "next stable mode obtains an unmixed sample");
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true); _duringProcess = hooks.Dispose;
            Together.LayerBuildingStream.HostRegister();
            Check(Visits.Count == 6 && Visits.Distinct().Count() == 6 && Searches.Skip(1).All(value => value.StartsWith("old:")),
                "reentrant disposal finishes native scan once and restores subsequent queries");
            Check(Harmony.GetPatchInfo(Register)?.Owners.Contains(BuildingScanHooks.Owner) != true,
                "deferred disposal removes owned hooks after the active call exits");
        }
        Reset();
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(false, true); _duringProcess = Together.LayerBuildingStream.HostRegister;
            Together.LayerBuildingStream.HostRegister();
            Check(Visits.Count == 12 && Searches.Count == 6, "nested original calls each complete their own business traversal");
            Check(hooks.Snapshot.Samples == 0 && hooks.Snapshot.LastOtherMs >= 0,
                "nested scans discard overlapping timings instead of double-counting phases");
            Together.LayerBuildingStream.HostRegister();
            Check(hooks.Snapshot.Samples == 1, "non-overlapping scan after recursion is sampled normally");
        }
    }
    private static void Installation()
    {
        Reset(); bool rejected = false;
        try { using (var hooks = New(pin: true)) { hooks.Install(); rejected = hooks.Problem != null; } }
        catch (NotSupportedException) { rejected = true; }
        Check(rejected && Harmony.GetPatchInfo(Register)?.Owners.Contains(BuildingScanHooks.Owner) != true,
            "unreviewed binary identity refuses installation without leaving a patch");
        rejected = false;
        try
        {
            using (var hooks = New(resolver: name => name == "Together.LayerBuildingStream" ? typeof(BrokenBuildingStream) : DDEN.Shared.Reflect.Type(name)))
            { hooks.Install(); rejected = hooks.Problem != null; }
        }
        catch (Exception) { rejected = true; }
        Check(rejected && Harmony.GetPatchInfo(typeof(BrokenBuildingStream).GetMethod("HostRegister"))?.Owners.Contains(BuildingScanHooks.Owner) != true,
            "unexpected search-call shape refuses installation and cleans partial hooks");
        using (var hooks = New())
        {
            hooks.Install(); hooks.Configure(true, true); Together.LayerBuildingStream.HostRegister();
            Check(hooks.Problem == null && hooks.Snapshot.Samples == 1, "a failed installation leaves no stale singleton blocking the next valid adapter");
        }
    }
}
