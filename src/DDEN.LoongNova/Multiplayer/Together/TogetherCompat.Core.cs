using System;
using System.Collections;
using System.Reflection;
using DDEN.Shared;

namespace DDEN.LoongNova
{
    /// <summary>
    /// Core Together reflection adapters compatible with offline test doubles (no full Unity/Harmony dependency).
    /// </summary>
    internal static partial class TogetherCompat
    {
        private static bool _pvpLookupDone;
        private static FieldInfo _rulesField;
        private static FieldInfo _pvpField;
        private static FieldInfo _pvpMultField;
        private static MethodInfo _forceHealthMethod;

        internal static bool IsTogetherLoaded => Reflect.Type(TogetherSymbols.Net) != null;

        internal static bool IsNetBodyType(Type type) =>
            type != null && type.FullName == TogetherSymbols.NetBody;

        internal static IEnumerable AllPlayers() =>
            Reflect.GetStatic(Reflect.Type(TogetherSymbols.ScavPlayer), "AllPlayers") as IEnumerable;

        internal static void ForceHealth(object netBody)
        {
            if (_forceHealthMethod == null)
                _forceHealthMethod = Reflect.Type(TogetherSymbols.MedicalSync)?.GetMethod(TogetherSymbols.ForceHealth, BindingFlags.Public | BindingFlags.Static);
            if (_forceHealthMethod == null || netBody == null)
                throw new MissingMethodException("Together medical health sync");
            _forceHealthMethod.Invoke(null, new[] { netBody });
        }

        internal static void NotifyBodyRevived(object netBody)
        {
            var eventType = Reflect.Type(TogetherSymbols.BodyDamageEvent);
            var kind = Enum.Parse(eventType.GetNestedType("DamageEventType"), "Revive");
            var marker = Activator.CreateInstance(eventType, new[] { kind, netBody });
            netBody.GetType().GetMethod("OnDamageEvent").Invoke(netBody, new[] { marker });
            Reflect.Type(TogetherSymbols.SharedMain).GetMethod(TogetherSymbols.ForceUpdatePlayerLists, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }

        internal static void RepairPartialLimb(Limb part)
        {
            var utility = Reflect.Type(TogetherSymbols.CasualtiesTogetherUtil);
            if (utility == null) return;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            utility.GetMethod(TogetherSymbols.RestoreDetachedLimb, flags).Invoke(null, new object[] { part });
            utility.GetMethod(TogetherSymbols.IgnoreOwnLimbCollisions, flags).Invoke(null, new object[] { part.body });
            utility.GetMethod(TogetherSymbols.RebindLimbHinges, flags).Invoke(null, new object[] { part.body });
        }

        private static void EnsurePvpLookup()
        {
            if (_pvpLookupDone) return;
            _pvpLookupDone = true;
            try
            {
                var mpType = Reflect.Type(TogetherSymbols.Multiplayer);
                _rulesField = mpType?.GetField("rules", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                var rulesType = _rulesField?.FieldType;
                _pvpField = rulesType?.GetField("PVP", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                _pvpMultField = rulesType?.GetField("PVPDamageMultiplier", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
        }

        internal static bool IsPvpEnabled()
        {
            if (!Mp.IsRunning) return true;
            EnsurePvpLookup();
            if (_rulesField == null || _pvpField == null) return true;
            try
            {
                object rules = _rulesField.GetValue(null);
                if (rules == null) return true;
                return _pvpField.GetValue(rules) is bool pvp ? pvp : true;
            }
            catch { return true; }
        }

        internal static float PvpDamageMultiplier()
        {
            if (!Mp.IsRunning) return 1f;
            EnsurePvpLookup();
            if (_rulesField == null || _pvpMultField == null) return 1f;
            try
            {
                object rules = _rulesField.GetValue(null);
                if (rules == null) return 1f;
                return _pvpMultField.GetValue(rules) is float mult && mult >= 0f ? mult : 1f;
            }
            catch { return 1f; }
        }
    }
}
