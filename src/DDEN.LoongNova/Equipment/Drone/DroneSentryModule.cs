using System;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class DroneSentryModule : IDroneCombatModule
    {
        public bool IsEnabled => true;
        private float _cooldown;

        public void Tick(DroneModuleContext context)
        {
            if (context == null || context.Owner == null || context.Mode != DroneMode.Sentry || !context.HasPower)
                return;

            _cooldown = Math.Max(0f, _cooldown - Math.Max(0f, context.DeltaTime));
            if (_cooldown > 0f) return;

            if (!TryFindTarget(context.Owner, context.DronePosition, out BuildingEntity target, out Vector2 targetPos))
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

        private static bool TryFindTarget(Body owner, Vector2 dronePos, out BuildingEntity target, out Vector2 targetPos)
        {
            target = null;
            targetPos = Vector2.zero;
            Vector2 center = owner.transform.position;
            Collider2D[] hits = Physics2D.OverlapCircleAll(center, DroneCatalog.SentryRadius + 2f, ~0);

            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var be = col.GetComponentInParent<BuildingEntity>();
                if (be == null || be.cantHit || be.health <= 0f || !be.gameObject.activeInHierarchy)
                    continue;
                if (be.CompareTag("Scientist") || be.GetComponentInChildren<TraderScript>(true) != null)
                    continue;
                if (!be.animal
                    && be.GetComponentInChildren<CrystalEnemy>(true) == null
                    && be.GetComponent<ElderThornbackBehaviour>() == null
                    && be.GetComponentInChildren<LaserDroneScript>(true) == null)
                    continue;

                Vector2 pos = be.TryGetComponent<Collider2D>(out var rootCol)
                    ? (Vector2)rootCol.bounds.center
                    : (Vector2)col.bounds.center;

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
            int groundMask = LayerMask.GetMask("Ground");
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
