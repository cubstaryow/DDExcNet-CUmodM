using System;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    // Saved per character through CCL, never in a process-wide or SteamID-wide ledger.
    internal sealed class JiahaoClaim
    {
        internal bool Claimed { get; private set; }
        internal bool Introduced { get; private set; }
        private bool _busy;
        internal bool TryGrant(Func<bool> create)
        {
            if (Claimed || _busy) return false;
            _busy = true;
            try { if (!create()) return false; Claimed = true; return true; }
            finally { _busy = false; }
        }
        internal bool Introduce()
        {
            if (Introduced) return false;
            Introduced = true; return true;
        }
        internal JObject Capture() => new JObject { ["claimed"] = Claimed, ["introduced"] = Introduced };
        internal void Acknowledge(JToken data)
        {
            // Replies can arrive after the first-wear event. These flags only move forward
            // during a session; a full save restore below remains an exact replacement.
            Claimed |= data?["claimed"]?.Type == JTokenType.Boolean && data.Value<bool>("claimed");
            Introduced |= data?["introduced"]?.Type == JTokenType.Boolean && data.Value<bool>("introduced");
        }
        internal void Restore(JToken data)
        {
            Claimed = data?["claimed"]?.Type == JTokenType.Boolean && data.Value<bool>("claimed");
            Introduced = data?["introduced"]?.Type == JTokenType.Boolean && data.Value<bool>("introduced");
        }
    }
}
