using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.ServerManager.Support
{
    [BepInPlugin(Guid, "DDEN ServerManager Support", "0.1.10")]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("org.bepinex.plugins.qol_unknown", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed partial class SupportPlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion
    {
        public const string Guid = "com.dden.servermanager.support";
        private static readonly DdenTextCatalog Texts = new DdenTextCatalog(typeof(SupportPlugin).Assembly, "DDEN.ServerManager.Support.en.json");
        private static string T(string text) => Texts.Text(text);
        private ConfigEntry<bool> _enabled;
        private ConfigEntry<bool> _lesOrder;
        private ConfigEntry<bool> _suppressDedicatedConsole;
        private Harmony _lesHarmony;
        private ConfigEntry<ulong> _ownerId;
        private Harmony _harmony;
        private Type _net, _player;
        private LogChannel _log;
        private string _status = "等待初始化";
        public string Id => "serversupport";
        public string DisplayName => T("专用服务器补丁");
        public string Version => "0.1.10-alpha";
        public string Summary => T(_status);
        public bool Ready { get; private set; }
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.1.5";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.0.1";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Select(p => p.Value);
        private void Awake()
        {
            string marker = Path.Combine(Paths.GameRootPath, "dden-instance.txt");
            if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != "server") return;
            DdenLocalization.Register(Config, Texts);
            DDEN.ExAPP.ExText.English = () => DdenLocalization.Language == DdenLanguage.English;
            _log = Log.For(Logger, "ServerSupport");
            _enabled = Config.Bind("QoL", "Enabled", true, "专服多存档适配；使用原 QoL 槽位界面和多人存档格式。");
            _ownerId = Config.Bind("QoL", "OwnerSteamId", 0UL, "0 从 Steam 转接自动取得游玩账号；仅用于单机档导入归属。专服保存不要求该账号在线、存活或站立。");
            _suppressDedicatedConsole = Config.Bind("Console", "SuppressDedicatedConsole", true, "专服启动时隐藏 Together 无头模式控制台窗口（避免弹出黑框和 settings.json，修改后重启专服生效）。 / Suppress Together's headless dedicated console window on startup (prevents console & settings.json popup; restart server to apply).");
            if (Reflect.Type("DDEN.DualProcess.Isolation.Patcher")?.GetProperty("DedicatedConsoleSuppressed", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is true)
                _log.Info("Together dedicated console suppressed by isolation preloader.");
            DdenHub.Register(this);
            try
            {
                // 专服窗口的「下一步 / 继续探险 / MP Gamemodes」按钮可能被隐藏或摆出屏幕；与 QoL 是否安装无关，先挂上。
                DedicatedUiFix.ReportSink = message => _log.Info(message);
                gameObject.AddComponent<DedicatedUiFix>();
            }
            catch (Exception error) { _log.Exception(error, "Dedicated UI fix unavailable"); }
            _lesOrder = Config.Bind("LES", "DedicatedInitializationOrder", true, "专服修复物品资源名先于实体创建发送；关闭恢复原逻辑。 / Dedicated server: order item initialization after entity creation. Disable to restore original behavior.");
            try
            {
                var net = Reflect.Type("Together.Net");
                var server = Reflect.Type("LiteEntitySystem.ServerEntityManager");
                string lesLabel = ReviewedLesOrderLabel(
                    net?.Assembly.ManifestModule.ModuleVersionId.ToString("D"),
                    server?.Assembly.ManifestModule.ModuleVersionId.ToString("D"));
                if (lesLabel != null || net?.GetProperty("IsDedicatedServer") != null)
                {
                    DedicatedLesOrder.Active = () => _lesOrder.Value && (bool)net.GetProperty("IsDedicatedServer").GetValue(null);
                    _lesHarmony = new Harmony(Guid + ".les-order");
                    DedicatedLesOrder.Install(_lesHarmony, server, Reflect.Type("LiteEntitySystem.Internal.InternalEntity"),
                        Reflect.Type("Together.SyncInfo"), Reflect.Type("LiteEntitySystem.SyncableField"));
                    _log.Info("Dedicated LES initialization order guard installed (" + lesLabel + ").");
                }
            }
            catch (Exception error) { _lesHarmony?.UnpatchSelf(); _log.Exception(error, "Dedicated LES order guard unavailable; original behavior retained"); }
            try
            {
                Type menu = Reflect.Type("QoL_Unknown.SaveSaveMenuPatcher");
                _net = Reflect.Type("Together.Net"); _player = Reflect.Type("Together.ScavPlayer");
                if (menu == null) { _status = "未安装 QoL，多存档适配未启用"; return; }
                string qolMvid = menu.Assembly.ManifestModule.ModuleVersionId.ToString("D");
                string mpMvid = _net?.Assembly.ManifestModule.ModuleVersionId.ToString("D");
                if (_net == null)
                    throw new NotSupportedException($"MP 契约缺失（{mpMvid}），保留原存档逻辑。");
                if (!QolBuildValidator.TryAccept(menu.Assembly, out string qolLabel, out bool contractFallback, out string qolReason))
                    throw new NotSupportedException(qolReason);
                if (contractFallback)
                    _log.Warn("QoL MVID 未在白名单，已通过 15/15 反射契约校验并按 1.1.x 兼容模式启用：" + qolLabel + " · " + qolMvid);
                QolDedicatedHooks.Active = () => _enabled.Value && (bool)_net.GetProperty("IsDedicatedServer").GetValue(null);
                QolDedicatedHooks.UseSlotLayout = () => Static(Reflect.Type("Together.SavesystemPatch"), "UsesSlotLayout") is true;
                QolDedicatedHooks.OwnerId = OwnerSteamId;
                QolDedicatedHooks.SaveRoot = () => Application.persistentDataPath;
                QolDedicatedHooks.WriteDedicatedSlot = WriteDedicatedSlot;
                QolDedicatedHooks.Report = message => _log.Info(message);
                _harmony = new Harmony(Guid);
                QolDedicatedHooks.Install(_harmony, menu, Reflect.Type("QoL_Unknown.MultiplayerSaveBundle"), Reflect.Type("QoL_Unknown.MultiplayerCompat"));
                InstallRoleGuard();
                Ready = true; _status = "QoL 专服槽位适配就绪；保存／加载使用 QoL 原界面";
                _log.Info(T(_status) + " [" + (qolLabel ?? "QoL") + " · "
                    + menu.Assembly.GetName().Version + " · " + qolMvid + "]");
            }
            catch (Exception error) { _harmony?.UnpatchSelf(); _status = error.Message; _log.Exception(error, "QoL dedicated adapter unavailable"); }
        }
        // 已核对的 QoL 构建身份：1.1.5 / 1.1.6 / 1.1.7 / 1.1.8 / 1.1.9 的反射契约（槽位菜单、多人包、主机世界状态、要塞/种子/计时/模组快照）
        // 逐项核对过，见 tools/QolContractCheck（15/15 齐全）；1.1.x 新构建若 15/15 契约齐全也会自动兼容启用。
        internal static bool ReviewedQolBuild(string mvid) => QolBuildValidator.ReviewedQolBuild(mvid);
        internal static string ReviewedQolName(string mvid) => QolBuildValidator.ReviewedQolName(mvid);
        internal static string ReviewedLesOrderLabel(string mpMvid, string lesMvid) =>
            mpMvid == "bc7fb9ce-a635-410e-87b8-006459d9580a" && lesMvid == "fe6734cb-c5e6-48d3-aca3-4fc9130a5a27" ? "Together 5.5.6"
            : mpMvid == "a7ff0e26-0642-4ca2-92d6-660abe5130ce" && lesMvid == "c220114e-f2e2-485b-b00b-aec422ac9195" ? "Together 5.5.8"
            : mpMvid == "d98d46bf-d556-4f1d-8163-0a97ad081a09" && lesMvid == "c220114e-f2e2-485b-b00b-aec422ac9195" ? "Together 5.5.9"
            : null;
        internal static bool ReviewedMpBuild(string mvid) => mvid == "b3b58466-cc0d-42b6-910c-d744dd135db2"
            || mvid == "bc7fb9ce-a635-410e-87b8-006459d9580a"
            || mvid == "a7ff0e26-0642-4ca2-92d6-660abe5130ce"
            || mvid == "d98d46bf-d556-4f1d-8163-0a97ad081a09";
        private ulong OwnerSteamId()
        {
            if (_ownerId.Value != 0) return _ownerId.Value;
            var bridge = Reflect.Type("DDEN.SteamBridge.BridgePlugin");
            return bridge?.GetProperty("ServerOwnerSteamId", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is ulong id ? id : 0;
        }
        public void DrawPage(Rect area)
        {
            GUI.Label(area, Summary + "\n\n" + T("在专服 QoL 界面保存和加载槽位。单机档归属游玩账号的 SteamID。")
                + "\n" + T("专服模式跳过本地角色／存活／站立检测，保存实际玩家检查点。")
                + "\n" + T("保存前的旧槽位保留在 DDEN-Profile/dden-slot-history。")
                + "\n" + T("只支持已核对的 QoL 1.1.5／1.1.6／1.1.7／1.1.8／1.1.9（及 1.1.x 契约兼容）与 MP 5.5.5／5.5.6／5.5.8／5.5.9；不新增自动存档。"), DdenUI.Wrap);
        }
        public bool DrawSettings(Rect area) => false;
        private void OnDestroy() { _lesHarmony?.UnpatchSelf(); _harmony?.UnpatchSelf(); DdenLocalization.Unregister(Config); }
    }
}
