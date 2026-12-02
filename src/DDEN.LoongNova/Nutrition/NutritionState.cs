using System;
using Newtonsoft.Json.Linq;
namespace DDEN.LoongNova
{
    internal sealed class NutritionState
    {
        internal const float Capacity = 1000;
        internal float Amount;
        internal long Revision;
        internal bool Add(float amount)
        {
            if (!Finite(amount) || amount <= 0 || amount > Capacity - Amount + 0.00001f) return false;
            Amount = Math.Min(Capacity, Amount + amount); Revision++; return true;
        }
        internal float Consume()
        {
            float dose = Math.Min(20, Amount);
            if (dose > 0) { Amount -= dose; Revision++; }
            return dose;
        }
        internal JObject Capture() => new JObject { ["amount"] = Amount, ["revision"] = Revision };
        internal bool Restore(JToken data)
        {
            float? amount = data?.Value<float?>("amount");
            if (!amount.HasValue || !Finite(amount.Value) || amount < 0 || amount > Capacity) return false;
            Amount = amount.Value; Revision = Math.Max(0, data.Value<long?>("revision") ?? 0); return true;
        }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
