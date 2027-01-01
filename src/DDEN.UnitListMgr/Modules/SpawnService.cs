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
        private static string RequestName(SpawnRequest r) => r?.BlockId > 0 ? "Block #" + r.BlockId : Catalog.DisplayName(r?.ItemId ?? "", r?.IsEntity == true);
        internal void ShowFailure(string message, bool quick = false) { QuickFeedback = quick; Status = message; Notice = NoticeKind.Failure; }
        internal bool ShowToast => _status.Length != 0 && !(QuickFeedback && Busy) && (Busy || Time.unscaledTime < NoticeUntil);
        internal string ToastText => !QuickFeedback ? Status : Notice == NoticeKind.Success ? UnitListPlugin.T("生成成功", "Item created")
            : UnitListPlugin.T("生成失败，请打开面板查看详细错误。", "Creation failed. Open the panel for details.");
        internal bool Busy => _pending != null;
        internal bool Registered => _handler != null;
        internal bool Enabled = true;
        internal static Body LocalBody => PlayerCamera.main != null ? PlayerCamera.main.body : null;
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
        private JObject ExecuteCore(SpawnRequest r, Body body, bool remote, uint sender)
        {
            string invalid = SpawnRules.Validate(r);
            if (invalid != null) return Error(invalid);
            string key = sender + ":" + r.RequestId;
            if (_completed.TryGet(key, out var previous)) return previous;
            if (remote && !GuestChannelReady) return Error("CCL multiplayer bridge is not ready");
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
                if (r.BlockId != 0)
                {
                    if (!CanSyncBlocks) return Error("Block synchronization unavailable");
                    if (!BlockPlacement.Target(world, at, r.BlockId, out var cell))
                        return Error("Invalid or occupied terrain cell");
                    Remember(key, Error("Request already started"));
                    world.SetBlock(cell, r.BlockId);
                    if (world.GetBlock(cell) != r.BlockId) throw new InvalidOperationException("Terrain change rejected");
                    made = 1;
                    AchievementPolicy.Mark(UnitListPlugin.DisableAchievementsOnSpawn, made);
                    result = new JObject { ["ok"] = true, ["count"] = made };
                }
                else if (r.IsEntity)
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
