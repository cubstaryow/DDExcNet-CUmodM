using System;
using CUCoreLib.Helpers;
using CUCoreLib.Saving;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class JiahaoCharacter : MonoBehaviour
    {
        internal readonly JiahaoClaim Claim = new JiahaoClaim();
    }

    [HarmonyPatch(typeof(ConsoleScript), "TryExecuteCommand")]
    internal static class JiahaoCommands
    {
        internal const string CommandName = "dden";
        private static readonly System.Reflection.MethodInfo ClearInput = AccessTools.Method(typeof(ConsoleScript), "AddCommandToLogAndClearInput");
        internal static JiahaoClaim Claim(Body body)
            => (body.GetComponent<JiahaoCharacter>() ?? body.gameObject.AddComponent<JiahaoCharacter>()).Claim;

        // MP admin mode normally forwards unknown commands as host commands. This one is
        // always a self-service reward, before that routing, and never calls CheckForCheats.
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Run(ConsoleScript __instance, string[] args, ref bool addToLog)
        {
            // A hidden parameter of the manager command, never a registered/autofilled command.
            // Plain dden and all other arguments retain the manager's existing behavior.
            if (args == null || args.Length != 2 || !string.Equals(args[0], CommandName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(args[1], "bbj", StringComparison.OrdinalIgnoreCase)) return true;
            bool clear = addToLog;
            // HarmonyX may still run later prefixes after a false result. Native MP only
            // forwards interactive commands when addToLog is true; our own logging is below.
            addToLog = false;
            try { Execute(); }
            catch (Exception error)
            {
                LoongNovaPlugin.Log.Warn("Jiahao command: " + error.GetBaseException().Message);
                Show("jiahaoFailed");
            }
            finally { if (clear) ClearInput?.Invoke(__instance, null); }
            return false;
        }
        private static void Show(string key)
        {
            if (ConsoleScript.instance != null) ConsoleScript.instance.Alert(Registration.Text(key));
        }
        internal static void Execute()
        {
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (body == null || !body.conscious) { Show("jiahaoNeedsPlayer"); return; }
            if (!Mp.IsRunning || Mp.IsServer) { Report(Grant(body)); return; }
            if (!LoongNovaPlugin.Service.Ready) { Show("unavailable"); return; }
            var connection = NetworkAccess.Connection;
            bool sent = Mp.RequestServer(WeaponService.Channel, new JObject
            {
                ["operation"] = "jiahao-claim", ["request"] = System.Guid.NewGuid().ToString("N")
            }, reply =>
            {
                if (!ReferenceEquals(connection, NetworkAccess.Connection) || PlayerCamera.main == null || PlayerCamera.main.body != body) return;
                if (reply?["claimed"]?.Type == JTokenType.Boolean) Claim(body).Acknowledge(reply);
                Report(reply);
            });
            if (!sent) Show("unavailable");
        }
        internal static JObject Grant(Body body)
        {
            if (body == null || !body.conscious || Mp.IsRunning && !Mp.IsServer)
                return new JObject { ["ok"] = false, ["message"] = "jiahaoNeedsPlayer" };
            var state = Claim(body);
            Item granted = null;
            bool made = state.TryGrant(() =>
            {
                var go = CustomInstantiate.InstantiateReturn(Registration.JiahaoId, body.transform.position, Quaternion.identity, 1);
                granted = go != null ? go.GetComponent<Item>() : null;
                if (go != null && granted == null) UnityEngine.Object.Destroy(go);
                return granted != null;
            });
            // Claim is committed before pickup callbacks can re-enter. A full inventory leaves
            // the reward on the ground, rather than allowing repeated claims.
            if (made)
            {
                try { body.AutoPickUpItem(granted); }
                catch (Exception error) { LoongNovaPlugin.Log.Warn("Jiahao reward pickup: " + error.GetBaseException().Message); }
            }
            return new JObject { ["ok"] = made, ["claimed"] = state.Claimed, ["introduced"] = state.Introduced,
                ["message"] = made ? "jiahaoGranted" : state.Claimed ? "jiahaoAlreadyClaimed" : "jiahaoFailed" };
        }
        private static void Report(JToken reply)
        {
            string key = reply?.Value<string>("message");
            switch (key)
            {
                case "jiahaoGranted": case "jiahaoAlreadyClaimed": case "jiahaoNeedsPlayer": case "jiahaoFailed": Show(key); break;
                default: Show("jiahaoFailed"); break;
            }
        }
        internal sealed class SaveProvider : IBodySaveProvider
        {
            public int GetVersion() => 1;
            public JToken Capture(Body body) => body != null && RecipeUnlocks.IsPlayer(body) ? Claim(body).Capture() : null;
            public void Restore(Body body, JToken payload, int version, SaveRestoreContext context)
            { if (body != null && version == 1 && payload is JObject) Claim(body).Restore(payload); }
        }
    }
}
