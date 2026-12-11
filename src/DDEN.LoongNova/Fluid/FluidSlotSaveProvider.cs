using CUCoreLib.Saving;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 选中槽的存档。走 LoongNova 自己的物品 provider，而不是 <c>ItemRegistry.SetCustomData</c>：
    /// 后者每次写入都会 <c>QueueHostSnapshotBroadcast()</c>，主机因此周期性重发**全量物品定义快照**
    /// （含图标 sprite 编码）——联机时切槽/倒空会把它变成周期性大包，是“动态储罐 MP 巨量卡顿”的来源。
    /// </summary>
    internal sealed class FluidSlotSaveProvider : IItemSaveProvider
    {
        public int GetVersion() => 1;

        public JToken Capture(Item item, string itemKey)
        {
            if (!FluidSlots.IsCarrier(item)) return null;
            string liquidId = FluidSlots.Peek(item);
            return string.IsNullOrEmpty(liquidId) ? null : new JObject { ["slot"] = liquidId };
        }

        public void Restore(Item item, string itemKey, JToken payload, int version, SaveRestoreContext context)
        {
            if (version != 1 || !FluidSlots.IsCarrier(item)) return;
            string liquidId = payload?.Value<string>("slot");
            if (!string.IsNullOrEmpty(liquidId)) FluidSlots.SetCache(item, liquidId);
        }
    }
}
