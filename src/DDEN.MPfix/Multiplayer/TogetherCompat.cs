using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;

using DDEN.Shared;

namespace DDEN.MPfix
{
    /// <summary>
    /// 面向 Together (CasualtiesMP 5.5.x) 的稳定兼容层 API v1。
    /// 按方法签名与多版本候选名探测内部成员（5.5.8/5.5.9 与 5.5.11+），
    /// 并通过 AppDomain 共享注册表与 CUCharacterLib 零硬引用联动。
    /// </summary>
    public static class TogetherCompat
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string SharedRegistryKey = "CUMod.TogetherCompat.Registry.v1";

        private static readonly object InitLock = new object();
        private static Assembly _mpAssembly;
        private static bool _loadHookInstalled;
        private static bool _bodyWriteHookInstalled;

        private static Type _netType;
        private static PropertyInfo _netIsRunning;
        private static PropertyInfo _netIsServer;
        private static PropertyInfo _netIsHost;
        private static PropertyInfo _netIsClient;
        private static PropertyInfo _netIsDedicatedServer;

        private static Type _pluginType;
        private static PropertyInfo _pluginInitialized;
        private static FieldInfo _pluginInitializedField;
        private static PropertyInfo _pluginForceDisabled;
        private static FieldInfo _pluginForceDisabledField;

        private static Type _savesystemPatchType;
        private static MethodInfo _writeBodyMethod;
        private static FieldInfo _loadContextField;
        private static FieldInfo _writeContextField;
        private static FieldInfo _writeContextFallback1;
        private static FieldInfo _writeContextFallback2;
        private static PropertyInfo _usesSlotLayout;
        private static PropertyInfo _slotArmed;
        private static MethodInfo _resolvePlayerFile;
        private static MethodInfo _playerSavePath;

        private static Type _scavPlayerType;
        private static FieldInfo _localPlayerField;
        private static PropertyInfo _localPlayerProp;
        private static MethodInfo _playerForBody;

        private static Type _netBodyType;
        private static PropertyInfo _syncBodyProp;

        private static ISet<string> _localOnlyCommands;

        [ThreadStatic]
        private static Stack<string> _loadRunStack;

        /// <summary>Together 保存单个玩家身体文件后触发（参数：body, saveFilePath）。</summary>
        public static event Action<Body, string> BodySaved;

        public static bool IsLoaded => EnsureAssemblyResolved() != null;
        public static string TogetherVersion { get; private set; } = string.Empty;
        public static string WriteMethodName => _writeBodyMethod?.Name ?? string.Empty;
        public static string LoadFieldName => _loadContextField?.Name ?? string.Empty;
        public static string WriteFieldName => _writeContextField?.Name ?? string.Empty;
        public static string PlayerFileMethodName => (_resolvePlayerFile ?? _playerSavePath)?.Name ?? string.Empty;
        public static bool HasBodyWriteMethod => _writeBodyMethod != null;
        public static bool HasSyncBodyMember => _syncBodyProp != null;

        public static bool IsRunning => ReadBool(_netIsRunning);
        public static bool IsServer => ReadBool(_netIsServer);
        public static bool IsHost => ReadBool(_netIsHost);
        public static bool IsClient => ReadBool(_netIsClient);
        public static bool IsDedicatedServer => ReadBool(_netIsDedicatedServer);

        public static bool IsReady
        {
            get
            {
                if (!IsLoaded) return false;
                bool? init = ReadBoolMember(_pluginInitialized, _pluginInitializedField);
                bool? disabled = ReadBoolMember(_pluginForceDisabled, _pluginForceDisabledField);
                if (init.HasValue && !init.Value) return false;
                if (disabled.HasValue && disabled.Value) return false;
                return true;
            }
        }

        public static bool UsesSlotLayout => ReadBool(_usesSlotLayout);
        public static bool SlotArmed => ReadBool(_slotArmed);
        public static bool IsFlatSlotActive => IsRunning && UsesSlotLayout;

        public static string CurrentLoadingFile
        {
            get
            {
                EnsureAssemblyResolved();
                string fromField = ReadString(_loadContextField);
                if (!string.IsNullOrEmpty(fromField)) return fromField;
                if (_loadRunStack != null && _loadRunStack.Count > 0)
                {
                    string captured = _loadRunStack.Peek();
                    if (!string.IsNullOrEmpty(captured)) return captured;
                }
                return null;
            }
        }

        public static string CurrentWritingFile
        {
            get
            {
                EnsureAssemblyResolved();
                string primary = ReadString(_writeContextField);
                if (!string.IsNullOrEmpty(primary)) return primary;
                string fb1 = ReadString(_writeContextFallback1);
                if (!string.IsNullOrEmpty(fb1)) return fb1;
                string fb2 = ReadString(_writeContextFallback2);
                if (!string.IsNullOrEmpty(fb2)) return fb2;
                return null;
            }
        }

        public static bool IsLoadingPlayer => !string.IsNullOrEmpty(CurrentLoadingFile);

        public static ConcurrentDictionary<string, object> GetSharedRegistry()
        {
            lock (typeof(AppDomain))
            {
                if (AppDomain.CurrentDomain.GetData(SharedRegistryKey) is ConcurrentDictionary<string, object> existing)
                    return existing;
                var created = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);
                AppDomain.CurrentDomain.SetData(SharedRegistryKey, created);
                return created;
            }
        }

        public static bool TryGetSharedRegistryValue<T>(string key, out T value)
        {
            value = default;
            if (string.IsNullOrEmpty(key)) return false;
            var reg = GetSharedRegistry();
            if (reg.TryGetValue(key, out var raw) && raw is T typed)
            {
                value = typed;
                return true;
            }
            return false;
        }

        public static void SetSharedRegistryValue(string key, object value)
        {
            if (string.IsNullOrEmpty(key)) return;
            var reg = GetSharedRegistry();
            if (value == null) reg.TryRemove(key, out _);
            else reg[key] = value;
        }

        public static void EnsureInstalled(Harmony harmony)
        {
            if (harmony == null) return;
            lock (InitLock)
            {
                EnsureLoadScopeHook(harmony);
                var mp = EnsureAssemblyResolved();
                if (mp != null)
                {
                    EnsureBodyWriteHook(harmony);
                    PublishDiagnostics();
                }
            }
        }

        private static void EnsureLoadScopeHook(Harmony harmony)
        {
            if (_loadHookInstalled || harmony == null) return;
            try
            {
                var tryLoadGame = typeof(SaveSystem).GetMethod("TryLoadGame", All, null, Type.EmptyTypes, null);
                if (tryLoadGame == null) return;
                harmony.Patch(
                    tryLoadGame,
                    prefix: new HarmonyMethod(typeof(TogetherCompat), nameof(OnTryLoadGamePrefix)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(TogetherCompat), nameof(OnTryLoadGameFinalizer)) { priority = Priority.Last });
                _loadHookInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Debug("[TogetherCompat] 挂载 TryLoadGame 上下文捕获失败：" + ex.GetBaseException().Message);
            }
        }

        private static void EnsureBodyWriteHook(Harmony harmony)
        {
            if (_bodyWriteHookInstalled || harmony == null || _writeBodyMethod == null) return;
            try
            {
                var postfix = typeof(TogetherCompat).GetMethod(nameof(OnWriteBodyPostfix), BindingFlags.NonPublic | BindingFlags.Static);
                harmony.Patch(_writeBodyMethod, postfix: new HarmonyMethod(postfix));
                _bodyWriteHookInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Debug("[TogetherCompat] 挂载 " + _writeBodyMethod.Name + " 失败：" + ex.GetBaseException().Message);
            }
        }

        private static void OnTryLoadGamePrefix()
        {
            var stack = _loadRunStack ?? (_loadRunStack = new Stack<string>(2));
            stack.Push(SaveSystem.runToLoad ?? string.Empty);
        }

        private static Exception OnTryLoadGameFinalizer(Exception __exception)
        {
            if (_loadRunStack != null && _loadRunStack.Count > 0)
                _loadRunStack.Pop();
            return __exception;
        }

        // Positional parameters (__0, __1) stay compatible across Together 5.5.8/5.5.9 (dest, body)
        // and Together 5.5.11+ (saveSvFilePath, body).
        private static void OnWriteBodyPostfix(string __0, Body __1)
        {
            var handlers = BodySaved;
            if (handlers == null || __1 == null || string.IsNullOrEmpty(__0)) return;
            try { handlers(__1, __0); }
            catch (Exception ex) { Log.Debug("[TogetherCompat] BodySaved 回调异常：" + ex.GetBaseException().Message); }
        }

        private static Assembly EnsureAssemblyResolved()
        {
            if (_mpAssembly != null) return _mpAssembly;
            lock (InitLock)
            {
                if (_mpAssembly != null) return _mpAssembly;
                var mp = Reflect.FindAssembly("CasualtiesMP");
                if (mp == null) return null;
                BindMembers(mp);
                _mpAssembly = mp;
                return _mpAssembly;
            }
        }

        private static void BindMembers(Assembly mp)
        {
            try { TogetherVersion = mp.GetName().Version?.ToString() ?? string.Empty; }
            catch { TogetherVersion = string.Empty; }

            _netType = mp.GetType("Together.Net", false);
            _netIsRunning = _netType?.GetProperty("IsRunning", All);
            _netIsServer = _netType?.GetProperty("IsServer", All);
            _netIsHost = _netType?.GetProperty("IsHost", All);
            _netIsClient = _netType?.GetProperty("IsClient", All);
            _netIsDedicatedServer = _netType?.GetProperty("IsDedicatedServer", All);

            _pluginType = mp.GetType("Together.Plugin", false);
            _pluginInitialized = _pluginType?.GetProperty("SUCCESFULLY_INITIALIZED", All);
            _pluginInitializedField = _pluginType?.GetField("SUCCESFULLY_INITIALIZED", All);
            _pluginForceDisabled = _pluginType?.GetProperty("FORCE_DISABLE_MP_MOD", All);
            _pluginForceDisabledField = _pluginType?.GetField("FORCE_DISABLE_MP_MOD", All);

            _savesystemPatchType = mp.GetType("Together.SavesystemPatch", false);
            if (_savesystemPatchType != null)
            {
                _writeBodyMethod =
                    FindMethod(_savesystemPatchType, "WriteSaveForBody", typeof(string), typeof(Body)) ??
                    FindMethod(_savesystemPatchType, "WriteBodyFile", typeof(string), typeof(Body));

                _loadContextField =
                    FindStringField(_savesystemPatchType, "ContextLoadingFile") ??
                    FindStringField(_savesystemPatchType, "LastLoadedFile");

                _writeContextField = FindStringField(_savesystemPatchType, "ContextWritingFile");
                _writeContextFallback1 = FindStringField(_savesystemPatchType, "ForcedSaveFile");
                _writeContextFallback2 = FindStringField(_savesystemPatchType, "LastWrittenFile");
                if (_writeContextField == null)
                {
                    _writeContextField = _writeContextFallback1 ?? _writeContextFallback2;
                    if (_writeContextField == _writeContextFallback1) _writeContextFallback1 = null;
                    else if (_writeContextField == _writeContextFallback2) _writeContextFallback2 = null;
                }

                _usesSlotLayout = _savesystemPatchType.GetProperty("UsesSlotLayout", All);
                _slotArmed = _savesystemPatchType.GetProperty("SlotArmed", All);
            }

            _scavPlayerType = mp.GetType("Together.ScavPlayer", false);
            if (_scavPlayerType != null)
            {
                _localPlayerField = _scavPlayerType.GetField("LocalPlayer", All);
                _localPlayerProp = _scavPlayerType.GetProperty("LocalPlayer", All);
                _playerForBody = FindMethod(_scavPlayerType, "GetPlayerFromBody", typeof(Body));
                if (_savesystemPatchType != null)
                {
                    _resolvePlayerFile = FindMethod(_savesystemPatchType, "ResolvePlayerFile", _scavPlayerType);
                    _playerSavePath = FindMethod(_savesystemPatchType, "PlayerSavePath", _scavPlayerType);
                }
            }

            _netBodyType = mp.GetType("Together.NetBody", false);
            _syncBodyProp = _netBodyType?.GetProperty("syncBody", All);

            _localOnlyCommands = mp.GetType("Together.Con", false)?
                .GetField("localonly_commands", All)?
                .GetValue(null) as ISet<string>;
        }

        private static void PublishDiagnostics()
        {
            try
            {
                var reg = GetSharedRegistry();
                reg["together.version"] = TogetherVersion;
                reg["together.writeMethod"] = WriteMethodName;
                reg["together.loadField"] = LoadFieldName;
                reg["together.writeField"] = WriteFieldName;
                reg["together.provider"] = "DDEN.Shared";
            }
            catch
            {
                // diagnostics are best-effort
            }
        }

        public static bool TryGetPlayerSavePath(Body body, out string path)
        {
            path = null;
            if (body == null || EnsureAssemblyResolved() == null || _playerForBody == null) return false;
            try
            {
                var playerObject = _playerForBody.Invoke(null, new object[] { body });
                if (playerObject == null) return false;
                if (_resolvePlayerFile != null)
                {
                    path = _resolvePlayerFile.Invoke(null, new[] { playerObject }) as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return true;
                }
                if (_playerSavePath != null)
                {
                    path = _playerSavePath.Invoke(null, new[] { playerObject }) as string;
                    return !string.IsNullOrEmpty(path);
                }
                return !string.IsNullOrEmpty(path);
            }
            catch
            {
                path = null;
                return false;
            }
        }

        public static bool IsHostPlayer(Body body)
        {
            if (body == null || EnsureAssemblyResolved() == null || _playerForBody == null) return false;
            try
            {
                var local = _localPlayerField != null ? _localPlayerField.GetValue(null) : _localPlayerProp?.GetValue(null, null);
                return local != null && ReferenceEquals(local, _playerForBody.Invoke(null, new object[] { body }));
            }
            catch
            {
                return false;
            }
        }

        public static bool HasSyncBody(Body body)
        {
            if (body == null || EnsureAssemblyResolved() == null || _syncBodyProp == null || _netBodyType == null)
                return false;
            try
            {
                var netBody = body.GetComponent(_netBodyType);
                return netBody != null && _syncBodyProp.GetValue(netBody, null) != null;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryRegisterLocalOnlyCommand(string command)
        {
            if (string.IsNullOrEmpty(command) || EnsureAssemblyResolved() == null) return false;
            if (_localOnlyCommands == null)
            {
                _localOnlyCommands = _mpAssembly?.GetType("Together.Con", false)?
                    .GetField("localonly_commands", All)?
                    .GetValue(null) as ISet<string>;
            }
            if (_localOnlyCommands == null) return false;
            _localOnlyCommands.Add(command);
            return true;
        }

        public static string GetStatusSummary()
        {
            if (!IsLoaded) return "Together=not-loaded";
            return "Together=" + TogetherVersion +
                ", writeMethod=" + (string.IsNullOrEmpty(WriteMethodName) ? "missing" : WriteMethodName) +
                ", loadField=" + (string.IsNullOrEmpty(LoadFieldName) ? "missing" : LoadFieldName) +
                ", writeField=" + (string.IsNullOrEmpty(WriteFieldName) ? "missing" : WriteFieldName) +
                ", playerFile=" + (string.IsNullOrEmpty(PlayerFileMethodName) ? "missing" : PlayerFileMethodName) +
                ", syncBody=" + HasSyncBodyMember;
        }

        private static MethodInfo FindMethod(Type type, string name, params Type[] parameterTypes)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            return type.GetMethod(name, All, null, parameterTypes, null);
        }

        private static FieldInfo FindStringField(Type type, string name)
        {
            var field = type?.GetField(name, All);
            return field != null && field.FieldType == typeof(string) ? field : null;
        }

        private static bool ReadBool(PropertyInfo property)
        {
            if (property == null) return false;
            try { return property.GetValue(null, null) is bool value && value; }
            catch { return false; }
        }

        private static bool? ReadBoolMember(PropertyInfo prop, FieldInfo field)
        {
            try
            {
                if (prop != null && prop.CanRead && prop.GetValue(null, null) is bool pv) return pv;
                if (field != null && field.GetValue(null) is bool fv) return fv;
            }
            catch { }
            return null;
        }

        private static string ReadString(FieldInfo field)
        {
            if (field == null) return null;
            try { return field.GetValue(null) as string; }
            catch { return null; }
        }
    }
}
