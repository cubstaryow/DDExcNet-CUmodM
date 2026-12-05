using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CUCoreLib.Registries;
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
        /// 严格读当前选中的液体：只在它确实还在罐里时返回，**不做自动续槽**。
        /// 连续倒空（每帧调用）依赖这个语义——当前槽倒空后必须停住，不能顺带把别的槽也倒掉。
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
        /// 单次动作（转移、喝、注射）用：选中槽还有效就用它；已被倒空则落到第一个仍有液体的槽并写回。
        /// 连续倒空不走这里，所以不会出现“一口气倒光整罐”。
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

        internal static Color LiquidColor(string liquidId)
        {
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
