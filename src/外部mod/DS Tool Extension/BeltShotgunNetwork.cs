using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using LiteNetLib;
using LiteNetLib.Utils;
using Together;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 子弹带装填霰弹枪的联机同步（参考 Magazine Merge 的请求-执行模型）：
    /// 客机发送带子与枪的 syncId，主机校验可达后执行，状态由 Together 同步回客机。
    /// 所有 Together 类型只在装了联机模组时才会被 JIT 解析。
    /// </summary>
    internal static class BeltShotgunNetwork
    {
        private const string Channel = "dstool.belt.loadgun.v1";
        private const float MaxReach = 6f;

        private static bool _registered;
        private static float _retryAt;

        internal static bool Available =>
            Chainloader.PluginInfos.ContainsKey("CasualtiesMP");

        internal static void Tick()
        {
            if (_registered || !Available) return;
            if (Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 5f;
            try
            {
                Multiplayer.RegisterCustomServerReceiver(Channel, ServerLoad);
                _registered = true;
                Plugin.LogInfo("[DS Tool Extension] belt-shotgun channel registered.");
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] belt-shotgun channel failed: " + ex.Message);
            }
        }

        /// <summary>客机请求主机执行带子装填霰弹枪。</summary>
        internal static bool RequestLoad(Item beltItem, Item gunItem)
        {
            if (!Available) return false;
            try
            {
                if (!Util_MPExtensions.TryGetSyncInfo(beltItem, out SyncInfo a) || a == null) return false;
                if (!Util_MPExtensions.TryGetSyncInfo(gunItem, out SyncInfo b) || b == null) return false;
                NetDataWriter writer = Multiplayer.CreateNamedWriter(Channel);
                writer.Put((ushort)a.syncId);
                writer.Put((ushort)b.syncId);
                Net.Client_Send(DeliveryMethod.ReliableUnordered, writer);
                if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                    Plugin.LogInfo("[DS Tool Extension] sent belt-loadgun request belt=" + (ushort)a.syncId + " gun=" + (ushort)b.syncId);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] belt-loadgun send failed: " + ex.Message);
                return false;
            }
        }

        private static void ServerLoad(ScavPlayer plr, NetDataReader reader)
        {
            try
            {
                if (Plugin.Enabled != null && !Plugin.Enabled.Value) return;
                if (!Net.IsServer) return;

                reader.Get(out ushort beltId);
                reader.Get(out ushort gunId);
                if (beltId == 0 || gunId == 0 || beltId == gunId) return;

                Body body = plr != null ? plr.body : null;
                if (body == null || !body.alive || !body.conscious) return;

                if (!NetObjectRegistry.TryGetSyncInfo(new knetid(beltId), out SyncInfo beltSi) || beltSi == null || beltSi.go == null) return;
                if (!NetObjectRegistry.TryGetSyncInfo(new knetid(gunId), out SyncInfo gunSi) || gunSi == null || gunSi.go == null) return;

                Item beltItem = beltSi.go.GetComponent<Item>();
                Item gunItem = gunSi.go.GetComponent<Item>();
                if (beltItem == null || gunItem == null) return;
                if (!BeltShotgunRules.IsPair(beltItem, gunItem))
                {
                    Plugin.LogWarning("[DS Tool Extension] rejected belt-loadgun request (item mismatch).");
                    return;
                }

                // 归属/可达校验：两件物品都必须在请求者身上或附近。
                Vector2 at = body.transform.position;
                if (!Reachable(at, beltItem) || !Reachable(at, gunItem))
                {
                    Plugin.LogWarning("[DS Tool Extension] rejected belt-loadgun request (too far).");
                    return;
                }

                BeltShotgunRules.LoadFromBelt(body, beltItem, gunItem);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] belt-loadgun server failed: " + ex);
            }
        }

        private static bool Reachable(Vector2 at, Item item)
        {
            if (item == null) return false;
            return Vector2.Distance(at, item.transform.position) <= MaxReach;
        }
    }
}