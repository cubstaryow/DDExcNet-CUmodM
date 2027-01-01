// SPDX-License-Identifier: MPL-2.0
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using CUCoreLib.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace WhiteDragon;

// FireInfo has no range or tracer field. Mark only our own shots, including nested calls.
internal sealed class DragonShot : FireInfo
{
    private const string Channel = Plugin.Id + ".beam";
    private const string Prefab = "Special/DroneCryoLine";
    internal Vector2? Endpoint;

    internal static void Register() => MultiplayerBridge.RegisterClientHandler(Channel, Draw);

    internal void Shoot()
    {
        TurretScript.Shoot(this);
        Sound.Play("laser", pos);
        if (Endpoint is Vector2 end && MultiplayerBridge.IsRunning && MultiplayerBridge.IsServer)
            MultiplayerBridge.Broadcast(Channel, new JArray(pos.x, pos.y, end.x, end.y), reliable: false);
    }

    // Clients replay only the host's visual, never another damage ray or durability charge.
    private static void Draw(JToken packet)
    {
        if (packet is not JArray data || data.Count != 4 || !WorldGeneration.world ||
            !MultiplayerBridge.IsClient || !PlayerCamera.main) return;
        var start = new Vector2((float)data[0], (float)data[1]);
        var end = new Vector2((float)data[2], (float)data[3]);
        if (!((end - start).sqrMagnitude <= 121f * 121f)) return;
        var line = Object.Instantiate(Resources.Load<GameObject>(Prefab));
        Object.Destroy(line, .05f);
        var renderer = line.GetComponent<LineRenderer>();
        renderer.SetPosition(0, start);
        renderer.SetPosition(1, end);
        Sound.Play("laser", start);
    }
}

[HarmonyPatch(typeof(TurretScript), nameof(TurretScript.Shoot))]
internal static class ShotPatch
{
    private static float Range(float original, FireInfo shot) => shot is DragonShot ? 120f : original;
    private static float Spread(float original, FireInfo shot) => shot is DragonShot ? 1f : original;
    private static string Tracer(string original, FireInfo shot) =>
        shot is DragonShot ? "Special/DroneCryoLine" : original;

    private static Vector2 Capture(Vector2 endpoint, FireInfo shot)
    {
        if (shot is DragonShot dragon) dragon.Endpoint = endpoint;
        return endpoint;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var direction = AccessTools.Field(typeof(FireInfo), nameof(FireInfo.dir));
        bool afterDirection = false, tracer = false, secondPoint = false;
        foreach (var code in instructions)
        {
            yield return code;
            // Vanilla uses 200 twice (raycast and unobstructed endpoint) and rolls
            // Random.Range(0.85, 1.15) once for both animal and structure damage.
            string helper = null;
            if (code.opcode == OpCodes.Ldc_R4 && code.operand is float value)
            {
                if (afterDirection && value == 200f) helper = nameof(Range);
                else if (value == .85f || value == 1.15f) helper = nameof(Spread);
            }
            else if (code.opcode == OpCodes.Ldstr && code.operand as string == "Special/TurretLine")
            {
                helper = nameof(Tracer);
                tracer = true;
            }
            // Read the endpoint before conversion to Vector3. Leave SetPosition intact for LoongNova.
            else if (secondPoint && code.opcode == OpCodes.Ldloc_0)
                helper = nameof(Capture);
            secondPoint = tracer && code.opcode == OpCodes.Ldc_I4_1;
            afterDirection = code.opcode == OpCodes.Ldfld && direction.Equals(code.operand);
            if (helper == null) continue;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShotPatch), helper));
        }
    }
}
