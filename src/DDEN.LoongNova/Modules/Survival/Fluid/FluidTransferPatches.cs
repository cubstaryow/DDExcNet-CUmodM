using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 本模组储罐参与的液体出入。
    /// 关键取舍：**只要任一侧是储罐就整体接管**，因为原版 `CombineLiquids` 是「先扣源、再加目标」，
    /// 一旦目标加不进去（槽位满/容量不足）就会出现「来源空了、储罐没加」的液体凭空消失。
    /// 接管后按「能进多少扣多少」结算，保证守恒。
    /// </summary>
    internal static class FluidTransferPatches
    {
        [HarmonyPatch(typeof(Body), nameof(Body.CombineLiquids))]
        internal static class Pour
        {
            [HarmonyPrefix, HarmonyPriority(Priority.First)]
            private static bool Prefix(Body __instance, WaterContainerItem wat1, WaterContainerItem wat2, float amt)
            {
                if (wat1 == null || wat2 == null) return true;
                bool sourceIsCarrier = FluidSlots.IsCarrier(FluidSlots.Carrier(wat2));
                bool targetIsCarrier = FluidSlots.IsCarrier(FluidSlots.Carrier(wat1));
                if (!sourceIsCarrier && !targetIsCarrier) return true;

                float amount = Mathf.Min(wat1.SpaceLeft, amt);
                if (amount <= 0f) return false;

                if (sourceIsCarrier)
                {
                    var source = FluidSlots.Carrier(wat2);
                    FluidSlots.SyncSelectionForAction(source);
                    string selected = FluidSlots.Selected(source);
                    if (string.IsNullOrEmpty(selected) || !CanAccept(wat1, selected)) return false;
                    float moved = Mathf.Min(amount, wat2.AmountOf(selected));
                    if (moved <= 0f) return false;
                    wat2.Drain(wat2.CalculateDrainSingleLiquid(selected, moved));
                    wat1.AddLiquid(selected, moved);
                    Settle(__instance, wat1);
                    return false;
                }

                // 目标是储罐、来源是普通容器：先按「源栈顺序取前 x 个能放进去的种类」定出允许集合，
                // 再按原版比例算转移量，可用空间随已分配量递减；被筛掉的种类源一分不扣。
                // 这样一次批量倒入最多把罐子补到 MaxSlots 种，不会因为循环里 stack.Count 未变而突破上限。
                var allowed = Allowed(wat1, wat2);
                List<float> wanted = wat2.CalculateDrain(amount);
                var ids = new List<string>();
                var amounts = new List<float>();
                float space = wat1.SpaceLeft;
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (wanted[i] <= 0f) continue;
                    var stack = wat2.stack[i];
                    if (stack == null || !allowed.Contains(stack.liquidId)) continue;
                    float give = Mathf.Min(wanted[i], space);
                    if (give <= 0f) break;
                    ids.Add(stack.liquidId);
                    amounts.Add(give);
                    space -= give;
                }
                if (ids.Count == 0) return false;

                var drain = new List<float>(new float[wat2.stack.Count]);
                for (int i = 0; i < wat2.stack.Count; i++)
                {
                    var stack = wat2.stack[i];
                    if (stack == null) continue;
                    int index = ids.IndexOf(stack.liquidId);
                    if (index >= 0) drain[i] = amounts[index];
                }
                wat2.Drain(drain);
                for (int i = 0; i < ids.Count; i++) wat1.AddLiquid(ids[i], amounts[i]);
                Settle(__instance, wat1);
                return false;
            }

            private static bool CanAccept(WaterContainerItem target, string liquidId)
            {
                if (target.HasLiquid(liquidId)) return true;
                return target.stack != null && target.stack.Count < FluidCatalog.MaxSlots;
            }

            /// <summary>
            /// 本次最多能收哪些液体：目标已有的种类始终可收（不占新槽），其余按源栈顺序占用剩余空槽，
            /// 空槽用尽后剩下的种类不取（源保留）。目标已超限（历史数据）时只剩已有种类可收。
            /// </summary>
            private static HashSet<string> Allowed(WaterContainerItem target, WaterContainerItem source)
            {
                var allowed = new HashSet<string>();
                int slotsLeft = Mathf.Max(0, FluidCatalog.MaxSlots - (target.stack != null ? target.stack.Count : 0));
                foreach (var stack in source.stack)
                {
                    if (stack == null || string.IsNullOrEmpty(stack.liquidId)) continue;
                    if (target.HasLiquid(stack.liquidId)) { allowed.Add(stack.liquidId); continue; }
                    if (slotsLeft <= 0) continue;
                    allowed.Add(stack.liquidId);
                    slotsLeft--;
                }
                return allowed;
            }

            private static void Settle(Body body, WaterContainerItem target)
            {
                var item = FluidSlots.Carrier(target);
                if (item != null && item.TryGetParentContainer(out var container)
                    && (container.AboveHoldingWeight() || item.totalWeight > container.maxWeightPerItem))
                    container.UnloadItem(item);
                Sound.Play("waterpour", body != null ? body.transform.position : target.transform.position);
            }
        }

        /// <summary>喝：只喝选中槽（原版是按比例把整罐混合液体一起喝掉）。</summary>
        [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.Drink))]
        internal static class Drink
        {
            [HarmonyPrefix, HarmonyPriority(Priority.Low)]
            private static bool Prefix(WaterContainerItem __instance, Body body, float amount, string sound)
            {
                if (!TryDrain(__instance, amount, out string liquidId, out float ml)) return true;
                if (ml > 0f)
                {
                    if (Liquids.Registry.TryGetValue(liquidId, out var liquid) && liquid != null) liquid.onDrink(ml, body);
                    __instance.Drain(__instance.CalculateDrainSingleLiquid(liquidId, ml));
                    if (body != null) Sound.Play(sound, body.transform.position);
                }
                return false;
            }
        }

        /// <summary>抹肢体：只作用于选中槽，且选中液体必须带消毒性质（本物品不进医疗面板的默认可用列表）。</summary>
        [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.ApplyToLimb))]
        internal static class ApplyToLimb
        {
            [HarmonyPrefix, HarmonyPriority(Priority.Low)]
            private static bool Prefix(WaterContainerItem __instance, Limb limb, float amount)
            {
                if (!TryDrain(__instance, amount, out string liquidId, out float ml)) return true;
                if (!FluidSlots.HasDisinfectant(liquidId)) return false;
                if (ml > 0f)
                {
                    if (Liquids.Registry.TryGetValue(liquidId, out var liquid) && liquid != null
                        && liquid.healthUsable && limb != null && !limb.prostheticInfo.hasProsthetic)
                        liquid.onHealthUse(ml, limb);
                    __instance.Drain(__instance.CalculateDrainSingleLiquid(liquidId, ml));
                }
                return false;
            }
        }

        /// <summary>
        /// 医疗面板的可用判定：原版对液体容器是“任意一种 healthUsable 液体就算可用于肢体”，
        /// 于是装满水也能拖到伤口上。本物品改为**只有选中槽液体带消毒性质**才允许。
        /// </summary>
        [HarmonyPatch(typeof(ItemInfo), nameof(ItemInfo.ActuallyUsableOnLimb))]
        internal static class WoundUsable
        {
            [HarmonyPrefix, HarmonyPriority(Priority.First)]
            private static bool Prefix(ItemInfo __instance, Item item, ref bool __result)
            {
                if (!FluidCatalog.IsCarrier(item)) return true;
                __result = FluidSlots.HasDisinfectant(FluidSlots.Selected(item));
                return false;
            }
        }

        /// <summary>注射：只注射选中槽，并按原版算法补注射病与血液黏度（Together 的记账钩子先跑）。</summary>
        [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.Inject))]
        internal static class Inject
        {
            [HarmonyPrefix, HarmonyPriority(Priority.Low)]
            private static bool Prefix(WaterContainerItem __instance, Limb limb, float amount)
            {
                if (!TryDrain(__instance, amount, out string liquidId, out float ml)) return true;
                if (ml > 0f)
                {
                    if (Liquids.Registry.TryGetValue(liquidId, out var liquid) && liquid != null)
                    {
                        if (limb != null && limb.body != null)
                        {
                            if (liquid.injectionSickness > 0f) limb.body.sicknessAmount += liquid.injectionSickness * 0.35f * ml;
                            limb.body.bloodViscosity -= liquid.injectionSickness * 0.1f;
                        }
                        if (liquid.injectable && limb != null) liquid.onHealthUse(ml, limb);
                    }
                    __instance.Drain(__instance.CalculateDrainSingleLiquid(liquidId, ml));
                }
                return false;
            }
        }

        /// <summary>
        /// 「倒空容器」路径（把储罐拖到地上那个 liquidDrain 区域）原版用 `CalculateDrain` 按比例扣整罐，
        /// 表现是几种液体一起减少。这里改成只倒选中槽：`CalculateDrainSingleLiquid` 只在选中液体那一项上
        /// 放 min(请求量, 该槽存量)，其余为 0；选中槽倒空后本方法给全 0 列表让动作停住——
        /// 继续倒别的槽需要玩家手动滚轮切槽（不再自动续槽）。
        /// </summary>
        [HarmonyPatch(typeof(WaterContainerItem), nameof(WaterContainerItem.CalculateDrain))]
        internal static class DrainSelectedSlot
        {
            [HarmonyPostfix, HarmonyPriority(Priority.Last)]
            private static void Postfix(WaterContainerItem __instance, float amount, ref List<float> __result)
            {
                if (__result == null || __instance.stack == null) return;
                var item = FluidSlots.Carrier(__instance);
                if (!FluidSlots.IsCarrier(item)) return;
                if (FluidDrainSync.NativeDrain || (FluidDrainSync.LocalDrain && !FluidDrainSync.CanPredict))
                {
                    __result = new List<float>(new float[__instance.stack.Count]);
                    return;
                }
                float budget = Mathf.Max(0f, amount);
                if (budget <= 0f) return;

                string liquidId = FluidSlots.Selected(item);
                if (string.IsNullOrEmpty(liquidId))
                {
                    // 未选槽 / 选中槽已倒空：给全 0，让动作停住（不自动续槽）。
                    __result = new List<float>(new float[__instance.stack.Count]);
                    return;
                }
                __result = FluidSlots.CalculateDrainSelectedFirst(__instance, liquidId, budget);
            }
        }

        /// <summary>
        /// 重量曲线：空 0.5u、满 4.5u，按液量线性。
        /// 原版 `totalWeight` 在 scaleWeightWithCondition 时是 `Lerp(0.1f, weight, condition)`，
        /// 空值硬编码 0.1 且 condition 是“液量比”，单靠 Stats.weight 得不到 0.5。
        /// </summary>
        [HarmonyPatch(typeof(Item), "get_totalWeight")]
        internal static class Weight
        {
            [HarmonyPostfix, HarmonyPriority(Priority.Last)]
            private static void Postfix(Item __instance, ref float __result)
            {
                if (!FluidCatalog.IsCarrier(__instance)) return;
                var container = __instance.GetComponent<WaterContainerItem>();
                float fill = container != null && container.Capacity > 0f
                    ? Mathf.Clamp01(container.CurrentTotal / container.Capacity) : 0f;
                __result = Mathf.Lerp(FluidCatalog.EmptyWeight, FluidCatalog.FullWeight, fill);
            }
        }

        /// <summary>
        /// 本容器且**已手动选中**某一槽时返回 true 并给出要扣的液体与数量；
        /// 不是本物品返回 false（交给原版）；是本物品但未选槽也返回 true、ml=0（调用方拦截且什么都不做）。
        /// </summary>
        private static bool TryDrain(WaterContainerItem container, float amount, out string liquidId, out float ml)
        {
            liquidId = null;
            ml = 0f;
            var item = FluidSlots.Carrier(container);
            if (!FluidSlots.IsCarrier(item)) return false;
            FluidSlots.SyncSelectionForAction(item);
            liquidId = FluidSlots.Selected(item);
            if (string.IsNullOrEmpty(liquidId)) return true;
            ml = Mathf.Min(Mathf.Max(0f, amount), container.AmountOf(liquidId));
            return true;
        }
    }
}
