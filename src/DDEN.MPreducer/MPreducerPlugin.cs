using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx;
using BepInEx.Configuration;
using DDEN.MPreducer.Core;
using DDEN.MPreducer.Integration;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.MPreducer
{
    [BepInPlugin(Guid, "DDEN MPreducer", "0.3.2")]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed partial class MPreducerPlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion, IDdenModuleGate, IDdenModuleActivity, IDdenModuleHealth
    {
        public const string Guid = "com.dden.morethreadonmp";
        private static readonly DdenTextCatalog Text = new DdenTextCatalog(typeof(MPreducerPlugin).Assembly, "DDEN.MPreducer.Resources.localization.en.json");
        private ConfigEntry<bool> _enabled, _observe, _suppress, _checkpointWorker, _extendCheckpointInterval;
        private ConfigEntry<bool> _unsortedSearch, _measureScan;
        private ConfigEntry<bool> _coordinate;
        private ConfigEntry<float> _coordinationBudget;
        private ConfigEntry<int> _radius, _checkpointSeconds;
        private ConfigEntry<float> _sampleInterval;
        private RegressionValidationHooks _validation;
        private CheckpointHooks _checkpoint;
        private CheckpointIntervalHooks _checkpointInterval;
        private BuildingScanHooks _buildingScan;
        private CoordinationService _coordinator;
        private CoordinatorSnapshot _coordinationSnapshot;
        private double _nextCoordinationSample;
        private double _nextCoordinationReport;
        private (bool Module, bool Requested, bool Effective, float Budget)? _reportedCoordinationMode;
        private ThreadSampler _sampler;
        private LogChannel _log;
        private string _failure;
        private string _checkpointFailure, _intervalFailure, _buildingFailure, _coordinationFailure;
        private (bool Optimize, bool Measure)? _requestedBuildingMode;
        private (bool Optimize, bool EffectiveOptimize, bool Measure, bool EffectiveMeasure, bool Host)? _reportedBuildingMode;
        private (bool Worker, bool EffectiveWorker, bool Extend, int Seconds, int Effective, bool Host)? _reportedCheckpointMode;
        private (int Radius, int Effective, bool Suppress, bool EffectiveSuppress, bool Observer, bool Host)? _reportedMode;
        private bool _wasEnabled, _showAllThreads, _cachedShowAll;
        private int _mainId;
        private double _nextReport;
        private double _nextCheckpointReport;
        private double _nextBuildingReport;
        private ThreadSnapshot _heatSnapshot;
        private ThreadLoad[] _heatRows = Array.Empty<ThreadLoad>();
        private static readonly float[] SampleChoices = { 0.5f, 1f, 3f };
        private static readonly int[] RadiusChoices = { 4, 2, 1 };
        private static readonly int[] CheckpointChoices = { 30, 60, 120, 300 };
        private static readonly float[] CoordinationChoices = { .2f, .4f, .8f, 1.6f };
        private GUIStyle _heatBadge;
        private Vector2 _cardsScroll;
        public string Id => "morethreadonmp";
        public string DisplayName => "MPreducer";
        public string Version => "0.3.2-alpha";
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.1.0";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.0.1";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public bool Ready => Mp.TogetherReady;
        public bool ModuleEnabled => _enabled?.Value == true;
        public string MasterKey => "实验线程/Enabled";
        public bool IsRunning => ModuleEnabled && (_sampler != null || (_validation != null && Mp.IsRunning && Mp.IsServer
            && ((_radius.Value != 4 && _validation.RadiusProblem == null) || (_suppress.Value && _validation.DiagnosticProblem == null)))
            || (_checkpoint?.Enabled == true && _checkpoint.Problem == null && Mp.IsRunning && Mp.IsServer) || _checkpointInterval?.Active == true
            || _buildingScan?.OptimizationActive == true || _buildingScan?.MeasurementActive == true
            || (_coordinator?.Enabled == true && (_coordinationSnapshot?.RegisteredTasks ?? 0) > 0) || _interception?.Observe == true);
        public DdenHealth Health => !ModuleEnabled ? DdenHealth.Ok : _failure != null || _validation?.Problem != null || _validation?.SampleProblem != null
            || _checkpointFailure != null || _intervalFailure != null || _buildingFailure != null || _buildingScan?.Problem != null
            || _coordinationFailure != null || (_coordinationSnapshot?.Failures ?? 0) > 0 || _interceptionProblem != null
            || _checkpoint?.Problem != null || _checkpointInterval?.Problem != null || _sampler?.Snapshot.Error != null ? DdenHealth.Warn : DdenHealth.Ok;
        public string HealthNote => Health == DdenHealth.Ok ? "" : (_failure ?? _validation?.Problem ?? _validation?.SampleProblem
            ?? _checkpointFailure ?? _checkpoint?.Problem ?? _intervalFailure ?? _checkpointInterval?.Problem
            ?? _buildingFailure ?? _buildingScan?.Problem ?? _coordinationFailure ?? InterceptionProblemText(_interceptionProblem)
            ?? ((_coordinationSnapshot?.Failures ?? 0) > 0 ? L("只读任务曾执行失败，请查看日志。") : null) ?? _sampler?.Snapshot.Error ?? "");
        public string Summary => !ModuleEnabled ? L("验证关闭") : Health != DdenHealth.Ok ? L("部分验证不可用，保留原逻辑")
            : _interception?.Observe == true ? L("模组中间层观察中")
            : !Mp.IsRunning || !Mp.IsServer ? (_coordinator?.Enabled == true
                ? L((_coordinationSnapshot?.RegisteredTasks ?? 0) > 0 ? "只读清点协调中" : "等待只读任务接入") : L("等待主机开服")) : _radius.Value == 4 && !_suppress.Value
                && !_checkpointWorker.Value && !_extendCheckpointInterval.Value && !_unsortedSearch.Value && !_coordinate.Value
                ? (_observe.Value || _measureScan.Value ? L("原版逻辑 · 观察中") : L("原版基线")) : L("对照条件已启用");
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Entries();
        private static string L(string text) => Text.Text(text);
        private void Awake()
        {
            _log = DDEN.Shared.Log.For(Logger, "MPreducer");
            _mainId = ThreadRoles.Register("main");
            DdenLocalization.Register(Config, Text);
            _enabled = Config.Bind("实验线程", "Enabled", false, "启用联机性能验证。默认关闭。");
            _radius = Config.Bind("回归验证", "HostSimulationRadius", 4,
                new ConfigDescription("主机模拟半径：4为原版9×9，2为5×5，1为旧版3×3。默认保留原版。", new AcceptableValueList<int>(4, 2, 1)));
            _suppress = Config.Bind("回归验证", "SuppressDiagnosticScans", false, "跳过MP主机的周期诊断扫描；不停止同步注册。默认关闭。");
            _unsortedSearch = Config.Bind("建筑注册", "UnsortedSearch", false, "建筑注册查找不再排序，保留未激活对象及原注册流程。默认关闭。");
            _measureScan = Config.Bind("建筑注册", "MeasureScan", false, "分别记录建筑查找和注册其余流程的耗时。可独立观察原版，默认关闭。");
            _coordinate = Config.Bind("协调调度", "Enabled", false, "按历史耗时协调已接入的只读清点任务，默认关闭；不会自动接管其他模组。");
            _coordinationBudget = Config.Bind("协调调度", "FrameBudgetMs", .4f,
                new ConfigDescription("所有已接入任务共用的每帧软预算，单位毫秒。首次原生扫描可能超出预算。", new AcceptableValueRange<float>(.05f, 2f)));
            _checkpointWorker = Config.Bind("实验线程", "CheckpointSaveWorker", false, "合并定时检查点的重复压缩与写入，将纯数据压缩和临时文件写入放到后台。默认关闭。");
            _extendCheckpointInterval = Config.Bind("检查点保存", "ExtendIntervalEnabled", false, "延长MP定时检查点间隔。独立于后台保存，关闭时恢复原版约30秒。默认关闭。");
            _checkpointSeconds = Config.Bind("检查点保存", "IntervalSeconds", 60,
                new ConfigDescription("定时检查点间隔，单位秒。每次轮流保存一名玩家；间隔越长，异常退出可能损失的近期进度越多。", new AcceptableValueRange<int>(30, 300)));
            _observe = Config.Bind("线程观察", "Enabled", false, "显示线程CPU负载。默认关闭，进行帧率对照时保持同一设置。");
            _sampleInterval = Config.Bind("实验线程", "ThreadSampleSeconds", 3f,
                new ConfigDescription("线程负载采样间隔：0.5、1或3秒，默认3秒；仅影响负载显示。", new AcceptableValueList<float>(0.5f, 1f, 3f)));
            DdenDocs.AddStructured("实验线程", "Enabled", "启用独立的主机性能对照。", "定位版本更新后的性能回退。",
                "默认保留原版模拟范围与诊断扫描。每次只改变一个条件。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("回归验证", "HostSimulationRadius", "比较不同模拟范围的主机负担。", "验证5.5.3之后模拟范围扩大的影响。",
                "仅主机生效，所有玩家位置仍参与计算。缩小范围会减少屏外模拟，需检查远处机关及分散玩家行为；关闭恢复原范围，唤醒由原MP预算处理。", true, DdenPerformanceImpact.High);
            DdenDocs.AddStructured("回归验证", "SuppressDiagnosticScans", "隔离周期诊断扫描造成的开销。", "观察周期长帧是否减少。",
                "暂停周期诊断扫描与其腐坏计数，清空旧诊断历史；物品腐坏、存档、收发与同步注册保持原版。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("实验线程", "CheckpointSaveWorker", "合并重复保存处理并在后台压缩纯数据。", "尝试降低定时检查点的主线程尖峰。",
                "角色采集、模组回调和最终文件核验仍在主线程。关闭或读取存档前完成在途任务；不兼容时保留原保存。仅定时检查点生效。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("建筑注册", "UnsortedSearch", "省去建筑全场查找的结果排序。", "尝试减轻周期注册扫描的卡顿。",
                "仅主机生效，不跳过对象或注册步骤。不兼容时恢复原查询；注册顺序变化仍需多人验证。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("建筑注册", "MeasureScan", "查看最近一次建筑扫描的分项耗时。", "区分全场查找与注册其余流程的成本。",
                "可在原查询和优化查询下分别观察。切换模式清空旧样本，空闲时保留最近一次读数；计时本身有少量开销。", false, DdenPerformanceImpact.Low);
            DdenDocs.AddStructured("协调调度", "Enabled", "自适应分配只读清点任务的执行时机与预算。", "减少多个清点任务集中在同一帧的负担。",
                "当前仅接入性能跟踪器的物品与场景清点。任务仍在主线程运行，延后由调用方重试；关闭恢复原调度，不改变联机业务。", true, DdenPerformanceImpact.Low);
            DdenDocs.AddStructured("协调调度", "FrameBudgetMs", "设置只读任务共用的每帧软预算。", "在清点速度与每帧负担之间取舍。",
                "根据近期实际耗时调整分片，不会中断已经开始的原生查询；首次扫描或单步处理仍可能超预算。学习仅保留在本次运行中。", true, DdenPerformanceImpact.Low);
            DdenDocs.AddStructured("检查点保存", "ExtendIntervalEnabled", "降低定时检查点保存频率。", "减少周期保存触发次数，可单独验证。",
                "只改变定时轮转间隔，手动、换层与离场保存沿用原流程。关闭恢复约30秒，已累积时间不会清零。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("检查点保存", "IntervalSeconds", "设置每次轮转保存的等待秒数。", "测试60秒或更长的保存间隔。",
                "仅在延长间隔开启时生效。每次只保存一名玩家，同一玩家的周期还随有效玩家人数增加；异常退出可能损失更多近期进度。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("线程观察", "Enabled", "观察各线程CPU负载。", "辅助比较主线程与其他线程的占用。",
                "只读本进程线程时间，不修改CPU亲和性；线程采样本身有开销。", false, DdenPerformanceImpact.Low);
            DdenDocs.AddStructured("实验线程", "ThreadSampleSeconds", "调整线程负载显示的采样间隔。", "按需要平衡显示更新速度与采样开销。",
                "只调整负载显示，不改变网络收发、游戏更新和消息处理频率。", false, DdenPerformanceImpact.Low);
            try { _coordinator = new CoordinationService(); _coordinationSnapshot = _coordinator.Snapshot; }
            catch (Exception error) { _coordinationFailure = error.Message; _log.Exception(error, "Coordination service unavailable"); }
            InitInterception();
            DdenHub.Register(this);
        }
        private void Update()
        {
            if (ModuleEnabled && !_wasEnabled)
            {
                _failure = _checkpointFailure = _intervalFailure = _buildingFailure = null;
                _reportedMode = null; _reportedCheckpointMode = null; _reportedBuildingMode = null; _requestedBuildingMode = null;
            }
            _wasEnabled = ModuleEnabled;
            UpdateCoordination();
            UpdateInterception();
            if (!ModuleEnabled) { StopBuildingScan(); StopCheckpoint(); StopCheckpointInterval(); StopValidation(); StopSampler(); return; }
            UpdateBuildingScan();
            UpdateCheckpoints();
            try
            {
                if (!_observe.Value) StopSampler();
                else if (_sampler == null) _sampler = new ThreadSampler((int)(_sampleInterval.Value * 1000));
                else if (_sampler.IntervalMilliseconds != (int)(_sampleInterval.Value * 1000)) _sampler.SetInterval((int)(_sampleInterval.Value * 1000));
                if (!Ready) { StopValidation(); return; }
                if (_validation == null && _failure == null)
                {
                    _validation = new RegressionValidationHooks(report: message => _log.Warn(message));
                    _validation.Install();
                }
                if (_validation == null) return;
                _validation.Configure(true, _radius.Value, _suppress.Value);
                _validation.Tick();
                var mode = (Radius: _radius.Value, Effective: _validation.EffectiveRadius, Suppress: _suppress.Value,
                    EffectiveSuppress: _validation.DiagnosticSuppressionActive,
                    Observer: _observe.Value, Host: Mp.IsRunning && Mp.IsServer);
                bool changed = mode != _reportedMode;
                bool report = mode.Host && Time.realtimeSinceStartupAsDouble >= _nextReport;
                if (changed || report)
                {
                    string description = "radius=" + mode.Radius + "; effective=" + mode.Effective
                        + "; suppressScans=" + mode.Suppress + "; effectiveSuppressScans=" + mode.EffectiveSuppress
                        + "; observer=" + mode.Observer + "; host=" + mode.Host
                        + "; engineTime=" + Time.realtimeSinceStartupAsDouble.ToString("0.000", CultureInfo.InvariantCulture)
                        + "; frame=" + Time.frameCount;
                    if (changed) { _reportedMode = mode; _log.Info("Regression validation mode: " + description); }
                    if (report)
                    {
                        _nextReport = Time.realtimeSinceStartupAsDouble + 30;
                        _log.Info("Regression validation: " + description + "; simulatedChunks=" + _validation.SimulatedChunks
                            + "; skippedScans=" + _validation.SkippedScans + "; samplePeakMs=" + _validation.PeakSampleMs.ToString("0.00"));
                    }
                }
            }
            catch (Exception error)
            { _failure = error.GetType().Name + ": " + error.Message; _log.Exception(error, "Regression validation disabled"); StopValidation(); }
        }
        private void UpdateCoordination()
        {
            if (_coordinator == null) return;
            try
            {
                _coordinator.Configure(ModuleEnabled && _coordinate.Value, _coordinationBudget.Value);
                // Health and UI reuse a bounded snapshot, rather than allocating task
                // rows whenever the manager queries a status property.
                if (_coordinator.Enabled && Time.realtimeSinceStartupAsDouble >= _nextCoordinationSample)
                {
                    _nextCoordinationSample = Time.realtimeSinceStartupAsDouble + 1;
                    _coordinationSnapshot = _coordinator.Snapshot;
                }
                ReportCoordination();
            }
            catch (Exception error)
            {
                if (_coordinationFailure != error.Message) _log.Exception(error, "Coordination configuration failed");
                _coordinationFailure = error.Message;
            }
        }
        private void DisableCoordination()
        {
            try { _coordinator?.Configure(false, _coordinationBudget?.Value ?? .4f); ReportCoordination(); }
            catch (Exception error) { _coordinationFailure = error.Message; _log.Exception(error, "Coordination shutdown failed"); }
        }
        private void ReportCoordination()
        {
            if (_coordinator == null) return;
            var mode = (Module: ModuleEnabled, Requested: _coordinate.Value, Effective: _coordinator.Enabled, Budget: _coordinationBudget.Value);
            bool changed = mode != _reportedCoordinationMode;
            if (!changed && (!mode.Effective || Time.realtimeSinceStartupAsDouble < _nextCoordinationReport)) return;
            _reportedCoordinationMode = mode; _nextCoordinationReport = Time.realtimeSinceStartupAsDouble + 30;
            _coordinationSnapshot = _coordinator.Snapshot;
            _log.Info("Adaptive coordination: module=" + mode.Module + "; requested=" + mode.Requested + "; effective=" + mode.Effective
                + "; budgetMs=" + mode.Budget.ToString("0.###", CultureInfo.InvariantCulture)
                + "; engineTime=" + Time.realtimeSinceStartupAsDouble.ToString("0.000", CultureInfo.InvariantCulture)
                + "; frame=" + Time.frameCount + CoordinationStats(_coordinationSnapshot));
        }
        private static string CoordinationStats(CoordinatorSnapshot snapshot)
        {
            if (snapshot == null) return "; tasks=0";
            string text = "; tasks=" + snapshot.RegisteredTasks + "; runs=" + snapshot.Runs + "; deferrals=" + snapshot.Deferrals
                + "; overruns=" + snapshot.Overruns + "; failures=" + snapshot.Failures
                + "; peakSliceMs=" + snapshot.PeakSliceMs.ToString("0.000", CultureInfo.InvariantCulture);
            foreach (var task in snapshot.Tasks)
                text += "; " + task.Key + ".avgMs=" + task.AverageMs.ToString("0.000", CultureInfo.InvariantCulture)
                    + "; " + task.Key + ".ratio=" + task.CostRatio.ToString("0.###", CultureInfo.InvariantCulture);
            return text;
        }
        private void UpdateBuildingScan()
        {
            var requested = (Optimize: _unsortedSearch.Value, Measure: _measureScan.Value);
            if (requested != _requestedBuildingMode)
            {
                StopBuildingScan(); _buildingFailure = null;
                _requestedBuildingMode = requested; _reportedBuildingMode = null;
            }
            if (!Ready || (!requested.Optimize && !requested.Measure)) StopBuildingScan();
            else if (_buildingFailure == null)
            {
                try
                {
                    if (_buildingScan == null)
                    {
                        // Keep the instance before installation so any partial installation
                        // is disposed by the same failure path.
                        _buildingScan = new BuildingScanHooks(report: message => _log.Warn(message));
                        _buildingScan.Install();
                    }
                    _buildingScan.Configure(requested.Optimize, requested.Measure);
                    _buildingScan.Tick();
                }
                catch (Exception error)
                {
                    _buildingFailure = error.Message;
                    _log.Exception(error, "Building scan adapter disabled; native search retained");
                    StopBuildingScan();
                }
            }
            var mode = (Optimize: requested.Optimize, EffectiveOptimize: _buildingScan?.OptimizationActive == true,
                Measure: requested.Measure, EffectiveMeasure: _buildingScan?.MeasurementActive == true, Host: Mp.IsRunning && Mp.IsServer);
            bool changed = mode != _reportedBuildingMode;
            if (!changed && (!mode.Host || (!mode.Optimize && !mode.Measure) || Time.realtimeSinceStartupAsDouble < _nextBuildingReport)) return;
            _reportedBuildingMode = mode; _nextBuildingReport = Time.realtimeSinceStartupAsDouble + 30;
            _log.Info("Building scan: unsorted=" + mode.Optimize + "; effectiveUnsorted=" + mode.EffectiveOptimize
                + "; measure=" + mode.Measure + "; effectiveMeasure=" + mode.EffectiveMeasure + "; host=" + mode.Host
                + "; engineTime=" + Time.realtimeSinceStartupAsDouble.ToString("0.000", CultureInfo.InvariantCulture)
                + "; frame=" + Time.frameCount + BuildingStats(_buildingScan?.Snapshot));
        }
        private static string BuildingStats(BuildingScanSnapshot snapshot)
        {
            if (snapshot == null) return "; samples=0; lastTotalMs=unavailable";
            string text = "; samples=" + snapshot.Samples + "; failures=" + snapshot.Failures;
            if (snapshot.Samples == 0) return text + "; lastTotalMs=unavailable";
            text += "; lastTotalMs=" + snapshot.LastTotalMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; lastFindMs=" + snapshot.LastFindMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; lastOtherMs=" + snapshot.LastOtherMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; peakTotalMs=" + snapshot.PeakTotalMs.ToString("0.000", CultureInfo.InvariantCulture);
            foreach (BuildingScanPart part in snapshot.Parts)
                text += "; " + part.Name + "Count=" + part.LastCount + "; " + part.Name + "Ms=" + part.LastMs.ToString("0.000", CultureInfo.InvariantCulture);
            return text;
        }
        private void StopBuildingScan()
        {
            var scan = _buildingScan; _buildingScan = null;
            if (scan == null) return;
            try { scan.Dispose(); _log.Info("Building scan stopped; native search restored" + BuildingStats(scan.Snapshot)); }
            catch (Exception error) { _buildingFailure = error.Message; _log.Exception(error, "Building scan cleanup failed"); }
        }
        private void UpdateCheckpoints()
        {
            if (!Ready) { StopCheckpoint(); StopCheckpointInterval(); return; }
            if (!_checkpointWorker.Value) { StopCheckpoint(); _checkpointFailure = null; }
            else if (_checkpointFailure == null)
            {
                try
                {
                    if (_checkpoint == null)
                    {
                        _checkpoint = new CheckpointHooks(report: message => _log.Warn(message));
                        _checkpoint.Install();
                        _checkpoint.Configure(true);
                    }
                    _checkpoint.Pump();
                }
                catch (Exception error)
                { _checkpointFailure = error.Message; _log.Exception(error, "Checkpoint worker disabled; native saving retained"); StopCheckpoint(); }
            }
            if (!_extendCheckpointInterval.Value) { StopCheckpointInterval(); _intervalFailure = null; }
            else if (_intervalFailure == null)
            {
                try
                {
                    if (_checkpointInterval == null)
                    {
                        _checkpointInterval = new CheckpointIntervalHooks(report: message => _log.Warn(message));
                        _checkpointInterval.Install();
                    }
                    _checkpointInterval.Configure(true, _checkpointSeconds.Value);
                    _checkpointInterval.Tick();
                }
                catch (Exception error)
                { _intervalFailure = error.Message; _log.Exception(error, "Checkpoint interval disabled; native timing retained"); StopCheckpointInterval(); }
            }
            bool host = Mp.IsRunning && Mp.IsServer;
            var mode = (Worker: _checkpointWorker.Value, EffectiveWorker: host && _checkpoint?.Enabled == true && _checkpoint.Problem == null,
                Extend: _extendCheckpointInterval.Value, Seconds: _checkpointSeconds.Value, Effective: _checkpointInterval?.EffectiveSeconds ?? 30, Host: host);
            bool changed = mode != _reportedCheckpointMode;
            if (!changed && (!host || (!_checkpointWorker.Value && !_extendCheckpointInterval.Value) || Time.realtimeSinceStartupAsDouble < _nextCheckpointReport)) return;
            _reportedCheckpointMode = mode; _nextCheckpointReport = Time.realtimeSinceStartupAsDouble + 30;
            _log.Info("Checkpoint saving: worker=" + mode.Worker + "; effectiveWorker=" + mode.EffectiveWorker
                + "; extendInterval=" + mode.Extend + "; requestedSeconds=" + mode.Seconds + "; effectiveSeconds=" + mode.Effective
                + "; host=" + mode.Host + "; engineTime=" + Time.realtimeSinceStartupAsDouble.ToString("0.000", CultureInfo.InvariantCulture)
                + "; frame=" + Time.frameCount + CheckpointStats(_checkpoint));
        }
        private static string CheckpointStats(CheckpointHooks hooks)
        {
            if (hooks == null) return "";
            return "; captured=" + hooks.Captured + "; completed=" + hooks.Completed + "; mergedWrites=" + hooks.MergedWrites
                + "; fallbacks=" + hooks.Fallbacks + "; conflicts=" + hooks.Conflicts + "; busy=" + hooks.Busy
                + "; capturePeakMs=" + hooks.PeakCaptureMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; preparePeakMs=" + hooks.PeakPrepareMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; commitPeakMs=" + hooks.PeakCommitMs.ToString("0.000", CultureInfo.InvariantCulture)
                + "; barrierPeakMs=" + hooks.PeakBarrierMs.ToString("0.000", CultureInfo.InvariantCulture);
        }
        private void StopCheckpoint()
        {
            var checkpoint = _checkpoint; _checkpoint = null;
            if (checkpoint == null) return;
            try { checkpoint.Dispose(); _log.Info("Checkpoint worker stopped" + CheckpointStats(checkpoint)); }
            catch (Exception error) { _checkpointFailure = error.Message; _log.Exception(error, "Checkpoint cleanup failed"); }
        }
        private void StopCheckpointInterval()
        {
            var interval = _checkpointInterval; _checkpointInterval = null;
            if (interval == null) return;
            try { interval.Dispose(); _log.Info("Checkpoint interval stopped; effectiveSeconds=30; engineTime="
                + Time.realtimeSinceStartupAsDouble.ToString("0.000", CultureInfo.InvariantCulture) + "; frame=" + Time.frameCount); }
            catch (Exception error) { _intervalFailure = error.Message; _log.Exception(error, "Checkpoint interval cleanup failed"); }
        }
        private void StopValidation()
        {
            var validation = _validation; _validation = null;
            try { validation?.Dispose(); }
            catch (Exception error) { _failure = error.Message; _log.Exception(error, "Regression validation cleanup failed"); }
            _nextReport = 0;
        }
        private void StopSampler()
        { var sampler = _sampler; _sampler = null; sampler?.Dispose(); }
        public bool DrawSettings(Rect area) => false;
        private void OnDisable() { StopInterception(); DisableCoordination(); StopBuildingScan(); StopCheckpoint(); StopCheckpointInterval(); StopValidation(); StopSampler(); }
        private void OnApplicationQuit() { StopInterception(); DisableCoordination(); StopBuildingScan(); StopCheckpoint(); StopCheckpointInterval(); StopValidation(); StopSampler(); }
        private void OnDestroy()
        {
            StopInterception();
            DisableCoordination();
            try { _coordinator?.Dispose(); } catch (Exception error) { _log.Exception(error, "Coordination disposal failed"); }
            _coordinator = null;
            StopBuildingScan(); StopCheckpoint(); StopCheckpointInterval(); StopValidation(); StopSampler();
            ThreadRoles.Remove(_mainId); DdenLocalization.Unregister(Config);
        }
    }
}
