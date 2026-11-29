using System;
using System.Threading;
using DDEN.MPreducer.Core;
using UnityEngine;

namespace DDEN.MPreducer.Integration
{
    // Constructed in Awake. Unity clocks and all callbacks belong to this thread.
    internal sealed class CoordinationService : IDisposable
    {
        private readonly int _ownerThread = Thread.CurrentThread.ManagedThreadId;
        private readonly AdaptiveTaskCoordinator _coordinator = new AdaptiveTaskCoordinator();
        private bool _disposed;

        internal CoordinationService() { CoordinationBridge.Attach(this); }
        internal bool Enabled => !_disposed && _coordinator.Enabled;
        internal CoordinatorSnapshot Snapshot => _coordinator.Snapshot;

        internal void Configure(bool enabled, double budgetMs)
        {
            RequireOwner();
            if (!_disposed) _coordinator.Configure(enabled, budgetMs);
        }

        internal void ResetLearning()
        {
            RequireOwner();
            if (!_disposed) _coordinator.ResetLearning();
        }

        internal bool TryRun(string key, double requestedMs, Action<double> slice)
        {
            // Check before touching Unity. This is a cooperative main-thread API,
            // not a dispatcher for work submitted by background threads.
            if (_disposed || Thread.CurrentThread.ManagedThreadId != _ownerThread) return false;
            return _coordinator.TryRun(key, Time.frameCount, Time.realtimeSinceStartupAsDouble,
                Time.unscaledDeltaTime * 1000.0, requestedMs, slice);
        }

        public void Dispose()
        {
            RequireOwner();
            if (_disposed) return;
            _disposed = true;
            _coordinator.Configure(false, .4);
            CoordinationBridge.Detach(this);
        }

        private void RequireOwner()
        {
            if (Thread.CurrentThread.ManagedThreadId != _ownerThread)
                throw new InvalidOperationException("Coordination lifecycle must run on its owning main thread.");
        }
    }
}

namespace DDEN.MPreducer
{
    /// <summary>Optional cooperative main-thread slices. No queued callbacks or background execution.</summary>
    public static class CoordinationBridge
    {
        private static Integration.CoordinationService _service;
        [ThreadStatic] private static bool _invoking;
        public static int ApiVersion => 1;

        /// <summary>
        /// Call only from the main thread with work that can stop at the granted budget.
        /// True means executed OR deferred: retry next frame, never run a fallback for this request.
        /// False means not handled (including disabled/absent); native scheduling may be used.
        /// A callback exception propagates unchanged; its partially completed work must not be replayed.
        /// Keys are stable, namespaced task identifiers, not per-object/per-frame identifiers.
        /// </summary>
        public static bool TryRun(string key, double requestedMs, Action<double> slice)
        {
            // A callback can disable/dispose its owner. Nested requests still defer
            // instead of escaping into a native fallback and replaying recursively.
            if (_invoking) return true;
            var service = Volatile.Read(ref _service);
            if (service == null) return false;
            _invoking = true;
            try { return service.TryRun(key, requestedMs, slice); }
            finally { _invoking = false; }
        }

        internal static void Attach(Integration.CoordinationService service)
        {
            if (Interlocked.CompareExchange(ref _service, service, null) != null)
                throw new InvalidOperationException("Only one coordination service may be active.");
        }

        internal static void Detach(Integration.CoordinationService service)
        { Interlocked.CompareExchange(ref _service, null, service); }
    }
}
