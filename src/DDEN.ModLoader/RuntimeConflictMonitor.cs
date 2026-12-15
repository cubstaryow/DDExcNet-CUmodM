using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;

namespace DDEN.ModLoader
{
    // Runtime-only monitor invoked strictly from Bootstrap.OnEngineReady() after engine readiness.
    // Explicit static constructor prevents beforefieldinit so preloader discovery never initializes Harmony metadata.
    internal static class RuntimeConflictMonitor
    {
        static RuntimeConflictMonitor() { }

        private static int _installed;
        private static int _scanCount;
        private static Timer _timer;
        private static ConflictLogListener _listener;

        internal static void Install()
        {
            if (Interlocked.CompareExchange(ref _installed, 1, 0) != 0) return;

            string eventMode = ReadEnvTrimmed("DDEN_MONITOR_EVENTS");
            bool enableEvents = !string.Equals(eventMode, "off", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(eventMode, "0", StringComparison.Ordinal);
            bool captureWarnings = !string.Equals(eventMode, "error", StringComparison.OrdinalIgnoreCase);

            if (enableEvents)
            {
                _listener = new ConflictLogListener(captureWarnings);
                try { Logger.Listeners.Add(_listener); } catch { }
            }

            try { AppDomain.CurrentDomain.ProcessExit += (_, __) => LoaderTelemetry.FlushNow(); } catch { }

            string overlapMode = ReadEnvTrimmed("DDEN_MONITOR_OVERLAPS");
            bool enableOverlaps = !string.Equals(overlapMode, "off", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(overlapMode, "0", StringComparison.Ordinal)
                && !string.Equals(overlapMode, "false", StringComparison.OrdinalIgnoreCase);

            if (enableOverlaps)
                _timer = new Timer(_ => OnTimerTick(), null, 6000, Timeout.Infinite);
        }

        private static string ReadEnvTrimmed(string name)
        {
            try { return (Environment.GetEnvironmentVariable(name) ?? "").Trim(); }
            catch { return ""; }
        }

        private static void OnTimerTick()
        {
            try
            {
                ScanHarmonyOverlaps();
            }
            finally
            {
                int count = Interlocked.Increment(ref _scanCount);
                int nextDue = count <= 1 ? 14000 : 30000;
                try { _timer?.Change(nextDue, Timeout.Infinite); } catch { }
            }
        }

        internal static void ScanHarmonyOverlaps()
        {
            try
            {
                var methods = Harmony.GetAllPatchedMethods();
                if (methods == null) return;

                var list = new List<RuntimeOverlapEntry>();
                foreach (MethodBase method in methods)
                {
                    if (method == null) continue;
                    Patches info;
                    try { info = Harmony.GetPatchInfo(method); }
                    catch { continue; }
                    if (info == null) continue;

                    var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var prefixOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var transpilerOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int prefixes = 0, postfixes = 0, transpilers = 0;

                    CollectPatches(info.Prefixes, owners, prefixOwners, ref prefixes);
                    CollectPatches(info.Postfixes, owners, null, ref postfixes);
                    CollectPatches(info.Transpilers, owners, transpilerOwners, ref transpilers);
                    int finalizers = 0;
                    CollectPatches(info.Finalizers, owners, null, ref finalizers);

                    if (owners.Count < 2) continue;

                    var sortedOwners = new string[owners.Count];
                    owners.CopyTo(sortedOwners);
                    Array.Sort(sortedOwners, StringComparer.OrdinalIgnoreCase);

                    string target = (method.DeclaringType != null ? method.DeclaringType.FullName + "." : "") + method.Name + "()";
                    list.Add(new RuntimeOverlapEntry
                    {
                        Target = target,
                        Owners = sortedOwners,
                        Prefixes = prefixes,
                        Postfixes = postfixes,
                        Transpilers = transpilers,
                        Risk = LoaderTelemetry.ClassifyOverlapRisk(prefixOwners.Count, transpilerOwners.Count, owners.Count)
                    });
                }

                list.Sort((a, b) =>
                {
                    int r = RiskRank(b.Risk).CompareTo(RiskRank(a.Risk));
                    if (r != 0) return r;
                    int o = (b.Owners?.Length ?? 0).CompareTo(a.Owners?.Length ?? 0);
                    return o != 0 ? o : string.CompareOrdinal(a.Target, b.Target);
                });

                LoaderTelemetry.UpdateRuntimeOverlaps(list);
            }
            catch { }
        }

        private static void CollectPatches(IEnumerable<Patch> patches, HashSet<string> allOwners, HashSet<string> kindOwners, ref int count)
        {
            if (patches == null) return;
            foreach (Patch p in patches)
            {
                if (p == null) continue;
                string owner = p.owner ?? "";
                if (string.IsNullOrEmpty(owner) || string.Equals(owner, RuntimeHooks.Owner, StringComparison.OrdinalIgnoreCase)) continue;
                allOwners.Add(owner);
                kindOwners?.Add(owner);
                count++;
            }
        }

        private static int RiskRank(string risk) => risk == "high" ? 3 : risk == "medium" ? 2 : 1;

        private sealed class ConflictLogListener : ILogListener
        {
            private readonly bool _captureWarnings;
            private volatile bool _disposed;

            internal ConflictLogListener(bool captureWarnings)
            {
                _captureWarnings = captureWarnings;
            }

            public void LogEvent(object sender, LogEventArgs eventArgs)
            {
                if (_disposed || eventArgs == null) return;
                try
                {
                    LogLevel level = eventArgs.Level;
                    bool isError = (level & (LogLevel.Error | LogLevel.Fatal)) != 0;
                    bool isWarn = _captureWarnings && (level & LogLevel.Warning) != 0;
                    if (!isError && !isWarn) return;

                    string text = ExtractSafeMessage(eventArgs.Data);
                    if (string.IsNullOrWhiteSpace(text)) return;

                    string source = eventArgs.Source?.SourceName ?? "";
                    if (source == "BepInEx" && text == "Error occurred starting the game")
                        LoaderTelemetry.RecordEvent("Fatal", source, "startup_fail", text);

                    string category = ClassifyMessage(text, isError, eventArgs.Data is Exception);
                    if (isWarn && category == null) return;

                    LoaderTelemetry.RecordEvent(
                        (level & LogLevel.Fatal) != 0 ? "Fatal" : isError ? "Error" : "Warning",
                        source,
                        category ?? "error",
                        text);
                }
                catch { }
            }

            private static string ExtractSafeMessage(object data)
            {
                if (data is string s) return s;
                if (data is Exception ex) return ex.GetType().Name + ": " + ex.Message;
                return null;
            }

            private static string ClassifyMessage(string text, bool isError, bool isException)
            {
                if (Contains(text, "Failed to patch") || Contains(text, "Patching exception")
                    || Contains(text, "patch skipped") || Contains(text, "Patch failed"))
                    return "patch_fail";
                if (Contains(text, "Could not find method") || Contains(text, "Could not find field")
                    || Contains(text, "Could not find type") || Contains(text, "MissingMethodException")
                    || Contains(text, "MissingFieldException") || Contains(text, "TypeLoadException"))
                    return "missing_member";
                if (Contains(text, "conflict") || Contains(text, "incompatible") || Contains(text, "already modified")
                    || Contains(text, "already loaded") || Contains(text, "冲突"))
                    return "conflict";
                if (isException || Contains(text, "Exception"))
                    return "exception";
                return isError ? "error" : null;
            }

            private static bool Contains(string haystack, string needle)
                => haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

            public void Dispose() { _disposed = true; }
        }
    }
}
