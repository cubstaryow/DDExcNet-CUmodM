using System;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class NetworkAccess
    {
        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private static Type _trackerType, _idType, _syncType;
        private static MethodInfo _itemById, _bodyBySender, _reachItem, _itemSyncInfo;
        private static PropertyInfo _serverManager, _clientManager;
        private static FieldInfo _trackerId, _idValue;
        internal static object Connection => !Mp.CoreReady || !Mp.IsRunning ? null
            : Manager(Mp.IsServer);

        private static object Manager(bool server)
        {
            var net = Reflect.Type(TogetherSymbols.Net);
            if (net == null) return null;
            if (_serverManager == null) _serverManager = net.GetProperty("ServerEntityManager", Static);
            if (_clientManager == null) _clientManager = net.GetProperty("ClientEntityManager", Static);
            return (server ? _serverManager : _clientManager)?.GetValue(null);
        }

        internal static int Id(Item item)
        {
            if (item == null || !Mp.IsRunning) return 0;
            var sync = ItemSyncInfo(item);
            var syncId = sync != null ? Reflect.GetInstance(sync, "syncId") : null;
            if (syncId != null && Reflect.GetInstance(syncId, "id") is ushort nativeId) return nativeId;
            if (_trackerType == null) _trackerType = Reflect.Type(TogetherSymbols.SyncInfoGameObjectTracker);
            var tracker = _trackerType == null ? null : item.GetComponent(_trackerType);
            if (tracker == null) return 0;
            if (_trackerId == null) _trackerId = _trackerType.GetField("syncId");
            var id = _trackerId?.GetValue(tracker);
            if (id == null) return 0;
            if (_idValue == null) _idValue = id.GetType().GetField("id");
            return _idValue?.GetValue(id) is ushort number ? number : 0;
        }

        private static object ItemSyncInfo(Item item)
        {
            if (_syncType == null) _syncType = Reflect.Type(TogetherSymbols.SyncInfo);
            if (_itemSyncInfo == null && _syncType != null) _itemSyncInfo = Reflect.Type(TogetherSymbols.ItemSync)?.GetMethod("TryGetSyncInfo", Static,
                null, new[] { typeof(Item), _syncType.MakeByRefType() }, null);
            if (_itemSyncInfo != null)
            {
                var args = new object[] { item, null };
                if (_itemSyncInfo.Invoke(null, args) is bool found && found) return args[1];
            }
            return null;
        }

        internal static void PublishItem(Item item)
        {
            var sync = ItemSyncInfo(item);
            if (sync == null) throw new InvalidOperationException("Fluid item has no native sync state.");
            var write = sync.GetType().GetMethod("WriteObjectIntoPacket", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (write == null) throw new MissingMethodException(TogetherSymbols.SyncInfo, "WriteObjectIntoPacket");
            write.Invoke(sync, null);
        }

        internal static Item Item(int id)
        {
            if (!Mp.CoreReady || !Mp.IsRunning || id <= 0 || id > ushort.MaxValue) return null;
            if (_idType == null) _idType = Reflect.Type(TogetherSymbols.KnetId);
            if (_syncType == null) _syncType = Reflect.Type(TogetherSymbols.SyncInfo);
            if (_idType == null || _syncType == null) return null;
            if (_itemById == null) _itemById = Reflect.Type(TogetherSymbols.ItemSync)?.GetMethod(TogetherSymbols.TryGetItemSyncInfo, Static, null,
                new[] { _idType, _syncType.MakeByRefType() }, null);
            var args = new[] { Activator.CreateInstance(_idType, (ushort)id), null };
            if (!(_itemById?.Invoke(null, args) is bool found) || !found) return null;
            return Reflect.GetInstance(args[1], "item") as Item;
        }

        internal static Body Body(uint sender)
        {
            if (!Mp.CoreReady || !Mp.IsRunning || !Mp.IsServer || sender > ushort.MaxValue) return null;
            if (_bodyBySender == null) _bodyBySender = Reflect.Type(TogetherSymbols.ScavPlayer)?.GetMethod("GetBodyFromClientId", Static);
            if (_bodyBySender == null) return null;
            var id = Activator.CreateInstance(_bodyBySender.GetParameters()[0].ParameterType, (ushort)sender);
            return _bodyBySender.Invoke(null, new[] { id }) as Body;
        }

        internal static object NetBody(Body body)
        {
            var type = Reflect.Type(TogetherSymbols.NetBody);
            return type == null || body == null ? null : body.GetComponent(type);
        }

        internal static bool Carries(Body body, Item item)
        {
            if (body == null || item == null) return false;
            if (body.HoldingItem(item)) return true;
            foreach (Item candidate in body.GetAllItemsThorough()) if (candidate == item) return true;
            return false;
        }
        internal static bool CanAccess(Body body, Item item)
        {
            if (body == null || item == null) return false;
            if (!Mp.IsRunning) return body.DoPickupCheck(item, noAlerts: true);
            if (!Mp.CoreReady) return false;
            // Use the same defaults as native MP combine/battery handlers; no additional range or ray check.
            if (_reachItem == null) _reachItem = Reflect.Type(TogetherSymbols.ItemSync)?.GetMethod("CheckIfBodyReachThisItem", Static,
                null, new[] { typeof(Item), typeof(Body), typeof(float), typeof(bool) }, null);
            return _reachItem?.Invoke(null, new object[] { item, body, 20f, false }) is bool allowed && allowed;
        }
    }
}
