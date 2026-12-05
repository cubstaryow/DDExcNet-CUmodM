using System;
using DDEN.LoongNova;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
internal static class SmelterRepairChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(float condition in new[]{-1,0,0.5f,0.75f,1,float.NaN,float.PositiveInfinity})
            check(!SmelterRepairRules.TryRepair(condition,out _),"Only living smelters strictly below half durability may accept repair");
        foreach(float condition in new[]{0.0001f,0.1f,0.49f,0.499999f})
            check(SmelterRepairRules.TryRepair(condition,out float result)&&Math.Abs(result-condition-0.5f)<0.00001f,"Repair adds exactly fifty percentage points");
        var body=new Body();var smelter=new Item{id=Registration.SmelterId,condition=0.1f};var matter=new Item{id=Registration.MatterId};
        Mp.IsRunning=Mp.IsServer=false;
        var result1=SmelterRepair.Execute(body,smelter,matter);
        check(result1.Value<bool>("ok")&&Math.Abs(smelter.condition-0.6f)<0.00001f&&matter.condition==0
            &&UnityEngine.Object.Destroyed.Contains(matter.gameObject),"Singleplayer repair consumes one matter item before deferred destruction");
        smelter.condition=0.1f;
        check(!SmelterRepair.Execute(body,smelter,matter).Value<bool>("ok")&&smelter.condition==0.1f,"A deferred-destruction source cannot repair twice");
        matter=new Item{id=Registration.MatterId};smelter.condition=0.5f;
        check(!SmelterRepair.Execute(body,smelter,matter).Value<bool>("ok")&&matter.condition==1,"Half durability exactly must reject without consuming material");
        smelter.condition=0.2f;body.PickupAllowed=false;
        check(!SmelterRepair.Execute(body,smelter,matter).Value<bool>("ok")&&matter.condition==1,"Unreachable supplies cannot be consumed");body.PickupAllowed=true;
        Mp.IsRunning=true;Mp.IsServer=false;
        check(!SmelterRepair.Execute(body,smelter,matter).Value<bool>("ok")&&smelter.condition==0.2f,"A remote client must not perform a local repair");
        Mp.IsServer=true;Mp.CoreReady=true;OfflineReachCheck.Allowed=true;
        check(SmelterRepair.Execute(body,smelter,matter).Value<bool>("ok")&&Math.Abs(smelter.condition-0.7f)<0.00001f
            &&OfflineReachCheck.Radius==20&&!OfflineReachCheck.Obstruction,"Host repair reuses the native ground/container reach check defaults");
        Mp.IsRunning=Mp.IsServer=false;
        var binding=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        var can=typeof(SmelterRepair).GetMethod("CanCombine",binding);
        var combine=typeof(SmelterRepair).GetMethod("Combine",binding);
        var inventory=typeof(SmelterRepair).GetMethod("Inventory",binding);
        var button=new InvButton{Item=smelter};
        var hit=new UnityEngine.EventSystems.RaycastResult{gameObject=new UnityEngine.EventSystems.FakeHit{Button=button}};
        var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>{hit};
        foreach(float condition in new[]{0.5f,0.75f,1})
        {
            smelter.condition=condition;var source=new Item{id=Registration.MatterId};
            object[] query={smelter,source,false};
            check((bool)can.Invoke(null,query)&&!(bool)query[2],"Ineligible repair must return to native CanCombine without changing its result");
            check((bool)combine.Invoke(null,new object[]{body,smelter,source})&&source.condition==1,"Ineligible repair must return to native CombineItems without consuming material");
            var camera=new PlayerCamera{body=body,dragItem=source};object[] args={camera,hit,hits,false};
            check((bool)inventory.Invoke(null,args)&&!(bool)args[3],"The inventory drag hook must pass a half-full or fuller smelter back to native behavior");
        }
        smelter.condition=0.1f;var unrelated=new Item{id="titaniumsheet"};
        check((bool)combine.Invoke(null,new object[]{body,smelter,unrelated})&&unrelated.condition==1,"Unrelated dragged materials are never swallowed by repair");
        var accepted=new Item{id=Registration.MatterId};
        var acceptedCamera=new PlayerCamera{body=body,dragItem=accepted};object[] acceptedArgs={acceptedCamera,hit,hits,false};
        check(!(bool)inventory.Invoke(null,acceptedArgs)&&(bool)acceptedArgs[3]&&accepted.condition==0&&Math.Abs(smelter.condition-0.6f)<0.00001f,
            "Only the matching matter-to-worn-smelter drag is consumed by the new inventory handler");
        smelter.condition=0.1f;
        Mp.IsRunning=true;Mp.IsServer=false;
        var clientSource=new Item{id=Registration.MatterId};
        OfflineReachCheck.Items[smelter]=new OfflineItemSyncInfo{syncId=new OfflineItemSyncId{id=777}};
        OfflineReachCheck.Items[clientSource]=new OfflineItemSyncInfo{syncId=new OfflineItemSyncId{id=778}};
        int sends=0;Mp.Send=(channel,packet,reply)=>{sends++;return false;};
        SmelterRepair.Request(body,smelter,clientSource);SmelterRepair.Request(body,smelter,clientSource);
        check(sends==2,"Failed MP sends immediately release the repair request instead of latching the UI");
        Mp.Send=(channel,packet,reply)=>{sends++;return true;};UnityEngine.Time.unscaledTime=100;
        SmelterRepair.Request(body,smelter,clientSource);SmelterRepair.Request(body,smelter,clientSource);
        check(sends==3,"Only one repair request may be in flight for an item");
        UnityEngine.Time.unscaledTime=106;SmelterRepair.Request(body,smelter,clientSource);
        check(sends==4,"A missing MP response expires and permits retry without another background loop");
        Mp.Send=null;OfflineReachCheck.Items.Clear();UnityEngine.Time.unscaledTime=0;
        Mp.IsRunning=Mp.IsServer=false;OfflineReachCheck.Calls=0;
    }
}
