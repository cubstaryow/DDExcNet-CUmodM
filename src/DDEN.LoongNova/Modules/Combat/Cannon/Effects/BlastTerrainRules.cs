using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal sealed class BlastTerrainPlan
    {
        internal readonly List<DemolitionCell> Destroyed = new List<DemolitionCell>();
        internal readonly List<DemolitionResidual> Residuals = new List<DemolitionResidual>();
    }

    /// <summary>Pure Scheme-1 health-based terrain blast simulation (offline testable).</summary>
    internal static class BlastTerrainRules
    {
        internal static BlastTerrainPlan Simulate(
            ushort[,] blocks,
            Func<ushort, float> blockHealth,
            double centerX,
            double centerY,
            float radius,
            float structuralDamage)
        {
            var plan = new BlastTerrainPlan();
            if (blocks == null || blockHealth == null || radius <= 0f || structuralDamage <= 0f
                || float.IsNaN(radius) || float.IsInfinity(radius)
                || float.IsNaN(structuralDamage) || float.IsInfinity(structuralDamage)
                || double.IsNaN(centerX) || double.IsInfinity(centerX)
                || double.IsNaN(centerY) || double.IsInfinity(centerY))
                return plan;

            int width = blocks.GetLength(0), height = blocks.GetLength(1);
            if (width <= 2 || height <= 2) return plan;

            int minX = Math.Max(1, (int)Math.Floor(centerX - radius));
            int maxX = Math.Min(width - 2, (int)Math.Ceiling(centerX + radius));
            int minY = Math.Max(1, (int)Math.Floor(centerY - radius));
            int maxY = Math.Min(height - 2, (int)Math.Ceiling(centerY + radius));

            float inner = radius * CannonCombatRules.ExplosiveCoreFraction;
            double radiusSq = radius * radius;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    double dx = (x + 0.5) - centerX;
                    double dy = (y + 0.5) - centerY;
                    double distSq = dx * dx + dy * dy;
                    if (distSq > radiusSq) continue;

                    ushort block = blocks[x, y];
                    if (block == 0 || DemolitionRules.IsIndestructible(block)) continue;

                    double dist = Math.Sqrt(distSq);
                    float drag = 0f;
                    bool shielded = false;

                    if (dist > 1.0)
                    {
                        int steps = Math.Max(1, (int)Math.Ceiling(dist));
                        foreach (var cell in UtilityGeometry.Ray(centerX, centerY, dx / dist, dy / dist, steps, width, height))
                        {
                            if (cell.X == x && cell.Y == y) break;
                            ushort between = blocks[cell.X, cell.Y];
                            if (between == 0) continue;
                            if (DemolitionRules.IsIndestructible(between))
                            {
                                shielded = true;
                                break;
                            }
                            if (dist > 3.5)
                            {
                                float hp = blockHealth(between);
                                if (hp > 0f && !float.IsNaN(hp) && !float.IsInfinity(hp))
                                    drag += Math.Min(120f, hp * 0.12f);
                            }
                        }
                    }

                    if (shielded) continue;

                    float radial;
                    if (dist <= inner)
                    {
                        radial = structuralDamage;
                    }
                    else
                    {
                        float t = (float)((dist - inner) / Math.Max(0.001, radius - inner));
                        radial = structuralDamage * (1f - 0.75f * t * t);
                    }

                    float effective = Math.Max(0f, radial - drag);
                    float health = blockHealth(block);
                    if (health <= 0f || float.IsNaN(health) || float.IsInfinity(health)) continue;

                    if (effective >= health)
                        plan.Destroyed.Add(new DemolitionCell(x, y, block, (float)distSq));
                    else if (effective > 0f)
                        plan.Residuals.Add(new DemolitionResidual(x, y, effective));
                }
            }

            plan.Destroyed.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
            return plan;
        }
    }
}
