using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json;

namespace DDEN.NetPerfTracker.Integration
{
    // DTO fields are populated by the optional bridge's bounded JSON payload.
#pragma warning disable CS0649
    internal sealed class InterceptionEntry
    {
        [JsonProperty(Required = Required.Always)] public string Key;
        public string Assembly, Type, Method, Phase, Flags, Reason, Status;
        [JsonProperty("protected", Required = Required.Always)] public bool Protected;
        [JsonProperty(Required = Required.Always)] public bool Allowed;
        public long Calls, Deferrals, Failures;
        public double AverageMs, PeakMs;
    }
    internal sealed class InterceptionSnapshot
    {
        [JsonProperty(Required = Required.Always)] public bool Registered, Observe, Scheduling;
        public double? BudgetMs;
        public int? MaxDeferredFrames;
        public string Problem;
        public InterceptionCatalog Catalog;
        [JsonProperty(Required = Required.Always)] public InterceptionEntry[] Entries = Array.Empty<InterceptionEntry>();
    }
    internal sealed class InterceptionCatalog
    {
        [JsonProperty(Required = Required.Always)] public bool Limited, EntryLimitReached, AssemblyLimitReached;
        [JsonProperty(Required = Required.Always)] public InterceptionAssemblyLimit[] Assemblies = Array.Empty<InterceptionAssemblyLimit>();
    }
    internal sealed class InterceptionAssemblyLimit
    {
        [JsonProperty(Required = Required.Always)] public string Assembly;
        [JsonProperty(Required = Required.Always)] public int Retained, Limit;
    }
#pragma warning restore CS0649

    // Optional preloader bridge. All reflection and JSON stay in low-frequency control/UI work.
    internal sealed class BootstrapClient
    {
        private readonly Func<string, Type> _resolve;
        internal BootstrapClient(Func<string, Type> resolve = null) => _resolve = resolve ?? Reflect.Type;
        private Action<bool, bool, double, int> _configure;
        private Func<string, bool, bool> _allow;
        private Func<string> _snapshot, _startupProblem;
        private Func<bool> _registered;
        private Action _reset;
        private double _nextResolve, _nextSnapshot, _nextReady;
        private bool _needsStop;
        internal bool Available => _configure != null;
        internal bool NeedsStop => _needsStop;
        internal (bool Observe, bool Schedule, float Budget, int Delay)? Mode { get; private set; }
        internal string Problem { get; private set; }

        private void Resolve(double now)
        {
            if (Available || now < _nextResolve) return;
            _nextResolve = now + 5;
            try
            {
                Type bridge = _resolve("DDEN.ModLoader.RuntimeBridge");
                if (bridge == null) { Problem = null; return; }
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                if (!Equals(bridge.GetProperty("ApiVersion", flags)?.GetValue(null), 1))
                { Problem = "bootstrap_api_mismatch"; return; }
                var configure = Bind<Action<bool, bool, double, int>>(bridge, "Configure", typeof(bool), typeof(bool), typeof(double), typeof(int));
                var allow = Bind<Func<string, bool, bool>>(bridge, "SetAllowed", typeof(string), typeof(bool));
                var snapshot = Bind<Func<string>>(bridge, "GetSnapshotJson");
                var reset = Bind<Action>(bridge, "ResetLearning");
                // Early API v1 builds only exposed registration in their snapshot.
                var getter = bridge.GetProperty("BootstrapRegistered", flags)?.GetGetMethod();
                if (getter != null) _registered = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);
                var problem = bridge.GetProperty("BootstrapProblem", flags)?.GetGetMethod();
                if (problem?.ReturnType == typeof(string))
                    _startupProblem = (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), problem);
                _allow = allow; _snapshot = snapshot; _reset = reset; _configure = configure; Problem = null;
            }
            catch (Exception error) { Problem = error.GetType().Name; }
        }

        private static T Bind<T>(Type type, string name, params Type[] args) where T : Delegate
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, args, null);
            if (method == null) throw new MissingMethodException(name);
            return (T)Delegate.CreateDelegate(typeof(T), method);
        }
        internal void Refresh() => _nextSnapshot = 0;

        // A delegate only proves that the assembly is present. Never send controls
        // until the preloader has actually installed its loader hook.
        internal InterceptionSnapshot Poll(double now, bool visible, (bool Observe, bool Schedule, float Budget, int Delay) mode)
        {
            if (!mode.Observe && !visible) { Stop(); return null; }
            if (now < _nextReady || (Mode == mode && now < _nextSnapshot)) return null;
            Resolve(now);
            if (!Available) return null;
            InterceptionSnapshot snapshot = null;
            if (Mode != mode)
            {
                bool ready = _registered != null ? _registered() : (snapshot = Capture()).Registered;
                if (!ready)
                {
                    Stop();
                    _nextReady = now + 2;
                    if (snapshot != null) return snapshot;
                    string reason = _startupProblem?.Invoke();
                    return new InterceptionSnapshot { Problem = string.IsNullOrWhiteSpace(reason) ? null : reason };
                }
            }
            if (Mode != mode && (mode.Observe || _needsStop))
            {
                // Even a throwing Configure may have installed some hooks.
                _needsStop = true;
                _configure(mode.Observe, mode.Schedule, mode.Budget, mode.Delay);
                snapshot = null;
            }
            snapshot ??= Capture();
            if (!snapshot.Registered || snapshot.Observe != mode.Observe || snapshot.Scheduling != mode.Schedule
                || (mode.Observe && snapshot.BudgetMs is double budget && (!FiniteCost(budget) || Math.Abs(budget - mode.Budget) > .000001))
                || (mode.Observe && snapshot.MaxDeferredFrames is int delay && delay != mode.Delay)
                || snapshot.Problem == "configuration_requires_main_thread")
                throw new InvalidOperationException(snapshot.Problem ?? "bootstrap_mode_not_applied");
            Mode = mode;
            _needsStop = mode.Observe;
            _nextSnapshot = now + (visible && mode.Observe ? 1 : 5);
            return snapshot;
        }

        internal void Stop()
        {
            Mode = null;
            if (!_needsStop) return;
            _configure(false, false, .4, 2);
            _needsStop = false;
        }

        internal bool SetAllowed(string key, bool enabled) => Mode.HasValue && _allow(key, enabled);
        internal void ResetLearning() { if (Mode.HasValue) _reset(); }
        private InterceptionSnapshot Capture()
        {
            string json = _snapshot();
            if (string.IsNullOrEmpty(json) || json.Length > 1024 * 1024) throw new InvalidOperationException("bootstrap_snapshot_bounds");
            var result = JsonConvert.DeserializeObject<InterceptionSnapshot>(json, new JsonSerializerSettings
            { MaxDepth = 12, TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore });
            if (result?.Entries == null || result.Entries.Length > 256) throw new InvalidOperationException("bootstrap_catalog_bounds");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in result.Entries)
            {
                if (entry == null || !ValidKey(entry.Key) || !keys.Add(entry.Key)
                    || entry.Calls < 0 || entry.Deferrals < 0 || entry.Failures < 0
                    || !FiniteCost(entry.AverageMs) || !FiniteCost(entry.PeakMs))
                    throw new InvalidOperationException("bootstrap_entry_invalid");
            }
            result.Problem = string.IsNullOrWhiteSpace(result.Problem) ? null : result.Problem;
            if (result.Catalog != null)
            {
                var catalog = result.Catalog;
                if (catalog.Assemblies == null || catalog.Assemblies.Length > 32) throw new InvalidOperationException("bootstrap_coverage_bounds");
                foreach (var assembly in catalog.Assemblies)
                    if (assembly == null || string.IsNullOrWhiteSpace(assembly.Assembly) || assembly.Assembly.Length > 128
                        || assembly.Limit < 1 || assembly.Limit > 256 || assembly.Retained < 0 || assembly.Retained > assembly.Limit)
                        throw new InvalidOperationException("bootstrap_coverage_invalid");
                catalog.Limited |= catalog.EntryLimitReached || catalog.AssemblyLimitReached || catalog.Assemblies.Length > 0;
            }
            // API-v1 bridges originally put discovery capacity notices in Problem.
            // These do not stop installed observers. Only these exact legacy codes
            // are downgraded; snapshot/control/patch failures remain real problems.
            if (result.Problem == "assembly_entry_limit_reached" || result.Problem == "catalog_limit_reached" || result.Problem == "assembly_limit_reached")
            {
                var catalog = result.Catalog ?? (result.Catalog = new InterceptionCatalog());
                catalog.Limited = true;
                catalog.EntryLimitReached |= result.Problem == "catalog_limit_reached";
                catalog.AssemblyLimitReached |= result.Problem == "assembly_limit_reached";
                result.Problem = null;
            }
            return result;
        }
        private static bool ValidKey(string key) => key != null && key.Length == 45 && key[36] == ':'
            && Guid.TryParseExact(key.Substring(0, 36), "D", out _)
            && uint.TryParse(key.Substring(37), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
        private static bool FiniteCost(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
    }

    // Restore a saved choice once per discovered identity or explicit config change.
    // A runtime guard/revocation must never become an automatic re-authorization loop.
    internal sealed class InterceptionPermissions
    {
        private readonly Dictionary<string, bool> _attempted = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly HashSet<string> _configured = new HashSet<string>(StringComparer.Ordinal);
        private string _configuration;
        internal void Remember(string key, bool allowed) => _attempted[key] = allowed;
        internal string Restore(InterceptionSnapshot snapshot, string configuration, Func<string, bool, bool> apply)
        {
            if (_configuration != configuration)
            {
                _configuration = configuration;
                _configured.Clear();
                if (!string.IsNullOrEmpty(configuration))
                    _configured.UnionWith(configuration.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            }
            string rejected = null;
            foreach (var entry in snapshot.Entries)
            {
                bool desired = _configured.Contains(entry.Key);
                if (_attempted.TryGetValue(entry.Key, out bool prior) && prior == desired) continue;
                _attempted[entry.Key] = desired;
                if (entry.Allowed == desired) continue;
                if (!desired) _attempted.Remove(entry.Key); // Failed revocation is retried; failed permission is not.
                if (desired && entry.Protected) { rejected = entry.Key; continue; }
                if (!apply(entry.Key, desired))
                {
                    if (!desired) throw new InvalidOperationException("bootstrap_permission_revoke_failed");
                    rejected = entry.Key; continue;
                }
                entry.Allowed = desired; _attempted[entry.Key] = desired;
            }
            return rejected;
        }
    }
}
