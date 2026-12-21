using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using CUCoreLib.Networking;
using CUCoreLib.Registries;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace CUCharacterLib
{
    internal static partial class CharacterSaveCompat
    {
        // PlayerSavedState is a struct. Its fresh MindMemory dictionary survives struct copies
        // and belongs to exactly one disconnect snapshot. Never write into Together's dictionary.
        private static readonly ConditionalWeakTable<Dictionary<string, string>, JObject> Parked =
            new ConditionalWeakTable<Dictionary<string, string>, JObject>();
        private static MethodInfo _playerForBody, _playerFile;
        private const string RebuildCommand = "cuchar_rebuild";
        private const string RebuildChannel = "cucharacterlib.rebuild.v1";
        private static FieldInfo _localPlayer;
        private static PropertyInfo _slotArmed;
        private static bool _rebuildInstalled;
        private static float _nextClientRequest;
        private sealed class RebuildLimit { internal float Next; }
        private static readonly ConditionalWeakTable<Body, RebuildLimit> RebuildLimits = new ConditionalWeakTable<Body, RebuildLimit>();

        private static void InstallReconnect(Harmony harmony, Assembly mp)
        {
            var player = mp.GetType("Together.ScavPlayer");
            _playerForBody = player?.GetMethod("GetPlayerFromBody", All, null, new[] { typeof(Body) }, null);
            if (player != null)
                _playerFile = _savesystemPatchType?.GetMethod("PlayerSavePath", All, null, new[] { player }, null);
            try { InstallRebuild(mp, player); }
            catch (Exception ex) { Warn("self-rebuild registration failed: " + ex.GetBaseException().Message); }

            var state = mp.GetType("Together.PlayerSavedState");
            var signature = new[] { typeof(Body) };
            var capture = state?.GetConstructor(All, null, signature, null);
            var apply = state?.GetMethod("Apply", All, null, signature, null);
            if (capture == null || apply == null || state.GetField("MindMemory", All)?.FieldType != typeof(Dictionary<string, string>))
            {
                Warn("Together reconnect snapshot unavailable.");
                return;
            }
            harmony.Patch(capture, postfix: new HarmonyMethod(typeof(CharacterSaveCompat), nameof(ParkCharacter)));
            harmony.Patch(apply, prefix: new HarmonyMethod(typeof(CharacterSaveCompat), nameof(ResumeCharacter)));
        }

        private static void ParkCharacter(Body __0, Dictionary<string, string> ___MindMemory)
        {
            try
            {
                if (___MindMemory == null || !MultiplayerBridge.IsServer) return;
                if (Provider.Capture(__0) is JObject payload) Parked.Add(___MindMemory, payload);
            }
            catch (Exception ex) { Warn("park character: " + ex.GetBaseException().Message); }
        }

        private static void ResumeCharacter(Body __0, Dictionary<string, string> ___MindMemory)
        {
            try
            {
                if (___MindMemory == null || !MultiplayerBridge.IsServer || !Parked.TryGetValue(___MindMemory, out var payload)) return;
                Parked.Remove(___MindMemory);
                if (!RestoreRecorded(__0, payload, out var message, reconnect: true)) Warn(message);
                else Log("resumed character from Together disconnect snapshot.");
            }
            catch (Exception ex) { Warn("resume character: " + ex.GetBaseException().Message); }
        }

        private static bool RestoreRecorded(Body body, JObject payload, out string message, bool reconnect = false)
        {
            message = "没有可验证的自定义角色记录，未重建。";
            // Normal loads and exact in-memory transfers preserve older identities. Manual
            // reconstruction needs a positive record, since legacy builds also saved stat guesses.
            if (!reconnect && (payload?["selected"]?.Type != JTokenType.Boolean || !payload.Value<bool>("selected")))
            {
                message = "该存档没有明确的选角记录，拒绝重建。";
                return false;
            }
            if (body == null || payload == null || payload["id"]?.Type != JTokenType.String ||
                payload["instanceId"]?.Type != JTokenType.String ||
                !Guid.TryParseExact(payload.Value<string>("instanceId"), "N", out var instance) || instance == Guid.Empty ||
                !CharacterRegistry.TryGet(payload.Value<string>("id"), out var definition) || definition.IsNetworkPlaceholder ||
                !CharacterRegistry.TryGetTemplate(definition, out int template) || template != body.charType ||
                payload.Value<int?>("template") != template ||
                (payload["states"] != null && !(payload["states"] is JObject))) return false;

            if (CharacterRuntime.TryGetId(body, out var current) &&
                !(reconnect && CharacterIdentity.TryGetActive(body, out var provisional) && !provisional.RestoredFromSave))
            {
                // Do not roll back live cooldowns, inventory or persistent effects on repeated commands.
                if (!string.Equals(current, definition.Id, StringComparison.OrdinalIgnoreCase) ||
                    !CharacterIdentity.TryGetActive(body, out var active) || active.InstanceId != payload.Value<string>("instanceId"))
                {
                    message = "当前角色与存档实例不一致，未覆盖。";
                    return false;
                }
                CharacterNetwork.NotifyBodyRestored(body);
                message = "角色信息已存在，已请求重新同步。";
                return true;
            }
            Provider.Restore(body, payload, Provider.GetVersion(), null);
            if (!CharacterRuntime.Is(body, definition.Id) || !CharacterIdentity.TryGetActive(body, out var restored) ||
                restored.InstanceId != payload.Value<string>("instanceId")) return false;
            message = "已按存档恢复角色 " + definition.Id + "，未重置技能和装备。";
            return true;
        }

        private static void InstallRebuild(Assembly mp, Type player)
        {
            _localPlayer = player?.GetField("LocalPlayer", All);
            _slotArmed = _savesystemPatchType?.GetProperty("SlotArmed", All);
            var localOnly = mp.GetType("Together.Con")?.GetField("localonly_commands", All)?.GetValue(null) as ISet<string>;
            if (localOnly == null || _localPlayer == null || _playerForBody == null || _playerFile == null)
            {
                Warn("Self-rebuild unavailable on this Together version.");
                return;
            }
            // Together keeps local commands on the caller even in admin mode, and rejects
            // forwarding them through its server console. Never dispatch a cheat command.
            localOnly.Add(RebuildCommand);
            MultiplayerBridge.RegisterServerHandler(RebuildChannel, OnRebuildRequest);
            // ConsoleScript.Start skips all vanilla commands if the live list is already nonempty.
            // CCL queues early registrations until RegisterAllCommands finishes.
            ConsoleCommandRegistry.Register(RebuildCommand, "重新读取存档中的有效身份信息，并重建", Rebuild, isCheat: false);
            _rebuildInstalled = true;
        }

        private static void Rebuild(string[] args)
        {
            if (args == null || args.Length != 1) { Report("仅支持 cuchar_rebuild，不接受玩家编号或其他参数。"); return; }
            RequestSelfRebuild(Report);
        }

        internal static void RequestSelfRebuild(Action<string> onResult)
        {
            void Reply(string message)
            {
                try { onResult?.Invoke(message); }
                catch (Exception ex) { Warn("rebuild callback: " + ex.GetType().Name); }
            }
            try
            {
                if (!_rebuildInstalled || !MultiplayerBridge.IsRunning || IsLoadingPlayer || CharacterBoundItems.Loading)
                { Reply("请在联机世界加载完成后执行。"); return; }
                if (MultiplayerBridge.IsServer)
                {
                    if (!MultiplayerBridge.IsHost || !CharacterRuntime.TryGetLocalBody(out var body) || body == null ||
                        !IsHostPlayer(body))
                    { Reply("仅限玩家本人使用，专服控制台不能代为重建。"); return; }
                    Reply(RebuildFromSave(body));
                    return;
                }
                if (!CharacterRuntime.TryGetLocalBody(out var local) || !CharacterRuntime.IsBodySyncReady(local))
                { Reply("角色尚未同步完成，请稍后再试。"); return; }
                float now = UnityEngine.Time.unscaledTime;
                if (now < _nextClientRequest) { Reply("请稍后再试。"); return; }
                _nextClientRequest = now + 5f;
                if (!MultiplayerBridge.IsConnected || !MultiplayerApi.RequestServer(RebuildChannel, new JObject(),
                    reply => Reply((reply as JObject)?.Value<string>("message") ?? "主机未能确认重建结果。")))
                    Reply("请求发送失败，请确认已连接且主机已更新角色库。");
            }
            catch (Exception ex) { Warn("self-rebuild: " + ex.GetType().Name); Reply("重建请求失败。"); }
        }

        private static bool IsHostPlayer(Body body)
        {
            var local = _localPlayer.GetValue(null);
            return local != null && ReferenceEquals(local, _playerForBody.Invoke(null, new object[] { body }));
        }

        private static JToken OnRebuildRequest(uint sender, JToken packet)
        {
            // Identity is missing precisely when this is needed. Resolve only the transport sender.
            if (!MultiplayerBridge.IsRunning || !MultiplayerBridge.IsServer || sender == 0 ||
                !(packet is JObject request) || request.HasValues ||
                !CharacterNetwork.TryResolveBody(sender, out var body) || body == null ||
                !CharacterNetwork.TryResolveClientId(body, out var reverse) || reverse != sender || IsHostPlayer(body))
                return new JObject { ["message"] = "无法确认本人身份，请在角色加载完成后重试。" };
            return new JObject { ["message"] = RebuildFromSave(body) };
        }

        private static string RebuildFromSave(Body body)
        {
            if (!body.alive || IsLoadingPlayer || CharacterBoundItems.Loading) return "请在角色存活且加载完成后执行。";
            if (!CharacterRuntime.IsBodySyncReady(body)) return "角色尚未同步完成，请稍后再试。";
            var limit = RebuildLimits.GetValue(body, _ => new RebuildLimit());
            float now = UnityEngine.Time.unscaledTime;
            if (now < limit.Next) return "请稍后再试。";
            limit.Next = now + 5f;
            JObject payload;
            const string unavailable = "当前没有可读取的有效玩家存档，未重建。请等待自动存档或手动存档成功。";
            try
            {
                if (IsFlatSlotActive() && !GetBool(_slotArmed)) return unavailable;
                var playerObject = _playerForBody.Invoke(null, new object[] { body });
                var path = playerObject == null ? null : _playerFile.Invoke(null, new[] { playerObject }) as string;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return unavailable;
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length < 18 || bytes[0] != 0x1f || bytes[1] != 0x8b) return unavailable;
                var root = JObject.Parse(SaveSystem.Unzip(bytes));
                if (!(root["CUCoreLib"] is JObject ccl) || !(ccl["body"] is JObject savedBody) ||
                    !(savedBody[ProviderKey] is JObject record) || record["version"]?.Type != JTokenType.Integer ||
                    record.Value<int>("version") != Provider.GetVersion() || !(record["payload"] is JObject data))
                    return "存档缺少兼容的角色库记录，未重建。";
                payload = data;
            }
            catch (IOException) { return unavailable; }
            catch (InvalidDataException) { return unavailable; }
            catch (UnauthorizedAccessException) { return unavailable; }
            catch (Newtonsoft.Json.JsonException) { return unavailable; }
            catch (Exception ex) { Warn("read identity: " + ex.GetType().Name); return unavailable; }
            try
            {
                RestoreRecorded(body, payload, out var message);
                return message;
            }
            catch (Exception ex) { Warn("rebuild failed: " + ex.GetType().Name); return "读取或恢复失败，请检查主机存档。"; }
        }

        private static readonly MethodInfo ConsoleLog = typeof(ConsoleScript).GetMethod("LogToConsole", All, null, new[] { typeof(string) }, null);
        private static void Report(string message)
        {
            Log(message);
            if (ConsoleScript.instance != null)
                ConsoleLog?.Invoke(ConsoleScript.instance, new object[] { "[CUCharacterLib] " + message });
        }
    }
}
