using System;
using System.Collections.Generic;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class DroneSentryModule : IDroneCombatModule
    {
        public bool IsEnabled => true;
        private float _cooldown;
        private BuildingEntity _pursuitTarget;
        private readonly Dictionary<int, float> _unreachableUntil = new Dictionary<int, float>();
        private readonly List<int> _expiredKeys = new List<int>();
        private static int _groundMask;
        private static int _scanMask;

        private static int GroundMask => _groundMask != 0 ? _groundMask : (_groundMask = LayerMask.GetMask("Ground"));
        private static int ScanMask => _scanMask != 0 ? _scanMask : (_scanMask = ~GroundMask);

        public BuildingEntity CurrentTarget => _pursuitTarget;

        public void ClearTarget()
        {
            _pursuitTarget = null;
        }

        public void MarkTargetUnreachable(BuildingEntity target, float now, float seconds = 1.5f)
        {
            if (target == null) return;
            _unreachableUntil[target.GetInstanceID()] = now + Math.Max(0.2f, seconds);
            if (_pursuitTarget == target)
                _pursuitTarget = null;
        }

        public bool UpdateTargeting(Body owner, Vector2 dronePos, float now)
        {
            if (owner == null)
            {
                _pursuitTarget = null;
                return false;
            }

            PruneUnreachable(now);
            Vector2 ownerCenter = owner.transform.position;
            Vector2 ownerSightPos = GetOwnerSightPos(owner);

            bool currentValid = IsValidEnemy(_pursuitTarget)
                && !IsUnreachable(_pursuitTarget, now)
                && DroneSentryRules.CanContinuePursuit(Vector2.Distance(ownerCenter, GetEntityCenter(_pursuitTarget)));
            if (!currentValid)
                _pursuitTarget = null;

            Collider2D[] hits = Physics2D.OverlapCircleAll(ownerCenter, DroneCatalog.SentryScanRadius + 2f, ScanMask);
            BuildingEntity bestFireTarget = null;
            float bestFireDist = float.MaxValue;
            BuildingEntity bestPursuitTarget = null;
            float bestPursuitDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var be = col.GetComponentInParent<BuildingEntity>();
                if (!IsValidEnemy(be) || IsUnreachable(be, now))
                    continue;

                Vector2 pos = GetEntityCenter(be, col);
                float ownerDist = Vector2.Distance(ownerCenter, pos);
                if (!DroneSentryRules.CanScan(ownerDist))
                    continue;

                float droneDist = Vector2.Distance(dronePos, pos);
                bool droneClear = HasClearShot(dronePos, pos, be);
                if (DroneSentryRules.IsInRange(ownerDist, droneDist) && droneClear)
                {
                    if (droneDist < bestFireDist)
                    {
                        bestFireDist = droneDist;
                        bestFireTarget = be;
                    }
                    continue;
                }

                bool ownerClear = HasClearShot(ownerSightPos, pos, be);
                if (DroneSentryRules.CanTriggerPursuit(ownerDist, droneDist, ownerClear || droneClear))
                {
                    if (ownerDist < bestPursuitDist)
                    {
                        bestPursuitDist = ownerDist;
                        bestPursuitTarget = be;
                    }
                }
            }

            if (bestFireTarget != null)
            {
                if (_pursuitTarget != null && _pursuitTarget != bestFireTarget)
                {
                    Vector2 curPos = GetEntityCenter(_pursuitTarget);
                    float curOwnerDist = Vector2.Distance(ownerCenter, curPos);
                    float curDroneDist = Vector2.Distance(dronePos, curPos);
                    if (!(DroneSentryRules.IsInRange(curOwnerDist, curDroneDist)
                          && HasClearShot(dronePos, curPos, _pursuitTarget)
                          && curDroneDist <= bestFireDist + 0.5f))
                    {
                        _pursuitTarget = bestFireTarget;
                    }
                }
                else
                {
                    _pursuitTarget = bestFireTarget;
                }
            }
            else if (_pursuitTarget == null && bestPursuitTarget != null)
            {
                _pursuitTarget = bestPursuitTarget;
            }

            return _pursuitTarget != null;
        }

        public bool TryGetPursuitGoal(Body owner, Vector2 dronePos, out Vector2 goalPos)
        {
            goalPos = Vector2.zero;
            if (owner == null || !IsValidEnemy(_pursuitTarget))
            {
                _pursuitTarget = null;
                return false;
            }

            Vector2 ownerCenter = owner.transform.position;
            Vector2 targetPos = GetEntityCenter(_pursuitTarget);
            float ownerDist = Vector2.Distance(ownerCenter, targetPos);
            if (!DroneSentryRules.CanContinuePursuit(ownerDist))
            {
                _pursuitTarget = null;
                return false;
            }

            float droneDist = Vector2.Distance(dronePos, targetPos);
            if (droneDist <= DroneCatalog.SentryRadius && HasClearShot(dronePos, targetPos, _pursuitTarget))
            {
                goalPos = dronePos;
                return true;
            }

            Vector2 away = dronePos - targetPos;
            Vector2 dir = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
            Vector2 standoff = targetPos + dir * DroneCatalog.SentryEngageDistance;
            int groundMask = GroundMask;
            if (Physics2D.OverlapCircle(standoff, 0.35f, groundMask) == null)
                goalPos = standoff;
            else
                goalPos = targetPos;
            return true;
        }

        public void Tick(DroneModuleContext context)
        {
            if (context == null || context.Owner == null || context.Mode != DroneMode.Sentry || !context.HasPower)
                return;

            _cooldown = Math.Max(0f, _cooldown - Math.Max(0f, context.DeltaTime));
            if (_cooldown > 0f) return;

            BuildingEntity target = null;
            Vector2 targetPos = Vector2.zero;

            if (IsValidEnemy(_pursuitTarget))
            {
                Vector2 pPos = GetEntityCenter(_pursuitTarget);
                float ownerDist = Vector2.Distance(context.Owner.transform.position, pPos);
                float droneDist = Vector2.Distance(context.DronePosition, pPos);
                if (DroneSentryRules.IsInRange(ownerDist, droneDist) && HasClearShot(context.DronePosition, pPos, _pursuitTarget))
                {
                    target = _pursuitTarget;
                    targetPos = pPos;
                }
            }

            if (target == null && !TryFindTarget(context.Owner, context.DronePosition, out target, out targetPos))
                return;

            Vector2 dir = (targetPos - context.DronePosition).normalized;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;

            float healthBefore = target.health;
            TurretScript.Shoot(new FireInfo
            {
                pos = context.DronePosition,
                dir = dir,
                structureDamage = 10f,
                animalDamage = DroneCatalog.SentryDamage,
                doTinnitus = false,
                ignoreBody = true,
                playerDamageMultiplier = 0f
            });

            if (target != null && target.health >= healthBefore - 0.01f)
            {
                target.health -= DroneCatalog.SentryDamage;
                target.gameObject.SendMessage("AnimalHit", DroneCatalog.SentryDamage, SendMessageOptions.DontRequireReceiver);
                Sound.Play("gore" + UnityEngine.Random.Range(1, 6), targetPos);
                WorldGeneration.CreateDamageNumber(targetPos, (int)DroneCatalog.SentryDamage);
            }

            PulseVisual.ShowDroneShot(context.DronePosition, targetPos);
            if (Mp.IsRunning && Mp.IsServer)
            {
                Mp.Broadcast(WeaponService.VisualChannel, new JObject
                {
                    ["droneShot"] = true,
                    ["x0"] = Math.Round(context.DronePosition.x, 3),
                    ["y0"] = Math.Round(context.DronePosition.y, 3),
                    ["x1"] = Math.Round(targetPos.x, 3),
                    ["y1"] = Math.Round(targetPos.y, 3)
                });
            }

            _cooldown = DroneCatalog.SentryCooldownSeconds;
        }

        private void PruneUnreachable(float now)
        {
            if (_unreachableUntil.Count == 0) return;
            _expiredKeys.Clear();
            foreach (var kv in _unreachableUntil)
            {
                if (now >= kv.Value)
                    _expiredKeys.Add(kv.Key);
            }
            for (int i = 0; i < _expiredKeys.Count; i++)
                _unreachableUntil.Remove(_expiredKeys[i]);
        }

        private bool IsUnreachable(BuildingEntity be, float now)
        {
            if (be == null) return true;
            return _unreachableUntil.TryGetValue(be.GetInstanceID(), out float until) && now < until;
        }

        private static bool IsValidEnemy(BuildingEntity be)
        {
            if (be == null || be.cantHit || be.health <= 0f || !be.gameObject.activeInHierarchy)
                return false;
            if (be.CompareTag("Scientist") || be.GetComponentInChildren<TraderScript>(true) != null)
                return false;
            return be.animal
                || be.GetComponentInChildren<CrystalEnemy>(true) != null
                || be.GetComponent<ElderThornbackBehaviour>() != null
                || be.GetComponentInChildren<LaserDroneScript>(true) != null;
        }

        private static Vector2 GetEntityCenter(BuildingEntity be, Collider2D fallback = null)
        {
            if (be != null && be.TryGetComponent<Collider2D>(out var rootCol))
                return (Vector2)rootCol.bounds.center;
            if (fallback != null)
                return (Vector2)fallback.bounds.center;
            return be != null ? (Vector2)be.transform.position : Vector2.zero;
        }

        private static Vector2 GetOwnerSightPos(Body owner)
        {
            var head = owner.LimbByName("Head");
            if (head != null && !head.dismembered)
                return (Vector2)head.transform.position;
            return (Vector2)owner.transform.position + Vector2.up * 1.2f;
        }

        private static bool TryFindTarget(Body owner, Vector2 dronePos, out BuildingEntity target, out Vector2 targetPos)
        {
            target = null;
            targetPos = Vector2.zero;
            Vector2 center = owner.transform.position;
            Collider2D[] hits = Physics2D.OverlapCircleAll(center, DroneCatalog.SentryRadius + 2f, ScanMask);

            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var be = col.GetComponentInParent<BuildingEntity>();
                if (!IsValidEnemy(be))
                    continue;

                Vector2 pos = GetEntityCenter(be, col);
                float ownerDist = Vector2.Distance(center, pos);
                float droneDist = Vector2.Distance(dronePos, pos);
                if (!DroneSentryRules.IsInRange(ownerDist, droneDist))
                    continue;

                if (!HasClearShot(dronePos, pos, be))
                    continue;

                if (droneDist < bestDist)
                {
                    bestDist = droneDist;
                    target = be;
                    targetPos = pos;
                    found = true;
                }
            }

            return found;
        }

        private static bool HasClearShot(Vector2 from, Vector2 to, BuildingEntity target)
        {
            int groundMask = GroundMask;
            RaycastHit2D[] hits = Physics2D.LinecastAll(from, to, groundMask);
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null || col.isTrigger) continue;
                if (col.transform == target.transform
                    || col.transform.IsChildOf(target.transform)
                    || col.GetComponentInParent<BuildingEntity>() == target)
                    continue;
                if (col.GetComponentInParent<Body>() != null)
                    continue;
                return false;
            }
            return true;
        }
    }
}
