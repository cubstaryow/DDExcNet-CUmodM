using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CUCoreLib.Helpers;
using CUCoreLib.Saving;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    public enum BindingKind { Intrinsic, Soulbound, RaceRestricted, Temporary }
    public enum BoundOperation { Pickup, Wear, Use, Craft, Transfer, Store, Trade }

    public class BoundItemRegistration
    {
        public string CharacterId;
        public string ItemId;
        public string SlotId;
        public string DesiredWearLimb = "UpTorso";
        public int WearableVisualOffset = -1000;
        public float Condition = 1f;
        public string BindingId;
        public BindingKind Kind = BindingKind.Intrinsic;
        public bool AllowCrafting = true;
        public bool AllowIngredientConsumption;
        public bool InfiniteDurability = true;
        public bool RestoreWhenMissing = true;
        public bool RemoveOnCharacterChange = true;
        public bool PreventManualRemoval = true;
    }

    public sealed class BoundItemDefinition : BoundItemRegistration { }

    // No Update. Changes of parent only enqueue work after the game's move has settled.
    internal sealed class BoundItemOwner : MonoBehaviour
    {
        internal Body Owner;
        internal string InstanceId;
        internal string BindingId;
        internal bool Retired;
        internal Item Item;
        private void OnTransformParentChanged()
        {
            if (!Retired && Owner != null) CharacterBoundItems.QueueEnsure(Owner);
        }
        private void OnDestroy()
        {
            CharacterBoundItems.Unindex(this);
            if (!Retired && Owner != null && Owner.alive) CharacterBoundItems.QueueEnsure(Owner);
        }
    }

    internal sealed class BoundItemSaveProvider : IItemSaveProvider
    {
        public int GetVersion() => 1;
        public JToken Capture(Item item, string key)
        {
            if (item == null || !CharacterBoundItems.TryGetRegistration(item.id, out _)) return null;
            var tag = item.GetComponent<BoundItemOwner>();
            if (tag == null || tag.Retired || string.IsNullOrEmpty(tag.InstanceId)) return null;
            return new JObject { ["owner"] = tag.InstanceId, ["binding"] = tag.BindingId };
        }

        public void Restore(Item item, string key, JToken payload, int version, SaveRestoreContext context)
        {
            if (item == null || !(payload is JObject obj) || !CharacterBoundItems.TryGetRegistration(item.id, out var reg)) return;
            var owner = obj.Value<string>("owner");
            if (string.IsNullOrWhiteSpace(owner) || obj.Value<string>("binding") != reg.BindingId) return;
            var tag = item.GetComponent<BoundItemOwner>() ?? item.gameObject.AddComponent<BoundItemOwner>();
            tag.InstanceId = owner;
            tag.BindingId = reg.BindingId;
        }
    }

    public static class CharacterBoundItems
    {
        private static readonly Dictionary<string, BoundItemRegistration> ByItem = new Dictionary<string, BoundItemRegistration>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<BoundItemRegistration>> ByCharacter = new Dictionary<string, List<BoundItemRegistration>>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConditionalWeakTable<Body, Dictionary<string, Item>> Owned = new ConditionalWeakTable<Body, Dictionary<string, Item>>();
        // Only live, explicitly bound objects. No scene scan or per-frame inventory walk.
        private static readonly Dictionary<(string, string), BoundItemOwner> Live = new Dictionary<(string, string), BoundItemOwner>();
        internal static void Unindex(BoundItemOwner tag)
        {
            var key = (tag.InstanceId, tag.BindingId);
            if (Live.TryGetValue(key, out var current) && ReferenceEquals(current, tag)) Live.Remove(key);
        }

        private static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal);
        private sealed class PendingEnsure { internal Body Body; internal float NextTry; internal float Deadline; }
        private static readonly List<PendingEnsure> Pending = new List<PendingEnsure>();
        [ThreadStatic] private static Item _equipping;
        [ThreadStatic] private static int _loading;
        internal static bool Loading => _loading > 0;

        public static bool Register(string characterId, string itemId, string slotId, string desiredWearLimb = "UpTorso",
            int wearableVisualOffset = -1000, float condition = 1f) =>
            Register(new BoundItemDefinition { CharacterId = characterId, ItemId = itemId, SlotId = slotId,
                DesiredWearLimb = desiredWearLimb, WearableVisualOffset = wearableVisualOffset, Condition = condition });

        public static bool Register(BoundItemDefinition registration)
        {
            if (registration == null || string.IsNullOrWhiteSpace(registration.CharacterId) ||
                string.IsNullOrWhiteSpace(registration.ItemId) || string.IsNullOrWhiteSpace(registration.SlotId)) return false;
            registration.ItemId = registration.ItemId.Trim();
            registration.SlotId = registration.SlotId.Trim();
            registration.CharacterId = registration.CharacterId.Trim();
            registration.BindingId = string.IsNullOrWhiteSpace(registration.BindingId) ? registration.ItemId : registration.BindingId.Trim();
            registration.Condition = registration.Condition > 0 ? Mathf.Clamp01(registration.Condition) : 1f;
            if (registration.Kind == BindingKind.RaceRestricted || registration.Kind == BindingKind.Soulbound)
                registration.PreventManualRemoval = false;
            if (registration.Kind == BindingKind.RaceRestricted)
            {
                registration.RemoveOnCharacterChange = false;
                registration.RestoreWhenMissing = false;
            }
            if (ByItem.ContainsKey(registration.ItemId)) return false;
            if (!ByCharacter.TryGetValue(registration.CharacterId, out var list))
                ByCharacter[registration.CharacterId] = list = new List<BoundItemRegistration>();
            foreach (var other in list)
                if (string.Equals(other.BindingId, registration.BindingId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(other.SlotId, registration.SlotId, StringComparison.OrdinalIgnoreCase)) return false;
            ByItem.Add(registration.ItemId, registration);
            list.Add(registration);
            return true;
        }

        public static bool TryGetRegistration(string itemId, out BoundItemRegistration registration)
        {
            registration = null;
            return !string.IsNullOrEmpty(itemId) && ByItem.TryGetValue(itemId, out registration);
        }

        public static IReadOnlyList<BoundItemRegistration> GetRegistrations(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId) || !ByCharacter.TryGetValue(characterId.Trim(), out var list))
                return Array.Empty<BoundItemRegistration>();
            return list.ToArray();
        }

        internal static bool HasRegistrations(string id) => id != null && ByCharacter.ContainsKey(id);
        internal static IEnumerable<string> GetKnownCharacterIds() => ByCharacter.Keys;

        internal static void QueueEnsure(Body body)
        {
            if (!CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id)) return;
            if (!CharacterRuntime.IsAuthoritative() && !CharacterRuntime.IsLocalBody(body)) return;
            foreach (var p in Pending) if (ReferenceEquals(p.Body, body)) return;
            float now = Time.unscaledTime;
            Pending.Add(new PendingEnsure { Body = body, NextTry = now + 0.35f, Deadline = now + 20f });
        }

        internal static void CancelPending(Body body)
        {
            for (int i = Pending.Count - 1; i >= 0; i--)
                if (ReferenceEquals(Pending[i].Body, body)) Pending.RemoveAt(i);
        }

        internal static void Tick()
        {
            if (Pending.Count == 0 || Loading) return;
            float now = Time.unscaledTime;
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                var p = Pending[i];
                if (now < p.NextTry) continue;
                var body = p.Body;
                if (!CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id) || now > p.Deadline)
                {
                    Pending.RemoveAt(i);
                    continue;
                }
                p.NextTry = now + 1f;
                if (!body.alive) continue;
                if (Ensure(body))
                {
                    Pending.Remove(p);
                    if (CharacterRuntime.IsLocalBody(body)) RefreshLocalWearables();
                }
            }
        }

        public static bool Ensure(Body body)
        {
            if (body == null || !body.alive || !CharacterRuntime.IsBodySyncReady(body) || !CharacterRuntime.TryGetId(body, out var id) ||
                !ByCharacter.TryGetValue(id, out var regs)) return false;
            if (!CharacterRuntime.IsAuthoritative())
            {
                if (!CharacterRuntime.IsLocalBody(body)) return false;
                foreach (var reg in regs)
                {
                    if (reg.Kind == BindingKind.Temporary || FindWorn(body, reg) != null) continue;
                    CharacterAuthority.Request(id, CharacterAuthority.BoundEnsureOperation, new JObject(), _ => RefreshLocalWearables());
                    return false;
                }
                return true;
            }
            bool ready = true;
            foreach (var reg in regs)
                if (reg.Kind != BindingKind.Temporary) ready &= EnsureRegistration(body, reg);
            return ready;
        }

        internal static JObject HandleAuthorityEnsure(Body body)
        {
            if (!CharacterRuntime.IsAuthoritative()) return CharacterAuthority.Fail("not-authority");
            bool ok = Ensure(body);
            if (!ok) QueueEnsure(body);
            return CharacterAuthority.Reply(ok, null, ok ? null : "ensure-failed");
        }

        public static bool SetTemporary(Body body, string itemId, bool active)
        {
            if (!CharacterRuntime.IsAuthoritative() || !TryGetRegistration(itemId, out var reg) ||
                reg.Kind != BindingKind.Temporary || !CharacterRuntime.Is(body, reg.CharacterId)) return false;
            if (active) return body.alive && CharacterRuntime.IsBodySyncReady(body) && EnsureRegistration(body, reg);
            if (Owned.TryGetValue(body, out var map) && map.TryGetValue(reg.BindingId, out var item))
            {
                Retire(body, item);
                map.Remove(reg.BindingId);
            }
            return true;
        }

        /// <summary>Read an accessible equipped item without attempting to create, bind or repair it.</summary>
        public static bool TryGetEquipped(Body body, string itemId, out Item item)
        {
            item = null;
            if (body == null || !TryGetRegistration(itemId, out var reg)) return false;
            var worn = FindWorn(body, reg);
            if (worn == null || !CanAccess(body, worn, BoundOperation.Use)) return false;
            item = worn;
            return true;
        }

        private static Item FindWorn(Body body, BoundItemRegistration reg)
        {
            var item = body.GetWearableBySlotID(reg.SlotId);
            return item != null && string.Equals(item.id, reg.ItemId, StringComparison.OrdinalIgnoreCase) ? item : null;
        }

        private static bool EnsureRegistration(Body body, BoundItemRegistration reg)
        {
            try
            {
                if (!CharacterIdentity.TryGetActive(body, out var identity) || string.IsNullOrEmpty(identity.InstanceId)) return false;
                var map = Owned.GetValue(body, _ => new Dictionary<string, Item>());
                bool known = map.TryGetValue(reg.BindingId, out var item);
                if (!known && reg.Kind != BindingKind.RaceRestricted &&
                    Live.TryGetValue((identity.InstanceId, reg.BindingId), out var live) && live != null && live.Item != null)
                {
                    if (live.Owner != null && live.Owner != body && CharacterRuntime.Is(live.Owner, reg.CharacterId)) return false;
                    item = live.Item;
                    if (live.Owner != body && live.Owner != null) live.Owner = null;
                }
                var worn = FindWorn(body, reg);
                if (worn != null)
                {
                    if (item != null && item != worn && OwnerOf(item) == body) return false;
                    return Bind(body, worn, identity, reg, map);
                }
                if (body.GetWearableBySlotID(reg.SlotId) != null) return false;
                if (item == null)
                {
                    if (known && !reg.RestoreWhenMissing) return true;
                    // Only recover local inventory, never claim nearby items of the same type.
                    foreach (var candidate in body.GetAllItemsThorough())
                    {
                        if (candidate == null || candidate.id != reg.ItemId) continue;
                        if (!Matches(body, candidate, identity, reg)) return false;
                        item = candidate;
                        break;
                    }
                }
                if (item != null && !reg.PreventManualRemoval && known) return true;
                if (item == null)
                {
                    var limb = body.LimbByName(reg.DesiredWearLimb);
                    if (limb == null || limb.dismembered) return false;
                    var go = CustomInstantiate.InstantiateReturn(reg.ItemId, body.transform.position + Vector3.up * 1.2f,
                        Quaternion.identity, reg.Condition);
                    item = go != null ? go.GetComponent<Item>() : null;
                    if (item == null) return false;
                }
                if (!Bind(body, item, identity, reg, map)) return false;
                var previous = _equipping;
                try { _equipping = item; body.WearWearable(item); }
                finally { _equipping = previous; }
                return FindWorn(body, reg) == item;
            }
            catch (Exception ex)
            {
                if (Logged.Add(reg.ItemId)) CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] bound equip " + reg.ItemId + ": " + ex.GetBaseException().Message);
                return false;
            }
        }

        internal static Body OwnerOf(Item item) => item == null ? null : item.GetComponent<BoundItemOwner>()?.Owner;

        private static bool Matches(Body body, Item item, CharacterIdentity identity, BoundItemRegistration reg)
        {
            var tag = item.GetComponent<BoundItemOwner>();
            if (tag == null) return true;
            if (tag.Retired || tag.BindingId != reg.BindingId) return false;
            if (reg.Kind == BindingKind.RaceRestricted) return true;
            return (tag.Owner == null || tag.Owner == body) && tag.InstanceId == identity.InstanceId;
        }

        private static bool Bind(Body body, Item item, CharacterIdentity identity, BoundItemRegistration reg, Dictionary<string, Item> map)
        {
            if (!Matches(body, item, identity, reg)) return false;
            var tag = item.GetComponent<BoundItemOwner>() ?? item.gameObject.AddComponent<BoundItemOwner>();
            Unindex(tag);
            tag.Item = item;
            tag.Owner = body;
            tag.InstanceId = identity.InstanceId;
            tag.BindingId = reg.BindingId;
            if (reg.Kind != BindingKind.RaceRestricted) Live[(identity.InstanceId, reg.BindingId)] = tag;
            map[reg.BindingId] = item;
            if (reg.InfiniteDurability && item.condition != reg.Condition) item.condition = reg.Condition;
            return true;
        }

        private static void Retire(Body body, Item item)
        {
            if (item == null) return;
            var tag = item.GetComponent<BoundItemOwner>();
            if (tag == null || tag.Owner != body || tag.Retired) return;
            Unindex(tag);
            tag.Retired = true;
            tag.Owner = null;
            UnityEngine.Object.Destroy(item.gameObject);
        }

        internal static void BeginRestore(Body body)
        {
            CancelPending(body);
            // A reused Body may now point at a different slot. Re-index the loaded equipment only.
            Owned.Remove(body);
        }

        internal static void RemoveAll(Body body)
        {
            if (body == null || !Owned.TryGetValue(body, out var map)) return;
            Owned.Remove(body);
            if (!CharacterRuntime.IsAuthoritative()) return;
            foreach (var item in map.Values)
                if (item != null && TryGetRegistration(item.id, out var reg) && reg.RemoveOnCharacterChange)
                    Retire(body, item);
        }

        internal static void OnPlayerPanelOpened()
        {
            if (!CharacterRuntime.TryGetLocalBody(out var body)) return;
            if (!Ensure(body)) QueueEnsure(body);
            else RefreshLocalWearables();
        }

        private static void RefreshLocalWearables()
        {
            if (PlayerCamera.main != null) PlayerCamera.main.UpdateWearables();
        }

        internal static Body Wearer(Item item)
        {
            var parent = item.transform.parent;
            if (parent == null) return null;
            var limb = parent.GetComponent<Limb>();
            return limb != null ? limb.body : item.GetComponentInParent<Body>();
        }

        public static bool CanAccess(Body body, Item item, BoundOperation operation)
        {
            if (item == null || !TryGetRegistration(item.id, out var reg)) return true;
            if (body == null) return false;
            if (Loading && (operation == BoundOperation.Wear || operation == BoundOperation.Pickup) &&
                item.GetComponent<BoundItemOwner>() == null) return true;
            if (!CharacterIdentity.TryGetActive(body, out var identity) ||
                !string.Equals(identity.CharacterId, reg.CharacterId, StringComparison.OrdinalIgnoreCase)) return false;
            if (operation == BoundOperation.Trade || operation == BoundOperation.Store || operation == BoundOperation.Transfer)
                return reg.Kind == BindingKind.RaceRestricted;
            if (operation == BoundOperation.Craft && !reg.AllowCrafting) return false;
            if (reg.Kind == BindingKind.RaceRestricted) return true;
            if (!Matches(body, item, identity, reg)) return false;
            if (identity.InstanceId != null && Live.TryGetValue((identity.InstanceId, reg.BindingId), out var canonical) &&
                canonical != null && canonical.Item != null && canonical.Item != item) return false;
            if (_equipping == item && OwnerOf(item) == body) return true;
            if (reg.PreventManualRemoval)
                return operation != BoundOperation.Pickup && Wearer(item) == body && item.Stats?.wearSlotId == reg.SlotId;
            var tag = item.GetComponent<BoundItemOwner>();
            return tag != null ? tag.InstanceId == identity.InstanceId : FindWorn(body, reg) == item;
        }

        internal static void BeginLoad() => _loading++;
        internal static void EndLoad() { if (_loading > 0) _loading--; }
    }

    [HarmonyPatch(typeof(SaveSystem), "TryLoadGame")]
    internal static class BoundItemLoadScope
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Before() => CharacterBoundItems.BeginLoad();
        [HarmonyFinalizer]
        private static void Finish() => CharacterBoundItems.EndLoad();
    }

    [HarmonyPatch(typeof(Body), nameof(Body.DoPickupCheck))]
    internal static class CharacterBoundItemPickupCheckPatch
    {
        // Together can skip the original and return true for remote bodies.
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void After(Body __instance, Item item, ref bool __result)
        {
            if (__result && !CharacterBoundItems.CanAccess(__instance, item, BoundOperation.Pickup)) __result = false;
        }
    }

    [HarmonyPatch]
    internal static class CharacterBoundItemPickupPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Body), nameof(Body.PickUpItem));
            yield return AccessTools.Method(typeof(Body), nameof(Body.AutoPickUpItem));
        }
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Before(Body __instance, Item item) => CharacterBoundItems.CanAccess(__instance, item, BoundOperation.Pickup);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.WearWearable))]
    internal static class CharacterBoundItemWearPatch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Before(Body __instance, Item item) => CharacterBoundItems.CanAccess(__instance, item, BoundOperation.Wear);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.UseItem))]
    internal static class CharacterBoundItemUsePatch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Before(Body __instance, Item item) => CharacterBoundItems.CanAccess(__instance, item, BoundOperation.Use);
    }

    [HarmonyPatch(typeof(PlayerCamera), "HandleStartDragging")]
    internal static class BoundItemDragPatch
    {
        [HarmonyPostfix]
        private static void After(PlayerCamera __instance)
        {
            var item = __instance.dragItem;
            if (item == null || !CharacterBoundItems.TryGetRegistration(item.id, out var reg)) return;
            if (!reg.PreventManualRemoval && CharacterBoundItems.CanAccess(__instance.body, item, BoundOperation.Pickup)) return;
            __instance.dragItem = null;
            if (__instance.dragImage != null) __instance.dragImage.enabled = false;
        }
    }

    [HarmonyPatch(typeof(TraderScript), nameof(TraderScript.GiveItem))]
    internal static class BoundItemTradePatch
    {
        [HarmonyPrefix]
        private static bool Before(Item item) => item == null || !CharacterBoundItems.TryGetRegistration(item.id, out var reg) ||
            reg.Kind == BindingKind.RaceRestricted;
    }

    [HarmonyPatch(typeof(Container), nameof(Container.LoadItem))]
    internal static class BoundItemStoragePatch
    {
        [HarmonyPrefix]
        private static bool Before(Item item) => item == null || CharacterBoundItems.Loading ||
            !CharacterBoundItems.TryGetRegistration(item.id, out var reg) || reg.Kind == BindingKind.RaceRestricted;
    }

    [HarmonyPatch(typeof(RecipeItem), nameof(RecipeItem.GetMatchingItem))]
    internal static class BoundIngredientPatch
    {
        [HarmonyPostfix]
        private static void After(RecipeItem __instance, List<Item> items, List<Item> exclusions, ref Item __result)
        {
            if (__result == null || !CharacterBoundItems.TryGetRegistration(__result.id, out var reg)) return;
            if (reg.AllowCrafting && (!__instance.destroyItem || reg.AllowIngredientConsumption) &&
                (!reg.PreventManualRemoval || CharacterBoundItems.CanAccess(CharacterBoundItems.Wearer(__result), __result, BoundOperation.Craft))) return;
            // Re-match only on rejection. The game's input lists can be shared by many recipes.
            var skipped = new List<Item>(exclusions) { __result };
            __result = __instance.GetMatchingItem(items, skipped);
        }
    }

    [HarmonyPatch(typeof(RecipeItem), nameof(RecipeItem.UseItem))]
    internal static class BoundToolConditionPatch
    {
        [HarmonyPrefix]
        private static bool Before(RecipeItem __instance, Item item) =>
            item == null || !CharacterBoundItems.TryGetRegistration(item.id, out var reg) ||
            (__instance.destroyItem ? reg.AllowIngredientConsumption : !reg.InfiniteDurability);
    }

    internal static class BoundItemMultiplayer
    {
        internal static void Install(Harmony harmony)
        {
            var sync = AccessTools.TypeByName("Together.ItemSync");
            if (sync == null) return;
            foreach (var method in AccessTools.GetDeclaredMethods(sync))
            {
                var p = method.GetParameters();
                string guard = null;
                if (method.Name == "CheckIfBodyReachThisItem" && p.Length == 4 && p[0].ParameterType == typeof(GameObject) &&
                    p[1].ParameterType == typeof(Body) && method.ReturnType == typeof(bool)) guard = nameof(Reach);
                if (method.Name == "CheckIfBodyCanStealThisItem" && p.Length == 3 && p[0].ParameterType == typeof(Item) &&
                    p[1].ParameterType == typeof(Body) && method.ReturnType == typeof(bool)) guard = nameof(Access);
                if (method.Name == "Body_ForceWearWearable" && p.Length == 2 && p[0].ParameterType == typeof(Body) &&
                    p[1].ParameterType == typeof(Item)) guard = nameof(Wear);
                if (method.Name == "ThrowNamedItem" && p.Length == 3 && p[0].ParameterType == typeof(Body) &&
                    p[1].ParameterType == typeof(Item)) guard = nameof(Throw);
                if (method.Name == "HostCanSeat" && p.Length == 4 && p[0].ParameterType == typeof(Body) &&
                    p[1].ParameterType == typeof(Item) && method.ReturnType == typeof(bool)) guard = nameof(Seat);
                if (guard == null) continue;
                try { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BoundItemMultiplayer), guard)); }
                catch (Exception ex) { CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] " + method.Name + ": " + ex.Message); }
            }
        }

        private static bool Reach(GameObject __0, Body __1, ref bool __result)
        {
            if (__0 == null || !__0.TryGetComponent<Item>(out var item)) return true;
            return Access(item, __1, ref __result);
        }

        private static bool Access(Item __0, Body __1, ref bool __result)
        {
            if (CharacterBoundItems.CanAccess(__1, __0, BoundOperation.Use)) return true;
            __result = false;
            return false;
        }

        private static bool Throw(Body __0, Item __1) => CharacterBoundItems.CanAccess(__0, __1, BoundOperation.Pickup);

        private static bool Seat(Body __0, Item __1, ref bool __result)
        {
            if (CharacterBoundItems.CanAccess(__0, __1, BoundOperation.Pickup)) return true;
            __result = false;
            return false;
        }

        // Replicated placements on clients are made by the server; only validate the server's destination.
        private static bool Wear(Body __0, Item __1)
        {
            if (!CharacterRuntime.IsAuthoritative() || CharacterBoundItems.Loading || __1 == null) return true;
            if (!CharacterBoundItems.CanAccess(__0, __1, BoundOperation.Wear)) return false;
            if (__0 == null || __1.Stats == null || !CharacterRuntime.TryGetId(__0, out _)) return true;
            var current = __0.GetWearableBySlotID(__1.Stats.wearSlotId);
            return current == null || current == __1 || !CharacterBoundItems.TryGetRegistration(current.id, out var reg) ||
                !reg.PreventManualRemoval;
        }
    }

    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ToggleWoundView))]
    internal static class CharacterBoundItemPanelPatch
    {
        [HarmonyPrefix]
        private static void Before(out bool __state)
        {
            var view = WoundView.view;
            __state = view != null && view.gameObject.activeInHierarchy;
        }

        [HarmonyPostfix]
        private static void After(bool __state)
        {
            if (__state) return;
            var view = WoundView.view;
            if (view != null && view.gameObject.activeInHierarchy)
            {
                try { CharacterBoundItems.OnPlayerPanelOpened(); }
                catch (Exception ex) { CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][BoundItems] panel check failed: " + ex.GetBaseException().Message); }
            }
        }
    }
}
