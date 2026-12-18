using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.SteamBridge
{
    [BepInPlugin(Guid, "DDEN Steam Bridge", "0.1.10")]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.HardDependency)]
    public sealed partial class BridgePlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion, IDdenModuleActivity, IDdenModuleHealth
    {
        public const string Guid = "com.dden.steambridge";
        public static ulong ServerOwnerSteamId => BridgeHooks.Owner?.ServerActive == true ? BridgeHooks.GatewaySteamId : 0;
        private ConfigEntry<bool> _enabled;
        private ConfigEntry<string> _role, _directory;
        private ConfigEntry<int> _port;
        private ConfigEntry<LobbyVisibility> _visibility;
        internal LobbyVisibility Visibility => _visibility.Value;
        private Harmony _harmony;
        private FileStream _lease;
        private LogChannel _log;
        private string _status = DDEN.ExAPP.ExText.Get("未开启"), _problem;
        private double _nextExport;
        internal MpAdapter Mp;
        internal SteamGateway Gateway;
        internal byte[] Token;
        internal bool ServerActive;
        internal bool Active => ServerActive || Gateway != null;
        internal void Note(string message) => _log?.Info(message);
        internal int Port => _port.Value;
        internal string Folder => Path.GetFullPath(_directory.Value);
        public string Id => "steambridge";
        public string DisplayName => DDEN.ExAPP.ExText.Get("Steam 转接");
        public string Version => "0.1.10-alpha";
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.1.5";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.0.1";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public string Summary => DDEN.ExAPP.ExText.Get(_problem ?? _status);
        public bool Ready => Mp != null;
        public bool IsRunning => Active;
        public DdenHealth Health => _problem == null ? DdenHealth.Ok : DdenHealth.Warn;
        public string HealthNote => _problem ?? "";
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Select(p => p.Value);
        private void Awake()
        {
            DDEN.ExAPP.ExText.English = () => DdenLocalization.Language == DdenLanguage.English;
            _log = Log.For(Logger, "SteamBridge");
            _enabled = Config.Bind("Bridge", "Enabled", false, DDEN.ExAPP.ExText.Get("专服自动开启；转发端建议使用功能页按钮。启动后修改配置需重启游戏。"));
            _role = Config.Bind("Bridge", "Role", "Gateway", DDEN.ExAPP.ExText.Get("Server 为专服端；Gateway 为本机游玩及 Steam 转发端。"));
            _directory = Config.Bind("Bridge", "Directory", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DDEN", "SteamBridge"), DDEN.ExAPP.ExText.Get("由服务器管理器为两端设置相同的本机配对目录，不发给朋友。"));
            _port = Config.Bind("Bridge", "Port", 7790, new ConfigDescription(DDEN.ExAPP.ExText.Get("本机专服 UDP 端口。"), new AcceptableValueRange<int>(1024, 65535)));
            _visibility = Config.Bind("Steam", "Visibility", LobbyVisibility.FriendsOnly, DDEN.ExAPP.ExText.Get("FriendsOnly=仅限好友；InviteOnly=仅限邀请；Public=公开。运行中切换对后续加入生效，已连接玩家保留。"));
            DdenHub.Register(this);
            try { Mp = new MpAdapter(); InstallLocalMenu(); if (_enabled.Value) StartBridge(); }
            catch (Exception e) { Fail(e); }
        }
        private void StartBridge()
        {
            if (Active) return;
            if (Mp == null) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Together 版本不可用。"));
            if (_role.Value != "Server" && _role.Value != "Gateway") throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("未知角色，请使用 Server 或 Gateway。"));
            Token = BridgeProtocol.LoadToken(Folder);
            _lease = new FileStream(Path.Combine(Folder, _role.Value + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                BridgeHooks.Owner = this; _harmony = new Harmony(Guid); BridgeHooks.Install(_harmony, Mp);
                if (_role.Value == "Server") { ServerActive = true; _status = DDEN.ExAPP.ExText.Get("专服桥接已启用，等待专服运行"); }
                else
                {
                    if (Mp.Running) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("请先退出当前联机，在主菜单连接本机专服。"));
                    BridgeProtocol.ReadSnapshot(Folder, Port);
                    if (!(bool)Mp.Call("KSteam", "CheckSteam")) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("Steam 未就绪；转发端不能使用 --mp-nosteam 启动。"));
                    Gateway = new SteamGateway(this);
                    Mp.Join(Port); _status = DDEN.ExAPP.ExText.Get("正在连接本机专服，连接成功后创建 Steam 房间");
                }
                Application.runInBackground = true; _problem = null;
                _log.Info("Bridge started: " + _role.Value + "; local port=" + Port);
            }
            catch { StopBridge(); throw; }
        }
        private void Update()
        {
            try
            {
                if (ServerActive && Time.realtimeSinceStartupAsDouble >= _nextExport)
                {
                    _nextExport = Time.realtimeSinceStartupAsDouble + 2;
                    if (Mp.Dedicated)
                    {
                        BridgeProtocol.SaveSnapshot(Folder, BridgeHooks.Export(Mp, Port));
                        BridgeHooks.RefreshPersonas(Folder, Note);
                        _status = DDEN.ExAPP.ExText.Get("专服桥接运行中 · 模拟在此进程"); _problem = null;
                    }
                }
                if (Gateway != null) { Gateway.Update(); _status = Gateway.Status; }
            }
            catch (Exception e) { if (Gateway != null) StopBridge(); Fail(e); }
        }
        private void Fail(Exception error)
        {
            string message = error.GetBaseException().Message;
            if (_problem != message) _log?.Exception(error, "Bridge stopped/unavailable");
            _problem = message;
        }
        private void StopBridge()
        {
            try
            {
                try { if (Gateway != null) Mp?.DisconnectLocal(Port); }
                finally { Gateway?.Dispose(); }
            }
            finally
            {
                Gateway = null; ServerActive = false; BridgeHooks.ClearPersonas();
                try { _harmony?.UnpatchSelf(); }
                finally { _harmony = null; _lease?.Dispose(); _lease = null; if (BridgeHooks.Owner == this) BridgeHooks.Owner = null; }
                _status = DDEN.ExAPP.ExText.Get("转接已关闭");
            }
        }
        private void OnDestroy()
        {
            try { StopBridge(); }
            finally { _menuHarmony?.UnpatchSelf(); _menuHarmony = null; if (_menuOwner == this) _menuOwner = null; }
        }
        public bool DrawSettings(Rect area) => false;
    }
}
