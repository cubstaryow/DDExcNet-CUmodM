using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 材料收纳箱（穿戴在 thighback 的自定义容器）要像原版 materialpouch / ET 材料袋那样
    /// 被 Body.AutoPickUpItem 和 QoL 快速储藏识别：
    /// Item.Awake 里缓存的 container 私有字段（cont）以及 Container 的容量/标签限制必须就位。
    /// CCL 的自定义物品容器是在模板阶段挂上的；若运行期实例错过了那一刻，这里在 Item.Start 后补一次，
    /// 并把标签限制固定为原版材料袋语义（仅 material；游戏 1.1.0 起材料袋不再自动存放子弹）。
    /// </summary>
    [HarmonyPatch]
    internal static class MaterialCrateCompat
    {
        private static readonly FieldInfo ContField =
            AccessTools.Field(typeof(Item), "cont");

        [HarmonyPatch(typeof(Item), "Start"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void EnsureContainer(Item __instance)
        {
            if (__instance == null || __instance.id != SpatialCatalog.MaterialCrateId) return;
            var container = __instance.GetComponent<Container>();
            if (container == null) container = __instance.gameObject.AddComponent<Container>();
            if (container == null) return;
            container.maxWeight = SpatialCatalog.MaterialCrateCapacity;
            container.maxWeightPerItem = SpatialCatalog.MaterialCrateMaxItemWeight;
            container.encumberanceMult = SpatialCatalog.MaterialCrateEncumbranceMult;
            container.itemsVisible = false;
            container.tagRestriction = new[] { "material" };
            if (ContField != null && ContField.GetValue(__instance) == null)
                ContField.SetValue(__instance, container);
        }
    }
}
