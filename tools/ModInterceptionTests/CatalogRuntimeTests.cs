#if NETFX_RUNTIME
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DDEN.ModLoader;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal static class CatalogRuntimeTests
{
    private static JObject Snapshot() => JObject.Parse(RuntimeBridge.GetSnapshotJson());
    private static Component Register(Assembly assembly) => RuntimeHooks.CreatePlugin(new GameObject(), assembly.GetTypes()[0]);
    internal static void Run()
    {
        RuntimeHooks.Shutdown();
        string priorProblem = Bootstrap.Problem;
        try
        {
            Bootstrap.Problem = "";
            var assemblies = Enumerable.Range(0, 4).Select(_ => CatalogFixture.Create(64, 2)).ToArray();
            foreach (var assembly in assemblies) Register(assembly);
            var snapshot = Snapshot();
            Program.Check(snapshot["entries"].Count() == 256 && !(bool)snapshot["catalog"]["limited"]
                && string.IsNullOrEmpty((string)snapshot["problem"]),
                "exactly 256 globally unique callbacks remain healthy without reporting omitted entries");
            Register(assemblies[0]);
            Register(CatalogFixture.Create(0, 3));
            snapshot = Snapshot();
            Program.Check(snapshot["entries"].Count() == 256 && !(bool)snapshot["catalog"]["limited"],
                "repeat discovery and assemblies with no unique callbacks do not turn a full catalog into truncation");

            Bootstrap.Problem = "timing_patch_unavailable";
            Register(CatalogFixture.Create(1));
            snapshot = Snapshot();
            Program.Check(snapshot["entries"].Count() == 256 && (bool)snapshot["catalog"]["limited"]
                && (bool)snapshot["catalog"]["entryLimitReached"] && !(bool)snapshot["catalog"]["assemblyLimitReached"],
                "an actually omitted 257th unique callback reports global coverage separately from assembly capacity");
            Program.Check((string)snapshot["problem"] == "timing_patch_unavailable",
                "catalog capacity cannot replace an existing runtime failure");

            RuntimeHooks.Shutdown();
            Bootstrap.Problem = "";
            var oversized = CatalogFixture.Create(129);
            Register(oversized);
            snapshot = Snapshot();
            var catalog = snapshot["catalog"];
            var detail = catalog["assemblies"].Single();
            Program.Check(snapshot["entries"].Count() == 128 && (bool)catalog["limited"]
                && !(bool)catalog["entryLimitReached"] && !(bool)catalog["assemblyLimitReached"]
                && (string)detail["assembly"] == oversized.GetName().Name
                && (int)detail["retained"] == 128 && (int)detail["limit"] == 128,
                "per-assembly truncation records its own retained count without claiming a global limit");
            Program.Check(string.IsNullOrEmpty((string)snapshot["problem"]),
                "coverage truncation alone remains a healthy runtime state");
            var workerSnapshot = Task.Run(() => Snapshot()).GetAwaiter().GetResult();
            Program.Check(!workerSnapshot["entries"].Any() && !workerSnapshot["catalog"]["assemblies"].Any()
                && (string)workerSnapshot["problem"] == "snapshot_requires_main_thread",
                "worker snapshots reject both mutable catalogs before enumerating them");
            snapshot = Snapshot();
            Program.Check(snapshot["entries"].Count() == 128 && snapshot["catalog"]["assemblies"].Count() == 1
                && (string)snapshot["catalog"]["assemblies"][0]["assembly"] == oversized.GetName().Name
                && string.IsNullOrEmpty((string)snapshot["problem"]),
                "a rejected worker snapshot leaves the main-thread catalog and healthy status intact");
            RuntimeHooks.Shutdown();
            snapshot = Snapshot();
            Program.Check(!(bool)snapshot["catalog"]["limited"] && !snapshot["catalog"]["assemblies"].Any(),
                "shutdown clears coverage flags along with the discarded catalog");
        }
        finally { RuntimeHooks.Shutdown(); Bootstrap.Problem = priorProblem; }
    }
}
#endif
