using System;
using System.Collections.Generic;
using System.Linq;
using DDEN.MPreducer.Core;

internal static class AdaptiveCoordinatorTests
{
    internal static void Run(Action<bool, string> check)
    {
        Validation(check); Learning(check); SharedBudgetAndFairness(check); LifecycleAndErrors(check);
    }
    private static bool Near(double a, double b) => Math.Abs(a - b) < .000001;
    private static void Validation(Action<bool, string> check)
    {
        double clock = 0; int calls = 0;
        var coordinator = new AdaptiveTaskCoordinator(() => clock);
        Action<double> work = grant => { calls++; clock += grant; };
        check(!coordinator.Enabled && !coordinator.TryRun("off", 0, 0, 10, .4, work) && coordinator.Snapshot.RegisteredTasks == 0,
            "coordinator is opt-in and disabled requests retain their original caller path");
        coordinator.Configure(true, double.NaN);
        check(Near(coordinator.Snapshot.FrameBudgetMs, .4), "invalid configuration uses the conservative default budget");
        check(!coordinator.TryRun(null, 0, 0, 10, .4, work) && !coordinator.TryRun("", 0, 0, 10, .4, work)
            && !coordinator.TryRun(new string('x', 97), 0, 0, 10, .4, work)
            && !coordinator.TryRun("x", -1, 0, 10, .4, work)
            && !coordinator.TryRun("x", 0, double.NaN, 10, .4, work)
            && !coordinator.TryRun("x", 0, -1, 10, .4, work)
            && !coordinator.TryRun("x", 0, 0, double.PositiveInfinity, .4, work)
            && !coordinator.TryRun("x", 0, 0, -1, .4, work)
            && !coordinator.TryRun("x", 0, 0, 10, 0, work)
            && !coordinator.TryRun("x", 0, 0, 10, double.NaN, work)
            && !coordinator.TryRun("x", 0, 0, 10, .4, null) && calls == 0 && coordinator.Snapshot.RegisteredTasks == 0,
            "invalid requests are rejected before registration or invocation");
        for (int i = 0; i < 16; i++)
            check(coordinator.TryRun(i == 0 ? new string('a', 96) : "task" + i, i, i, 10, .1, work), "bounded task slot " + i);
        check(coordinator.Snapshot.RegisteredTasks == 16 && !coordinator.TryRun("overflow", 20, 20, 10, .1, work),
            "the seventeenth key stays with its caller rather than creating an unbounded registry");
        var snapshot = coordinator.Snapshot; var tasks = snapshot.Tasks; tasks[0] = null;
        check(snapshot.Tasks[0] != null && coordinator.Snapshot.Tasks[0] != null, "snapshot arrays cannot mutate coordinator state or each other");
        coordinator.Configure(true, 100);
        check(Near(coordinator.Snapshot.FrameBudgetMs, 2), "configured frame budget has a two millisecond ceiling");
        coordinator.Configure(true, -100);
        check(Near(coordinator.Snapshot.FrameBudgetMs, .05), "configured frame budget has a positive floor");
        coordinator.ResetLearning();
        check(coordinator.Snapshot.RegisteredTasks == 16 && coordinator.Snapshot.Runs == 0
            && coordinator.Snapshot.Tasks.All(task => task.Runs == 0 && Near(task.CostRatio, 2)), "reset clears learning without silently expanding or replacing task identities");
    }
    private static void Learning(Action<bool, string> check)
    {
        double clock = 0; var coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        var grants = new List<double>();
        for (int frame = 0; frame < 40; frame++)
            coordinator.TryRun("costly", frame, frame, 10, .4, grant => { grants.Add(grant); clock += grant * 4; });
        var learned = coordinator.Snapshot;
        check(grants.Count == 40 && Near(grants[0], .2) && grants.Last() < .101 && grants.Last() > .099,
            "measured cost-to-grant EWMA converges to a smaller slice for costly cooperative work");
        check(Math.Abs(learned.Tasks[0].CostRatio - 4) < .001 && learned.Overruns == 40 && learned.PeakSliceMs >= .8 - .000001,
            "overruns are observed honestly rather than pretending the first costly operation was preempted");
        for (int frame = 40; frame < 80; frame++)
            coordinator.TryRun("costly", frame, frame, 10, .4, grant => { grants.Add(grant); clock += grant * .5; });
        check(Near(grants.Last(), .4) && coordinator.Snapshot.Tasks[0].CostRatio < .501,
            "cheap measured work recovers its allowance without growing beyond the requested or configured budget");
        double before = coordinator.Snapshot.FrameUsedMs;
        coordinator.ResetLearning();
        check(Near(coordinator.Snapshot.FrameUsedMs, before) && coordinator.Snapshot.Runs == 0 && coordinator.Snapshot.PeakSliceMs == 0,
            "reset does not mint more current-frame time while clearing cumulative learning");
        int repeated = 0;
        coordinator.TryRun("costly", 79, 79, 10, .4, grant => repeated++);
        check(repeated == 0, "reset cannot cause the same task to run twice in one frame");

        coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        double normal = 0, slow = 0;
        coordinator.TryRun("normal", 1, 0, 10, .4, grant => { normal = grant; clock += grant; });
        coordinator.TryRun("slow", 2, 1, 50, .4, grant => { slow = grant; clock += grant; });
        check(slow < normal && coordinator.Snapshot.FrameBudgetMs < .134 && coordinator.Snapshot.FrameBudgetMs > .133,
            "a slow frame tightens the shared budget before any slice executes");
        double smallest = double.MaxValue;
        for (int frame = 3; frame < 30; frame++)
            coordinator.TryRun("indivisible", frame, frame, 1000, .4, grant => { smallest = Math.Min(smallest, grant); clock += 100; });
        check(smallest >= .005 && coordinator.Snapshot.Tasks.Single(task => task.Key == "indivisible").CostRatio <= 32,
            "extreme indivisible overruns keep bounded learning and a nonzero minimum slice");
    }
    private static void SharedBudgetAndFairness(Action<bool, string> check)
    {
        double clock = 0; var coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        var runs = new int[3];
        for (int frame = 0; frame < 12; frame++)
        {
            for (int task = 0; task < runs.Length; task++)
            {
                int index = task;
                coordinator.TryRun("task" + task, frame, frame, 10, .4, grant => { runs[index]++; clock += .4; });
            }
            check(coordinator.Snapshot.FrameUsedMs <= .400001, "all tasks share actual frame consumption " + frame);
        }
        check(runs.All(value => value >= 3) && runs.Sum() == 12, "oldest pending requests prevent starvation under a fixed caller order");
        long beforeRuns = coordinator.Snapshot.Runs, beforeDeferrals = coordinator.Snapshot.Deferrals;
        for (int i = 0; i < 10; i++) coordinator.TryRun("task0", 11, 11, 10, .4, grant => clock += 100);
        check(coordinator.Snapshot.Runs == beforeRuns && coordinator.Snapshot.Deferrals <= beforeDeferrals + 1,
            "same-frame repeated requests merge instead of running or counting deferrals repeatedly");

        coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        coordinator.TryRun("cost", 0, 0, 10, .4, grant => clock += 10);
        int blocked = 0;
        check(coordinator.TryRun("cost", 1, .01, 10, .4, grant => blocked++) && blocked == 0,
            "an overrun is briefly deferred without handing it to a fallback");
        coordinator.TryRun("cost", 2, .261, 10, .4, grant => { blocked++; clock += .01; });
        check(blocked == 1, "even a severe overrun is eligible again within a quarter second after its callback finishes");
        coordinator.TryRun("cost", 3, .27, 10, .4, grant => clock += .4);
        coordinator.TryRun("abandoned", 3, .27, 10, .4, grant => clock += 1);
        int resumed = 0;
        coordinator.TryRun("new", 4, .3, 10, .4, grant => resumed++);
        coordinator.TryRun("new", 5, .4, 10, .4, grant => resumed++);
        check(resumed >= 1, "a caller that stops renewing its pending request cannot permanently block other tasks");
    }
    private static void LifecycleAndErrors(Action<bool, string> check)
    {
        double clock = 0; var coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        var original = new InvalidOperationException("owned test exception"); Exception caught = null;
        try { coordinator.TryRun("throws", 0, 0, 10, .4, grant => { clock += .1; throw original; }); }
        catch (Exception error) { caught = error; }
        check(ReferenceEquals(original, caught) && coordinator.Snapshot.Runs == 1 && coordinator.Snapshot.Failures == 1
            && coordinator.Snapshot.Tasks[0].Failures == 1 && Near(coordinator.Snapshot.FrameUsedMs, .1),
            "failure records elapsed work and preserves the exact exception object");
        int retried = 0;
        check(coordinator.TryRun("throws", 0, 0, 10, .4, grant => retried++) && retried == 0,
            "a failed callback is never replayed in its frame");
        int nested = 0;
        coordinator.TryRun("outer", 1, 1, 10, .4, grant =>
        {
            check(coordinator.TryRun("outer", 1, 1, 10, .4, inner => nested++), "recursive request remains owned");
            check(coordinator.TryRun("nested", 1, 1, 10, .4, inner => nested++), "another recursive task is deferred");
            clock += .05;
        });
        check(nested == 0 && coordinator.Snapshot.RegisteredTasks == 3, "recursion registers only data and never invokes nested work");
        coordinator.TryRun("nested", 2, 2, 10, .4, grant => { nested++; clock += .01; });
        check(nested == 1, "deferred recursive work runs only when its caller explicitly submits it again");

        coordinator = new AdaptiveTaskCoordinator(() => clock); coordinator.Configure(true, .4);
        coordinator.TryRun("reset", 0, 0, 10, .4, grant => { coordinator.ResetLearning(); clock += 1; });
        check(coordinator.Snapshot.Runs == 0 && coordinator.Snapshot.Overruns == 0
            && Near(coordinator.Snapshot.Tasks[0].CostRatio, 2) && Near(coordinator.Snapshot.FrameUsedMs, 1),
            "callback reset discards stale learning while accounting for time actually consumed");
        int later = 0;
        coordinator.TryRun("later", 0, 0, 10, .4, grant => later++);
        check(later == 0, "reset from a callback cannot bypass the shared frame budget");
        coordinator.TryRun("later", 1, 1, 10, .4, grant =>
        {
            coordinator.Configure(false, .4);
            check(coordinator.TryRun("nested-disabled", 1, 1, 10, .4, inner => later++), "in-flight disable still blocks recursive fallback");
            clock += .2;
        });
        check(!coordinator.Enabled && coordinator.Snapshot.Runs == 0 && later == 0
            && !coordinator.TryRun("off", 2, 2, 10, .4, grant => later++), "disable discards in-flight learning and restores subsequent caller control");
        coordinator.Configure(true, .4);
        coordinator.TryRun("later", 2, 2, 10, .4, grant => { later++; clock += .1; });
        check(later == 1 && coordinator.Snapshot.Runs == 1, "reenabling has no retained callback or hidden replay");
        coordinator = new AdaptiveTaskCoordinator(() => double.NaN); coordinator.Configure(true, .4);
        check(coordinator.TryRun("clock-unavailable", 0, 0, 10, .4, grant => later++)
            && Near(coordinator.Snapshot.FrameUsedMs, .2), "an unusable diagnostic clock conservatively charges the grant without rerunning work");
    }
}
