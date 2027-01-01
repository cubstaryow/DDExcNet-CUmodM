using System.Collections.Generic;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Remembers limb.shrapnel values for a batch of limbs and can undo writes made while the batch was open.</summary>
    internal sealed class LimbBaseline
    {
        private readonly Dictionary<Limb, int> _saved = new Dictionary<Limb, int>();

        internal bool IsEmpty { get { return _saved.Count == 0; } }

        internal void Clear()
        {
            _saved.Clear();
        }

        internal void Capture(Limb limb)
        {
            if (limb != null && !_saved.ContainsKey(limb)) _saved[limb] = limb.shrapnel;
        }

        internal void Capture(IEnumerable<Limb> limbs)
        {
            if (limbs == null) return;
            foreach (Limb limb in limbs) Capture(limb);
        }

        /// <summary>For explosion-style writes: restores limbs whose count went up and returns them.</summary>
        internal List<Limb> RestoreGrown()
        {
            var hits = new List<Limb>();
            foreach (var entry in _saved)
            {
                Limb limb = entry.Key;
                if (limb == null) continue;
                int before = entry.Value;
                if (limb.shrapnel > before)
                {
                    limb.shrapnel = before;
                    hits.Add(limb);
                }
            }
            _saved.Clear();
            return hits;
        }

        /// <summary>Restores every limb whose count differs from the saved value and returns those limbs.</summary>
        internal List<Limb> RestoreChanged()
        {
            var changed = new List<Limb>();
            foreach (var entry in _saved)
            {
                Limb limb = entry.Key;
                if (limb == null) continue;
                if (limb.shrapnel != entry.Value)
                {
                    changed.Add(limb);
                    limb.shrapnel = entry.Value;
                }
            }
            _saved.Clear();
            return changed;
        }

        internal void RestoreAll()
        {
            foreach (var entry in _saved)
            {
                if (entry.Key != null) entry.Key.shrapnel = entry.Value;
            }
            _saved.Clear();
        }
    }
}
