using System;
using CUCoreLib.Helpers;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DDEN.LoongNova
{
    public sealed class NutritionConverter : MonoBehaviour
    {
        internal readonly NutritionState State = new NutritionState();
        private readonly PendingActions _pending = new PendingActions();
        internal Item Item;
        internal bool Known;
        private float _nextRead, _nextAction, _nextBackgroundRead;
        private object _connection;
        internal static NutritionConverter For(Item item) => item.GetComponent<NutritionConverter>() ?? item.gameObject.AddComponent<NutritionConverter>();
        private void Awake() { Item=GetComponent<Item>(); Known=!Mp.IsRunning||Mp.IsServer; Refresh(); }
        private void Start() => Refresh();
        internal void Refresh() { if(Item!=null) Item.condition=State.Amount/NutritionState.Capacity; }
        internal static void Use(Body body,Item item) { if(item?.id==Registration.NutritionId && (!Mp.IsRunning || Mp.IsServer)) For(item).Request("eat",body); }
        internal void Request(string operation, Body body, Item material = null)
        {
            if (Item == null || Item.id != Registration.NutritionId || body == null || _pending.Count > 0
                || Time.unscaledTime < _nextAction) return;
            if (operation == "read" && Mp.IsRunning && !Mp.IsServer && !NetworkReadBudget.TryAcquire(Time.unscaledTime, NetworkAccess.Connection)) return;
            _nextRead = Time.unscaledTime + (Known ? 60 : 2); _nextAction = Time.unscaledTime + 0.15f;
            if (!Mp.IsRunning || Mp.IsServer)
            {
                try { ApplyReply(Execute(operation, material, body)); }
                catch (Exception error) { LoongNovaPlugin.Log.Warn("Nutrition converter: " + error.GetBaseException().Message); }
                return;
            }
            if (!Mp.CoreReady || !LoongNovaPlugin.Service.Ready || NetworkAccess.Id(Item) == 0) return;
            string request = Guid.NewGuid().ToString("N");
            var connection = NetworkAccess.Connection;
            var packet = new JObject { ["request"] = request, ["operation"] = operation, ["gun"] = NetworkAccess.Id(Item),
                ["cell"] = material != null ? NetworkAccess.Id(material) : 0 };
            if (operation == "read") packet["knownRevision"] = Known ? State.Revision : -1;
            _pending.Add(request, operation, Time.unscaledTime);
            bool sent = Mp.RequestServer(WeaponService.Channel, packet, reply =>
            {
                if (this == null || !_pending.Finish(request) || !ReferenceEquals(connection, NetworkAccess.Connection)) return;
                try { if (reply?.Value<string>("request") == request && Mp.IsRunning && !Mp.IsServer) ApplyReply(reply); }
                catch (Exception error) { LoongNovaPlugin.Log.Warn("Nutrition converter response: " + error.GetBaseException().Message); }
            });
            if (!sent) _pending.Finish(request);
        }
        private void Update()
        {
            object connection = NetworkAccess.Connection;
            if (!ReferenceEquals(connection, _connection)) { _connection = connection; _pending.Clear(); Known = !Mp.IsRunning || Mp.IsServer; _nextRead = _nextBackgroundRead = 0; }
            if (_pending.Expire(Time.unscaledTime, out _)) _nextRead = Time.unscaledTime + 1;
            if (!Mp.IsRunning || Mp.IsServer || Time.unscaledTime < _nextRead || Time.unscaledTime < _nextBackgroundRead) return;
            _nextBackgroundRead = Time.unscaledTime + (Known ? 60 : 2);
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (body != null && NetworkAccess.Carries(body, Item)) Request("read", body);
        }
        private void OnDisable() { _pending.Clear(); }
        private JObject Reply(bool ok) => new JObject { ["ok"] = ok, ["state"] = State.Capture() };
        private void ApplyReply(JToken reply) { if (reply?["state"] != null) ApplyState(reply["state"]); }
        internal void ApplyState(JToken payload)
        {
            if ((payload?.Value<long?>("revision") ?? -1) < State.Revision) return;
            if (State.Restore(payload)) { Known = true; _nextRead = Time.unscaledTime + (Known ? 60 : 2); Refresh(); }
        }
        internal JObject Execute(string operation, Item material, Body body)
        {
            if(Mp.IsRunning && (!Mp.IsServer || !LoongNovaPlugin.Service.Ready) || body==null || !body.alive || !body.conscious
                || !NetworkAccess.CanAccess(body,Item)) return Reply(false);
            if(operation=="read")return Reply(true);
            if(operation=="load")
            {
                if(material==Item || !NetworkAccess.CanAccess(body,material) || !SolidFoodNutrition.TryValue(material,out float value)
                    || !State.Add(value))return Reply(false);
                material.condition=0; // Destroy is deferred; prevent a second conversion in this frame.
                UnityEngine.Object.Destroy(material.gameObject);
            }
            else if(operation=="eat")
            {
                float dose=State.Consume();if(dose<=0)return Reply(false);
                // Direct safe nourishment: native Eat/Drink add species, injury and overfeeding side effects.
                body.hunger=Mathf.Min(Mathf.Max(125,body.hunger),body.hunger+dose);
                body.thirst=Mathf.Min(Mathf.Max(100,body.thirst),body.thirst+dose*0.2f);
                if(body.hunger>100) body.GetStatus<NutritionSatisfied>().Remaining=30;
                Sound.Play("eatFlesh",body.transform.position);
                MedicalEffects.PushHealth(body);
            }
            else return Reply(false);
            Known=true;Refresh();
            if(operation=="load" && Item.TryGetParentContainer(out var container)
                && (container.AboveHoldingWeight() || Item.totalWeight>container.maxWeightPerItem)) container.UnloadItem(Item);
            Publish();return Reply(true);
        }
        private void Publish()
        {
            if(Mp.IsRunning && Mp.IsServer && Mp.CoreReady)
                Mp.Broadcast(WeaponService.VisualChannel,new JObject{["nutrition"]=NetworkAccess.Id(Item),["state"]=State.Capture()});
        }
        internal static void Receive(JToken packet)
        {
            if(!Mp.IsRunning || Mp.IsServer)return;
            var item=NetworkAccess.Item(packet.Value<int>("nutrition"));
            if(item?.id==Registration.NutritionId)For(item).ApplyState(packet["state"]);
        }
    }
}
