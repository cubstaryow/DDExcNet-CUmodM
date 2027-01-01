using System;
using BepInEx.Configuration;
using DDEN.NetPerfTracker.Core;
using DDEN.Shared;
using UnityEngine;
namespace DDEN.NetPerfTracker
{
    internal sealed partial class ThreadControls
    {
        private readonly ConfigFile Config;
        private ConfigEntry<bool> _enabled, _observe;
        private ConfigEntry<float> _sampleInterval;
        private ThreadSampler _sampler;
        private LogChannel _log;
        private string _failure;
        private bool _wasObserving, _showAllThreads, _cachedShowAll;
        private int _mainId;
        private ThreadSnapshot _heatSnapshot;
        private ThreadLoad[] _heatRows = Array.Empty<ThreadLoad>();
        private static readonly float[] SampleChoices = { 0.5f, 1f, 3f };
        private GUIStyle _heatBadge;
        private string DisplayName => L("线程与调度");
        private readonly string Version;
        public bool ModuleEnabled => _enabled?.Value == true;
        public bool IsRunning => ModuleEnabled && (_sampler != null || _interception?.Observe == true);
        public DdenHealth Health => ModuleEnabled && (_failure != null || _sampler?.Snapshot.Error != null || _interceptionProblem != null || _bootstrap.Problem != null) ? DdenHealth.Warn : DdenHealth.Ok;
        public string HealthNote => Health == DdenHealth.Ok ? "" : _failure ?? _sampler?.Snapshot.Error ?? InterceptionProblemText(_interceptionProblem ?? _bootstrap.Problem) ?? "";
        public string Summary => L("让超速的接口减速");
        private static string L(string text) => ModuleText.L(text);
        internal ThreadControls(ConfigFile config, LogChannel log, string version)
        {
            Config = config;
            Version = version;
            _log = log;
            _mainId = ThreadRoles.Register("main");
            _enabled = Config.Bind("实验线程", "Enabled", false, "启用 ModLoader 控制入口与线程观察。默认关闭。");
            _observe = Config.Bind("线程观察", "Enabled", false, "显示线程CPU负载。默认关闭，进行帧率对照时保持同一设置。");
            _sampleInterval = Config.Bind("实验线程", "ThreadSampleSeconds", 3f,
                new ConfigDescription("线程负载采样间隔：0.5、1或3秒，默认3秒；仅影响负载显示。", new AcceptableValueList<float>(0.5f, 1f, 3f)));
            InitInterception();
        }
        internal void Update()
        {
            UpdateInterception();
            bool observing = ModuleEnabled && _observe.Value;
            if (observing && !_wasObserving) _failure = null;
            _wasObserving = observing;
            if (!observing) { StopSampler(); return; }
            if (_failure != null) return;
            try
            {
                int interval = (int)(_sampleInterval.Value * 1000);
                if (_sampler == null) _sampler = new ThreadSampler(interval);
                else if (_sampler.IntervalMilliseconds != interval) _sampler.SetInterval(interval);
            }
            catch (Exception error) { _failure = error.Message; _log.Exception(error, "Thread observation failed"); StopSampler(); }
        }
        private void StopSampler() { var sampler = _sampler; _sampler = null; sampler?.Dispose(); }
        internal void Stop() { StopInterception(); StopSampler(); _wasObserving = false; }
        internal void Dispose() { Stop(); ThreadRoles.Remove(_mainId); }
    }
}
