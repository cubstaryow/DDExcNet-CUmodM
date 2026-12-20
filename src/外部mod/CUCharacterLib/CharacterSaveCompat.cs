using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Together 5.5.8/5.5.9 + QoL 1.1.x flat/multi-slot MP saves write per-player bodies through
    /// Together.SavesystemPatch.WriteBodyFile instead of CCL's SaveCoordinator capture.
    /// This compatibility layer writes our body provider into those files and restores it on load.
    /// Uses reflection only; Together is an optional dependency.
    /// </summary>
    internal static class CharacterSaveCompat
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private const string ProviderKey = CharacterLibPlugin.Guid + ".character.v1";
        private static readonly CharacterSaveProvider Provider = new CharacterSaveProvider();

        private static Type _savesystemPatchType;
        private static PropertyInfo _netIsRunning;
        private static PropertyInfo _usesSlotLayout;
        private static FieldInfo _lastLoadedFile;
        private static MethodInfo _writeBodyFile;
        private static bool _installed;

        internal static void Install(Harmony harmony)
        {
            if (_installed || harmony == null) return;
            _installed = true;
            try
            {
                var mpAssembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, "CasualtiesMP", StringComparison.OrdinalIgnoreCase));
                if (mpAssembly == null)
                {
                    Log("Together not loaded; flat-slot save compat skipped.");
                    return;
                }

                var netType = mpAssembly.GetType("Together.Net", false);
                _savesystemPatchType = mpAssembly.GetType("Together.SavesystemPatch", false);

                _netIsRunning = netType?.GetProperty("IsRunning", All);
                _usesSlotLayout = _savesystemPatchType?.GetProperty("UsesSlotLayout", All);
                _lastLoadedFile = _savesystemPatchType?.GetField("LastLoadedFile", All);
                _writeBodyFile = _savesystemPatchType?.GetMethod("WriteBodyFile", All);

                if (_writeBodyFile != null)
                {
                    harmony.Patch(_writeBodyFile,
                        postfix: new HarmonyMethod(typeof(CharacterSaveCompat), nameof(AfterWriteBodyFile)));
                }

                var tryLoadGame = typeof(SaveSystem).GetMethod("TryLoadGame", All);
                if (tryLoadGame != null)
                {
                    harmony.Patch(tryLoadGame,
                        postfix: new HarmonyMethod(typeof(CharacterSaveCompat), nameof(AfterTryLoadGame)) { priority = Priority.Low });
                }

                Log("flat-slot save compat installed (writeBodyFile=" + (_writeBodyFile != null) +
                    ", tryLoadGame=" + (tryLoadGame != null) + ").");
            }
            catch (Exception ex)
            {
                Warn("save compat install failed: " + ex);
            }
        }

        private static bool GetBool(PropertyInfo property)
        {
            return property?.GetValue(null) is bool value && value;
        }

        private static string GetString(FieldInfo field)
        {
            return field?.GetValue(null) as string;
        }

        internal static bool IsLoadingPlayer => !string.IsNullOrEmpty(GetString(_lastLoadedFile));

        private static bool IsFlatSlotActive()
        {
            return GetBool(_netIsRunning) && GetBool(_usesSlotLayout);
        }

        private static void AfterWriteBodyFile(string dest, Body body)
        {
            if (body == null || string.IsNullOrEmpty(dest) || !File.Exists(dest) || !IsFlatSlotActive()) return;
            try
            {
                JToken payload = Provider.Capture(body);

                var root = JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(dest)));
                var cu = root["CUCoreLib"] as JObject;
                var cuBody = cu != null ? cu["body"] as JObject : null;
                bool changed = false;

                if (payload != null && payload.Type != JTokenType.Null)
                {
                    if (cu == null)
                    {
                        cu = new JObject { ["version"] = 1 };
                        root["CUCoreLib"] = cu;
                    }
                    if (cuBody == null)
                    {
                        cuBody = new JObject();
                        cu["body"] = cuBody;
                    }
                    var wrapped = new JObject
                    {
                        ["version"] = Provider.GetVersion(),
                        ["payload"] = payload
                    };
                    if (JToken.DeepEquals(cuBody[ProviderKey], wrapped)) return;
                    cuBody[ProviderKey] = wrapped;
                    changed = true;
                }
                else if (cuBody != null && cuBody[ProviderKey] != null)
                {
                    cuBody.Remove(ProviderKey);
                    changed = true;
                }

                if (changed)
                {
                    // Keep Together's valid file intact if serialization, compression or writing fails.
                    string temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(temp, SaveSystem.Zip(JsonConvert.SerializeObject(root, Formatting.None)));
                        File.Replace(temp, dest, null);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                    Log("wrote character '" + (payload != null ? payload.Value<string>("id") : "<none>") +
                        "' to flat-slot save '" + Path.GetFileName(dest) + "'.");
                }
            }
            catch (Exception ex)
            {
                Warn("AfterWriteBodyFile failed: " + ex.Message);
            }
        }

        private static void AfterTryLoadGame()
        {
            try
            {
                if (!SaveSystem.loadedRun || !IsFlatSlotActive()) return;

                string path = GetString(_lastLoadedFile);
                if (string.IsNullOrEmpty(path)) path = SaveSystem.runToLoad;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

                Body body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (body == null) return;

                // The same Body can be reused across slots. Identity alone does not prove state was loaded.
                var root = JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(path)));
                var cu = root["CUCoreLib"] as JObject;
                var cuBody = cu != null ? cu["body"] as JObject : null;
                var wrapped = cuBody != null ? cuBody[ProviderKey] as JObject : null;
                if (wrapped == null)
                {
                    CharacterSaveProvider.ForgetMissing(body);
                    var inferred = CharacterRuntime.FindUniqueByStats(body);
                    if (inferred == null)
                    {
                        if (CharacterRuntime.TryGetId(body, out _)) CharacterRuntime.Clear(body);
                        if (CharacterSaveProvider.IsLocalBody(body)) CharacterSession.Clear();
                        CharacterNetwork.NotifyBodyRestored(body);
                        return;
                    }
                    CharacterRuntime.ApplyRestored(inferred, body);
                    if (CharacterSaveProvider.IsLocalBody(body))
                    {
                        CharacterSession.LocalId = inferred.Id;
                        CharacterRuntime.RefreshWoundView(inferred, body);
                        CharacterNetwork.NotifyLocalSelectionChanged(inferred);
                    }
                    CharacterNetwork.NotifyBodyRestored(body);
                    Log("legacy save had no character payload; inferred '" + inferred.Id + "' from saved stats on '" + body.name + "'.");
                    return;
                }

                JToken payload = wrapped["payload"];
                if (payload == null || payload.Type == JTokenType.Null) return;
                int version = wrapped.Value<int?>("version") ?? 0;

                string id = payload.Type == JTokenType.Object ? payload.Value<string>("id") :
                    payload.Type == JTokenType.String ? payload.Value<string>() : null;
                if (string.IsNullOrEmpty(id))
                {
                    Warn("flat-slot save contains a character payload without an id.");
                    return;
                }

                if (CharacterRuntime.TryGetId(body, out var existingId) &&
                    string.Equals(existingId, id, StringComparison.OrdinalIgnoreCase) &&
                    CharacterIdentity.TryGetActive(body, out var loaded) && loaded.RestoredFromSave &&
                    ((payload as JObject)?["instanceId"] == null || loaded.InstanceId == payload.Value<string>("instanceId")) &&
                    JToken.DeepEquals(CharacterStates.CaptureForSave(body), (payload as JObject)?["states"] as JObject))
                {
                    // CCL's own SaveCoordinator already restored it; still tell the network layer.
                    CharacterNetwork.NotifyBodyRestored(body);
                    return;
                }

                Provider.Restore(body, payload, version, null);
            }
            catch (Exception ex)
            {
                Warn("AfterTryLoadGame failed: " + ex.Message);
            }
        }

        private static void Log(string message)
        {
            CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][SaveCompat] " + message);
        }

        private static void Warn(string message)
        {
            CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][SaveCompat] " + message);
        }
    }
}
