using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.UnitListMgr
{
    internal sealed class SpawnService
    {
        private const string Channel = "dden.unitlist.spawn.v1";
        private readonly RequestLedger<JObject> _completed = new RequestLedger<JObject>();
        private readonly Dictionary<uint, float> _next = new Dictionary<uint, float>();
        private Delegate _handler;
        private bool _networkWasRunning;
        private float _nextRegister;
        private string _pending;
        private float _deadline;
        private string _status = "", _requestedName = "";
        internal readonly SpawnJournal Journal = new SpawnJournal();
        internal bool QuickFeedback { get; private set; }
        internal NoticeKind Notice { get; private set; }
        internal float NoticeUntil { get; private set; }
        internal string Status
        {
            get => _status;
            set
            {
                _status = value ?? "";
                Notice = Busy ? NoticeKind.Waiting : NoticeKind.Failure;
                NoticeUntil = Time.unscaledTime + 10;
            }
        }
        internal void ShowFailure(string message, bool quick = false) { QuickFeedback = quick; Status = message; Notice = NoticeKind.Failure; }
        internal bool ShowToast => _status.Length != 0 && !(QuickFeedback && Busy) && (Busy || Time.unscaledTime < NoticeUntil);
        internal string ToastText => !QuickFeedback ? Status : Notice == NoticeKind.Success ? UnitListPlugin.T("生成成功", "Item created")
            : UnitListPlugin.T("生成失败，请打开面板查看详细错误。", "Creation failed. Open the panel for details.");
        internal bool Busy => _pending != null;
        internal bool Registered => _handler != null;
        internal bool Enabled = true;
        internal static Body LocalBody => PlayerCamera.main != null ? PlayerCamera.main.body : null;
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
            _requestedName = request == null ? "" : Catalog.DisplayName(request.ItemId ?? "", request.IsEntity);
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
        private void SetResult(JToken response)
        {
            if (response?["achievementsDisabled"]?.Value<bool>() == true) SteamManager.disableAchievements = true;
            if (response?["ok"]?.Value<bool>() == true)
            {
                int count = response["count"]?.Value<int>() ?? 0;
                bool giveRequested = response["giveRequested"]?.Value<bool>() == true;
                int given = response["given"]?.Value<int>() ?? 0;
                if (giveRequested && count > 0)
                {
                    if (given >= count)
                        Status = UnitListPlugin.T("已给予 ", "Given ") + count;
                    else if (given > 0)
                        Status = UnitListPlugin.T($"已生成 {count}（入包 {given}，其余落于身旁）", $"Created {count} ({given} given, rest dropped)");
                    else
                        Status = UnitListPlugin.T($"已生成 {count}（背包已满，已落于身旁）", $"Created {count} (inventory full, dropped nearby)");
                }
                else
                {
                    Status = UnitListPlugin.T("已生成 ", "Created ") + count;
                }
            }
            else Status = UnitListPlugin.T("生成未完成：", "Creation incomplete: ") + (response?["error"]?.ToString() ?? "No response")
                + (response?["count"]?.Value<int>() > 0 ? " (" + response["count"] + ")" : "");
            Notice = response?["ok"]?.Value<bool>() == true ? NoticeKind.Success : NoticeKind.Failure;
            NoticeUntil = Time.unscaledTime + (Notice == NoticeKind.Success ? 5 : 10);
            if (Notice == NoticeKind.Success) _status = _requestedName + " · " + _status;
        }
        private static JObject Error(string text, int count = 0) => new JObject { ["ok"] = false, ["error"] = text, ["count"] = count };

        private JObject Execute(SpawnRequest r, Body body, bool remote, uint sender)
        {
            if (SpawnRules.Validate(r) == null && _completed.TryGet(sender + ":" + r.RequestId, out var cached)) return cached;
            JObject result;
            try { result = ExecuteCore(r, body, remote, sender); }
            catch (Exception ex) { result = Error(ex.GetBaseException().Message); }
            Record(r, body, remote, sender, result);
            return result;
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
                Time = DateTime.Now, Player = playerName, Sender = sender, ItemId = r?.ItemId ?? "?", ItemName = Catalog.DisplayName(r?.ItemId ?? "", r?.IsEntity == true),
                Requested = r?.Count ?? 0, Created = result?["count"]?.Value<int>() ?? 0,
                Success = result?["ok"]?.Value<bool>() == true,
                Mode = r?.IsEntity == true ? "entity" : r?.AtCursor == true ? "cursor" : r?.GiveToSelf == true ? "give" : "feet",
                X = result?["x"]?.Value<float>() ?? (r?.AtCursor == true ? r.X : body != null ? body.transform.position.x : 0),
                Y = result?["y"]?.Value<float>() ?? (r?.AtCursor == true ? r.Y : body != null ? body.transform.position.y : 0),
                Detail = detail.Length > 2048 ? detail.Substring(0, 2048) : detail,
                Parameters = parameters.Length > 8192 ? parameters.Substring(0, 8192) : parameters
            });
        }
        private JObject ExecuteCore(SpawnRequest r, Body body, bool remote, uint sender)
        {
            string invalid = SpawnRules.Validate(r);
            if (invalid != null) return Error(invalid);
            string key = sender + ":" + r.RequestId;
            if (_completed.TryGet(key, out var previous)) return previous;
            if (remote && !Mp.CoreReady) return Error("CCL multiplayer bridge is not ready");
            if (!SpawnPolicy.AllowsGuest(remote, UnitListPlugin.AllowGuestSpawn)) return Error("Host disabled guest item spawning");
            if (!CanGive(remote)) return Error("Host cheats / client cheats disabled");
            var world = WorldGeneration.world;
            if (body == null || !body.alive || world == null || !world.worldExists || world.generatingWorld
                || Catalog.Read(world, "doingRegen") is bool regenerating && regenerating)
                return Error("Player/world not ready");
            if (remote)
            {
                if (_next.TryGetValue(sender, out float next) && Time.unscaledTime < next) return Error("Please wait before generating more items");
                _next[sender] = Time.unscaledTime + 0.08f;
            }
            Vector2 at = Feet(body);
            if (r.AtCursor)
            {
                at = new Vector2(r.X, r.Y);
                // Also bounds native Item.Start's player-proximity network registration path.
                if ((at - (Vector2)body.transform.position).sqrMagnitude > 60 * 60) return Error("Cursor must be within 60 m of your player");
            }
            int made = 0;
            int given = 0;
            JObject result;
            try
            {
                if (r.IsEntity)
                {
                    var prefab = Catalog.EntityPrefab(r.ItemId);
                    if (prefab == null || prefab.GetComponent<BuildingEntity>() == null)
                        return Error("Template has no BuildingEntity");
                    Remember(key, Error("Request already started"));
                    for (int i = 0; i < r.Count; i++)
                    {
                        Vector2 pos = at + new Vector2((i - (r.Count - 1) * 0.5f) * 0.6f, 0f);
                        var obj = CreateEntity(r.ItemId, pos);
                        if (obj == null) throw new InvalidOperationException("Entity factory returned no object");
                        var building = obj.GetComponent<BuildingEntity>();
                        if (building == null) { UnityEngine.Object.Destroy(obj); throw new InvalidOperationException("Template has no BuildingEntity"); }
                        building.blockPlacedOn = world.WorldToBlockPos(pos + Vector2.down);
                        made++;
                        AchievementPolicy.Mark(UnitListPlugin.DisableAchievementsOnSpawn, made);
                    }
                    result = new JObject { ["ok"] = true, ["count"] = made };
                }
                else
                {
                    var spec = Catalog.Inspect(r.ItemId);
                    invalid = CheckProperties(r, spec);
                    if (invalid != null) return Error(invalid);
                    // Record before side effects. Replayed bridge requests cannot create a second copy.
                    Remember(key, Error("Request already started"));
                    for (int i = 0; i < r.Count; i++)
                    {
                        var obj = Create(r.ItemId, at + new Vector2(i * 0.06f, 0));
                        if (obj == null) throw new InvalidOperationException("Item factory returned no object");
                        var item = obj.GetComponent<Item>();
                        if (item == null) { UnityEngine.Object.Destroy(obj); throw new InvalidOperationException("Template has no Item"); }
                        made++;
                        AchievementPolicy.Mark(UnitListPlugin.DisableAchievementsOnSpawn, made);
                        Apply(item, r);
                        if (r.GiveToSelf && TryGiveToBody(body, item))
                            given++;
                    }
                    result = new JObject { ["ok"] = true, ["count"] = made, ["giveRequested"] = r.GiveToSelf, ["given"] = given };
                }
            }
            catch (Exception ex)
            {
                result = Error(ex.GetBaseException().Message, made);
            }
            result["x"] = at.x; result["y"] = at.y;
            result["achievementsDisabled"] = made > 0 && SteamManager.disableAchievements;
            Remember(key, result);
            return result;
        }
        private void Remember(string key, JObject result)
        {
            _completed.Put(key, result, Time.unscaledTime);
        }
        private static bool TryGiveToBody(Body body, Item item)
        {
            if (body == null || item == null) return false;
            try
            {
                body.AutoPickUpItem(item);
                return item != null && item.transform.parent != null && item.transform.parent.GetComponentInParent<Body>() == body;
            }
            catch
            {
                return false;
            }
        }
        private static Vector2 Feet(Body body)
        {
            Vector2 at = body.transform.position;
            float lowest = at.y;
            if (body.legLimbs != null)
                foreach (var limb in body.legLimbs)
                    if (limb != null)
                    {
                        var col = limb.GetComponent<Collider2D>();
                        lowest = Mathf.Min(lowest, col != null ? col.bounds.min.y : limb.transform.position.y);
                    }
            return new Vector2(at.x, Mathf.Max(lowest + 0.95f, at.y - 0.1f));
        }
        private static string CheckProperties(SpawnRequest r, ItemDefaults s)
        {
            if (r.Rounds.HasValue && (!s.MaxRounds.HasValue || r.Rounds > s.MaxRounds)) return "Ammunition exceeds capacity";
            if (r.HasMagazine.HasValue && !s.HasGun) return "Item is not a gun";
            if (s.UsesMagazine && r.Rounds > 0 && r.HasMagazine != true) return "No magazine is installed";
            if (r.Battery != null)
            {
                if (!s.HasBattery) return "Item has no battery slot";
                if (r.Battery.Length != 0 && (!Item.GlobalItems.TryGetValue(r.Battery, out var info)
                    || !(info is BatteryInfo battery) || battery.maxCharge > s.BatteryLimit)) return "Incompatible battery";
            }
            if (r.Liquids != null)
            {
                if (s.Capacity <= 0) return "Item has no liquid capacity";
                float amount = 0;
                foreach (var liquid in r.Liquids)
                {
                    if (!global::Liquids.Registry.ContainsKey(liquid.Id)) return "Unknown liquid";
                    amount += liquid.Amount;
                }
                if (!SpawnRules.Finite(amount) || amount > s.Capacity + 0.0001f) return "Liquid exceeds capacity";
                if (r.Condition.HasValue) return "Liquid quantity determines container condition";
            }
            return null;
        }
        private static GameObject CreateEntity(string id, Vector2 at)
        {
            if (Resources.Load<GameObject>(id) != null) return Utils.Create(id, at, 0);
            var factory = Reflect.Type("CUCoreLib.Helpers.CustomInstantiate")?.GetMethod("InstantiateReturn", new[] { typeof(string), typeof(Vector3), typeof(Quaternion), typeof(float?) });
            if (factory == null) throw new InvalidOperationException("CCL entity factory is unavailable");
            return factory.Invoke(null, new object[] { id, (Vector3)at, Quaternion.identity, null }) as GameObject;
        }

        private static GameObject Create(string id, Vector2 at)
        {
            GameObject obj;
            if (Resources.Load<GameObject>(id) != null) obj = Utils.Create(id, at, 0);
            else
            {
                var factory = Reflect.Type("CUCoreLib.Helpers.CustomInstantiate")?.GetMethod("InstantiateReturn", new[] { typeof(string), typeof(Vector3), typeof(Quaternion), typeof(float?) });
                if (factory == null) throw new InvalidOperationException("CCL item factory is unavailable");
                obj = factory.Invoke(null, new object[] { id, (Vector3)at, Quaternion.identity, null }) as GameObject;
            }
            // Consume CCL's pending battery initialization BEFORE applying user overrides and
            // BEFORE native Item.Start registers the initial network state. Never spawn twice.
            var item = obj != null ? obj.GetComponent<Item>() : null;
            var initialize = Reflect.Type("CUCoreLib.Patches.ItemRegistryPatches")?.GetMethod("ApplyCustomItemRuntime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (item != null && initialize != null) initialize.Invoke(null, new object[] { item, false, false });
            return obj;
        }
        private static void Apply(Item item, SpawnRequest r)
        {
            var ammo = item.GetComponent<AmmoScript>();
            if (ammo != null) ammo.rounds = r.Rounds ?? ammo.maxRounds;
            var gun = item.GetComponent<GunScript>();
            if (gun != null)
            {
                gun.hasMag = r.HasMagazine ?? false;
                gun.roundsInMag = r.Rounds ?? 0;
                gun.roundInChamber = GunScript.RoundInChamber.None;
            }
            var battery = item.GetComponent<BatteryItem>();
            if (r.Battery != null && battery != null)
            {
                battery.batteryType = r.Battery;
                battery.maxCharge = r.Battery.Length == 0 ? 0 : ((BatteryInfo)Item.GlobalItems[r.Battery]).maxCharge;
                if (r.Battery.Length == 0) item.condition = 0;
            }
            if (r.Liquids != null)
            {
                var container = item.GetComponent<WaterContainerItem>();
                if (container == null) throw new InvalidOperationException("Liquid component was not initialized");
                container.stack = new List<LiquidStack>();
                foreach (var liquid in r.Liquids) container.stack.Add(new LiquidStack(liquid.Id, liquid.Amount));
                container.UpdateCondition();
            }
            if (r.Condition.HasValue && (battery == null || battery.hasBattery)) item.condition = r.Condition.Value;
        }
    }
}
