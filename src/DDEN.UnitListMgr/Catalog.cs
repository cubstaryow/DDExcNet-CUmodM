using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.UnitListMgr
{
    internal sealed class ItemDefaults
    {
        internal string Id, Name, Battery;
        internal float Condition = 1, Capacity, BatteryLimit;
        internal int? Rounds, MaxRounds;
        internal bool HasGun, HasBattery, HasMagazine, UsesMagazine;
        internal readonly List<LiquidAmount> Liquids = new List<LiquidAmount>();
    }

    internal sealed class EntityEntry
    {
        internal string Id, LocaleId, Name, Description;
        internal ItemSource Source;
        internal EntityKind Kind;
        internal float Health;
        internal bool RequireGround, CantHit, Indestructible;
        internal Sprite Sprite;
    }

    internal static class Catalog
    {
        internal static object Read(object value, string key) => value == null ? null : Reflect.GetInstance(value, key);
        internal static string Name(string id)
        {
            try
            {
                if (Item.GlobalItems != null && Item.GlobalItems.TryGetValue(id, out var info))
                {
                    string name = info.fullName;
                    if (!string.IsNullOrWhiteSpace(name)) return Regex.Replace(name, "<[^>]*>", "");
                }
            }
            catch { }
            return id ?? "";
        }
        internal static string LiquidName(string id)
        {
            try
            {
                if (global::Liquids.Registry.TryGetValue(id, out var info))
                {
                    string name = info.localeFromItem ? Locale.GetItem(id) : Locale.GetOther(info.localeName);
                    if (!string.IsNullOrWhiteSpace(name)) return Regex.Replace(name, "<[^>]*>", "");
                }
            }
            catch { }
            return id;
        }
        internal static HashSet<string> CclIds()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            object registry = Reflect.GetStatic("CUCoreLib.Registries.ItemRegistry", "RegisteredItems");
            if (Read(registry, "Keys") is IEnumerable keys)
                foreach (object key in keys) if (key is string id) ids.Add(id);
            return ids;
        }
        internal static ItemKind Kind(string id)
        {
            if (Item.GlobalItems == null || !Item.GlobalItems.TryGetValue(id, out var info)) return ItemKind.Other;
            bool liquid = info is LiquidItemInfo liquidInfo && liquidInfo.capacity > 0 || Read(info, "Syringe") != null;
            ItemKind kind = ItemFilters.Classify(info.category, info.tags, info.wearable, liquid);
            if (Read(info, "Container") != null) kind = (kind & ~ItemKind.Other) | ItemKind.Container;
            return kind;
        }
        internal static List<string> Items() => Item.GlobalItems?.Keys.OrderBy(Name, StringComparer.CurrentCulture).ToList() ?? new List<string>();
        internal static List<string> Batteries() => Item.GlobalItems?.Where(x => x.Value is BatteryInfo).Select(x => x.Key).OrderBy(Name).ToList() ?? new List<string>();
        internal static List<string> LiquidIds() => global::Liquids.Registry?.Keys.OrderBy(LiquidName).ToList() ?? new List<string>();

        private static readonly Dictionary<string, EntityEntry> EntitiesById = new Dictionary<string, EntityEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<EntityEntry> EntitiesList = new List<EntityEntry>();
        private static bool _entitiesLoaded;

        internal static List<EntityEntry> Entities()
        {
            if (!_entitiesLoaded) RefreshEntities();
            return EntitiesList;
        }

        internal static void RefreshEntities()
        {
            EntitiesById.Clear();
            EntitiesList.Clear();
            _entitiesLoaded = true;

            try
            {
                var prefabs = Resources.LoadAll<GameObject>("");
                if (prefabs != null)
                {
                    for (int i = 0; i < prefabs.Length; i++)
                    {
                        var prefab = prefabs[i];
                        if (prefab == null) continue;
                        var be = prefab.GetComponent<BuildingEntity>();
                        if (be == null || prefab.GetComponent<Item>() != null) continue;
                        string id = prefab.name;
                        if (string.IsNullOrWhiteSpace(id) || EntitiesById.ContainsKey(id)) continue;

                        string localeId = !string.IsNullOrWhiteSpace(be.id) ? be.id : id;
                        string name = ResolveBuildingLocale(localeId, id, be.fullName);
                        string desc = ResolveBuildingDesc(localeId);
                        var kind = ClassifyPrefab(prefab, be);
                        var sprite = prefab.GetComponent<SpriteRenderer>()?.sprite
                            ?? prefab.GetComponentInChildren<SpriteRenderer>(true)?.sprite;

                        var entry = new EntityEntry
                        {
                            Id = id,
                            LocaleId = localeId,
                            Name = name,
                            Description = desc,
                            Source = ItemSource.Native,
                            Kind = kind,
                            Health = be.health,
                            RequireGround = be.requireGround,
                            CantHit = be.cantHit,
                            Indestructible = be.indestructible,
                            Sprite = sprite
                        };
                        EntitiesById[id] = entry;
                        EntitiesList.Add(entry);
                    }
                }
            }
            catch (Exception ex) { UnitListPlugin.Log?.Debug("Refresh vanilla entities: " + ex.Message); }

            try
            {
                if (Reflect.GetStatic("CUCoreLib.Registries.BuildingEntityRegistry", "RegisteredDefinitionsView") is IDictionary defs)
                {
                    foreach (DictionaryEntry pair in defs)
                    {
                        if (!(pair.Key is string id) || string.IsNullOrWhiteSpace(id)) continue;
                        object def = pair.Value;
                        var prefab = Prefab(id);
                        var be = prefab != null ? prefab.GetComponent<BuildingEntity>() : null;

                        string rawName = Read(def, "Name") as string;
                        string name = !string.IsNullOrWhiteSpace(rawName)
                            ? Regex.Replace(rawName, "<[^>]*>", "")
                            : ResolveBuildingLocale(id, id, be != null ? be.fullName : null);
                        string rawDesc = Read(def, "Description") as string;
                        string desc = !string.IsNullOrWhiteSpace(rawDesc)
                            ? Regex.Replace(rawDesc, "<[^>]*>", "")
                            : ResolveBuildingDesc(id);

                        bool animal = Read(def, "Animal") is bool a && a;
                        EntityKind kind = animal ? EntityKind.Hostile
                            : (prefab != null && be != null ? ClassifyPrefab(prefab, be) : EntityKind.Unit);
                        var sprite = Read(def, "Sprite") as Sprite
                            ?? prefab?.GetComponent<SpriteRenderer>()?.sprite
                            ?? prefab?.GetComponentInChildren<SpriteRenderer>(true)?.sprite;

                        var entry = new EntityEntry
                        {
                            Id = id,
                            LocaleId = id,
                            Name = name,
                            Description = desc,
                            Source = ItemSource.Ccl,
                            Kind = kind,
                            Health = Read(def, "Health") is float h ? h : (be != null ? be.health : 0f),
                            RequireGround = Read(def, "RequireGround") is bool rg ? rg : (be != null && be.requireGround),
                            CantHit = Read(def, "CantHit") is bool ch ? ch : (be != null && be.cantHit),
                            Indestructible = Read(def, "Indestructible") is bool ind ? ind : (be != null && be.indestructible),
                            Sprite = sprite
                        };
                        if (EntitiesById.TryGetValue(id, out var existing))
                        {
                            int idx = EntitiesList.IndexOf(existing);
                            if (idx >= 0) EntitiesList[idx] = entry;
                        }
                        else
                        {
                            EntitiesList.Add(entry);
                        }
                        EntitiesById[id] = entry;
                    }
                }
            }
            catch (Exception ex) { UnitListPlugin.Log?.Debug("Refresh CCL entities: " + ex.Message); }

            EntitiesList.Sort((a, b) =>
            {
                int ka = KindSortOrder(a.Kind), kb = KindSortOrder(b.Kind);
                if (ka != kb) return ka.CompareTo(kb);
                return StringComparer.CurrentCulture.Compare(a.Name, b.Name);
            });
        }

        private static int KindSortOrder(EntityKind kind) =>
            kind == EntityKind.Hostile ? 0 : kind == EntityKind.Hazard ? 1 : 2;

        private static EntityKind ClassifyPrefab(GameObject prefab, BuildingEntity be)
        {
            bool isFriendlyNpc = be.CompareTag("Scientist") || be.GetComponentInChildren<TraderScript>(true) != null;
            if ((be.animal && !isFriendlyNpc)
                || be.GetComponentInChildren<CrystalEnemy>(true) != null
                || be.GetComponent<ElderThornbackBehaviour>() != null
                || be.GetComponentInChildren<LaserDroneScript>(true) != null
                || be.GetComponentInChildren<SpiderHandler>(true) != null
                || be.GetComponentInChildren<BloodSuckerScript>(true) != null)
                return EntityKind.Hostile;

            if (be.GetComponentInChildren<TurretScript>(true) != null
                || be.GetComponentInChildren<SoundCannon>(true) != null
                || be.GetComponentInChildren<GunmineScript>(true) != null
                || be.GetComponentInChildren<FanTrap>(true) != null
                || be.GetComponentInChildren<StalactiteDropper>(true) != null
                || be.GetComponentInChildren<GrabberPlant>(true) != null)
                return EntityKind.Hazard;

            return EntityKind.Unit;
        }

        private static string ResolveBuildingLocale(string localeId, string prefabId, string fallbackFullName)
        {
            try
            {
                string val = Locale.GetBuilding(localeId);
                if (!string.IsNullOrWhiteSpace(val) && !string.Equals(val, localeId, StringComparison.OrdinalIgnoreCase))
                    return Regex.Replace(val, "<[^>]*>", "");
                if (localeId != prefabId)
                {
                    val = Locale.GetBuilding(prefabId);
                    if (!string.IsNullOrWhiteSpace(val) && !string.Equals(val, prefabId, StringComparison.OrdinalIgnoreCase))
                        return Regex.Replace(val, "<[^>]*>", "");
                }
            }
            catch { }
            if (!string.IsNullOrWhiteSpace(fallbackFullName))
                return Regex.Replace(fallbackFullName, "<[^>]*>", "");
            return prefabId ?? localeId ?? "";
        }

        private static string ResolveBuildingDesc(string localeId)
        {
            try
            {
                string key = localeId + "dsc";
                string val = Locale.GetBuilding(key);
                if (!string.IsNullOrWhiteSpace(val) && !string.Equals(val, key, StringComparison.OrdinalIgnoreCase))
                    return Regex.Replace(val, "<[^>]*>", "");
            }
            catch { }
            return "";
        }

        internal static bool TryGetEntity(string id, out EntityEntry entry)
        {
            if (!_entitiesLoaded) RefreshEntities();
            if (string.IsNullOrWhiteSpace(id)) { entry = null; return false; }
            return EntitiesById.TryGetValue(id, out entry);
        }

        internal static string EntityName(string id) =>
            TryGetEntity(id, out var entry) && !string.IsNullOrWhiteSpace(entry.Name) ? entry.Name : (id ?? "");

        internal static GameObject EntityPrefab(string id) => Prefab(id);

        internal static string DisplayName(string id, bool isEntity) => isEntity ? EntityName(id) : Name(id);

        internal static bool DrawIcon(Rect box, string id, bool isEntity)
        {
            if (!isEntity) return DdenUI.DrawItemIcon(box, id);
            if (TryGetEntity(id, out var entry) && entry.Sprite != null && entry.Sprite.texture != null)
            {
                var source = entry.Sprite.textureRect;
                var fit = new ImageFit(box.width, box.height, source.width, source.height);
                return DdenUI.DrawSprite(new Rect(box.x + fit.X, box.y + fit.Y, fit.Width, fit.Height), entry.Sprite);
            }
            Color bg = entry != null && entry.Kind == EntityKind.Hostile ? new Color(0.32f, 0.12f, 0.12f, 0.85f)
                : entry != null && entry.Kind == EntityKind.Hazard ? new Color(0.30f, 0.22f, 0.10f, 0.85f)
                : new Color(0.14f, 0.22f, 0.28f, 0.85f);
            DdenUI.Fill(box, bg);
            DdenUI.Frame(box, DdenUI.AccentDim);
            string tag = entry != null && entry.Kind == EntityKind.Hostile ? UnitListPlugin.T("敌", "H")
                : entry != null && entry.Kind == EntityKind.Hazard ? UnitListPlugin.T("陷", "T")
                : UnitListPlugin.T("单", "U");
            var style = new GUIStyle(DdenUI.Sub) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(box, tag, style);
            return true;
        }
        internal static GameObject Prefab(string id)
        {
            var resource = Resources.Load<GameObject>(id);
            if (resource != null) return resource;
            var call = Reflect.Type("CUCoreLib.Helpers.CustomInstantiate")?.GetMethod("ResolvePrefab", BindingFlags.Public | BindingFlags.Static);
            return call?.Invoke(null, new object[] { id }) as GameObject;
        }
        internal static float Capacity(string id)
        {
            if (Item.GlobalItems == null || !Item.GlobalItems.TryGetValue(id, out var info)) return 0;
            object syringe = Read(info, "Syringe");
            if (syringe != null && Read(syringe, "Capacity") is float capacity) return capacity;
            return info is LiquidItemInfo liquid ? liquid.capacity : 0;
        }

        internal static ItemDefaults Inspect(string id)
        {
            var result = new ItemDefaults { Id = id, Name = Name(id) };
            if (Item.GlobalItems == null || !Item.GlobalItems.TryGetValue(id, out var info)) throw new InvalidOperationException("Item is no longer registered");
            var prefab = Prefab(id);
            if (prefab == null || prefab.GetComponent<Item>() == null) throw new InvalidOperationException("No item template");
            result.Condition = prefab.GetComponent<Item>().condition;
            // Inspection reads a template, never activates/clones it to obtain a preview.
            var ammo = prefab.GetComponent<AmmoScript>();
            if (ammo != null) { result.Rounds = ammo.maxRounds; result.MaxRounds = ammo.maxRounds; }
            var gun = prefab.GetComponent<GunScript>();
            result.HasGun = gun != null; result.HasMagazine = false;
            if (gun != null) { result.Rounds = 0; result.MaxRounds = gun.magCapacity; result.UsesMagazine = gun.feedType == GunScript.FeedType.Mag; }
            result.Capacity = Capacity(id);
            object syringe = Read(info, "Syringe");
            var contents = syringe != null ? Read(syringe, "DefaultContents") as IEnumerable
                : (info as LiquidItemInfo)?.defaultContents;
            if (contents != null)
                foreach (var entry in contents)
                    if (entry is LiquidStack liquid) result.Liquids.Add(new LiquidAmount { Id = liquid.liquidId, Amount = liquid.amount });
            if (result.Capacity > 0) result.Condition = Mathf.Clamp01(result.Liquids.Sum(x => x.Amount) / result.Capacity);
            var battery = prefab.GetComponent<BatteryItem>();
            object custom = Read(info, "Battery");
            result.HasBattery = battery != null || custom != null;
            if (result.HasBattery)
            {
                var preset = custom != null ? Read(custom, "Preset") : battery.preset;
                string size = preset?.ToString() ?? "Small";
                result.BatteryLimit = size == "Small" ? 50 : size == "Medium" ? 100 : 300;
                bool spawn = custom != null ? !(Read(custom, "SpawnWithBattery") is bool b) || b : !battery.notSpawnWithBattery;
                result.Battery = spawn ? size.ToLowerInvariant() + "battery" : "";
                if (!spawn) result.Condition = 0;
                else if (custom != null && Read(custom, "StartCharge") is float charge && charge >= 0)
                    result.Condition = charge <= 1 ? charge : Mathf.Clamp01(charge / result.BatteryLimit);
            }
            return result;
        }
    }
}
