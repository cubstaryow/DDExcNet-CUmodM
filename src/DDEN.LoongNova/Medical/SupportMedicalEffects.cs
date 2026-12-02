using CUCoreLib.Data;
using CUCoreLib.Helpers;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
namespace DDEN.LoongNova
{
    [StatusOptions(Key="dden.loongnova.circulation-support.v1",SaveEnabled=true,ClientAuthoritative=false)]
    public sealed class CirculationSupport:BodyStatus { public float Remaining,Recovery; }
    [StatusOptions(Key="dden.loongnova.neural-awakening.v1",SaveEnabled=true,ClientAuthoritative=false)]
    public sealed class NeuralAwakening:BodyStatus { public float Remaining,Sleep; public bool OwnsSleep; }
    [StatusOptions(Key="dden.loongnova.neural-resilience.v1",SaveEnabled=true,ClientAuthoritative=false)]
    public sealed class NeuralResilience:BodyStatus { public int Charges; }
    internal static class SupportMedicalEffects
    {
        internal static void Apply(Body body,string id)
        {
            if(id==MedicalCatalog.CirculationId)body.GetStatus<CirculationSupport>().Remaining=SupportMedicalRules.CirculationSeconds;
            else if(id==MedicalCatalog.AwakeningId)body.GetStatus<NeuralAwakening>().Remaining=SupportMedicalRules.AwakeningSeconds;
            else if(id==MedicalCatalog.ResilienceId)
            {
                body.brainGrowSickness=0;body.brainHealth=SupportMedicalRules.Brain(body.brainHealth);
                body.GetStatus<NeuralResilience>().Charges=1; // Refresh one charge; never stack a stockpile.
            }
        }
        internal static void AwakeFloor(Body body)
        {
            if(!body.alive)return;
            var wake=body.GetStatus<NeuralAwakening>();
            if(body.GetStatus<RegenerationComa>().Remaining>0 || body.GetStatus<CirculationSupport>().Recovery>0)
            { body.consciousness=0;return; }
            if(wake.Sleep>0)
            {
                if(!body.sleeping)wake.OwnsSleep=true;
                body.sleeping=true;body.consciousness=Mathf.Min(10,body.consciousness);return;
            }
            if(wake.Remaining<=0)return;
            body.sleeping=false;
            body.consciousness=Mathf.Max(SupportMedicalRules.AwakeFloor,body.consciousness);
        }
        internal static void Tick(Body body,float delta)
        {
            var circulation=body.GetStatus<CirculationSupport>();var wake=body.GetStatus<NeuralAwakening>();
            if(!body.alive){circulation.Remaining=circulation.Recovery=wake.Remaining=wake.Sleep=0;wake.OwnsSleep=false;return;}
            float oldC=circulation.Remaining,oldW=wake.Remaining,oldRecovery=circulation.Recovery,oldSleep=wake.Sleep;
            float c=MedicalRules.TreatmentStep(circulation.Remaining,delta),w=MedicalRules.TreatmentStep(wake.Remaining,delta);
            circulation.Remaining=Mathf.Max(0,circulation.Remaining-c);wake.Remaining=Mathf.Max(0,wake.Remaining-w);
            bool endC=oldC>0 && circulation.Remaining<=0,endW=oldW>0 && wake.Remaining<=0;
            if(endC)circulation.Recovery=Mathf.Max(circulation.Recovery,SupportMedicalRules.CirculationComaSeconds);
            if(endW)wake.Sleep=Mathf.Max(wake.Sleep,SupportMedicalRules.AwakeningSleepSeconds);
            circulation.Recovery=Mathf.Max(0,circulation.Recovery-MedicalRules.TreatmentStep(circulation.Recovery,endC?Mathf.Max(0,delta-c):delta));
            wake.Sleep=Mathf.Max(0,wake.Sleep-MedicalRules.TreatmentStep(wake.Sleep,endW?Mathf.Max(0,delta-w):delta));
            // Release only sleep created by this dose. Do not wake a separate natural/drug sleep.
            if(oldSleep>0 && wake.Sleep<=0 && wake.OwnsSleep){body.sleeping=false;wake.OwnsSleep=false;}
            AwakeFloor(body);
            if(Mp.IsRunning && !Mp.IsServer)return;
            if((endC && circulation.Recovery>0) || (endW && wake.Sleep>0))body.Ragdoll();
            if(c>0)
            {
                if(body.bloodOxygen<100)body.bloodOxygen=Mathf.MoveTowards(body.bloodOxygen,100,2*c);
                if(body.bloodVolume<100)body.bloodVolume=Mathf.MoveTowards(body.bloodVolume,100,0.5f*c);
                body.bloodPressure=Mathf.MoveTowards(body.bloodPressure,120,3*c);
                body.heartRate=Mathf.MoveTowards(body.heartRate,70,5*c);
                body.fibrillationProgress=Mathf.Max(0,body.fibrillationProgress-2*c);
                body.shock=Mathf.Max(0,body.shock-c);
            }
            if(w>0)
            {
                AwakeFloor(body);
                foreach(var limb in body.limbs)
                    if(limb!=null && !limb.dismembered)limb.pain=Mathf.Max(0,limb.pain-30*w);
            }
            if(endC || endW || oldRecovery>0 && circulation.Recovery<=0 || oldSleep>0 && wake.Sleep<=0)MedicalEffects.PushHealth(body);
        }
    }
    [HarmonyPatch]
    internal static class SupportMedicalPatch
    {
        [HarmonyPatch(typeof(Body),nameof(Body.WakeUp)),HarmonyPrefix]
        private static bool AllowWake(Body __instance)=>!__instance.alive || __instance.GetStatus<NeuralAwakening>().Sleep<=0;
        [HarmonyPatch(typeof(Body),"Update"),HarmonyPrefix] private static void Before(Body __instance)=>SupportMedicalEffects.AwakeFloor(__instance);
        [HarmonyPatch(typeof(Body),"Update"),HarmonyPostfix,HarmonyPriority(Priority.Last)] private static void After(Body __instance)=>SupportMedicalEffects.Tick(__instance,Time.deltaTime);
    }
}
