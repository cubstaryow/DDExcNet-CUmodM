using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DDEN.LoongNova;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json.Linq;

internal static class Fixture
{
    private static int _checks;
    private static void Check(bool result, string message) { _checks++; if (!result) throw new Exception(message); }
    private static int Main()
    {
        try { Run(); return 0; }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.GetType().FullName + ": " + error.Message);
            if (error.InnerException != null) Console.Error.WriteLine(error.InnerException.GetType().FullName + ": " + error.InnerException.Message);
            return 1;
        }
    }
    private static void AliasChecks()
    {
        foreach (string legacy in new[] { JiahaoItemAlias.LegacyId, "  " + JiahaoItemAlias.LegacyId.ToUpperInvariant() + "$0.5  " })
        {
            Check(CUCoreLib.Helpers.CustomInstantiate.ResolveSavedResource(legacy).GetComponent<Item>().id == Registration.JiahaoId,
                "Old save resource resolves to a canonical-ID item before native restoration");
            Check(CUCoreLib.Helpers.CustomInstantiate.ResolvePrefab(legacy).GetComponent<Item>().id == Registration.JiahaoId,
                "Old spawn resource resolves to a canonical-ID prefab");
            Check(CUCoreLib.Helpers.CustomInstantiate.GetOrCreateTemplate(legacy).GetComponent<Item>().id == Registration.JiahaoId,
                "Legacy template lookup cannot create a second identity");
            Check(CUCoreLib.Registries.ItemRegistry.TryGetCustomInfo(legacy, out var info) && info == Registration.JiahaoId,
                "MP preflight resolves the legacy metadata ID before prefab creation");
            Check(CUCoreLib.Registries.ItemRegistry.TryGetItemInfo(legacy, out info) && info == Registration.JiahaoId,
                "Legacy stats resolve to canonical stats");
            Check(CUCoreLib.Registries.ItemRegistry.TryGetIcon(legacy, out info) && info == Registration.JiahaoId,
                "Legacy icon lookup resolves to canonical icon");
        }
        foreach (string other in new[] { null, "", "hoodie", Registration.JiahaoId, JiahaoItemAlias.LegacyId + "-extra", " rifle$0.5 " })
            Check(JiahaoItemAlias.Resolve(other) == other, "Unrelated IDs and spawn suffixes remain byte-for-byte unchanged");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run()
    {
        var harmony = new Harmony("offline.jiahao");
        harmony.PatchAll(typeof(JiahaoCommands)); harmony.PatchAll(typeof(MockAdminRouting));
        Check(!CUCoreLib.Registries.ConsoleCommandRegistry.Commands.ContainsKey("dden-jiahao")
            && !CUCoreLib.Registries.ConsoleCommandRegistry.Commands.ContainsKey("bbj"), "Hidden parameter must not register a public command");
        harmony.PatchAll(typeof(JiahaoItemAlias));
        AliasChecks();
        var console = ConsoleScript.instance = new ConsoleScript();
        var body = new Body(); PlayerCamera.main = new PlayerCamera { body = body };
        console.Run("dden", "bbj");
        Check(CustomFactory.Creates == 1 && JiahaoCommands.Claim(body).Claimed && console.Clears == 1, "First native console invocation grants/commits/clears once");
        Check(!console.Cheated && console.NativeCalls == 0 && MockAdminRouting.Forwarded == 0, "Reward bypasses cheat execution and native admin forwarding");
        console.Run("dden", "bbj");
        Check(CustomFactory.Creates == 1 && console.Last == "jiahaoAlreadyClaimed", "Repeat command cannot create another outfit");
        int native = console.NativeCalls;
        console.Run("dden");
        Check(console.ManagerOpens == 1 && console.NativeCalls == native + 1 && !console.Cheated,
            "Plain dden must retain the original manager action");
        console.Run("dden", "other");
        console.Run("dden", "bbj", "extra");
        console.Run("dden-jiahao");
        Check(CustomFactory.Creates == 1 && console.ManagerOpens == 3 && console.NativeCalls == native + 4,
            "Other parameters, surplus arguments and the retired command must not claim");
        console.Run("DDEN", "BBJ");
        Check(console.Last == "jiahaoAlreadyClaimed", "Hidden command accepts case-insensitive input");
        console.NativeCalls = 0;
        console.Run("heal");
        Check(console.Cheated && console.NativeCalls == 1, "Ordinary cheat commands still invoke the unmodified cheat check");
        console.Run("dden", "bbj");
        Check(console.Cheated, "Reward must never clear an existing cheated flag");
        console.Cheated = false;

        var provider = new JiahaoCommands.SaveProvider();
        JiahaoCommands.Claim(body).Introduce();
        var payload = JObject.Parse(provider.Capture(body).ToString());
        var restored = new Body(); provider.Restore(restored, payload, 1, new CUCoreLib.Saving.SaveRestoreContext());
        PlayerCamera.main.body = restored; console.Run("dden", "bbj");
        Check(CustomFactory.Creates == 1 && JiahaoCommands.Claim(restored).Introduced, "Saved character retains both entitlement and first-wear flags");
        var newCharacter = new Body(); PlayerCamera.main.body = newCharacter; console.Run("dden", "bbj");
        Check(CustomFactory.Creates == 2, "A new character/save retains a separate entitlement");
        var failed = new Body(); PlayerCamera.main.body = failed; CustomFactory.Fail = true; console.Run("dden", "bbj");
        Check(!JiahaoCommands.Claim(failed).Claimed && console.Last == "jiahaoFailed", "Failed creation leaves the reward unclaimed");
        CustomFactory.Fail = false; failed.PickupThrows = true; console.Run("dden", "bbj");
        int made = CustomFactory.Creates; console.Run("dden", "bbj");
        Check(CustomFactory.Creates == made && JiahaoCommands.Claim(failed).Claimed, "Failed inventory pickup cannot duplicate an already spawned ground reward");
        var sleeping = new Body { conscious = false }; PlayerCamera.main.body = sleeping; console.Run("dden", "bbj");
        Check(CustomFactory.Creates == made && !JiahaoCommands.Claim(sleeping).Claimed, "A missing/unconscious player cannot claim");

        Mp.IsRunning = true; Mp.IsServer = false; MockAdminRouting.Active = true;
        var client = new Body(); PlayerCamera.main.body = client;
        Action<JToken> callback = null; JObject packet = null;
        Mp.Send = (data, reply) => { packet = data; callback = reply; return true; };
        console.Run("dden", "bbj");
        Check(callback != null && packet.Value<string>("operation") == "jiahao-claim" && packet["body"] == null && packet["player"] == null,
            "MP client sends only a self-claim request, with no client-chosen target");
        Check(CustomFactory.Creates == made && MockAdminRouting.Forwarded == 0 && !JiahaoCommands.Claim(client).Claimed,
            "Client does not spawn locally or forward the reward as an admin command");
        Mp.IsServer = true; var serverBody = new Body(); var replyPacket = JiahaoCommands.Grant(serverBody); Mp.IsServer = false;
        callback(replyPacket);
        Check(JiahaoCommands.Claim(client).Claimed && CustomFactory.Creates == made + 1 && !console.Cheated,
            "Only the host spawns; its authenticated reply updates the client save flag");
        var replaced = new Body(); PlayerCamera.main.body = replaced;
        callback(replyPacket);
        Check(!JiahaoCommands.Claim(replaced).Claimed, "A delayed reply must not apply to a replacement character");
        PlayerCamera.main.body = new Body(); console.Run("dden", "bbj");
        var current = PlayerCamera.main.body;
        NetworkAccess.Connection = new object(); callback(replyPacket);
        Check(!JiahaoCommands.Claim(current).Claimed, "An old-session reply must not alter a new session");
        console.Run("ordinary");
        Check(MockAdminRouting.Forwarded == 1, "Unrelated MP admin commands retain their native route");
        Mp.Send = (_, __) => false; console.Run("dden", "bbj");
        Check(console.Last == "unavailable" && !JiahaoCommands.Claim(current).Claimed, "Unsent client requests do not consume entitlement");
        Check(!JiahaoCommands.Grant(current).Value<bool>("ok"), "Direct client grant calls cannot create items");
        harmony.UnpatchSelf();
        Console.WriteLine("PASS " + _checks + " Jiahao real HarmonyX command / non-cheat / per-character save / MP authority checks");
    }
}

[HarmonyPatch(typeof(ConsoleScript), "TryExecuteCommand")]
internal static class MockAdminRouting
{
    internal static int Calls, Forwarded;
    internal static bool Active;
    [HarmonyPrefix]
    private static bool Prefix(string[] args, bool addToLog)
    { Calls++; if (Active && addToLog) { Forwarded++; return false; } return true; }
}
public sealed class ConsoleScript
{
    public static ConsoleScript instance;
    public bool Cheated; public int NativeCalls, Clears, ManagerOpens; public string Last;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void TryExecuteCommand(string[] args, bool addToLog = true)
    { NativeCalls++; if (args.Length > 0 && args[0] == "heal") Cheated = true; if (args.Length > 0 && args[0] == "dden") ManagerOpens++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Run(params string[] args) => TryExecuteCommand(args);
    private void AddCommandToLogAndClearInput() => Clears++;
    public void Alert(string text) => Last = text;
}
public sealed class Body : UnityEngine.Component
{
    public bool conscious = true, PickupThrows;
    public void AutoPickUpItem(Item item) { if (PickupThrows) throw new InvalidOperationException("full"); }
}
public sealed class Item : UnityEngine.Component { public string id; }
public sealed class PlayerCamera { public static PlayerCamera main; public Body body; }
internal static class CustomFactory { internal static int Creates; internal static bool Fail; }
namespace UnityEngine
{
    public class Object { public static void Destroy(Object value) { } }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject(); public Transform transform = new Transform();
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();
    }
    public class MonoBehaviour : Component { }
    public sealed class GameObject : Object
    {
        private readonly Dictionary<Type, object> _components = new Dictionary<Type, object>();
        public T GetComponent<T>() where T : class => _components.TryGetValue(typeof(T), out var value) ? value as T : null;
        public T AddComponent<T>() where T : Component, new()
        { var value = new T(); value.gameObject = this; _components[typeof(T)] = value; return value; }
    }
    public sealed class Transform { public Vector3 position; }
    public struct Vector3 { }
    public struct Quaternion { public static Quaternion identity => new Quaternion(); }
}
namespace CUCoreLib.Helpers
{
    public static class CustomInstantiate
    {
        public static UnityEngine.GameObject InstantiateReturn(string id, UnityEngine.Vector3 position, UnityEngine.Quaternion rotation, int amount)
        {
            CustomFactory.Creates++; if (CustomFactory.Fail) return null;
            return ResolvePrefab(id);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static UnityEngine.GameObject ResolvePrefab(string id) => GetOrCreateTemplate(id);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static UnityEngine.GameObject ResolveSavedResource(string id) => GetOrCreateTemplate(id);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static UnityEngine.GameObject GetOrCreateTemplate(string id)
        { var go = new UnityEngine.GameObject(); go.AddComponent<Item>().id = id; return go; }
    }
}
namespace CUCoreLib.Registries
{
    public static class ItemRegistry
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool TryGetCustomInfo(string id, out string result) { result = id; return id == Registration.JiahaoId; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool TryGetItemInfo(string id, out string result) { result = id; return id == Registration.JiahaoId; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool TryGetIcon(string id, out string result) { result = id; return id == Registration.JiahaoId; }
    }
    public static class ConsoleCommandRegistry
    {
        public static readonly Dictionary<string, Action<string[]>> Commands = new Dictionary<string, Action<string[]>>();
        public static void Register(string name, string description, Action<string[]> action) => Commands[name] = action;
    }
}
namespace CUCoreLib.Saving
{
    public sealed class SaveRestoreContext { }
    public interface IBodySaveProvider
    {
        int GetVersion(); JToken Capture(Body body);
        void Restore(Body body, JToken payload, int version, SaveRestoreContext context);
    }
}
namespace DDEN.Shared
{
    internal static class Mp
    {
        internal static bool IsRunning, IsServer;
        internal static Func<JObject,Action<JToken>,bool> Send;
        internal static bool RequestServer(string channel, JObject request, Action<JToken> reply) => Send?.Invoke(request,reply) == true;
    }
}
namespace DDEN.LoongNova
{
    internal static class NetworkAccess { internal static object Connection = new object(); }
    internal static class Registration { internal const string JiahaoId = "dden.loongnova.magic-beeper"; internal static string Text(string key) => key; }
    internal static class LoongNovaPlugin { internal static readonly Service Service = new Service(); internal static readonly Logger Log = new Logger(); }
    internal sealed class Service { internal bool Ready = true; }
    internal sealed class Logger { internal void Warn(string value) { } }
    internal static class WeaponService { internal const string Channel = "fixture"; }
    internal static class RecipeUnlocks { internal static bool IsPlayer(Body body) => body != null; }
}
