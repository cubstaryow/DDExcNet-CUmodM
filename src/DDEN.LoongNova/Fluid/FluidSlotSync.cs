using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 客机改槽后把选中的液体告诉主机。
    /// Together 的倒液是「客机发 ml、主机用自己的物品副本结算」，
    /// 主机不知道选中的是哪一槽就会退回按比例倒，所以这里补一条主机权威的选槽同步。
    /// </summary>
    internal static class FluidSlotSync
    {
        private static bool _registered;
        private static float _retryAt;
        private static float _nextPush;
        private static Item _pendingItem;
        private static string _pendingLiquid;
        private static bool _hasPending;

        internal static void Tick()
        {
            Flush();
            if (_registered || !Mp.CoreReady || !Mp.IsServer || Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 2f;
            if (Mp.RegisterServerHandler(FluidCatalog.Channel, Receive)) _registered = true;
        }

        internal static void Push(Item item)
        {
            if (!Mp.IsRunning || Mp.IsServer || !FluidSlots.IsCarrier(item)) return;
            _pendingItem = item;
            _pendingLiquid = FluidSlots.Selected(item) ?? string.Empty;
            _hasPending = true;
            Flush();
        }

        /// <summary>节流只压发送频率，不丢最后一次选择：被压下的请求留到下一帧 Tick 补发。</summary>
        private static void Flush()
        {
            if (!_hasPending || !Mp.IsRunning || Mp.IsServer || Time.unscaledTime < _nextPush) return;
            int id = NetworkAccess.Id(_pendingItem);
            if (id <= 0) { _hasPending = false; return; }
            _nextPush = Time.unscaledTime + 0.15f;
            _hasPending = false;
            Mp.SendToServer(FluidCatalog.Channel, new JObject
            {
                ["item"] = id,
                ["liquid"] = _pendingLiquid
            });
        }

        private static JToken Receive(JToken packet)
        {
            if (!Mp.IsRunning || !Mp.IsServer) return new JObject { ["ok"] = false };
            var item = NetworkAccess.Item(packet?.Value<int>("item") ?? 0);
            if (!FluidSlots.IsCarrier(item)) return new JObject { ["ok"] = false };
            FluidSlots.Select(item, packet.Value<string>("liquid"));
            return new JObject { ["ok"] = true };
        }
    }
}
