using System.Diagnostics;
using System.Runtime.InteropServices;
using DDEN.reducer.Core;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static partial class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); _checks++; }
    private static void Until(Func<bool> condition, string message)
    {
        var watch = Stopwatch.StartNew();
        while (!condition()) { if (watch.ElapsedMilliseconds > 6000) throw new Exception("Timeout: " + message); Thread.Sleep(1); }
        _checks++;
    }
    private static void Main(string[] args)
    {
        BridgeChecks(); Heatmap(); Observation();
        using var binary = ModuleDefinition.ReadModule(Path.Combine(FindRepository(), "src/DDEN.tools/DDEN.reducer/bin/Release/DDEN.reducer.dll"));
        Check(binary.Assembly.Name.Name == "DDEN.reducer", "renamed assembly");
        Check(!binary.AssemblyReferences.Any(a => a.Name == "CasualtiesMP" || a.Name == "0Harmony"), "viewer has no MP or Harmony dependency");
        Check(!binary.AssemblyReferences.Any(a => a.Name == "DDEN.ModLoader") && binary.AssemblyReferences.Any(a => a.Name == "DDEN.Shared"), "ModLoader is optional, Shared is required");
        Check(!binary.Types.Any(t => t.Name.Contains("Checkpoint") || t.Name.Contains("Regression") || t.Name.Contains("Coordination") || t.Name.Contains("BuildingScan")), "removed gameplay adapters are absent");
        var plugin = binary.Types.Single(t => t.Name == "ReducerPlugin");
        string release = ((string)binary.Assembly.CustomAttributes.Single(a => a.AttributeType.Name == "AssemblyInformationalVersionAttribute").ConstructorArguments[0].Value).Split('+')[0];
        Check(plugin.Methods.Single(m => m.Name == "get_Version").Body.Instructions.Any(i => Equals(i.Operand, release)), "manager version matches compiled release");
        Check(plugin.CustomAttributes.Single(a => a.AttributeType.Name == "BepInPlugin").ConstructorArguments[0].Value.Equals("com.dden.morethreadonmp"), "configuration identity retained");
        var defaults = plugin.Methods.Single(m => m.Name == "Awake").Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToArray();
        Check(!defaults.Contains("CheckpointSaveWorker") && !defaults.Contains("HostSimulationRadius"), "retired configuration no longer bound");
        Console.WriteLine("PASS " + _checks + " reducer checks; optional bridge, thread observation, heatmap and compiled scope; no game started");
    }
    private static string FindRepository()
    {
        for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "src/DDEN.tools/DDEN.reducer/DDEN.reducer.csproj"))) return directory.FullName;
        throw new DirectoryNotFoundException("Run from within the CUmod repository.");
    }
    private static void Observation()
    {
        Check(ThreadObservationClock.Now >= 0, "sampling clock uses monotonic milliseconds");
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        { Console.WriteLine("Native thread observation skipped on a non-Windows host."); return; }
        int ownId = ThreadRoles.Register("main");
        try
        {
            Check(ownId != 0 && ThreadRoles.Names[ownId] == "main", "observer identifies the current test thread without changing scheduling");
            var before = WindowsThreadTimes.Read().Single(row => row.Id == ownId);
            var busy = Stopwatch.StartNew();
            while (busy.ElapsedMilliseconds < 80) Thread.SpinWait(1000);
            var after = WindowsThreadTimes.Read().Single(row => row.Id == ownId);
            Check(before.Available && after.Available && before.Created == after.Created && after.CpuMs > before.CpuMs,
                "read-only native CPU counters measure actual test-thread work");
            int monitorId = 0;
            using (var sampler = new ThreadSampler(500))
            {
                Check(sampler.IntervalMilliseconds == 500, "0.5-second sampling option");
                sampler.SetInterval(1000); Check(sampler.IntervalMilliseconds == 1000, "1-second sampling option");
                sampler.SetInterval(3000); Check(sampler.IntervalMilliseconds == 3000, "3-second sampling option");
                sampler.SetInterval(2000); Check(sampler.IntervalMilliseconds == 3000, "unsupported intervals use the bounded default");
                sampler.SetInterval(500);
                Until(() => sampler.Snapshot.Rows.Any(row => row.Available) || sampler.Snapshot.Error != null,
                    "two real observations produce CPU deltas");
                var snapshot = sampler.Snapshot;
                Check(snapshot.Error == null && snapshot.Rows.Length > 0, "test-process observation succeeds");
                Check(snapshot.Rows.Select(row => row.Id).Distinct().Count() == snapshot.Rows.Length, "one cell per OS thread identity");
                Check(snapshot.Rows.All(row => !row.Available || row.Load >= 0 && row.Load <= 1), "observed CPU fractions remain within one logical core");
                Check(snapshot.Rows.Any(row => row.Id == ownId && row.Role == "main"), "registered main thread is present in the observation");
                monitorId = snapshot.Rows.Single(row => row.Role == "monitor").Id;
            }
            Check(monitorId != 0 && !ThreadRoles.Names.ContainsKey(monitorId), "disposing observation joins its sampler and removes its role");
        }
        finally { ThreadRoles.Remove(ownId); }
        Check(!ThreadRoles.Names.ContainsKey(ownId), "main observation role is removed without touching OS thread settings");
    }
    private static void Heatmap()
    {
        var rows = new[]
        {
            new ThreadLoad { Id = 40, Role = "game", Available = true, Load = 0, RecentLoad = 0 },
            new ThreadLoad { Id = 4, Role = "prepare" }, new ThreadLoad { Id = 3, Role = "send" },
            new ThreadLoad { Id = 2, Role = "receive" }, new ThreadLoad { Id = 1, Role = "main" },
            new ThreadLoad { Id = 8, Role = "monitor", Available = true, RecentLoad = .001 },
            new ThreadLoad { Id = 9, Role = "game", Available = true, RecentLoad = .009 },
            new ThreadLoad { Id = 10, Role = "game", Available = true, RecentLoad = .01 },
            new ThreadLoad { Id = 11, Role = "monitor", Available = true, RecentLoad = .02 }
        };
        var snapshot = new ThreadSnapshot { Rows = rows };
        Check(ThreadHeatmap.Select(snapshot, false).Select(row => row.Id).SequenceEqual(new[] { 1, 10, 11 }),
            "only main is always visible; all other roles, including obsolete worker labels, use the inclusive 1% activity cutoff");
        Check(ThreadHeatmap.IsCore("main") && !ThreadHeatmap.IsCore("send") && !ThreadHeatmap.IsCore("receive")
            && !ThreadHeatmap.IsCore("prepare") && !ThreadHeatmap.IsCore("monitor"), "only the game main thread receives the core badge");
        Check(ThreadHeatmap.Select(snapshot, true).Length == rows.Length, "show-all includes every observed thread");
        Check(ThreadHeatmap.Select(snapshot, false).Select(row => row.Id).SequenceEqual(ThreadHeatmap.Select(new ThreadSnapshot { Rows = rows.Reverse().ToArray() }, false).Select(row => row.Id)),
            "main-first and ID ordering stays stable across enumeration changes");
        var history = new ThreadActivityWindow();
        var thread = new ThreadLoad { Id = 55, Started = 10, Role = "game", Available = true, Load = .3 };
        history.Update(thread, 0); Check(thread.RecentLoad == .3, "recent active thread is visible");
        thread.Load = 0; history.Update(thread, 3000); Check(thread.RecentLoad == .3, "brief idle periods do not flicker");
        history.Update(thread, 6001); Check(thread.RecentLoad == 0, "old activity expires after six seconds");
        thread.Load = .5; history.Update(thread, 7000); thread.Started = 20; thread.Load = 0; history.Update(thread, 8000);
        Check(thread.RecentLoad == 0, "reused OS thread IDs do not inherit old activity");
        thread.Load = .8; history.Update(thread, 9000); history.Retain(Array.Empty<int>()); thread.Load = 0; history.Update(thread, 10000);
        Check(thread.RecentLoad == 0, "terminated threads lose their history");
        thread.Available = false; thread.Load = 1; history.Update(thread, 11000);
        Check(thread.RecentLoad == 0, "an unavailable observation cannot fabricate busy history");
        Check(ThreadHeatmap.SampleInterval(3000) == 3000 && ThreadHeatmap.SampleInterval(2000) == 3000, "only supported observation intervals are accepted");
        foreach (int count in new[] { 0, 1, 13, 116, 512, 4096 })
        foreach (float width in new[] { 240f, 480f, 960f, 1260f })
        foreach (float height in new[] { 80f, 180f })
        {
            var grid = new ThreadGrid(count, width, height);
            Check(count == 0 ? grid.Height == 0 : grid.Columns * grid.Rows >= count && grid.Cell > 0
                && grid.Columns * grid.Cell + (grid.Columns - 1) * grid.Gap <= width + .02f && grid.Height <= height + .02f,
                "thread cells fit available width and height: " + count + "/" + width);
        }
    }
}
