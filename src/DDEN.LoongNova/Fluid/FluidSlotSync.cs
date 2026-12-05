using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 客机改槽后把选中的液体告诉主机。
    /// Together 的倒液/倒空/注射是「客机发量、主机用自己的物品副本结算」，
    /// 主机不知道选中的是哪一槽就会扣错槽，所以这里补一条主机权威的选槽同步。
    /// 发送策略：**滚动切槽这类短时连续变化不发**，等选择稳定 <see cref="SettleSeconds"/> 秒后才发最终值。
    /// </summary>
    internal static class FluidSlotSync
    {
        private const float SettleSeconds = 0.35f;
        private const float UrgentSeconds = 0.2f;

        private static bool _registered;
        private static float _retryAt;

        private static Item _pendingItem;
        private static string _pendingLiquid;
        private static bool _dirty;
        private static bool _urgent;
        private static float _dirtyAt;

        internal static void Tick()
        {
            Flush();
            if (_registered || !Mp.CoreReady || !Mp.IsServer || Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 2f;
            if (Mp.RegisterServerHandler(FluidCatalog.Channel, Receive)) _registered = true;
        }

        /// <summary>登记一次选择变化。只记最后一次，等稳定后统一发送（滚轮连滚不会逐格发包）。</summary>
        internal static void MarkDirty(Item item, bool urgent = false)
        {
            if (!Mp.IsRunning || Mp.IsServer || !FluidSlots.IsCarrier(item)) return;
            string value = FluidSlots.Selected(item) ?? string.Empty;
            // 值没变就什么都不做：既不放包，也不重置计时（持续倒空时不会永远等不到“稳定”）。
            if (ReferenceEquals(_pendingItem, item) && _pendingLiquid == value)
            {
                _urgent |= urgent;
                return;
            }
            _pendingItem = item;
            _pendingLiquid = value;
            _dirty = true;
            _urgent = urgent;
            _dirtyAt = Time.unscaledTime;
        }

        /// <summary>无视 settle 立即发送（用于倒空开始的第一次同步，让主机尽快对齐“当前倒的是哪一槽”）。</summary>
        internal static void FlushNow()
        {
            if (!_dirty) return;
            Send();
        }

        private static void Flush()
        {
            if (!_dirty || !Mp.IsRunning || Mp.IsServer) return;
            float settle = _urgent ? UrgentSeconds : SettleSeconds;
            if (Time.unscaledTime - _dirtyAt < settle) return;
            Send();
        }

        private static void Send()
        {
            if (!Mp.IsRunning || Mp.IsServer) { _dirty = false; return; }
            _dirty = false;
            int id = NetworkAccess.Id(_pendingItem);
            if (id <= 0) return;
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
