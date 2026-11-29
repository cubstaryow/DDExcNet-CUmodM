using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using DDEN.Shared;
using Newtonsoft.Json;
using UnityEngine;
using static DDEN.NetPerfTracker.Enhanced.ModuleText;

namespace DDEN.NetPerfTracker.Enhanced
{
    [BepInPlugin(Guid, "DDEN NetPerfTracker Enhanced", "0.2.2")]
    [BepInDependency("com.dden.perf", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class EnhancedPlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion, IDdenModuleGate, IDdenModuleActivity, IDdenModuleHealth
    {
        public const string Guid = "com.dden.perfdeep";
        internal static EnhancedPlugin Instance;
        internal readonly DeepHooks Hooks = new DeepHooks();
        internal ConfigEntry<bool> EnabledEntry;
        internal ConfigEntry<bool> PeerTimingEntry;
        private Func<bool> _captureGate;
        private bool _lastWanted, _lastPeerTiming;
        private Vector2 _pageScroll;
        private LogChannel _log;
        private float _nextResolve;
        private float _nextBoundaryCheck;
        private RenderedFrameLoop _frameLoop;
        private string _frameStatus = "disabled";
        public string Id => "perfdeep";
        public string DisplayName => L("性能跟踪器增强");
        public string Version => "0.2.2-alpha";
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.1.0";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.0.1";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public bool Ready => _captureGate != null && Mp.TogetherReady;
        public bool ModuleEnabled => EnabledEntry != null && EnabledEntry.Value;
        public bool IsRunning => Hooks.Active;
        public string MasterKey => "诊断/启用深层计时";
        public string Summary => _frameStatus == "boundary_cleanup_failed" || Hooks.Status == "unpatch_failed" ? L("计时未能停止，请重启游戏")
            : _frameStatus.StartsWith("boundary_") ? L("计时方法不可用")
            : Hooks.Status == "unavailable" ? L("计时方法不可用") : Hooks.Status == "partial" ? L("部分方法可用")
            : Hooks.Active ? L("正在细分计时") : ModuleEnabled ? L("等待性能采样与Together探针") : L("深层计时已关闭");
        public DdenHealth Health => _frameStatus.StartsWith("boundary_") || Hooks.Status == "unpatch_failed" || Hooks.Status == "unavailable" || Hooks.Status == "partial" ? DdenHealth.Warn : DdenHealth.Ok;
        public string HealthNote => Health == DdenHealth.Warn ? Summary : "";
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Entries();
        private void Awake()
        {
            Instance = this;
            _log = DDEN.Shared.Log.For(Logger, "PerfEnhanced");
            ConfigMigration.Retire(Config, "UI/StandaloneKey");
            DdenLocalization.Register(Config, ModuleText.Catalog);
            EnabledEntry = Config.Bind("诊断", "启用深层计时", false,
                "细分联机与物体更新耗时；需要启用性能采样和Together探针。默认关闭。");
            PeerTimingEntry = Config.Bind("诊断", "启用客机负担计时", false,
                "额外记录人数相关更新、状态构造、LZ4编码和Steam发送调用耗时。需要深层计时、性能采样与Together探针，默认关闭。");
            DdenDocs.AddStructured("诊断", "启用深层计时", "细分Together调用组耗时。", "定位主机人数相关开销与客机退场后的卡顿。",
                "仅增加计时；保留原方法及异常。暂停采样、关闭Together探针或此开关时撤下本模块的钩子。", true,
                DdenPerformanceImpact.Medium, performanceNote: "默认关闭；开启后有额外开销，切换后等待几秒再比较");
            DdenDocs.AddStructured("诊断", "启用客机负担计时", "细分客机加入后的主线程负担。", "区分模拟范围、角色更新、状态构造、压缩与发送调用的耗时。",
                "仅观察全部调用的合计，不按玩家分别计时，不改业务参数、返回值或异常。需要同时启用深层计时、性能采样与Together探针；切换会重新安装计时钩子。", true,
                DdenPerformanceImpact.High, performanceNote: "高频入口插桩有额外开销；仅对照测试时启用，切换后等待几秒再比较");
            DdenHub.Register(this);
        }
        private void Update()
        {
            if (_captureGate == null && Time.realtimeSinceStartup >= _nextResolve)
            {
                _nextResolve = Time.realtimeSinceStartup + 1;
                var getter = Reflect.Type("DDEN.NetPerfTracker.NetPerfTrackerPlugin")?.GetProperty("CanDeepCapture")?.GetGetMethod();
                var capacity = Reflect.Type("DDEN.NetPerfTracker.NetPerfTrackerPlugin")?.GetProperty("DeepCaptureCapacity")?.GetValue(null);
                if (getter != null && capacity is int maxRows && maxRows >= TimingTargets.All.Length) try { _captureGate = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter); } catch { }
            }
            bool wanted = ModuleEnabled && Ready && _captureGate();
            bool peerTiming = PeerTimingEntry.Value;
            if (wanted != _lastWanted || wanted && peerTiming != _lastPeerTiming)
            {
                try
                {
                    // A mode change must finish the old timing session before installing
                    // a different target set; windows and frame traces cannot mix modes.
                    StopCapture();
                    _lastWanted = wanted; _lastPeerTiming = peerTiming;
                    if (wanted)
                    {
                        if (_frameStatus != "boundary_cleanup_failed" && Hooks.Status != "unpatch_failed")
                        {
                            Hooks.Start(Time.realtimeSinceStartupAsDouble, peerTiming);
                            if (Hooks.Active) { _frameLoop = new RenderedFrameLoop(Hooks.Ledger); _frameLoop.Install(); _frameStatus = "active"; }
                        }
                    }
                }
                catch (Exception error)
                {
                    StopCapture(); _lastWanted = wanted; _lastPeerTiming = peerTiming;
                    if (_frameStatus != "boundary_cleanup_failed") _frameStatus = "boundary_failed";
                    _log.Warn("Deep timing unavailable: " + error.GetType().Name);
                }
            }
            if (Hooks.Active && Time.realtimeSinceStartup >= _nextBoundaryCheck)
            {
                _nextBoundaryCheck = Time.realtimeSinceStartup + 1;
                if (_frameLoop?.BoundaryPresent() != true)
                { StopCapture(); _lastWanted = wanted; _frameStatus = "boundary_lost"; _log.Warn("Frame timing boundary was removed; capture stopped until toggled."); }
            }
        }
        public void DrawPage(Rect area)
        {
            float width = Mathf.Max(1, area.width - 18);
            bool sideBySide = width >= 520;
            float buttonsHeight = sideBySide ? 28 : 62;
            string summary = Summary;
            string details = L("先启用性能采样和Together探针，再开启深层计时。数据在“告警与联机反馈”页查看。\n切换后等待几秒，再比较相同场景。各项耗时可能互相包含，请勿相加。")
                + "\n\n" + L("客机负担计时额外观察人数相关路径。高频钩子有开销，仅在对照时开启；不会降低更新频率或改变同步。")
                + "\n" + L("客机负担项为全部调用的合计，不按玩家分别计时。MakeDiff含初始与增量构造；LZ4仅统计编码入口；发送调用耗时不等于网络延迟。")
                + "\n\n" + L("保持存档和优化设置一致，依次比较无客机、两客机同位置、两客机分散三个场景。")
                + "\n" + L("手动导出包含逐帧编号、GC计数、固定步数和任务耗时；保留最近256帧及128帧长帧上下文，前2秒预热不计入分位数。");
            float summaryHeight = DdenUI.Wrap.CalcHeight(new GUIContent(summary), width);
            float detailsHeight = DdenUI.Wrap.CalcHeight(new GUIContent(details), width);
            _pageScroll = DdenUI.BeginScrollView(area, _pageScroll, new Rect(0, 0, width, 62 + buttonsHeight + summaryHeight + detailsHeight));
            try
            {
                GUI.Label(new Rect(0, 0, width, 26), DisplayName + " · " + Version, DdenUI.Title);
                float buttonWidth = sideBySide ? (width - 8) / 2 : width;
                if (DdenUI.Button(new Rect(0, 32, buttonWidth, 28), ModuleEnabled ? L("深层计时：开") : L("深层计时：关"), ModuleEnabled))
                    EnabledEntry.Value = !EnabledEntry.Value;
                if (DdenUI.Button(new Rect(sideBySide ? buttonWidth + 8 : 0, sideBySide ? 32 : 66, buttonWidth, 28),
                    PeerTimingEntry.Value ? L("客机负担计时：开") : L("客机负担计时：关"), PeerTimingEntry.Value)) PeerTimingEntry.Value = !PeerTimingEntry.Value;
                float y = 42 + buttonsHeight;
                GUI.Label(new Rect(0, y, width, summaryHeight), summary, DdenUI.Wrap); y += summaryHeight + 10;
                GUI.Label(new Rect(0, y, width, detailsHeight), details, DdenUI.Wrap);
            }
            finally { DdenUI.EndScrollView(); }
        }
        public bool DrawSettings(Rect area) => false;

        internal DDEN.Diagnostics.DeepFrameTrace CaptureFrames() { _frameLoop?.MarkManualExport(); return Hooks.Ledger.CaptureFrames(_frameStatus); }
        internal void StopCapture()
        {
            _lastWanted = false;
            try { _frameLoop?.Dispose(); _frameLoop = null; _frameStatus = "disabled"; }
            catch (Exception error) { _frameStatus = "boundary_cleanup_failed"; _log.Warn("Frame markers could not be removed: " + error.Message); }
            finally { Hooks.Stop(Time.realtimeSinceStartupAsDouble); }
        }
        private void OnDisable() { StopCapture(); DdenHub.SetPanelVisible(Id, false); }
        private void OnDestroy() { StopCapture(); DdenLocalization.Unregister(Config); Instance = null; }
    }
    // Reflection-only bridge: absence or a schema mismatch never prevents the base tracker from loading.
    public static class DeepProbeBridge
    {
        public static int ApiVersion => 1;
        public static bool Present => EnhancedPlugin.Instance != null;
        public static bool Enabled => EnhancedPlugin.Instance?.ModuleEnabled == true;
        public static void SetEnabled(bool value) { if (Present) EnhancedPlugin.Instance.EnabledEntry.Value = value; }
        public static void Stop() { if (Present) EnhancedPlugin.Instance.StopCapture(); }
        public static void Clear() { if (Present) EnhancedPlugin.Instance.Hooks.Ledger.Clear(Time.realtimeSinceStartupAsDouble); }
        public static string CaptureEvidence() => Present ? DeepPatchEvidence.Capture() : null;
        public static string CaptureFrames() => Present ? JsonConvert.SerializeObject(EnhancedPlugin.Instance.CaptureFrames(),
            new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None, MaxDepth = 8 }) : null;
        public static string CaptureWindow() => Present ? JsonConvert.SerializeObject(
            EnhancedPlugin.Instance.Hooks.Capture(Time.realtimeSinceStartupAsDouble, Enabled),
            new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None, MaxDepth = 8 }) : null;
    }
}
