using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal readonly struct DemolitionCell
    {
        internal readonly int X, Y;
        internal readonly ushort BlockId;
        internal readonly float DistanceSq;
        internal DemolitionCell(int x, int y, ushort blockId, float distanceSq)
        {
            X = x; Y = y; BlockId = blockId; DistanceSq = distanceSq;
        }
    }

    internal readonly struct DemolitionDrop
    {
        internal readonly string ItemId;
        internal readonly float X, Y, Condition;
        internal DemolitionDrop(string itemId, float x, float y, float condition)
        {
            ItemId = itemId; X = x; Y = y; Condition = condition;
        }
    }

    internal readonly struct DemolitionPelletResult
    {
        internal readonly double EndX, EndY;
        internal readonly bool HitTerrain, HitIndestructible;
        internal readonly int BrokenCount;
        internal DemolitionPelletResult(double endX, double endY, bool hitTerrain, bool hitIndestructible, int brokenCount)
        {
            EndX = endX; EndY = endY; HitTerrain = hitTerrain;
            HitIndestructible = hitIndestructible; BrokenCount = brokenCount;
        }
    }

    internal readonly struct DemolitionResidual
    {
        internal readonly int X, Y;
        internal readonly float Damage;
        internal DemolitionResidual(int x, int y, float damage) { X = x; Y = y; Damage = damage; }
    }

    internal sealed class DemolitionPlan
    {
        internal readonly List<DemolitionPelletResult> Pellets = new List<DemolitionPelletResult>();
        internal readonly List<DemolitionCell> Destroyed = new List<DemolitionCell>();
        internal readonly List<GridCell> Bursts = new List<GridCell>();
        internal readonly List<DemolitionDrop> Drops = new List<DemolitionDrop>();
        internal readonly List<DemolitionResidual> Residuals = new List<DemolitionResidual>();
    }

    internal static class DemolitionRules
    {
        internal const float StepDrag = 25f;
        internal const int MaxTilesFullCharge = 10;
        internal const float TipBurstFraction = 0.25f;
        internal const int MaxVisualBursts = 12;

        internal static bool IsIndestructible(ushort block) => block == 14 || block == 42;

        internal static int TileCap(float damageMultiplier, float maxMultiplier)
        {
            float ratio = damageMultiplier / Math.Max(1f, maxMultiplier);
            float clamped = Math.Max(0.2f, Math.Min(1f, ratio));
            return Math.Max(2, (int)Math.Ceiling(MaxTilesFullCharge * clamped));
        }

        internal static DemolitionPlan Simulate(
            ushort[,] blocks,
            Func<ushort, float> blockHealth,
            double originX,
            double originY,
            IReadOnlyList<(double Dx, double Dy)> directions,
            float structureDamage,
            float damageMultiplier,
            float maxMultiplier,
            int range,
            Func<float> random)
        {
            var plan = new DemolitionPlan();
            if (blocks == null || blockHealth == null || directions == null || range <= 0 || structureDamage <= 0)
                return plan;

            int width = blocks.GetLength(0), height = blocks.GetLength(1);
            if (width <= 2 || height <= 2) return plan;

            int cap = TileCap(damageMultiplier, maxMultiplier);
            var damageMap = new Dictionary<long, float>();
            var brokenSet = new HashSet<long>();
            var burstCandidates = new List<GridCell>();
            var burstSeen = new HashSet<long>();

            for (int p = 0; p < directions.Count; p++)
            {
                var dir = directions[p];
                double length = Math.Sqrt(dir.Dx * dir.Dx + dir.Dy * dir.Dy);
                if (length < 0.000001 || double.IsNaN(length) || double.IsInfinity(length))
                {
                    plan.Pellets.Add(new DemolitionPelletResult(originX, originY, false, false, 0));
                    continue;
                }
                double dx = dir.Dx / length, dy = dir.Dy / length;
                float remaining = structureDamage;
                int brokenCount = 0;
                bool hitTerrain = false, hitIndestructible = false;
                double endX = originX + dx * range, endY = originY + dy * range;
                GridCell lastImpact = default;
                bool hasImpact = false;

                foreach (var cell in UtilityGeometry.Ray(originX, originY, dx, dy, range, width, height))
                {
                    if (cell.X <= 0 || cell.Y <= 0 || cell.X >= width - 1 || cell.Y >= height - 1)
                    {
                        hitTerrain = true;
                        endX = cell.X + 0.5;
                        endY = cell.Y + 0.5;
                        break;
                    }
                    long key = Key(cell.X, cell.Y, width);
                    if (brokenSet.Contains(key)) continue;
                    ushort block = blocks[cell.X, cell.Y];
                    if (block == 0) continue;

                    endX = cell.X + 0.5;
                    endY = cell.Y + 0.5;
                    hitTerrain = true;

                    if (IsIndestructible(block))
                    {
                        hitIndestructible = true;
                        if (burstSeen.Add(key)) burstCandidates.Add(cell);
                        break;
                    }

                    float health = blockHealth(block);
                    if (health <= 0 || float.IsNaN(health) || float.IsInfinity(health)) break;

                    damageMap.TryGetValue(key, out float prior);
                    float needed = Math.Max(0f, health - prior);
                    if (remaining >= needed)
                    {
                        lastImpact = cell;
                        hasImpact = true;
                        damageMap[key] = health;
                        if (brokenSet.Add(key))
                        {
                            plan.Destroyed.Add(new DemolitionCell(cell.X, cell.Y, block, DistSq(cell.X, cell.Y, originX, originY)));
                        }
                        remaining -= needed + StepDrag;
                        brokenCount++;
                        if (remaining <= 0f || brokenCount >= cap) break;
                    }
                    else
                    {
                        damageMap[key] = prior + remaining;
                        remaining = 0f;
                        break;
                    }
                }

                if (brokenCount > 0 && hasImpact)
                {
                    long centerKey = Key(lastImpact.X, lastImpact.Y, width);
                    if (burstSeen.Add(centerKey)) burstCandidates.Add(lastImpact);
                    float burstDamage = structureDamage * TipBurstFraction;
                    ApplyNeighbor(lastImpact.X - 1, lastImpact.Y, burstDamage);
                    ApplyNeighbor(lastImpact.X + 1, lastImpact.Y, burstDamage);
                    ApplyNeighbor(lastImpact.X, lastImpact.Y - 1, burstDamage);
                    ApplyNeighbor(lastImpact.X, lastImpact.Y + 1, burstDamage);
                }

                plan.Pellets.Add(new DemolitionPelletResult(endX, endY, hitTerrain, hitIndestructible, brokenCount));
            }

            plan.Destroyed.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));

            if (burstCandidates.Count <= MaxVisualBursts)
            {
                plan.Bursts.AddRange(burstCandidates);
            }
            else
            {
                for (int i = 0; i < MaxVisualBursts; i++)
                {
                    int index = (i * burstCandidates.Count) / MaxVisualBursts;
                    plan.Bursts.Add(burstCandidates[index]);
                }
            }

            BuildDrops(plan, random);

            foreach (var entry in damageMap)
            {
                if (brokenSet.Contains(entry.Key) || entry.Value <= 0f) continue;
                int x = (int)(entry.Key % width);
                int y = (int)(entry.Key / width);
                plan.Residuals.Add(new DemolitionResidual(x, y, entry.Value));
            }

            return plan;

            void ApplyNeighbor(int nx, int ny, float damage)
            {
                if (damage <= 0f || nx <= 0 || ny <= 0 || nx >= width - 1 || ny >= height - 1) return;
                long key = Key(nx, ny, width);
                if (brokenSet.Contains(key)) return;
                ushort block = blocks[nx, ny];
                if (block == 0 || IsIndestructible(block)) return;
                float health = blockHealth(block);
                if (health <= 0f || float.IsNaN(health) || float.IsInfinity(health)) return;

                damageMap.TryGetValue(key, out float prior);
                float next = prior + damage;
                if (next >= health)
                {
                    damageMap[key] = health;
                    if (brokenSet.Add(key))
                        plan.Destroyed.Add(new DemolitionCell(nx, ny, block, DistSq(nx, ny, originX, originY)));
                }
                else
                {
                    damageMap[key] = next;
                }
            }
        }

        private static void BuildDrops(DemolitionPlan plan, Func<float> random)
        {
            float scrapTotal = 0f, scrapWeightedX = 0f, scrapWeightedY = 0f;
            float NextRoll() => random != null ? Math.Max(0f, Math.Min(1f, random())) : 0f;

            for (int i = 0; i < plan.Destroyed.Count; i++)
            {
                var cell = plan.Destroyed[i];
                float wx = cell.X + 0.5f, wy = cell.Y + 0.5f;
                switch (cell.BlockId)
                {
                    case 34:
                        plan.Drops.Add(new DemolitionDrop("rawcopper", wx, wy, 1f));
                        break;
                    case 35:
                        plan.Drops.Add(new DemolitionDrop("ilmenitechunk", wx, wy, 1f));
                        break;
                    case 3:
                        if (NextRoll() < 0.5f)
                        {
                            float cond = 0.05f + NextRoll() * 0.15f;
                            scrapTotal += cond;
                            scrapWeightedX += wx * cond;
                            scrapWeightedY += wy * cond;
                        }
                        break;
                    case 6:
                    case 10:
                        if (NextRoll() < 0.75f)
                        {
                            float cond = 0.50f + NextRoll() * 0.50f;
                            scrapTotal += cond;
                            scrapWeightedX += wx * cond;
                            scrapWeightedY += wy * cond;
                        }
                        break;
                }
            }

            if (scrapTotal > 0.001f)
            {
                float avgX = scrapWeightedX / scrapTotal;
                float avgY = scrapWeightedY / scrapTotal;
                while (scrapTotal > 0.001f)
                {
                    float chunk = Math.Min(1f, scrapTotal);
                    plan.Drops.Add(new DemolitionDrop("scrapmetal", avgX, avgY, chunk));
                    scrapTotal -= chunk;
                }
            }
        }

        private static long Key(int x, int y, int width) => (long)y * width + x;

        private static float DistSq(int x, int y, double originX, double originY)
        {
            double dx = x + 0.5 - originX, dy = y + 0.5 - originY;
            return (float)(dx * dx + dy * dy);
        }
    }
}
