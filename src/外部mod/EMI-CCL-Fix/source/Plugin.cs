using System;
using System.Collections.Generic;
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
    [BepInPlugin(Guid, "EMI-CCL-Fix", "1.0.2")]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.dden.emi-ccl-fix";
        internal const string Section = "EMI-CCL-Fix";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> DebugLog;

        // 已挂载的补丁项；EMI 的类型可能陆续出现，缺失的继续重试。
        private static bool _iconHooked;
        private static bool _conditionHooked;
        private static float _next;
        private static int _attempts;
        private static Harmony _harmony;
        private static bool _cclAvailable;
        private static readonly HashSet<string> LoggedFaults = new HashSet<string>(StringComparer.Ordinal);

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Enabled = Config.Bind(Section, "Enabled", true, "让 EMI 正确显示 CCL 自定义物品的图标与配方。");
            DebugLog = Config.Bind(Section, "DebugLog", false, "输出兼容挂载与查询的调试日志。");

            // 开关即时生效：EMI 缓存了图标对象，切换后要清缓存并重建索引。
            Enabled.SettingChanged += (_, __) => OnEnabledChanged();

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

        /// <summary>开关切换：清掉 EMI 的图标缓存并重建索引，立即生效、无需重启。</summary>
        private static void OnEnabledChanged()
        {
            if (Enabled == null) return;
            // 之前可能已经因 10 分钟找不到 EMI 而停止重试；重新启用时再给一次完整的重试窗口。
            if (Enabled.Value)
            {
                _attempts = 0;
                _next = 0f;
            }
            ClearEmiCaches();
            RebuildEmiCatalog(force: true);
            Log.LogInfo("[EMI-CCL-Fix] 已" + (Enabled.Value ? "启用" : "禁用") + "，EMI 图标缓存与界面已刷新。");
        }

        /// <summary>EMI 可能比本模组晚加载：未挂全时每 5 秒重试一次，最多 10 分钟。</summary>
        private static void Tick()
        {
            if (_iconHooked && _conditionHooked) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 5f;
            if (!IsOn) return;

            // 本模组的 GUID 排在 EMI 之前时，首次 Tick 必然看不到 EMI，所以不能只试一次；
            // 也不做无限重试，超过上限后停止并留一行说明。
            if (++_attempts > 120)
            {
                _next = float.MaxValue;
                if (_iconHooked || _conditionHooked)
                    Log.LogInfo("[EMI-CCL-Fix] 未完整挂载 EMI 补丁（图标=" + _iconHooked + " 产出条件=" + _conditionHooked + "），已停止重试。");
                else
                    Log.LogInfo("[EMI-CCL-Fix] 未检测到 EMI 或 CCL，已停止重试（若之后安装，重启游戏即可）。");
                return;
            }

            // 没装 CCL 时绝不能挂上引用 CCL 类型的 Postfix：Harmony 调用它时 JIT 会抛
            // FileNotFoundException，反而把 EMI 自己的图标/配方判断也打断。
            if (!CclAvailable()) return;

            try
            {
                if (_harmony == null) _harmony = new Harmony(Guid + ".emi");
                bool newlyHooked = false;

                if (!_iconHooked)
                {
                    Type iconProvider = AccessTools.TypeByName("EMI.ResourceIconProvider");
                    Type keyType = AccessTools.TypeByName("EMI.ResourceKey");
                    MethodInfo get = (iconProvider == null || keyType == null)
                        ? null
                        : AccessTools.Method(iconProvider, "Get", new[] { keyType });
                    if (get != null)
                    {
                        _harmony.Patch(get, postfix: new HarmonyMethod(typeof(Plugin), nameof(IconPostfix)));
                        _iconHooked = true;
                        newlyHooked = true;
                    }
                }

                if (!_conditionHooked)
                {
                    Type rules = AccessTools.TypeByName("EMI.ItemConditionRules");
                    MethodInfo produced = rules == null ? null : AccessTools.Method(rules, "ProducedCondition");
                    if (produced != null)
                    {
                        _harmony.Patch(produced, postfix: new HarmonyMethod(typeof(Plugin), nameof(ProducedConditionPostfix)));
                        _conditionHooked = true;
                        newlyHooked = true;
                    }
                }

                if (newlyHooked)
                {
                    // 有进展就把重试预算清零，让后到的另一个补丁还有完整的 10 分钟。
                    _attempts = 0;
                    Log.LogInfo("[EMI-CCL-Fix] 已挂载：图标=" + _iconHooked + " 产出条件=" + _conditionHooked);
                    // 挂载前 EMI 可能已经缓存过深灰图标/旧模型；任一补丁新挂上后都清一次缓存并刷新界面。
                    ClearEmiCaches();
                    RefreshEmiUi();
                }
            }
            catch (Exception ex)
            {
                ReportFault("挂载", ex);
            }
        }

        internal static bool IsOn => Enabled != null && Enabled.Value;
        private static bool IsDebug => DebugLog != null && DebugLog.Value;

        /// <summary>
        /// 软依赖守卫：CCL 未安装（或版本里没有我们需要的成员）时绝不挂载引用 CCL 类型的
        /// Postfix。直接引用的方法一旦被 JIT，缺少程序集会抛异常，连 EMI 原逻辑也会被打断。
        /// </summary>
        private static bool CclAvailable()
        {
            if (_cclAvailable) return true;
            _cclAvailable = CheckCclApi();
            return _cclAvailable;
        }

        private static bool CheckCclApi()
        {
            try
            {
                Assembly ccl = null;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (a.GetName().Name == "CUCoreLib") { ccl = a; break; }
                }
                if (ccl == null) return false;

                Type info = ccl.GetType("CUCoreLib.Data.CustomItemInfo", false);
                Type registry = ccl.GetType("CUCoreLib.Registries.ItemRegistry", false);
                if (info == null || registry == null) return false;
                if (info.GetField("Icon", BindingFlags.Public | BindingFlags.Instance) == null) return false;
                if (info.GetField("ID", BindingFlags.Public | BindingFlags.Instance) == null) return false;
                if (info.GetField("capacity", BindingFlags.Public | BindingFlags.Instance) == null) return false;

                MethodInfo lookup = registry.GetMethod(
                    "TryGetCustomInfo",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(string), info.MakeByRefType() },
                    null);
                return lookup != null && lookup.ReturnType == typeof(bool);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>图标：用 CCL 的 CustomItemInfo.Icon 覆盖 EMI 的 Resources 查表结果。</summary>
        private static void IconPostfix(object __result, object resource)
        {
            if (!IsOn || __result == null || resource == null) return;
            try
            {
                if (IsLiquidResource(resource)) return;   // 液体仍用 EMI 自己的液滴与颜色
                string id = ReadResourceId(resource);
                if (string.IsNullOrEmpty(id)) return;
                if (!ItemRegistry.TryGetCustomInfo(id, out CustomItemInfo info) || info == null) return;
                Sprite icon = info.Icon;
                if (icon == null) return;

                Type type = __result.GetType();
                FieldInfo spriteField = SpriteField(type);
                if (spriteField == null) return;   // 字段布局不匹配时不要只把颜色改成白色
                spriteField.SetValue(__result, icon);
                ColorField(type)?.SetValue(__result, Color.white);
            }
            catch (Exception ex)
            {
                ReportFault("图标修正", ex);
            }
        }

        /// <summary>
        /// 产出条件：EMI 把所有 LiquidItemInfo 当液体容器，CCL 的 CustomItemInfo 正继承它，
        /// 非液体物品于是被算成“产出条件 0”，再叠加 destroyAtZeroCondition 就永远不可生产。
        /// 只对「非液体容器」（capacity 不大于 0）的 CCL 物品纠正为配方声明的 resultCondition，
        /// 真正的液体容器（capacity &gt; 0）保持 EMI 原逻辑，避免误判。
        /// </summary>
        private static void ProducedConditionPostfix(RecipeResult result, ItemInfo itemInfo, ref float __result)
        {
            if (!IsOn || result == null || itemInfo == null) return;
            if (!(itemInfo is CustomItemInfo custom)) return;
            if (custom.capacity > 0f) return;   // 真液体容器：不干预

            // capacity<=0 时 EMI 原算法是 sum(defaultContents)/0：不是 NaN 就是 +Infinity，
            // 即使算出正无穷也不能当作有效的产出条件。固体 CCL 物品一律用配方声明值。
            __result = result.resultCondition;
            if (IsDebug)
                Log.LogInfo("[EMI-CCL-Fix] 修正产出条件：" + (custom.ID ?? custom.GetType().Name) + " -> " + __result);
        }

        // ===== 反射缓存 =====

        private static Type _iconType;
        private static FieldInfo _spriteField;
        private static FieldInfo _colorField;

        private static FieldInfo SpriteField(Type iconVisualType)
        {
            if (_iconType != iconVisualType)
            {
                _iconType = iconVisualType;
                _spriteField = iconVisualType.GetField("Sprite", BindingFlags.Public | BindingFlags.Instance);
                _colorField = iconVisualType.GetField("Color", BindingFlags.Public | BindingFlags.Instance);
            }
            return _spriteField;
        }

        private static FieldInfo ColorField(Type iconVisualType)
        {
            if (_iconType != iconVisualType) SpriteField(iconVisualType);
            return _colorField;
        }

        private static Type _keyType;
        private static PropertyInfo _keyIdProp;
        private static FieldInfo _keyIdField;
        private static PropertyInfo _keyIsLiquidProp;
        private static FieldInfo _keyIsLiquidField;

        private static void EnsureKeyInfo(Type type)
        {
            if (_keyType == type) return;
            _keyType = type;
            _keyIdProp = type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            _keyIdField = _keyIdProp == null
                ? type.GetField("Id", BindingFlags.Public | BindingFlags.Instance)
                : null;
            _keyIsLiquidProp = type.GetProperty("IsLiquid", BindingFlags.Public | BindingFlags.Instance);
            _keyIsLiquidField = _keyIsLiquidProp == null
                ? type.GetField("IsLiquid", BindingFlags.Public | BindingFlags.Instance)
                : null;
        }

        private static string ReadResourceId(object resource)
        {
            EnsureKeyInfo(resource.GetType());
            if (_keyIdProp != null) return _keyIdProp.GetValue(resource) as string;
            return _keyIdField?.GetValue(resource) as string;
        }

        /// <summary>液体资源用 EMI 自己的液滴图标与颜色，不能拿同 id 的自定义物品图标覆盖。</summary>
        private static bool IsLiquidResource(object resource)
        {
            EnsureKeyInfo(resource.GetType());
            if (_keyIsLiquidProp != null) return _keyIsLiquidProp.GetValue(resource) is bool isLiquid && isLiquid;
            return _keyIsLiquidField?.GetValue(resource) is bool isLiquidField && isLiquidField;
        }

        private static void ReportFault(string action, Exception ex)
        {
            if (ex == null || !LoggedFaults.Add(action)) return;
            // 真正的异常必须无条件留痕（每类一次）；DebugLog 只决定是否附上完整堆栈。
            Log.LogWarning("[EMI-CCL-Fix] " + action + "异常：" + ex.GetType().Name + ": " + ex.Message);
            if (IsDebug) Log.LogWarning(ex.ToString());
        }

        // ===== EMI 缓存与目录 =====

        private static MethodInfo _clearIconsMethod;
        private static Type _coordinatorType;
        private static MethodInfo _rebuildMethod;

        /// <summary>清空 EMI 的图标缓存，让开关切换后重新按当前状态计算。</summary>
        private static void ClearEmiCaches()
        {
            try
            {
                if (_clearIconsMethod == null)
                {
                    Type provider = AccessTools.TypeByName("EMI.ResourceIconProvider");
                    _clearIconsMethod = provider == null ? null : AccessTools.Method(provider, "Clear");
                }
                if (_clearIconsMethod != null) _clearIconsMethod.Invoke(null, null);
                else if (IsDebug) Log.LogInfo("[EMI-CCL-Fix] EMI.ResourceIconProvider.Clear 不可用。");
            }
            catch (Exception ex)
            {
                ReportFault("清空图标缓存", ex);
            }
        }

        /// <summary>
        /// CCL 在 SetUpRecipes 后注入配方、EMI 在同处重建索引（同优先级，顺序取决加载次序）。
        /// 本补丁以 Priority.Last 在其后再重建一次，保证索引含 CCL 配方。
        /// 每次进入世界都会重新触发，因此不在首次成功后锁死。
        /// </summary>
        internal static void RebuildEmiCatalog(bool force = false)
        {
            if (!force && !IsOn) return;
            try
            {
                if (_coordinatorType == null)
                    _coordinatorType = AccessTools.TypeByName("EMI.CatalogCoordinator");
                if (_coordinatorType != null && _rebuildMethod == null)
                    _rebuildMethod = AccessTools.Method(_coordinatorType, "Rebuild");
                if (_rebuildMethod != null)
                {
                    _rebuildMethod.Invoke(null, null);
                    if (IsDebug) Log.LogInfo("[EMI-CCL-Fix] 已在 CCL 注入配方后触发 EMI 目录重建。");
                }
            }
            catch (Exception ex)
            {
                ReportFault("EMI 目录重建", ex);
            }
            // 重建索引不会自动重绘已经建好的图鉴格子/合成树；EMI 自己的 SetUpRecipes 补丁也会调用它。
            RefreshEmiUi();
        }

        private static Type _hudType;
        private static PropertyInfo _hudActiveProp;
        private static MethodInfo _hudHandleRebuilt;

        /// <summary>
        /// 清空 EMI 图标缓存并重绘已建好的图鉴/合成树（CraftingTreeHud.HandleRecipesRebuilt）。
        /// 只重建索引时界面上的旧图标与旧模型会一直留着，开关看起来“没生效”。
        /// </summary>
        private static void RefreshEmiUi()
        {
            try
            {
                if (_hudType == null)
                {
                    _hudType = AccessTools.TypeByName("EMI.CraftingTreeHud");
                    if (_hudType != null)
                    {
                        _hudActiveProp = _hudType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static);
                        _hudHandleRebuilt = _hudType.GetMethod("HandleRecipesRebuilt", BindingFlags.Public | BindingFlags.Instance);
                    }
                }
                if (_hudActiveProp == null || _hudHandleRebuilt == null) return;

                object hud = _hudActiveProp.GetValue(null, null);
                if (hud == null) return;
                UnityEngine.Object unityObject = hud as UnityEngine.Object;
                if (unityObject == null) return; // 已销毁的 HUD（Unity 重载的 == 能识别销毁对象）
                _hudHandleRebuilt.Invoke(hud, null);
            }
            catch (Exception ex)
            {
                ReportFault("EMI 界面刷新", ex);
            }
        }
    }


    /// <summary>
    /// CCL 与 EMI 都在 Recipes.SetUpRecipes 的 Postfix、且同优先级；用 Priority.Last 排在最后，
    /// 在两者都跑完后再重建一次 EMI 目录。同时清图标缓存，避免切换开关后沿用旧图标。
    /// </summary>
    [HarmonyPatch(typeof(Recipes), "SetUpRecipes")]
    internal static class RecipesRebuildPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            if (!Plugin.IsOn) return;
            Plugin.RebuildEmiCatalog();
        }
    }

    // ===== DDEN 配置页接入（L1 约定，零引用）=====

    public static class DdenBridge
    {
        public static ConfigFile DdenConfig => Plugin.Instance != null ? Plugin.Instance.Config : null;

        public static string DdenTitle => "EMI-CCL-Fix（EMI 兼容）";

        public static string DdenSummary
        {
            get
            {
                // DDEN 总览读取这里时 DDEN.Shared 一定已加载：幂等补登记文档，
                // 覆盖 Awake 跑得比 DDEN.Shared 早、当时反射不到 DdenDocs 的情况。
                DdenDocs();
                if (Plugin.Instance == null) return Ts("未加载", "Not loaded");
                return Plugin.IsOn ? Ts("运行中", "Running") : Ts("已禁用", "Disabled");
            }
        }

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

        private static bool _docsRegistered;

        public static void DdenDocs()
        {
            if (_docsRegistered) return;
            try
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
                _docsRegistered = true;
            }
            catch (Exception ex)
            {
                if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                    Plugin.Log.LogWarning("[EMI-CCL-Fix] 登记 DDEN 配置说明失败：" + ex.Message);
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
                case "未加载": return "Not loaded";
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