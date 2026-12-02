using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class DisposableSupplyRules
    {
        internal const string Id = "dden.loongnova.disposable-supply-crate";
        // Merge eligible sources without counting an item twice for multiple categories.
        internal static IReadOnlyList<ArsenalLootPool.Entry> Candidates(Func<string,bool> registered)
        {
            var weights = new SortedDictionary<string,double>(StringComparer.Ordinal);
            foreach (var source in new[] { 2, 8 })
            foreach (var category in new[] { "tool", "container", "medical", "utility" })
            foreach (var entry in ArsenalLootPool.Entries(source, category))
                if (entry.Weight > 0 && registered(entry.Id))
                    weights[entry.Id] = weights.TryGetValue(entry.Id, out var previous) ? Math.Max(previous, entry.Weight) : entry.Weight;
            var result = new List<ArsenalLootPool.Entry>();
            foreach (var pair in weights) result.Add(new ArsenalLootPool.Entry(pair.Key, pair.Value));
            return result;
        }
        internal static string Pick(IReadOnlyList<ArsenalLootPool.Entry> entries, double roll)
        {
            if (double.IsNaN(roll) || roll < 0 || roll > 1 || entries.Count == 0) return null;
            double total = 0; foreach (var entry in entries) total += entry.Weight;
            double cursor = roll * total;
            foreach (var entry in entries) { if (cursor < entry.Weight) return entry.Id; cursor -= entry.Weight; }
            return entries[entries.Count - 1].Id;
        }
    }

    internal sealed class SingleSupplyOpening
    {
        private bool _busy, _opened;
        internal bool TryOpen<T>(Func<T> create, Action<T> prepare, Action<T> rollback, Action consume, out Exception error) where T : class
        {
            error = null;
            if (_busy || _opened) return false;
            _busy = true; T reward = null;
            try
            {
                reward = create();
                if (reward == null) throw new InvalidOperationException("No supply reward created");
                prepare(reward);
                consume(); _opened = true; return true;
            }
            catch (Exception failure)
            {
                error = failure;
                if (reward != null) try { rollback(reward); } catch { }
                return false;
            }
            finally { _busy = false; }
        }
    }
}
