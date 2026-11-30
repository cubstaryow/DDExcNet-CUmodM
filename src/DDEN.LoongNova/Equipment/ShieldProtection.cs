using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ShieldProtection
    {
        private sealed class ShotStop { internal Vector2 Point; internal float Distance; }
        private static readonly ConditionalWeakTable<FireInfo, ShotStop> Stops = new ConditionalWeakTable<FireInfo, ShotStop>();
        internal static void Install(Harmony harmony)
        {
            harmony.PatchAll(typeof(BlastShield));
            harmony.Patch(AccessTools.Method(typeof(TurretScript), "Shoot"),
                transpiler: new HarmonyMethod(typeof(ShieldProtection), nameof(Shots)));
            harmony.Patch(AccessTools.Method(typeof(WorldGeneration), "CreateExplosion"),
                transpiler: new HarmonyMethod(typeof(ShieldProtection), nameof(Explosion)));
            // MP replays damage separately from native raycasts. Filter before its dismemberment/health loops.
            var combat = Reflect.Type("Together.TurretScript_Shoot_MultiplayerPatch");
            if (combat == null) return;
            Patch(harmony, combat, "ApplyShootDamages", nameof(MpShots));
            ShieldFeedback.Attach(harmony, AccessTools.Method(combat, "ApplyShootDamages"), "GunSource");
            var traps = Reflect.Type("Together.TrapClaim");
            // Preserve the native hit mask / client claim even if the actual damage is intercepted.
            ShieldFeedback.Attach(harmony, AccessTools.Method(traps, "ApplyBoomLocal"), "BodyBlast");
            Patch(harmony, traps, "ApplyBoomLimb", nameof(MpBlastLimb));
            ShieldFeedback.Attach(harmony, AccessTools.Method(traps, "ApplyBoomLimb"), "BodyBlast");
            Patch(harmony, Reflect.Type("Together.Body_Attack_MultiplayerPatch"), "DoPVPMeleeDamage", nameof(MpMelee));
            ShieldFeedback.Attach(harmony, AccessTools.Method(Reflect.Type("Together.Body_Attack_MultiplayerPatch"), "DoPVPMeleeDamage"), "MeleeSource");
        }
        private static void Patch(Harmony harmony, Type type, string name, string prefix)
        {
            var method = type == null ? null : AccessTools.Method(type, name);
            if (method == null) throw new MissingMethodException(type?.FullName, name);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(ShieldProtection), prefix));
        }
        private static Body Owner(Collider2D collider)
        {
            if (!collider) return null;
            var limb = collider.GetComponent<Limb>();
            return limb ? limb.body : collider.GetComponent<Body>();
        }
        internal static RaycastHit2D[] FilterShots(RaycastHit2D[] hits, FireInfo info)
        {
            Stops.Remove(info);
            if (info.ignoreBody) return hits;
            float stop = float.PositiveInfinity;
            Vector2 point = info.pos;
            Body blocked = null;
            foreach (var hit in hits)
            {
                if (!hit.collider || hit.transform == info.ignoreTrans) continue;
                if (hit.collider.gameObject.layer == 6) break;
                var body = Owner(hit.collider);
                if (hit.distance < stop && BlastShield.Protects(body, info.pos, true, false))
                { stop = hit.distance; point = hit.point; blocked = body; }
            }
            if (float.IsPositiveInfinity(stop)) return hits;
            Stops.Add(info, new ShotStop { Point = point, Distance = stop });
            // MP must still see the struck body to produce its ordinary authoritative damage claim.
            // The common victim-write guard suppresses damage; no synthetic client hit packet.
            if (Mp.IsRunning) return hits.Where(hit => hit.distance <= stop).ToArray();
            BlastShield.Blocks(blocked, info.pos);
            // Stop penetration, rather than allowing the bullet to pass through the protected holder.
            return hits.Where(hit => hit.distance < stop).ToArray();
        }
        internal static Collider2D[] FilterBlast(Collider2D[] hits, ExplosionParams param)
        {
            if (!hits.Any(hit => BlastShield.Protects(Owner(hit), param.position, true, false))) return hits;
            bool spend = Damaging(param);
            return hits.Where(hit => !BlastShield.Protects(Owner(hit), param.position, true, spend)).ToArray();
        }
        private static bool Damaging(ExplosionParams p) => p.muscleDamage.max > 0
            || p.skinDamageChance > 0 && p.skinDamage.max > 0 || p.bleedChance > 0 && p.bleedAmount.max > 0
            || p.boneBreakChance > 0 || p.dislocationChance > 0 || p.disfigureChance > 0 || p.dismemberChance > 0 || p.shrapnelChance > 0;
        private static IEnumerable<CodeInstruction> Shots(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var code in Inject(instructions, "RaycastAll", nameof(FilterShots)))
            {
                ProtectHearing(code);
                if (code.operand is MethodInfo method && method.DeclaringType == typeof(LineRenderer) && method.Name == "SetPosition")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShieldProtection), nameof(ClipTracer)));
                }
                yield return code;
            }
        }
        private static Vector3 ClipTracer(Vector3 endpoint, FireInfo info)
            => Stops.TryGetValue(info, out var stop) && Vector2.Distance(endpoint, info.pos) > stop.Distance
                ? (Vector3)stop.Point : endpoint;
        private static IEnumerable<CodeInstruction> Explosion(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var code in Inject(instructions, "OverlapCircleAll", nameof(FilterBlast)))
            { ProtectHearing(code); yield return code; }
        }
        private static void ProtectHearing(CodeInstruction code)
        {
            if (code.operand is MethodInfo method && method.DeclaringType == typeof(Vector2) && method.Name == "Distance")
                code.operand = AccessTools.Method(typeof(ShieldProtection), nameof(ProtectedDistance));
        }
        private static float ProtectedDistance(Vector2 origin, Vector2 target)
        {
            var body = PlayerCamera.main ? PlayerCamera.main.body : null;
            return body && Vector2.Distance(target, body.transform.position) < 0.01f && BlastShield.Protects(body, origin, false, false)
                ? float.PositiveInfinity : Vector2.Distance(origin, target);
        }
        private static IEnumerable<CodeInstruction> Inject(IEnumerable<CodeInstruction> instructions, string query, string filter)
        {
            int found = 0;
            foreach (var code in instructions)
            {
                yield return code;
                if (code.operand is MethodInfo method && method.DeclaringType == typeof(Physics2D) && method.Name == query)
                {
                    found++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShieldProtection), filter));
                }
            }
            if (found != 1) throw new InvalidOperationException("Shield hit-query compatibility: " + query);
        }
        private static void MpShots(object gst, ref IEnumerable<Limb> hitLimbs)
        {
            var source = gst as Component;
            if (!source || hitLimbs == null) return;
            Vector2 origin = source.transform.position;
            if (!hitLimbs.Any(limb => limb && BlastShield.Blocks(limb.body, origin))) return;
            hitLimbs = hitLimbs.Where(limb => !limb || !BlastShield.Blocks(limb.body, origin)).ToArray();
        }
        private static bool MpBlastLimb(Limb limb, ExplosionParams param)
            => !limb || !BlastShield.Protects(limb.body, param.position, true, Damaging(param));
        private static bool MpMelee(Body attacker, Limb target, ref Vector2 knockback, ref float __result)
        {
            if (!attacker || !target || !BlastShield.Blocks(target.body, attacker.transform.position)) return true;
            knockback = Vector2.zero; __result = 0; return false;
        }
    }
}
