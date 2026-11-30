using System;
using System.Collections.Generic;

namespace DDEN.ModLoader.Core
{
    // Owned by the runtime's weak instance table; never retains a Unity object or callback.
    internal sealed class GateState
    {
        internal InterceptBudget Owner;
        internal long Runs, Failures, Deferrals, ForcedRuns, PendingOrder;
        internal double AverageMs, PeakMs, PendingSince;
        internal int LastRequestFrame = -1, LastAllowedFrame = -1, LastDeferralFrame = -1, PendingFrame;
        internal bool Pending;
    }

    // Main-thread accounting for native callbacks, not a queue or an execution engine.
    // A denied request is retried only when Unity next invokes that exact instance/method.
    internal sealed class InterceptBudget
    {
        private const int MaximumStates = 512;
        private readonly List<WeakReference<GateState>> _states = new List<WeakReference<GateState>>();
        private int _frame = -1, _maxDeferredFrames = 2, _lastCompactFrame = -1;
        private long _order;
        private double _budgetMs = .4, _frameBudgetMs = .4, _frameUsedMs, _frameMs;
        internal bool Enabled { get; private set; }
        internal int Revision { get; private set; }
        internal int Compactions { get; private set; }
        internal double FrameBudgetMs => _frameBudgetMs;
        internal double FrameUsedMs => _frameUsedMs;

        internal void Configure(bool enabled, double budgetMs, int maxDeferredFrames)
        {
            double budget = Finite(budgetMs) ? Clamp(budgetMs, .05, 8) : .4;
            int maximum = Math.Max(0, Math.Min(8, maxDeferredFrames));
            if (Enabled == enabled && _budgetMs == budget && _maxDeferredFrames == maximum) return;
            Revision++; Enabled = enabled; _budgetMs = budget; _maxDeferredFrames = maximum;
            _frameBudgetMs = EffectiveBudget(_frameMs);
            if (!enabled) ForEach(state => state.Pending = false);
            // Configuration never replenishes time already consumed in this frame.
        }

        internal void Reset()
        {
            Revision++; _order = 0;
            ForEach(state =>
            {
                state.Runs = state.Failures = state.Deferrals = state.ForcedRuns = state.PendingOrder = 0;
                state.AverageMs = state.PeakMs = state.PendingSince = 0;
                state.Pending = false;
                // Preserve current-frame decisions and the shared cost ledger.
            });
        }

        internal bool ShouldRun(GateState state, int frame, double nowSeconds, double frameMs, bool eligible)
        {
            if (state == null || !Enabled || !eligible)
            {
                if (state != null) state.Pending = false;
                return true;
            }
            if (frame < 0 || frame < _frame || !Finite(nowSeconds) || nowSeconds < 0 || !Finite(frameMs) || frameMs < 0)
                return true;
            if (state.Owner != this && !Register(state, frame)) return true;
            if (frame != _frame)
            { _frame = frame; _frameMs = frameMs; _frameBudgetMs = EffectiveBudget(frameMs); _frameUsedMs = 0; }
            state.LastRequestFrame = frame;
            // Several real calls in one frame are not necessarily duplicate business work.
            if (state.LastAllowedFrame == frame) return true;
            bool overdue = state.Pending && (frame - state.PendingFrame >= _maxDeferredFrames
                || nowSeconds - state.PendingSince >= .1);
            if (_maxDeferredFrames == 0 || overdue)
            {
                if (overdue) state.ForcedRuns++;
                Allow(state, frame); return true;
            }
            double remaining = _frameBudgetMs - _frameUsedMs;
            double estimate = state.Runs == 0 ? Math.Min(.05, _frameBudgetMs) : Math.Max(.001, state.AverageMs);
            if (remaining >= estimate && !OlderPending(state, frame))
            { Allow(state, frame); return true; }
            if (!state.Pending)
            {
                state.Pending = true; state.PendingFrame = frame; state.PendingSince = nowSeconds;
                state.PendingOrder = ++_order;
            }
            if (state.LastDeferralFrame != frame)
            { state.LastDeferralFrame = frame; state.Deferrals++; }
            return false;
        }

        // Runtime calls this once for an admitted, eligible, outermost invocation.
        // In particular it must not record a denied call or replay after an exception.
        internal void RecordCost(GateState state, int frame, double elapsedMs, bool failed, int revision)
        {
            if (state == null || state.Owner != this || !Finite(elapsedMs) || elapsedMs < 0) return;
            if (frame == _frame) _frameUsedMs += elapsedMs;
            // A reset/disable inside the callback discards old learning, not real elapsed time.
            if (revision != Revision) return;
            state.Runs++; if (failed) state.Failures++;
            state.AverageMs = state.Runs == 1 ? elapsedMs : state.AverageMs * .75 + elapsedMs * .25;
            state.PeakMs = Math.Max(state.PeakMs, elapsedMs);
        }

        private static void Allow(GateState state, int frame)
        { state.Pending = false; state.LastAllowedFrame = frame; }
        private bool Register(GateState state, int frame)
        {
            if (state.Owner != null) return false;
            // Normal registration is O(1). When full, many unregistered instances
            // must not each rescan the entire weak table on every callback.
            if (_states.Count >= MaximumStates && _lastCompactFrame != frame)
            { _lastCompactFrame = frame; Compactions++; Compact(); }
            if (_states.Count >= MaximumStates) return false;
            state.Owner = this; _states.Add(new WeakReference<GateState>(state)); return true;
        }
        private bool OlderPending(GateState state, int frame)
        {
            long order = state.Pending ? state.PendingOrder : long.MaxValue;
            for (int i = 0; i < _states.Count; i++)
                if (_states[i].TryGetTarget(out var other) && other != state && other.Pending
                    && other.LastRequestFrame >= frame - 1 && other.LastRequestFrame <= frame
                    && other.LastAllowedFrame != frame && other.PendingOrder < order) return true;
            return false;
        }
        private void ForEach(Action<GateState> action)
        {
            for (int i = _states.Count - 1; i >= 0; i--)
                if (_states[i].TryGetTarget(out var state)) action(state); else _states.RemoveAt(i);
        }
        private void Compact()
        {
            for (int i = _states.Count - 1; i >= 0; i--)
                if (!_states[i].TryGetTarget(out _)) _states.RemoveAt(i);
        }
        private double EffectiveBudget(double frameMs)
            => _budgetMs * (frameMs > 16.666667 ? Math.Max(.25, 16.666667 / frameMs) : 1);
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
    }
}
