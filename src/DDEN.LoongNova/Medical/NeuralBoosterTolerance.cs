using CUCoreLib.Helpers;
using DDEN.Shared;
using HarmonyLib;
namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class NeuralBoosterTolerance
    {
        [HarmonyPatch(typeof(Item), "SetupItems"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void WrapGlobal()
        {
            if (Item.GlobalItems == null) return;
            if (!Item.GlobalItems.TryGetValue("neuralbooster", out var info) || info?.useAction == null) return;
            if (info.useAction.Target is ProtectedUse) return;
            info.useAction = new ProtectedUse(info.useAction).Invoke;
        }
        [HarmonyPatch(typeof(Item), nameof(Item.GetItem)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Wrap(string id, ref ItemInfo __result)
        {
            if (id != "neuralbooster" || __result?.useAction == null || __result.useAction.Target is ProtectedUse) return;
            __result.useAction = new ProtectedUse(__result.useAction).Invoke;
        }
        // Wrap the actual native callback: all positive effects and native MP use routing stay intact.
        internal sealed class ProtectedUse
        {
            private readonly ItemInfo.Use _native;
            internal ProtectedUse(ItemInfo.Use native) { _native = native; }
            internal void Invoke(Body body, Item item)
            {
                if (body == null || item == null) return;
                var status = body.GetStatus<NeuralResilience>();
                bool protect = item.condition > 0 && status.Charges > 0 && (body.usedNeuralBooster || body.brainGrowSickness > 0f);
                if (!protect) { _native(body, item); return; }
                bool wasUsed = body.usedNeuralBooster;
                float condition = item.condition, growth = body.brainGrowSickness;
                body.usedNeuralBooster = false; body.brainGrowSickness = 0;
                try { _native(body, item); }
                finally
                {
                    bool consumed = item.condition < condition;
                    body.usedNeuralBooster = consumed ? true : wasUsed;
                    if (consumed) status.Charges = 0;
                    body.brainGrowSickness = consumed ? 0 : growth;
                    if (consumed && (!Mp.IsRunning || Mp.IsServer)) MedicalEffects.PushHealth(body);
                }
            }
        }
    }
}
