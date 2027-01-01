using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Holds one limb at the -1 sentinel while a vanilla method runs, so a fixed shrapnel write can be
    /// detected and undone. Not thread-safe on purpose: all Harmony hooks run on the main thread.
    /// </summary>
    internal sealed class SentinelSlot
    {
        private Limb _held;
        private int _saved;
        private bool _armed;

        internal bool Park(Limb limb)
        {
            Restore();
            if (limb == null) return false;
            _held = limb;
            _saved = limb.shrapnel;
            _armed = true;
            limb.shrapnel = -1;
            return true;
        }

        internal bool Unpark(out Limb limb, out int written, out int saved)
        {
            limb = _held;
            written = 0;
            saved = _saved;
            if (!_armed)
            {
                limb = null;
                return false;
            }
            _armed = false;
            _held = null;
            if (limb == null) return false;

            written = limb.shrapnel;
            limb.shrapnel = saved;
            return true;
        }

        internal void Restore()
        {
            if (_armed && _held != null) _held.shrapnel = _saved;
            _armed = false;
            _held = null;
        }
    }
}
