using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DDEN.ModLoader.Core;

internal static class BudgetTests
{
    private static void Check(bool condition, string message) => Program.Check(condition, message);
    private static bool Near(double a, double b) => Math.Abs(a - b) < .000001;
    internal static void Run()
    { DefaultsAndBounds(); FairnessAndLearning(); Deadlines(); Lifecycle(); WeakOwnership(); }

    private static void DefaultsAndBounds()
    {
        var budget = new InterceptBudget(); var state = new GateState();
        Check(!budget.Enabled && budget.ShouldRun(state, 0, 0, 10, true) && state.Owner == null,
            "disabled interception always retains native execution without registration");
        budget.Configure(true, double.NaN, 2);
        Check(Near(budget.FrameBudgetMs, .4), "invalid budget uses a finite conservative default");
        for (int i = 0; i < 5; i++)
            Check(budget.ShouldRun(state, 0, 0, 10, false), "protected or FixedUpdate calls are never deduplicated/deferred " + i);
        Check(state.Owner == null && Near(budget.FrameUsedMs, 0), "observation does not consume adjustable callback budget");
        Check(budget.ShouldRun(null, 0, 0, 10, true)
            && budget.ShouldRun(state, -1, 0, 10, true)
            && budget.ShouldRun(state, 0, double.NaN, 10, true)
            && budget.ShouldRun(state, 0, 0, double.PositiveInfinity, true), "invalid clocks/state fail open to the native callback");
        budget.Configure(true, -1, 2);
        Check(Near(budget.FrameBudgetMs, .05), "budget has a positive floor");
        budget.Configure(true, 100, 2);
        Check(Near(budget.FrameBudgetMs, 8), "budget has an eight millisecond ceiling");
        budget.Configure(true, .4, 0);
        Check(budget.ShouldRun(state, 1, .01, 10, true), "zero maximum deferral always admits callbacks");
        budget.RecordCost(state, 1, 5, false, budget.Revision);
        Check(budget.ShouldRun(new GateState(), 1, .01, 10, true), "zero deferral remains native even after an overrun");
        budget = new InterceptBudget(); budget.Configure(true, .4, 2);
        state = new GateState(); budget.ShouldRun(state, 1, 0, 50, true);
        Check(budget.FrameBudgetMs > .133 && budget.FrameBudgetMs < .134, "slow rendered frames reduce the discretionary budget");
        Check(budget.ShouldRun(state, 0, 0, 10, true), "a regressing frame clock cannot stall original execution");
    }

    private static void FairnessAndLearning()
    {
        var budget = new InterceptBudget(); budget.Configure(true, .1, 2);
        var states = new[] { new GateState(), new GateState(), new GateState() };
        var runs = new int[3]; var last = new[] { -1, -1, -1 }; int maximumGap = 0;
        for (int frame = 0; frame < 40; frame++)
        for (int index = 0; index < states.Length; index++)
            if (budget.ShouldRun(states[index], frame, frame * .016, 16, true))
            {
                if (last[index] >= 0) maximumGap = Math.Max(maximumGap, frame - last[index]);
                last[index] = frame; runs[index]++;
                budget.RecordCost(states[index], frame, .1, false, budget.Revision);
            }
        Check(runs[0] > 10 && runs[1] > 10 && runs[2] > 10 && maximumGap <= 3,
            "stable caller order cannot starve any instance beyond the bounded deferral");
        Check(states[0].Deferrals > 0 && states[1].Deferrals > 0 && states[2].Deferrals > 0,
            "shared actual cost is charged across all participating instances");
        budget = new InterceptBudget(); budget.Configure(true, .1, 2);
        var expensive = new GateState(); var cheap = new GateState();
        for (int frame = 0; frame < 30; frame++)
        {
            if (budget.ShouldRun(expensive, frame, frame * .016, 16, true))
                budget.RecordCost(expensive, frame, .5, false, budget.Revision);
            if (budget.ShouldRun(cheap, frame, frame * .016, 16, true))
                budget.RecordCost(cheap, frame, .005, false, budget.Revision);
        }
        Check(Near(expensive.AverageMs, .5) && Near(cheap.AverageMs, .005) && expensive.Runs < 30,
            "measured callback cost learns per instance and throttles indivisible expensive work");
        budget = new InterceptBudget(); budget.Configure(true, .1, 8);
        var first = new GateState(); var abandoned = new GateState(); var next = new GateState();
        budget.ShouldRun(first, 0, 0, 10, true); budget.RecordCost(first, 0, 1, false, budget.Revision);
        Check(!budget.ShouldRun(abandoned, 0, 0, 10, true), "depleted budget records a pending request");
        Check(budget.ShouldRun(next, 2, .02, 10, true), "an instance that stops requesting cannot block active entries forever");
        Check(budget.ShouldRun(abandoned, 10, .2, 10, true), "returning abandoned work retains its deadline and is not replayed from a queue");
    }

    private static void Deadlines()
    {
        var budget = new InterceptBudget(); budget.Configure(true, .1, 2);
        var burner = new GateState(); var waiting = new GateState();
        budget.ShouldRun(burner, 10, 0, 10, true); budget.RecordCost(burner, 10, 1, false, budget.Revision);
        Check(!budget.ShouldRun(waiting, 10, 0, 10, true), "work can be deferred after the frame budget is spent");
        for (int i = 0; i < 20; i++) Check(!budget.ShouldRun(waiting, 10, .001 * i, 10, true), "same-frame repeated native request does not age by call count " + i);
        Check(waiting.Deferrals == 1, "deferrals count rendered frames rather than repeated calls");
        Check(budget.ShouldRun(waiting, 12, .02, 10, true) && waiting.ForcedRuns == 1,
            "maximum delayed rendered frames forces progress despite estimated cost or shared budget");
        budget.RecordCost(waiting, 12, 1, false, budget.Revision);
        Check(budget.ShouldRun(waiting, 12, .02, 10, true), "admitted same-frame native calls remain real calls, not discarded duplicates");
        budget.RecordCost(waiting, 12, .5, false, budget.Revision);
        Check(waiting.Runs == 2 && Near(budget.FrameUsedMs, 1.5), "every admitted same-frame invocation is accounted");
        budget = new InterceptBudget(); budget.Configure(true, .1, 8);
        burner = new GateState(); waiting = new GateState();
        budget.ShouldRun(burner, 0, 0, 10, true); budget.RecordCost(burner, 0, 1, false, budget.Revision);
        budget.ShouldRun(waiting, 0, 0, 10, true);
        Check(budget.ShouldRun(waiting, 0, .101, 10, true) && waiting.ForcedRuns == 1,
            "100ms wall-clock bound applies even if a rendered frame has not advanced");
    }

    private static void Lifecycle()
    {
        var budget = new InterceptBudget(); budget.Configure(true, .1, 2);
        var state = new GateState(); budget.ShouldRun(state, 1, 0, 10, true);
        int revision = budget.Revision;
        budget.Reset(); budget.RecordCost(state, 1, .2, true, revision);
        Check(state.Runs == 0 && state.Failures == 0 && Near(budget.FrameUsedMs, .2),
            "in-flight reset rejects old learning but retains actual current-frame consumption");
        Check(!budget.ShouldRun(new GateState(), 1, 0, 10, true), "reset never mints fresh budget in an already consumed frame");
        Check(budget.ShouldRun(state, 1, 0, 10, true), "reset preserves admission of additional native calls in the same frame");
        revision = budget.Revision;
        budget.Configure(false, .1, 2); budget.RecordCost(state, 1, .3, false, revision);
        Check(Near(budget.FrameUsedMs, .5) && state.Runs == 0 && budget.ShouldRun(new GateState(), 1, 0, 10, true),
            "disable during callback charges work without learning or retaining a blocked queue");
        budget.Configure(true, .1, 2);
        Check(!budget.ShouldRun(new GateState(), 1, 0, 10, true), "reenable in the same frame preserves existing debt");
        Check(budget.ShouldRun(state, 3, .03, 10, true) && Near(budget.FrameUsedMs, 0), "new rendered frame replenishes its own budget after abandoned requests expire");
        budget.RecordCost(state, 3, .01, true, budget.Revision);
        Check(state.Runs == 1 && state.Failures == 1, "failed original calls are accounted once, without any callback replay API");
        budget.RecordCost(state, 3, double.NaN, false, budget.Revision);
        Check(state.Runs == 1 && Near(budget.FrameUsedMs, .01), "invalid duration cannot poison later budgets");
        var otherBudget = new InterceptBudget(); otherBudget.Configure(true, .1, 2);
        Check(otherBudget.ShouldRun(state, 2, .02, 10, true) && Near(otherBudget.FrameUsedMs, 0), "state from another owner fails open without transferring its ledger");
        var table = new ConditionalWeakTable<object, Dictionary<int, GateState>>();
        var one = new object(); var two = new object();
        var oneStates = table.GetOrCreateValue(one); var twoStates = table.GetOrCreateValue(two);
        oneStates.Add(0, new GateState()); oneStates.Add(1, new GateState()); twoStates.Add(0, new GateState());
        Check(!ReferenceEquals(oneStates[0], twoStates[0]) && !ReferenceEquals(oneStates[0], oneStates[1]),
            "weak identity tables keep equal method slots isolated per instance and per phase");
    }

    private static void WeakOwnership()
    {
        var budget = new InterceptBudget(); budget.Configure(true, .1, 0);
        WeakReference reference = RegisterEphemeral(budget);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Check(!reference.IsAlive, "budget registry weakly retains states and cannot retain component instances");
        var retained = new List<GateState>();
        bool registered = true;
        for (int i = 0; i < 512; i++)
        { var state = new GateState(); retained.Add(state); registered &= budget.ShouldRun(state, i, i, 10, true) && state.Owner == budget; }
        Check(registered, "all 512 bounded active state slots can be registered");
        var overflow = new GateState();
        Check(budget.ShouldRun(overflow, 600, 600, 10, true) && overflow.Owner == null, "state registry overflow preserves native execution");
        int compactions = budget.Compactions;
        for (int i = 0; i < 100; i++) budget.ShouldRun(new GateState(), 600, 600, 10, true);
        Check(budget.Compactions == compactions, "a full registry compacts at most once per frame regardless of unregistered instance count");
        GC.KeepAlive(retained);
        retained.Clear(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var replacement = new GateState();
        Check(budget.ShouldRun(replacement, 601, 601, 10, true) && replacement.Owner == budget && budget.Compactions == compactions + 1,
            "next-frame compaction reclaims collected states and admits a replacement");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterEphemeral(InterceptBudget budget)
    { var state = new GateState(); budget.ShouldRun(state, 0, 0, 10, true); return new WeakReference(state); }
}
