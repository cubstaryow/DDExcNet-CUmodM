using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>自动装填子弹带：只收三种子弹与手枪/步枪弹夹。</summary>
    public class AmmoBeltRules : MonoBehaviour
    {
        internal static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "9mmround", "556round", "12gauge",
            "smallmagazine", "riflemagazine"
        };

        /// <summary>容量判定容差：浮点误差与 UI 四舍五入的余量（等同约一颗霰弹重量）。</summary>
        internal const float CapacityTolerance = 0.05f;

        internal static bool IsAllowed(Item item)
        {
            return item != null && item.Stats != null && Allowed.Contains(item.id);
        }
    }

    internal static class ContainerItemCache
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Container, Item> Cache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Container, Item>();

        internal static Item Get(Container container)
        {
            if (container == null) return null;
            if (Cache.TryGetValue(container, out Item item)) return item;
            item = container.GetComponent<Item>();
            if (item != null) Cache.Add(container, item);
            return item;
        }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.CanHoldItem))]
    internal static class AmmoBeltCanHoldPatch
    {
        // 与 DDEN.LoongNova 一致：Prefix 直接接管 CanHoldItem，返回 false 跳过原方法。
        [HarmonyPrefix]
        private static bool AmmoBeltOnly(Container __instance, Item item, ref bool __result)
        {
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;
            bool allowed = item != null && AmmoBeltRules.IsAllowed(item);
            bool fits = allowed
                && item.totalWeight <= __instance.maxWeightPerItem
                && __instance.GetHoldingWeight() + item.totalWeight <= __instance.maxWeight + AmmoBeltRules.CapacityTolerance;
            __result = fits;
            if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] CanHold check: item=" + (item != null ? item.id : "null")
                    + " fits=" + fits + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            if (!fits && Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] CanHold reject: item=" + (item != null ? item.id : "null")
                    + " allowed=" + allowed + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            return false;
        }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.LoadItem))]
    internal static class AmmoBeltLoadPatch
    {
        // 拖拽放入的最终路径也拦一层：容器 id 不是子弹带时放行，否则只允许白名单与容量内物品。
        [HarmonyPrefix]
        private static bool OnlyAllowed(Container __instance, Item item)
        {
            if (__instance == null) return true;
            Item containerItem = ContainerItemCache.Get(__instance);
            if (containerItem == null || containerItem.id != Plugin.AutoBeltItemId) return true;
            bool allowed = item != null && AmmoBeltRules.IsAllowed(item);
            bool fits = allowed
                && item.totalWeight <= __instance.maxWeightPerItem
                && __instance.GetHoldingWeight() + item.totalWeight <= __instance.maxWeight + AmmoBeltRules.CapacityTolerance;
            if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] LoadItem check: item=" + (item != null ? item.id : "null")
                    + " fits=" + fits + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            if (!fits && Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] LoadItem reject: item=" + (item != null ? item.id : "null")
                    + " allowed=" + allowed + " total=" + (item != null ? item.totalWeight : 0f)
                    + " holding=" + __instance.GetHoldingWeight() + " max=" + __instance.maxWeight
                    + " perItem=" + __instance.maxWeightPerItem);
            return fits;
        }
    }
    /// <summary>电池减重：有电池且有电时 0，否则 0.4。</summary>
    public class AmmoBeltBattery : MonoBehaviour
    {
        private Item _item;
        private Container _container;
        private float _next;

        private void Awake()
        {
            _item = GetComponent<Item>();
            _container = GetComponent<Container>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            if (_item == null || _container == null) return;
            float target = (_item.battery != null && _item.battery.hasCharge) ? 0f : 0.4f;
            if (Mathf.Abs(_container.encumberanceMult - target) > 0.0001f)
                _container.encumberanceMult = target;
        }
    }

    /// <summary>
    /// 自动装填 + 弹药转移（仅子弹带穿在身上时）：
    ///  - 每 2 秒把所有未满弹夹装满；
    ///  - 每 10 秒把玩家身上（槽位、穿戴、容器内，含嵌套）的子弹/弹夹转移到子弹带，
    ///    并拆开任意位置的 12 号霰弹盒。
    /// </summary>
    public class AmmoBeltAutoReload : MonoBehaviour
    {
        private const float ReloadInterval = 4f;
        private const float TransferInterval = 10f;
        private const int MaxUnloadPerPass = 30;

        private Container _container;
        private Item _item;
        private int _lastScanCount = -1;
        private bool _lastAllFull;
        private float _nextReload;
        private float _nextTransfer;

        // 复用列表，避免每轮转移重新分配。
        private static readonly List<AmmoBeltAutoReload> All = new List<AmmoBeltAutoReload>();
        private static readonly List<Item> Items = new List<Item>();
        private static readonly HashSet<int> Seen = new HashSet<int>();
        private static readonly List<Container> Containers = new List<Container>();
        private static readonly List<AmmoScript> Mags = new List<AmmoScript>();
        private static readonly List<AmmoScript> Rounds = new List<AmmoScript>();
        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
        private static bool _netValue;
        private static float _netNext;

        private static Type _netType;
        private static PropertyInfo _isRunning;
        private static PropertyInfo _isClient;

        private void Awake()
        {
            _container = GetComponent<Container>();
            _item = GetComponent<Item>();
            All.Add(this);
            _nextReload = Time.unscaledTime + ReloadInterval;
            _nextTransfer = Time.unscaledTime + TransferInterval;
        }

        private void OnDestroy()
        {
            All.Remove(this);
        }

        /// <summary>子弹带装了电池且有电才工作；无电池/没电时停止自动装填与收纳。</summary>
        private bool HasPower()
        {
            return _item != null && _item.battery != null && _item.battery.hasBattery && _item.battery.hasCharge;
        }

        private bool _worn;
        private float _wornNext;

        /// <summary>穿戴状态缓存：父级变化时立即失效，否则每秒重算一次。</summary>
        private bool IsWorn()
        {
            if (_wornNext > 0f && Time.unscaledTime < _wornNext) return _worn;
            _wornNext = Time.unscaledTime + 1f;
            return _worn = ComputeWorn();
        }

        private void OnTransformParentChanged()
        {
            _wornNext = 0f;
        }

        private bool ComputeWorn()
        {
            Transform parent = transform.parent;
            if (parent != null && parent.GetComponent<Limb>() != null) return true;
            Body body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (body == null || _item == null) return false;
            for (int i = 0; i < body.limbs.Length; i++)
            {
                foreach (Transform child in body.limbs[i].transform)
                {
                    if (child != null && child.GetComponent<Item>() == _item) return true;
                }
            }
            return false;
        }

        private static bool IsRemoteClient()
        {
            if (Time.unscaledTime < _netNext) return _netValue;
            _netNext = Time.unscaledTime + 5f;
            try
            {
                if (_netType == null)
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (asm.GetName().Name != "CasualtiesMP") continue;
                        _netType = asm.GetType("Together.Net");
                        break;
                    }
                    if (_netType != null)
                    {
                        _isRunning = _netType.GetProperty("IsRunning", BindingFlags.Public | BindingFlags.Static);
                        _isClient = _netType.GetProperty("IsClient", BindingFlags.Public | BindingFlags.Static);
                    }
                }
                if (_netType == null || _isRunning == null || _isClient == null) return _netValue = false;
                return _netValue = (bool)_isRunning.GetValue(null) && (bool)_isClient.GetValue(null);
            }
            catch { return _netValue = false; }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now < _nextReload && now < _nextTransfer) return;
            if (now >= _nextReload)
            {
                _nextReload = now + ReloadInterval;
                TryReload();
            }
            if (now >= _nextTransfer)
            {
                _nextTransfer = now + TransferInterval;
                TryTransfer();
            }
        }

        private void TryReload()
        {
            if (_container == null || !IsWorn() || !HasPower() || IsRemoteClient()) return;
            try
            {
                Transform root = _container.transform;
                int count = root.childCount;
                // 上次扫描时弹夹全满且容器内容没变 → 无需重扫（增删物品会改 childCount，自动解除跳过）。
                if (count == _lastScanCount && _lastAllFull) return;
                _lastScanCount = count;

                var mags = Mags;
                var rounds = Rounds;
                mags.Clear();
                rounds.Clear();
                for (int i = 0; i < root.childCount; i++)
                {
                    Transform child = root.GetChild(i);
                    if (child == null) continue;
                    Item item = child.GetComponent<Item>();
                    if (item == null) continue;
                    AmmoScript ammo = item.GetComponent<AmmoScript>();
                    if (ammo == null) continue;
                    if (ammo.itemType == AmmoScript.AmmoItemType.Magazine)
                    {
                        if (ammo.rounds < ammo.maxRounds) mags.Add(ammo);
                    }
                    else if (ammo.itemType == AmmoScript.AmmoItemType.Round)
                    {
                        rounds.Add(ammo);
                    }
                }
                _lastAllFull = mags.Count == 0;
                if (mags.Count == 0 || rounds.Count == 0) return;

                int loaded = 0;
                for (int m = 0; m < mags.Count; m++)
                {
                    AmmoScript mag = mags[m];
                    if (mag == null) continue;
                    for (int r = 0; r < rounds.Count && mag.rounds < mag.maxRounds; r++)
                    {
                        AmmoScript round = rounds[r];
                        if (round == null || round.ammoType != mag.ammoType) continue;
                        mag.LoadRound(round);
                        loaded++;
                    }
                }
                if (loaded > 0 && Plugin.DebugLog != null && Plugin.DebugLog.Value)
                    Plugin.LogInfo("[DS Tool Extension] auto reload: loaded " + loaded + " round(s).");
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] auto reload failed: " + ex.Message);
            }
        }

        private void TryTransfer()
        {
            if (!HasPower() || IsRemoteClient()) return;   // 无电不收纳；主机/单机统一处理所有玩家
            try
            {
                // 遍历所有穿戴中的子弹带，按各自的主人处理其容器。
                for (int b = All.Count - 1; b >= 0; b--)
                {
                    AmmoBeltAutoReload comp = All[b];
                    if (comp == null) { All.RemoveAt(b); continue; }
                    Item candidate = comp._item;
                    if (candidate == null || candidate.id != Plugin.AutoBeltItemId) continue;
                    Container belt = comp._container;
                    if (belt == null) continue;
                    Body body = candidate.GetComponentInParent<Body>();
                    if (body == null) continue;   // 未穿戴

                    Containers.Clear();
                    body.GetComponentsInChildren<Container>(true, Containers);
                    FillItems(body, belt);

                    // 1) 拆开任意位置的 12 号霰弹盒
                    int unloaded = 0;
                    for (int i = 0; i < Items.Count && unloaded < MaxUnloadPerPass; i++)
                    {
                        Item owner = Items[i];
                        if (owner == null || owner.id != "boxof12gauge") continue;
                        AmmoScript box = owner.GetComponent<AmmoScript>();
                        if (box == null || box.rounds <= 0) continue;
                        while (box.rounds > 0 && unloaded < MaxUnloadPerPass)
                        {
                            if (UnloadRoundInto(belt, box) <= 0) break;
                            unloaded++;
                        }
                    }

                    // 2) 该玩家槽位/穿戴/容器内的子弹与弹夹
                    int moved = 0;
                    for (int i = 0; i < Items.Count; i++)
                    {
                        Item item = Items[i];
                        if (item == null || item == candidate) continue;
                        if (AmmoBeltRules.IsAllowed(item)) moved += MoveToBelt(belt, item);
                    }

                    if ((moved > 0 || unloaded > 0) && Plugin.DebugLog != null && Plugin.DebugLog.Value)
                        Plugin.LogInfo("[DS Tool Extension] ammo transfer: moved " + moved + ", unloaded " + unloaded + ".");
                }
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] ammo transfer failed: " + ex.Message);
            }
        }

        /// <summary>拆一颗霰弹出盒并直接装入子弹带（不走 AutoPickUpItem，避免落到执行端玩家/地上）。</summary>
        private static int UnloadRoundInto(Container belt, AmmoScript box)
        {
            if (belt == null || box == null || box.rounds <= 0) return 0;
            string id = AmmoScript.AmmoTypeToItem(box.ammoType);
            if (!PrefabCache.TryGetValue(id, out GameObject prefab) || prefab == null)
            {
                prefab = Resources.Load<GameObject>(id);
                if (prefab == null) return 0;
                PrefabCache[id] = prefab;
            }
            GameObject go = UnityEngine.Object.Instantiate(prefab);
            Item item = go.GetComponent<Item>();
            if (item == null) { UnityEngine.Object.Destroy(go); return 0; }
            item.transform.position = belt.transform.position;
            item.condition = 1f;
            if (!belt.CanHoldItem(item)) { UnityEngine.Object.Destroy(go); return 0; }
            belt.LoadItem(item);
            box.rounds--;
            return 1;
        }

        private static int MoveToBelt(Container belt, Item item)
        {
            if (belt == null || item == null || !belt.CanHoldItem(item)) return 0;
            item.transform.SetParent(null, false);
            item.transform.position = belt.transform.position;
            item.rb.simulated = true;
            belt.LoadItem(item);
            return 1;
        }

        private static void FillItems(Body body, Container skip)
        {
            Items.Clear();
            Seen.Clear();
            for (int i = 0; i < body.slots.Length; i++)
            {
                Item item = body.GetItem(i);
                if (item != null && Seen.Add(item.GetInstanceID())) Items.Add(item);
            }
            for (int i = 0; i < body.limbs.Length; i++)
            {
                foreach (Transform child in body.limbs[i].transform)
                {
                    if (child == null) continue;
                    Item item = child.GetComponent<Item>();
                    if (item != null && Seen.Add(item.GetInstanceID())) Items.Add(item);
                }
            }
            for (int c = 0; c < Containers.Count; c++)
            {
                Container cont = Containers[c];
                if (cont == null || cont == skip) continue;
                for (int i = 0; i < cont.transform.childCount; i++)
                {
                    Transform child = cont.transform.GetChild(i);
                    if (child == null) continue;
                    Item item = child.GetComponent<Item>();
                    if (item != null && Seen.Add(item.GetInstanceID())) Items.Add(item);
                }
            }
        }
    }
}






