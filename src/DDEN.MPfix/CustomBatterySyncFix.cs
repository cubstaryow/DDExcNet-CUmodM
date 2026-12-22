using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace DDEN.MPfix
{
    /// <summary>
    /// Universal custom battery compatibility for Together 5.5.x SyncInfo.
    /// Encodes any mod's custom batteryType into 64..255 without touching vanilla 0..3 batteries,
    /// and automatically cooperates or yields when another mod provides custom battery sync.
    /// </summary>
    internal static class CustomBatterySyncFix
    {
        internal const string PatchLabel = "MP自定义电池兼容";

        private static readonly object InstallLock = new object();
        private static readonly CustomBatteryCodec Codec = new CustomBatteryCodec();
        private static readonly List<MethodInfo> SyncTargets = new List<MethodInfo>();

        private static bool _installed;
        private static bool _failed;
        private static bool _catalogPreloaded;
        private static bool _transpilerFoundBatteryTryParse;

        private static string _ownerId;
        private static MethodInfo _doBatteryMethod;
        private static Type _currentBatteryEnumType;
        private static CustomBatteryCompatMode _compatMode = CustomBatteryCompatMode.Standalone;
        private static string _peerOwner;
        private static float _nextPeerCheckTime = -100f;

        private static FieldInfo _currentBatteryField;
        private static MemberInfo _netVarValueMember;
        private static FieldInfo _globalItemsField;
        private static Type _batteryInfoType;
        private static FieldInfo _batteryInfoMaxChargeField;
        private static PropertyInfo _batteryInfoMaxChargeProp;
        private static FieldInfo _batteryItemTypeField;
        private static FieldInfo _batteryItemMaxChargeField;

        private static bool Enabled => MPfixPlugin.Active;

        internal static CustomBatteryCompatMode CompatMode => _compatMode;
        internal static string PeerOwner => _peerOwner;

        internal static string StatusNote
        {
            get
            {
                if (_compatMode == CustomBatteryCompatMode.Standalone) return null;
                if (!string.IsNullOrEmpty(_peerOwner))
                    return ModuleText.LF($"已协同同类兼容（{_peerOwner}）");
                return _compatMode == CustomBatteryCompatMode.YieldToPeer ? ModuleText.L("已让位原生/外部电池同步") : null;
            }
        }

        internal static string ConfigLockReason => StatusNote ?? "内置功能，不可关闭";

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

                    _ownerId = harmony.Id;
                    _currentBatteryEnumType = AccessTools.TypeByName("Together.SyncInfo+CurrentBattery")
                        ?? AccessTools.TypeByName("Together.CurrentBattery");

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

                    SyncTargets.Clear();
                    _transpilerFoundBatteryTryParse = false;

                    MethodInfo inactiveChanged = AccessTools.Method(syncInfoType, "InactiveChanged");
                    MethodInfo writePacket = AccessTools.Method(syncInfoType, "WriteObjectIntoPacket");
                    if (inactiveChanged != null) SyncTargets.Add(inactiveChanged);
                    if (writePacket != null) SyncTargets.Add(writePacket);

                    if (SyncTargets.Count == 0)
                    {
                        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(syncInfoType))
                        {
                            if (method == null || method.IsAbstract || method.IsGenericMethodDefinition || method.GetMethodBody() == null)
                                continue;
                            if (method.Name == "DoBattery") continue;
                            SyncTargets.Add(method);
                        }
                    }

                    var transpiler = new HarmonyMethod(typeof(CustomBatterySyncFix), nameof(TranspileEnumTryParse))
                    {
                        priority = Priority.Last
                    };

                    int patchedCount = 0;
                    for (int i = 0; i < SyncTargets.Count; i++)
                    {
                        harmony.Patch(SyncTargets[i], transpiler: transpiler);
                        patchedCount++;
                    }

                    _doBatteryMethod = AccessTools.Method(syncInfoType, "DoBattery");
                    if (_doBatteryMethod == null)
                    {
                        _failed = true;
                        MPfixPlugin.Log?.Warn($"[{PatchLabel}] Together.SyncInfo.DoBattery 未找到。");
                        return false;
                    }

                    var doBatteryPrefix = new HarmonyMethod(typeof(CustomBatterySyncFix), nameof(DoBatteryPrefix))
                    {
                        priority = Priority.Low
                    };
                    harmony.Patch(_doBatteryMethod, prefix: doBatteryPrefix);
                    patchedCount++;

                    _installed = true;
                    RefreshPeerMode(force: true);
                    MPfixPlugin.Log?.Info($"[{PatchLabel}] 已安装通用自定义电池同步兼容（{patchedCount} 个入口，模式={_compatMode}）。");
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

        internal static void RefreshPeerMode(bool force = false)
        {
            if (!_installed) return;
            float now = Time.unscaledTime;
            if (!force && now < _nextPeerCheckTime) return;
            _nextPeerCheckTime = now + 5f;

            string foundSyncOwner = null;
            for (int i = 0; i < SyncTargets.Count; i++)
            {
                string owner = FindForeignPatchOwner(SyncTargets[i]);
                if (!string.IsNullOrEmpty(owner))
                {
                    foundSyncOwner = owner;
                    break;
                }
            }

            string foundDoBatteryOwner = FindForeignPatchOwner(_doBatteryMethod);
            CustomBatteryCompatMode nextMode = CustomBatteryCodec.EvaluatePeerMode(
                _transpilerFoundBatteryTryParse,
                !string.IsNullOrEmpty(foundSyncOwner),
                !string.IsNullOrEmpty(foundDoBatteryOwner));
            string nextOwner = foundDoBatteryOwner ?? foundSyncOwner;

            if (nextMode != _compatMode || !string.Equals(nextOwner, _peerOwner, StringComparison.Ordinal))
            {
                _compatMode = nextMode;
                _peerOwner = nextOwner;
                if (_compatMode != CustomBatteryCompatMode.Standalone)
                {
                    MPfixPlugin.Log?.Info($"[{PatchLabel}] {StatusNote ?? "已切换兼容模式"}（模式={_compatMode}）。");
                }
            }
        }

        private static string FindForeignPatchOwner(MethodBase method)
        {
            if (method == null) return null;
            Patches info = Harmony.GetPatchInfo(method);
            if (info == null) return null;

            string owner = FirstForeignOwner(info.Prefixes)
                ?? FirstForeignOwner(info.Postfixes)
                ?? FirstForeignOwner(info.Transpilers)
                ?? FirstForeignOwner(info.Finalizers);
            return owner;
        }

        private static string FirstForeignOwner(IEnumerable<Patch> patches)
        {
            if (patches == null) return null;
            foreach (Patch p in patches)
            {
                if (p != null && !string.IsNullOrEmpty(p.owner) && !string.Equals(p.owner, _ownerId, StringComparison.Ordinal))
                    return p.owner;
            }
            return null;
        }

        public static bool TryParseBattery<TEnum>(string batteryType, out TEnum result) where TEnum : struct
        {
            if (Enum.TryParse(batteryType, out result))
                return true;

            RefreshPeerMode();
            if (!Enabled || _compatMode == CustomBatteryCompatMode.YieldToPeer)
                return false;

            EnsureCatalogLoaded();
            if (Codec.TryEncode(batteryType, out byte code))
            {
                result = (TEnum)Enum.ToObject(typeof(TEnum), code);
                return true;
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
                    if (_currentBatteryEnumType == null || enumType == _currentBatteryEnumType)
                    {
                        _transpilerFoundBatteryTryParse = true;
                        ci.opcode = OpCodes.Call;
                        ci.operand = genericHelper.MakeGenericMethod(enumType);
                    }
                }
                yield return ci;
            }
        }

        private static bool DoBatteryPrefix(object __instance, object __0)
        {
            RefreshPeerMode();
            if (!Enabled || _compatMode == CustomBatteryCompatMode.YieldToPeer)
                return true;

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

                if (_currentBatteryEnumType != null && Enum.IsDefined(_currentBatteryEnumType, code))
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
