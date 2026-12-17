using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.ServerManager.Support
{
    public sealed partial class SupportPlugin
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static object Call(Type type, string method, params object[] args)
            => type.GetMethods(All).Single(m => m.Name == method).Invoke(null, args);
        private static object Static(Type type, string member)
            => type.GetField(member, All)?.GetValue(null) ?? type.GetProperty(member, All)?.GetValue(null);
        private static Body BodyOf(Type type, object player) => (Body)type.GetField("body").GetValue(player);
        private object[] Players() => ((IDictionary)_player.GetField("ClientIdToPlayerDict").GetValue(null)).Values.Cast<object>().ToArray();
        private void InstallRoleGuard()
        {
            var loadPatch = Reflect.Type("Together.SaveSystem_LoadGame_MultiplayerPatch");
            DedicatedRoleGuard.Active = QolDedicatedHooks.Active;
            DedicatedRoleGuard.ForcedLoad = () => (bool)loadPatch.GetField("force", All).GetValue(null);
            DedicatedRoleGuard.GetCameraBody = () => PlayerCamera.main == null ? null : PlayerCamera.main.body;
            DedicatedRoleGuard.SetCameraBody = body => { if (PlayerCamera.main != null) PlayerCamera.main.body = (Body)body; };
            DedicatedRoleGuard.IsRemoteBody = body => Players().Any(player => BodyOf(_player, player) == (Body)body
                && !(bool)_player.GetProperty("IsLocal").GetValue(player));
            DedicatedRoleGuard.Report = message => _log.Info(message);
            DedicatedRoleGuard.Install(_harmony, loadPatch.GetMethod("Prefix", All), typeof(SaveSystem).GetMethod("TryLoadGame"),
                Reflect.Type("Together.ServerMain").GetMethod("FixedUpdate", All));
            var dedicatedSettings = Reflect.Type("Together.DedicatedSettings");
            var charSelect = Reflect.Type("Together.CharacterSelectWait");
            var hostTransfer = Reflect.Type("Together.LobbyHostTransfer");
            if (dedicatedSettings?.GetMethod("ForceFreshRun", All) != null && charSelect != null && hostTransfer != null)
            {
                var onStartOrLoad = charSelect.GetMethod("OnStartOrLoadClicked", All, null, new[] { typeof(bool) }, null);
                var hostBeginLoad = charSelect.GetMethod("HostBeginLoadRun", All, null, Type.EmptyTypes, null);
                var hostContinue = charSelect.GetMethod("HostContinueDirectly", All, null, Type.EmptyTypes, null);
                var allowRun = hostTransfer.GetMethod("AllowRun", All, null, new[] { typeof(bool) }, null);
                var netRunning = _net.GetProperty("IsRunning", All);
                var netServer = _net.GetProperty("IsServer", All);
                if (onStartOrLoad != null && hostContinue != null && allowRun != null && netRunning != null && netServer != null)
                {
                    DedicatedRoleGuard.InstallDedicatedLoadGuard(
                        _harmony,
                        onStartOrLoad,
                        hostBeginLoad,
                        () => (bool)allowRun.Invoke(null, new object[] { true })
                            && (bool)netRunning.GetValue(null)
                            && (bool)netServer.GetValue(null),
                        () => hostContinue.Invoke(null, null));
                    _log.Info("Dedicated CharacterSelectWait load guard installed (preserves QoL host bundle load).");
                }
            }
        }
        private void WriteDedicatedSlot(string stage, string fileName)
        {
            var world = WorldGeneration.world;
            if (world == null || !world.worldExists || world.generatingWorld) throw new IOException(DDEN.ExAPP.ExText.Get("请等待专服世界加载完成后再保存。"));
            var saves = Reflect.Type("Together.SavesystemPatch");
            if ((bool)Static(saves, "PreserveSave") || (bool)Static(saves, "InDebugMap")) throw new IOException(DDEN.ExAPP.ExText.Get("练习／调试世界保持原保存限制，不写入普通槽位。"));
            object[] players = Players().Where(p => BodyOf(_player, p) != null).ToArray();
            if (players.Length == 0) throw new IOException(DDEN.ExAPP.ExText.Get("当前没有可采集的玩家角色；未用旧检查点冒充本次存档。"));
            string live = (string)Static(saves, "SessionSaveFolder");
            SlotTransaction.CheckPath(live); Directory.CreateDirectory(live); SlotTransaction.CheckTree(live);
            Type checkpoint = Reflect.Type("Together.PlayerCheckpoint");
            MethodInfo playerSavePathMethod = saves.GetMethod("PlayerSavePath", All);
            string first = null;
            foreach (object player in players)
            {
                string id = (string)_player.GetMethod("GetPersistentId").Invoke(player, null);
                if (string.IsNullOrWhiteSpace(id) || id == "." || id == ".." || id != Path.GetFileName(id)
                    || id.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) throw new IOException(DDEN.ExAPP.ExText.Get("无效角色存档身份。"));
                string save = playerSavePathMethod != null
                    ? playerSavePathMethod.Invoke(null, new[] { player }) as string
                    : Path.Combine(live, id, "save.sv");
                if (string.IsNullOrWhiteSpace(save)) throw new IOException(DDEN.ExAPP.ExText.Get("无效角色存档路径。"));
                SlotTransaction.CheckPath(save);
                DateTime before = File.GetLastWriteTimeUtc(save);
                Call(checkpoint, "WriteOne", player, false);
                if (!File.Exists(save) || File.GetLastWriteTimeUtc(save) <= before) throw new IOException(DDEN.ExAPP.ExText.Get("玩家检查点未完成，槽位保持原样：") + id);
                JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(save)));
                if (first == null) first = save;
            }
            string headerName = Static(saves, "HeaderName") as string;
            if (string.IsNullOrWhiteSpace(headerName)) headerName = "mp_rules.json";
            string rules = Path.Combine(live, headerName); DateTime rulesBefore = File.GetLastWriteTimeUtc(rules);
            Call(checkpoint, "WriteRules", true);
            if (!File.Exists(rules) || File.GetLastWriteTimeUtc(rules) <= rulesBefore) throw new IOException(DDEN.ExAPP.ExText.Get("多人规则未完成写入，槽位保持原样。"));
            string bundleName = Path.GetFileNameWithoutExtension(fileName) + ".mp", bundle = Path.Combine(stage, bundleName);
            CopyTree(live, bundle);
            // The root is a world/header carrier. It is never loaded into a dedicated host body.
            File.Copy(first, Path.Combine(bundle, "save.sv"), true);
            File.Copy(first, Path.Combine(stage, fileName), true);
            Type compat = Reflect.Type("QoL_Unknown.MultiplayerCompat"); object[] capture = { null };
            string worldState = Path.Combine(bundle, "qol_worldgen_state.txt");
            if ((bool)Call(compat, "TryCaptureHostWorldgenState", capture)) File.WriteAllText(worldState, (string)capture[0]);
            else if (File.Exists(worldState)) File.Delete(worldState);
            var seed = Reflect.Type("QoL_Unknown.SeedManager");
            var timer = Reflect.Type("QoL_Unknown.TimerMenuPatcher");
            var header = JObject.Parse(File.ReadAllText(rules));
            var meta = new JObject
            {
                ["SaveKind"] = "MultiplayerHostBundle", ["MultiplayerBundleName"] = bundleName,
                ["SavedDuringMultiplayer"] = true, ["UseVanillaLayerSpawn"] = true, ["Unchipped"] = WorldGeneration.unchipped,
                ["LocationName"] = world.TotalDepthString() + " Deep", ["Timestamp"] = DateTime.Now.ToString("g"),
                ["BiomeIndex"] = world.biomeDepth, ["PlayerPosition"] = new JObject { ["x"] = 0, ["y"] = 0, ["z"] = 0 },
                ["SeedInput"] = JToken.FromObject(Static(seed, "InputString") ?? ""),
                ["SeedValue"] = JToken.FromObject(Static(seed, "CurrentSeed")),
                ["SeedFormatVersion"] = JToken.FromObject(Static(seed, "SeedFormatVersion")),
                ["IGTSeconds"] = JToken.FromObject(Call(timer, "GetIGT")),
                ["RTASeconds"] = (float)((TimeSpan)Call(timer, "GetRTA")).TotalSeconds,
                ["LoadedFromMenu"] = JToken.FromObject(Static(Reflect.Type("QoL_Unknown.SaveSystemPatcher"), "LoadedFromMenu")),
                ["RadLinePosY"] = RadiationLine.line == null ? 0 : RadiationLine.line.transform.position.y,
                ["RadLineActive"] = RadiationLine.line != null && RadiationLine.line.active,
                ["RadLineRemainingSeconds"] = world.maxTimePerLayer > 0 ? JToken.FromObject(Mathf.Max(0, world.maxTimePerLayer - world.layerTimeSpent)) : JValue.CreateNull(),
                ["Mods"] = JToken.FromObject(Call(Reflect.Type("QoL_Unknown.ModManagementSettings"), "CaptureLoadedMods")),
                ["MultiplayerSaveId"] = (string)header["SAVEID"], ["KrokoshaSaveId"] = (string)header["SAVEID"],
                ["MultiplayerVersion"] = (string)header["MPVERSION"], ["KrokoshaMpVersion"] = (string)header["MPVERSION"],
                ["MultiplayerGameVersion"] = (string)header["GAMEVERSION"], ["KrokoshaGameVersion"] = (string)header["GAMEVERSION"]
            };
            File.WriteAllText(Path.Combine(stage, fileName + ".meta"), meta.ToString(Formatting.Indented));
            _log.Info(DDEN.ExAPP.ExText.Get("专服检查点槽位已采集：") + players.Length + DDEN.ExAPP.ExText.Get(" 个角色；等待槽位提交。"));
        }
        private static void CopyTree(string source, string target)
        {
            SlotTransaction.CheckTree(source); SlotTransaction.CheckPath(target); Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            foreach (string directory in Directory.GetDirectories(source)) CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
