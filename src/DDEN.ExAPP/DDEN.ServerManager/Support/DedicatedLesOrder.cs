using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace DDEN.ServerManager.Support
{
    internal static class DedicatedLesOrder
    {
        internal static Func<bool> Active;
        private static PropertyInfo _state;
        private static FieldInfo _resource, _offset;

        internal static void Install(Harmony harmony, Type server, Type entity, Type item, Type syncable)
        {
            _state = entity.GetProperty("CreationState");
            _resource = item.GetField("resourceId");
            _offset = syncable.GetField("RPCOffset", BindingFlags.Instance | BindingFlags.NonPublic);
            if (_state == null || _resource == null || _offset == null) throw new MissingMemberException("LES initialization contract");
            var method = server.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(m => m.Name == "AddRemoteCall" && m.IsGenericMethodDefinition && m.GetParameters().Length == 5)
                .MakeGenericMethod(typeof(byte));
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(DedicatedLesOrder), nameof(BeforeSend)));
        }

        private static bool BeforeSend(object __1, ushort __3)
        {
            if (Active?.Invoke() != true || __1 == null || !_resource.DeclaringType.IsInstanceOfType(__1)
                || Convert.ToInt32(_state.GetValue(__1)) != 0) return true;
            // SyncString retains the new value. LES sends it again in OnSyncRequested,
            // after the New RPC has been queued. Only omit the premature resource-name RPC.
            object resource = _resource.GetValue(__1);
            return resource == null || __3 != (ushort)_offset.GetValue(resource);
        }
    }
}
