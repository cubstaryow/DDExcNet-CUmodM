using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DDEN.ModLoader
{
    internal sealed class PluginTimingEntry
    {
        internal string Name;
        internal double DurationMs;
        internal string Status;
    }

    internal sealed class RuntimeEventEntry
    {
        internal string TimeUtc;
        internal string Level;
        internal string Source;
        internal string Category;
        internal string Message;
        internal int Count = 1;
    }

    internal sealed class RuntimeOverlapEntry
    {
        internal string Target = "";
        internal string[] Owners = Array.Empty<string>();
        internal int Prefixes = 0;
        internal int Postfixes = 0;
        internal int Transpilers = 0;
        internal string Risk = "info";
    }

    // Pure .NET telemetry writer and named-pipe broadcaster.
    // Never reference UnityEngine, HarmonyLib, MonoMod, or RuntimeHooks here so the
    // preloader cold-start audit remains clean.
    internal static class LoaderTelemetry
    {
        private const int MaxRuntimeEvents = 200;
        private const int MaxOverlaps = 160;
        private const int MaxPluginTimings = 256;

        private static readonly object Gate = new object();
        private static readonly List<PluginTimingEntry> Timings = new List<PluginTimingEntry>(32);
        private static readonly List<RuntimeEventEntry> Events = new List<RuntimeEventEntry>(64);
        private static readonly List<RuntimeOverlapEntry> Overlaps = new List<RuntimeOverlapEntry>(32);
        private static readonly DateTime StartedUtc = DateTime.UtcNow;

        private static int _pid;
        private static string _gameRoot = "";
        private static string _cacheDir = "";
        private static string _pipeName = "";
        private static string _stage = "Preload";
        private static string _currentPlugin = "";
        private static string _error = "";
        private static int _completed;
        private static int _total;
        private static double _elapsedSec;
        private static bool _stalled;
        private static string _activePlugin = "";
        private static long _activePluginStartTicks;
        private static int _dirty;
        private static int _workerStarted;
        private static long _lastFlushTicks;
        private static readonly AutoResetEvent FlushSignal = new AutoResetEvent(false);

        internal static string ComputePipeName(string gameRoot)
        {
            string normalized = (gameRoot ?? "").Trim().TrimEnd('\\', '/').ToLowerInvariant();
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
                var sb = new StringBuilder(32);
                sb.Append("DDEN.ModManager.Pipe.");
                for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        internal static string ClassifyOverlapRisk(int distinctPrefixOwners, int distinctTranspilerOwners, int totalOwners)
        {
            if (distinctPrefixOwners >= 2 || distinctTranspilerOwners >= 2 || (distinctPrefixOwners >= 1 && distinctTranspilerOwners >= 1))
                return "high";
            if (totalOwners >= 2 && (distinctPrefixOwners >= 1 || distinctTranspilerOwners >= 1))
                return "medium";
            return "info";
        }

        internal static void EnsureInitialized()
        {
            lock (Gate)
            {
                if (_pid != 0) return;
                _pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                try
                {
                    Type pathsType = Type.GetType("BepInEx.Paths, BepInEx", false);
                    _gameRoot = pathsType?.GetProperty("GameRootPath")?.GetValue(null, null) as string ?? "";
                    _cacheDir = pathsType?.GetProperty("CachePath")?.GetValue(null, null) as string ?? "";
                }
                catch { _gameRoot = ""; _cacheDir = ""; }
                string envPipe = null;
                try { envPipe = Environment.GetEnvironmentVariable("DDEN_MODMANAGER_PIPE"); } catch { }
                _pipeName = !string.IsNullOrWhiteSpace(envPipe) ? envPipe.Trim() : ComputePipeName(_gameRoot);
                if (Interlocked.CompareExchange(ref _workerStarted, 1, 0) == 0)
                {
                    var worker = new Thread(FlushLoop) { IsBackground = true, Name = "DDEN.ModLoader telemetry" };
                    worker.Start();
                }
            }
        }

        internal static void NoteSnapshot(LoadingProgressSnapshot snapshot, string beginPlugin = null, string completedPlugin = null)
        {
            if (snapshot == null) return;
            try
            {
                EnsureInitialized();
                long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                lock (Gate)
                {
                    if (!string.IsNullOrEmpty(completedPlugin) && _activePlugin == completedPlugin && _activePluginStartTicks > 0)
                    {
                        double ms = Math.Max(0, (nowTicks - _activePluginStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                        AddTimingLocked(completedPlugin, ms, "ok");
                        _activePlugin = "";
                        _activePluginStartTicks = 0;
                    }
                    if (!string.IsNullOrEmpty(beginPlugin) && _activePlugin != beginPlugin)
                    {
                        _activePlugin = beginPlugin;
                        _activePluginStartTicks = nowTicks;
                    }
                    if ((snapshot.Stage == LoadingStage.Complete || snapshot.Stage == LoadingStage.Failed)
                        && !string.IsNullOrEmpty(_activePlugin) && _activePluginStartTicks > 0)
                    {
                        double ms = Math.Max(0, (nowTicks - _activePluginStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                        AddTimingLocked(_activePlugin, ms, snapshot.Stage == LoadingStage.Failed ? "failed" : "ok");
                        _activePlugin = "";
                        _activePluginStartTicks = 0;
                    }
                    _stage = snapshot.Stage.ToString();
                    _currentPlugin = snapshot.CurrentPlugin ?? "";
                    _completed = snapshot.Completed;
                    _total = snapshot.Total;
                    _elapsedSec = snapshot.ElapsedSeconds;
                    _stalled = snapshot.Stalled;
                    if (!string.IsNullOrEmpty(snapshot.Error)) _error = snapshot.Error;
                }
                ScheduleFlush();
            }
            catch { }
        }

        internal static void RecordEvent(string level, string source, string category, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            try
            {
                EnsureInitialized();
                string cleanLevel = Clean(level, 16);
                string cleanSource = Clean(source, 96);
                string cleanCategory = Clean(category, 32);
                string cleanMessage = Clean(message, 480);
                string nowUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

                lock (Gate)
                {
                    for (int i = Events.Count - 1; i >= 0; i--)
                    {
                        var existing = Events[i];
                        if (string.Equals(existing.Level, cleanLevel, StringComparison.Ordinal)
                            && string.Equals(existing.Source, cleanSource, StringComparison.Ordinal)
                            && string.Equals(existing.Category, cleanCategory, StringComparison.Ordinal)
                            && string.Equals(existing.Message, cleanMessage, StringComparison.Ordinal))
                        {
                            existing.Count++;
                            existing.TimeUtc = nowUtc;
                            if (i != Events.Count - 1)
                            {
                                Events.RemoveAt(i);
                                Events.Add(existing);
                            }
                            ScheduleFlush();
                            return;
                        }
                    }

                    if (Events.Count >= MaxRuntimeEvents) Events.RemoveAt(0);
                    Events.Add(new RuntimeEventEntry
                    {
                        TimeUtc = nowUtc,
                        Level = cleanLevel,
                        Source = cleanSource,
                        Category = cleanCategory,
                        Message = cleanMessage,
                        Count = 1
                    });
                }
                ScheduleFlush();
            }
            catch { }
        }

        internal static void UpdateRuntimeOverlaps(List<RuntimeOverlapEntry> next)
        {
            if (next == null) return;
            try
            {
                EnsureInitialized();
                int limit = Math.Min(next.Count, MaxOverlaps);
                lock (Gate)
                {
                    if (OverlapsEqualLocked(next, limit)) return;
                    Overlaps.Clear();
                    for (int i = 0; i < limit; i++) Overlaps.Add(next[i]);
                }
                ScheduleFlush();
            }
            catch { }
        }

        private static bool OverlapsEqualLocked(List<RuntimeOverlapEntry> next, int limit)
        {
            if (Overlaps.Count != limit) return false;
            for (int i = 0; i < limit; i++)
            {
                var a = Overlaps[i];
                var b = next[i];
                if (!string.Equals(a.Target, b.Target, StringComparison.Ordinal)
                    || !string.Equals(a.Risk, b.Risk, StringComparison.Ordinal)
                    || a.Prefixes != b.Prefixes
                    || a.Postfixes != b.Postfixes
                    || a.Transpilers != b.Transpilers)
                    return false;
                var ao = a.Owners ?? Array.Empty<string>();
                var bo = b.Owners ?? Array.Empty<string>();
                if (ao.Length != bo.Length) return false;
                for (int j = 0; j < ao.Length; j++)
                {
                    if (!string.Equals(ao[j], bo[j], StringComparison.Ordinal)) return false;
                }
            }
            return true;
        }

        internal static void FlushNow()
        {
            try
            {
                EnsureInitialized();
                string json = SerializeSnapshot();
                WriteCacheFile(json);
                TryPushPipe(json);
            }
            catch { }
        }

        private static void AddTimingLocked(string name, double durationMs, string status)
        {
            string clean = Clean(name, 160);
            for (int i = 0; i < Timings.Count; i++)
            {
                if (Timings[i].Name == clean)
                {
                    Timings[i].DurationMs = durationMs;
                    Timings[i].Status = status;
                    return;
                }
            }
            if (Timings.Count >= MaxPluginTimings) return;
            Timings.Add(new PluginTimingEntry { Name = clean, DurationMs = durationMs, Status = status });
        }

        private static void ScheduleFlush()
        {
            Interlocked.Exchange(ref _dirty, 1);
            FlushSignal.Set();
        }

        private static void FlushLoop()
        {
            while (true)
            {
                FlushSignal.WaitOne(1500);
                if (Interlocked.CompareExchange(ref _dirty, 0, 0) == 0) continue;

                int minIntervalMs;
                lock (Gate)
                {
                    minIntervalMs = string.Equals(_stage, "Complete", StringComparison.Ordinal) ? 1500 : 350;
                }

                long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_lastFlushTicks > 0)
                {
                    double elapsedMs = (nowTicks - _lastFlushTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    int remainingMs = (int)Math.Ceiling(minIntervalMs - elapsedMs);
                    if (remainingMs > 15)
                        Thread.Sleep(remainingMs);
                }

                if (Interlocked.Exchange(ref _dirty, 0) == 0) continue;
                try
                {
                    _lastFlushTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                    string json = SerializeSnapshot();
                    WriteCacheFile(json);
                    TryPushPipe(json);
                }
                catch { }
            }
        }

        private static void WriteCacheFile(string json)
        {
            if (string.IsNullOrWhiteSpace(_cacheDir)) return;
            try
            {
                if (!Directory.Exists(_cacheDir)) Directory.CreateDirectory(_cacheDir);
                string target = Path.Combine(_cacheDir, "dden-loader-telemetry.json");
                string temp = target + ".tmp";
                File.WriteAllText(temp, json, Encoding.UTF8);
                if (File.Exists(target)) File.Replace(temp, target, null, true);
                else File.Move(temp, target);
            }
            catch
            {
                try
                {
                    string target = Path.Combine(_cacheDir, "dden-loader-telemetry.json");
                    File.WriteAllText(target, json, Encoding.UTF8);
                }
                catch { }
            }
        }

        private static void TryPushPipe(string json)
        {
            if (string.IsNullOrWhiteSpace(_pipeName)) return;
            try
            {
                using (var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out))
                {
                    client.Connect(40);
                    byte[] payload = Encoding.UTF8.GetBytes(json + "\n");
                    client.Write(payload, 0, payload.Length);
                    client.Flush();
                }
            }
            catch { }
        }

        internal static string SerializeSnapshot()
        {
            var sb = new StringBuilder(4096);
            lock (Gate)
            {
                sb.Append("{\"pid\":").Append(_pid)
                  .Append(",\"startedAtUtc\":");
                Quote(sb, StartedUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                sb.Append(",\"updatedAtUtc\":");
                Quote(sb, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                sb.Append(",\"gameRoot\":"); Quote(sb, _gameRoot);
                sb.Append(",\"pipeName\":"); Quote(sb, _pipeName);
                sb.Append(",\"stage\":"); Quote(sb, _stage);
                sb.Append(",\"currentPlugin\":"); Quote(sb, _currentPlugin);
                sb.Append(",\"completed\":").Append(_completed)
                  .Append(",\"total\":").Append(_total)
                  .Append(",\"elapsedSec\":").Append(_elapsedSec.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append(",\"stalled\":").Append(_stalled ? "true" : "false")
                  .Append(",\"error\":");
                Quote(sb, _error);

                sb.Append(",\"pluginTimings\":[");
                for (int i = 0; i < Timings.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"name\":"); Quote(sb, Timings[i].Name);
                    sb.Append(",\"durationMs\":").Append(Timings[i].DurationMs.ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(",\"status\":"); Quote(sb, Timings[i].Status);
                    sb.Append('}');
                }

                sb.Append("],\"runtimeEvents\":[");
                for (int i = 0; i < Events.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    var ev = Events[i];
                    sb.Append("{\"timeUtc\":"); Quote(sb, ev.TimeUtc);
                    sb.Append(",\"level\":"); Quote(sb, ev.Level);
                    sb.Append(",\"source\":"); Quote(sb, ev.Source);
                    sb.Append(",\"category\":"); Quote(sb, ev.Category);
                    sb.Append(",\"message\":"); Quote(sb, ev.Message);
                    sb.Append(",\"count\":").Append(ev.Count);
                    sb.Append('}');
                }

                sb.Append("],\"runtimeOverlaps\":[");
                for (int i = 0; i < Overlaps.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    var ov = Overlaps[i];
                    sb.Append("{\"target\":"); Quote(sb, ov.Target);
                    sb.Append(",\"owners\":[");
                    if (ov.Owners != null)
                    {
                        for (int j = 0; j < ov.Owners.Length; j++)
                        {
                            if (j > 0) sb.Append(',');
                            Quote(sb, ov.Owners[j]);
                        }
                    }
                    sb.Append("],\"prefixes\":").Append(ov.Prefixes)
                      .Append(",\"postfixes\":").Append(ov.Postfixes)
                      .Append(",\"transpilers\":").Append(ov.Transpilers)
                      .Append(",\"risk\":");
                    Quote(sb, ov.Risk);
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            return sb.ToString();
        }

        private static string Clean(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string trimmed = value.Trim();
            if (trimmed.Length > max) trimmed = trimmed.Substring(0, max);
            var chars = trimmed.ToCharArray();
            for (int i = 0; i < chars.Length; i++) if (char.IsControl(chars[i])) chars[i] = ' ';
            return new string(chars);
        }

        private static void Quote(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                    else if (c < 32 || char.IsSurrogate(c)) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                }
            }
            sb.Append('"');
        }
    }
}
