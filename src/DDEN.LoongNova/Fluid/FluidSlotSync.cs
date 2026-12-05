using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>选槽去抖与确认重试；倒空请求单独携带液体 ID，不依赖选槽包的到达顺序。</summary>
    internal static class FluidSlotSync
    {
        private const float SettleSeconds = 0.35f;
        private static Delegate _handler;
        private static float _retryAt;
        private static object _connection;
        private static readonly Dictionary<Item, Pending> Selections = new Dictionary<Item, Pending>();

        private sealed class Pending
        {
            internal string Liquid;
            internal float SendAt;
            internal int Attempts;
        }

        internal static void Tick()
        {
            CheckConnection();
            Flush(false);
            FluidDrainSync.Tick();
            if (_handler != null || !Mp.CoreReady || !Mp.IsServer || Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 2f;
            try
            {
                var bridge = Reflect.Type("CUCoreLib.Networking.MultiplayerBridge");
                foreach (var method in bridge.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    var parameters = method.GetParameters();
                    if (method.Name != "RegisterServerHandler" || parameters.Length != 2 || parameters[0].ParameterType != typeof(string)) continue;
                    var signature = parameters[1].ParameterType.GetMethod("Invoke");
                    var arguments = signature?.GetParameters();
                    if (arguments == null || arguments.Length != 2 || arguments[0].ParameterType != typeof(uint)
                        || arguments[1].ParameterType != typeof(JToken) || signature.ReturnType != typeof(JToken)) continue;
                    var receiver = Delegate.CreateDelegate(parameters[1].ParameterType,
                        typeof(FluidSlotSync).GetMethod(nameof(Receive), BindingFlags.NonPublic | BindingFlags.Static));
                    method.Invoke(null, new object[] { FluidCatalog.Channel, receiver });
                    _handler = receiver;
                    return;
                }
                LoongNovaPlugin.Log.Warn("Fluid slot sync: sender-aware bridge unavailable.");
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Fluid slot sync bridge: " + error.GetBaseException().Message); }
        }

        private static void CheckConnection()
        {
            object connection = NetworkAccess.Connection;
            if (ReferenceEquals(_connection, connection)) return;
            _connection = connection;
            Selections.Clear();
        }

        internal static void MarkDirty(Item item, bool urgent = false)
        {
            CheckConnection();
            if (!Mp.IsRunning || Mp.IsServer || !FluidSlots.IsCarrier(item)) return;
            string liquid = FluidSlots.Selected(item) ?? string.Empty;
            if (Selections.TryGetValue(item, out var pending) && pending.Liquid == liquid) return;
            Selections[item] = new Pending { Liquid = liquid, SendAt = Time.unscaledTime + (urgent ? 0f : SettleSeconds) };
        }

        internal static void FlushNow() => Flush(true);

        private static void Flush(bool immediate)
        {
            if (!Mp.IsRunning || Mp.IsServer || !Mp.CoreReady || Selections.Count == 0) return;
            // A bridge response can remove a selection synchronously on a local transport.
            foreach (var pair in new List<KeyValuePair<Item, Pending>>(Selections))
            {
                Item item = pair.Key;
                Pending pending = pair.Value;
                if (item == null) { Selections.Remove(item); continue; }
                if (!immediate && Time.unscaledTime < pending.SendAt) continue;
                pending.SendAt = Time.unscaledTime + 1f;
                pending.Attempts++;
                int id = NetworkAccess.Id(item);
                if (id <= 0) continue;
                bool sent = Mp.RequestServer(FluidCatalog.Channel, new JObject { ["item"] = id, ["liquid"] = pending.Liquid }, reply =>
                {
                    if (!Selections.TryGetValue(item, out var current) || !ReferenceEquals(current, pending)) return;
                    if (reply?["ok"]?.Type == JTokenType.Boolean && reply.Value<bool>("ok")) { Selections.Remove(item); return; }
                    if (pending.Attempts < 10) return;
                    Selections.Remove(item);
                    LoongNovaPlugin.Log.Warn("Fluid slot selection abandoned after 10 rejected or unanswered attempts.");
                });
                if (!sent) LoongNovaPlugin.Log.Warn("Fluid slot selection send failed; waiting to retry.");
            }
        }

        private static JToken Receive(uint sender, JToken packet)
        {
            if (!Mp.IsRunning || !Mp.IsServer) return Reject("not-server");
            if (!(packet is JObject data)) return Reject("invalid-packet");
            if (data.Value<string>("operation") == "drain") return FluidDrainSync.Receive(sender, data);
            if (data["item"]?.Type != JTokenType.Integer || data["liquid"]?.Type != JTokenType.String) return Reject("invalid-selection");
            long id = data.Value<long>("item");
            if (id <= 0 || id > ushort.MaxValue) return Reject("invalid-item");
            var body = NetworkAccess.Body(sender);
            var item = NetworkAccess.Item((int)id);
            if (!FluidSlots.IsCarrier(item) || !NetworkAccess.CanAccess(body, item)) return Reject("item-not-accessible");
            string liquid = data.Value<string>("liquid");
            if (liquid.Length > 128 || (liquid.Length > 0 && !FluidSlots.Container(item).HasLiquid(liquid))) return Reject("liquid-not-present");
            FluidSlots.SetCache(item, liquid);
            return new JObject { ["ok"] = true };
        }

        /// <summary>正常游玩中「液体还没同步到主机」也会走到这里，所以只记详细日志，不刷警告。</summary>
        internal static JObject Reject(string reason)
        {
            LoongNovaPlugin.Log.Debug("Fluid sync rejected: " + reason);
            return new JObject { ["ok"] = false, ["error"] = reason };
        }
    }
}
