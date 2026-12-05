using CUCoreLib.Helpers;
using DDEN.Shared;
using HarmonyLib;
namespace DDEN.LoongNova
{
    [HarmonyPatch(typeof(Item),nameof(Item.GetItem))]
    internal static class NeuralBoosterTolerance
    {
        [HarmonyPostfix,HarmonyPriority(Priority.Last)]
        private static void Wrap(string id,ref ItemInfo __result)
        {
            if(id!="neuralbooster" || __result?.useAction==null || __result.useAction.Target is ProtectedUse)return;
            __result.useAction=new ProtectedUse(__result.useAction).Invoke;
        }
        // Wrap the actual native callback: all positive effects and native MP use routing stay intact.
        internal sealed class ProtectedUse
        {
            private readonly ItemInfo.Use _native;
            internal ProtectedUse(ItemInfo.Use native){_native=native;}
            internal void Invoke(Body body,Item item)
            {
                var status=body.GetStatus<NeuralResilience>();
                bool protect=item.condition>0 && body.usedNeuralBooster && status.Charges>0;
                if(!protect){_native(body,item);return;}
                float condition=item.condition,growth=body.brainGrowSickness;
                body.usedNeuralBooster=false;body.brainGrowSickness=0;
                try{_native(body,item);}
                finally
                {
                    body.usedNeuralBooster=true;
                    bool consumed=item.condition<condition;
                    if(consumed)status.Charges=0;
                    body.brainGrowSickness=consumed?0:growth;
                    if(consumed && (!Mp.IsRunning || Mp.IsServer))MedicalEffects.PushHealth(body);
                }
            }
        }
    }
}
