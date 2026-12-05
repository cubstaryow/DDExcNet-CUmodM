using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CUCoreLib.Registries;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 多槽容器的槽位状态。
    /// 槽 = 容器当前存在的 <see cref="LiquidStack"/>（原版即按液体 id 分条存放）；
    /// 选中项是一条液体 id，写进 CCL 物品自定义数据随存档保留，读档后回到同一槽。
    /// </summary>
    internal static class FluidSlots
    {
        private static readonly ConditionalWeakTable<Item, Selection> Selections = new ConditionalWeakTable<Item, Selection>();

        private sealed class Selection
        {
            internal string LiquidId;
        }

        internal static WaterContainerItem Container(Item item) => item == null ? null : item.GetComponent<WaterContainerItem>();

        internal static Item Carrier(WaterContainerItem container) => container == null ? null : container.GetComponent<Item>();

        internal static bool IsCarrier(Item item) => item != null && FluidCatalog.IsCarrier(item) && Container(item) != null;

        internal static bool HasSlots(Item item)
        {
            var stacks = Container(item)?.stack;
            return stacks != null && stacks.Count > 0;
        }

        /// <summary>
        /// 严格读当前选中的液体：只在它确实还在罐里时返回，**不做任何自动续槽**。
        /// 选中槽被倒空/合成消耗后保持“未选”，由玩家手动滚轮切换；
        /// 只有“拿起物品”那一下会由拖动入口调用 <see cref="EnsureSelection"/> 落到第一个槽。
        /// </summary>
        internal static string Selected(Item item)
        {
            if (!IsCarrier(item)) return null;
            var container = Container(item);
            if (container.stack == null || container.stack.Count == 0) return null;
            string wanted = null;
            if (Selections.TryGetValue(item, out var selection)) wanted = selection.LiquidId;
            else if (ItemRegistry.TryGetCustomData(item, FluidCatalog.SlotKey, out string saved) && !string.IsNullOrEmpty(saved))
            {
                wanted = saved;   // 读档后首次访问：把存档里的选择回填进运行期缓存
                Selections.Remove(item);
                Selections.Add(item, new Selection { LiquidId = saved });
            }
            if (string.IsNullOrEmpty(wanted)) return null;
            foreach (var stack in container.stack)
                if (stack != null && stack.liquidId == wanted) return wanted;
            return null;
        }

        /// <summary>
        /// 只在“拿起物品”时调用：选中槽为空或已失效时落到第一个仍有液体的槽；有效则保持玩家原来的选择。
        /// 其余任何动作都不再自动续槽。
        /// </summary>
        internal static string EnsureSelection(Item item)
        {
            string selected = Selected(item);
            if (!string.IsNullOrEmpty(selected)) return selected;
            if (!IsCarrier(item)) return null;
            var container = Container(item);
            if (container.stack == null) return null;
            foreach (var stack in container.stack)
            {
                if (stack == null || string.IsNullOrEmpty(stack.liquidId)) continue;
                Select(item, stack.liquidId);
                return stack.liquidId;
            }
            return null;
        }

        internal static void Select(Item item, string liquidId)
        {
            if (item == null) return;
            Selections.Remove(item);
            if (!string.IsNullOrEmpty(liquidId)) Selections.Add(item, new Selection { LiquidId = liquidId });
            // 运行期缓存之外再落一份到物品自定义数据：读档后槽位选择仍在。
            ItemRegistry.SetCustomData(item, FluidCatalog.SlotKey, liquidId ?? string.Empty);
            // 客机侧：登记给主机。短时连续变化（滚轮连滚）不立刻发，稳定后才发最终值。
            FluidSlotSync.MarkDirty(item);
        }

        /// <summary>按 order 在现有液体之间循环（+1 或 -1），返回新选中的液体 id。</summary>
        internal static string Cycle(Item item, int order)
        {
            if (!IsCarrier(item)) return null;
            var stacks = Container(item).stack;
            if (stacks == null || stacks.Count == 0) { Select(item, null); return null; }
            string current = Selected(item);
            int index = -1;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i] != null && stacks[i].liquidId == current) { index = i; break; }
            if (index < 0) index = order >= 0 ? -1 : 0;
            int next = index + order;
            if (next < 0) next += stacks.Count;
            if (next >= stacks.Count) next -= stacks.Count;
            string picked = stacks[next]?.liquidId;
            Select(item, picked);
            return picked;
        }

        internal static string LiquidName(string liquidId)
        {
            if (string.IsNullOrEmpty(liquidId)) return string.Empty;
            if (Liquids.Registry != null && Liquids.Registry.TryGetValue(liquidId, out var liquid) && liquid != null)
            {
                string key = liquid.localeFromItem ? liquidId : liquid.localeName;
                if (!string.IsNullOrEmpty(key))
                {
                    string text = Locale.GetOther(key);
                    if (!string.IsNullOrEmpty(text) && text != key) return text;
                }
            }
            return liquidId;
        }

        /// <summary>拖动中的提示文本：「2/5 生化流体 · 120mL」。</summary>
        internal static string Describe(Item item)
        {
            if (!IsCarrier(item)) return null;
            var container = Container(item);
            string selected = Selected(item);
            if (string.IsNullOrEmpty(selected))
                return container.stack == null || container.stack.Count == 0
                    ? string.Format(Registration.Text("fluidSlotsEmpty"), Mathf.RoundToInt(container.CurrentTotal))
                    : string.Format(Registration.Text("fluidSlotsUnselected"), Mathf.RoundToInt(container.CurrentTotal));
            int index = 0;
            foreach (var stack in container.stack)
            {
                index++;
                if (stack != null && stack.liquidId == selected)
                    return string.Format(Registration.Text("fluidSlots"), index, container.stack.Count, FluidCatalog.MaxSlots,
                        LiquidName(selected), Mathf.RoundToInt(stack.amount), Mathf.RoundToInt(container.CurrentTotal),
                        Mathf.RoundToInt(container.Capacity));
            }
            return null;
        }

        /// <summary>
        /// 倒空时的扣减分配：**优先从选中槽扣**，选中槽不够时把余量按比例分摊到其它槽。
        /// 客机每帧预算很小（≈0.2×dt×容量），通常只走第一段＝纯按槽位扣；
        /// 主机处理 Together 的“累计差值”时才会用到余量分摊，保证总量守恒、不会回弹。
        /// </summary>
        internal static List<float> CalculateDrainSelectedFirst(WaterContainerItem container, string liquidId, float budget)
        {
            var result = new List<float>(new float[container.stack.Count]);
            if (container.stack.Count == 0 || budget <= 0f) return result;
            int index = -1;
            for (int i = 0; i < container.stack.Count; i++)
                if (container.stack[i] != null && container.stack[i].liquidId == liquidId) { index = i; break; }
            if (index < 0) return result;
            float slot = container.stack[index].amount;
            float fromSlot = Mathf.Min(slot, budget);
            result[index] = fromSlot;
            float left = budget - fromSlot;
            if (left <= 0.0001f) return result;
            float otherTotal = container.CurrentTotal - slot;
            if (otherTotal <= 0.0001f) return result;
            float take = Mathf.Min(left, otherTotal);
            for (int i = 0; i < container.stack.Count; i++)
            {
                if (i == index) continue;
                var other = container.stack[i];
                if (other == null) continue;
                result[i] = other.amount * (take / otherTotal);
            }
            return result;
        }

        /// <summary>客机正在倒空自己的容器时，让主机尽快知道“倒的是哪一槽”（短 settle，不逐帧发包）。</summary>
        internal static void MarkDraining(Item item)
        {
            if (!Mp.IsRunning || Mp.IsServer) return;
            FluidSlotSync.MarkDirty(item, urgent: true);
        }

        internal static Color LiquidColor(string liquidId)        {
            if (!string.IsNullOrEmpty(liquidId) && Liquids.Registry != null
                && Liquids.Registry.TryGetValue(liquidId, out var liquid) && liquid != null) return liquid.color;
            return Color.white;
        }

        /// <summary>液体是否带“消毒性质”：原版用品质 <c>disinfectant</c> 表示（如消毒液 1.5/毫升）。</summary>
        internal static bool HasDisinfectant(string liquidId)
        {
            if (string.IsNullOrEmpty(liquidId)) return false;
            if (Liquids.Registry == null || !Liquids.Registry.TryGetValue(liquidId, out var liquid) || liquid == null) return false;
            foreach (var quality in liquid.qualities)
                if (quality != null && quality.id == "disinfectant" && quality.amount > 0f) return true;
            return false;
        }

        /// <summary>
        /// 物品信息首行的逐槽清单：有液体才列一行，颜色用该液体自身的颜色，
        /// 当前选中的那行用「▶」前缀并把颜色提亮作为突出显示。
        /// </summary>
        internal static string SlotLines(Item item)
        {
            if (!IsCarrier(item)) return null;
            var container = Container(item);
            if (container.stack == null) return null;
            if (container.stack.Count == 0)
                return "<color=#b6bec9>" + string.Format(Registration.Text("fluidSlotEmpty"), 0, FluidCatalog.MaxSlots) + "</color>";
            string selected = Selected(item);
            var lines = new List<string>();
            int index = 0;
            foreach (var stack in container.stack)
            {
                index++;
                if (stack == null) continue;
                bool active = stack.liquidId == selected;
                Color color = LiquidColor(stack.liquidId);
                if (active) color = Color.Lerp(color, Color.white, 0.35f);
                string row = string.Format(Registration.Text(active ? "fluidSlotRowActive" : "fluidSlotRow"),
                    index, container.stack.Count, LiquidName(stack.liquidId), Mathf.RoundToInt(stack.amount));
                lines.Add("<color=#" + ColorUtility.ToHtmlStringRGB(color) + "><sprite index=21 tint=1>" + row + "</color>");
            }
            return lines.Count == 0 ? null : string.Join("\n", lines.ToArray());
        }
    }
}
