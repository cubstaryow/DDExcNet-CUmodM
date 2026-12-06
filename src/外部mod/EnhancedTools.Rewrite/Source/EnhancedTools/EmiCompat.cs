using System;
using System.Reflection;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

namespace EnhancedTools
{
    /// <summary>
    /// EMI 兼容（延迟挂载）。
    ///
    /// 1) 图标：EMI 用 Resources.Load&lt;GameObject&gt;(id) 取图标，CCL 自定义物品没有 Resources 预制体，
    ///    图鉴里会显示深灰占位；这里用 CCL 的 CustomItemInfo.Icon 替换。
    /// 2) 产出条件：EMI 的 ProducedCondition 把所有 LiquidItemInfo 当液体容器（CustomItemInfo 正继承它），
    ///    非液体物品因此被算成“产出条件 0”，再叠加 destroyAtZeroCondition=true 就永远判定不兼容，
    ///    合成树显示“无生产配方”。这里对 CCL 自定义物品纠正为配方声明的 resultCondition。
    ///
    /// EMI 比本模组晚加载时类型尚不存在，所以不在 PatchAll 里挂，改由 Tick 每 5 秒重试。
    /// </summary>
    internal static class EmiCompat
    {
        private static bool _installed;
        private static bool _logged;
        private static float _next;

        internal static void Tick()
        {
            if (_installed) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 5f;

            try
            {
                Type iconProvider = AccessTools.TypeByName("EMI.ResourceIconProvider");
                Type keyType = AccessTools.TypeByName("EMI.ResourceKey");
                Type rules = AccessTools.TypeByName("EMI.ItemConditionRules");
                if (iconProvider == null && rules == null) return;   // EMI 还没加载

                var harmony = new Harmony(Plugin.ModGUID + ".emi");

                MethodInfo get = (iconProvider == null || keyType == null)
                    ? null
                    : AccessTools.Method(iconProvider, "Get", new[] { keyType });
                if (get != null)
                    harmony.Patch(get, postfix: new HarmonyMethod(typeof(EmiCompat), nameof(IconPostfix)));

                MethodInfo produced = rules == null ? null : AccessTools.Method(rules, "ProducedCondition");
                if (produced != null)
                    harmony.Patch(produced, postfix: new HarmonyMethod(typeof(EmiCompat), nameof(ProducedConditionPostfix)));

                _installed = true;
                Logger("EMI 兼容已挂载：图标=" + (get != null) + " 产出条件=" + (produced != null));
            }
            catch (Exception ex)
            {
                _installed = true;   // 失败不重试，避免刷日志
                Logger("EMI 兼容挂载失败：" + ex.Message);
            }
        }

        /// <summary>EMI 的 IconVisual 是私有嵌套类型，用反射写 Sprite/Color。</summary>
        private static void IconPostfix(object __result, object resource)
        {
            if (__result == null || resource == null) return;
            try
            {
                string id = ReadResourceId(resource);
                if (string.IsNullOrEmpty(id)) return;
                if (!ItemRegistry.TryGetCustomInfo(id, out CustomItemInfo info) || info == null) return;
                Sprite icon = info.Icon;
                if (icon == null) return;

                Type type = __result.GetType();
                FieldInfo spriteField = type.GetField("Sprite", BindingFlags.Public | BindingFlags.Instance);
                FieldInfo colorField = type.GetField("Color", BindingFlags.Public | BindingFlags.Instance);
                spriteField?.SetValue(__result, icon);
                colorField?.SetValue(__result, Color.white);
            }
            catch { }
        }

        /// <summary>CCL 自定义物品不是液体容器：用配方声明的 resultCondition 覆盖 EMI 算出的 0。</summary>
        private static void ProducedConditionPostfix(RecipeResult result, ItemInfo itemInfo, ref float __result)
        {
            if (result == null || itemInfo == null) return;
            if (__result > 0f) return;
            if (!(itemInfo is CustomItemInfo)) return;
            __result = result.resultCondition;
        }

        private static string ReadResourceId(object resource)
        {
            Type type = resource.GetType();
            PropertyInfo prop = type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            if (prop != null) return prop.GetValue(resource) as string;
            FieldInfo field = type.GetField("Id", BindingFlags.Public | BindingFlags.Instance);
            return field?.GetValue(resource) as string;
        }

        private static void Logger(string message)
        {
            if (_logged && message.StartsWith("EMI 兼容挂载失败", StringComparison.Ordinal)) return;
            _logged = true;
            Plugin.Logger?.LogInfo("[EnhancedTools] " + message);
        }
    }
}