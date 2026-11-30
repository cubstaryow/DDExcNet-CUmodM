using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DDEN.ModLoader;

internal static class ScannerTests
{
    internal static int TypeInitializationCount;
    private static void Check(bool condition, string message) => Program.Check(condition, message);
    internal static void Run()
    {
        var entries = CapabilityScanner.Scan(typeof(ScanFixtures.Simple).Assembly);
        Func<Type, string, CapabilityEntry> find = (type, phase) => entries.Single(entry => entry.TypeName == type.FullName && entry.Phase == phase);
        var simple = find(typeof(ScanFixtures.Simple), "Update");
        Check(!simple.Protected && simple.Reason == "frequency_change_requires_opt_in", "ordinary callbacks still require explicit permission to change frequency");
        Check(find(typeof(ScanFixtures.Simple), "FixedUpdate").Protected && find(typeof(ScanFixtures.Simple), "FixedUpdate").Reason == "fixed_step_preserved",
            "FixedUpdate is discovered for timing and unconditionally protected");
        Check(find(typeof(ScanFixtures.Simple), "LateUpdate").Phase == "LateUpdate", "late callbacks have their own method/phase identity");
        Check(entries.Count(entry => entry.TypeName == typeof(ScanFixtures.Inherited).FullName && entry.MethodName == "Update") == 1
            && !entries.Any(entry => entry.TypeName == typeof(ScanFixtures.Inheritor).FullName), "inherited implementations are installed once rather than once per derived type");
        foreach (Type type in new[] { typeof(ScanFixtures.NotABehaviour), typeof(ScanFixtures.WrongReturn), typeof(ScanFixtures.WithArgument),
            typeof(ScanFixtures.StaticCallback), typeof(ScanFixtures.GenericCallback), typeof(ScanFixtures.ExternCallback), typeof(ScanFixtures.GenericBehaviour<>) })
            Check(!entries.Any(entry => entry.TypeName == type.FullName), "invalid lifecycle shape excluded: " + type.Name);
        Check(TypeInitializationCount == 0, "metadata discovery never runs candidate static constructors");
        Check(find(typeof(ScanFixtures.Scanning), "Update").Flags.Contains("Scan"), "component queries are classified through their exact method metadata");
        foreach (var pair in new[] {
            new { Type = typeof(ScanFixtures.Physics), Flag = "Physics" },
            new { Type = typeof(ScanFixtures.Network), Flag = "Network" },
            new { Type = typeof(ScanFixtures.Input), Flag = "Input" },
            new { Type = typeof(ScanFixtures.Timed), Flag = "Timing" },
            new { Type = typeof(ScanFixtures.FileRead), Flag = "FileIO" },
            new { Type = typeof(ScanFixtures.Threaded), Flag = "Threading" },
            new { Type = typeof(ScanFixtures.Reflection), Flag = "Reflection" } })
        {
            var entry = find(pair.Type, "Update");
            Check(entry.Protected && entry.Flags.Contains(pair.Flag), "critical recursive capability remains observation-only: " + pair.Flag);
        }
        var unknown = find(typeof(ScanFixtures.Unknown), "Update");
        Check(unknown.Flags.Contains("Unknown") && unknown.Reason == "incomplete_analysis_explicit_opt_in", "unresolved/virtual code is not silently certified safe");
        Check(find(typeof(ScanFixtures.Writes), "Update").Flags.Contains("StateWrite"), "state mutation is reported even when no critical API is recognized");
        foreach (string name in new[] { "DDEN.SomePlugin", "DDExcNet.Tools", "BepInEx", "UnityEngine.CoreModule", "System.Private.CoreLib", "0Harmony" })
            Check(CapabilityScanner.ExcludedAssembly(name), "infrastructure/self assembly is excluded: " + name);
        Check(!CapabilityScanner.ExcludedAssembly("CommunityGameplay") && entries.All(entry => entry.Key.StartsWith(entry.Mvid + ":", StringComparison.Ordinal)),
            "capability identities include binary MVID and stable method token");
        Check(!entries.Any(entry => entry.MethodName == "Awake" || entry.MethodName == "Start" || entry.MethodName == "OnCollisionEnter2D"),
            "initialization, coroutine and collision entrypoints are outside the scheduling catalog");

        var below = CapabilityScanner.Scan(CatalogFixture.Create(63), 64);
        Check(below.Entries.Count == 63 && !below.Truncated, "63 unique callbacks fit without a coverage warning");
        var exact = CapabilityScanner.Scan(CatalogFixture.Create(64, 96), 64);
        Check(exact.Entries.Count == 64 && !exact.Truncated,
            "64 unique callbacks plus inherited duplicates fit exactly without consuming extra capacity");
        Check(exact.Entries.Select(entry => entry.Key).Distinct().Count() == 64
            && exact.Entries.All(entry => entry.Method.ReflectedType == entry.Method.DeclaringType),
            "capacity accounting uses canonical unique method declarations");
        var overflow = CapabilityScanner.Scan(CatalogFixture.Create(65), 64);
        Check(overflow.Entries.Count == 64 && overflow.Truncated,
            "the 65th unique callback reports actual truncation while retaining the first 64");
        below = CapabilityScanner.Scan(CatalogFixture.Create(127), 128);
        exact = CapabilityScanner.Scan(CatalogFixture.Create(128, 24), 128);
        var largest = CatalogFixture.Create(129);
        overflow = CapabilityScanner.Scan(largest, 128);
        Check(below.Entries.Count == 127 && !below.Truncated && exact.Entries.Count == 128 && !exact.Truncated,
            "the expanded 128-entry budget does not warn at 127 or exactly 128 unique declarations");
        Check(overflow.Entries.Count == 128 && overflow.Truncated && CapabilityScanner.Scan(largest).Count == 128,
            "the default catalog retains 128 and reports truncation only on a 129th unique declaration");
    }
}

namespace ScanFixtures
{
    internal sealed class Simple : UnityEngine.MonoBehaviour
    {
        [MethodImpl(MethodImplOptions.NoInlining)] private void Update() { }
        private void LateUpdate() { }
        private void FixedUpdate() { }
        private void Awake() { }
        private System.Collections.IEnumerator Start() { yield return null; }
        private void OnCollisionEnter2D(object collision) { }
    }
    internal class Inherited : UnityEngine.MonoBehaviour { protected void Update() { } }
    internal sealed class Inheritor : Inherited { }
    internal sealed class NotABehaviour { private void Update() { } }
    internal sealed class WrongReturn : UnityEngine.MonoBehaviour { private int Update() => 1; }
    internal sealed class WithArgument : UnityEngine.MonoBehaviour { private void Update(int value) { } }
    internal sealed class StaticCallback : UnityEngine.MonoBehaviour { private static void Update() { } }
    internal sealed class GenericCallback : UnityEngine.MonoBehaviour { private void Update<T>() { } }
    internal sealed class GenericBehaviour<T> : UnityEngine.MonoBehaviour { private void Update() { } }
    internal sealed class ExternCallback : UnityEngine.MonoBehaviour { [DllImport("owned-test-never-loaded")] private static extern void Update(); }
    internal sealed class InitializationTrap : UnityEngine.MonoBehaviour
    { static InitializationTrap() { ScannerTests.TypeInitializationCount++; } private void Update() { } }
    internal sealed class Scanning : UnityEngine.MonoBehaviour { private void Update() { GetComponentsInChildren<Simple>(); } }
    internal sealed class Physics : UnityEngine.MonoBehaviour { private void Update() { Helper(); } private void Helper() { UnityEngine.Physics2D.SyncTransforms(); } }
    internal sealed class Network : UnityEngine.MonoBehaviour { private void Update() { LiteNetLib.OwnedPeer.Send(); } }
    internal sealed class Input : UnityEngine.MonoBehaviour { private void Update() { UnityEngine.Input.GetKey(0); } }
    internal sealed class Timed : UnityEngine.MonoBehaviour { private void Update() { _ = UnityEngine.Time.deltaTime; } }
    internal sealed class FileRead : UnityEngine.MonoBehaviour { private void Update() { System.IO.File.Exists("never-read"); } }
    internal sealed class Threaded : UnityEngine.MonoBehaviour { private void Update() { System.Threading.Thread.Sleep(0); } }
    internal sealed class Reflection : UnityEngine.MonoBehaviour { private void Update() { System.Reflection.Assembly.GetExecutingAssembly(); } }
    internal interface IUnknown { void Work(); }
    internal sealed class Unknown : UnityEngine.MonoBehaviour { private IUnknown _work = null; private void Update() { _work?.Work(); } }
    internal sealed class Writes : UnityEngine.MonoBehaviour { private int _count; private void Update() { _count++; } }
}
