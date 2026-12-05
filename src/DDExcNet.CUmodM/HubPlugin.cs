using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDExcNet.CUmodM
{
    /// <summary>
    /// DDExcNet-CUmodM —— DDEN 系列的统一管理器：
    /// ① 一个窗口管全部功能界面与配置界面；② 兼容性总控（互斥检测、快捷键抢键、补丁栈、旧文件残留）；
    /// ③ 各模块功能页统一由管理器打开。
    /// </summary>
    [BepInPlugin(Guid, "DDExcNet CUmod Manager", "2.1.2")]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("org.bepinex.plugins.qol_unknown", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class HubPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.dden.cumodm";

        internal static HubPlugin Instance;
        internal static ManualLogSource LogSource;
        internal static LogChannel Log;

        internal static ConfigEntry<KeyboardShortcut> CfgToggleKey;
        internal static ConfigEntry<float> CfgScale;
        internal static ConfigEntry<bool> CfgAutoFixHotkeys;
        internal static ConfigEntry<bool> CfgScanOnStart;
        internal static ConfigEntry<bool> CfgModalBlocker;
        internal static ConfigEntry<float> CfgBlockerDim;
        internal static ConfigEntry<bool> CfgVerbose;
        internal static ConfigEntry<ManagerLanguage> CfgLanguage;
        private bool _languageChanged;
        private static string T(string key, params object[] args) => ManagerText.Get(key, args);
        private static string ModuleName(IDdenModule module) => ManagerText.ModuleName(module.Id, module.DisplayName);

        private Rect _rect = new Rect(80f, 70f, 1180f, 760f);

        /// <summary>面板在当前画面上的实际矩形（含缩放），供点击拦截判断"这一下是不是点在面板里"。</summary>
        internal static Rect PanelScreenRect { get; private set; }
        private Vector2 _sideScroll;
        private Vector2 _compatScroll;
        private Vector2 _configScroll;
        private Vector2 _configSoloScroll;
        private string _soloConfigFor;      // 当前“单独看”的模块 id（换模块时把滚动条归零）
        private Vector2 _extScroll;         // 外部模组页的滚动条
        private Vector2 _overviewScroll;
        private string _externalFor;
        private Texture2D _logo;
        private const string AboutPage = "about";
        private string _page = "overview";
        private bool _visible;
        private bool _modalActive;
        private readonly ManagerHotkeyInput _hotkeyInput = new ManagerHotkeyInput();
        private static readonly Func<KeyCode, bool> HotkeyHeld = key => UnityInput.Current.GetKey(key);
        private int _hotkeyCaptureFrame = -1;
        private KeyCode _effectiveKey = KeyCode.F11;

        private const int WindowId = 0x4444454E; // 'DDEN'
        private const float SidebarWidth = 236f;

        internal static ConfigEntry<bool> CfgIgnoreEnv;

        private void OnLanguageChanged()
        {
            CfgLanguage.Value = ManagerText.Language;
            _about = null; _languageChanged = true;
        }

        private void Awake()
        {
            Instance = this;
            LogSource = base.Logger;

            CfgToggleKey = Config.Bind("UI", "ToggleKey", new KeyboardShortcut(KeyCode.F10),
                "打开/关闭管理器。F11 与全屏/最大化撞键，默认用 F10；与别的模组撞键时启动会自动换一个空闲键。");
            CfgScale = Config.Bind("UI", "Scale", 1.1f,
                new ConfigDescription("界面缩放。", new AcceptableValueRange<float>(0.75f, 2f)));
            CfgAutoFixHotkeys = Config.Bind("Compat", "AutoFixHotkeyConflicts", true,
                "启动时检查快捷键有没有被别的模组占用；撞了就自动换一个空闲键，并把新键记下来。");
            CfgScanOnStart = Config.Bind("Compat", "ScanOnStart", true,
                "启动时检查已装的模组、有没有互抢快捷键、有没有旧版本留下的文件，结果显示在「兼容性」页。");
            CfgModalBlocker = Config.Bind("UI", "ModalBlocker", true,
                "管理器打开时挡住游戏界面的点击，避免点穿面板、误触到游戏里的按钮。\n" +
                "关掉后不挡，点击会穿到游戏界面。");
            CfgBlockerDim = Config.Bind("UI", "BlockerDim", 0.15f,
                new ConfigDescription("挡点击时那层暗色的深浅（0 = 完全透明，只是挡住点击）。",
                    new AcceptableValueRange<float>(0f, 0.8f)));
            CfgIgnoreEnv = Config.Bind("兼容性", "忽略核对环境版本（IgnoreEnvVersion）", false,
                "默认关闭。本次核对联机组件 5.5.6，保留5.5.5兼容；未知版本下相关模块会停手。各实验功能仍独立检查兼容性。");
            CfgVerbose = Config.Bind("调试", "详细日志（Verbose）", false, "输出更详细的日志。");
            CfgLanguage = Config.Bind("UI", "Language", ManagerLanguage.Chinese,
                "界面语言 / UI language: Chinese, English. 管理器、MPfix、性能跟踪器共用；不改游戏语言、配置键或联机设置。");
            ManagerText.Language = CfgLanguage.Value;
            CfgLanguage.SettingChanged += (s, e) => { ManagerText.Language = CfgLanguage.Value; };
            DdenLocalization.Changed += OnLanguageChanged;

            Log = DDEN.Shared.Log.For(LogSource, "CUmodM", CfgVerbose.Value);
            DDEN.Shared.Log.RegisterSink(Guid, LogSource, 10);
            DDEN.Shared.Log.Verbose = CfgVerbose.Value;
            CfgVerbose.SettingChanged += (_, __) => DDEN.Shared.Log.Verbose = CfgVerbose.Value;
            DDEN.Shared.Log.Attach(LogSource, "DDEN", CfgVerbose.Value);   // 共享代码（Compat/Reflect/SaveCodec）的落点

            // 环境版本闸门：把用户的选择喂给共享层，模块只读
            DdenGate.IgnoreEnv = CfgIgnoreEnv.Value;
            DdenGate.Probe(force: true);
            try
            {
                CfgIgnoreEnv.SettingChanged += (s, e) =>
                {
                    DdenGate.IgnoreEnv = CfgIgnoreEnv.Value;
                    DdenGate.Probe(force: true);
                    Log.Info($"[版本核对] 忽略核对环境版本 = {(CfgIgnoreEnv.Value ? "开" : "关")}（立即生效）");
                };
            }
            catch { /* ignored */ }

            DdenHub.MarkManagerLoaded();
            DdenHub.OpenRequested += OnOpenRequested;
            try { new Harmony(Guid).PatchAll(typeof(AdaptiveButton_ClickGuard)); }
            catch (Exception ex) { Log.Exception(ex, "菜单按钮拦截补丁失败"); }
            _rect = LoadRect();

            _effectiveKey = Compat.ResolveManagerHotkey(CfgToggleKey, Guid, CfgAutoFixHotkeys.Value);
            MigrateFullscreenHotkey();
            if (CfgScanOnStart.Value)
            {
                try { Compat.Rescan(); }
                catch (Exception ex) { Log.Exception(ex, "启动兼容性扫描"); }
            }

            TryRegisterConsoleCommands();
            Log.Info($"管理器就绪（{_effectiveKey} 开关，已注册模块 {DdenHub.Modules.Count} 个）。");
        }

        /// <summary>
        /// 旧版本默认热键是 F11，而 F11 同时是系统/引擎的全屏·最大化键：
        /// 按 F11 想全屏、或切窗口时引擎合成一次 F11，都会把管理器打开；
        /// 面板一开会挂模态遮罩并拦主菜单按钮，表现成「卡在开始画面点不动」。
        /// 只迁移「仍然是旧默认 F11 且没加修饰键」的配置，用户自己改过的键不动。
        /// </summary>
        private void MigrateFullscreenHotkey()
        {
            try
            {
                KeyboardShortcut key = CfgToggleKey.Value;
                if (key.MainKey != KeyCode.F11 || key.Modifiers.Count() != 0) return;
                string flag = System.IO.Path.Combine(Paths.ConfigPath, "cumod.hotkey-migrated.flag");
                if (File.Exists(flag)) return;
                CfgToggleKey.Value = new KeyboardShortcut(KeyCode.F10);
                _effectiveKey = KeyCode.F10;
                try { File.WriteAllText(flag, "F11 -> F10（F11 与全屏/最大化撞键）"); } catch { /* ignored */ }
                Log.Info("[Hotkey] 旧默认热键 F11 与全屏/最大化撞键，已改为 F10（可在「全部配置 → UI」里改回）。");
            }
            catch (Exception ex) { Log.Debug("热键迁移跳过：" + ex.Message); }
        }

        private void Start()
        {            _effectiveKey = Compat.ResolveManagerHotkey(CfgToggleKey, Guid, CfgAutoFixHotkeys.Value);
            CfgToggleKey.SettingChanged += (_, __) => { _effectiveKey = CfgToggleKey.Value.MainKey; _hotkeyInput.Release(); };
            // 等所有插件 Awake 完再补扫：此时别的模组的配置/补丁都已就位
            try { DdenExternal.Scan(); }
            catch (Exception ex) { Log.Exception(ex, "扫描外部配置接入"); }

            if (CfgScanOnStart.Value)
            {
                try { Compat.Rescan(); }
                catch (Exception ex) { Log.Exception(ex, "二次兼容性扫描"); }
            }

            foreach (CompatRow row in Compat.Rows.Where(r => r.Level >= CompatLevel.Warn))
            {
                Log.Warn($"兼容性：{row.Name} [{row.LevelText}] {row.Note}");
            }

            if (File.Exists(UiTestMarker)) StartCoroutine(UiSmokeTest());

            // 配置页截图/核对用：放 cumod.cfgtest 就直接停在“全部配置”页，不自动关闭
            string cfgTest = System.IO.Path.Combine(Paths.ConfigPath, "cumod.cfgtest");
            if (File.Exists(cfgTest))
            {
                _page = "config";
                _visible = true;
                try { File.Delete(cfgTest); } catch { /* ignored */ }
                Log.Info("[CFGTEST] 已停在“全部配置”页，供核对。");
            }
        }

        private static string UiTestMarker => System.IO.Path.Combine(Paths.ConfigPath, "cumod.uitest");

        /// <summary>界面冒烟测试：自动翻遍所有页面/模块页，任何绘制异常都会被 OnGUI 捕获并写日志。</summary>
        private System.Collections.IEnumerator UiSmokeTest()
        {
            Log.Info("[UITEST] 开始：自动打开窗口并轮播所有页面。");
            _visible = true;
            yield return new WaitForSecondsRealtime(0.5f);
            Log.Info($"[UITEST] 已注册模块 {DdenHub.Modules.Count} 个：{string.Join(", ", DdenHub.Modules.Select(m => m.Id))}");

            string[] pages = new[] { "overview", "compat", "config", "about" }
                .Concat(DdenHub.Modules.Select(m => m.Id))
                .Concat(DdenHub.Modules.Select(m => "config:" + m.Id))
                .Concat(Enumerable.Range(0, DdenExternal.Blocks.Count).Select(i => "ext:" + i))
                .Concat(Enumerable.Range(0, DdenExternal.Blocks.Count).Select(i => "extconfig:" + i))
                .ToArray();

            foreach (string page in pages)
            {
                _page = page;

                // 存档编辑器页：先真的读一次档，让物品/肢体/身体各标签页都跑一遍绘制
                if (page.EndsWith("saveeditor", StringComparison.Ordinal))
                {
                    InvokeModuleMethod("saveeditor", "SmokeLoad");
                }

                Log.Info("[UITEST] 绘制页面：" + page);
                float hold = page.EndsWith("saveeditor", StringComparison.Ordinal) ? 4f
                    : (page == "config" ? 8f : 0.8f);
                yield return new WaitForSecondsRealtime(hold);

                if (!_visible)
                {
                    Log.Error("[UITEST] FAIL：绘制 " + page + " 时窗口被异常关闭（见上方 Error）");
                    yield break;
                }
            }

            // 最后一站：有存档编辑器就停在它（标签页自动轮播），没有就停在总览
            IDdenModule editor = DdenHub.Find("saveeditor");
            if (editor != null)
            {
                _page = "saveeditor";
                InvokeModuleMethod("saveeditor", "SmokeLoad");
                Log.Info("[UITEST] 停留在存档编辑页 6 秒（标签页自动轮播）");
                yield return new WaitForSecondsRealtime(6f);

                // 停在“肢体/人体图”页，方便核对图形化肢体（不自动关闭，按 F11 关）
                InvokeModuleMethod("saveeditor", "SmokeLimb");
                Log.Info("[UITEST] PASS：所有页面绘制完成，无异常；现停留在“肢体 · 人体图”，按热键关闭。");
            }
            else
            {
                _page = "overview";
                Log.Info("[UITEST] PASS：所有页面绘制完成，无异常（存档编辑器未部署，跳过其页面）；现停留在总览，按热键关闭。");
            }
            try { File.Delete(UiTestMarker); } catch { /* ignored */ }
            yield break;
        }

        /// <summary>跨程序集调用模块的可选方法（不硬引用模块 dll）。</summary>
        private void InvokeModuleMethod(string moduleId, string method)
        {
            try
            {
                IDdenModule module = DdenHub.Find(moduleId);
                if (module == null) return;
                System.Reflection.MethodInfo mi = module.GetType().GetMethod(method,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                mi?.Invoke(module, null);
            }
            catch (Exception ex)
            {
                Log.Debug($"调用 {moduleId}.{method} 失败：{ex.Message}");
            }
        }

        private void OnDestroy()
        {
            ReleaseScrollSkin();
            DDEN.Shared.Log.UnregisterSink(Guid);
            DdenHub.OpenRequested -= OnOpenRequested;
            DdenLocalization.Changed -= OnLanguageChanged;
        }

        private void OnOpenRequested(string id)
        {
            _page = string.IsNullOrEmpty(id) ? "overview" : id;
            _visible = true;
        }

        private void TryRegisterConsoleCommands()
        {
            try
            {
                if (Reflect.Type("CUCoreLib.Registries.ConsoleCommandRegistry") == null) return;
                if (!Compat.ConsoleHasCommand("dden"))
                {
                    CUCoreLib.Registries.ConsoleCommandRegistry.Register("dden",
                        "打开 DDEN 管理器。", (string[] args) => Toggle());
                }
            }
            catch (Exception ex)
            {
                Log.Debug("注册控制台指令 dden 失败：" + ex.Message);
            }
        }

        public void Toggle()
        {
            _visible = !_visible;
            if (_visible && CfgScanOnStart.Value)
            {
                try { Compat.Rescan(); } catch { /* ignored */ }
            }
        }

        private void Update()
        {
            try
            {
                bool capturing = KeyCapture.Active;
                KeyCapture.Tick();
                if (capturing || KeyCapture.Active) _hotkeyCaptureFrame = Time.frameCount;
                bool focused = Application.isFocused;
                _hotkeyInput.ObserveHeld(focused && _effectiveKey != KeyCode.None && HotkeyHeld(_effectiveKey), focused);
                if (focused && _effectiveKey != KeyCode.None && UnityInput.Current.GetKeyDown(_effectiveKey)
                    && _hotkeyInput.TryTrigger(CfgToggleKey.Value, _effectiveKey, HotkeyHeld,
                        _hotkeyCaptureFrame == Time.frameCount, Time.frameCount, Time.realtimeSinceStartupAsDouble, freshPress: true))
                {
                    Toggle();
                    Log.Info("[Hotkey] polling: " + _effectiveKey + "; visible=" + _visible);
                }
                if (_visible && Input.GetKeyDown(KeyCode.Escape)) _visible = false;
                UpdateBlocker();
            }
            catch (Exception ex)
            {
                Log.Exception(ex, "Update");
            }
        }

        /// <summary>面板打开时挂 uGUI 模态遮罩（吃掉点击），关闭时撤掉。</summary>
        private void UpdateBlocker()
        {
            bool want = _visible && CfgModalBlocker.Value;
            DdenHub.SetPanelVisible("hub", _visible);
            if (want) DdenBlocker.Show(CfgBlockerDim.Value);
            else DdenBlocker.Hide();

            if (want != _modalActive)
            {
                _modalActive = want;
                Log.Debug(want ? "面板已显示：挂上模态遮罩（游戏 UI 点击被吃掉）" : "面板已关闭：撤掉模态遮罩");
            }
        }

        private void OnGUI()
        {
            HandleHotkeyEvent();
            // 主界面醒目提示（2026-11 用户口径）：版本没核对上又没被忽略时，面板关着也要一直提醒。
            DrawEnvWarning();
            DrawModuleVersionWarning();

            if (!_visible) return;
            Matrix4x4 old = GUI.matrix; int oldDepth = GUI.depth; GUISkin oldSkin = GUI.skin;
            try
            {
                float scale = Mathf.Clamp(CfgScale.Value, 0.75f, 2f);
                GUI.depth = -1000;   // 画在别的模组窗口之上
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

                float w = Screen.width / scale;
                float h = Screen.height / scale;
                _rect.width = Mathf.Min(_rect.width, w - 20f);
                _rect.height = Mathf.Min(_rect.height, h - 20f);
                _rect.x = Mathf.Clamp(_rect.x, 0f, Mathf.Max(0f, w - _rect.width));
                _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, h - _rect.height));

                // 用无皮肤窗口：标题栏/边框全部自己画，避免 Unity 默认窗框压住第一行文字
                GUI.skin = ScrollSkin(oldSkin);
                _rect = GUI.Window(WindowId, _rect, DrawWindow, GUIContent.none, GUIStyle.none);
                // GUI.matrix 已按 scale 放大，换算回屏幕坐标供点击拦截判断
                PanelScreenRect = new Rect(_rect.x * scale, _rect.y * scale, _rect.width * scale, _rect.height * scale);
            }
            catch (Exception ex)
            {
                Log.Exception(ex, "OnGUI");
                _visible = false;
                PanelScreenRect = new Rect(0f, 0f, 0f, 0f);
            }
            finally { GUI.skin = oldSkin; GUI.matrix = old; GUI.depth = oldDepth; }
        }

        private void HandleHotkeyEvent()
        {
            try
            {
                Event current = Event.current;
                if (!Application.isFocused || current == null || _effectiveKey == KeyCode.None || current.keyCode != _effectiveKey) return;
                if (current.rawType == EventType.KeyUp) { _hotkeyInput.Release(); return; }
                if (current.type != EventType.KeyDown) return;
                // 只认「这一帧物理上真按下了」的键。OnGUI 会收到系统/引擎合成的 F11
                // （全屏、最大化、窗口获得焦点）KeyDown；单看事件会把面板误打开，
                // 面板一开会挂模态遮罩并拦主菜单按钮 → 表现为「卡在开始画面点不动」。
                if (!UnityInput.Current.GetKeyDown(_effectiveKey)) { _hotkeyInput.Release(); return; }
                bool triggered = _hotkeyInput.TryTrigger(CfgToggleKey.Value, current.keyCode, HotkeyHeld,
                    KeyCapture.Active || _hotkeyCaptureFrame == Time.frameCount, Time.frameCount, Time.realtimeSinceStartupAsDouble);
                if (triggered)
                {
                    Toggle(); UpdateBlocker();
                    Log.Info("[Hotkey] GUI event fallback: " + _effectiveKey + "; visible=" + _visible);
                }
                if (_hotkeyInput.HandledPress) current.Use();
            }
            catch (Exception ex) { Log.Exception(ex, "Hotkey event"); }
        }

        /// <summary>
        /// 主界面 / 世界里的醒目提示条：`DDEN未校对此环境版本兼容性，需要打开面板处理！`
        /// 只在“版本没核对上 + 用户没打开忽略”时出现；面板打开后由总览里的红色卡片接手。
        /// </summary>
        private void DrawLanguageSelector(Rect r)
        {
            if (DdenUI.Button(new Rect(r.x, r.y, 84, r.height), "简体中文", !ManagerText.IsEnglish)) CfgLanguage.Value = ManagerLanguage.Chinese;
            if (DdenUI.Button(new Rect(r.x + 88, r.y, 86, r.height), "English", ManagerText.IsEnglish)) CfgLanguage.Value = ManagerLanguage.English;
            DdenUI.Hover(r, T("language.label"));
        }
        private static string DisplayVersion(string raw) => raw == "未知" ? T("value.unknown")
            : raw == "未安装联机组件" ? T("value.noMP") : raw;
        private static string EnvironmentReason() => T("env.reason", DisplayVersion(DdenGate.GameVersion), DisplayVersion(DdenGate.MpVersion), DdenGate.ExpectedMp);
        private static string CompatibilityNote(string raw) => ManagerText.CompatibilityNote(raw);
        private static string CompatibilityVersion(string raw) => ManagerText.CompatibilityVersion(raw);
        private static string CompatibilityLevel(CompatLevel level)
        {
            switch (level)
            {
                case CompatLevel.Ok: return "<color=#8cd97c>" + T("compat.ok") + "</color>";
                case CompatLevel.Info: return "<color=#9ad>" + T("compat.info") + "</color>";
                case CompatLevel.Warn: return "<color=#f0a>" + T("compat.warn") + "</color>";
                default: return "<color=#f66>" + T("compat.problem") + "</color>";
            }
        }
        private static string CompatibilityHeadline()
        {
            int problems = Compat.Rows.Count(row => row.Level == CompatLevel.Problem);
            int warnings = Compat.Rows.Count(row => row.Level == CompatLevel.Warn);
            if (problems > 0) return "<color=#f66>" + T("compat.conflicts", problems, warnings) + "</color>";
            if (warnings > 0) return "<color=#f0a>" + T("compat.warnings", warnings) + "</color>";
            return "<color=#8cd97c>" + T("compat.none") + "</color>";
        }
        private void DrawEnvWarning()
        {
            if (CfgIgnoreEnv.Value || DdenGate.VersionOk || !DdenGate.HasParticipants) return;
            Matrix4x4 old = GUI.matrix; int oldDepth = GUI.depth;
            try
            {
                DdenGate.Probe();
                float scale = Mathf.Clamp(CfgScale.Value, .75f, 2f);
                GUI.depth = -1100;
                GUI.matrix = Matrix4x4.identity;
                float viewport = Screen.width / scale;
                float width = Mathf.Min(660f, Mathf.Max(1f, viewport - 16f));
                var logical = new Rect((viewport - width) / 2, 12, width, 46);
                var box = ScreenNoticeStyle.Pixels(logical, scale);
                var title = ScreenNoticeStyle.FontAt(DdenUI.Row, scale);
                var detail = ScreenNoticeStyle.FontAt(DdenUI.Sub, scale);
                DdenUI.Fill(box, new Color(.45f, .05f, .05f, .94f)); DdenUI.Frame(box, DdenUI.Bad);
                var titleRect = ScreenNoticeStyle.Pixels(new Rect(logical.x + 10, logical.y + 4, width - 20, 20), scale);
                var detailRect = ScreenNoticeStyle.Pixels(new Rect(logical.x + 10, logical.y + 24, width - 20, 18), scale);
                GUI.Label(titleRect, "<b>" + T("env.notice") + "</b>", title);
                GUI.Label(detailRect, DdenUI.ElideToWidth(T("env.open", EnvironmentReason(), CfgToggleKey.Value.MainKey), detailRect.width, detail), detail);
            }
            catch (Exception ex) { Log.Debug("版本提示条绘制失败：" + ex.Message); }
            finally { GUI.matrix = old; GUI.depth = oldDepth; }
        }

        private void DrawWindow(int id)
        {
            if (_languageChanged)
            {
                _sideScroll = _compatScroll = _configScroll = _configSoloScroll = _extScroll = _overviewScroll = Vector2.zero;
                _languageChanged = false;
            }
            DdenUI.BeginFrame();
            DdenUI.Fill(new Rect(0, 0, _rect.width, _rect.height), DdenUI.Bg);

            // 顶部标题条
            Rect header = new Rect(0, 0, _rect.width, 36f);
            DdenUI.Fill(header, DdenUI.Panel);
            DdenUI.Fill(new Rect(0, header.yMax - 1f, header.width, 1f), DdenUI.AccentDim);
            Texture2D logo = Logo;
            if (logo != null) DdenUI.DrawTex(new Rect(9f, 7f, 22f, 22f), logo);   // 16×16 放大到 22（Point 过滤，硬像素）
            GUI.Label(new Rect(logo != null ? 37f : 12f, 6, 300, 24), T("window.title") + "  <size=10>" + Info.Metadata.Version + "</size>", DdenUI.Title);
            GUI.Label(new Rect(340, 9, Mathf.Max(0, _rect.width - 570), 20), CompatibilityHeadline(), DdenUI.Sub);
            DrawLanguageSelector(new Rect(_rect.width - 216, 8, 174, 20));
            if (DdenUI.Button(new Rect(_rect.width - 30f, 8f, 22f, 20f), "×", false)) _visible = false;

            // 侧边栏
            Rect side = new Rect(0, 36f, SidebarWidth, _rect.height - 36f - 24f);
            DdenUI.Fill(side, DdenUI.Panel);
            DrawSidebar(new Rect(side.x + 8f, side.y + 8f, side.width - 16f, side.height - 16f));

            // 内容区
            Rect content = new Rect(SidebarWidth + 10f, 44f, _rect.width - SidebarWidth - 20f, _rect.height - 44f - 28f);
            DrawContent(content);

            // 底栏
            DdenUI.Fill(new Rect(0, _rect.height - 24f, _rect.width, 24f), DdenUI.Panel);
            GUI.Label(new Rect(12, _rect.height - 23f, _rect.width - 24f, 20),
                T("footer", _effectiveKey, CfgScale.Value, DdenHub.Modules.Count), DdenUI.Sub);

            GUI.DragWindow(new Rect(0, 0, _rect.width, 36f));
            DdenUI.DrawTooltip(new Rect(0, 0, _rect.width, _rect.height));
        }

        private void DrawSidebar(Rect area)
        {
            float y = area.y;

            y += NavButton(new Rect(area.x, y, area.width, 28f), "overview", T("nav.overview"));
            y += NavButton(new Rect(area.x, y, area.width, 28f), "compat", T("nav.compat") + "  " + CompatibilityHeadline());
            y += NavButton(new Rect(area.x, y, area.width, 28f), "config", T("nav.config"));
            y += NavButton(new Rect(area.x, y, area.width, 28f), AboutPage, T("nav.about"));
            y += 10f;

            DdenUI.Label(new Rect(area.x, y, area.width, 18f), T("nav.modules"), DdenUI.Sub);
            y += 20f;


            // 模组 + 外部模组一起滚：外部模组（只交配置、没有 IDdenModule 的）也要能单独点开
            float listH = Mathf.Max(24f, area.yMax - y);
            float contentH = (DdenHub.Modules.Count + 1) * 32f;
            if (DdenExternal.Blocks.Count > 0) contentH += 22f + DdenExternal.Blocks.Count * 32f;
            contentH = Mathf.Max(contentH, listH - 2f);

            _sideScroll = DdenUI.BeginScrollView(new Rect(area.x, y, area.width, listH), _sideScroll,
                new Rect(0, 0, area.width - 16f, contentH));
            try
            {
            float sy = 0f;
            var managerRow = new Rect(0, sy, area.width - 16, 30);
            DdenUI.Fill(managerRow, _page == ConfigNavigation.Manager ? DdenUI.AccentDim : DdenUI.PanelAlt);
            DdenUI.Label(new Rect(8, sy + 5, managerRow.width - 16, 20), T("config.manager"), DdenUI.Row);
            if (GUI.Button(managerRow, GUIContent.none, GUIStyle.none)) _page = ConfigNavigation.Manager;
            sy += 32f;
            foreach (IDdenModule module in DdenHub.Modules)
            {
                bool selected = ConfigNavigation.Selected(_page, module.Id);
                var r = new Rect(0, sy, area.width - 16f, 30f);
                DdenUI.Fill(r, selected ? DdenUI.AccentDim : DdenUI.PanelAlt);

                // 状态：总开关关 → “关闭”（灰）；健康度 严重 → 红；有错误 → 黄；正常 → 绿
                bool on = Enabled(module);
                DdenHealth hp = Health(module);
                string dot, state, stateColor;
                if (!on) { dot = "#8a8f96"; state = T("state.off"); stateColor = "#8a8f96"; }
                else if (hp == DdenHealth.Severe) { dot = "#e05a5a"; state = T("state.error") + (HealthNote(module) ?? T("state.stopped")); stateColor = "#e05a5a"; }
                else if (hp == DdenHealth.Warn) { dot = "#e8c15a"; state = T("state.warning") + (HealthNote(module) ?? T("state.errors")); stateColor = "#e8c15a"; }
                else if (!module.Ready) { dot = "#f0a"; state = module.Summary ?? T("state.degraded"); stateColor = "#f0a"; }
                else { dot = "#8cd97c"; state = module.Summary ?? string.Empty; stateColor = "#89a"; }

                DdenUI.Label(new Rect(r.x + 8f, r.y + 4f, r.width - 20f, 16f),
                    "<color=" + dot + ">●</color> " + (on ? ModuleName(module) : "<color=#9aa>»</color> " + ModuleName(module)), DdenUI.Row);
                DdenUI.Label(new Rect(r.x + 8f, r.y + 17f, r.width - 20f, 12f),
                    "<color=" + stateColor + ">" + state + "</color>", DdenUI.Small);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) _page = module.Id;
                sy += 32f;
            }

            if (DdenExternal.Blocks.Count > 0)
            {
                DdenUI.Label(new Rect(0, sy, area.width - 16f, 18f), T("nav.external"), DdenUI.Sub);
                sy += 22f;

                for (int i = 0; i < DdenExternal.Blocks.Count; i++)
                {
                    DdenExternal.Block b = DdenExternal.Blocks[i];
                    string page = "ext:" + i;
                    bool selected = _page == page || _page == "extconfig:" + i;
                    var r = new Rect(0, sy, area.width - 16f, 30f);
                    DdenUI.Fill(r, selected ? DdenUI.AccentDim : DdenUI.PanelAlt);
                    DdenUI.Label(new Rect(r.x + 8f, r.y + 4f, r.width - 20f, 16f),
                        "<color=#89a>◇</color> " + ExternalText(b, b.Title ?? b.Owner ?? T("external.default")), DdenUI.Row);
                    DdenUI.Label(new Rect(r.x + 8f, r.y + 17f, r.width - 20f, 12f),
                        string.IsNullOrEmpty(b.CurrentSummary) ? (b.Owner ?? string.Empty) : ExternalText(b, b.CurrentSummary), DdenUI.Small);
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none)) _page = b.Draw != null ? page : "extconfig:" + i;
                    sy += 32f;
                }
            }

            }
            finally { DdenUI.EndScrollView(); }
        }

        private float NavButton(Rect r, string page, string label)
        {
            bool selected = _page == page;
            DdenUI.Fill(r, selected ? DdenUI.AccentDim : DdenUI.PanelAlt);
            // Keep rich status tags intact; the original style clips rich labels within the navigation row.
            string caption = label.IndexOf('<') >= 0 ? label : DdenUI.ElideToWidth(label, r.width - 12f, DdenUI.Row);
            DdenUI.Label(new Rect(r.x + 8f, r.y + 5f, r.width - 12f, 18f), caption, DdenUI.Row);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) _page = page;
            return 30f;
        }

        private void DrawContent(Rect area)
        {
            DdenUI.Fill(area, DdenUI.PanelAlt);
            DdenUI.Frame(area, DdenUI.AccentDim);

            Rect inner = new Rect(area.x + 10f, area.y + 8f, area.width - 20f, area.height - 16f);
            switch (_page)
            {
                case "overview": DrawOverview(inner); break;
                case "compat": DrawCompat(inner); break;
                case "config": DrawAllConfig(inner); break;
                case AboutPage: DrawAbout(inner); break;
                default:
                    // ★ “单独看某个模组的配置”走的是页面名 "config:<模块id>"。
                    //   这里原来没有这一支 → 落进 default 后又 DdenHub.Find("config:mpfix") = null → 回到总览，
                    //   表现就是“点了没反应”（三个入口全都这样：总览的【配置】、模块页的【配置】、全部配置里的【单独看】）。
                    if (_page != null && _page.StartsWith("config:", StringComparison.Ordinal))
                    {
                        DrawAllConfig(inner);
                        break;
                    }
                    if (_page != null && _page.StartsWith("ext:", StringComparison.Ordinal))
                    {
                        DrawExternalPage(inner, _page.Substring(4));
                        break;
                    }
                    if (_page != null && _page.StartsWith("extconfig:", StringComparison.Ordinal))
                    {
                        DrawExternalPage(inner, _page.Substring(10), true);
                        break;
                    }
                    IDdenModule module = DdenHub.Find(_page);
                    if (module == null) DrawOverview(inner);
                    else DrawModule(inner, module);
                    break;
            }
        }

        /// <summary>模块是否允许编辑配置：实现了 IDdenModuleGate 的按它的说法（总开关/版本闸门），否则一律允许。</summary>
        private static bool Enabled(IDdenModule m)
        {
            var gate = m as IDdenModuleGate;
            return gate == null || gate.ModuleEnabled;
        }

        /// <summary>模块健康度（没实现 IDdenModuleHealth 就当作正常）。</summary>
        private static DdenHealth Health(IDdenModule m)
        {
            var h = m as IDdenModuleHealth;
            return h == null ? DdenHealth.Ok : h.Health;
        }

        /// <summary>主开关的完整键名（没有就不特殊处理）。</summary>
        private static string MasterKey(IDdenModule m)
        {
            var g = m as IDdenModuleGate;
            return g?.MasterKey;
        }

        private static string HealthNote(IDdenModule m)
        {
            var h = m as IDdenModuleHealth;
            return h?.HealthNote;
        }

        /// <summary>按模块 id 查门控（外部模组块只有 id 时用；查不到就当作允许）。</summary>
        private static bool ModuleEnabled(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            IDdenModule m = DdenHub.Find(id);
            return m == null || Enabled(m);
        }

        private void DrawOverview(Rect area)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 20f), T("nav.overview"), DdenUI.Title);
            GUI.Label(new Rect(area.x, area.y + 22f, area.width, 18f),
                T("overview.description"), DdenUI.Sub);

            DdenGate.Probe();
            var viewport = new Rect(area.x, area.y + 48, area.width, Mathf.Max(1, area.height - 48));
            float contentHeight = (DdenGate.Blocked ? 72 : 38) + DdenHub.Modules.Count * OverviewCardStyle.ModuleStep + DdenExternal.Blocks.Count * OverviewCardStyle.UtilityStep
                + OverviewCardStyle.UtilityStep + 38 + Math.Min(8, Compat.Rows.Count) * 16;
            _overviewScroll = DdenUI.BeginScrollView(viewport, _overviewScroll, new Rect(0, 0, viewport.width - 18, Mathf.Max(viewport.height, contentHeight)));
            try
            {
            area = new Rect(0, 0, viewport.width - 18, Mathf.Max(viewport.height, contentHeight));
            float y = 0;

            // ===== 环境版本核对（2026-11 用户口径：默认关、做得明显）=====
            DdenGate.Probe();
            if (DdenGate.Blocked)
            {
                var warn = new Rect(area.x, y, area.width, 64f);
                DdenUI.Fill(warn, new Color(0.42f, 0.06f, 0.06f, 0.92f));
                DdenUI.Frame(warn, DdenUI.Bad);
                DdenUI.Label(new Rect(warn.x + 10f, warn.y + 6f, warn.width - 20f, 20f),
                    "<b>" + T("env.notice") + "</b>", DdenUI.Row);
                DdenUI.Label(new Rect(warn.x + 10f, warn.y + 28f, warn.width - 240f, 30f),
                    T("env.enable", EnvironmentReason()), DdenUI.Wrap);
                if (DdenUI.Button(new Rect(warn.xMax - 224f, warn.y + 18f, 214f, 28f), T("env.ignore"), true))
                {
                    CfgIgnoreEnv.Value = true;
                }
                y += 72f;
            }
            else
            {
                var ok = new Rect(area.x, y, area.width, 30f);
                DdenUI.Fill(ok, new Color(0.10f, 0.20f, 0.10f, 0.75f));
                DdenUI.Frame(ok, DdenUI.Good);
                DdenUI.Label(new Rect(ok.x + 10f, ok.y + 5f, ok.width - 260f, 20f),
                    T("env.verified", DisplayVersion(DdenGate.GameVersion), DisplayVersion(DdenGate.MpVersion)), DdenUI.Row);
                bool ignore = DdenUI.CheckBoxLabeled(new Rect(ok.xMax - 250f, ok.y + 6f, 240f, 18f),
                    CfgIgnoreEnv.Value, T("env.ignore"));
                if (ignore != CfgIgnoreEnv.Value) CfgIgnoreEnv.Value = ignore;
                y += 38f;
            }

            foreach (IDdenModule module in DdenHub.Modules)
            {
                var card = new Rect(area.x, y, area.width, OverviewCardStyle.ModuleHeight);
                bool cardOn = Enabled(module);
                DdenHealth cardHp = Health(module);
                bool ready = module.Ready;
                var cardActivity = OverviewCardStyle.State(ModuleVersionCatalog.Check(module), ready, cardOn, ModuleRunning(module), cardHp);
                string summary = module.Summary ?? "";
                string cardState = !cardOn ? T("state.off")
                    : cardHp == DdenHealth.Severe ? T("state.error") + (HealthNote(module) ?? T("state.stopped"))
                    : cardHp == DdenHealth.Warn ? T("state.warning") + (HealthNote(module) ?? T("state.errors"))
                    : CardActivityText(cardActivity);
                if (!string.IsNullOrEmpty(summary)) cardState += " · " + summary;

                DdenUI.Fill(card, DdenUI.Panel);
                DdenUI.Frame(card, DdenUI.AccentDim);
                DrawCardLine(card, cardActivity);
                DdenUI.Label(new Rect(card.x + 10f, card.y + 9f, card.width - 200f, 18f),
                    ModuleName(module) + $"  <size=10><color=#89a>{module.Version}</color></size>", DdenUI.Row);
                DdenUI.Label(new Rect(card.x + 10f, card.y + 29f, card.width - 200f, 16f), cardState, DdenUI.Sub);
                if (DdenUI.Button(new Rect(card.xMax - 180f, card.y + 14f, 90f, 26f), T("action.open"), true)) _page = module.Id;
                if (DdenUI.Button(new Rect(card.xMax - 84f, card.y + 14f, 74f, 26f), T("action.config"))) _page = "config:" + module.Id;
                DescribeModuleCard(card, module, cardActivity, summary, ready, cardHp);
                y += OverviewCardStyle.ModuleStep;
            }

            var managerCard = new Rect(area.x, y, area.width, OverviewCardStyle.UtilityHeight);
            var managerActivity = GetManagerCardState();
            DdenUI.Fill(managerCard, DdenUI.Panel);
            DdenUI.Frame(managerCard, DdenUI.AccentDim);
            DrawCardLine(managerCard, managerActivity);
            DdenUI.Label(new Rect(managerCard.x + 10, managerCard.y + 7, managerCard.width - 110, 18), T("config.manager") + "  <size=10><color=#89a>" + Info.Metadata.Version + "</color></size>", DdenUI.Row);
            DdenUI.Label(new Rect(managerCard.x + 10, managerCard.y + 27, managerCard.width - 110, 16), CardActivityText(managerActivity), DdenUI.Sub);
            if (DdenUI.Button(new Rect(managerCard.xMax - 84, managerCard.y + 12, 74, 26), T("action.config"))) _page = ConfigNavigation.Manager;
            if (CardHovered(managerCard))
            {
                string managerDetails = T("versions.managerShared", Info.Metadata.Version, DdenApi.SharedVersion, DdenApi.CurrentVersion)
                + "\n" + T("versions.installed", Info.Metadata.Version, ModuleVersionCatalog.ManagerRelease)
                + "\n" + T("versions.sharedStatus", ModuleVersionCatalog.SharedRelease, ReleaseText(DdenVersionPolicy.CompareRelease(DdenApi.SharedVersion, ModuleVersionCatalog.SharedRelease)));
                if (DdenApi.CurrentVersion != ModuleVersionCatalog.SupportedApi) managerDetails += "\n" + T("versions.apiMismatch", ModuleVersionCatalog.SupportedApi, DdenApi.CurrentVersion);
                DdenUI.Hover(managerCard, managerDetails + "\n" + T("versions.localCatalog"));
            }
            y += OverviewCardStyle.UtilityStep;

            // 外部模组（只交配置、没有 IDdenModule 的）：也给一张卡，点进去就是它自己的页
            for (int i = 0; i < DdenExternal.Blocks.Count; i++)
            {
                DdenExternal.Block b = DdenExternal.Blocks[i];
                var card = new Rect(area.x, y, area.width, OverviewCardStyle.UtilityHeight);
                DdenUI.Fill(card, DdenUI.Panel);
                DdenUI.Frame(card, DdenUI.AccentDim);
                DrawCardLine(card, OverviewCardState.Loaded);
                DdenUI.Label(new Rect(card.x + 10f, card.y + 7f, card.width - 200f, 18f),
                    "<color=#89a>" + T("external.prefix") + " </color>" + ExternalText(b, b.Title ?? b.Owner ?? T("external.default")), DdenUI.Row);
                DdenUI.Label(new Rect(card.x + 10f, card.y + 27f, card.width - 200f, 16f),
                    string.IsNullOrEmpty(b.CurrentSummary) ? T("external.description") : ExternalText(b, b.CurrentSummary), DdenUI.Sub);
                if (b.Draw != null && DdenUI.Button(new Rect(card.xMax - 180f, card.y + 11f, 90f, 26f), T("action.open"))) _page = "ext:" + i;
                if (DdenUI.Button(new Rect(card.xMax - 84f, card.y + 11f, 74f, 26f), T("action.config"), true)) _page = "extconfig:" + i;
                if (CardHovered(card)) DdenUI.Hover(card, ExternalText(b, b.Title ?? b.Owner) + "\n" + T("cards.loaded") + "\n" + ExternalText(b, b.CurrentSummary) + "\n" + T("versions.release.NotChecked"));
                y += OverviewCardStyle.UtilityStep;
            }

            if (y + 60f < area.yMax)
            {
                GUI.Label(new Rect(area.x, y + 6f, area.width, 18f), T("compat.summary"), DdenUI.Sub);
                float ry = y + 26f;
                foreach (CompatRow row in Compat.Rows.Take(8))
                {
                    GUI.Label(new Rect(area.x, ry, area.width, 16f),
                        $"{CompatibilityLevel(row.Level)}  {row.Name}  <color=#89a>{CompatibilityVersion(row.Version)}</color>  {CompatibilityNote(row.Note)}", DdenUI.Sub);
                    ry += 18f;
                }
            }
            }
            finally { DdenUI.EndScrollView(); }
        }

        private void DrawCompat(Rect area)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 20f), T("nav.compat"), DdenUI.Title);

            if (DdenUI.Button(new Rect(area.xMax - 100f, area.y, 100f, 24f), T("action.rescan"), true))
            {
                try { Compat.Rescan(); } catch (Exception ex) { Log.Exception(ex, "Rescan"); }
            }

            Rect list = new Rect(area.x, area.y + 30f, area.width, area.height - 30f);
            float rowH = 34f;
            float total = Mathf.Max(list.height, Compat.Rows.Count * rowH + 20f);
            _compatScroll = DdenUI.BeginScrollView(list, _compatScroll, new Rect(0, 0, list.width - 18f, total));
            try
            {

            float y = 0f;
            foreach (CompatRow row in Compat.Rows)
            {
                var r = new Rect(0, y, list.width - 18f, rowH - 4f);
                DdenUI.Fill(r, y % 68f < 34f ? DdenUI.Panel : DdenUI.PanelAlt);
                DdenUI.Label(new Rect(r.x + 6f, r.y + 2f, 250f, 16f), row.Name, DdenUI.Row);
                DdenUI.Label(new Rect(r.x + 6f, r.y + 17f, 250f, 12f), CompatibilityLevel(row.Level), DdenUI.Small);
                DdenUI.Label(new Rect(r.x + 262f, r.y + 2f, r.width - 268f, 14f), CompatibilityVersion(row.Version), DdenUI.Sub);
                DdenUI.Label(new Rect(r.x + 262f, r.y + 15f, r.width - 268f, 14f), CompatibilityNote(row.Note), DdenUI.Sub);
                DdenUI.Hover(r, row.Name + "\n" + CompatibilityLevel(row.Level) + " · " + CompatibilityVersion(row.Version) + "\n" + CompatibilityNote(row.Note));
                y += rowH;
            }
            }
            finally { DdenUI.EndScrollView(); }
        }

        /// <summary>外部模组自己的页：有 DdenDraw 就画自定义页，没有就画它交出来的配置项。</summary>
        private void DrawExternalPage(Rect area, string indexText, bool settingsOnly = false)
        {
            int index;
            if (!int.TryParse(indexText, out index) || index < 0 || index >= DdenExternal.Blocks.Count)
            {
                DrawOverview(area);
                return;
            }

            DdenExternal.Block block = DdenExternal.Blocks[index];
            string key = (settingsOnly ? "settings:" : "page:") + index;
            if (_externalFor != key) { _externalFor = key; _extScroll = Vector2.zero; }
            GUI.Label(new Rect(area.x, area.y, area.width - 220f, 20f),
                DdenUI.ElideToWidth(ExternalText(block, block.Title ?? block.Owner ?? T("external.default")) + (settingsOnly ? " · " + T("action.config") : ""), area.width - 220, DdenUI.Title), DdenUI.Title);
            if (block.Draw != null && DdenUI.Button(new Rect(area.xMax - 208, area.y, 80, 22), settingsOnly ? T("action.functions") : T("action.config")))
            { _page = (settingsOnly ? "ext:" : "extconfig:") + index; return; }
            if (DdenUI.Button(new Rect(area.xMax - 120f, area.y, 120f, 22f), T("action.back")))
            {
                _page = settingsOnly && block.Draw != null ? "ext:" + index : "overview";
                return;
            }

            Rect body = new Rect(area.x, area.y + 26f, area.width, area.height - 26f);

            if (settingsOnly || block.Draw == null)
            {
                // 只交配置、没交页面的：直接把它的配置项画出来（这就是“单独配置页”）
                float h = DdenUI.ConfigListHeight(block.Entries) + 12f;
                _extScroll = DdenUI.BeginScrollView(body, _extScroll,
                    new Rect(0, 0, body.width - 18f, Mathf.Max(body.height, h)));
                try { DdenUI.DrawConfigGrouped(new Rect(0, 0, body.width - 18f, h), block.Entries, true, null, block); }
                finally { DdenUI.EndScrollView(); }
                return;
            }

            try
            {
                block.Draw(body);
            }
            catch (Exception ex)
            {
                Log.Exception(ex, "外部页面绘制失败：" + block.Title);
                DdenUI.Label(body, T("error.external", ""), DdenUI.Wrap);
            }
        }

        private readonly ConfigFolds _configFolds = new ConfigFolds();
        private static string ExternalText(DdenExternal.Block b, string text) => b.Localize(text, DdenLocalization.Language == DdenLanguage.English ? "en" : "zh-CN");
        private static string ExternalFoldKey(DdenExternal.Block b) => "external:" + b.Type?.AssemblyQualifiedName + "/" + b.Owner;

        private bool ConfigHeader(float y, float width, string key, string caption, string route)
        {
            DdenUI.Fill(new Rect(0, y, width, 22), DdenUI.AccentDim);
            bool expanded = _configFolds.Expanded(key);
            var toggle = new Rect(0, y, width - 86, 22);
            GUI.Label(new Rect(6, y + 2, width - 96, 18), (expanded ? "▼ " : "▶ ") + caption, DdenUI.Row);
            if (GUI.Button(toggle, GUIContent.none, GUIStyle.none)) _configFolds.Toggle(key);
            DdenUI.Hover(toggle, T(expanded ? "action.collapse" : "action.expand"));
            if (DdenUI.Button(new Rect(width - 78, y + 2, 70, 18), T("action.separate")))
            { _page = route; return true; }
            return false;
        }

        private void DrawAllConfig(Rect area)
        {
            bool manager = _page == ConfigNavigation.Manager;
            string moduleId = _page.StartsWith("config:", StringComparison.Ordinal) ? _page.Substring(7) : null;
            IDdenModule module = manager ? null : DdenHub.Find(moduleId);
            bool single = manager || module != null;
            GUI.Label(new Rect(area.x, area.y, area.width - 130, 20),
                manager ? T("config.manager") : module == null ? T("config.all") : T("config.title", ModuleName(module)), DdenUI.Title);
            if (single && DdenUI.Button(new Rect(area.xMax - 110, area.y, 110, 22), T("action.back")))
            { _page = ConfigNavigation.Back(module?.Id, module != null); return; }

            if (single)
            {
                string key = manager ? ConfigNavigation.Manager : module.Id;
                float versionHeight = module == null ? 0 : DrawModuleVersionBand(new Rect(area.x, area.y + 26, area.width, area.height - 26), module);
                Rect solo = new Rect(area.x, area.y + 26 + versionHeight, area.width, area.height - 26 - versionHeight);
                if (_soloConfigFor != key) { _soloConfigFor = key; _configSoloScroll = Vector2.zero; }
                bool handled = false;
                if (!manager)
                    try { handled = module.DrawSettings(solo); }
                    catch (Exception ex) { Log.Exception(ex, "DrawSettings(" + module.Id + ")"); DdenUI.Label(solo, T("error.settings", ""), DdenUI.Wrap); handled = true; }
                if (handled) return;
                var entries = (manager ? Config.Entries() : module.ConfigEntries).ToArray();
                float height = DdenUI.ConfigListHeight(entries) + 12;
                _configSoloScroll = DdenUI.BeginScrollView(solo, _configSoloScroll, new Rect(0, 0, solo.width - 18, Mathf.Max(solo.height, height)));
                try
                {
                    if (manager) ManagerConfigUI.Draw(new Rect(0, 0, solo.width - 18, height), entries);
                    else DdenUI.DrawConfigGrouped(new Rect(0, 0, solo.width - 18, height), entries, Enabled(module), MasterKey(module), module as IDdenConfigPolicy);
                }
                finally { DdenUI.EndScrollView(); }
                return;
            }
            _soloConfigFor = null;
            GUI.Label(new Rect(area.x, area.y + 22, area.width, 30), T("config.scope"), DdenUI.Wrap);
            Rect body = new Rect(area.x, area.y + 54, area.width, area.height - 54);
            var modules = DdenHub.Modules.ToArray();
            var externals = DdenExternal.Blocks.ToArray();
            var moduleEntries = modules.Select(m => m.ConfigEntries.ToArray()).ToArray();
            var externalEntries = externals.Select(b => b.Entries.ToArray()).ToArray();
            var ownEntries = Config.Entries().ToArray();
            float total = 12 + _configFolds.Height(ConfigNavigation.Manager, DdenUI.ConfigListHeight(ownEntries));
            for (int i = 0; i < modules.Length; i++) total += _configFolds.Height("module:" + modules[i].Id, DdenUI.ConfigListHeight(moduleEntries[i]));
            for (int i = 0; i < externals.Length; i++) total += _configFolds.Height(ExternalFoldKey(externals[i]), DdenUI.ConfigListHeight(externalEntries[i]));
            float width = body.width - 18;
            _configScroll.y = Mathf.Clamp(_configScroll.y, 0, Mathf.Max(0, total - body.height));
            _configScroll = DdenUI.BeginScrollView(body, _configScroll, new Rect(0, 0, width, Mathf.Max(body.height, total)));
            try
            {
                float y = 0;
                for (int i = 0; i < modules.Length; i++)
                {
                    var m = modules[i]; string key = "module:" + m.Id;
                    if (ConfigHeader(y, width, key, ModuleName(m) + "  ·  " + m.Version + "  ·  " + m.Summary, "config:" + m.Id)) return;
                    y += 26;
                    if (_configFolds.Expanded(key)) y += DdenUI.DrawConfigGrouped(new Rect(0, y, width, 4000), moduleEntries[i], Enabled(m), MasterKey(m), m as IDdenConfigPolicy);
                    y += 10;
                }
                if (ConfigHeader(y, width, ConfigNavigation.Manager, T("config.manager"), ConfigNavigation.Manager)) return;
                y += 26;
                if (_configFolds.Expanded(ConfigNavigation.Manager)) y += ManagerConfigUI.Draw(new Rect(0, y, width, 4000), ownEntries);
                y += 10;
                for (int i = 0; i < externals.Length; i++)
                {
                    var b = externals[i]; string key = ExternalFoldKey(b);
                    if (ConfigHeader(y, width, key, ExternalText(b, b.Title) + "  ·  " + b.Owner, "extconfig:" + i)) return;
                    y += 26;
                    if (_configFolds.Expanded(key)) y += DdenUI.DrawConfigGrouped(new Rect(0, y, width, 4000), externalEntries[i], true, null, b);
                    y += 10;
                }
            }
            finally { DdenUI.EndScrollView(); }
        }

        /// <summary>内嵌像素图标（Resources/dragon_cloud.png，16×16，按 Point 过滤放大）。</summary>
        private Texture2D Logo => _logo ??= LoadLogo();

        /// <summary>
        /// 「关于」页文字：正文与名称都从内嵌的 Resources/about.txt 读（那属于「资源」，不适用 MPL-2.0，
        /// 见仓库根目录 LICENSE-ASSETS）。文件缺失时用这里的兜底，保证界面不会空掉。
        /// </summary>
        private static readonly string[] AboutFallback =
        {
            "DDExcNet",
            "龙域信息交换网络标准",
            "cubstaryow",
            "DDExcNet 是「幼龙云」所属「视界」世界观下的<b>龙域信息交换网络标准</b>。\n" +
            "本仓库是它在《Casualties Unknown》里的落地实现：装备、联机修复、性能分析与实用工具。"
        };

        private static string[] _about;

        private static string[] AboutText => _about ??= LoadAboutText();

        private static string[] LoadAboutText()
        {
            try
            {
                System.Reflection.Assembly asm = typeof(HubPlugin).Assembly;
                string name = null;
                foreach (string n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith(ManagerText.IsEnglish ? "about.en.txt" : "about.txt", StringComparison.OrdinalIgnoreCase)) { name = n; break; }
                }
                if (name == null)
                {
                    Log.Debug("未找到内嵌的 about.txt（csproj 的 EmbeddedResource 掉了？）");
                    return AboutFallback;
                }

                string text;
                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return AboutFallback;
                    using (var reader = new StreamReader(s, System.Text.Encoding.UTF8))
                    {
                        text = reader.ReadToEnd();
                    }
                }

                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in text.Replace("\r", string.Empty).Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim().Replace("\\n", "\n");
                }

                string Pick(string key, string fallback)
                {
                    return map.TryGetValue(key, out string v) && !string.IsNullOrEmpty(v) ? v : fallback;
                }

                Log.Info($"[UI] 关于页文本已加载：{name}（{map.Count} 个字段）");
                return new[]
                {
                    Pick("title", AboutFallback[0]),
                    Pick("subtitle", AboutFallback[1]),
                    Pick("author", AboutFallback[2]),
                    Pick("body", AboutFallback[3])
                };
            }
            catch (Exception ex)
            {
                Log.Debug("读取关于页文本失败：" + ex.Message);
                return AboutFallback;
            }
        }

        private static Texture2D LoadLogo()
        {
            try
            {
                System.Reflection.Assembly asm = typeof(HubPlugin).Assembly;
                string name = null;
                foreach (string n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith("dragon_cloud.png", StringComparison.OrdinalIgnoreCase)) { name = n; break; }
                }
                if (name == null)
                {
                    Log.Debug("未找到内嵌图标 dragon_cloud.png（csproj 的 EmbeddedResource 掉了？）");
                    return null;
                }

                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    var bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = s.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }

                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!tex.LoadImage(bytes)) return null;
                    // ★ Point：像素图放大时保持硬边，Bilinear 会糊成一团
                    tex.filterMode = FilterMode.Point;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    Log.Info($"[UI] 内嵌图标已加载：{tex.width}×{tex.height}（Point 过滤，按整数倍放大用）");
                    return tex;
                }
            }
            catch (Exception ex)
            {
                Log.Debug("加载内嵌图标失败：" + ex.Message);
                return null;
            }
        }

        /// <summary>关于页：DDExcNet 是什么、作者、本仓库组成。</summary>
        private Vector2 _aboutScroll;
        private void DrawAbout(Rect area)
        {
            float contentHeight = 280 + (ModuleVersionCatalog.KnownIds.Count + DdenHub.Modules.Count(m => ModuleVersionCatalog.Latest(m.Id) == null) + 2) * 22;
            _aboutScroll = DdenUI.BeginScrollView(area, _aboutScroll, new Rect(0, 0, Mathf.Max(1, area.width - 20), Mathf.Max(area.height, contentHeight)));
            try { DrawAboutContent(new Rect(0, 0, Mathf.Max(1, area.width - 20), contentHeight)); }
            finally { DdenUI.EndScrollView(); }
        }
        private void DrawAboutContent(Rect area)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 20f), T("nav.about"), DdenUI.Title);

            float top = area.y + 28f;
            const float logoSize = 132f;
            var logoBox = new Rect(area.x, top, logoSize, logoSize);
            DdenUI.Fill(logoBox, DdenUI.Panel);
            DdenUI.Frame(logoBox, DdenUI.AccentDim);
            Texture2D logo = Logo;
            if (logo != null) DdenUI.DrawTex(new Rect(logoBox.x + 2f, logoBox.y + 2f, logoSize - 4f, logoSize - 4f), logo);
            else GUI.Label(logoBox, "DDEN", DdenUI.TabStyle);

            float x = logoBox.xMax + 18f;
            float w = Mathf.Max(120f, area.xMax - x);
            float y = top;

            string[] about = AboutText;
            GUI.Label(new Rect(x, y, w, 30f), "<size=22><b>" + about[0] + "</b></size>", DdenUI.Title);
            y += 32f;
            GUI.Label(new Rect(x, y, w, 18f), about[1], DdenUI.Sub);
            y += 20f;
            GUI.Label(new Rect(x, y, w, 18f), T("about.author", about[2]), DdenUI.Row);
            y += 24f;
            GUI.Label(new Rect(x, y, w, 76f), about[3], DdenUI.Wrap);

            float ly = top + logoSize + 18f;
            DdenUI.Section(new Rect(area.x, ly, area.width, 18f), T("about.components"));
            ly += 26f;

            var rows = new List<(string name, string ver, string note)>
            {
                (T("module.manager"), ModuleVersionCatalog.ManagerRelease, T("about.manager")),
                (T("module.shared"), DdenApi.SharedVersion, T("about.shared"))
            };
            foreach (string id in ModuleVersionCatalog.KnownIds)
            {
                var module = DdenHub.Find(id);
                rows.Add((ManagerText.ModuleName(id, id), SafeModuleVersion(module), AboutModuleNote(id)));
            }
            foreach (var module in DdenHub.Modules)
                if (ModuleVersionCatalog.Latest(module.Id) == null) rows.Add((VersionModuleName(module), SafeModuleVersion(module), ""));

            foreach ((string name, string ver, string note) in rows)
            {
                DdenUI.Fill(new Rect(area.x, ly, area.width, 20f), DdenUI.Panel);
                DdenUI.Label(new Rect(area.x + 6f, ly + 1f, 170f, 18f), name, DdenUI.Row);
                DdenUI.Label(new Rect(area.x + 180f, ly + 1f, 90f, 18f), "<color=#89a>" + ver + "</color>", DdenUI.Row);
                DdenUI.Label(new Rect(area.x + 274f, ly + 1f, Mathf.Max(0f, area.width - 280f), 18f), note, DdenUI.Sub);
                ly += 22f;
            }

            ly += 8f;
            GUI.Label(new Rect(area.x, ly, area.width, 18f),
                T("compat.about", CompatibilityHeadline()), DdenUI.Sub);
        }

        private static string SafeModuleVersion(IDdenModule module)
        {
            if (module == null) return T("value.notInstalled");
            try { return module.Version; } catch { return T("value.unknown"); }
        }
        private static string AboutModuleNote(string id) => ManagerText.Get("about." + id);
        private static string ModuleVersion(string id)
        {
            IDdenModule module = DdenHub.Find(id);
            return module?.Version;
        }

        private void DrawModule(Rect area, IDdenModule module)
        {
            GUI.Label(new Rect(area.x, area.y, area.width - 160f, 20f), ModuleName(module) + " <size=10>" + module.Version + "</size>", DdenUI.Title);
            DdenUI.Hover(new Rect(area.x, area.y, area.width - 160, 20), VersionText(module).Details);
            if (DdenUI.Button(new Rect(area.xMax - 150f, area.y, 70f, 22f), T("action.config")))
            {
                _page = "config:" + module.Id;
            }
            if (DdenUI.Button(new Rect(area.xMax - 74f, area.y, 74f, 22f), T("nav.overview")))
            {
                _page = "overview";
            }

            float versionHeight = DrawModuleVersionBand(new Rect(area.x, area.y + 26, area.width, area.height - 26), module, true);
            Rect page = new Rect(area.x, area.y + 26f + versionHeight, area.width, area.height - 26f - versionHeight);
            try
            {
                module.DrawPage(page);
            }
            catch (Exception ex)
            {
                Log.Exception(ex, "DrawPage(" + module.Id + ")");
                DdenUI.Label(page, T("error.page", ""), DdenUI.Wrap);
            }
        }

        // ===== 窗口位置记忆 =====

        private static Rect LoadRect()
        {
            var r = new Rect(80f, 70f, 1180f, 760f);
            try
            {
                r.x = PlayerPrefs.GetFloat("DDEN.Hub.X", r.x);
                r.y = PlayerPrefs.GetFloat("DDEN.Hub.Y", r.y);
                r.width = PlayerPrefs.GetFloat("DDEN.Hub.W", r.width);
                r.height = PlayerPrefs.GetFloat("DDEN.Hub.H", r.height);
            }
            catch { /* ignored */ }
            return r;
        }

        private void OnDisable()
        {
            try
            {
                DdenBlocker.Hide();
                PlayerPrefs.SetFloat("DDEN.Hub.X", _rect.x);
                PlayerPrefs.SetFloat("DDEN.Hub.Y", _rect.y);
                PlayerPrefs.SetFloat("DDEN.Hub.W", _rect.width);
                PlayerPrefs.SetFloat("DDEN.Hub.H", _rect.height);
                PlayerPrefs.Save();
            }
            catch { /* ignored */ }
        }
    }
}
