using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using CUCoreLib.Data;
using CUCoreLib.Registries;

namespace DsToolExtension
{
    internal static class DsLootRules
    {
        internal const double DrillChance = 0.005;
        internal const double PlasmaChance = 0.005;
        internal const double LegPackChance = 0.0025;
        internal const double AutoBeltChance = 0.0025;
        internal const double IceChance = 0.005;
        internal const double FoldableBoxChance = 0.005;
        internal const double PortableBoxChance = 0.004;
        /// <summary>黎明芯片：高价值材料，比其它物品更稀有（实际出货率 0.1%）。</summary>
        internal const double MaterialChance = 0.001;

        // 入口命中后的出货门槛（同 DDEN.LoongNova 的 AwardChance）。
        internal const double AwardChance = 0.4;

        internal static bool IsTrader(int source)
        {
            var pool = (DropPool)source;
            return pool == DropPool.Trader1 || pool == DropPool.Trader2 || pool == DropPool.Trader3 || pool == DropPool.AllTraders;
        }
        internal static bool IsContainer(int source)
        {
            var pool = (DropPool)source;
            return pool == DropPool.ContainerCrate || pool == DropPool.DropCapsule || pool == DropPool.CapsuleContainer;
        }
        internal static bool Eligible(int source, string category)
        {
            // 材料（custom 类别）只走商人，不进箱子/尸体。
            // Trader3 对应 TraderScript.character == 2，即 dune，按需求排除。
            if (category == "custom")
                return (source == (int)DropPool.Trader1 || source == (int)DropPool.Trader2);
            return (IsTrader(source) || IsContainer(source))
                && (category == "tool" || category == "container" || category == "utility");
        }

        /// <summary>原版 1.1.0 各类别池的条目数；实际池更大时按比例稀释。</summary>
        internal static int BaselineEntries(string category)
        {
            switch (category)
            {
                case "tool": return 22;
                case "utility": return 58;
                case "medical": return 28;
                case "container": return 17;
                case "custom": return 105;
                default: return 1;
            }
        }

        internal static double Dilution(string category, int ordinaryEntries)
        {
            int baseline = BaselineEntries(category);
            return (double)baseline / Math.Max(baseline, ordinaryEntries);
        }

        /// <summary>客机不参与判定，由主机执行后同步结果。</summary>
        internal static bool IsRemoteClient() => NetState.IsRemoteClient();
    }

    /// <summary>动态稀释的 CCL 虚拟入口（同 DDEN.LoongNova 的 ArsenalLootPool）。</summary>
    internal static class ArsenalLootPool
    {
        internal readonly struct Entry
        {
            internal readonly string Id;
            internal readonly double Weight;
            internal Entry(string id, double weight) { Id = id; Weight = weight; }
        }

        private static readonly Entry[] Empty = new Entry[0];
        private static readonly Entry[] ToolEntries =
        {
            new Entry(Plugin.DrillItemId, DsLootRules.DrillChance),
            new Entry(Plugin.PlasmaItemId, DsLootRules.PlasmaChance)
        };
        private static readonly Entry[] ContainerEntries =
        {
            new Entry(Plugin.LegPackItemId, DsLootRules.LegPackChance),
            new Entry(Plugin.AutoBeltItemId, DsLootRules.AutoBeltChance),
            new Entry(Plugin.FoldableBoxItemId, DsLootRules.FoldableBoxChance),
            new Entry(Plugin.PortableBoxItemId, DsLootRules.PortableBoxChance)
        };
        private static readonly Entry[] UtilityEntries =
        {
            new Entry(Plugin.IceItemId, DsLootRules.IceChance)
        };
        private static readonly Entry[] MaterialEntries =
        {
            new Entry(Plugin.DawnMicrochipItemId, DsLootRules.MaterialChance)
        };

        // 只有成功注册的 DS 物品才允许进入虚拟掉落池，防止部分注册失败时掉出不存在的 ID。
        private static Entry[] _activeToolEntries = Empty;
        private static Entry[] _activeContainerEntries = Empty;
        private static Entry[] _activeUtilityEntries = Empty;
        private static Entry[] _activeMaterialEntries = Empty;

        internal static void RefreshRegisteredItems(ISet<string> registeredItems)
        {
            _activeToolEntries = FilterRegistered(ToolEntries, registeredItems);
            _activeContainerEntries = FilterRegistered(ContainerEntries, registeredItems);
            _activeUtilityEntries = FilterRegistered(UtilityEntries, registeredItems);
            _activeMaterialEntries = FilterRegistered(MaterialEntries, registeredItems);
        }

        private static Entry[] FilterRegistered(Entry[] source, ISet<string> registeredItems)
        {
            if (source == null || source.Length == 0 || registeredItems == null ||
                registeredItems.Count == 0) return Empty;

            List<Entry> result = null;
            for (int i = 0; i < source.Length; i++)
            {
                if (!registeredItems.Contains(source[i].Id)) continue;
                if (result == null) result = new List<Entry>(source.Length);
                result.Add(source[i]);
            }

            return result == null ? Empty : result.ToArray();
        }

        /// <summary>客机不参与判定，由主机执行后同步结果。</summary>
        internal static Entry[] Entries(int source, string category)
        {
            if (!DsLootRules.Eligible(source, category)) return Empty;
            if (category == "tool") return _activeToolEntries;
            if (category == "container") return _activeContainerEntries;
            if (category == "utility") return _activeUtilityEntries;
            if (category == "custom") return _activeMaterialEntries;
            return Empty;
        }

        /// <summary>入口整体命中率：权重合计 × 稀释 ÷ 出货门槛。</summary>
        internal static double EntryChance(int source, string category, int ordinaryEntries)
        {
            Entry[] entries = Entries(source, category);
            double total = 0;
            for (int i = 0; i < entries.Length; i++) total += entries[i].Weight;
            return Math.Min(1, total * DsLootRules.Dilution(category, ordinaryEntries) / DsLootRules.AwardChance);
        }

        internal static string TryPick(int source, string category, double awardRoll, double weightRoll)
        {
            if (double.IsNaN(awardRoll) || double.IsInfinity(awardRoll) || awardRoll < 0 || awardRoll > 1) return null;
            if (DsLootRules.AwardChance < 1 && awardRoll >= DsLootRules.AwardChance) return null;
            return Pick(source, category, weightRoll);
        }

        internal static string Pick(int source, string category, double roll)
        {
            if (double.IsNaN(roll) || double.IsInfinity(roll) || roll < 0 || roll > 1) return null;
            Entry[] entries = Entries(source, category);
            double total = 0;
            for (int i = 0; i < entries.Length; i++) total += entries[i].Weight;
            if (total <= 0) return null;
            double cursor = roll * total;
            string last = null;
            for (int i = 0; i < entries.Length; i++)
            {
                last = entries[i].Id;
                if (cursor < entries[i].Weight) return entries[i].Id;
                cursor -= entries[i].Weight;
            }
            return last;
        }
    }

    [HarmonyPatch]
    internal static class LootPoolPatches
    {
        private static IDictionary<DropPool, List<string>> _sourcePools;
        private static bool _sourcePoolsResolved;
        private static bool _warnedNoPools;
        private static float _nextPoolsResolveAt;

        private static MethodBase TargetMethod()
        {
            Type registry = AccessTools.TypeByName("CUCoreLib.Registries.DropPoolRegistry");
            if (registry == null)
                throw new MissingMemberException("CUCoreLib.Registries.DropPoolRegistry was not found.");

            // 反射失败不永久缓存：每 5 秒最多重试一次，成功后锁定；警告只报一次。
            if (!_sourcePoolsResolved && Time.unscaledTime >= _nextPoolsResolveAt)
            {
                _nextPoolsResolveAt = Time.unscaledTime + 5f;
                FieldInfo poolsField = AccessTools.Field(registry, "ExplicitPools");
                _sourcePools = poolsField != null
                    ? poolsField.GetValue(null) as IDictionary<DropPool, List<string>>
                    : null;
                if (_sourcePools != null)
                    _sourcePoolsResolved = true;
                else if (!_warnedNoPools)
                {
                    _warnedNoPools = true;
                    Plugin.LogWarning("[DS Tool Extension] 未能解析 CUCoreLib ExplicitPools，"
                        + "掉落池将按类别池条目数估算稀释率（稍后重试）。");
                }
            }

            MethodBase target = AccessTools.Method(registry, "TryGetRandomItemId");
            if (target == null)
                throw new MissingMethodException("DropPoolRegistry.TryGetRandomItemId was not found.");

            return target;
        }

        /// <summary>动态稀释入口：池变大时按 B/max(B,N) 缩小，命中后再过 40% 门槛。</summary>
        private static bool Prefix(DropPool source, string fallbackCategory, ref string itemId, ref bool __result)
        {
            if (!Plugin.IsOn) return true;
            if (DsLootRules.IsRemoteClient()) return true;
            if (!DsLootRules.Eligible((int)source, fallbackCategory)) return true;

            List<string> category = null;
            ItemLootPool.pool?.TryGetValue(fallbackCategory, out category);
            List<string> explicitItems = null;
            _sourcePools?.TryGetValue(source, out explicitItems);
            int ordinaryEntries = (category?.Count ?? 0) + (explicitItems?.Count ?? 0);

            if (UnityEngine.Random.value >= ArsenalLootPool.EntryChance((int)source, fallbackCategory, ordinaryEntries)) return true;

            string rare = ArsenalLootPool.TryPick((int)source, fallbackCategory, UnityEngine.Random.value, UnityEngine.Random.value);
            if (rare == null) return true;
            itemId = rare;
            __result = true;
            return false;
        }

    }
}
