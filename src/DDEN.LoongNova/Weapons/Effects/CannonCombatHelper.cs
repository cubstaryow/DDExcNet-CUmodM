using System;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class CannonCombatHelper
    {
        private static bool _pvpLookupDone;
        private static FieldInfo _rulesField;
        private static FieldInfo _pvpField;
        private static FieldInfo _pvpMultField;

        private static void EnsurePvpLookup()
        {
            if (_pvpLookupDone) return;
            _pvpLookupDone = true;
            try
            {
                var mpType = Reflect.Type("Together.Multiplayer");
                _rulesField = mpType?.GetField("rules", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                var rulesType = _rulesField?.FieldType;
                _pvpField = rulesType?.GetField("PVP", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                _pvpMultField = rulesType?.GetField("PVPDamageMultiplier", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
        }

        internal static bool IsTogetherPvpEnabled()
        {
            if (!Mp.IsRunning) return true;
            EnsurePvpLookup();
            if (_rulesField == null || _pvpField == null) return true;
            try
            {
                object rules = _rulesField.GetValue(null);
                if (rules == null) return true;
                return _pvpField.GetValue(rules) is bool pvp ? pvp : true;
            }
            catch { return true; }
        }

        internal static float TogetherPvpDamageMultiplier()
        {
            if (!Mp.IsRunning) return 1f;
            EnsurePvpLookup();
            if (_rulesField == null || _pvpMultField == null) return 1f;
            try
            {
                object rules = _rulesField.GetValue(null);
                if (rules == null) return 1f;
                return _pvpMultField.GetValue(rules) is float mult && mult >= 0f ? mult : 1f;
            }
            catch { return 1f; }
        }

        internal static bool IsStaffEntity(BuildingEntity building)
        {
            if (building == null) return false;
            return building.animal
                || building.CompareTag("Scientist")
                || building.GetComponent<GuardScript>() != null
                || building.GetComponentInChildren<TraderScript>(true) != null;
        }

        internal static void TriggerScientistEscape(GameObject obj)
        {
            if (obj == null || EndLabScript.instance == null) return;
            if (obj.CompareTag("Scientist") || (obj.transform.parent != null && obj.transform.parent.CompareTag("Scientist")))
                EndLabScript.instance.BeginEscapeSequence();
        }

        internal static void MarkGuardHostile(BuildingEntity building)
        {
            if (building == null) return;
            var guard = building.GetComponent<GuardScript>() ?? building.GetComponentInParent<GuardScript>();
            if (guard != null) guard.hurtByPlayer = true;
        }

        internal static bool TryDamageBody(Body shooter, Body target, Limb hitLimb, Vector2 point, Vector2 dir,
            float baseDamage, bool isBlast)
        {
            if (target == null || !target.alive) return false;
            bool isPlayer = Mp.IsRunning && RevivalEffects.IsPlayer(target);
            bool pvp = IsTogetherPvpEnabled();
            if (!CannonCombatRules.CanDamageBody(target == shooter, Mp.IsRunning, isPlayer, pvp))
                return false;
            if (BlastShield.Protects(target, point, true, true))
                return false;

            float mult = isPlayer ? TogetherPvpDamageMultiplier() : 1f;
            if (mult <= 0f) return false;

            Limb limb = hitLimb ?? target.GetClosestLimb(point);
            if (limb == null) return false;
            float armor = Mathf.Max(0.1f, limb.GetArmorReduction());
            float dmg = Mathf.Max(0f, baseDamage) * mult;
            float skinLoss = Mathf.Min(100f, dmg * (isBlast ? 0.14f : 0.16f) / armor);
            float muscleLoss = Mathf.Min(100f, dmg * (isBlast ? 0.14f : 0.16f) / armor);
            float bleedGain = Mathf.Min(60f, dmg * (isBlast ? 0.055f : 0.06f) / armor);
            float painGain = Mathf.Min(100f, dmg * 0.12f / armor);

            limb.skinHealth -= skinLoss;
            limb.muscleHealth -= muscleLoss;
            limb.bleedAmount += bleedGain;
            limb.pain += painGain;
            if (isBlast && limb.shrapnel < 5) limb.shrapnel = Mathf.Min(5, limb.shrapnel + 2);
            if (limb.isVital || limb.isHead)
                target.internalBleeding += Mathf.Min(50f, dmg * 0.045f / armor);
            if (isBlast)
            {
                if (target.rb != null) target.rb.velocity += dir * (12f * mult);
                if (dmg >= 120f) target.Ragdoll();
            }
            else if (dmg >= 100f)
            {
                target.Ragdoll();
            }
            target.adrenaline = 100f;
            target.DoGoreSound();
            WorldGeneration.CreateDamageNumber(point, (int)Mathf.Round(dmg));
            if (Mp.IsRunning && Mp.IsServer) MedicalEffects.PushHealth(target);
            return true;
        }

        internal static void ApplyBioStaffBonus(Body shooter, Vector2 origin, Vector2 dir, ref Vector2 end, float creatureDamage)
        {
            float dist = Mathf.Max(0.5f, Vector2.Distance(origin, end) + 0.5f);
            var hits = Physics2D.RaycastAll(origin, dir, dist, LayerMask.GetMask("Ground", "Body", "Limb", "Descriptor"));
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var seen = new System.Collections.Generic.HashSet<BuildingEntity>();
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                TriggerScientistEscape(col.gameObject);
                var building = col.GetComponentInParent<BuildingEntity>() ?? col.GetComponent<BuildingEntity>();
                if (building != null && seen.Add(building) && !building.cantHit && !building.indestructible && !building.animal
                    && IsStaffEntity(building))
                {
                    building.health -= creatureDamage;
                    MarkGuardHostile(building);
                    WorldGeneration.CreateDamageNumber(hits[i].point, (int)creatureDamage);
                }
                if (!Mp.IsRunning)
                {
                    var hitLimb = col.GetComponent<Limb>();
                    var hitBody = hitLimb != null ? hitLimb.body : col.GetComponentInParent<Body>();
                    if (hitBody != null && hitBody != shooter)
                    {
                        TryDamageBody(shooter, hitBody, hitLimb, hits[i].point, dir, creatureDamage, false);
                        end = hits[i].point;
                        break;
                    }
                }
            }
        }
    }
}
