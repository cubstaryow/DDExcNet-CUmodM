using System;
using System.Diagnostics;
using System.Reflection;
using DDEN.Shared;

namespace DDEN.NetPerfTracker
{
    // Optional bridge only. A true return owns this request, even when the slice
    // was deferred. Callers retry next frame; this client never stores callbacks.
    internal sealed class CoordinationClient
    {
        private const string BridgeType = "DDEN.MPreducer.CoordinationBridge";
        private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private readonly Func<string, Type> _resolve;
        private readonly Func<double> _clock;
        private Func<string, double, Action<double>, bool> _tryRun;
        private double _nextResolve;

        internal CoordinationClient(Func<string, Type> resolver = null, Func<double> clock = null)
        {
            _resolve = resolver ?? Reflect.Type;
            _clock = clock ?? (() => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
        }

        internal bool TryRun(string key, double requestedMs, Action<double> slice)
        {
            Resolve();
            // In particular, do not catch a callback failure and rerun the original
            // work: the callback may already have advanced a census cursor.
            return _tryRun != null && _tryRun(key, requestedMs, slice);
        }

        private void Resolve()
        {
            if (_tryRun != null || _clock() < _nextResolve) return;
            _nextResolve = _clock() + 1;
            try
            {
                Type type = _resolve(BridgeType);
                MethodInfo version = type?.GetProperty("ApiVersion", PublicStatic)?.GetGetMethod();
                if (version == null || version.ReturnType != typeof(int) || version.GetParameters().Length != 0
                    || !Equals(version.Invoke(null, null), 1)) return;
                MethodInfo method = type.GetMethod("TryRun", PublicStatic, null,
                    new[] { typeof(string), typeof(double), typeof(Action<double>) }, null);
                if (method == null || method.ReturnType != typeof(bool) || method.ContainsGenericParameters) return;
                _tryRun = (Func<string, double, Action<double>, bool>)Delegate.CreateDelegate(typeof(Func<string, double, Action<double>, bool>), method);
            }
            catch
            {
                // Resolution failed before any slice was invoked; native scheduling
                // remains safe, with a bounded retry for a later plugin load.
            }
        }
    }
}
