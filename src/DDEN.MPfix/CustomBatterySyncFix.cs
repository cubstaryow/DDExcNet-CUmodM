using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DDEN.MPfix
{
    /// <summary>
    /// Universal custom battery compatibility for Together 5.5.x SyncInfo.
    /// Encodes any mod's custom batteryType into 64..255 without touching vanilla 0..3 batteries.
    /// </summary>
    internal static class CustomBatterySyncFix
    {
        internal const string PatchLabel = "自定义电池兼容";

        private static readonly object InstallLock = new object();
        private static readonly CustomBatteryCodec Codec = new CustomBatteryCodec();

        private static bool _installed;
        private static bool _failed;
        private static bool _catalogPreloaded;

        private static FieldInfo _currentBatteryField;
        private static MemberInfo _netVarValueMember;
        private static FieldInfo _globalItemsField;
        private static Type _batteryInfoType;
        private static FieldInfo _batteryInfoMaxChargeField;
        private static PropertyInfo _batteryInfoMaxChargeProp;
        private static FieldInfo _batteryItemTypeField;
        private static FieldInfo _batteryItemMaxChargeField;

        private static bool Enabled => MPfixPlugin.Active;

        internal static bool Install(Harmony harmony)
        {
            if (harmony == null) return false;
            lock (InstallLock)
            {
                if (_installed) return true;
                if (_failed) return false;

                try
                {
                    Type syncInfoType = AccessTools.TypeByName("Together.SyncInfo");
                    if (syncInfoType == null)
                    {
                        _failed = true;
                        MPfixPlugin.Log?.Warn($"[{PatchLabel}] Together.SyncInfo 未找到。");
                        return false;
                    }

                    _currentBatteryField = AccessTools.Field(syncInfoType, "current_battery");
                    if (_currentBatteryField != null)
                    {
                        Type netVarType = _currentBatteryField.FieldType;
                        _netVarValueMember = (MemberInfo)AccessTools.Property(netVarType, "Value")
                            ?? AccessTools.Field(netVarType, "Value");
                    }

                    Type itemType = AccessTools.TypeByName("Item");
                    _globalItemsField = itemType != null ? AccessTools.Field(itemType, "GlobalItems") : null;
                    _batteryInfoType = AccessTools.TypeByName("BatteryInfo");
                    if (_batteryInfoType != null)
                    {
                        _batteryInfoMaxChargeField = AccessTools.Field(_batteryInfoType, "maxCharge");
                        _batteryInfoMaxChargeProp = AccessTools.Property(_batteryInfoType, "maxCharge");
                    }
                    Type batteryItemType = AccessTools.TypeByName("BatteryItem");
                    if (batteryItemType != null)
                    {
                        _batteryItemTypeField = AccessTools.Field(batteryItemType, "batteryType");
                        _batteryItemMaxChargeField = AccessTools.Field(batteryItemType, "maxCharge");
                    }

                    var transpiler = new HarmonyMethod(typeof(CustomBatterySyncFix), nameof(TranspileEnumTryParse));
                    int patchedCount = 0;

                    foreach (MethodInfo method in AccessTools.GetDeclaredMethods(syncInfoType))
                    {
                        if (method == null || method.IsAbstract || method.IsGenericMethodDefinition || method.GetMethodBody() == null)
                            continue;
                        if (method.Name == "DoBattery") continue;
                        harmony.Patch(method, transpiler: transpiler);
                        patchedCount++;
                    }

                    MethodInfo doBattery = AccessTools.Method(syncInfoType, "DoBattery");
                    if (doBattery == null)
                    {
                        _failed = true;
                        MPfixPlugin.Log?.Warn($"[{PatchLabel}] Together.SyncInfo.DoBattery 未找到。");
                        return false;
                    }

                    harmony.Patch(doBattery, prefix: new HarmonyMethod(typeof(CustomBatterySyncFix), nameof(DoBatteryPrefix)));
                    patchedCount++;

                    _installed = true;
                    MPfixPlugin.Log?.Info($"[{PatchLabel}] 已安装通用自定义电池同步修复（{patchedCount} 个入口）。");
                    return true;
                }
                catch (Exception ex)
                {
                    _failed = true;
                    MPfixPlugin.Log?.Warn($"[{PatchLabel}] 安装失败：" + ex.GetBaseException().Message);
                    return false;
                }
            }
        }

        public static bool TryParseBattery<TEnum>(string batteryType, out TEnum result) where TEnum : struct
        {
            if (Enum.TryParse(batteryType, out result))
                return true;

            if (Enabled)
            {
                EnsureCatalogLoaded();
                if (Codec.TryEncode(batteryType, out byte code))
                {
                    result = (TEnum)Enum.ToObject(typeof(TEnum), code);
                    return true;
                }
            }

            result = default;
            return false;
        }

        private static bool IsEnumTryParseMethod(MethodInfo target)
        {
            if (target == null || target.DeclaringType != typeof(Enum) || target.Name != nameof(Enum.TryParse))
                return false;
            if (!target.IsGenericMethod) return false;
            ParameterInfo[] parameters = target.GetParameters();
            return parameters.Length == 2
                && parameters[0].ParameterType == typeof(string)
                && parameters[1].IsOut;
        }

        private static IEnumerable<CodeInstruction> TranspileEnumTryParse(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo genericHelper = typeof(CustomBatterySyncFix).GetMethod(
                nameof(TryParseBattery), BindingFlags.Public | BindingFlags.Static);

            foreach (CodeInstruction ci in instructions)
            {
                if ((ci.opcode == OpCodes.Call || ci.opcode == OpCodes.Callvirt)
                    && ci.operand is MethodInfo target
                    && IsEnumTryParseMethod(target))
                {
                    Type enumType = target.GetGenericArguments()[0];
                    ci.opcode = OpCodes.Call;
                    ci.operand = genericHelper.MakeGenericMethod(enumType);
                }
                yield return ci;
            }
        }

        private static bool DoBatteryPrefix(object __instance, object __0)
        {
            if (!Enabled) return true;
            try
            {
                if (__instance == null || _currentBatteryField == null || _netVarValueMember == null)
                    return true;

                object netVar = _currentBatteryField.GetValue(__instance);
                if (netVar == null) return true;

                object val = _netVarValueMember is PropertyInfo prop
                    ? prop.GetValue(netVar)
                    : ((FieldInfo)_netVarValueMember).GetValue(netVar);
                if (!TryReadCode(val, out byte code) || code < CustomBatteryCodec.FirstCustomCode)
                    return true;

                if (!Codec.TryDecode(code, out string batteryType))
                {
                    RefreshCatalogFromGlobalItems();
                    Codec.TryDecode(code, out batteryType);
                }

                if (!string.IsNullOrEmpty(batteryType) && __0 != null)
                {
                    IDictionary globalItems = _globalItemsField?.GetValue(null) as IDictionary;
                    object info = globalItems != null && globalItems.Contains(batteryType) ? globalItems[batteryType] : null;
                    if (info != null && (_batteryInfoType == null || _batteryInfoType.IsInstanceOfType(info)))
                    {
                        _batteryItemTypeField?.SetValue(__0, batteryType);
                        object maxCharge = _batteryInfoMaxChargeField != null
                            ? _batteryInfoMaxChargeField.GetValue(info)
                            : _batteryInfoMaxChargeProp?.GetValue(info, null);
                        if (maxCharge != null)
                            _batteryItemMaxChargeField?.SetValue(__0, maxCharge);
                    }
                }

                return false;
            }
            catch
            {
                return true;
            }
        }

        private static void EnsureCatalogLoaded()
        {
            if (_catalogPreloaded) return;
            RefreshCatalogFromGlobalItems();
        }

        private static void RefreshCatalogFromGlobalItems()
        {
            try
            {
                IDictionary globalItems = _globalItemsField?.GetValue(null) as IDictionary;
                if (globalItems == null || globalItems.Count == 0) return;

                var ids = new List<string>();
                foreach (DictionaryEntry entry in globalItems)
                {
                    if (!(entry.Key is string id) || entry.Value == null) continue;
                    Type valType = entry.Value.GetType();
                    bool isBattery = _batteryInfoType != null
                        ? _batteryInfoType.IsAssignableFrom(valType)
                        : valType.Name.IndexOf("BatteryInfo", StringComparison.Ordinal) >= 0;
                    if (isBattery) ids.Add(id);
                }

                if (ids.Count > 0)
                {
                    Codec.PreloadCatalog(ids);
                    _catalogPreloaded = true;
                }
            }
            catch
            {
                // Ignore catalog scan errors.
            }
        }

        private static bool TryReadCode(object value, out byte code)
        {
            code = 0;
            if (value == null) return false;
            Type type = value.GetType();
            if (type.IsEnum || type == typeof(byte) || type == typeof(sbyte) || type == typeof(int) || type == typeof(uint))
            {
                code = Convert.ToByte(value);
                return true;
            }
            return false;
        }
    }
}
