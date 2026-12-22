using System;
using System.Reflection;
using HarmonyLib;
using LiteNetLib.Utils;
using Together;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// Together 5.5.x 的服务端电池拆卸处理器只认 Resources 预制体：
    ///   Server_ItemBatteryManipulation → Resources.Load(item2.battery.batteryType) → Object.Instantiate(...)
    /// 龙源心量卡是 CCL 自定义物品（dden.loongnova.dragon-breath-cell），没有 Resources 预制体，
    /// 服务端会抛 "The Object you want to instantiate is null" 并中断，于是服务端仍认为钻机装着电池，
    /// 同步回来后客机刚卸下的心量卡又弹回钻机。这里给该处理器加前缀：
    ///   - 只在“拆卸 + 目标物品是黎明重构钻机 + 电池是龙源心量卡”时接管；
    ///   - 其它情况（原版电池、装载、其它物品）原样放行，原处理器逻辑不变；
    ///   - 接管时按原处理器的流程做玩家/物品可达校验，用 CCL 的 CustomInstantiate 生成心量卡，
    ///     再交给原处理器同样的 AutoPickUpItem(pb.body) 与 UnloadBattery(true) 清理。
    /// 仅当 Together（CasualtiesMP）已加载时才挂载；未安装联机模组时不触碰 Together 类型。
    /// </summary>
    internal static class DawnDrillBatteryServerFix
    {
        private static bool _installed;
        private static bool _loggedMissing;
        private static float _retryAt;
        private static MethodInfo _tryGetItemSyncInfo;
        private static MethodInfo _checkReach;

        internal static void Tick()
        {
            if (_installed || !Plugin.IsOn || !BeltShotgunNetwork.Available) return;
            float now = Time.unscaledTime;
            if (now < _retryAt) return;
            _retryAt = now + 5f;
            TryInstall();
        }

        private static void TryInstall()
        {
            try
            {
                Type receiver = AccessTools.TypeByName("Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch");
                MethodInfo target = receiver != null
                    ? receiver.GetMethod("Server_ItemBatteryManipulation", BindingFlags.NonPublic | BindingFlags.Static)
                    : null;
                if (target == null)
                {
                    if (!_loggedMissing)
                    {
                        _loggedMissing = true;
                        Plugin.LogWarning("[DS Tool Extension] 未找到 Together 的服务端电池处理器，自定义电池联机兼容未安装。");
                    }
                    return;
                }

                var harmony = new Harmony(Plugin.Guid + ".battery-server");
                var prefix = new HarmonyMethod(typeof(DawnDrillBatteryServerFix), nameof(Prefix))
                {
                    priority = Priority.First
                };
                harmony.Patch(target, prefix: prefix);
                _installed = true;
                Plugin.LogInfo("[DS Tool Extension] patched: Together server battery manipulation (custom dragon cell unload).");
            }
            catch (Exception ex)
            {
                if (!_loggedMissing)
                {
                    _loggedMissing = true;
                    Plugin.LogWarning("[DS Tool Extension] 服务端自定义电池处理器安装失败：" + ex.Message);
                }
            }
        }

        /// <summary>
        /// 读取在副本上做，原 reader 不被消费；只有确实需要接管的“黎明重构钻机卸下龙源心量卡”才返回 false。
        /// </summary>
        private static bool Prefix(object[] __args)
        {
            if (__args == null || __args.Length < 2) return true;
            knetid clientId = (knetid)__args[0];
            NetDataReader reader = __args[1] as NetDataReader;
            if (!Plugin.IsOn || reader == null) return true;

            bool isLoad;
            ushort targetSyncId;
            ushort toolSyncId;
            try
            {
                // 克隆剩余数据读取，避免放行时消耗原 reader（原处理器会自己从当前位置读）。
                // SetSource 的 maxSize 是数据区末尾的绝对下标（不是剩余长度），所以传 RawDataSize。
                var peek = new NetDataReader(reader.RawData, reader.Position, reader.RawDataSize);
                isLoad = peek.GetBool();
                targetSyncId = peek.GetUShort();
                toolSyncId = peek.GetUShort();
            }
            catch
            {
                return true;
            }

            if (isLoad) return true; // 装载走 DawnDrillLoadBatteryPatch（服务端同样已挂），原处理器可正常完成。

            try
            {
                if (!TryGetSync(targetSyncId, out SyncInfo targetSi) ||
                    targetSi == null || targetSi.item == null)
                    return true;
                Item drill = targetSi.item;
                BatteryItem battery = drill.battery;
                if (battery == null || !battery.hasBattery) return true;
                if (battery.batteryType != Plugin.DragonCellId) return true;
                if (!DawnDrillBatteryCompat.IsDawnDrill(battery)) return true;

                // 到这里确定是原处理器会因 Resources.Load(心量卡 id) 失败的情况：接管并复刻其校验。
                if (!ScavPlayer.TryGetPlayerAndNetBodyFromClientId(clientId, out ScavPlayer plr, out NetBody pb) ||
                    plr == null || pb == null || pb.body == null)
                    return false;

                if (!TryGetSync(toolSyncId, out SyncInfo toolSi) ||
                    toolSi == null || toolSi.item == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 服务端心量卡拆卸请求无效：工具不存在。");
                    return false;
                }

                Item tool = toolSi.item;
                if (!Reachable(targetSi, pb.body) || !Reachable(toolSi, pb.body))
                {
                    Plugin.LogWarning("[DS Tool Extension] 服务端心量卡拆卸请求被拒绝：物品超出可达范围。");
                    return false;
                }

                if (tool.Stats == null || !tool.Stats.HasTag("tool")) return false;

                Item cell = DawnDrillBatteryCompat.SpawnCustomItem(
                    Plugin.DragonCellId, drill.transform.position, drill.condition);
                if (cell == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 服务端未能生成龙源心量卡，保留钻机内电池状态。");
                    return false;
                }

                cell.favourited = battery.batteryWasFavourited;
                try { Sound.Play("batteryinsert", drill.transform.position); }
                catch { }

                // 与原处理器一致的顺序：先交给该请求者的身体收纳，再 skipSpawn 清空钻机状态。
                pb.body.AutoPickUpItem(cell);
                battery.UnloadBattery(true);
                if (Plugin.IsDebug)
                    Plugin.LogInfo("[DS Tool Extension] server unloaded dragon cell from dawn drill for " + plr.name);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] 服务端龙源心量卡拆卸处理失败：" + ex.Message);
            }
            return false;
        }

        // Together.ItemSync 是 internal 类型，DS 只能通过反射调用它的公开静态方法。
        private static void EnsureItemSyncReflection()
        {
            if (_tryGetItemSyncInfo != null && _checkReach != null) return;
            Type itemSync = AccessTools.TypeByName("Together.ItemSync");
            if (itemSync == null) return;
            _tryGetItemSyncInfo = itemSync.GetMethod(
                "TryGetItemSyncInfo", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(knetid), typeof(SyncInfo).MakeByRefType() }, null);
            _checkReach = itemSync.GetMethod(
                "CheckIfBodyReachThisItem", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(SyncInfo), typeof(Body), typeof(float), typeof(bool) }, null);
        }

        private static bool TryGetSync(ushort syncId, out SyncInfo si)
        {
            si = null;
            EnsureItemSyncReflection();
            if (_tryGetItemSyncInfo == null) return false;
            object[] args = { new knetid(syncId), null };
            bool ok = (bool)_tryGetItemSyncInfo.Invoke(null, args);
            si = args[1] as SyncInfo;
            return ok;
        }

        private static bool Reachable(SyncInfo si, Body body)
        {
            EnsureItemSyncReflection();
            if (_checkReach == null || si == null || body == null) return false;
            return (bool)_checkReach.Invoke(null, new object[] { si, body, 20f, false });
        }
    }
}
