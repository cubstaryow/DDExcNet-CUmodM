using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
namespace DDEN.LoongNova
{
    [HarmonyPatch]
    internal static class SmelterRepair
    {
        private sealed class Pending { internal readonly PendingActions Actions=new PendingActions();internal object Connection; }
        private static readonly ConditionalWeakTable<Item,Pending> Requests=new ConditionalWeakTable<Item,Pending>();
        private static bool Pair(Item first,Item second,out Item smelter,out Item matter)
        {
            smelter=first?.id==Registration.SmelterId?first:second?.id==Registration.SmelterId?second:null;
            matter=smelter==first?second:first;
            return smelter!=null && matter!=null && matter.id==Registration.MatterId && matter.condition>0 && SmelterRepairRules.CanRepair(smelter.condition);
        }
        [HarmonyPatch(typeof(Body),nameof(Body.CanCombine)),HarmonyPrefix,HarmonyPriority(Priority.First)]
        private static bool CanCombine(Item it1,Item it2,ref bool __result)
        {
            if(!Pair(it1,it2,out var smelter,out var matter))return true;
            __result=SmelterRepairRules.CanRepair(smelter.condition) && matter.condition>0;return false;
        }
        [HarmonyPatch(typeof(Body),nameof(Body.CombineItems)),HarmonyPrefix,HarmonyPriority(Priority.First)]
        private static bool Combine(Body __instance,Item it1,Item it2)
        {
            if(!Pair(it1,it2,out var smelter,out var matter))return true;
            Request(__instance,smelter,matter);return false;
        }
        [HarmonyPatch(typeof(PlayerCamera),"TryPerformInventoryAction"),HarmonyPrefix,HarmonyPriority(Priority.First)]
        private static bool Inventory(PlayerCamera __instance,RaycastResult hit,List<RaycastResult> uiCasts,ref bool __result)
        {
            if(__instance.body==null || __instance.dragItem?.id!=Registration.MatterId || hit.gameObject==null
                || !hit.gameObject.TryGetComponent<InvButton>(out var button) || !button.Overlaps(uiCasts))return true;
            var smelter=button.GetItem();if(!Pair(smelter,__instance.dragItem,out _,out _))return true;
            Request(__instance.body,smelter,__instance.dragItem);InventoryActionGuard.MarkHandled();__result=true;return false;
        }
        internal static void Request(Body body,Item smelter,Item matter)
        {
            if(!Mp.IsRunning || Mp.IsServer){Execute(body,smelter,matter);return;}
            if(!Mp.CoreReady || !LoongNovaPlugin.Service.Ready || smelter==null || matter==null)return;
            var pending=Requests.GetValue(smelter,_=>new Pending());
            object connection=NetworkAccess.Connection;
            if(!ReferenceEquals(connection,pending.Connection)){pending.Connection=connection;pending.Actions.Clear();}
            pending.Actions.Expire(Time.unscaledTime,out _);
            if(pending.Actions.Busy)return;
            int target=NetworkAccess.Id(smelter),source=NetworkAccess.Id(matter);if(target==0 || source==0)return;
            string request=Guid.NewGuid().ToString("N");pending.Actions.Add(request,"smelter-repair",Time.unscaledTime);
            bool sent=Mp.RequestServer(WeaponService.Channel,new JObject{["request"]=request,["operation"]="smelter-repair",["gun"]=target,["cell"]=source},
                reply=>pending.Actions.Finish(request));
            if(!sent)pending.Actions.Finish(request);
        }
        internal static JObject Execute(Body body,Item smelter,Item matter)
        {
            if(Mp.IsRunning && (!Mp.IsServer || !LoongNovaPlugin.Service.Ready) || body==null || !body.conscious
                || smelter?.id!=Registration.SmelterId || matter?.id!=Registration.MatterId
                || !NetworkAccess.CanAccess(body,smelter) || !NetworkAccess.CanAccess(body,matter) || !(matter.condition>0)
                || !SmelterRepairRules.TryRepair(smelter.condition,out float repaired))return new JObject{["ok"]=false};
            matter.condition=0; // Native Destroy is deferred: stop duplicate same-frame consumption.
            smelter.condition=repaired;
            UnityEngine.Object.Destroy(matter.gameObject);
            // Native SyncInfo detects condition changes; reuse that synchronization instead of a parallel state packet.
            return new JObject{["ok"]=true};
        }
    }
}
