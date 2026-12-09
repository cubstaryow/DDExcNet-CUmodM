using System;
using System.Runtime.CompilerServices;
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
    /// 客机发送带子与枪的 syncId，主机校验归属与可达后执行，状态由 Together 同步回客机。
    /// 所有 Together 类型只在装了联机模组时才会被 JIT 解析。
    /// </summary>
    internal static class BeltShotgunNetwork
    {
        private const string Channel = "dstool.belt.loadgun.v1";
        private const float MaxReach = 6f;

        /// <summary>同一玩家的请求最小间隔，防止高频刷包。</summary>
        private const float RequestCooldown = 0.35f;

        private static bool _registered;
        private static float _retryAt;

        private sealed class RequestThrottle { internal float NextAllowed; }

        private static readonly ConditionalWeakTable<Body, RequestThrottle> Throttles =
            new ConditionalWeakTable<Body, RequestThrottle>();

        internal static bool Available =>
            Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey("CasualtiesMP");

        internal static void Tick()
        {
            if (!Plugin.IsOn || _registered || !Available) return;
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
            if (!Plugin.IsOn || !Available || beltItem == null || gunItem == null) return false;
            if (!BeltShotgunRules.IsPair(beltItem, gunItem)) return false;

            // 客户端先做本地归属校验，减少无效请求；服务端仍会独立重复校验。
            Body localBody = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (localBody == null ||
                beltItem.GetComponentInParent<Body>() != localBody ||
                gunItem.GetComponentInParent<Body>() != localBody)
                return false;

            try
            {
                if (!Util_MPExtensions.TryGetSyncInfo(beltItem, out SyncInfo a) || a == null) return false;
                if (!Util_MPExtensions.TryGetSyncInfo(gunItem, out SyncInfo b) || b == null) return false;

                // 先做范围校验再发：0 或相同的 id 主机也会拒绝，没必要占带宽。
                ushort beltSyncId = checked((ushort)a.syncId);
                ushort gunSyncId = checked((ushort)b.syncId);
                if (beltSyncId == 0 || gunSyncId == 0 || beltSyncId == gunSyncId) return false;

                NetDataWriter writer = Multiplayer.CreateNamedWriter(Channel);
                writer.Put(beltSyncId);
                writer.Put(gunSyncId);
                Net.Client_Send(DeliveryMethod.ReliableUnordered, writer);
                if (Plugin.IsDebug)
                    Plugin.LogInfo("[DS Tool Extension] sent belt-loadgun request belt=" + beltSyncId + " gun=" + gunSyncId);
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
                if (!Plugin.IsOn) return;
                if (!Net.IsServer) return;
                if (reader == null) return;

                Body body = plr != null ? plr.body : null;
                if (body == null || !body.alive || !body.conscious) return;

                // 先检查最小包长并解析固定字段，避免畸形包消耗正常玩家的请求冷却。
                if (reader.AvailableBytes < sizeof(ushort) * 2) return;
                reader.Get(out ushort beltId);
                reader.Get(out ushort gunId);
                if (beltId == 0 || gunId == 0 || beltId == gunId) return;

                // 节流放在注册表查找之前，防止合法格式的高频请求占用主机资源。
                if (!AllowRequest(body)) return;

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

                // 归属校验：两件物品都必须属于请求者的 Body 层级，而不仅是"在附近"。
                if (beltItem.GetComponentInParent<Body>() != body || gunItem.GetComponentInParent<Body>() != body)
                {
                    Plugin.LogWarning("[DS Tool Extension] rejected belt-loadgun request (ownership mismatch).");
                    return;
                }

                // 可达校验：避免远端伪造。
                Vector2 at = body.transform.position;
                if (!Reachable(at, beltItem) || !Reachable(at, gunItem))
                {
                    Plugin.LogWarning("[DS Tool Extension] rejected belt-loadgun request (too far).");
                    return;
                }

                BeltShotgunRules.LoadFromBelt(beltItem, gunItem);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] belt-loadgun server failed: " + ex);
            }
        }

        private static bool AllowRequest(Body body)
        {
            RequestThrottle throttle = Throttles.GetValue(body, _ => new RequestThrottle());
            float now = Time.unscaledTime;
            if (now < throttle.NextAllowed) return false;
            throttle.NextAllowed = now + RequestCooldown;
            return true;
        }

        private static bool Reachable(Vector2 at, Item item)
        {
            if (item == null) return false;
            Vector2 delta = (Vector2)item.transform.position - at;
            return delta.sqrMagnitude <= MaxReach * MaxReach;
        }
    }
}