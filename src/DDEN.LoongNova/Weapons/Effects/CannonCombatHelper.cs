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
        private static bool _setHealthLookupDone;
        private static MethodInfo _mpSetHealth;
        private static int _groundMask;

        private static int GroundMask => _groundMask != 0 ? _groundMask : (_groundMask = LayerMask.GetMask("Ground"));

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

        private static void EnsureSetHealthLookup()
        {
            if (_setHealthLookupDone) return;
            _setHealthLookupDone = true;
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    var asm = assemblies[i];
                    var name = asm.GetName().Name;
                    if (name != "Together" && name != "CasualtiesMP") continue;
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch { continue; }
                    for (int t = 0; t < types.Length; t++)
                    {
                        var methods = types[t].GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        for (int m = 0; m < methods.Length; m++)
                        {
                            var method = methods[m];
                            if (method.Name != "SetHealth") continue;
                            var ps = method.GetParameters();
                            if (ps.Length == 3 && ps[0].ParameterType == typeof(BuildingEntity)
                                && ps[1].ParameterType == typeof(float) && ps[2].ParameterType == typeof(bool))
                            {
                                _mpSetHealth = method;
                                return;
                            }
                        }
                    }
                }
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

        /// <summary>
        /// Guards and certain staff NPCs set BuildingEntity.indestructible = true only so CheckDamage()
        /// does not destroy their GameObject; their scripts still read health to trigger death/escape.
        /// </summary>
        internal static bool CanDamageBuilding(BuildingEntity building)
        {
            if (building == null || building.cantHit || building.health <= 0f) return false;
            return !building.indestructible || building.animal || IsStaffEntity(building);
        }

        internal static bool ApplyBuildingDamage(BuildingEntity building, float damage, Vector2 hitPoint, bool playGore = true)
        {
            if (!CanDamageBuilding(building) || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage))
                return false;

            float nextHealth = building.health - damage;
            if (Mp.IsRunning && Mp.IsServer)
            {
                EnsureSetHealthLookup();
                if (_mpSetHealth != null)
                {
                    try { _mpSetHealth.Invoke(null, new object[] { building, nextHealth, true }); }
                    catch { building.health = nextHealth; }
                }
                else
                {
                    building.health = nextHealth;
                }
            }
            else
            {
                building.health = nextHealth;
            }

            bool living = building.animal || IsStaffEntity(building);
            if (living)
            {
                building.gameObject.SendMessage("AnimalHit", damage, SendMessageOptions.DontRequireReceiver);
                if (playGore) Sound.Play("gore" + UnityEngine.Random.Range(1, 6), hitPoint);
            }
            MarkGuardHostile(building);
            TriggerScientistEscape(building.gameObject);
            WorldGeneration.CreateDamageNumber(hitPoint, Mathf.Max(1, Mathf.RoundToInt(damage)));
            return true;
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

        internal static bool IsBlastOccluded(Vector2 origin, Vector2 targetPos, Transform targetRoot)
        {
            var hits = Physics2D.LinecastAll(origin, targetPos, GroundMask);
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null || col.isTrigger) continue;
                if (targetRoot != null && (col.transform == targetRoot || col.transform.IsChildOf(targetRoot)))
                    continue;
                if (col.GetComponentInParent<Body>() != null) continue;
                return true;
            }
            return false;
        }

        internal static void ApplyBlastImpulse(Collider2D collider, Vector2 origin, float radius, float falloff)
        {
            if (collider == null || radius <= 0f || falloff <= 0f) return;
            var rb = collider.attachedRigidbody;
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic || rb.isKinematic) return;
            Vector2 delta = rb.position - origin;
            Vector2 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.up;
            rb.AddForce(dir * (28f * falloff), ForceMode2D.Impulse);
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

        /// <summary>
        /// Vanilla Dynamite limb-damage model (ExplosionParams defaults) with cover attenuation,
        /// Together PvP gating, and Option B controllable self-blast risk.
        /// </summary>
        internal static bool ApplyDynamiteBlastToBody(Body shooter, Body target, Vector2 origin,
            float falloff, bool occluded, float directBonus = 0f)
        {
            if (target == null || !target.alive) return false;
            bool sameAsShooter = target == shooter;
            bool isPlayer = Mp.IsRunning && RevivalEffects.IsPlayer(target);
            if (!CannonCombatRules.CanDamageBody(sameAsShooter, Mp.IsRunning, isPlayer, IsTogetherPvpEnabled(), allowSelfDamage: true))
                return false;
            if (BlastShield.Protects(target, origin, true, true))
                return false;

            float pvpMult = (!sameAsShooter && isPlayer) ? TogetherPvpDamageMultiplier() : 1f;
            float selfScale = sameAsShooter ? CannonCombatRules.SelfBlastScale : 1f;
            float coverScale = CannonCombatRules.BlastOcclusionMultiplier(occluded);
            float scale = Mathf.Clamp(falloff * coverScale * pvpMult * selfScale, 0f, 2f);
            if (scale <= 0f) return false;

            float totalDamage = 0f;
            if (target.limbs != null)
            {
                for (int i = 0; i < target.limbs.Length; i++)
                {
                    var limb = target.limbs[i];
                    if (limb == null) continue;
                    float armor = Mathf.Max(0.1f, limb.GetArmorReduction());
                    float muscle = UnityEngine.Random.Range(0f, 60f) * scale / armor;
                    limb.muscleHealth -= muscle;
                    totalDamage += muscle;
                    if (UnityEngine.Random.value < 0.2f * (occluded ? 0.35f : 1f))
                    {
                        float skin = UnityEngine.Random.Range(0f, 75f) * scale / armor;
                        limb.skinHealth -= skin;
                        totalDamage += skin;
                    }
                    if (UnityEngine.Random.value < 0.15f * scale)
                        limb.bleedAmount += UnityEngine.Random.Range(4f, 30f) * scale / armor;
                    if (!occluded && !limb.hasShrapnel && UnityEngine.Random.value < 0.4f * scale)
                        limb.shrapnel = Mathf.Clamp(Mathf.RoundToInt(5f * scale), 1, 5);
                    if (!occluded)
                        limb.DamageWearables(0.4f * scale);
                    if (limb.isVital && UnityEngine.Random.value < 0.5f)
                        target.internalBleeding += UnityEngine.Random.Range(0f, 60f) * 0.4f * scale / armor;
                    if (UnityEngine.Random.value < 0.06f * scale / armor)
                        limb.BreakBone();
                    if (UnityEngine.Random.value < 0.135f * scale / armor)
                        limb.Dislocate();
                    if (limb.isHead && !occluded)
                    {
                        if (scale >= 0.4f)
                            target.consciousness = sameAsShooter ? Mathf.Min(target.consciousness, 35f) : 0f;
                        if (UnityEngine.Random.value < 0.7f / armor)
                        {
                            float brainLoss = UnityEngine.Random.Range(0f, 60f) * 0.5f * scale / armor;
                            target.brainHealth = sameAsShooter ? Mathf.Max(35f, target.brainHealth - brainLoss) : target.brainHealth - brainLoss;
                        }
                        if (!sameAsShooter && UnityEngine.Random.value < 0.34f * scale / armor)
                            target.Disfigure();
                    }
                }
            }

            if (directBonus > 0f)
            {
                var closest = target.GetClosestLimb(origin);
                if (closest != null)
                {
                    float armor = Mathf.Max(0.1f, closest.GetArmorReduction());
                    float bonus = directBonus * 0.08f * pvpMult * selfScale / armor;
                    closest.skinHealth -= bonus;
                    closest.muscleHealth -= bonus;
                    closest.bleedAmount += bonus * 0.4f;
                    totalDamage += bonus * 2f;
                }
            }

            Vector2 delta = (Vector2)target.transform.position - origin;
            Vector2 pushDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.up;
            Vector2 impulse = pushDir * (60f * falloff * coverScale * (sameAsShooter ? 0.5f : 1f));
            if (target.rb != null) target.rb.velocity += impulse;
            target.lastTimeStepVelocity = impulse;
            target.shock = Mathf.Max(target.shock, 100f * Mathf.Min(1f, scale));
            target.adrenaline = 100f;
            target.Ragdoll();
            target.DoGoreSound();
            WorldGeneration.CreateDamageNumber(target.transform.position, Mathf.Max(1, Mathf.RoundToInt(totalDamage)));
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
                if (building != null && seen.Add(building))
                {
                    MarkGuardHostile(building);
                    // Non-animal staff (and indestructible Guards that TurretScript ignores if non-animal) take Bio damage here.
                    if (!building.animal && IsStaffEntity(building) && CanDamageBuilding(building))
                        ApplyBuildingDamage(building, creatureDamage, hits[i].point);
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
