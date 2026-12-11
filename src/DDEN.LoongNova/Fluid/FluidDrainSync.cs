using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DDEN.LoongNova
{
    /// <summary>记录实际预测扣量，按液体合并；主机只结算一次，原生总量包对储罐无效。</summary>
    internal static class FluidDrainSync
    {
        internal const string ReceiverType = "Together.PlayerCamera_HandleWhileDragging_MultiplayerPatch";
        internal const string ReceiverMethod = "Server_DrainWaterContainer";

        private sealed class Work
        {
            internal Item Item;
            internal string Liquid;
            internal float Amount;
        }

        private sealed class Peer
        {
            internal readonly Dictionary<string, JObject> Replies = new Dictionary<string, JObject>();
            internal readonly Queue<string> Order = new Queue<string>();
        }

        private static readonly List<Work> Queue = new List<Work>();
        private static readonly Dictionary<uint, Peer> Peers = new Dictionary<uint, Peer>();
        private static object _connection;
        private static Work _active;
        private static JObject _packet;
        private static float _sendAt, _startedAt;
        private static int _dragDepth, _nativeDepth;
        private static bool _installed, _warned;
        private static Harmony _harmony;
        private static float _installRetryAt;
        private static int _installAttempts;
        internal static bool NativeDrain => _nativeDepth > 0;
        internal static bool LocalDrain => _dragDepth > 0;
        internal static bool CanPredict => _installed && Mp.CoreReady && Queue.Count < 32
            && (_active == null || Time.unscaledTime - _startedAt < 5f);

        internal static void Install(Harmony harmony)
        {
            _harmony = harmony;
            TryInstall();
        }

        /// <summary>插件加载顺序不保证 Together 已就绪，所以这里按间隔重试，直到挂上或确认无法挂上。</summary>
        private static bool TryInstall()
        {
            if (_installed || _harmony == null || Time.unscaledTime < _installRetryAt) return _installed;
            _installRetryAt = Time.unscaledTime + 2f;
            _installAttempts++;
            var target = Reflect.Type(ReceiverType)?.GetMethod(ReceiverMethod, BindingFlags.Static | BindingFlags.NonPublic);
            if (target == null)
            {
                if (_installAttempts == 15) LoongNovaPlugin.Log.Warn("Fluid drain: native receiver unavailable; multiplayer tank draining disabled.");
                return false;
            }
            try
            {
                _harmony.Patch(target, prefix: new HarmonyMethod(typeof(FluidDrainSync), nameof(BeginNative)),
                    finalizer: new HarmonyMethod(typeof(FluidDrainSync), nameof(EndNative)));
                _installed = true;
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Fluid drain patch failed: " + error.GetBaseException().Message); }
            return _installed;
        }

        private static void BeginNative() => _nativeDepth++;
        private static void EndNative() => _nativeDepth--;

        private static void CheckConnection()
        {
            object connection = NetworkAccess.Connection;
            if (ReferenceEquals(connection, _connection)) return;
            _connection = connection;
            Queue.Clear();
            Peers.Clear();
            _active = null;
            _packet = null;
            _sendAt = 0f;
        }

        internal static void Record(Item item, string liquid, float amount)
        {
            CheckConnection();
            if (amount <= 0f || string.IsNullOrEmpty(liquid)) return;
            foreach (var work in Queue)
                if (ReferenceEquals(work.Item, item) && work.Liquid == liquid) { work.Amount += amount; return; }
            Queue.Add(new Work { Item = item, Liquid = liquid, Amount = amount });
        }

        internal static void Tick()
        {
            TryInstall();
            CheckConnection();
            if (!Mp.IsRunning || Mp.IsServer || !Mp.CoreReady || Time.unscaledTime < _sendAt) return;
            if (_active == null)
            {
                if (Queue.Count == 0) return;
                var work = Queue[0];
                if (work.Item == null) { Queue.RemoveAt(0); LoongNovaPlugin.Log.Warn("Fluid drain cancelled: item destroyed."); return; }
                int id = NetworkAccess.Id(work.Item);
                if (id <= 0) { _sendAt = Time.unscaledTime + 0.2f; return; }
                float amount = Mathf.Min(work.Amount, FluidCatalog.Capacity);
                _active = new Work { Item = work.Item, Liquid = work.Liquid, Amount = amount };
                work.Amount -= amount;
                if (work.Amount <= 0f) Queue.RemoveAt(0);
                _packet = new JObject { ["operation"] = "drain", ["request"] = Guid.NewGuid().ToString("N"),
                    ["item"] = id, ["liquid"] = _active.Liquid, ["amount"] = amount };
                _startedAt = Time.unscaledTime;
                _warned = false;
            }
            if (!_warned && Time.unscaledTime - _startedAt >= 5f)
            {
                _warned = true;
                LoongNovaPlugin.Log.Warn("Fluid drain awaiting host; further prediction paused.");
            }
            Work active = _active;
            _sendAt = Time.unscaledTime + 1f;
            bool sent = Mp.RequestServer(FluidCatalog.Channel, _packet, reply =>
            {
                if (!ReferenceEquals(active, _active)) return;
                if (reply?["ok"]?.Type != JTokenType.Boolean) return;
                if (!reply.Value<bool>("ok"))
                {
                    Queue.RemoveAll(work => ReferenceEquals(work.Item, active.Item));
                    LoongNovaPlugin.Log.Warn("Fluid drain rejected: " + reply.Value<string>("error"));
                }
                _active = null;
                _packet = null;
                _sendAt = Time.unscaledTime + 0.2f;
            });
            if (!sent) LoongNovaPlugin.Log.Warn("Fluid drain send failed; retaining request for retry.");
        }

        internal static JToken Receive(uint sender, JObject data)
        {
            CheckConnection();
            string request = data.Value<string>("request");
            if (!_installed || !Guid.TryParseExact(request, "N", out _)) return FluidSlotSync.Reject("invalid-drain-request");
            if (!Peers.TryGetValue(sender, out var peer))
            {
                peer = new Peer();
                Peers.Add(sender, peer);
            }
            if (peer.Replies.TryGetValue(request, out var prior)) return prior;
            JObject reply = Apply(sender, data);
            peer.Replies.Add(request, reply);
            peer.Order.Enqueue(request);
            while (peer.Order.Count > 128) peer.Replies.Remove(peer.Order.Dequeue());
            return reply;
        }

        private static JObject Apply(uint sender, JObject data)
        {
            if (data["item"]?.Type != JTokenType.Integer || data["liquid"]?.Type != JTokenType.String
                || (data["amount"]?.Type != JTokenType.Float && data["amount"]?.Type != JTokenType.Integer))
                return FluidSlotSync.Reject("invalid-drain-payload");
            long id = data.Value<long>("item");
            float amount = data.Value<float>("amount");
            string liquid = data.Value<string>("liquid");
            if (id <= 0 || id > ushort.MaxValue || string.IsNullOrEmpty(liquid) || liquid.Length > 128
                || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f || amount > FluidCatalog.Capacity)
                return FluidSlotSync.Reject("invalid-drain-amount-or-item");
            Item item = NetworkAccess.Item((int)id);
            if (!FluidSlots.IsCarrier(item) || !NetworkAccess.CanAccess(NetworkAccess.Body(sender), item))
                return FluidSlotSync.Reject("item-not-accessible");
            var container = FluidSlots.Container(item);
            container.Drain(container.CalculateDrainSingleLiquid(liquid, amount));
            // Native sync publishes condition/stack changes; do not change the independently selected slot.
            try { NetworkAccess.PublishItem(item); }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Fluid drain state publication failed: " + error.GetBaseException().Message); }
            return new JObject { ["ok"] = true };
        }

        [HarmonyPatch(typeof(PlayerCamera), "HandleWhileDragging")]
        internal static class DragScope
        {
            [HarmonyPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix(PlayerCamera __instance, List<RaycastResult> uiCasts, out bool __state)
            {
                __state = Mp.IsRunning && !Mp.IsServer && __instance == PlayerCamera.main
                    && FluidSlots.IsCarrier(__instance.dragItem)
                    && uiCasts != null && uiCasts.Exists(cast => cast.gameObject == __instance.liquidDrainObject);
                if (__state) _dragDepth++;
            }

            [HarmonyFinalizer]
            private static void Finalizer(bool __state) { if (__state) _dragDepth--; }
        }

        [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.Drain))]
        internal static class TrackDrain
        {
            [HarmonyPrefix]
            private static void Prefix(WaterContainerItem __instance, out KeyValuePair<string, float> __state)
            {
                __state = default;
                Item item = FluidSlots.Carrier(__instance);
                if (!LocalDrain || !FluidSlots.IsCarrier(item)) return;
                string liquid = FluidSlots.Selected(item);
                if (!string.IsNullOrEmpty(liquid)) __state = new KeyValuePair<string, float>(liquid, __instance.AmountOf(liquid));
            }

            [HarmonyPostfix]
            private static void Postfix(WaterContainerItem __instance, KeyValuePair<string, float> __state)
            {
                if (__state.Key != null) Record(FluidSlots.Carrier(__instance), __state.Key, __state.Value - __instance.AmountOf(__state.Key));
            }
        }
    }
}
