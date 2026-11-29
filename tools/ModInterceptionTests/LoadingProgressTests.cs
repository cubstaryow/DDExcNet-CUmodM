using System;
using BepInEx.Logging;
using DDEN.ModLoader;

internal static class LoadingProgressTests
{
    private static void Check(bool value, string message) => Program.Check(value, message);
    internal static void Run()
    {
        double clock = 0;
        var state = new LoadingProgressState(() => clock);
        state.Start(); clock = 11;
        Check(state.Capture().Stage == LoadingStage.Preload && state.Capture().Stalled && state.Capture().ElapsedSeconds == 11,
            "no-progress indicator uses elapsed time without claiming a percent complete");
        state.EngineReady();
        Check(state.Capture().Stage == LoadingStage.Engine && !state.Capture().Stalled, "engine readiness advances progress and refreshes idle time");
        state.BeginPlugins(3); state.BeginPlugin("Alpha\nPlugin");
        Check(state.Capture().CurrentPlugin == "Alpha Plugin" && state.Capture().Total == 3 && state.Capture().Completed == 0,
            "current loader candidate is bounded/sanitized and not counted complete at entry");
        state.CompletePlugin("Wrong"); state.CompletePlugin("Alpha\nPlugin"); state.CompletePlugin("Alpha\nPlugin");
        Check(state.Capture().Completed == 1, "mismatched and repeated completion cannot inflate the processed count");
        state.EngineReady();
        Check(state.Capture().Stage == LoadingStage.Plugins, "a repeated engine-ready notification cannot reverse plugin progress");
        state.BeginPlugins(1); state.BeginPlugin("Beta"); state.CompletePlugin("Beta");
        Check(state.Capture().Completed == 2 && state.Capture().Total == 0, "an inconsistent candidate count becomes unknown rather than a fake percentage");
        state.Complete();
        Check(state.Capture().ShouldClose && state.Capture().IsTerminal, "completed loader progress closes without waiting on the loader thread");
        state.Fail("late failure");
        Check(state.Capture().Stage == LoadingStage.Complete, "terminal completion cannot be rewritten by delayed notifications");
        state = new LoadingProgressState(() => clock);
        state.Start(); state.Fail(new string('x', 400) + "\n"); state.Complete();
        Check(state.Capture().Stage == LoadingStage.Failed && state.Capture().Error.Length <= 320 && !state.Capture().ShouldClose,
            "failure remains visible and bounded even if completion follows");
        clock += 29;
        Check(!state.Capture().ShouldClose, "failure display remains for the first 29 seconds");
        clock++;
        Check(state.Capture().ShouldClose, "failure display has a bounded lifetime");
        Check(!LoadingProgress.AllowsWindow(new[] { "-NOGRAPHICS" }) && !LoadingProgress.AllowsWindow(new[] { "-batchmode" })
            && LoadingProgress.AllowsWindow(new[] { "game.exe" }), "batch and headless flags suppress native window creation");
        LoadingProgress.Start(false);
        Check(NativeLoadingWindow.Attempts == 0, "offline progress state never creates a native window");

        foreach (string message in new[] { "0 plugins to load", "1 plugin to load", "100000 plugins to load" })
            Check(LoadingLogListener.TryReadCandidateCount(message, out _), "bounded loader count accepted: " + message);
        foreach (string message in new[] { "-1 plugins to load", "+1 plugin to load", "100001 plugins to load", "2147483647 plugins to load", "1 plugins to load!", " 1 plugin to load", "1  plugin to load", "foo" })
            Check(!LoadingLogListener.TryReadCandidateCount(message, out _), "unrecognized loader count ignored: " + message);
        var listener = new LoadingLogListener();
        var arbitrary = new NeverStringify();
        listener.Accept("OtherMod", "Loading [Wrong]"); listener.Accept("BepInEx", arbitrary); listener.Accept("BepInEx", new string('x', 4097));
        Check(!arbitrary.Called && LoadingProgress.Capture().Stage == LoadingStage.Preload,
            "progress ignores other mod sources, oversized messages and objects without invoking ToString");
        listener.Accept("BepInEx", "Chainloader started"); listener.Accept("BepInEx", "3 plugins to load");
        var source = new ManualLogSource("BepInEx");
        listener.LogEvent(new object(), new LogEventArgs("Loading [Alpha 1.0]", LogLevel.Info, source));
        Check(LoadingProgress.Capture().CurrentPlugin == "Alpha 1.0" && LoadingProgress.Capture().Completed == 0,
            "log listener uses event source identity and reports the candidate currently initializing");
        listener.Accept("BepInEx", "Loading [Beta 1.0]");
        Check(LoadingProgress.Capture().Completed == 1 && LoadingProgress.Capture().CurrentPlugin == "Beta 1.0",
            "a new candidate completes the preceding attempt without claiming all candidates succeeded");
        LoadingLogListener.Attach(); int registered = Logger.Listeners.Count;
        foreach (var sink in Logger.Listeners) sink.LogEvent(source, new LogEventArgs("Chainloader startup complete", LogLevel.Message, source));
        Check(Logger.Listeners.Count == registered && LoadingProgress.Capture().Stage == LoadingStage.Complete,
            "terminal log dispatch does not mutate the logger listener collection while it is enumerated");
        listener.Accept("BepInEx", "Chainloader startup complete"); listener.Accept("BepInEx", "Loading [Late]");
        Check(LoadingProgress.Capture().Stage == LoadingStage.Complete, "late log noise cannot reopen completed progress");
        listener.Dispose(); listener.LogEvent(null, null);
    }
    private sealed class NeverStringify
    { internal bool Called; public override string ToString() { Called = true; throw new Exception("must not call"); } }
}
