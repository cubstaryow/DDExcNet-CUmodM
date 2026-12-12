using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DDEN.ModLoader
{
    internal enum LoadingStage { Preload, Engine, Plugins, Complete, Failed }

    internal sealed class LoadingProgressSnapshot
    {
        internal LoadingStage Stage { get; }
        internal string CurrentPlugin { get; }
        internal string Error { get; }
        internal int Completed { get; }
        internal int Total { get; }
        internal double ElapsedSeconds { get; }
        internal double IdleSeconds { get; }
        internal double TerminalSeconds { get; }
        internal bool IsTerminal => Stage == LoadingStage.Complete || Stage == LoadingStage.Failed;
        internal bool Stalled => !IsTerminal && IdleSeconds >= 10;
        internal bool ShouldClose => Stage == LoadingStage.Complete || Stage == LoadingStage.Failed && TerminalSeconds >= 30;

        internal LoadingProgressSnapshot(LoadingStage stage, string current, string error, int completed, int total,
            double elapsed, double idle, double terminal)
        { Stage = stage; CurrentPlugin = current; Error = error; Completed = completed; Total = total;
            ElapsedSeconds = elapsed; IdleSeconds = idle; TerminalSeconds = terminal; }
    }

    // Pure state: no native calls, Unity references, logger calls or UI waits under this lock.
    // Completed means processed candidates, including failed/skipped initialization, not successful mods.
    internal sealed class LoadingProgressState
    {
        private readonly object _gate = new object();
        private readonly Func<double> _clock;
        private bool _started, _pluginOpen;
        private LoadingStage _stage;
        private string _current = "", _error = "";
        private int _completed, _total;
        private double _startAt, _advanceAt, _terminalAt;

        internal LoadingProgressState(Func<double> clock = null)
        { _clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency); }
        private bool Terminal => _stage == LoadingStage.Complete || _stage == LoadingStage.Failed;
        private void EnsureStarted(double now)
        { if (_started) return; _started = true; _startAt = _advanceAt = now; }
        internal void Start() { lock (_gate) EnsureStarted(_clock()); }
        internal void EngineReady()
        {
            lock (_gate)
            {
                double now = _clock(); EnsureStarted(now);
                if (Terminal || _stage >= LoadingStage.Engine) return;
                _stage = LoadingStage.Engine; _advanceAt = now;
            }
        }
        internal void BeginPlugins(int total = 0)
        {
            lock (_gate)
            {
                double now = _clock(); EnsureStarted(now); if (Terminal) return;
                int known = total > 0 && total <= 1000000 && total >= _completed ? total : 0;
                bool changed = _stage != LoadingStage.Plugins || known > 0 && known != _total;
                _stage = LoadingStage.Plugins;
                if (known > 0) _total = known;
                if (changed) _advanceAt = now;
            }
        }
        internal void BeginPlugin(string name)
        {
            lock (_gate)
            {
                double now = _clock(); EnsureStarted(now); if (Terminal) return;
                string clean = Clean(name, 160);
                if (_pluginOpen && _current == clean) return;
                _stage = LoadingStage.Plugins; _current = clean; _pluginOpen = true; _advanceAt = now;
            }
        }
        internal void CompletePlugin(string name)
        {
            lock (_gate)
            {
                if (Terminal || !_pluginOpen || _current != Clean(name, 160)) return;
                _completed++; _pluginOpen = false; _current = ""; _advanceAt = _clock();
                // A changed/incorrect candidate total must not create a fake percentage.
                if (_total > 0 && _completed > _total) _total = 0;
            }
        }
        internal void Complete()
        {
            lock (_gate)
            {
                double now = _clock(); EnsureStarted(now); if (Terminal) return;
                _stage = LoadingStage.Complete; _terminalAt = _advanceAt = now; _pluginOpen = false;
            }
        }
        internal void Fail(string detail)
        {
            lock (_gate)
            {
                double now = _clock(); EnsureStarted(now); if (Terminal) return;
                _stage = LoadingStage.Failed; _error = Clean(detail, 320); _terminalAt = _advanceAt = now;
            }
        }
        internal LoadingProgressSnapshot Capture()
        {
            lock (_gate)
            {
                double now = _clock();
                return new LoadingProgressSnapshot(_stage, _current, _error, _completed, _total,
                    _started ? Math.Max(0, now - _startAt) : 0, _started ? Math.Max(0, now - _advanceAt) : 0,
                    Terminal ? Math.Max(0, now - _terminalAt) : 0);
            }
        }
        private static string Clean(string value, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            value = value.Trim(); if (value.Length > maximum) value = value.Substring(0, maximum);
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++) if (char.IsControl(chars[i])) chars[i] = ' ';
            return new string(chars);
        }
    }

    internal static class LoadingProgress
    {
        private static readonly LoadingProgressState State = new LoadingProgressState();
        private static int _windowStarted;

        // openWindow=false exists for offline fixtures. The normal entry remains Start().
        internal static void Start(bool openWindow = true)
        {
            try
            {
                State.Start();
                LoaderTelemetry.NoteSnapshot(State.Capture());
                bool suppressSplash = string.Equals(Environment.GetEnvironmentVariable("DDEN_MANAGER_SUPPRESS_SPLASH"), "1", StringComparison.Ordinal);
                if (!openWindow || suppressSplash || !AllowsWindow(Environment.GetCommandLineArgs()) || !RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                    || Interlocked.CompareExchange(ref _windowStarted, 1, 0) != 0) return;
                var worker = new Thread(() => { try { NativeLoadingWindow.Run(Capture); } catch { } })
                    { IsBackground = true, Name = "MPreducer startup progress" };
                worker.Start(); // No join, cross-thread SendMessage or native operation on the loader thread.
            }
            catch { } // Optional progress must never turn a loader error into another startup failure.
        }
        internal static void EngineReady()
        {
            try
            {
                State.EngineReady();
                LoaderTelemetry.NoteSnapshot(State.Capture());
            }
            catch { }
        }
        internal static void BeginPlugins(int total = 0)
        {
            try
            {
                State.BeginPlugins(total);
                LoaderTelemetry.NoteSnapshot(State.Capture());
            }
            catch { }
        }
        internal static void BeginPlugin(string name)
        {
            try
            {
                State.BeginPlugin(name);
                LoaderTelemetry.NoteSnapshot(State.Capture(), beginPlugin: name);
            }
            catch { }
        }
        internal static void CompletePlugin(string name)
        {
            try
            {
                State.CompletePlugin(name);
                LoaderTelemetry.NoteSnapshot(State.Capture(), completedPlugin: name);
            }
            catch { }
        }
        internal static void Complete()
        {
            try
            {
                State.Complete();
                LoaderTelemetry.NoteSnapshot(State.Capture());
            }
            catch { }
        }
        internal static void Fail(string detail)
        {
            try
            {
                State.Fail(detail);
                LoaderTelemetry.NoteSnapshot(State.Capture());
            }
            catch { }
        }
        internal static LoadingProgressSnapshot Capture() => State.Capture();
        internal static bool AllowsWindow(string[] arguments)
        {
            foreach (string argument in arguments ?? Array.Empty<string>())
                if (string.Equals(argument, "-batchmode", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(argument, "-nographics", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}
