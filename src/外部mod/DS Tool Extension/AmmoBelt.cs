using System;
using System.Collections.Generic;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 自动装填 + 弹药转移（仅子弹带穿在身上时）：
    ///  - 每 4 秒把所有未满弹夹装满；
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
        private float _nextReload;
        private static float _nextTransferAll = -1f;

        // 复用列表，避免每轮转移重新分配。
        private static readonly List<AmmoBeltAutoReload> All = new List<AmmoBeltAutoReload>();
        private static readonly List<Item> Items = new List<Item>();
        private static readonly HashSet<int> Seen = new HashSet<int>();
        private static readonly List<Container> Containers = new List<Container>();
        private static readonly List<AmmoScript> Mags = new List<AmmoScript>();
        private static readonly List<AmmoScript> Rounds = new List<AmmoScript>();
        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();


        private void Awake()
        {
            _container = GetComponent<Container>();
            _item = GetComponent<Item>();
            All.Add(this);
            _ownerCache = null;
            _nextReload = Time.unscaledTime + ReloadInterval;
            if (_nextTransferAll < 0f)
                _nextTransferAll = Time.unscaledTime + TransferInterval;
        }

        private void OnDestroy()
        {
            All.Remove(this);
            _ownerCache = null;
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
            _ownerCache = null;
        }

        private Body _ownerCache;

        private bool ComputeWorn()
        {
            if (_item == null) return false;

            // 优先按正式 wearable slot 判断，避免把手持/普通背包中的弹药带误认为已穿戴。
            Body owner = _ownerCache;
            if (owner == null) owner = _ownerCache = _item.GetComponentInParent<Body>();
            if (owner != null)
                return owner.GetWearableBySlotID("bandolier") == _item;

            // 兼容部分版本中本地玩家穿戴层级没有直接挂在 Body 根节点下的情况。
            Body localBody = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (localBody == null || localBody.limbs == null) return false;

            for (int i = 0; i < localBody.limbs.Length; i++)
            {
                Limb limb = localBody.limbs[i];
                if (limb == null) continue;
                foreach (Transform child in limb.transform)
                {
                    if (child != null && child.GetComponent<Item>() == _item)
                        return localBody.GetWearableBySlotID("bandolier") == _item;
                }
            }
            return false;
        }

        private static bool IsRemoteClient() => NetState.IsRemoteClient();

        private void Update()
        {
            if (!Plugin.IsOn) return;

            float now = Time.unscaledTime;
            if (now >= _nextReload)
            {
                _nextReload = now + ReloadInterval;
                TryReload();
            }

            // 所有弹药带共用一个调度器；避免每个组件都重复遍历 All，造成 N² 扫描。
            if (now >= _nextTransferAll)
            {
                _nextTransferAll = now + TransferInterval;
                TryTransferAll();
            }
        }

        private void TryReload()
        {
            if (!Plugin.IsOn || _container == null || !IsWorn() || !HasPower() || IsRemoteClient()) return;
            try
            {
                Transform root = _container.transform;

                // 必须重新读取实际 rounds：射击会改变弹药数，但不会改变容器 childCount。
                // 不能用 childCount + 上次“全满”结果短路，否则弹匣射空后会永远不再装填。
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
                        // 散弹的 AmmoScript.rounds 恒为 0（只有弹夹/霰弹盒用 rounds 计数），不能拿来筛散弹。
                        rounds.Add(ammo);
                    }
                }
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
                        int beforeRounds = mag.rounds;
                        mag.LoadRound(round);
                        // LoadRound 的 Destroy 延迟到帧末：已消耗的散弹要从本轮列表移除，
                        // 否则同一颗子弹会被后面的未满弹夹重复使用，一次补多发。
                        if (mag.rounds > beforeRounds)
                        {
                            rounds.RemoveAt(r);
                            r--;
                            loaded++;
                        }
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

        private static void TryTransferAll()
        {
            if (!Plugin.IsOn || NetState.IsRemoteClient()) return;   // 客机不执行；主机统一处理所有玩家

            // 单次遍历所有穿戴且有电的弹药带。调度器是静态的，不再由每条弹药带重复执行。
            for (int b = All.Count - 1; b >= 0; b--)
            {
                AmmoBeltAutoReload comp = All[b];
                if (comp == null)
                {
                    All.RemoveAt(b);
                    continue;
                }
                if (!comp.enabled) continue;   // 被禁用的组件不参与静态调度，也不从 All 里移除（之后可能重新启用）

                try
                {
                    Item candidate = comp._item;
                    if (candidate == null || candidate.id != Plugin.AutoBeltItemId ||
                        comp._container == null || !comp.HasPower() || !comp.IsWorn())
                        continue;

                    Container belt = comp._container;
                    Body body = candidate.GetComponentInParent<Body>();
                    if (body == null) continue;   // 无法确定所属玩家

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
                        // Items 是转移前的快照，MoveToBelt 会移走物品，跳过已在本带内的避免重复处理。
                        if (item.transform.IsChildOf(belt.transform)) continue;
                        if (AmmoBeltRules.IsAllowed(item)) moved += MoveToBelt(belt, item);
                    }

                    if ((moved > 0 || unloaded > 0) && Plugin.IsDebug)
                        Plugin.LogInfo("[DS Tool Extension] ammo transfer: moved " + moved + ", unloaded " + unloaded + ".");
                }
                catch (Exception ex)
                {
                    // 某个玩家/容器结构异常时只跳过这条弹药带，不阻断其他玩家的转移。
                    Plugin.LogWarning("[DS Tool Extension] ammo transfer failed: " + ex.Message);
                }
            }
        }

        /// <summary>拆一颗霰弹出盒并直接装入子弹带（不走 AutoPickUpItem，避免落到执行端玩家/地上）。</summary>
        private static int UnloadRoundInto(Container belt, AmmoScript box)
        {
            if (belt == null || box == null) return 0;
            if (box.rounds <= 0) return 0;

            string id = AmmoScript.AmmoTypeToItem(box.ammoType);
            if (string.IsNullOrWhiteSpace(id)) return 0;

            if (!PrefabCache.TryGetValue(id, out GameObject prefab) || prefab == null)
            {
                prefab = Resources.Load<GameObject>(id);
                if (prefab == null) return 0;
                PrefabCache[id] = prefab;
            }

            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab);
                Item item = go != null ? go.GetComponent<Item>() : null;
                if (item == null)
                {
                    if (go != null) UnityEngine.Object.Destroy(go);
                    return 0;
                }

                item.transform.position = belt.transform.position;
                item.condition = 1f;
                if (!belt.CanHoldItem(item))
                {
                    UnityEngine.Object.Destroy(go);
                    return 0;
                }

                belt.LoadItem(item);
                // 只有确认弹药确实进入子弹带后才扣除盒内数量，避免失败时吞弹。
                if (item == null || !item.transform.IsChildOf(belt.transform))
                {
                    if (item != null) UnityEngine.Object.Destroy(item.gameObject);
                    else if (go != null) UnityEngine.Object.Destroy(go);
                    return 0;
                }

                box.rounds--;
                return 1;
            }
            catch (Exception ex)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                Plugin.LogWarning("[DS Tool Extension] unload shotgun shell failed: " + ex.Message);
                return 0;
            }
        }

        private static int MoveToBelt(Container belt, Item item)
        {
            if (belt == null || item == null) return 0;
            // 先判容量再动父级，避免判定失败后物品已被 SetParent(null) 掉到地上。
            if (!belt.CanHoldItem(item)) return 0;

            Transform previous = item.transform.parent;
            Container sourceContainer = previous != null ? previous.GetComponent<Container>() : null;
            Vector3 previousLocalPosition = item.transform.localPosition;
            Quaternion previousLocalRotation = item.transform.localRotation;
            Vector3 previousWorldPosition = item.transform.position;
            Rigidbody2D body = item.rb;
            bool previousSimulated = body != null && body.simulated;
            SpriteRenderer renderer = item.GetComponent<SpriteRenderer>();
            bool previousRendererEnabled = renderer != null && renderer.enabled;
            var previousSortingOrder = renderer != null ? renderer.sortingOrder : 0;

            try
            {
                // 若物品原本位于容器中，优先走容器卸载 API，避免只改 Transform 而遗留容器状态。
                if (sourceContainer != null)
                    sourceContainer.UnloadItem(item);

                if (item.transform.parent != null)
                    item.transform.SetParent(null, false);

                item.transform.position = belt.transform.position;
                if (body != null) body.simulated = true;
                belt.LoadItem(item);

                if (!item.transform.IsChildOf(belt.transform))
                    throw new InvalidOperationException("Container.LoadItem did not attach the item.");

                return 1;
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] move to belt failed: " + ex.Message);

                // 失败时尽量恢复原父级、局部变换和刚体状态，避免物品凭空丢失。
                try
                {
                    if (item != null)
                    {
                        if (sourceContainer != null && !item.transform.IsChildOf(sourceContainer.transform))
                        {
                            try { sourceContainer.LoadItem(item); }
                            catch { }
                        }

                        if (previous != null && item.transform.parent != previous)
                            item.transform.SetParent(previous, false);

                        if (previous != null)
                        {
                            item.transform.localPosition = previousLocalPosition;
                            item.transform.localRotation = previousLocalRotation;
                        }
                        else
                        {
                            item.transform.position = previousWorldPosition;
                        }

                        if (item.rb != null) item.rb.simulated = previousSimulated;
                        if (renderer != null)
                        {
                            renderer.enabled = previousRendererEnabled;
                            renderer.sortingOrder = previousSortingOrder;
                        }
                    }
                }
                catch { }
                return 0;
            }
        }

        private static void FillItems(Body body, Container skip)
        {
            Items.Clear();
            Seen.Clear();
            if (body == null) return;

            if (body.slots != null)
            {
                for (int i = 0; i < body.slots.Length; i++)
                {
                    Item item = body.GetItem(i);
                    if (item != null && Seen.Add(item.GetInstanceID())) Items.Add(item);
                }
            }

            if (body.limbs != null)
            {
                for (int i = 0; i < body.limbs.Length; i++)
                {
                    Limb limb = body.limbs[i];
                    if (limb == null) continue;

                    foreach (Transform child in limb.transform)
                    {
                        if (child == null) continue;
                        Item item = child.GetComponent<Item>();
                        if (item != null && Seen.Add(item.GetInstanceID())) Items.Add(item);
                    }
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






