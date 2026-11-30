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

        // 入口命中后的出货门槛（同 DDEN.LoongNova 的 AwardChance）。
        internal const double AwardChance = 0.4;

        internal static bool IsTrader(int source) => source == 16 || source == 32 || source == 64 || source == 112;
        internal static bool IsContainer(int source) => source == 8 || source == 128 || source == 256;
        internal static bool Eligible(int source, string category)
            => (IsTrader(source) || IsContainer(source))
               && (category == "tool" || category == "container");

        /// <summary>原版 1.0.2 各类别池的条目数；实际池更大时按比例稀释。</summary>
        internal static int BaselineEntries(string category)
        {
            switch (category)
            {
                case "tool": return 22;
                case "utility": return 57;
                case "medical": return 28;
                case "container": return 17;
                default: return 1;
            }
        }

        internal static double Dilution(string category, int ordinaryEntries)
        {
            int baseline = BaselineEntries(category);
            return (double)baseline / Math.Max(baseline, ordinaryEntries);
        }

        private static Type _netType;
        private static PropertyInfo _isRunning;
        private static PropertyInfo _isClient;
        private static bool _netValue;
        private static float _netNext;

        /// <summary>客机不参与判定，由主机执行后同步结果。</summary>
        internal static bool IsRemoteClient()
        {
            if (Time.unscaledTime < _netNext) return _netValue;
            _netNext = Time.unscaledTime + 5f;
            try
            {
                if (_netType == null)
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (asm.GetName().Name != "CasualtiesMP") continue;
                        _netType = asm.GetType("Together.Net");
                        break;
                    }
                    if (_netType != null)
                    {
                        _isRunning = _netType.GetProperty("IsRunning", BindingFlags.Public | BindingFlags.Static);
                        _isClient = _netType.GetProperty("IsClient", BindingFlags.Public | BindingFlags.Static);
                    }
                }
                if (_netType == null || _isRunning == null || _isClient == null) return _netValue = false;
                return _netValue = (bool)_isRunning.GetValue(null) && (bool)_isClient.GetValue(null);
            }
            catch { return _netValue = false; }
        }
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

        internal static IEnumerable<Entry> Entries(int source, string category)
        {
            if (!DsLootRules.Eligible(source, category)) yield break;
            if (category == "tool")
            {
                yield return new Entry(Plugin.DrillItemId, DsLootRules.DrillChance);
                yield return new Entry(Plugin.PlasmaItemId, DsLootRules.PlasmaChance);
            }
            else if (category == "container")
            {
                yield return new Entry(Plugin.LegPackItemId, DsLootRules.LegPackChance);
                yield return new Entry(Plugin.AutoBeltItemId, DsLootRules.AutoBeltChance);
            }
        }

        /// <summary>入口整体命中率：权重合计 × 稀释 ÷ 出货门槛。</summary>
        internal static double EntryChance(int source, string category, int ordinaryEntries)
        {
            double total = 0;
            foreach (Entry entry in Entries(source, category)) total += entry.Weight;
            return Math.Min(1, total * DsLootRules.Dilution(category, ordinaryEntries) / DsLootRules.AwardChance);
        }

        internal static string TryPick(int source, string category, double awardRoll, double weightRoll)
        {
            if (double.IsNaN(awardRoll) || awardRoll < 0 || awardRoll > 1) return null;
            if (DsLootRules.AwardChance < 1 && awardRoll >= DsLootRules.AwardChance) return null;
            return Pick(source, category, weightRoll);
        }

        internal static string Pick(int source, string category, double roll)
        {
            if (double.IsNaN(roll) || roll < 0 || roll > 1) return null;
            double total = 0;
            foreach (Entry entry in Entries(source, category)) total += entry.Weight;
            if (total <= 0) return null;
            double cursor = roll * total;
            string last = null;
            foreach (Entry entry in Entries(source, category))
            {
                last = entry.Id;
                if (cursor < entry.Weight) return entry.Id;
                cursor -= entry.Weight;
            }
            return last;
        }
    }

    [HarmonyPatch]
    internal static class LootPoolPatches
    {
        private static IDictionary<DropPool, List<string>> _sourcePools;

        private static MethodBase TargetMethod()
        {
            Type registry = AccessTools.TypeByName("CUCoreLib.Registries.DropPoolRegistry");
            _sourcePools = (IDictionary<DropPool, List<string>>)AccessTools.Field(registry, "ExplicitPools")?.GetValue(null);
            return AccessTools.Method(registry, "TryGetRandomItemId");
        }

        /// <summary>动态稀释入口：池变大时按 B/max(B,N) 缩小，命中后再过 40% 门槛。</summary>
        private static bool Prefix(DropPool source, string fallbackCategory, ref string itemId, ref bool __result, out bool __state)
        {
            __state = false;
            if (Plugin.Enabled != null && !Plugin.Enabled.Value) return true;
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
            __state = true;
            return false;
        }

        /// <summary>兜底直摇：入口未命中时仍按固定概率替换（不受池大小稀释）。</summary>
        private static void Postfix(DropPool source, string fallbackCategory, ref string itemId, ref bool __result, bool __state)
        {
            if (__state || !__result || string.IsNullOrWhiteSpace(itemId)) return;
            if (Plugin.Enabled != null && !Plugin.Enabled.Value) return;
            if (DsLootRules.IsRemoteClient()) return;
            if (!DsLootRules.Eligible((int)source, fallbackCategory)) return;

            double roll = UnityEngine.Random.value;
            if (fallbackCategory == "tool")
            {
                if (roll < DsLootRules.DrillChance) { itemId = Plugin.DrillItemId; return; }
                roll -= DsLootRules.DrillChance;
                if (roll < DsLootRules.PlasmaChance) itemId = Plugin.PlasmaItemId;
                return;
            }
            if (fallbackCategory == "container")
            {
                if (roll < DsLootRules.LegPackChance) { itemId = Plugin.LegPackItemId; return; }
                roll -= DsLootRules.LegPackChance;
                if (roll < DsLootRules.AutoBeltChance) itemId = Plugin.AutoBeltItemId;
            }
        }
    }
}