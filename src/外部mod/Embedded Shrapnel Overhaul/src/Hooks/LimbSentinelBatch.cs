using System.Collections.Generic;

namespace EmbeddedShrapnelOverhaul
{
    internal struct LimbWrite
    {
        internal Limb Limb;
        internal int Written;
    }

    /// <summary>Parks several limbs at -1 and reports which ones a vanilla call wrote to.</summary>
    internal sealed class LimbSentinelBatch
    {
        private readonly Dictionary<Limb, int> _saved = new Dictionary<Limb, int>();

        internal bool IsEmpty { get { return _saved.Count == 0; } }

        internal void Arm(Limb limb)
        {
            if (limb == null || _saved.ContainsKey(limb)) return;
            _saved[limb] = limb.shrapnel;
            limb.shrapnel = -1;
        }

        internal List<LimbWrite> ReleaseWritten()
        {
            var writes = new List<LimbWrite>();
            foreach (var entry in _saved)
            {
                Limb limb = entry.Key;
                if (limb == null) continue;
                int written = limb.shrapnel;
                limb.shrapnel = entry.Value;
                if (written > 0) writes.Add(new LimbWrite { Limb = limb, Written = written });
            }
            _saved.Clear();
            return writes;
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
