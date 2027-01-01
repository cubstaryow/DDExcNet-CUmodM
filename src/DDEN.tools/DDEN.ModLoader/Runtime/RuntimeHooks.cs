using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using DDEN.ModLoader.Core;
using HarmonyLib;
using UnityEngine;

namespace DDEN.ModLoader
{
    internal static class RuntimeHooks
    {
        // Suppress beforefieldinit: preloader discovery must not initialize Harmony
        // merely because this assembly contains runtime hook methods.
        static RuntimeHooks() { }

        internal const string Owner = "com.dden.mpreducer.bootstrap";
        private const int MaximumMethods = 256, MaximumAssemblies = 256;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Harmony Harmony = new Harmony(Owner);
        private static readonly MethodInfo BeforeMethod = Hook(nameof(Before)), AfterMethod = Hook(nameof(After));
        private static readonly MethodInfo LoaderTranspiler = Hook(nameof(BootstrapTranspiler)), PluginFactory = Hook(nameof(CreatePlugin));
        private static readonly Dictionary<MethodBase, EntryState> ByMethod = new Dictionary<MethodBase, EntryState>();
        private static readonly Dictionary<string, EntryState> ByKey = new Dictionary<string, EntryState>(StringComparer.Ordinal);
        private static readonly List<EntryState> Entries = new List<EntryState>();
        private static readonly HashSet<Assembly> Scanned = new HashSet<Assembly>();
        private static readonly List<CatalogLimit> CatalogLimits = new List<CatalogLimit>();
        private static bool _catalogEntryLimitReached, _catalogAssemblyLimitReached;
        private static ConditionalWeakTable<object, InstanceStates> Instances = new ConditionalWeakTable<object, InstanceStates>();
        private static readonly InterceptBudget Budget = new InterceptBudget();
        private static MethodInfo _bootstrapTarget;
        private static int _mainThread, _revision;
        private static bool _observe, _scheduling;
        private static double _budgetMs = .4;
        private static int _maxDeferredFrames = 2;
        [ThreadStatic] private static int _depth;
        internal static Func<double> ClockMilliseconds = () => Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency);

        private sealed class EntryState
        {
            internal CapabilityEntry Capability;
            internal string MetadataJson;
            internal int Index;
            internal bool Allowed, Installed, Foreign, NeedsCleanup;
            internal long Calls, Deferrals, Failures;
            internal double AverageMs, PeakMs;
            internal string Status = "observation_disabled";
        }
        private sealed class InstanceStates
        {
            internal readonly Dictionary<int, GateState> Methods = new Dictionary<int, GateState>();
        }
        private sealed class CatalogLimit
        {
            internal string Assembly;
            internal int Retained;
        }
        private struct CallStamp
        {
            internal EntryState Entry;
            internal GateState Gate;
            internal double Started;
            internal int Frame, Revision, BudgetRevision;
            internal bool Entered, AccountBudget;
        }

        internal static void InstallBootstrap()
        {
            if (Bootstrap.Registered) return;
            var target = typeof(BepInEx.Bootstrap.Chainloader).GetMethod("Start", Static, null, Type.EmptyTypes, null);
            if (target == null || target.ReturnType != typeof(void) || target.IsGenericMethod || target.GetMethodBody() == null)
                throw new NotSupportedException("Unreviewed Chainloader.Start");
            var patches = HarmonyLib.Harmony.GetPatchInfo(target);
            if (patches != null && (patches.Prefixes.Count != 0 || patches.Postfixes.Count != 0 || patches.Transpilers.Count != 0
                || patches.Finalizers.Count != 0 || patches.ILManipulators.Count != 0))
                throw new NotSupportedException("Chainloader.Start already modified");
            _bootstrapTarget = target;
            try
            {
                Harmony.Patch(target, transpiler: new HarmonyMethod(LoaderTranspiler), ilmanipulator: null);
                Bootstrap.Registered = true;
                Bootstrap.Problem = "";
            }
            catch
            {
                try { Harmony.Unpatch(target, LoaderTranspiler); _bootstrapTarget = null; }
                catch { Bootstrap.Problem = "bootstrap_cleanup_failed"; }
                throw;
            }
        }

        private static IEnumerable<CodeInstruction> BootstrapTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = typeof(GameObject).GetMethod("AddComponent", BindingFlags.Instance | BindingFlags.Public,
                null, new[] { typeof(Type) }, null);
            var matches = code.Where(instruction => (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                && Equals(instruction.operand, original)).ToArray();
            if (original == null || original.ReturnType != typeof(Component) || matches.Length != 1)
                throw new NotSupportedException("Expected one GameObject.AddComponent(Type) call");
            // Preserve labels and exception-region markers on the original call instruction.
            matches[0].opcode = OpCodes.Call; matches[0].operand = PluginFactory;
            return code;
        }

        internal static Component CreatePlugin(GameObject owner, Type pluginType)
        {
            // This catch covers our preparation only. The original creation, Awake and their exceptions are never retried.
            try
            {
                int thread = Thread.CurrentThread.ManagedThreadId;
                if (_mainThread == 0) _mainThread = thread;
                if (_mainThread == thread && pluginType != null) Scan(pluginType.Assembly);
                else if (_mainThread != thread) Problem("plugin_creation_off_main_thread");
            }
            catch (Exception error) { Problem("scan_failed:" + error.GetType().Name); }
            return owner.AddComponent(pluginType);
        }

        private static void Scan(Assembly assembly)
        {
            if (assembly == null || assembly.IsDynamic || CapabilityScanner.ExcludedAssembly(assembly.GetName().Name) || Scanned.Contains(assembly)) return;
            if (Scanned.Count >= MaximumAssemblies) { _catalogAssemblyLimitReached = true; return; }
            Scanned.Add(assembly);
            var scan = CapabilityScanner.Scan(assembly, CapabilityScanner.MaximumEntriesPerAssembly);
            int retained = 0;
            foreach (var capability in scan.Entries)
            {
                if (capability?.Method == null || ByKey.ContainsKey(capability.Key) || ByMethod.ContainsKey(capability.Method)) continue;
                if (Entries.Count >= MaximumMethods) { _catalogEntryLimitReached = true; break; }
                var state = new EntryState { Capability = capability, Index = Entries.Count };
                Entries.Add(state); ByKey.Add(capability.Key, state); ByMethod.Add(capability.Method, state);
                retained++;
                if (_observe) Install(state);
            }
            if (scan.Truncated)
            {
                string name = assembly.GetName().Name;
                var previous = CatalogLimits.Find(item => item.Assembly == name);
                if (previous != null) previous.Retained = Math.Max(previous.Retained, retained);
                else if (CatalogLimits.Count < 32) CatalogLimits.Add(new CatalogLimit { Assembly = name, Retained = retained });
            }
        }

        internal static void Configure(bool observe, bool scheduling, double budgetMs, int maxDeferredFrames)
        {
            if (!OnMain())
            {
                if (string.IsNullOrEmpty(Bootstrap.Problem)) Problem("configuration_requires_main_thread");
                return;
            }
            if (Bootstrap.Problem == "configuration_requires_main_thread") Bootstrap.Problem = "";
            bool schedule = observe && scheduling;
            double budget = Finite(budgetMs) ? Math.Max(.05, Math.Min(2, budgetMs)) : .4;
            int frames = Math.Max(0, Math.Min(8, maxDeferredFrames));
            if (_observe == observe && _scheduling == schedule && _budgetMs == budget && _maxDeferredFrames == frames) return;
            _revision++; _observe = observe; _scheduling = schedule; _budgetMs = budget; _maxDeferredFrames = frames;
            Budget.Configure(schedule, budget, frames);
            foreach (var state in Entries)
            {
                if (observe) Install(state);
                else Remove(state);
            }
        }

        internal static bool SetAllowed(string key, bool allowed)
        {
            if (!OnMain() || key == null || key.Length > 96 || !ByKey.TryGetValue(key, out var state)) return false;
            if (!allowed)
            {
                state.Allowed = false;
                if (!state.NeedsCleanup) state.Status = _observe && state.Installed ? "observing" : "observation_disabled";
                return true;
            }
            if (state.Capability.Protected || state.Capability.Phase == "FixedUpdate" || !NoForeignPatches(state, false)) return false;
            state.Allowed = true;
            return true;
        }

        private static void Install(EntryState state)
        {
            if (state.Installed) return;
            if (state.NeedsCleanup)
            {
                state.NeedsCleanup = !RemoveExact(state.Capability.Method);
                if (state.NeedsCleanup) { state.Status = "cleanup_failed_observation_disabled"; return; }
            }
            try
            {
                Harmony.Patch(state.Capability.Method,
                    prefix: new HarmonyMethod(BeforeMethod) { priority = Priority.First },
                    finalizer: new HarmonyMethod(AfterMethod) { priority = Priority.Last }, ilmanipulator: null);
                state.Installed = true; state.Status = "observing";
            }
            catch (Exception error)
            {
                state.Status = "patch_unavailable:" + error.GetType().Name;
                state.Installed = false;
                state.NeedsCleanup = !RemoveExact(state.Capability.Method);
                if (state.NeedsCleanup) state.Status = "cleanup_failed_observation_disabled";
                Problem("timing_patch_unavailable");
            }
        }

        private static void Remove(EntryState state)
        {
            if (!state.Installed && !state.NeedsCleanup) { state.Status = "observation_disabled"; return; }
            state.Installed = false;
            state.NeedsCleanup = !RemoveExact(state.Capability.Method);
            if (!state.NeedsCleanup) state.Status = "observation_disabled";
            else { state.Status = "cleanup_failed_observation_disabled"; Problem("timing_cleanup_failed"); }
        }
        private static bool RemoveExact(MethodInfo method)
        {
            bool removed = true;
            try { Harmony.Unpatch(method, BeforeMethod); } catch { removed = false; }
            try { Harmony.Unpatch(method, AfterMethod); } catch { removed = false; }
            return removed;
        }

        private static bool NoForeignPatches(EntryState state, bool requireInstalled)
        {
            try
            {
                var patches = HarmonyLib.Harmony.GetPatchInfo(state.Capability.Method);
                if (patches == null)
                {
                    state.Foreign = false;
                    if (requireInstalled) state.Status = "timing_hook_missing";
                    else RestoreQueryStatus(state);
                    return !requireInstalled;
                }
                bool foreign = patches.Transpilers.Count != 0 || patches.Postfixes.Count != 0 || patches.ILManipulators.Count != 0;
                for (int i = 0; i < patches.Prefixes.Count; i++)
                    if (patches.Prefixes[i].owner != Owner || patches.Prefixes[i].PatchMethod != BeforeMethod) foreign = true;
                for (int i = 0; i < patches.Finalizers.Count; i++)
                    if (patches.Finalizers[i].owner != Owner || patches.Finalizers[i].PatchMethod != AfterMethod) foreign = true;
                state.Foreign = foreign;
                if (foreign) { state.Status = "foreign_patch_protected"; return false; }
                if (requireInstalled && (patches.Prefixes.Count != 1 || patches.Finalizers.Count != 1))
                { state.Status = "timing_hook_missing"; return false; }
                RestoreQueryStatus(state);
                return true;
            }
            catch { state.Foreign = true; state.Status = "patch_query_failed_protected"; Problem("patch_query_failed"); return false; }
        }
        private static void RestoreQueryStatus(EntryState state)
        {
            if (state.Status == "foreign_patch_protected" || state.Status == "patch_query_failed_protected")
                state.Status = state.NeedsCleanup ? "cleanup_failed_observation_disabled"
                    : state.Installed && _observe ? "observing" : "observation_disabled";
        }

        private static bool Before(MethodBase __originalMethod, object __instance, out CallStamp __state)
        {
            __state = default;
            try
            {
                if (!_observe || !OnMain() || __instance == null || !ByMethod.TryGetValue(__originalMethod, out var entry) || !entry.Installed) return true;
                bool eligible = _depth == 0 && _scheduling && entry.Allowed && !entry.Capability.Protected
                    && entry.Capability.Phase != "FixedUpdate" && NoForeignPatches(entry, true);
                GateState gate = null;
                int frame = 0, budgetRevision = Budget.Revision;
                if (eligible)
                {
                    var states = Instances.GetValue(__instance, _ => new InstanceStates());
                    if (!states.Methods.TryGetValue(entry.Index, out gate)) { gate = new GateState(); states.Methods.Add(entry.Index, gate); }
                    frame = Time.frameCount;
                    if (!Budget.ShouldRun(gate, frame, Time.realtimeSinceStartupAsDouble, Time.unscaledDeltaTime * 1000.0, true))
                    { entry.Deferrals++; entry.Status = "explicit_trial_deferred"; return false; }
                    entry.Status = "explicit_trial";
                }
                __state = new CallStamp { Entry = entry, Gate = gate, Frame = frame, Revision = _revision,
                    BudgetRevision = budgetRevision, AccountBudget = eligible, Started = ClockMilliseconds(), Entered = true };
                _depth++;
            }
            catch { Problem("observer_failed_open"); __state = default; }
            return true;
        }

        private static void After(CallStamp __state, Exception __exception)
        {
            if (!__state.Entered) return;
            if (_depth > 0) _depth--;
            try
            {
                double elapsed = ClockMilliseconds() - __state.Started;
                if (!Finite(elapsed) || elapsed < 0) return;
                if (__state.AccountBudget) Budget.RecordCost(__state.Gate, __state.Frame, elapsed, __exception != null, __state.BudgetRevision);
                if (__state.Revision != _revision || !_observe) return;
                var entry = __state.Entry; entry.Calls++; if (__exception != null) entry.Failures++;
                entry.AverageMs = entry.Calls == 1 ? elapsed : entry.AverageMs * .875 + elapsed * .125;
                entry.PeakMs = Math.Max(entry.PeakMs, elapsed);
            }
            catch { Problem("observer_finalizer_failed"); }
        }

        internal static void ResetLearning()
        {
            if (!OnMain()) return;
            _revision++; Budget.Reset();
            foreach (var entry in Entries)
            { entry.Calls = entry.Deferrals = entry.Failures = 0; entry.AverageMs = entry.PeakMs = 0; }
        }

        internal static void Shutdown()
        {
            _revision++; _observe = _scheduling = false; Budget.Configure(false, .4, 2);
            foreach (var entry in Entries) Remove(entry);
            if (_bootstrapTarget != null)
            {
                try { Harmony.Unpatch(_bootstrapTarget, LoaderTranspiler); _bootstrapTarget = null; }
                catch { Problem("bootstrap_cleanup_failed"); return; }
            }
            if (Entries.Any(entry => entry.Installed || entry.NeedsCleanup)) return;
            Entries.Clear(); ByMethod.Clear(); ByKey.Clear(); Scanned.Clear();
            CatalogLimits.Clear(); _catalogEntryLimitReached = _catalogAssemblyLimitReached = false;
            Instances = new ConditionalWeakTable<object, InstanceStates>();
            _mainThread = 0; Bootstrap.Registered = false; Budget.Reset();
        }

        private static bool OnMain() => _mainThread != 0 && Thread.CurrentThread.ManagedThreadId == _mainThread;
        private static MethodInfo Hook(string name) => typeof(RuntimeHooks).GetMethod(name, Static);
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static void Problem(string problem) { Bootstrap.Problem = problem.Length > 256 ? problem.Substring(0, 256) : problem; }

        internal static string GetSnapshotJson()
        {
            var text = new StringBuilder(8192);
            text.Append("{\"registered\":").Append(Bootstrap.Registered ? "true" : "false")
                .Append(",\"observe\":").Append(_observe ? "true" : "false")
                .Append(",\"scheduling\":").Append(_scheduling ? "true" : "false")
                .Append(",\"budgetMs\":").Append(Number(_budgetMs)).Append(",\"maxDeferredFrames\":").Append(_maxDeferredFrames)
                .Append(",\"catalog\":{\"limited\":").Append(CatalogLimits.Count > 0 || _catalogEntryLimitReached || _catalogAssemblyLimitReached ? "true" : "false")
                .Append(",\"entryLimitReached\":").Append(_catalogEntryLimitReached ? "true" : "false")
                .Append(",\"assemblyLimitReached\":").Append(_catalogAssemblyLimitReached ? "true" : "false")
                .Append(",\"assemblies\":[");
            if (OnMain()) for (int i = 0; i < CatalogLimits.Count; i++)
            {
                if (i != 0) text.Append(',');
                text.Append('{'); Property(text, "assembly", CatalogLimits[i].Assembly, 128);
                text.Append("\"retained\":").Append(CatalogLimits[i].Retained)
                    .Append(",\"limit\":").Append(CapabilityScanner.MaximumEntriesPerAssembly).Append('}');
            }
            text.Append("]},\"entries\":[");
            if (OnMain()) for (int i = 0; i < Entries.Count; i++)
            {
                // Keep even maximally escaped, unusually named plugin metadata below the bridge's one MiB limit.
                if (text.Length > 900000 - 8192) { Problem("snapshot_limit_reached"); break; }
                var entry = Entries[i]; var capability = entry.Capability;
                // Low-frequency control snapshots also notice foreign patches being removed from unallowed entries.
                NoForeignPatches(entry, entry.Installed);
                if (i != 0) text.Append(',');
                // Entry identities and scan results never change. Cache only the
                // escaped metadata; protection and counters must always be live.
                text.Append(entry.MetadataJson ??= MetadataJson(capability));
                text.Append("\"protected\":").Append(capability.Protected || entry.Foreign ? "true" : "false")
                    .Append(",\"allowed\":").Append(entry.Allowed ? "true" : "false")
                    .Append(",\"calls\":").Append(entry.Calls).Append(",\"deferrals\":").Append(entry.Deferrals)
                    .Append(",\"failures\":").Append(entry.Failures).Append(",\"averageMs\":").Append(Number(entry.AverageMs))
                    .Append(",\"peakMs\":").Append(Number(entry.PeakMs)).Append(",\"status\":");
                Quote(text, entry.Status, 96); text.Append('}');
            }
            text.Append("],\"problem\":");
            Quote(text, OnMain() || _mainThread == 0 ? Bootstrap.Problem : "snapshot_requires_main_thread", 256);
            return text.Append('}').ToString();
        }
        private static string MetadataJson(CapabilityEntry capability)
        {
            var text = new StringBuilder(384);
            text.Append('{'); Property(text, "key", capability.Key, 96); Property(text, "assembly", capability.AssemblyName, 128);
            Property(text, "type", capability.TypeName, 256); Property(text, "method", capability.MethodName, 32);
            Property(text, "phase", capability.Phase, 32); Property(text, "flags", capability.Flags, 256);
            Property(text, "reason", capability.Reason, 128);
            return text.ToString();
        }
        private static void Property(StringBuilder text, string name, string value, int limit)
        { Quote(text, name, 32); text.Append(':'); Quote(text, value, limit); text.Append(','); }
        private static string Number(double value) => Finite(value) ? value.ToString("0.######", CultureInfo.InvariantCulture) : "0";
        private static void Quote(StringBuilder text, string value, int limit)
        {
            text.Append('"');
            if (value != null) for (int i = 0; i < Math.Min(limit, value.Length); i++)
            {
                char character = value[i];
                if (character == '"' || character == '\\') text.Append('\\').Append(character);
                else if (character < 32 || char.IsSurrogate(character)) text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                else text.Append(character);
            }
            text.Append('"');
        }
    }
}
