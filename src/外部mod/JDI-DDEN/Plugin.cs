using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LiteNetLib;
using LiteNetLib.Utils;
using Together;
using UnityEngine;
using UnityEngine.EventSystems;

namespace JustDragAToolOnIt
{
    [BepInPlugin("com.dden.jdi", "JDI-DDEN", "1.6.1")]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> AllowClients;

        private const string Channel = "unwey.stonefruit.open";
        private const string Section = "JDI-DDEN";
        private const float MaxOpenDistance = 12f;

        private static GameObject _openPrefab;
        private static bool _receiverRegistered;
        private static float _registerNext;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Enabled = Config.Bind(Section, "Enabled", true, "启用工具撬石果功能。");
            AllowClients = Config.Bind(Section, "AllowClients", true, "允许客机通过主机完成撬石果（需要主机也装本插件）。");
            TryRegisterReceiver();
            new Harmony("com.dden.jdi").PatchAll(typeof(Plugin));
            DdenBridge.DdenDocs();
            Log.LogInfo("[JDI-DDEN] loaded (1.6.1, DDEN-aware).");
        }

        private void Update()
        {
            TickSeatFix();
            // 联机库可能比本插件晚就绪：注册失败时每 5 秒重试一次。
            if (!_receiverRegistered && Time.unscaledTime >= _registerNext)
            {
                _registerNext = Time.unscaledTime + 5f;
                TryRegisterReceiver();
            }
        }

        private static void TryRegisterReceiver()
        {
            if (_receiverRegistered) return;
            try
            {
                Multiplayer.RegisterCustomServerReceiver(Channel, ServerOpen);
                _receiverRegistered = true;
            }
            catch (Exception ex)
            {
                Log.LogWarning("[JDI-DDEN] register receiver failed: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(PlayerCamera), "TryPerformInventoryAction")]
        [HarmonyPriority(900)]
        [HarmonyPrefix]
        private static bool TryPerformInventoryAction_Prefix(PlayerCamera __instance, RaycastResult hit, List<RaycastResult> uiCasts, ref bool __result)
        {
            if (Enabled != null && !Enabled.Value) return true;
            if (__instance == null) return true;
            Item drag = __instance.dragItem;
            if (drag == null || drag.Stats == null || !drag.Stats.HasTag("tool")) return true;
            if (!hit.gameObject.TryGetComponent<InvButton>(out InvButton button) || button == null || !button.Overlaps(uiCasts)) return true;
            Item target = button.GetItem();
            if (target == null || target.id != "stonefruitclosed") return true;

            if (Net.IsRunning && Net.IsClient)
            {
                // 客机不判断 AllowClients：那是主机端的权限，由主机在 ServerOpen 里裁决。
                if (!Util_MPExtensions.TryGetSyncInfo(target, out SyncInfo si) || si == null)
                {
                    Log.LogWarning("[JDI-DDEN] closed stonefruit has no sync id; falling back.");
                    return true;
                }
                try
                {
                    NetDataWriter writer = Multiplayer.CreateNamedWriter(Channel);
                    writer.Put((ushort)si.syncId);
                    Net.Client_Send(DeliveryMethod.ReliableUnordered, writer);
                    Log.LogInfo($"[JDI-DDEN] client sent open request syncId={(ushort)si.syncId}");
                    BeginSeatFix();
                    __result = true;
                    return false;
                }
                catch (Exception ex)
                {
                    Log.LogWarning("[JDI-DDEN] send request failed: " + ex.Message);
                    return true;
                }
            }

            // 单机 / 主机：本地执行；失败时放行原版拖拽，避免物品卡住。
            if (DoOpen(__instance.body, target))
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static void ServerOpen(ScavPlayer plr, NetDataReader reader)
        {
            try
            {
                if (Enabled != null && !Enabled.Value) return;
                if (AllowClients != null && !AllowClients.Value)
                {
                    Log.LogInfo("[JDI-DDEN] client open request rejected (AllowClients=false).");
                    return;
                }

                reader.Get(out ushort syncId);
                Body body = plr != null ? plr.body : null;
                if (body == null) return;

                // 直接按网络 id 反查物品，避免每次请求扫全部物品。
                if (!NetObjectRegistry.TryGetSyncInfo(new knetid(syncId), out SyncInfo si) || si == null || si.go == null)
                {
                    Log.LogWarning($"[JDI-DDEN] server could not find syncId={syncId}");
                    return;
                }
                Item item = si.go.GetComponent<Item>();
                if (item == null || item.id != "stonefruitclosed")
                {
                    Log.LogWarning($"[JDI-DDEN] syncId={syncId} is not a closed stonefruit");
                    return;
                }
                if (Vector2.Distance(body.transform.position, item.transform.position) > MaxOpenDistance)
                {
                    Log.LogWarning($"[JDI-DDEN] rejected far open request (syncId={syncId}).");
                    return;
                }
                if (DoOpen(body, item)) Log.LogInfo($"[JDI-DDEN] host opened stonefruit for {plr?.name} (syncId={syncId}).");
            }
            catch (Exception ex)
            {
                Log.LogWarning("[JDI-DDEN] ServerOpen failed: " + ex);
            }
        }

        private static float _seatFixUntil;
        private static float _seatNext;
        private static MethodInfo _seatMethod;
        private static bool _seatTried;

        /// <summary>客机发出撬果请求后，若主机把新果塞进槽位但客户端没挂上，主动 Seat 回去。</summary>
        internal static void BeginSeatFix()
        {
            _seatFixUntil = Time.unscaledTime + 5f;
            _seatNext = 0f;
            _seatTried = false;
        }

        internal static void TickSeatFix()
        {
            if (_seatFixUntil <= 0f || Time.unscaledTime > _seatFixUntil) return;
            if (Time.unscaledTime < _seatNext) return;
            _seatNext = Time.unscaledTime + 0.25f;

            try
            {
                if (!_seatTried)
                {
                    _seatTried = true;
                    Type held = AccessTools.TypeByName("Together.HeldSeat");
                    _seatMethod = AccessTools.Method(held, "Seat", new[] { typeof(Body), typeof(Item), typeof(int) });
                    if (_seatMethod == null)
                        Log.LogWarning("[JDI-DDEN] Together.HeldSeat.Seat not found; seat fix disabled.");
                }
                if (_seatMethod == null) return;

                Body local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (local == null || local.slots == null) return;

                for (int i = 0; i < Item.allItems.Count; i++)
                {
                    Item it = Item.allItems[i];
                    if (it == null || it.id != "stonefruitopen") continue;
                    Transform parent = it.transform.parent;
                    if (parent != null && (parent.GetComponent<InventorySlot>() != null || parent.GetComponent<Container>() != null)) continue;

                    if (!Util_MPExtensions.TryGetSyncInfo(it, out SyncInfo si) || si == null) continue;
                    if (si.container_data1.Value < 200) continue;

                    int slot = si.container_data1.Value - 200;
                    if (slot < 0 || slot >= local.slots.Length) continue;

                    _seatMethod.Invoke(null, new object[] { local, it, slot });
                    Log.LogInfo($"[JDI-DDEN] seated loose stonefruit into slot {slot}");
                    _seatFixUntil = 0f;
                    return;
                }
            }
            catch (Exception ex)
            {
                _seatFixUntil = 0f;
                Log.LogWarning("[JDI-DDEN] seat fix failed: " + ex.Message);
            }
        }

        private static bool DoOpen(Body body, Item item)
        {
            if (body == null || item == null) return false;

            int slot = body.SlotOf(item);
            bool inContainer = item.TryGetParentContainer(out Container cont) && cont != null;

            if (body.stamina > 0f)
                body.stamina = Mathf.Max(0f, body.stamina - 6f);
            Sound.Play("drop", item.transform.position, false, true, null, 1f, 1f, false, false);

            if (_openPrefab == null) _openPrefab = Resources.Load("stonefruitopen") as GameObject;
            if (_openPrefab == null) return false;

            Quaternion rot = item.transform.rotation;

            if (inContainer) cont.UnloadItem(item);
            item.condition = 0f;
            body.DropItem(item);

            GameObject go = UnityEngine.Object.Instantiate(_openPrefab, body.transform.position, rot);
            Item open = go.GetComponent<Item>();
            if (open == null) { UnityEngine.Object.Destroy(go); return false; }

            bool placed = false;
            // 容器优先：Together 的 ContainerLink 对“物品在容器里”有完整挂接。
            if (inContainer && cont.CanHoldItem(open))
            {
                cont.LoadItem(open);
                placed = open.transform.parent == cont.transform;
            }
            if (!placed && slot >= 0)
            {
                body.PickUpItem(open, slot, true);
                placed = body.HoldingItem(open);
            }
            if (!placed)
            {
                body.AutoPickUpItem(open);
                placed = body.HoldingItem(open) || open.transform.parent != null;
            }
            if (placed)
            {
                open.transform.position = body.transform.position;
                open.rb.simulated = false;
            }
            else
            {
                Log.LogWarning("[JDI-DDEN] opened stonefruit could not be placed back; left on ground.");
            }
            return true;
        }
    }

    // DDEN CUmodM 的 L1 接入（零引用，反射约定）。
    public static class DdenBridge
    {
        public static ConfigFile DdenConfig => Plugin.Instance != null ? Plugin.Instance.Config : null;

        public static string DdenTitle => "JDI-DDEN（工具撬石果）";

        public static void DdenSetLanguage(string language)
        {
            // 语言由 DDEN 在调用 DdenLocalize 时逐条传入，无需缓存。
        }

        public static string DdenLocalize(string original, string language)
        {
            if (string.IsNullOrEmpty(original)) return original;
            if (!string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)) return original;
            return DdenText.En(original);
        }

        public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry)
        {
            if (entry == null) return null;
            var fields = new Dictionary<string, string>();
            switch (entry.Definition.Key)
            {
                case "Enabled":
                    fields["label"] = "启用";
                    fields["experimental"] = "false";
                    break;
                case "AllowClients":
                    fields["label"] = "客机撬石果";
                    fields["experimental"] = "false";
                    break;
                default:
                    return null;
            }
            return fields;
        }

        public static void DdenDocs()
        {
            Assembly shared = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name == "DDEN.Shared") { shared = a; break; }
            }
            var type = shared?.GetType("DDEN.Shared.DdenDocs");
            var method = type?.GetMethod("Add", new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(bool) });
            if (method == null || DdenConfig == null) return;
            foreach (var pair in DdenConfig)
            {
                bool clients = pair.Key.Key == "AllowClients";
                method.Invoke(null, new object[]
                {
                    pair.Key.Section, pair.Key.Key,
                    clients ? "允许客机通过主机完成撬石果（需要主机也装本插件）。" : "启用工具撬石果功能。",
                    clients ? "客机无法撬开石头果实。" : "无法用工具撬开石头果实。",
                    clients ? "客机拖拽工具到石头果实上时由主机代为完成。" : "拖拽任意带 tool 标签的工具到石头果实上即可撬开。",
                    "否",
                    "无",
                    false
                });
            }
        }

        public static string DdenSummary =>
            Plugin.Enabled != null && !Plugin.Enabled.Value ? "已禁用" : "运行中";
    }

    internal static class DdenText
    {
        internal static string En(string zh)
        {
            if (zh == null) return null;
            switch (zh)
            {
                case "启用": return "Enable";
                case "客机撬石果": return "Client stonefruit opening";
                case "JDI-DDEN（工具撬石果）": return "JDI-DDEN (Tool-opens-Stonefruit)";
                case "启用工具撬石果功能。": return "Enable the tool-opens-stonefruit feature.";
                case "允许客机通过主机完成撬石果（需要主机也装本插件）。": return "Allow clients to crack stonefruit through the host (host must install this too).";
                case "已禁用": return "Disabled";
                case "运行中": return "Running";
                default: return zh;
            }
        }
    }
}
