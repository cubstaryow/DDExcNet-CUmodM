using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Helpers;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class SupplyAccessClaim : MonoBehaviour { internal bool Busy, Consumed; }

    internal static class SupplyAccessCard
    {
        internal static Item Held(Body body)
        {
            if(body==null||!body.conscious||body.slots==null)return null;
            for(int i=0;i<body.slots.Length;i++)
            {
                if(!body.slots[i].isHand||!body.HoldingItem(i))continue;
                var item=body.GetItem(i);
                if(item!=null&&item.id==Registration.SupplyAccessCardId&&item.condition>0
                    &&item.GetComponent<SupplyAccessClaim>()?.Consumed!=true&&item.GetComponent<SupplyAccessClaim>()?.Busy!=true)return item;
            }
            return null;
        }
        internal static bool Active(PlayerCamera camera)
            =>camera!=null&&camera==PlayerCamera.main&&WorldGeneration.world!=null&&WorldGeneration.world.worldExists
                &&!WorldGeneration.world.generatingWorld&&Held(camera.body)!=null;
        internal static bool Holding(Body body,Item card,bool allowWrench=false)
        {
            if(body==null||body.slots==null||card==null||(card.id!=Registration.SupplyAccessCardId&&(!allowWrench||card.id!=Registration.WrenchId))||card.condition<=0
                ||card.GetComponent<SupplyAccessClaim>()?.Consumed==true||card.GetComponent<SupplyAccessClaim>()?.Busy==true)return false;
            for(int i=0;i<body.slots.Length;i++)
                if(body.slots[i].isHand&&body.HoldingItem(i)&&body.GetItem(i)==card)return true;
            return false;
        }
    }

    // Called by native UsableObject targeting (right-click), not by an independent input/scene scan.
    public sealed class RelicCoreSalvage : MonoBehaviour
    {
        private static readonly PendingActions Requests=new PendingActions();
        private static MethodInfo AnnounceSound;
        private static PropertyInfo SoundRecipients;
        public void OnUse()
        {
            var body=PlayerCamera.main!=null?PlayerCamera.main.body:null;
            var card=HeldTool(body);
            if(card==null){PlayerCamera.main?.DoAlert(Registration.Text("supplyAccessCardNeeded"));return;}
            var core=GetComponent<BuildingEntity>();
            if(!Mp.IsRunning||Mp.IsServer){Show(Execute(body,core,card));return;}
            Requests.Expire(Time.unscaledTime,out _);
            if(Requests.Count!=0||!LoongNovaPlugin.Service.Ready)return;
            int id=PodSalvage.Id(gameObject),cardId=NetworkAccess.Id(card);
            if(id==0||cardId==0)return;
            string request=Guid.NewGuid().ToString("N");var connection=NetworkAccess.Connection;
            Requests.Add(request,"relay",Time.unscaledTime);
            bool sent=Mp.RequestServer(WeaponService.Channel,new JObject
            { ["operation"]="relay-salvage",["request"]=request,["building"]=id,["card"]=cardId },reply=>
            {
                if(!Requests.Finish(request)||!ReferenceEquals(connection,NetworkAccess.Connection))return;
                Show(reply);
            });
            if(!sent)Requests.Finish(request);
        }
        private static void Show(JToken reply)=>PlayerCamera.main?.DoAlert(Registration.Text(reply?.Value<bool>("ok")==true?"relayClaimDone":"relayClaimFailed"));
        private static Item HeldTool(Body body)
        {
            var permission=SupplyAccessCard.Held(body);if(permission!=null)return permission;
            if(body==null||body.slots==null)return null;
            for(int i=0;i<body.slots.Length;i++)
            {
                if(!body.slots[i].isHand)continue;
                var tool=body.GetItem(i);
                if(tool!=null&&tool.id==Registration.WrenchId&&SupplyAccessCard.Holding(body,tool,true))return tool;
            }
            return null;
        }
        internal static JObject Execute(Body body,BuildingEntity core,Item card)
        {
            var world=WorldGeneration.world;
            if(Mp.IsRunning&&!Mp.IsServer||world==null||!world.worldExists||world.generatingWorld||body==null||!body.conscious
                ||!body.allowUseItem||!SupplyAccessCard.Holding(body,card,true)||HeldTool(body)!=card||core==null||core.id!=RelicPlan.BeaconId||core.health<=0
                ||!RelicBeacon.IsWorldInstance(core,world)||Vector2.Distance(body.transform.position,core.transform.position)>=10)
                return new JObject { ["ok"]=false };
            var claim=PodSalvage.Begin(core.gameObject);if(claim==null)return new JObject { ["ok"]=false };
            bool permission=card.id==Registration.SupplyAccessCardId;
            Vector2 rewardPosition=core.transform.position;
            List<Item> rewards=null;bool committed=false;SupplyAccessClaim cardClaim=null;
            try
            {
                cardClaim=card.GetComponent<SupplyAccessClaim>()??card.gameObject.AddComponent<SupplyAccessClaim>();
                cardClaim.Busy=true;
                bool prepared=RelayMaterialRules.Prepare(()=>UnityEngine.Random.value,id=>
                {
                    var made=CustomInstantiate.InstantiateReturn(id,rewardPosition,Quaternion.identity,1);
                    var item=made!=null?made.GetComponent<Item>():null;
                    if(item==null&&made!=null)Destroy(made);
                    return item;
                },Rollback,out rewards,permission);
                if(!prepared)return new JObject { ["ok"]=false };
                foreach(var item in rewards)if(item!=null&&item.GetComponent<FreshItemDrop>()==null)item.gameObject.AddComponent<FreshItemDrop>();
                if(!PodSalvage.Consume(core.gameObject,claim))return new JObject { ["ok"]=false };
                committed=true;
                if(permission)
                {
                    cardClaim.Consumed=true; // Prevent reuse during Unity's deferred destruction in this frame.
                    Destroy(card.gameObject);
                    PlayPermissionSound(rewardPosition);
                }
                return new JObject { ["ok"]=true };
            }
            catch(Exception error)
            {
                LoongNovaPlugin.Log.Warn("Relay core salvage: "+error.GetBaseException().Message);
                return new JObject { ["ok"]=committed };
            }
            finally
            {
                if(!committed&&rewards!=null)foreach(var item in rewards)Rollback(item);
                if(cardClaim!=null)cardClaim.Busy=false;
                if(claim!=null)claim.Busy=false;
            }
        }
        private static void PlayPermissionSound(Vector2 position)
        {
            // Same positional cue as the native blood-verification terminal. The native
            // announcement excludes the host, so play locally once and announce once.
            try { Sound.Play("beep",position); }
            catch(Exception error) { LoongNovaPlugin.Log.Warn("Relay terminal sound: "+error.GetBaseException().Message); }
            if(!Mp.IsRunning||!Mp.IsServer)return;
            try
            {
                if(AnnounceSound==null||SoundRecipients==null)
                {
                    var server=Reflect.Type("Together.ServerMain");
                    AnnounceSound=Reflect.Method(server,"Server_AnnounceSound",3);
                    SoundRecipients=Reflect.Prop(server,"AllClientIdsExceptHost");
                }
                var recipients=SoundRecipients?.GetValue(null,null);
                if(AnnounceSound==null||recipients==null)
                {
                    LoongNovaPlugin.Log.Warn("Relay terminal sound: native MP sound bridge unavailable.");
                    return;
                }
                AnnounceSound.Invoke(null,new object[] { position,"beep",recipients });
            }
            catch(Exception error) { LoongNovaPlugin.Log.Warn("Relay terminal sound sync: "+error.GetBaseException().Message); }
        }
        private static void Rollback(Item item) { if(item!=null)Destroy(item.gameObject); }
    }
}
