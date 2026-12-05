using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace DdenZpix
{
    /// <summary>
    /// DDEN.zpix —— 把 DDEN 管理器（IMGUI）的字体替换为内嵌 AssetBundle 里的 zpix 像素字体。
    /// 单 DLL 发布：bundle 压缩内嵌，运行时解压并缓存。
    /// </summary>
    [BepInPlugin(Guid, "DDEN.zpix", "2.3.1")]
    [BepInDependency("DDEN.Shared", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.dden.zpix";
        internal const string Section = "DDEN.zpix";
        private const string BundleResource = "DDEN.zpix.zpix.bundle";
        private const string FontAssetName = "unifont-16.0.02";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> DebugLog;

        internal static Font Font;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Enabled = Config.Bind(Section, "Enabled", true, "把 DDEN 管理器的字体换成 zpix 像素字体。");
            DebugLog = Config.Bind(Section, "DebugLog", false, "输出字体加载与样式替换的调试日志。");

            // 配置页里改动即时生效，无需重启。
            Enabled.SettingChanged += (_, __) => OnEnabledChanged();

            if (!Enabled.Value)
            {
                Log.LogInfo("[DDEN.zpix] 已禁用。");
                return;
            }

            Apply();
            DdenBridge.DdenDocs();
        }

        private static bool _patched;

        /// <summary>配置页开关：启用时挂字体，禁用时立刻恢复默认。</summary>
        private void OnEnabledChanged()
        {
            try
            {
                if (Enabled.Value)
                {
                    Apply();
                    Log.LogInfo("[DDEN.zpix] 已启用，字体重新挂载。");
                }
                else
                {
                    ClearFont();
                    Log.LogInfo("[DDEN.zpix] 已禁用，字体恢复默认。");
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning("[DDEN.zpix] 切换字体状态失败：" + ex.Message);
            }
        }

        private static void ClearFont()
        {
            // 优先走 DDEN 正式接口；老版本回退到反射清空。
            if (FontApplier.TryClearDdenApi()) return;
            FontApplier.ClearAllStyles();
        }

        /// <summary>加载字体并挂到 DDEN 界面。配置变更后也会调用。</summary>
        private void Apply()
        {
            if (Font == null) LoadFontFromBundle();
            if (Font == null)
            {
                Log.LogWarning("[DDEN.zpix] 未能从内嵌 bundle 取得字体，管理器保持原字体。");
                return;
            }

            if (!_patched)
            {
                try
                {
                    new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
                    _patched = true;
                }
                catch (Exception ex)
                {
                    Log.LogError("[DDEN.zpix] 补丁失败：" + ex);
                    return;
                }
            }

            if (FontApplier.TryUseDdenApi(Font))
                Log.LogInfo("[DDEN.zpix] 已通过 DdenUI.SetFont 挂载 zpix 字体。");
            else
            {
                FontApplier.Sweep();
                Log.LogInfo("[DDEN.zpix] DDEN 无 SetFont 接口，改用反射挂载。");
            }
        }

        private static void LoadFontFromBundle()
        {
            try
            {
                string path = ExtractBundle();
                if (path == null) return;

                AssetBundle bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null)
                {
                    Log.LogWarning("[DDEN.zpix] AssetBundle.LoadFromFile 返回 null。");
                    return;
                }

                Font[] fonts = bundle.LoadAllAssets<Font>();
                if (DebugLog != null && DebugLog.Value)
                    Log.LogInfo("[DDEN.zpix] bundle 内 Font 数量：" + (fonts != null ? fonts.Length : 0));

                if (fonts != null)
                {
                    for (int i = 0; i < fonts.Length; i++)
                    {
                        Font f = fonts[i];
                        if (f == null) continue;
                        if (DebugLog != null && DebugLog.Value)
                            Log.LogInfo("[DDEN.zpix]   Font[" + i + "] " + f.name + " size=" + f.fontSize);
                        if (string.Equals(f.name, FontAssetName, StringComparison.OrdinalIgnoreCase)) { Font = f; break; }
                    }
                    if (Font == null && fonts.Length > 0) Font = fonts[fonts.Length - 1];
                }

                bundle.Unload(false);   // 保留已加载的 Font 与其贴图/Material

                if (Font != null)
                {
                    Font.name = "DDEN-zpix";
                    DontDestroyOnLoad(Font);
                    ApplyPixelFilter(Font);
                    Font.textureRebuilt += OnTextureRebuilt;
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning("[DDEN.zpix] 加载 bundle 失败：" + ex);
            }
        }

        /// <summary>动态字体的图集重建后重新套用点采样，避免像素字变糊。</summary>
        private static void OnTextureRebuilt(Font font)
        {
            if (font != null && font == Font) ApplyPixelFilter(font);
        }

        /// <summary>像素字体必须用点采样：默认双线性插值会让 zpix 在非整数位置发虚。</summary>
        internal static void ApplyPixelFilter(Font font)
        {
            if (font == null) return;
            Material mat = font.material;
            if (mat == null) return;
            Texture tex = mat.mainTexture;
            if (tex == null) return;
            if (tex.filterMode != FilterMode.Point) tex.filterMode = FilterMode.Point;
            if (tex.anisoLevel != 0) tex.anisoLevel = 0;
        }

        /// <summary>解压内嵌 bundle；已解压且大小一致时直接复用，避免每次启动重复写盘。</summary>
        private static string ExtractBundle()
        {
            Assembly asm = typeof(Plugin).Assembly;
            using Stream res = asm.GetManifestResourceStream(BundleResource);
            if (res == null)
            {
                Log.LogWarning("[DDEN.zpix] 程序集中缺少内嵌 bundle：" + BundleResource);
                return null;
            }

            string dir = Path.Combine(Path.GetTempPath(), "DDEN.zpix");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "zpix.bundle");

            long expect = res.Length;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length == expect) return path;   // 命中缓存
            }
            catch { }

            using (FileStream fs = File.Create(path)) res.CopyTo(fs);
            return path;
        }
    }

    /// <summary>把 zpix 应用到 DdenUI 的各个 GUIStyle（DDEN 无正式接口时的回退路径）。</summary>
    internal static class FontApplier
    {
        private static Type _apiType;
        private static MethodInfo _apiSetFont;
        private static bool _apiResolved;

        private static FieldInfo[] _styleFields;
        private static bool _resolved;
        private static bool _waitingLogged;

        internal static bool Ready => Plugin.Font != null && Plugin.Enabled != null && Plugin.Enabled.Value;

        /// <summary>优先调用 DDEN 正式接口；老版本 DDEN.Shared 没有该接口时返回 false。</summary>
        internal static bool TryUseDdenApi(Font font)
        {
            if (!_apiResolved)
            {
                _apiResolved = true;
                _apiType = AccessTools.TypeByName("DDEN.Shared.DdenUI");
                _apiSetFont = _apiType == null ? null : AccessTools.Method(_apiType, "SetFont", new[] { typeof(Font) });
            }
            if (_apiSetFont == null) return false;
            try
            {
                _apiSetFont.Invoke(null, new object[] { font });
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[DDEN.zpix] DdenUI.SetFont 调用失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>调用 DDEN 的 ClearFont（2.0.0+ 才有）。</summary>
        internal static bool TryClearDdenApi()
        {
            if (!_apiResolved)
            {
                _apiResolved = true;
                _apiType = AccessTools.TypeByName("DDEN.Shared.DdenUI");
                _apiSetFont = _apiType == null ? null : AccessTools.Method(_apiType, "SetFont", new[] { typeof(Font) });
            }
            if (_apiSetFont == null) return false;
            try
            {
                _apiSetFont.Invoke(null, new object[] { null });
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[DDEN.zpix] DdenUI.SetFont(null) 调用失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>反射把 DdenUI 里所有样式字体清空（老版本 DDEN 的回退）。</summary>
        internal static void ClearAllStyles()
        {
            if (!_resolved && !Resolve()) return;
            if (_styleFields == null) return;
            for (int i = 0; i < _styleFields.Length; i++)
            {
                try
                {
                    if (_styleFields[i].GetValue(null) is GUIStyle style) style.font = null;
                }
                catch { }
            }
        }

        internal static void Apply(GUIStyle style)
        {
            if (!Ready || style == null) return;
            if (style.font != Plugin.Font) style.font = Plugin.Font;
        }

        internal static void Sweep()
        {
            if (!Ready) return;
            if (!_resolved && !Resolve()) return;
            if (_styleFields == null) return;

            for (int i = 0; i < _styleFields.Length; i++)
            {
                try
                {
                    if (_styleFields[i].GetValue(null) is GUIStyle style) Apply(style);
                }
                catch { }
            }
        }

        private static bool Resolve()
        {
            _resolved = true;
            Type ui = AccessTools.TypeByName("DDEN.Shared.DdenUI");
            if (ui == null)
            {
                _resolved = false;
                if (!_waitingLogged)
                {
                    _waitingLogged = true;
                    Plugin.Log.LogInfo("[DDEN.zpix] 等待 DDEN.Shared.DdenUI 加载。");
                }
                return false;
            }

            var list = new List<FieldInfo>();
            foreach (FieldInfo f in ui.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.FieldType == typeof(GUIStyle)) list.Add(f);
            }
            _styleFields = list.ToArray();
            if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.Log.LogInfo("[DDEN.zpix] DdenUI 中可替换的 GUIStyle 数量：" + _styleFields.Length);
            return true;
        }
    }

    [HarmonyPatch]
    internal static class MakePatch
    {
        private static bool Prepare() => AccessTools.TypeByName("DDEN.Shared.DdenUI") != null;
        private static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.TypeByName("DDEN.Shared.DdenUI"), "Make");
        private static void Postfix(ref GUIStyle __result) => FontApplier.Apply(__result);
    }

    [HarmonyPatch]
    internal static class MakeFieldPatch
    {
        private static bool Prepare() => AccessTools.TypeByName("DDEN.Shared.DdenUI") != null;
        private static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.TypeByName("DDEN.Shared.DdenUI"), "MakeField");
        private static void Postfix(ref GUIStyle __result) => FontApplier.Apply(__result);
    }

    /// <summary>
    /// 管理器窗口体：此时 GUI.skin 已换成 ScrollSkin 副本，设置字体不会被覆盖。
    /// 关闭开关时必须把副本的 font 还原，否则界面仍会沿用上一次写入的 zpix。
    /// </summary>
    [HarmonyPatch]
    internal static class HubDrawWindowPatch
    {
        private static bool _logged;
        private static GUISkin _skin;
        private static Font _original;
        private static bool _saved;

        private static MethodBase TargetMethod()
        {
            Type hub = AccessTools.TypeByName("DDExcNet.CUmodM.HubPlugin");
            return hub == null ? null : AccessTools.Method(hub, "DrawWindow");
        }

        private static void Prefix()
        {
            try
            {
                GUISkin skin = GUI.skin;
                if (skin == null) return;

                // 记录该皮肤本来的字体（ScrollSkin 副本第一次出现时）。
                if (skin != _skin)
                {
                    _skin = skin;
                    _original = skin.font;
                    _saved = true;
                }

                bool on = Plugin.Font != null && Plugin.Enabled != null && Plugin.Enabled.Value;
                if (on)
                {
                    if (skin.font != Plugin.Font) skin.font = Plugin.Font;
                    if (!_logged)
                    {
                        _logged = true;
                        Plugin.Log.LogInfo("[DDEN.zpix] DrawWindow 已接管，skin.font=" + Plugin.Font.name);
                    }
                }
                else if (_saved && skin.font != _original)
                {
                    skin.font = _original;   // 关闭开关：还原默认字体
                }
            }
            catch { }
        }
    }

    // ===== DDEN L1 接入（零引用，反射约定）=====

    public static class DdenBridge
    {
        public static ConfigFile DdenConfig => Plugin.Instance != null ? Plugin.Instance.Config : null;

        public static string DdenTitle => "DDEN.zpix（像素字体）";

        public static string DdenSummary =>
            Plugin.Enabled == null || !Plugin.Enabled.Value ? Ts("已禁用", "Disabled")
            : Plugin.Font == null ? Ts("字体未就绪", "Font unavailable")
            : Ts("运行中", "Running");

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

        public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry)
        {
            if (entry == null) return null;
            var fields = new Dictionary<string, string>();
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
                    debug ? "输出字体加载与样式替换的调试日志。" : "把 DDEN 管理器的字体换成 zpix 像素字体。",
                    debug ? "排查字体问题时无法看到详细日志。" : "DDEN 管理器保持默认字体。",
                    debug ? "仅在排查时开启，平时保持关闭。" : "开启后立即生效，无需重启游戏。",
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
                case "DDEN.zpix（像素字体）": return "DDEN.zpix (pixel font)";
                case "已禁用": return "Disabled";
                case "字体未就绪": return "Font unavailable";
                case "运行中": return "Running";
                case "把 DDEN 管理器的字体换成 zpix 像素字体。": return "Render the DDEN manager with the zpix pixel font.";
                case "输出字体加载与样式替换的调试日志。": return "Log font loading and style replacement details.";
                case "排查字体问题时无法看到详细日志。": return "Without it, no detailed log is available while troubleshooting.";
                case "DDEN 管理器保持默认字体。": return "The DDEN manager keeps its default font.";
                case "仅在排查时开启，平时保持关闭。": return "Turn it on only while troubleshooting.";
                case "开启后立即生效，无需重启游戏。": return "Takes effect immediately, no restart needed.";
                case "已启用，字体重新挂载。": return "Enabled; font re-applied.";
                case "已禁用，字体恢复默认。": return "Disabled; font restored.";
                default: return zh;
            }
        }
    }
}