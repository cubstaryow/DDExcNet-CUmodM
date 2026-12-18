using CUCoreLib.Data;
using CUCoreLib.Helpers;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;
namespace DDEN.LoongNova
{
    [StatusOptions(Key="dden.loongnova.satisfied.v1",SaveEnabled=true,ClientAuthoritative=false)]
    public sealed class NutritionSatisfied : BodyStatus { public float Remaining; }
    [HarmonyPatch]
    internal static class NutritionPatches
    {
        [HarmonyPatch(typeof(Body),nameof(Body.CanCombine)),HarmonyPrefix,HarmonyPriority(Priority.First)]
        private static bool CanLoad(Item it1,Item it2,ref bool __result)
        {
            var device=it1?.id==Registration.NutritionId?it1:it2?.id==Registration.NutritionId?it2:null;
            if(device==null)return true;
            var food=device==it1?it2:it1;
            __result=food!=device && SolidFoodNutrition.TryValue(food,out float value)
                && (!NutritionConverter.For(device).Known || value<=1000-NutritionConverter.For(device).State.Amount+0.00001f);
            return false;
        }
        [HarmonyPatch(typeof(Body),nameof(Body.CombineItems)),HarmonyPrefix,HarmonyPriority(Priority.First)]
        private static bool Load(Body __instance,Item it1,Item it2)
        {
            var device=it1?.id==Registration.NutritionId?it1:it2?.id==Registration.NutritionId?it2:null;
            if(device==null)return true;
            NutritionConverter.For(device).Request("load",__instance,device==it1?it2:it1);return false;
        }
        [HarmonyPatch(typeof(Item),nameof(Item.GetItem)),HarmonyPostfix]
        private static void UseDelegate(string id,ref ItemInfo __result)
        { if(id==Registration.NutritionId && __result!=null)__result.useAction=NutritionConverter.Use; }
        [HarmonyPatch(typeof(ItemInfo),nameof(ItemInfo.GetValue)),HarmonyPostfix,HarmonyPriority(Priority.Last)]
        private static void Value(Item item,ref int __result)
        { if(item?.id==Registration.NutritionId)__result=25; } // Reserve percentage is not equipment durability.
        [HarmonyPatch(typeof(Item),"get_totalWeight"),HarmonyPostfix]
        private static void Weight(Item __instance,ref float __result)
        { if(__instance.id==Registration.NutritionId)__result=1.5f+5*Mathf.Clamp01(__instance.condition); }
        [HarmonyPatch(typeof(PlayerCamera),nameof(PlayerCamera.ItemHoverDescription)),HarmonyPostfix]
        private static void Hint(Item item,ref (string,string) __result)
        {
            if(item?.id!=Registration.NutritionId || !item.Stats.rec.recognizable)return;
            var device=NutritionConverter.For(item);
            __result.Item2=EquipmentStatusText.Nutrition(!Mp.IsRunning || Mp.IsServer || device.Known,
                device.State.Amount,Registration.Text)+"\n\n"+__result.Item2;
        }
        [HarmonyPatch(typeof(Body),"Update"),HarmonyPostfix]
        private static void Satisfied(Body __instance)
        {
            var status=__instance.GetStatus<NutritionSatisfied>();
            if(status.Remaining<=0)return;
            if(!__instance.alive){status.Remaining=0;return;}
            float seconds=Mathf.Min(status.Remaining,Mathf.Max(0,Time.deltaTime));
            status.Remaining-=seconds;
            if(Mp.IsRunning && !Mp.IsServer)return;
            __instance.happiness=NutritionQualityRules.Recover(__instance.happiness,seconds);
            __instance.weightOffset=NutritionQualityRules.Weight(__instance.weightOffset,seconds);
            foreach(var limb in __instance.limbs)
            {
                if(limb==null || limb.dismembered || limb.prostheticInfo.hasProsthetic)continue;
                limb.muscleHealth=NutritionQualityRules.Recover(limb.muscleHealth,seconds);
                limb.skinHealth=NutritionQualityRules.Recover(limb.skinHealth,seconds);
                if(limb.broken)
                {
                    limb.boneHealTimer=NutritionQualityRules.HealBone(limb.boneHealTimer,seconds);
                    if(limb.boneHealTimer<=0f)limb.MendBone();
                }
            }
            if(status.Remaining<=0)MedicalEffects.PushHealth(__instance);
        }
    }
}
