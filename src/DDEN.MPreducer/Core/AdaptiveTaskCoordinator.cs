using System;
using System.Diagnostics;

namespace DDEN.MPreducer.Core
{
    internal sealed class CoordinatorTaskSnapshot
    {
        internal string Key { get; }
        internal long Runs { get; }
        internal long Deferrals { get; }
        internal long Failures { get; }
        internal double AverageMs { get; }
        internal double CostRatio { get; }
        internal CoordinatorTaskSnapshot(string key, long runs, long deferrals, long failures, double averageMs, double ratio)
        { Key = key; Runs = runs; Deferrals = deferrals; Failures = failures; AverageMs = averageMs; CostRatio = ratio; }
    }

    internal sealed class CoordinatorSnapshot
    {
        private readonly CoordinatorTaskSnapshot[] _tasks;
        internal int RegisteredTasks => _tasks.Length;
        internal long Runs { get; }
        internal long Deferrals { get; }
        internal long Failures { get; }
        internal long Overruns { get; }
        internal double FrameBudgetMs { get; }
        internal double FrameUsedMs { get; }
        internal double PeakSliceMs { get; }
        internal CoordinatorTaskSnapshot[] Tasks => (CoordinatorTaskSnapshot[])_tasks.Clone();
        internal CoordinatorSnapshot(long runs, long deferrals, long failures, long overruns,
            double budgetMs, double usedMs, double peakMs, CoordinatorTaskSnapshot[] tasks)
        {
            Runs = runs; Deferrals = deferrals; Failures = failures; Overruns = overruns;
            FrameBudgetMs = budgetMs; FrameUsedMs = usedMs; PeakSliceMs = peakMs; _tasks = tasks;
        }
    }

    // Cooperative, main-thread-owned accounting only. No callback queue, worker or business scheduling.
    // A true result transfers this request to us, even when deferred: the caller must not run a fallback.
    internal sealed class AdaptiveTaskCoordinator
    {
        private const int MaximumTasks = 16;
        private const double DefaultBudgetMs = .4, InitialRatio = 2, MinimumSliceMs = .005;
        private sealed class TaskState
        {
            internal string Key;
            internal long Runs, Deferrals, Failures, PendingOrder;
            internal int LastRequestFrame = -1, LastRunFrame = -1, LastDeferralFrame = -1;
            internal bool Pending;
            internal double AverageMs, CostRatio = InitialRatio, EligibleAt;
        }
        private readonly Func<double> _clock;
        private readonly TaskState[] _tasks = new TaskState[MaximumTasks];
        private int _count, _frame = -1, _revision;
        private long _order, _runs, _deferrals, _failures, _overruns;
        private double _budgetMs = DefaultBudgetMs, _frameBudgetMs = DefaultBudgetMs, _frameUsedMs, _frameMs, _peakMs;
        private bool _running;
        private TaskState _runningTask;
        internal bool Enabled { get; private set; }

        internal AdaptiveTaskCoordinator(Func<double> clockMilliseconds = null)
        { _clock = clockMilliseconds ?? (() => Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)); }

        internal void Configure(bool enabled, double budgetMs)
        {
            double budget = Finite(budgetMs) ? Clamp(budgetMs, .05, 2) : DefaultBudgetMs;
            if (Enabled == enabled && _budgetMs == budget) return;
            _revision++; Enabled = enabled; _budgetMs = budget;
            _frameBudgetMs = EffectiveBudget(_frameMs);
            // Do not replenish a partially consumed frame when the UI changes its budget.
            if (!enabled) for (int i = 0; i < _count; i++) _tasks[i].Pending = false;
        }

        internal void ResetLearning()
        {
            _revision++; _runs = _deferrals = _failures = _overruns = 0; _peakMs = 0; _order = 0;
            for (int i = 0; i < _count; i++)
            {
                var task = _tasks[i];
                task.Runs = task.Deferrals = task.Failures = task.PendingOrder = 0;
                task.AverageMs = task.EligibleAt = 0; task.CostRatio = InitialRatio; task.Pending = false;
                // Preserve this frame's ownership/deduplication and actual time already spent.
            }
        }

        internal bool TryRun(string key, int frame, double nowSeconds, double frameMs, double requestedMs, Action<double> slice)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 96 || frame < 0 || !Finite(nowSeconds) || nowSeconds < 0
                || !Finite(frameMs) || frameMs < 0 || !Finite(requestedMs) || requestedMs <= 0 || slice == null) return false;
            if (_running)
            {
                // Even a callback that disables/resets us cannot recursively run a fallback through this API.
                var nested = Find(key);
                if (Enabled && frame == _frame)
                {
                    if (nested == null && _count < MaximumTasks)
                    { nested = new TaskState { Key = key }; _tasks[_count++] = nested; }
                    if (nested != null)
                    {
                        if (nested != _runningTask && nested.LastRequestFrame != frame && nested.LastRunFrame != frame) Request(nested, frame);
                        Defer(nested, frame);
                    }
                    else _deferrals++;
                }
                return true;
            }
            if (!Enabled || frame < _frame) return false;
            var task = Find(key);
            if (task == null)
            {
                if (_count == MaximumTasks) return false;
                task = new TaskState { Key = key }; _tasks[_count++] = task;
            }
            BeginFrame(frame, frameMs);
            if (task.LastRequestFrame == frame || task.LastRunFrame == frame)
            { Defer(task, frame); return true; }
            Request(task, frame);
            double remaining = _frameBudgetMs - _frameUsedMs;
            double floor = Math.Min(requestedMs, Math.Min(MinimumSliceMs, _frameBudgetMs));
            if (nowSeconds < task.EligibleAt || remaining < floor || OlderPending(task, nowSeconds))
            { Defer(task, frame); return true; }
            double granted = Math.Min(requestedMs, Math.Max(floor, remaining / Math.Max(1, task.CostRatio)));
            granted = Math.Min(granted, remaining);
            task.Pending = false; task.LastRunFrame = frame;
            int revision = _revision;
            double started = ReadClock();
            bool failed = false;
            _running = true; _runningTask = task;
            try { slice(granted); }
            catch { failed = true; throw; }
            finally
            {
                double ended = ReadClock();
                double cost = Finite(started) && Finite(ended) && ended >= started ? ended - started : granted;
                if (!Finite(cost)) cost = granted;
                // Actual work still consumed this frame, even if the callback reset learning or disabled us.
                _frameUsedMs += cost;
                _running = false; _runningTask = null;
                if (revision == _revision)
                {
                    _runs++; task.Runs++;
                    if (failed) { _failures++; task.Failures++; }
                    _peakMs = Math.Max(_peakMs, cost);
                    task.AverageMs = task.Runs == 1 ? cost : task.AverageMs * .75 + cost * .25;
                    double observed = Clamp(cost / granted, .25, 32);
                    task.CostRatio = Clamp(task.CostRatio * .75 + observed * .25, .25, 32);
                    if (cost > granted + .000001)
                    {
                        _overruns++;
                        task.EligibleAt = nowSeconds + cost / 1000 + Math.Min(.25, Math.Max(.01, (observed - 1) * .025));
                    }
                    else if (failed) task.EligibleAt = nowSeconds + cost / 1000 + .025;
                }
            }
            return true;
        }

        private void BeginFrame(int frame, double frameMs)
        {
            if (_frame == frame) return;
            _frame = frame; _frameMs = frameMs; _frameBudgetMs = EffectiveBudget(frameMs); _frameUsedMs = 0;
            // A caller must renew a deferred request next frame. Abandoned requests cannot block everyone forever.
            for (int i = 0; i < _count; i++)
                if (_tasks[i].LastRequestFrame != frame - 1) _tasks[i].Pending = false;
        }
        private double EffectiveBudget(double frameMs) => _budgetMs * (frameMs > 16.666667 ? Math.Max(.25, 16.666667 / frameMs) : 1);
        private TaskState Find(string key)
        {
            for (int i = 0; i < _count; i++) if (string.Equals(_tasks[i].Key, key, StringComparison.Ordinal)) return _tasks[i];
            return null;
        }
        private void Request(TaskState task, int frame)
        {
            task.LastRequestFrame = frame;
            if (!task.Pending) { task.Pending = true; task.PendingOrder = ++_order; }
        }
        private bool OlderPending(TaskState task, double now)
        {
            for (int i = 0; i < _count; i++)
            {
                var other = _tasks[i];
                if (other != task && other.Pending && other.PendingOrder < task.PendingOrder && other.EligibleAt <= now
                    && other.LastRunFrame != _frame) return true;
            }
            return false;
        }
        private void Defer(TaskState task, int frame)
        {
            if (task.LastDeferralFrame == frame) return;
            task.LastDeferralFrame = frame; task.Deferrals++; _deferrals++;
        }
        private double ReadClock() { try { return _clock(); } catch { return double.NaN; } }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));

        internal CoordinatorSnapshot Snapshot
        {
            get
            {
                var tasks = new CoordinatorTaskSnapshot[_count];
                for (int i = 0; i < tasks.Length; i++)
                {
                    var task = _tasks[i];
                    tasks[i] = new CoordinatorTaskSnapshot(task.Key, task.Runs, task.Deferrals, task.Failures, task.AverageMs, task.CostRatio);
                }
                return new CoordinatorSnapshot(_runs, _deferrals, _failures, _overruns, _frameBudgetMs, _frameUsedMs, _peakMs, tasks);
            }
        }
    }
}
