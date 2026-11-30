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

        internal static bool IsTrader(int source) => source == 16 || source == 32 || source == 64 || source == 112;
        internal static bool IsContainer(int source) => source == 8 || source == 128 || source == 256;
        internal static bool Eligible(int source, string category)
            => (IsTrader(source) || IsContainer(source))
               && (category == "tool" || category == "container");
    }

    [HarmonyPatch]
    internal static class LootPoolPatches
    {
        private static MethodBase TargetMethod() => AccessTools.Method(
            AccessTools.TypeByName("CUCoreLib.Registries.DropPoolRegistry"), "TryGetRandomItemId");

        private static void Postfix(DropPool source, string fallbackCategory, ref string itemId, ref bool __result)
        {
            if (!__result || string.IsNullOrWhiteSpace(itemId)) return;
            if (Plugin.Enabled != null && !Plugin.Enabled.Value) return;
            if (!DsLootRules.Eligible((int)source, fallbackCategory)) return;

            // 只保留直摇，按类别分组：tool 位只出钻机/等离子，container 位只出腿包/子弹带。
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