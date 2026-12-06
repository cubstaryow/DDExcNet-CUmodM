using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

namespace EmiCclFix
{
    /// <summary>
    /// EMI-CCL-Fix —— 让 EMI 正确显示 CCL（CUCoreLib）自定义物品的图标与合成路径。
    ///
    /// 修两件事：
    /// 1) 图标：EMI 用 Resources.Load&lt;GameObject&gt;(id) 取图标，CCL 物品没有 Resources 预制体，
    ///    图鉴里显示深灰占位。这里改用 CCL 的 CustomItemInfo.Icon。
    /// 2) 合成树"无生产配方"：EMI 的 ProducedCondition 把所有 LiquidItemInfo 当液体容器
    ///    （CustomItemInfo 正继承它），非液体物品被算成"产出条件 0"；再叠加
    ///    destroyAtZeroCondition = true 就永远判定不兼容。这里对 CCL 物品用配方声明的 resultCondition。
    ///
    /// 另外在 Recipes.SetUpRecipes 之后（Priority.Last）再触发一次 EMI 目录重建，
    /// 避免 EMI 与 CCL 同优先级时前者先跑、索引里缺少 CCL 配方。
    /// </summary>
    [BepInPlugin(Guid, "EMI-CCL-Fix", "1.0.0")]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.dden.emi-ccl-fix";
        internal const string Section = "EMI-CCL-Fix";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> DebugLog;

        private static bool _installed;
        private static float _next;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Enabled = Config.Bind(Section, "Enabled", true, "让 EMI 正确显示 CCL 自定义物品的图标与配方。");
            DebugLog = Config.Bind(Section, "DebugLog", false, "输出兼容挂载与查询的调试日志。");

            try
            {
                new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception ex)
            {
                Log.LogError("[EMI-CCL-Fix] 补丁失败：" + ex);
            }

            DdenBridge.DdenDocs();
            Tick();
            Log.LogInfo("[EMI-CCL-Fix] loaded.");
        }

        private void Update()
        {
            Tick();
        }

        /// <summary>EMI 可能比本模组晚加载：类型缺失时每 5 秒重试一次。</summary>
        private static void Tick()
        {
            if (_installed) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 5f;
            if (Enabled != null && !Enabled.Value) return;

            try
            {
                Type iconProvider = AccessTools.TypeByName("EMI.ResourceIconProvider");
                Type keyType = AccessTools.TypeByName("EMI.ResourceKey");
                Type rules = AccessTools.TypeByName("EMI.ItemConditionRules");
                if (iconProvider == null && rules == null) return;   // EMI 还没加载

                var harmony = new Harmony(Guid + ".emi");

                MethodInfo get = (iconProvider == null || keyType == null)
                    ? null
                    : AccessTools.Method(iconProvider, "Get", new[] { keyType });
                if (get != null)
                    harmony.Patch(get, postfix: new HarmonyMethod(typeof(Plugin), nameof(IconPostfix)));

                MethodInfo produced = rules == null ? null : AccessTools.Method(rules, "ProducedCondition");
                if (produced != null)
                    harmony.Patch(produced, postfix: new HarmonyMethod(typeof(Plugin), nameof(ProducedConditionPostfix)));

                _installed = true;
                Log.LogInfo("[EMI-CCL-Fix] 已挂载：图标=" + (get != null) + " 产出条件=" + (produced != null));
            }
            catch (Exception ex)
            {
                _installed = true;   // 失败不重试，避免刷日志
                Log.LogWarning("[EMI-CCL-Fix] 挂载失败：" + ex.Message);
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
                type.GetField("Sprite", BindingFlags.Public | BindingFlags.Instance)?.SetValue(__result, icon);
                type.GetField("Color", BindingFlags.Public | BindingFlags.Instance)?.SetValue(__result, Color.white);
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
            if (DebugLog != null && DebugLog.Value)
                Log.LogInfo("[EMI-CCL-Fix] 修正产出条件：" + GetId(itemInfo) + " -> " + __result);
        }

        private static string GetId(ItemInfo info)
        {
            try
            {
                PropertyInfo id = info.GetType().GetProperty("id", BindingFlags.Public | BindingFlags.Instance)
                    ?? info.GetType().GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
                if (id != null) return id.GetValue(info) as string;
            }
            catch { }
            return info.GetType().Name;
        }

        private static string ReadResourceId(object resource)
        {
            Type type = resource.GetType();
            PropertyInfo prop = type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            if (prop != null) return prop.GetValue(resource) as string;
            FieldInfo field = type.GetField("Id", BindingFlags.Public | BindingFlags.Instance);
            return field?.GetValue(resource) as string;
        }

        /// <summary>CCL 在 SetUpRecipes 注入配方、EMI 在同处重建索引；这里在其后再重建一次。</summary>
        internal static void RebuildEmiCatalog()
        {
            try
            {
                if (_rebuilt) return;
                Type coordinator = AccessTools.TypeByName("EMI.CatalogCoordinator");
                if (coordinator == null) return;
                MethodInfo rebuild = AccessTools.Method(coordinator, "Rebuild");
                if (rebuild == null) return;
                rebuild.Invoke(null, null);
                _rebuilt = true;
                Log.LogInfo("[EMI-CCL-Fix] 已在 CCL 注入配方后触发 EMI 目录重建。");
            }
            catch (Exception ex)
            {
                Log.LogWarning("[EMI-CCL-Fix] EMI 目录重建失败：" + ex.Message);
            }
        }

        private static bool _rebuilt;
    }

    [HarmonyPatch(typeof(Recipes), "SetUpRecipes")]
    internal static class RecipesRebuildPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            Plugin.RebuildEmiCatalog();
        }
    }

    // ===== DDEN 配置页接入（L1 约定，零引用）=====

    public static class DdenBridge
    {
        public static ConfigFile DdenConfig => Plugin.Instance != null ? Plugin.Instance.Config : null;

        public static string DdenTitle => "EMI-CCL-Fix（EMI 兼容）";

        public static string DdenSummary =>
            Plugin.Enabled == null || !Plugin.Enabled.Value ? Ts("已禁用", "Disabled") : Ts("运行中", "Running");

        private static string _language = "zh-CN";

        public static void DdenSetLanguage(string language)
        {
            _language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh-CN";
        }

        public static string DdenLocalize(string original, string language)
        {
            if (string.IsNullOrEmpty(original)) return original;
            if (!string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)) return original;
            return DdenText.En(original);
        }

        public static System.Collections.Generic.IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry)
        {
            if (entry == null) return null;
            var fields = new System.Collections.Generic.Dictionary<string, string>();
            switch (entry.Definition.Key)
            {
                case "Enabled":
                    fields["label"] = "启用";
                    fields["experimental"] = "false";
                    break;
                case "DebugLog":
                    fields["label"] = "调试日志";
                    fields["experimental"] = "false";
                    break;
                default:
                    return null;
            }
            return fields;
        }

        public static void DdenDocs()
        {
            Assembly shared = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name == "DDEN.Shared") { shared = a; break; }
            }
            var type = shared?.GetType("DDEN.Shared.DdenDocs");
            var method = type?.GetMethod("Add", new[]
            {
                typeof(string), typeof(string), typeof(string), typeof(string),
                typeof(string), typeof(string), typeof(string), typeof(bool)
            });
            if (method == null || DdenConfig == null) return;

            foreach (var pair in DdenConfig)
            {
                bool debug = pair.Key.Key == "DebugLog";
                method.Invoke(null, new object[]
                {
                    pair.Key.Section, pair.Key.Key,
                    debug ? "输出兼容挂载与条件修正的调试日志。" : "让 EMI 正确显示 CCL 自定义物品的图标与配方。",
                    debug ? "排查 EMI 兼容问题时看不到细节。" : "CCL 物品在 EMI 图鉴里显示深灰图标、合成树显示「无生产配方」。",
                    debug ? "仅在排查时开启。" : "开启后立即生效，无需重启游戏。",
                    "否",
                    "无",
                    false
                });
            }
        }

        private static string Ts(string zh, string en) => _language == "en" ? en : zh;
    }

    internal static class DdenText
    {
        internal static string En(string zh)
        {
            if (zh == null) return null;
            switch (zh)
            {
                case "启用": return "Enable";
                case "调试日志": return "Debug log";
                case "EMI-CCL-Fix（EMI 兼容）": return "EMI-CCL-Fix (EMI compatibility)";
                case "已禁用": return "Disabled";
                case "运行中": return "Running";
                case "让 EMI 正确显示 CCL 自定义物品的图标与配方。": return "Make EMI show CCL custom item icons and recipes correctly.";
                case "输出兼容挂载与条件修正的调试日志。": return "Log compatibility hooks and condition corrections.";
                case "排查 EMI 兼容问题时看不到细节。": return "Without it there is no detail for troubleshooting.";
                case "CCL 物品在 EMI 图鉴里显示深灰图标、合成树显示「无生产配方」。": return "CCL items show grey icons and 'NO PRODUCER' in the EMI tree.";
                case "仅在排查时开启。": return "Enable only while troubleshooting.";
                case "开启后立即生效，无需重启游戏。": return "Takes effect immediately, no restart needed.";
                default: return zh;
            }
        }
    }
}