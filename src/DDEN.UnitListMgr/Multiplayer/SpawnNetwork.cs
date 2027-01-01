using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.UnitListMgr
{
    internal sealed partial class SpawnService
    {
        private const string Channel = "dden.unitlist.spawn.v1";
        private readonly RequestLedger<JObject> _completed = new RequestLedger<JObject>();
        private readonly Dictionary<uint, float> _next = new Dictionary<uint, float>();
        private Delegate _handler;
        private bool _networkWasRunning;
        private float _nextRegister;
        private string _pending;
        private float _deadline;
        internal static bool MultiplayerActive => Mp.IsRunning;
        private static bool CanSyncBlocks
        {
            get
            {
                if (!Mp.IsRunning) return true;
                if (!Mp.IsServer || !(Reflect.GetStatic("Together.SharedMain", "LocalWorldIsGenerated") is true)
                    || !(Reflect.GetStatic("Together.WorldChunkSync", "_TILE_SYNC_ENABLED") is true)) return false;
                // Only accept multiplayer edits when Together actually intercepts this overload.
                var set = typeof(WorldGeneration).GetMethod("SetBlock", new[] { typeof(Vector2Int), typeof(ushort) });
                var patches = set == null ? null : HarmonyLib.Harmony.GetPatchInfo(set);
                if (patches == null) return false;
                foreach (var prefix in patches.Prefixes)
                    if (prefix.PatchMethod?.DeclaringType?.FullName == "Together.WorldGeneration_SetBlock_MultiplayerPatch")
                        return true;
                return false;
            }
        }

        private static bool Rule(string name) => Catalog.Read(Reflect.GetStatic("Together.Multiplayer", "rules"), name) is bool flag && flag;
        internal static bool CanGive(bool remote)
        {
            if (!Mp.IsRunning) return true; // Single-player must not even read Together rules.
            return SpawnRules.Allowed(true, Rule("sv_cheats"), remote, Rule("AllowClientCheatCommands"));
        }
        internal static bool IsGuest => Mp.IsRunning && !Mp.IsServer;
        internal bool GuestChannelReady => Mp.CoreReady && Registered;
        internal bool CanSubmit
        {
            get
            {
                bool guest = IsGuest;
                return !Busy && (!guest || GuestChannelReady) && CanGive(guest);
            }
        }

        internal void Tick()
        {
            bool running = Mp.IsRunning;
            if (running != _networkWasRunning)
            {
                _completed.Clear(); _next.Clear(); _pending = null;
                _networkWasRunning = running;
            }
            if (Mp.CoreReady && _handler == null && Time.unscaledTime >= _nextRegister)
            {
                _nextRegister = Time.unscaledTime + 5;
                TryRegister();
            }
            if (_pending != null && Time.unscaledTime > _deadline)
            {
                _pending = null;
                Status = UnitListPlugin.T("主机未确认请求；请检查主机是否安装物品工具。为避免重复生成，不会自动重试。", "No host confirmation. Check the host has UnitListMgr. The request will not be retried automatically.");
            }
        }

        private void TryRegister()
        {
            if (!Mp.CoreReady) return;
            try
            {
                var bridge = Reflect.Type("CUCoreLib.Networking.MultiplayerBridge");
                if (bridge == null) return;
                foreach (var method in bridge.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    var args = method.GetParameters();
                    if (method.Name != "RegisterServerHandler" || args.Length != 2 || args[0].ParameterType != typeof(string)) continue;
                    var invoke = args[1].ParameterType.GetMethod("Invoke");
                    var parameters = invoke?.GetParameters();
                    if (parameters == null || parameters.Length != 2 || parameters[0].ParameterType != typeof(uint)
                        || parameters[1].ParameterType != typeof(JToken) || invoke.ReturnType != typeof(JToken)) continue;
                    var handler = Delegate.CreateDelegate(args[1].ParameterType, this, GetType().GetMethod(nameof(Receive), BindingFlags.NonPublic | BindingFlags.Instance));
                    method.Invoke(null, new object[] { Channel, handler });
                    _handler = handler; return;
                }
                // No sender-aware bridge: fail closed, never trust an ID supplied in JSON.
            }
            catch (Exception ex) { UnitListPlugin.Log.Debug("Register spawn channel: " + ex.GetBaseException().Message); }
        }

        private JToken Receive(uint sender, JToken payload)
        {
            if (!Enabled || !Mp.CoreReady || !Mp.IsRunning || !Mp.IsServer) return Error("Host module unavailable");
            try
            {
                if (payload == null || payload.ToString(Newtonsoft.Json.Formatting.None).Length > 8192) return Error("Invalid packet");
                // The bridge supplies sender. The request deliberately has no player identity field.
                var get = Reflect.Type("Together.ScavPlayer")?.GetMethod("GetBodyFromClientId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (get == null || sender > ushort.MaxValue) return Error("No authenticated player");
                object id = Activator.CreateInstance(get.GetParameters()[0].ParameterType, (ushort)sender);
                var body = get.Invoke(null, new[] { id }) as Body;
                return Execute(payload.ToObject<SpawnRequest>(), body, true, sender);
            }
            catch (Exception ex)
            {
                var failed = Error("Invalid request: " + ex.GetBaseException().Message);
                Record(null, null, true, sender, failed);
                return failed;
            }
        }

        internal void Submit(SpawnRequest request)
        {
            if (!Enabled || Busy) return;
            QuickFeedback = request?.AtCursor == true;
            _requestedName = request == null ? "" : RequestName(request);
            string problem = SpawnRules.Validate(request);
            if (problem != null && Mp.IsRunning && !Mp.IsServer) { Status = problem; return; }
            if (Mp.IsRunning && !Mp.IsServer && !CanGive(true))
            {
                Status = UnitListPlugin.T("需要主机允许作弊；客机还需要“允许客机作弊”。", "Enable host cheats; guests also require Allow client cheats."); return;
            }
            if (Mp.IsRunning && !Mp.IsServer)
            {
                if (!GuestChannelReady) { Status = UnitListPlugin.T("当前 CCL 联机桥不支持安全的物品请求。", "A sender-aware CCL bridge is required."); return; }
                string pending = _pending = request.RequestId; _deadline = Time.unscaledTime + 8;
                if (!Mp.RequestServer(Channel, request, result =>
                {
                    if (_pending != pending) return;
                    _pending = null; SetResult(result);
                })) { _pending = null; Status = UnitListPlugin.T("请求未发送。", "Request was not sent."); }
                else if (_pending != null) Status = UnitListPlugin.T("等待主机确认…", "Waiting for host…");
            }
            else SetResult(Execute(request, LocalBody, false, 0));
        }
        private void Record(SpawnRequest r, Body body, bool remote, uint sender, JObject result)
        {
            string playerName = remote ? UnitListPlugin.T("客机 #", "Guest #") + sender : UnitListPlugin.T("本机玩家", "Local player");
            try
            {
                var players = (Mp.IsRunning ? Reflect.GetStatic("Together.ScavPlayer", "BodyToPlayerDict") : null) as System.Collections.IDictionary;
                object player = body != null && players != null && players.Contains(body) ? players[body] : null;
                var display = Reflect.Type("DDEN.MPfix.PlayerNameRepair")?.GetMethod("Display", BindingFlags.NonPublic | BindingFlags.Static);
                string name = player != null ? display?.Invoke(null, new[] { player }) as string ?? Catalog.Read(player, "playerName") as string : null;
                if (!string.IsNullOrWhiteSpace(name)) playerName = name;
            }
            catch { }
            string parameters = r == null ? "" : JObject.FromObject(r).ToString(Newtonsoft.Json.Formatting.None);
            string detail = result?["error"]?.ToString() ?? "";
            Journal.Add(new SpawnRecord {
                Time = DateTime.Now, Player = playerName, Sender = sender, ItemId = r?.ItemId ?? "?", ItemName = RequestName(r),
                Requested = r?.Count ?? 0, Created = result?["count"]?.Value<int>() ?? 0,
                Success = result?["ok"]?.Value<bool>() == true,
                Mode = r?.BlockId > 0 ? "block" : r?.IsEntity == true ? "entity" : r?.AtCursor == true ? "cursor" : r?.GiveToSelf == true ? "give" : "feet",
                X = result?["x"]?.Value<float>() ?? (r?.AtCursor == true ? r.X : body != null ? body.transform.position.x : 0),
                Y = result?["y"]?.Value<float>() ?? (r?.AtCursor == true ? r.Y : body != null ? body.transform.position.y : 0),
                Detail = detail.Length > 2048 ? detail.Substring(0, 2048) : detail,
                Parameters = parameters.Length > 8192 ? parameters.Substring(0, 8192) : parameters
            });
        }
    }
}
