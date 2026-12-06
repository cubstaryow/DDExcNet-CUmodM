using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// EMI 兼容：EMI 的图鉴用 Resources.Load&lt;GameObject&gt;(id) 取图标，
    /// 而 CCL 自定义物品没有 Resources 预制体，图标会显示成深灰占位。
    /// 这里对 EMI 的 ResourceIconProvider.Get 打 Postfix，用我们已加载的图标替换。
    /// EMI 未安装时不做任何事。
    /// </summary>
    internal static class EmiCompat
    {
        private const string PluginGuid = "exmeow.casualtiesunknown.emi";
        private static bool _resolved;
        private static bool _patched;
        private static float _next;

        internal static void Tick()
        {
            if (_patched) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 5f;   // EMI 可能比我们晚加载：每 5 秒重试

            try
            {
                if (!_resolved)
                {
                    _resolved = true;
                    Type provider = AccessTools.TypeByName("EMI.ResourceIconProvider");
                    Type key = AccessTools.TypeByName("EMI.ResourceKey");
                    if (provider == null || key == null) return;

                    var harmony = new Harmony(Plugin.Guid + ".emi");

                    // 图标
                    MethodInfo get = AccessTools.Method(provider, "Get", new[] { key });
                    if (get != null)
                        harmony.Patch(get, postfix: new HarmonyMethod(typeof(EmiCompat), nameof(Postfix)));

                    // 产出条件（CCL 物品被当成液体容器）
                    Type rules = AccessTools.TypeByName("EMI.ItemConditionRules");
                    MethodInfo produced = rules == null ? null : AccessTools.Method(rules, "ProducedCondition");
                    if (produced != null)
                        harmony.Patch(produced, postfix: new HarmonyMethod(typeof(EmiProducedConditionPatch), nameof(EmiProducedConditionPatch.Postfix)));

                    // 诊断探针
                    Type catalog = AccessTools.TypeByName("EMI.RecipeCatalog");
                    MethodInfo compatible = catalog == null ? null : AccessTools.Method(catalog, "GetCompatibleProducers");
                    if (compatible != null)
                        harmony.Patch(compatible, postfix: new HarmonyMethod(typeof(EmiProbePatch), nameof(EmiProbePatch.Postfix)));

                    _patched = true;
                    Plugin.LogInfo("[DS Tool Extension] EMI 兼容已挂载：图标=" + (get != null)
                        + " 条件=" + (produced != null) + " 探针=" + (compatible != null)
                        + "（" + Plugin.ItemSprites.Count + " 个图标）。");
                }
            }
            catch (Exception ex)
            {
                _resolved = true;
                Plugin.LogWarning("[DS Tool Extension] EMI 图标兼容挂载失败：" + ex.Message);
            }
        }

        /// <summary>EMI 的 IconVisual 是私有嵌套类型，这里用反射读写。</summary>
        private static void Postfix(object __result, object resource)
        {
            if (__result == null || resource == null) return;
            try
            {
                string id = ReadResourceId(resource);
                if (id == null) return;
                if (!Plugin.ItemSprites.TryGetValue(id, out Sprite sprite) || sprite == null) return;

                Type type = __result.GetType();
                FieldInfo spriteField = type.GetField("Sprite", BindingFlags.Public | BindingFlags.Instance);
                FieldInfo colorField = type.GetField("Color", BindingFlags.Public | BindingFlags.Instance);
                spriteField?.SetValue(__result, sprite);
                colorField?.SetValue(__result, Color.white);
            }
            catch { }
        }

        private static bool _rebuildTried;

        /// <summary>调用 EMI 的 CatalogCoordinator.Rebuild() 重建配方/图鉴索引（EMI 未装时静默）。</summary>
        internal static void RebuildCatalog()
        {
            try
            {
                Type coordinator = AccessTools.TypeByName("EMI.CatalogCoordinator");
                if (coordinator == null) return;
                MethodInfo rebuild = AccessTools.Method(coordinator, "Rebuild");
                if (rebuild == null) return;
                rebuild.Invoke(null, null);
                if (!_rebuildTried)
                {
                    _rebuildTried = true;
                    Plugin.LogInfo("[DS Tool Extension] 已在 CCL 注入配方后触发 EMI 目录重建。");
                    LogCatalogStats();
                }
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] EMI 目录重建失败：" + ex.Message);
            }
        }


        /// <summary>诊断：确认自定义配方是否已进入游戏全局配方表。</summary>
        private static void LogCatalogStats()
        {
            try
            {
                if (Recipes.recipes == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] Recipes.recipes 为空。");
                    return;
                }
                int total = Recipes.recipes.Count;
                int ds = 0;
                var found = new System.Collections.Generic.List<string>();
                for (int i = 0; i < total; i++)
                {
                    Recipe r = Recipes.recipes[i];
                    if (r == null || r.result == null) continue;
                    if (Plugin.ItemSprites.ContainsKey(r.result.id))
                    {
                        ds++;
                        found.Add(r.result.id);
                    }
                }
                Plugin.LogInfo("[DS Tool Extension] 配方统计：总数=" + total + "，DS 配方=" + ds
                    + (found.Count > 0 ? "（" + string.Join(",", found) + "）" : "（未找到！）"));
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] 配方统计失败：" + ex.Message);
            }
        }

        /// <summary>ResourceKey.Id（struct，属性或字段都可能）。</summary>
        internal static string ReadResourceId(object resource)
        {
            Type type = resource.GetType();
            PropertyInfo prop = type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            if (prop != null) return prop.GetValue(resource) as string;
            FieldInfo field = type.GetField("Id", BindingFlags.Public | BindingFlags.Instance);
            return field?.GetValue(resource) as string;
        }

    /// <summary>
    /// CCL 在 Recipes.SetUpRecipes 的 Postfix 里注入自定义配方，EMI 也在同一位置重建目录。
    /// 两者优先级相同，顺序取决于插件加载次序；若 EMI 先跑，它索引里就没有 CCL 配方
    /// （表现为图鉴里“可合成物品显示无生产配方”）。这里用 Priority.Last 在两者之后补一次重建。
    /// </summary>
    [HarmonyPatch(typeof(Recipes), "SetUpRecipes")]
    internal static class EmiCatalogRefreshPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            EmiCompat.RebuildCatalog();
        }
    }
    }

    /// <summary>
    /// EMI 的 ItemConditionRules.ProducedCondition 把所有 LiquidItemInfo 当液体容器处理：
    /// CCL 的 CustomItemInfo 正继承自 LiquidItemInfo，于是非液体自定义物品被算成"产出条件 0"，
    /// 再叠加 destroyAtZeroCondition=true 就永远判定为不兼容，界面显示"无生产配方"。
    /// 这里只对 DS 自己的物品纠正为配方声明的 resultCondition。
    /// </summary>
    internal static class EmiProducedConditionPatch
    {
        internal static void Postfix(RecipeResult result, ItemInfo itemInfo, ref float __result)
        {
            if (result == null || itemInfo == null) return;
            if (__result > 0f) return;
            if (!IsDsItem(itemInfo)) return;
            __result = result.resultCondition;
        }

        private static readonly System.Collections.Generic.Dictionary<ItemInfo, bool> DsInfoCache =
            new System.Collections.Generic.Dictionary<ItemInfo, bool>();

        /// <summary>ItemInfo 没有公开 id 字段，用 GlobalItems 反查并缓存结果。</summary>
        private static bool IsDsItem(ItemInfo info)
        {
            if (DsInfoCache.TryGetValue(info, out bool cached)) return cached;

            bool hit = false;
            if (Item.GlobalItems != null)
            {
                foreach (var pair in Plugin.ItemSprites)
                {
                    if (Item.GlobalItems.TryGetValue(pair.Key, out ItemInfo known) && ReferenceEquals(known, info))
                    {
                        hit = true;
                        break;
                    }
                }
            }
            DsInfoCache[info] = hit;
            return hit;
        }
    }

    /// <summary>
    /// 诊断探针：打印 EMI 对 DS 物品查询可生产配方时的实际结果，用来判断
    /// 是"索引里没有"还是"条件判定拒绝"。
    /// </summary>
    internal static class EmiProbePatch
    {
        internal static readonly System.Collections.Generic.HashSet<string> Seen =
            new System.Collections.Generic.HashSet<string>();

        internal static void Postfix(object resource, object requirement, object __result)
        {
            try
            {
                if (!( __result is System.Collections.IList list)) return;
                string id = EmiCompat.ReadResourceId(resource);
                if (id == null) return;
                if (!Plugin.ItemSprites.ContainsKey(id)) return;
                if (list.Count > 0) return;   // 只记录查不到的情况
                if (!Seen.Add(id)) return;

                string req = "null";
                if (requirement != null)
                {
                    Type rt = requirement.GetType();
                    object spec = rt.GetProperty("specificId")?.GetValue(requirement);
                    object min = rt.GetProperty("minimumCondition")?.GetValue(requirement);
                    req = "specificId=" + spec + " min=" + min;
                }
                Plugin.LogWarning("[DS Tool Extension] EMI 查不到 " + id + " 的配方（" + req + "）。");
            }
            catch { }
        }
    }
}
