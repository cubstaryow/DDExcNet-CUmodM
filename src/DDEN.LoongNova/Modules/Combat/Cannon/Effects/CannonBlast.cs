using System;
using System.Collections.Generic;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class CannonBlast
    {
        internal static bool LastDetonated { get; private set; }

        internal static Vector2 Fire(Body owner, Vector2 origin, Vector2 direction, CannonRound profile)
        {
            if (Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady)) throw new InvalidOperationException("Blast requires authority");
            LastDetonated = false;
            var hits = Physics2D.RaycastAll(origin, direction, 200, LayerMask.GetMask("Ground", "Body", "Limb", "Descriptor"));
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider == null) continue;
                if (Utils.GetBody(hit.collider.gameObject, out var hitBody) && hitBody == owner) continue;
                var building = hit.collider.GetComponentInParent<BuildingEntity>() ?? hit.collider.GetComponent<BuildingEntity>();
                if (hit.collider.gameObject.layer != 6 && hitBody == null && (building == null || building.cantHit)) continue;
                LastDetonated = true;
                Explode(owner, hit.point, profile, building, hitBody);
                return hit.point;
            }
            // A miss has no impact point: no airburst at an arbitrary maximum distance.
            return origin + direction * 200;
        }

        private static void Explode(Body owner, Vector2 point, CannonRound profile, BuildingEntity directBuilding, Body directBody)
        {
            float coreRadius = profile.BlastRadius * CannonCombatRules.ExplosiveCoreFraction;
            var seen = new HashSet<BuildingEntity>();
            var seenBodies = new HashSet<Body>();
            foreach (var collider in Physics2D.OverlapCircleAll(point, profile.BlastRadius))
            {
                if (collider == null) continue;
                if (Utils.GetBody(collider.gameObject, out var body) && body != null && seenBodies.Add(body))
                {
                    float bodyDist = Vector2.Distance(point, body.transform.position);
                    float bodyFalloff = CannonCombatRules.ExplosiveFalloff(bodyDist, profile.BlastRadius);
                    bool occluded = bodyDist > coreRadius && CannonCombatHelper.IsBlastOccluded(point, body.transform.position, body.transform);
                    float bonus = body == directBody ? CannonCombatRules.DirectHitBonus : 0f;
                    CannonCombatHelper.ApplyDynamiteBlastToBody(owner, body, point, bodyFalloff, occluded, bonus);
                    continue;
                }
                var building = collider.GetComponentInParent<BuildingEntity>() ?? collider.GetComponent<BuildingEntity>();
                if (building != null && seen.Add(building) && CannonCombatHelper.CanDamageBuilding(building))
                {
                    float dist = Vector2.Distance(point, building.transform.position);
                    float falloff = CannonCombatRules.ExplosiveFalloff(dist, profile.BlastRadius);
                    bool occluded = dist > coreRadius && CannonCombatHelper.IsBlastOccluded(point, building.transform.position, building.transform);
                    float baseDmg = CannonCombatHelper.IsStaffEntity(building) ? profile.Creature : profile.Structure;
                    float damage = baseDmg * falloff * CannonCombatRules.BlastOcclusionMultiplier(occluded)
                        + (building == directBuilding ? CannonCombatRules.DirectHitBonus : 0f);
                    CannonCombatHelper.ApplyBuildingDamage(building, damage, building.transform.position);
                    CannonCombatHelper.ApplyBlastImpulse(collider, point, profile.BlastRadius, falloff);
                    continue;
                }
                if (building == null)
                {
                    float itemDist = Vector2.Distance(point, collider.transform.position);
                    float itemFalloff = CannonCombatRules.ExplosiveFalloff(itemDist, profile.BlastRadius);
                    CannonCombatHelper.ApplyBlastImpulse(collider, point, profile.BlastRadius, itemFalloff);
                }
            }
            // Scheme-1 health-based terrain demolition (batched through UtilityNativeSync).
            CannonBlastTerrain.Enqueue(point, profile.BlastRadius, profile.Structure);
        }

        internal static ExplosionParams Parameters(Vector2 point, float radius) => new ExplosionParams
        {
            position = point, range = radius, structuralDamage = 0, velocity = 0,
            muscleDamage = new RangeF(0, 0), skinDamage = new RangeF(0, 0), skinDamageChance = 0,
            boneBreakChance = 0, dislocationChance = 0, disfigureChance = 0,
            bleedChance = 0, bleedAmount = new RangeF(0, 0), shrapnelChance = 0, dismemberChance = 0
        };
    }
}
