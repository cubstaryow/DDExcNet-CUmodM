using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CUCoreLib.Helpers;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Declarative description of a real CCL item bound to one custom character's body.</summary>
    public sealed class BoundItemRegistration
    {
        public string CharacterId;
        public string ItemId;
        public string SlotId;
        public string DesiredWearLimb = "UpTorso";
        public int WearableVisualOffset = -1000;
        public float Condition = 1f;
    }

    /// <summary>
    /// Character-bound real CCL items: authority ensure/equip, owner-only pickup/use/wear, drop recycling,
    /// player-panel check and cleanup when the character identity is cleared. Items themselves are registered
    /// directly with CCL by the character mod; this service only manages their lifecycle for custom characters.
    /// No per-frame update exists.
    /// </summary>
    public static class CharacterBoundItems
    {
        private sealed class OwnerBox { internal Body Owner; }
        private static readonly Dictionary<string, BoundItemRegistration> ByItem = new Dictionary<string, BoundItemRegistration>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<BoundItemRegistration>> ByCharacter = new Dictionary<string, List<BoundItemRegistration>>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConditionalWeakTable<Item, OwnerBox> Owners = new ConditionalWeakTable<Item, OwnerBox>();
        private static readonly List<Item> Tracked = new List<Item>();
        private static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal);

        public static bool Register(string characterId, string itemId, string slotId, string desiredWearLimb = "UpTorso",
            int wearableVisualOffset = -1000, float condition = 1f)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(slotId)) return false;
            var registration = new BoundItemRegistration
            {
                CharacterId = characterId.Trim(),
                ItemId = itemId.Trim(),
                SlotId = slotId.Trim(),
                DesiredWearLimb = string.IsNullOrWhiteSpace(desiredWearLimb) ? "UpTorso" : desiredWearLimb.Trim(),
                WearableVisualOffset = wearableVisualOffset,
                Condition = condition > 0f ? Mathf.Clamp01(condition) : 1f
            };
            ByItem[registration.ItemId] = registration;
            if (!ByCharacter.TryGetValue(registration.CharacterId, out var list))
                ByCharacter[registration.CharacterId] = list = new List<BoundItemRegistration>();
            list.RemoveAll(r => string.Equals(r.ItemId, registration.ItemId, StringComparison.OrdinalIgnoreCase));
            list.Add(registration);
            return true;
        }

        public static bool TryGetRegistration(string itemId, out BoundItemRegistration registration)
        {
            registration = null;
            return !string.IsNullOrWhiteSpace(itemId) && ByItem.TryGetValue(itemId.Trim(), out registration);
        }

        public static IReadOnlyList<BoundItemRegistration> GetRegistrations(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId) || !ByCharacter.TryGetValue(characterId.Trim(), out var list))
                return Array.Empty<BoundItemRegistration>();
            return list.ToArray();
        }

        internal static bool HasRegistrations(string characterId)
        {
            return !string.IsNullOrWhiteSpace(characterId) && ByCharacter.TryGetValue(characterId.Trim(), out var list) && list.Count > 0;
        }

        internal static IEnumerable<string> GetKnownCharacterIds() => ByCharacter.Keys;

        public static bool Ensure(Body body)
        {
            if (body == null) return false;
            if (!CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id)) return false;
            if (!CharacterRuntime.IsAuthoritative())
            {
                if (CharacterRuntime.IsLocalBody(body))
                {
                    CharacterAuthority.Request(id, CharacterAuthority.BoundEnsureOperation, new JObject { ["reason"] = "ensure" }, _ => RefreshLocalWearables());
                }
                return false;
            }
            return EnsureOnAuthority(body);
        }

        internal static JObject HandleAuthorityEnsure(Body body)
        {
            if (!CharacterRuntime.IsAuthoritative()) return CharacterAuthority.Fail("not-authority");
            if (body == null || !CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id))
                return CharacterAuthority.Fail("no-bound-items");
            CleanupDropped();
            bool ok = EnsureOnAuthority(body);
            if (ok) RefreshLocalWearables();
            return CharacterAuthority.Reply(ok, null, ok ? null : "ensure-failed");
        }

        private static bool EnsureOnAuthority(Body body)
        {
            if (body == null || !CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id)) return false;
            bool all = true;
            foreach (var registration in GetRegistrations(id))
                all &= EnsureRegistration(body, registration);
            return all;
        }

        private static bool EnsureRegistration(Body body, BoundItemRegistration reg)
        {
            try
            {
                var worn = body.GetWearable(reg.ItemId);
                if (worn == null) worn = body.GetWearableBySlotID(reg.SlotId);
                if (worn != null)
                {
                    worn.condition = reg.Condition;
                    Bind(worn, body);
                    return true;
                }
                Item candidate = null;
                try
                {
                    foreach (var item in body.GetAllItemsThorough())
                        if (item != null && string.Equals(item.id, reg.ItemId, StringComparison.OrdinalIgnoreCase)) { candidate = item; break; }
                }
                catch { }
                bool created = false;
                if (candidate == null)
                {
                    var go = CustomInstantiate.InstantiateReturn(reg.ItemId, body.transform.position + Vector3.up * 1.2f, Quaternion.identity, reg.Condition);
                    candidate = go != null ? go.GetComponent<Item>() : null;
                    if (candidate == null) return false;
                    candidate.condition = reg.Condition;
                    created = true;
                }
                Bind(candidate, body);
                try { body.WearWearable(candidate); }
                catch (Exception ex) { LogOnce("wear-" + reg.ItemId, "WearWearable failed for bound item '" + reg.ItemId + "': " + ex.GetBaseException().Message); }
                worn = body.GetWearable(reg.ItemId);
                if (worn != null)
                {
                    worn.condition = reg.Condition;
                    if (created) LogOnce("equipped-" + reg.CharacterId + "-" + reg.ItemId,
                        "bound item '" + reg.ItemId + "' equipped for '" + reg.CharacterId + "' in slot '" + reg.SlotId + "'.");
                    return true;
                }
                try { if (created) body.AutoPickUpItem(candidate); } catch { }
                LogOnce("deferred-" + reg.ItemId, "bound item '" + reg.ItemId + "' could not be worn yet; kept for the next check.");
                return false;
            }
            catch (Exception ex)
            {
                LogOnce("ensure-" + reg.ItemId, "bound item '" + reg.ItemId + "' ensure failed: " + ex.GetBaseException().Message);
                return false;
            }
        }

        internal static Body OwnerOf(Item item)
        {
            if (item == null) return null;
            return Owners.TryGetValue(item, out var box) ? box.Owner : null;
        }

        private static void Bind(Item item, Body owner)
        {
            if (item == null || owner == null) return;
            Owners.Remove(item);
            Owners.Add(item, new OwnerBox { Owner = owner });
            if (!Tracked.Contains(item)) Tracked.Add(item);
        }

        private static bool IsOnBody(Body body, Item item)
        {
            if (body == null || item == null) return false;
            if (TryGetRegistration(item.id, out var reg))
            {
                if (ReferenceEquals(body.GetWearable(reg.ItemId), item) || ReferenceEquals(body.GetWearableBySlotID(reg.SlotId), item)) return true;
            }
            try
            {
                foreach (var owned in body.GetAllItemsThorough())
                    if (ReferenceEquals(owned, item)) return true;
            }
            catch { }
            return false;
        }

        /// <summary>Called from CharacterRuntime.Clear before the old identity is removed.</summary>
        internal static void RemoveAll(Body body)
        {
            if (body == null) return;
            try
            {
                var found = new List<Item>();
                foreach (var item in body.GetAllItemsThorough())
                    if (item != null && TryGetRegistration(item.id, out _)) found.Add(item);
                foreach (var item in found) DestroyItem(item, true);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][BoundItems] cleanup failed: " + ex.GetBaseException().Message);
            }
        }

        internal static void OnPlayerPanelOpened()
        {
            Body body = null;
            CharacterRuntime.TryGetLocalBody(out body);
            if (body == null || !CharacterRuntime.TryGetId(body, out var id) || !HasRegistrations(id)) return;
            if (!CharacterRuntime.IsAuthoritative())
            {
                CharacterAuthority.Request(id, CharacterAuthority.BoundEnsureOperation, new JObject { ["reason"] = "panel" }, _ => RefreshLocalWearables());
                return;
            }
            CleanupDropped();
            EnsureOnAuthority(body);
            RefreshLocalWearables();
        }

        internal static void OnItemDropped(Body body, Item item)
        {
            try
            {
                if (item == null || !TryGetRegistration(item.id, out var reg)) return;
                var owner = OwnerOf(item) ?? body;
                if (!CharacterRuntime.IsAuthoritative())
                {
                    if (body != null && CharacterRuntime.IsLocalBody(body) && CharacterRuntime.Is(body, reg.CharacterId))
                        CharacterAuthority.Request(reg.CharacterId, CharacterAuthority.BoundEnsureOperation, new JObject { ["reason"] = "drop" }, _ => RefreshLocalWearables());
                    return;
                }
                if (body == null) return;
                // Authority peer: recycle the dropped copy at once and reissue to the owning character body.
                DestroyItem(item, false);
                Tracked.Remove(item);
                if (owner != null && CharacterRuntime.Is(owner, reg.CharacterId))
                {
                    EnsureRegistration(owner, reg);
                    if (CharacterRuntime.IsLocalBody(owner)) RefreshLocalWearables();
                }
                LogOnce("drop-" + reg.ItemId, "bound item '" + reg.ItemId + "' drop detected: ground copy destroyed and reissued.");
            }
            catch (Exception ex)
            {
                LogOnce("drop-error-" + item.id, "bound item drop handling failed: " + ex.GetBaseException().Message);
            }
        }

        private static void CleanupDropped()
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                var item = Tracked[i];
                if (item == null) { Tracked.RemoveAt(i); continue; }
                if (!TryGetRegistration(item.id, out var reg)) { Tracked.RemoveAt(i); continue; }
                var owner = OwnerOf(item);
                if (owner == null || !CharacterRuntime.Is(owner, reg.CharacterId) || !IsOnBody(owner, item))
                {
                    DestroyItem(item, true);
                    Tracked.RemoveAt(i);
                    continue;
                }
                item.condition = reg.Condition;
            }
            var all = Item.allItems;
            if (all == null) return;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var item = all[i];
                if (item == null || !TryGetRegistration(item.id, out var reg) || Tracked.Contains(item)) continue;
                bool held = false;
                foreach (var body in CharacterRuntime.GetPlayerBodies())
                {
                    if (body == null || !CharacterRuntime.Is(body, reg.CharacterId) || !IsOnBody(body, item)) continue;
                    Bind(item, body);
                    item.condition = reg.Condition;
                    held = true;
                    break;
                }
                if (!held) DestroyItem(item, false);
            }
        }

        private static void DestroyItem(Item item, bool removeTracked)
        {
            if (item == null) return;
            if (removeTracked) Tracked.Remove(item);
            if (item.gameObject != null) UnityEngine.Object.Destroy(item.gameObject);
        }

        private static void RefreshLocalWearables()
        {
            try
            {
                var cam = PlayerCamera.main;
                if (cam != null) cam.UpdateWearables();
            }
            catch { }
        }

        internal static bool AllowInteraction(Body body, Item item)
        {
            if (item == null || !TryGetRegistration(item.id, out var reg)) return true;
            var owner = OwnerOf(item);
            if (owner != null) return ReferenceEquals(owner, body);
            return body != null && CharacterRuntime.Is(body, reg.CharacterId);
        }

        internal static bool AllowUse(Body body, Item item)
        {
            if (item == null || !TryGetRegistration(item.id, out var reg)) return true;
            var owner = OwnerOf(item);
            return body != null && CharacterRuntime.Is(body, reg.CharacterId) && (owner == null || ReferenceEquals(owner, body));
        }

        private static void LogOnce(string key, string message)
        {
            if (Logged.Add(key)) CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][BoundItems] " + message);
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.DoPickupCheck))]
    internal static class CharacterBoundItemPickupCheckPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance, Item item) => CharacterBoundItems.AllowInteraction(__instance, item);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.AutoPickUpItem))]
    internal static class CharacterBoundItemAutoPickupPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance, Item item) => CharacterBoundItems.AllowInteraction(__instance, item);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.PickUpItem))]
    internal static class CharacterBoundItemPickupPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance, Item item) => CharacterBoundItems.AllowInteraction(__instance, item);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.WearWearable))]
    internal static class CharacterBoundItemWearPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance, Item item) => CharacterBoundItems.AllowInteraction(__instance, item);
    }

    [HarmonyPatch(typeof (Body), nameof(Body.UseItem))]
    internal static class CharacterBoundItemUsePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Body __instance, Item item) => CharacterBoundItems.AllowUse(__instance, item);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.DropItem), new[] { typeof(Item) })]
    internal static class CharacterBoundItemDropPostfix
    {
        [HarmonyPostfix]
        private static void After(Body __instance, Item item) => CharacterBoundItems.OnItemDropped(__instance, item);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.DropWearable))]
    internal static class CharacterBoundItemDropWearablePostfix
    {
        [HarmonyPostfix]
        private static void After(Body __instance, Item item) => CharacterBoundItems.OnItemDropped(__instance, item);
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
