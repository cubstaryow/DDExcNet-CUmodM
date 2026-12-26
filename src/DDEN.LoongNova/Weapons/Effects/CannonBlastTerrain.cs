using System.Collections.Generic;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// Batched Scheme-1 terrain demolition executor for Explosive rounds.
    /// Processes up to 64 cells per tick via UtilityNativeSync so Together's block queue never overflows.
    /// </summary>
    internal static class CannonBlastTerrain
    {
        private sealed class BlastJob
        {
            internal readonly List<DemolitionCell> Destroyed;
            internal readonly List<DemolitionResidual> Residuals;
            internal int Cursor;
            internal BlastJob(List<DemolitionCell> destroyed, List<DemolitionResidual> residuals)
            {
                Destroyed = destroyed;
                Residuals = residuals;
            }
        }

        private static WorldGeneration _world;
        private static ushort[,] _blocks;
        private static object _connection;
        private static readonly Queue<BlastJob> Jobs = new Queue<BlastJob>();

        private static void Context()
        {
            var world = WorldGeneration.world;
            var blocks = Reflect.GetInstance(world, "worldBlocks") as ushort[,];
            if (_world == world && ReferenceEquals(_blocks, blocks) && ReferenceEquals(_connection, NetworkAccess.Connection))
                return;
            Clear();
            _world = world;
            _blocks = blocks;
            _connection = NetworkAccess.Connection;
        }

        internal static void Enqueue(Vector2 point, float radius, float structuralDamage)
        {
            Context();
            if (_world == null || _blocks == null || !_world.worldExists || _world.generatingWorld)
                return;
            var plan = BlastTerrainRules.Simulate(
                _blocks,
                id => _world.GetBlockInfo(id)?.health ?? 0f,
                point.x + _world.halfWidth,
                point.y + _world.halfHeight,
                radius,
                structuralDamage);
            if (plan.Destroyed.Count == 0 && plan.Residuals.Count == 0)
                return;
            Jobs.Enqueue(new BlastJob(plan.Destroyed, plan.Residuals));
            // Open the blast core immediately on impact; remaining blocks drain smoothly in Tick().
            Tick();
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
                    ApplyResiduals(job, width, height);
                    Jobs.Dequeue();
                }
            }
            UtilityNativeSync.FlushBlocks();
            foreach (var chunk in chunks) _world.UpdateChunk(chunk);
        }

        private static void ApplyResiduals(BlastJob job, int width, int height)
        {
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
