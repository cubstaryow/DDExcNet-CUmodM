using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

using DDEN.Shared;

namespace DDEN.MPfix
{
    public enum CclMpSaveFixState
    {
        Unavailable,
        Active,
        Disabled,
        YieldedToExternal,
        YieldedToNative,
        Failed
    }

    /// <summary>
    /// 面向 CUCoreLib 1.2.x 在 Together 5.5.8+ / 5.5.11+ 下的动态联机存档修复。
    /// 通过 Postfix 修正 SaveCoordinator.TryGetSavePath，使其在联机单玩家存取时返回
    /// KrokMpSaveScope.Player 与实际玩家 .sv 路径；遇到 CCL 原生已支持或外部模组改写
    /// 对应接口时自动降级让位。通过 AppDomain 共享注册表与 CUCharacterLib 单例仲裁。
    /// </summary>
    public static class CclMpSaveFix
    {
        private const string OwnerName = "DDEN.Shared";
        private const string HarmonyId = "com.dden.shared.cclsavefix";
        private const int Revision = 1;
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private const string KeyOwner = "cclSaveFix.owner";
        private const string KeyRevision = "cclSaveFix.revision";
        private const string KeyHarmonyId = "cclSaveFix.harmonyId";
        private const string KeyUnpatch = "cclSaveFix.unpatch";
        private const string KeyState = "cclSaveFix.state";
        private const string KeyNote = "cclSaveFix.note";
        private const string KeyOverride = "cclSaveFix.mpfixOverride";

        private static readonly HashSet<string> KnownOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "net.cucorelib",
            "net.cucharacterlib.cclsavefix",
            "com.dden.shared.cclsavefix"
        };

        private static readonly object LockObj = new object();
        private static Harmony _harmony;
        private static bool _ownsPatch;
        private static MethodInfo _tryGetSavePathMethod;
        private static MethodInfo _embedMethod;
        private static MethodInfo _prepareRestoreMethod;
        private static MethodInfo _getScopeMethod;
        private static object _playerScopeValue;
        private static object _sharedScopeValue;
        private static int _nextExternalCheckTick;
        private static bool _externalConflictCached;
        private static string _externalConflictOwners = string.Empty;

        public static CclMpSaveFixState State
        {
            get
            {
                if (TogetherCompat.TryGetSharedRegistryValue<string>(KeyState, out var s))
                    return ParseState(s);
                return _localState;
            }
        }

        public static string ActiveOwner =>
            TogetherCompat.TryGetSharedRegistryValue<string>(KeyOwner, out var owner) ? owner : null;

        public static string StatusNote =>
            TogetherCompat.TryGetSharedRegistryValue<string>(KeyNote, out var note) ? note : _localNote;

        public static bool IsEffectivelyActive => State == CclMpSaveFixState.Active;

        private static CclMpSaveFixState _localState = CclMpSaveFixState.Unavailable;
        private static string _localNote = string.Empty;

        public static void SetEnabledPolicy(Func<bool> enabledPolicy)
        {
            var reg = TogetherCompat.GetSharedRegistry();
            if (enabledPolicy == null) reg.TryRemove(KeyOverride, out _);
            else reg[KeyOverride] = enabledPolicy;
        }

        public static void ClearEnabledPolicy()
        {
            var reg = TogetherCompat.GetSharedRegistry();
            reg.TryRemove(KeyOverride, out _);
        }

        public static void Install(Func<bool> enabledPolicy = null)
        {
            lock (LockObj)
            {
                if (enabledPolicy != null) SetEnabledPolicy(enabledPolicy);

                if (!TogetherCompat.IsLoaded)
                {
                    SetStatus(CclMpSaveFixState.Unavailable, "Together 未加载", publish: false);
                    return;
                }

                var reg = TogetherCompat.GetSharedRegistry();
                if (reg.TryGetValue(KeyOwner, out var existingOwnerObj) &&
                    existingOwnerObj is string existingOwner &&
                    !string.Equals(existingOwner, OwnerName, StringComparison.Ordinal))
                {
                    int existingRev = reg.TryGetValue(KeyRevision, out var revObj) && revObj is int r ? r : 0;
                    if (existingRev >= Revision)
                    {
                        var sharedState = reg.TryGetValue(KeyState, out var s) && s is string str
                            ? ParseState(str)
                            : CclMpSaveFixState.Active;
                        SetStatus(sharedState, "由 " + existingOwner + " 托管", publish: false);
                        return;
                    }
                    if (reg.TryGetValue(KeyUnpatch, out var unpatchObj) && unpatchObj is Action unpatchOld)
                    {
                        try { unpatchOld(); }
                        catch { }
                    }
                }

                if (_ownsPatch) return;

                if (!ResolveCclTargets())
                {
                    SetStatus(CclMpSaveFixState.Unavailable, "未找到 CCL SaveCoordinator.TryGetSavePath", publish: true);
                    return;
                }

                if (CheckExternalConflict(force: true, out var conflictOwners))
                {
                    SetStatus(CclMpSaveFixState.YieldedToExternal, "外部补丁接管：" + conflictOwners, publish: true);
                    return;
                }

                try
                {
                    _harmony = new Harmony(HarmonyId);
                    _harmony.Patch(_tryGetSavePathMethod,
                        postfix: new HarmonyMethod(typeof(CclMpSaveFix), nameof(AfterTryGetSavePath)));
                    _ownsPatch = true;
                    reg[KeyOwner] = OwnerName;
                    reg[KeyRevision] = Revision;
                    reg[KeyHarmonyId] = HarmonyId;
                    reg[KeyUnpatch] = (Action)Uninstall;
                    bool enabled = IsEnabledByPolicy();
                    SetStatus(enabled ? CclMpSaveFixState.Active : CclMpSaveFixState.Disabled,
                        enabled ? "已启用（" + OwnerName + "）" : "已由配置关闭",
                        publish: true);
                }
                catch (Exception ex)
                {
                    SetStatus(CclMpSaveFixState.Failed, ex.GetBaseException().Message, publish: true);
                }
            }
        }

        public static void Uninstall()
        {
            lock (LockObj)
            {
                if (!_ownsPatch) return;
                try { _harmony?.UnpatchSelf(); }
                catch { }
                _harmony = null;
                _ownsPatch = false;
                var reg = TogetherCompat.GetSharedRegistry();
                if (reg.TryGetValue(KeyOwner, out var owner) && string.Equals(owner as string, OwnerName, StringComparison.Ordinal))
                {
                    reg.TryRemove(KeyOwner, out _);
                    reg.TryRemove(KeyRevision, out _);
                    reg.TryRemove(KeyHarmonyId, out _);
                    reg.TryRemove(KeyUnpatch, out _);
                }
            }
        }

        private static bool ResolveCclTargets()
        {
            try
            {
                var cclAsm = Reflect.FindAssembly("CUCoreLib");
                if (cclAsm == null) return false;

                var coordType = cclAsm.GetType("CUCoreLib.Saving.SaveCoordinator", false);
                if (coordType == null) return false;

                _tryGetSavePathMethod = coordType.GetMethods(All).FirstOrDefault(m =>
                {
                    if (m.Name != "TryGetSavePath" || !m.IsStatic || m.ReturnType != typeof(bool)) return false;
                    var p = m.GetParameters();
                    return p.Length == 3 &&
                        p[0].ParameterType == typeof(bool) &&
                        p[1].IsOut && p[1].ParameterType.IsByRef && p[1].ParameterType.GetElementType().IsEnum &&
                        p[2].IsOut && p[2].ParameterType.IsByRef && p[2].ParameterType.GetElementType() == typeof(string);
                });
                if (_tryGetSavePathMethod == null) return false;

                var scopeEnumType = _tryGetSavePathMethod.GetParameters()[1].ParameterType.GetElementType();
                _playerScopeValue = Enum.Parse(scopeEnumType, "Player");
                _sharedScopeValue = Enum.Parse(scopeEnumType, "Shared");

                _embedMethod = coordType.GetMethod("EmbedIntoSaveFile", All, null, Type.EmptyTypes, null);
                _prepareRestoreMethod = coordType.GetMethod("PrepareRestoreFromSaveFile", All, null, Type.EmptyTypes, null);

                var bridgeType = cclAsm.GetType("CUCoreLib.Networking.MultiplayerBridge", false);
                _getScopeMethod = bridgeType?.GetMethod("GetKrokMpSaveScope", All, null,
                    new[] { typeof(string).MakeByRefType() }, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsEnabledByPolicy()
        {
            var reg = TogetherCompat.GetSharedRegistry();
            if (reg.TryGetValue(KeyOverride, out var overrideObj) && overrideObj is Func<bool> policy)
            {
                try { return policy(); }
                catch { return true; }
            }
            return true;
        }

        private static bool CheckExternalConflict(bool force, out string owners)
        {
            int now = Environment.TickCount;
            if (!force && unchecked(now - _nextExternalCheckTick) < 0)
            {
                owners = _externalConflictOwners;
                return _externalConflictCached;
            }
            _nextExternalCheckTick = unchecked(now + 2000);

            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectExternalOwners(_tryGetSavePathMethod, found);
            CollectExternalOwners(_embedMethod, found);
            CollectExternalOwners(_prepareRestoreMethod, found);
            CollectExternalOwners(_getScopeMethod, found);

            _externalConflictCached = found.Count > 0;
            _externalConflictOwners = _externalConflictCached ? string.Join(", ", found) : string.Empty;
            owners = _externalConflictOwners;
            return _externalConflictCached;
        }

        private static void CollectExternalOwners(MethodBase method, HashSet<string> destination)
        {
            if (method == null) return;
            try
            {
                var info = Harmony.GetPatchInfo(method);
                if (info == null) return;
                AddOwners(info.Prefixes, destination);
                AddOwners(info.Postfixes, destination);
                AddOwners(info.Transpilers, destination);
                AddOwners(info.Finalizers, destination);
            }
            catch
            {
                // ignore inspection errors
            }
        }

        private static void AddOwners(IEnumerable<Patch> patches, HashSet<string> destination)
        {
            if (patches == null) return;
            foreach (var patch in patches)
            {
                var owner = patch?.owner;
                if (string.IsNullOrEmpty(owner) || KnownOwners.Contains(owner)) continue;
                destination.Add(owner);
            }
        }

        private static void AfterTryGetSavePath(bool __0, ref object __1, ref string __2, ref bool __result)
        {
            try
            {
                if (!IsEnabledByPolicy())
                {
                    SetStatus(CclMpSaveFixState.Disabled, "已由配置关闭", publish: true);
                    return;
                }

                if (CheckExternalConflict(force: false, out var conflictOwners))
                {
                    SetStatus(CclMpSaveFixState.YieldedToExternal, "外部补丁接管：" + conflictOwners, publish: true);
                    return;
                }

                if (!TogetherCompat.IsRunning || !TogetherCompat.IsServer) return;

                string actualPath = __0 ? TogetherCompat.CurrentWritingFile : TogetherCompat.CurrentLoadingFile;
                if (string.IsNullOrEmpty(actualPath) || !File.Exists(actualPath)) return;

                if (__result && !string.IsNullOrEmpty(__2) && PathsEqual(__2, actualPath) && !Equals(__1, _sharedScopeValue))
                {
                    SetStatus(CclMpSaveFixState.YieldedToNative, "CCL 原生已支持当前路径", publish: true);
                    return;
                }

                __1 = _playerScopeValue;
                __2 = actualPath;
                __result = true;
                SetStatus(CclMpSaveFixState.Active, "已接管 Together 玩家存档路径（" + OwnerName + "）", publish: true);
            }
            catch (Exception ex)
            {
                SetStatus(CclMpSaveFixState.Failed, ex.GetBaseException().Message, publish: true);
            }
        }

        private static bool PathsEqual(string a, string b)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(a),
                    Path.GetFullPath(b),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static void SetStatus(CclMpSaveFixState state, string note, bool publish)
        {
            _localState = state;
            _localNote = note ?? string.Empty;
            if (!publish) return;
            try
            {
                var reg = TogetherCompat.GetSharedRegistry();
                reg[KeyState] = FormatState(state);
                reg[KeyNote] = _localNote;
            }
            catch
            {
                // ignore
            }
        }

        private static string FormatState(CclMpSaveFixState state) => state switch
        {
            CclMpSaveFixState.Active => "active",
            CclMpSaveFixState.Disabled => "disabled",
            CclMpSaveFixState.YieldedToExternal => "yielded_external",
            CclMpSaveFixState.YieldedToNative => "yielded_native",
            CclMpSaveFixState.Failed => "failed",
            _ => "unavailable"
        };

        private static CclMpSaveFixState ParseState(string state) => state switch
        {
            "active" => CclMpSaveFixState.Active,
            "disabled" => CclMpSaveFixState.Disabled,
            "yielded_external" => CclMpSaveFixState.YieldedToExternal,
            "yielded_native" => CclMpSaveFixState.YieldedToNative,
            "failed" => CclMpSaveFixState.Failed,
            _ => CclMpSaveFixState.Unavailable
        };
    }
}
