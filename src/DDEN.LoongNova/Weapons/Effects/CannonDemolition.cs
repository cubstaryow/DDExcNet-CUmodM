using System;
using System.Collections.Generic;
using CUCoreLib.Helpers;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class CannonDemolition
    {
        private sealed class DemolitionJob
        {
            internal readonly List<DemolitionCell> Destroyed;
            internal readonly List<DemolitionDrop> Drops;
            internal readonly List<DemolitionResidual> Residuals;
            internal int Cursor;
            internal DemolitionJob(List<DemolitionCell> destroyed, List<DemolitionDrop> drops, List<DemolitionResidual> residuals)
            {
                Destroyed = destroyed; Drops = drops; Residuals = residuals;
            }
        }

        private static WorldGeneration _world;
        private static ushort[,] _blocks;
        private static object _connection;
        private static readonly Queue<DemolitionJob> Jobs = new Queue<DemolitionJob>();

        private static void Context()
        {
            var world = WorldGeneration.world;
            var blocks = Reflect.GetInstance(world, "worldBlocks") as ushort[,];
            if (_world == world && ReferenceEquals(_blocks, blocks) && ReferenceEquals(_connection, NetworkAccess.Connection)) return;
            Clear(); _world = world; _blocks = blocks; _connection = NetworkAccess.Connection;
        }

        internal static void Fire(DragonGun gun, Body body, Vector2 origin, Vector2 aim, CannonRound profile,
            float damageMultiplier, out JArray segments, out JArray bursts)
        {
            if (Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady))
                throw new InvalidOperationException("Demolition requires authority");
            Context();
            segments = new JArray();
            bursts = new JArray();

            var dirs = new List<(double Dx, double Dy)>(profile.Pellets);
            var pelletAims = new List<Vector2>(profile.Pellets);
            for (int i = 0; i < profile.Pellets; i++)
            {
                float angle = profile.Spread > 0 ? UnityEngine.Random.Range(-profile.Spread, profile.Spread) : 0f;
                Vector2 pelletAim = Quaternion.Euler(0f, 0f, angle) * aim;
                pelletAim.Normalize();
                pelletAims.Add(pelletAim);
                dirs.Add((pelletAim.x, pelletAim.y));
            }

            if (_world == null || _blocks == null || !_world.worldExists)
            {
                for (int i = 0; i < profile.Pellets; i++)
                {
                    Vector2 fallbackEnd = origin + pelletAims[i] * profile.Range;
                    segments.Add(Segment(gun.Item, origin, pelletAims[i], fallbackEnd, i == 0));
                }
                return;
            }

            var plan = DemolitionRules.Simulate(
                _blocks,
                id => _world.GetBlockInfo(id)?.health ?? 0f,
                origin.x + _world.halfWidth,
                origin.y + _world.halfHeight,
                dirs,
                profile.Structure * damageMultiplier,
                damageMultiplier,
                profile.MaximumMultiplier,
                profile.Range,
                () => UnityEngine.Random.value);

            int hitMask = LayerMask.GetMask("Ground", "Body", "Limb", "Descriptor");
            for (int i = 0; i < profile.Pellets; i++)
            {
                var pelletAim = pelletAims[i];
                var result = plan.Pellets[i];
                Vector2 end = new Vector2((float)result.EndX - _world.halfWidth, (float)result.EndY - _world.halfHeight);
                float traveled = Mathf.Max(0.1f, Vector2.Distance(origin, end));
                ApplyEntityDamage(body, origin, pelletAim, traveled, hitMask, profile, damageMultiplier);
                segments.Add(Segment(gun.Item, origin, pelletAim, end, i == 0));
            }

            for (int i = 0; i < plan.Bursts.Count; i++)
            {
                var cell = plan.Bursts[i];
                bursts.Add(new JObject
                {
                    ["x"] = cell.X - _world.halfWidth + 0.5f,
                    ["y"] = cell.Y - _world.halfHeight + 0.5f
                });
            }

            if (plan.Destroyed.Count > 0 || plan.Drops.Count > 0 || plan.Residuals.Count > 0)
                Jobs.Enqueue(new DemolitionJob(plan.Destroyed, plan.Drops, plan.Residuals));
        }

        private static JObject Segment(Item gunItem, Vector2 origin, Vector2 dir, Vector2 end, bool feedback) => new JObject
        {
            ["gun"] = NetworkAccess.Id(gunItem),
            ["x"] = origin.x,
            ["y"] = origin.y,
            ["dx"] = dir.x,
            ["dy"] = dir.y,
            ["ex"] = end.x,
            ["ey"] = end.y,
            ["feedback"] = feedback,
            ["cannon"] = true
        };

        private static void ApplyEntityDamage(Body owner, Vector2 origin, Vector2 dir, float distance, int mask,
            CannonRound profile, float damageMultiplier)
        {
            var hits = Physics2D.RaycastAll(origin, dir, distance, mask);
            if (hits == null || hits.Length == 0) return;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var seen = new HashSet<BuildingEntity>();
            var seenBodies = new HashSet<Body>();
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit.collider == null) continue;
                CannonCombatHelper.TriggerScientistEscape(hit.collider.gameObject);
                if (Utils.GetBody(hit.collider.gameObject, out var hitBody) && hitBody != null)
                {
                    if (hitBody == owner) continue;
                    if (seenBodies.Add(hitBody))
                    {
                        var hitLimb = hit.collider.GetComponent<Limb>();
                        CannonCombatHelper.TryDamageBody(owner, hitBody, hitLimb, hit.point, dir,
                            profile.Creature * damageMultiplier, isBlast: false);
                    }
                    continue;
                }
                var building = hit.collider.GetComponent<BuildingEntity>();
                if (building == null) building = hit.collider.GetComponentInParent<BuildingEntity>();
                if (building == null || !seen.Add(building) || building.cantHit || building.indestructible || building.health <= 0)
                    continue;
                bool staff = CannonCombatHelper.IsStaffEntity(building);
                float damage = (staff ? profile.Creature : profile.Structure) * damageMultiplier;
                building.health -= damage;
                if (building.animal)
                {
                    building.gameObject.SendMessage("AnimalHit", damage, SendMessageOptions.DontRequireReceiver);
                    Sound.Play("gore" + UnityEngine.Random.Range(1, 6), hit.point);
                }
                CannonCombatHelper.MarkGuardHostile(building);
                WorldGeneration.CreateDamageNumber(hit.point, (int)damage);
            }
        }

        internal static void Tick()
        {
            Context();
            if (_world == null || !_world.worldExists || _world.generatingWorld || _blocks == null
                || Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady))
            {
                Clear();
                return;
            }
            if (Jobs.Count == 0) return;

            UtilityNativeSync.FlushBlocks();
            var chunks = new HashSet<Vector2Int>();
            int writes = 0;
            int width = _blocks.GetLength(0), height = _blocks.GetLength(1);
            while (Jobs.Count > 0 && writes < 64)
            {
                var job = Jobs.Peek();
                while (job.Cursor < job.Destroyed.Count && writes < 64)
                {
                    var cell = job.Destroyed[job.Cursor++];
                    if (cell.X <= 0 || cell.Y <= 0 || cell.X >= width - 1 || cell.Y >= height - 1) continue;
                    ushort current = _blocks[cell.X, cell.Y];
                    if (current == 0 || DemolitionRules.IsIndestructible(current)) continue;
                    _world.SetBlockNoUpdate(new Vector2Int(cell.X, cell.Y), 0);
                    chunks.Add(new Vector2Int(cell.X / WorldGeneration.CHUNKSIZE, cell.Y / WorldGeneration.CHUNKSIZE));
                    writes++;
                }
                if (job.Cursor >= job.Destroyed.Count)
                {
                    FinishJob(job, width, height);
                    Jobs.Dequeue();
                }
            }
            UtilityNativeSync.FlushBlocks();
            foreach (var chunk in chunks) _world.UpdateChunk(chunk);
        }

        private static void FinishJob(DemolitionJob job, int width, int height)
        {
            for (int i = 0; i < job.Drops.Count; i++)
            {
                var drop = job.Drops[i];
                Vector2 worldPos = new Vector2(drop.X - _world.halfWidth, drop.Y - _world.halfHeight);
                var made = CustomInstantiate.InstantiateReturn(drop.ItemId, worldPos, Quaternion.identity, drop.Condition);
                if (made != null && made.GetComponent<FreshItemDrop>() == null) made.AddComponent<FreshItemDrop>();
            }
            for (int i = 0; i < job.Residuals.Count; i++)
            {
                var res = job.Residuals[i];
                if (res.X <= 0 || res.Y <= 0 || res.X >= width - 1 || res.Y >= height - 1) continue;
                ushort current = _blocks[res.X, res.Y];
                if (current == 0 || DemolitionRules.IsIndestructible(current)) continue;
                _world.DamageBlock(new Vector2Int(res.X, res.Y), res.Damage, hitSound: false, bonusMetal: false, ignoreLoot: true);
            }
        }

        internal static void Clear() => Jobs.Clear();
    }
}
