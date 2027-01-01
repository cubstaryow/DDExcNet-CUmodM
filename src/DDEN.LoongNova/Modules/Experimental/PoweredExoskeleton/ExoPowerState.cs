using System;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    // Armour durability remains Item.condition; this payload is only the removable energy card.
    internal sealed class ExoPowerState
    {
        internal const float IdleDrain = 0.1f, MovingDrain = 0.8f;
        internal readonly EnergyState Cell = new EnergyState();
        internal string Epoch = Guid.NewGuid().ToString("N");
        internal bool Powered => Cell.Loaded && Cell.Energy > 0;
        internal void Load(float energy, bool favourite)
        {
            Cell.Set(true, energy, favourite);
            Epoch = Guid.NewGuid().ToString("N");
        }
        internal void Eject()
        {
            Cell.Set(false, 0, false);
            Epoch = Guid.NewGuid().ToString("N");
        }
        internal void Advance(float seconds, bool active, bool moving)
        {
            if (!active || !Powered || !Finite(seconds) || seconds <= 0) return;
            Cell.Set(true, Math.Max(0, Cell.Energy - seconds * (moving ? MovingDrain : IdleDrain)), Cell.Favourite);
        }
        internal JObject Capture() => new JObject { ["cell"] = Cell.Capture(), ["epoch"] = Epoch };
        internal bool Restore(JToken token)
        {
            try
            {
                if (!(token is JObject) || token["epoch"]?.Type != JTokenType.String
                    || !Guid.TryParseExact(token.Value<string>("epoch"), "N", out _)) return false;
                var cell = token["cell"];
                var energy = cell is JObject ? cell["energy"] : null;
                if (energy == null || energy.Type != JTokenType.Float && energy.Type != JTokenType.Integer
                    || cell["revision"] != null && cell["revision"].Type != JTokenType.Integer) return false;
                var candidate = new EnergyState();
                if (!candidate.Restore(cell)) return false;
                Cell.Restore(candidate.Capture()); Epoch = token.Value<string>("epoch");
                return true;
            }
            catch (Exception) { return false; }
        }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
