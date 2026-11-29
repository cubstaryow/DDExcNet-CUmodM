using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Threading;
using DDEN.MPreducer.Core;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace DDEN.MPreducer.Integration
{
    // Preserve HostRegister's loops and all registration side effects. Only its three
    // verified array queries are redirected; every fallback runs the native query once.
    internal sealed class BuildingScanHooks : IDisposable
    {
        internal const string Owner = "com.dden.morethreadonmp.buildingscan";
        internal const string TestedMvid = "b3b58466-cc0d-42b6-910c-d744dd135db2";
        private const string GameMvid = "a598f273-a4d7-465b-9ef9-4ff70b39d5e4";
        private const string TestedBodyHash = "7AB9416AF6D3A171C7453A4129B668176884F4F9F1CB6AF9B70156D9CF1F2735";
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly string[] Names = { "CeilingTurret", "BloodSuckerScript", "BlueHeart" };
        private static readonly MethodInfo LegacyFind = typeof(UnityObject).GetMethods(Static).Single(method =>
            method.Name == "FindObjectsOfType" && method.IsGenericMethodDefinition
            && method.GetGenericArguments().Length == 1 && Parameters(method, typeof(bool)));
        private static readonly MethodInfo UnsortedFind = typeof(UnityObject).GetMethods(Static).Single(method =>
            method.Name == "FindObjectsByType" && method.IsGenericMethodDefinition
            && method.GetGenericArguments().Length == 1 && Parameters(method, typeof(FindObjectsInactive), typeof(FindObjectsSortMode)));
        private static BuildingScanHooks _current;

        private sealed class Call
        {
            internal readonly BuildingScanHooks Owner;
            internal readonly Call Parent;
            internal readonly long Revision;
            internal readonly bool Measure;
            internal readonly double Started;
            internal readonly double[] Times = new double[3];
            internal readonly int[] Counts = new int[3];
            internal int Seen;
            internal bool Invalid, FailureCounted;

            internal Call(BuildingScanHooks owner, Call parent, bool measure, double started)
            { Owner = owner; Parent = parent; Revision = owner._revision; Measure = measure; Started = started; }
        }

        private readonly int _mainThread = Thread.CurrentThread.ManagedThreadId;
        private readonly Harmony _harmony = new Harmony(Owner);
        private readonly Func<string, Type> _resolve;
        private readonly Action<string> _report;
        private readonly Func<double> _clock;
        private readonly MethodInfo _target;
        private readonly Type[] _types;
        private readonly Func<bool> _running, _server;
        private readonly List<MethodInfo> _watched = new List<MethodInfo>();
        private readonly List<MethodInfo> _installed = new List<MethodInfo>();
        private bool _optimize, _measure, _disposed, _disposeRequested, _compatibilityFault, _optimizationFault;
        private double _nextAudit;
        private long _revision;
        private Call _active;
        private BuildingScanSnapshot _snapshot = BuildingScanSnapshot.Empty;

        internal string Problem { get; private set; }
        internal bool OptimizationActive => Available && _optimize && !_optimizationFault && Host();
        internal bool MeasurementActive => Available && _measure && Host();
        internal BuildingScanSnapshot Snapshot => _snapshot;
        private bool OnMain => Thread.CurrentThread.ManagedThreadId == _mainThread;
        private bool Available => OnMain && !_disposed && !_disposeRequested && !_compatibilityFault && _installed.Count == 3;
        private static BuildingScanHooks Current => _current != null && _current.OnMain && !_current._disposed ? _current : null;

        internal BuildingScanHooks(bool verifyIdentity = true, Func<string, Type> resolver = null,
            Action<string> report = null, Func<double> clock = null)
        {
            _resolve = resolver ?? Reflect.Type; _report = report;
            _clock = clock ?? (() => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
            Type stream = _resolve("Together.LayerBuildingStream") ?? throw new TypeLoadException("Together.LayerBuildingStream");
            Type net = _resolve("Together.Net") ?? throw new TypeLoadException("Together.Net");
            _target = stream.GetMethod("HostRegister", Static, null, Type.EmptyTypes, null);
            if (_target == null || _target.ReturnType != typeof(void) || _target.ContainsGenericParameters || _target.GetMethodBody() == null)
                throw new MissingMethodException(stream.FullName, "HostRegister");
            _types = Names.Select(name => _resolve(name) ?? throw new TypeLoadException(name)).ToArray();
            if (_types.Any(type => !typeof(UnityObject).IsAssignableFrom(type)))
                throw new NotSupportedException("Building scan targets are not Unity objects");
            if (verifyIdentity)
            {
                if (stream.Module.ModuleVersionId.ToString() != TestedMvid || net.Assembly != stream.Assembly
                    || _types.Any(type => type.Module.ModuleVersionId.ToString() != GameMvid))
                    throw new NotSupportedException("Untested building scan dependency");
                using (SHA256 hash = SHA256.Create())
                    if (BitConverter.ToString(hash.ComputeHash(_target.GetMethodBody().GetILAsByteArray())).Replace("-", "") != TestedBodyHash)
                        throw new NotSupportedException("Unreviewed HostRegister method body");
            }
            _running = Getter(net, "IsRunning"); _server = Getter(net, "IsServer");
            _watched.Add(_target); _watched.Add(LegacyFind); _watched.Add(UnsortedFind);
            foreach (Type type in _types)
            { _watched.Add(LegacyFind.MakeGenericMethod(type)); _watched.Add(UnsortedFind.MakeGenericMethod(type)); }
            // A patch to either native query would also change the comparison baseline.
            AddWatched(typeof(UnityObject).GetMethod("FindObjectsOfType", Static, null, new[] { typeof(Type), typeof(bool) }, null));
            AddWatched(typeof(UnityObject).GetMethod("FindObjectsByType", Static, null,
                new[] { typeof(Type), typeof(FindObjectsInactive), typeof(FindObjectsSortMode) }, null));
        }

        internal void Install()
        {
            RequireMain();
            if (_disposed || _disposeRequested) throw new ObjectDisposedException(nameof(BuildingScanHooks));
            if (_installed.Count != 0) return;
            if (_current != null) throw new InvalidOperationException("Building scan adapter already installed");
            if (!Compatible(out string reason)) { CompatibilityFailed(reason); return; }
            _current = this;
            try
            {
                MethodInfo prefix = Hook(nameof(Before)), finalizer = Hook(nameof(After)), transpiler = Hook(nameof(ScanTranspiler));
                // Track first: Harmony may fail after partially applying the patch set.
                _installed.Add(transpiler); _installed.Add(prefix); _installed.Add(finalizer);
                _harmony.Patch(_target, new HarmonyMethod(prefix) { priority = Priority.First }, null,
                    new HarmonyMethod(transpiler) { priority = Priority.Last },
                    new HarmonyMethod(finalizer) { priority = Priority.Last }, null);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Configure(bool optimize, bool measure)
        {
            RequireMain(); if (_disposed || _disposeRequested) return;
            if (_optimize == optimize && _measure == measure) return;
            _optimize = optimize; _measure = measure; _nextAudit = 0;
            ResetMeasurements();
            Tick();
        }

        internal void Tick()
        {
            RequireMain();
            if (_disposed || _disposeRequested || _installed.Count == 0 || _compatibilityFault || (!_optimize && !_measure)) return;
            if (!ReadTime(out double now) || now < _nextAudit) return;
            _nextAudit = now + 1;
            if (!Compatible(out string reason)) CompatibilityFailed(reason);
        }

        private bool Host()
        {
            if (!OnMain) return false;
            try { return _running() && _server(); } catch { return false; }
        }

        private static void Before(out Call __state)
        {
            __state = null;
            BuildingScanHooks owner = Current;
            if (owner == null || (!owner._optimize && !owner._measure)) return;
            owner.Tick();
            if (!owner.Available || !owner.Host()) return;
            Call parent = owner._active;
            // Never publish overlapping inclusive samples for recursive registration.
            if (parent != null) parent.Invalid = true;
            bool measure = owner._measure && parent == null;
            double started = 0;
            if (measure && !owner.ReadTime(out started)) return;
            owner._active = __state = new Call(owner, parent, measure, started);
        }

        private static void After(Call __state, Exception __exception)
        {
            if (__state == null) return;
            BuildingScanHooks owner = __state.Owner;
            if (!owner.OnMain) return;
            try
            {
                if (__exception != null) owner.RecordFailure(__state);
                else if (__state.Measure && !__state.Invalid && __state.Seen == 7 && owner.Valid(__state)
                    && owner.MeasurementActive && owner.ReadTime(out double ended))
                {
                    double total = Math.Max(0, (ended - __state.Started) * 1000);
                    double find = __state.Times.Sum();
                    var parts = new BuildingScanPart[3];
                    for (int i = 0; i < parts.Length; i++) parts[i] = new BuildingScanPart(Names[i], __state.Counts[i], __state.Times[i]);
                    owner._snapshot = new BuildingScanSnapshot(owner._snapshot.Samples + 1, owner._snapshot.Failures,
                        total, find, Math.Max(0, total - find), Math.Max(owner._snapshot.PeakTotalMs, total), parts);
                }
            }
            finally
            {
                if (ReferenceEquals(owner._active, __state)) owner._active = __state.Parent;
                if (owner._disposeRequested && owner._active == null) owner.RemoveHooks();
            }
            // A void finalizer leaves the original exception object and behavior intact.
        }

        private static T[] Find<T>(bool includeInactive) where T : UnityObject
        {
            BuildingScanHooks owner = Current;
            Call call = owner?._active;
            if (owner == null || call == null || !owner.Valid(call) || !owner.Host())
                return UnityObject.FindObjectsOfType<T>(includeInactive);
            int part = Array.IndexOf(owner._types, typeof(T));
            if (part < 0) return UnityObject.FindObjectsOfType<T>(includeInactive);
            bool measure = call.Measure && owner.MeasurementActive;
            double started = 0;
            if (measure && !owner.ReadTime(out started)) measure = false;
            T[] result = null;
            try
            {
                if (owner.Valid(call) && owner.OptimizationActive)
                {
                    try
                    {
                        result = UnityObject.FindObjectsByType<T>(includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude,
                            FindObjectsSortMode.None);
                        if (result == null) throw new InvalidOperationException("Unsorted building query returned no array");
                        return result;
                    }
                    catch (Exception error)
                    {
                        owner.OptimizationFailed(call, error);
                    }
                }
                // Retry this query only. No registration or earlier query is replayed.
                return result = UnityObject.FindObjectsOfType<T>(includeInactive);
            }
            finally
            {
                if (measure && owner.Valid(call) && owner.ReadTime(out double ended))
                {
                    int bit = 1 << part;
                    if ((call.Seen & bit) != 0) call.Invalid = true;
                    call.Seen |= bit;
                    call.Times[part] = Math.Max(0, (ended - started) * 1000);
                    call.Counts[part] = result?.Length ?? 0;
                }
            }
        }

        internal static IEnumerable<CodeInstruction> ScanTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var sites = new List<int>();
            for (int i = 0; i < code.Count; i++)
            {
                if (!(code[i].operand is MethodInfo method) || method.DeclaringType != typeof(UnityObject)
                    || (method.Name != "FindObjectsOfType" && method.Name != "FindObjectsByType")) continue;
                if (code[i].opcode != OpCodes.Call || !method.IsGenericMethod || method.GetGenericMethodDefinition() != LegacyFind
                    || i == 0 || code[i - 1].opcode != OpCodes.Ldc_I4_1 || sites.Count >= 3
                    || method.GetGenericArguments()[0].FullName != Names[sites.Count]
                    || (_current != null && method.GetGenericArguments()[0] != _current._types[sites.Count]))
                    throw new NotSupportedException("Unreviewed building query IL shape");
                sites.Add(i);
            }
            if (sites.Count != 3) throw new NotSupportedException("Expected exactly three ordered inactive building queries");
            MethodInfo replacement = Hook(nameof(Find));
            foreach (int index in sites)
            {
                MethodInfo original = (MethodInfo)code[index].operand;
                // Preserve every label and exception block on the original instruction.
                code[index].operand = replacement.MakeGenericMethod(original.GetGenericArguments());
            }
            return code;
        }

        private bool Valid(Call call) => ReferenceEquals(call.Owner, this) && call.Revision == _revision && Available;
        private void ResetMeasurements() { _revision++; _snapshot = BuildingScanSnapshot.Empty; }
        private void RecordFailure(Call call)
        {
            if (call.FailureCounted || call.Revision != _revision) return;
            call.FailureCounted = true;
            CountFailure();
        }
        private void CountFailure()
        {
            _snapshot = new BuildingScanSnapshot(_snapshot.Samples, _snapshot.Failures + 1, _snapshot.LastTotalMs,
                _snapshot.LastFindMs, _snapshot.LastOtherMs, _snapshot.PeakTotalMs, _snapshot.Parts);
        }
        private void OptimizationFailed(Call call, Exception error)
        {
            if (_optimizationFault) return;
            _optimizationFault = true;
            ResetMeasurements(); // The effective query algorithm changed; discard mixed samples.
            call.FailureCounted = true; CountFailure();
            Report("Unsorted building query disabled; native query retained: " + error.GetType().Name);
        }
        private void CompatibilityFailed(string reason)
        {
            if (_compatibilityFault) return;
            _compatibilityFault = true; _revision++; CountFailure(); Report(reason);
        }
        private void Report(string reason)
        {
            if (Problem == null) Problem = reason;
            try { _report?.Invoke(reason); } catch { }
        }
        private bool ReadTime(out double value)
        {
            try
            {
                value = _clock();
                if (!double.IsNaN(value) && !double.IsInfinity(value)) return true;
            }
            catch { }
            value = 0; CompatibilityFailed("Building scan clock unavailable; native query retained"); return false;
        }

        private bool Compatible(out string reason)
        {
            reason = null;
            try
            {
                foreach (MethodInfo target in _watched.Distinct())
                {
                    Patches info = Harmony.GetPatchInfo(target);
                    if (info != null && (!Check(target, info.Prefixes, "prefix", out reason)
                        || !Check(target, info.Postfixes, "postfix", out reason)
                        || !Check(target, info.Transpilers, "transpiler", out reason)
                        || !Check(target, info.Finalizers, "finalizer", out reason))) return false;
                }
                return true;
            }
            catch (Exception error) { reason = "Building scan patch audit failed: " + error.GetType().Name; return false; }
        }
        private bool Check(MethodInfo target, IEnumerable<Patch> patches, string kind, out string reason)
        {
            reason = null;
            foreach (Patch patch in patches)
            {
                MethodInfo method = patch.PatchMethod;
                if (target == _target && patch.owner == Owner
                    && ((kind == "prefix" && method == Hook(nameof(Before)))
                        || (kind == "finalizer" && method == Hook(nameof(After)))
                        || (kind == "transpiler" && method == Hook(nameof(ScanTranspiler))))) continue;
                if (TimingOnly(patch, kind)) continue;
                reason = "Unreviewed building scan patch: " + target.DeclaringType?.FullName + "." + target.Name
                    + " <- " + patch.owner + "/" + method?.Name + " (" + kind + ")";
                return false;
            }
            return true;
        }
        private bool TimingOnly(Patch patch, string kind)
        {
            MethodInfo method = patch.PatchMethod;
            if (patch.owner != "com.dden.perfdeep" || method == null || !method.IsStatic || method.ReturnType != typeof(void)
                || method.DeclaringType != _resolve("DDEN.NetPerfTracker.Enhanced.DeepHooks")) return false;
            Type stamp = method.DeclaringType.Assembly.GetType("DDEN.NetPerfTracker.Enhanced.CallStamp", false);
            if (stamp == null || !stamp.IsValueType) return false;
            ParameterInfo[] args = method.GetParameters();
            return kind == "prefix" && method.Name == "Before" && args.Length == 2 && args[0].ParameterType == typeof(MethodBase)
                && args[1].IsOut && args[1].ParameterType == stamp.MakeByRefType()
                || kind == "finalizer" && method.Name == "After" && args.Length == 2
                && args[0].ParameterType == stamp && args[1].ParameterType == typeof(Exception);
        }
        private static bool Parameters(MethodInfo method, params Type[] arguments)
            => method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(arguments);
        private static MethodInfo Hook(string name) => typeof(BuildingScanHooks).GetMethod(name, Static);
        private void AddWatched(MethodInfo method) { if (method != null) _watched.Add(method); }
        private static Func<bool> Getter(Type type, string name)
        {
            FieldInfo field = type.GetField(name, Static);
            Expression value = field != null ? Expression.Field(null, field)
                : Expression.Call(type.GetProperty(name, Static)?.GetGetMethod(true) ?? throw new MissingMemberException(type.FullName, name));
            return Expression.Lambda<Func<bool>>(value).Compile();
        }
        private void RequireMain()
        { if (!OnMain) throw new InvalidOperationException("Building scan lifecycle requires its owning main thread"); }

        public void Dispose()
        {
            RequireMain(); if (_disposed && _installed.Count == 0) return;
            _disposeRequested = true; _optimize = _measure = false; _revision++;
            if (_active == null) RemoveHooks();
        }
        private void RemoveHooks()
        {
            for (int i = _installed.Count - 1; i >= 0; i--)
            {
                try { _harmony.Unpatch(_target, _installed[i]); _installed.RemoveAt(i); }
                catch (Exception error) { Report("Building scan hook removal failed: " + error.GetType().Name); }
            }
            _disposed = true;
            // Reserve ownership after a failed removal so another adapter cannot stack
            // redirects on unresolved hooks. Dispose may be called again to retry cleanup.
            if (ReferenceEquals(_current, this) && _installed.Count == 0) _current = null;
        }
    }
}
