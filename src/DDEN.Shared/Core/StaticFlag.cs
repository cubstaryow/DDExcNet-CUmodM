using System;
using System.Reflection;

namespace DDEN.Shared
{
    // Cache the accessor, never the flag. Linked into the standalone adapters so
    // they can still run with earlier Shared API v1 builds.
    internal static class StaticFlag
    {
        internal static Func<bool> Bind(Type type, string name)
        {
            if (type == null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var getter = type.GetProperty(name, flags)?.GetGetMethod(true);
            if (getter != null)
                return getter.ReturnType == typeof(bool) && getter.GetParameters().Length == 0
                    ? (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter) : null;
            var field = type.GetField(name, flags);
            if (field?.FieldType != typeof(bool)) return null;
            return () => (bool)field.GetValue(null);
        }
    }
}
