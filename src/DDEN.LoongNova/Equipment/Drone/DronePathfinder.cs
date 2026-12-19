using System;
using System.Collections.Generic;
using UnityEngine;

namespace DDEN.LoongNova
{
    public readonly struct DroneCell : IEquatable<DroneCell>
    {
        public readonly int X;
        public readonly int Y;

        public DroneCell(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(DroneCell other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is DroneCell other && Equals(other);
        public override int GetHashCode() => unchecked((X * 397) ^ Y);

        public static DroneCell FromWorld(Vector2 pos) =>
            new DroneCell((int)Math.Floor(pos.x), (int)Math.Floor(pos.y));

        public Vector2 ToWorldCenter() => new Vector2(X + 0.5f, Y + 0.5f);
    }

    public sealed class DronePathResult
    {
        public readonly List<Vector2> Waypoints;
        public readonly bool ReachedGoal;
        public readonly bool NeedsRecall;

        public DronePathResult(List<Vector2> waypoints, bool reachedGoal, bool needsRecall)
        {
            Waypoints = waypoints ?? new List<Vector2>();
            ReachedGoal = reachedGoal;
            NeedsRecall = needsRecall;
        }
    }

    public static class DronePathfinder
    {
        public const int GridRadius = 26;
        public const int MaxExpansions = 768;

        private static readonly (int dx, int dy, int cost)[] Directions =
        {
            (1, 0, 10),
            (-1, 0, 10),
            (0, 1, 10),
            (0, -1, 10),
            (1, 1, 14),
            (1, -1, 14),
            (-1, 1, 14),
            (-1, -1, 14)
        };

        public static DronePathResult FindPath(
            Vector2 startWorld,
            Vector2 goalWorld,
            Func<int, int, bool> isBlocked,
            Func<Vector2, Vector2, bool> hasLineOfSight = null)
        {
            if (isBlocked == null)
                return new DronePathResult(new List<Vector2> { goalWorld }, true, false);

            if (Dist(startWorld, goalWorld) <= 0.35f)
                return new DronePathResult(new List<Vector2> { goalWorld }, true, false);

            if (hasLineOfSight != null && hasLineOfSight(startWorld, goalWorld))
                return new DronePathResult(new List<Vector2> { goalWorld }, true, false);

            DroneCell start = DroneCell.FromWorld(startWorld);
            DroneCell goal = DroneCell.FromWorld(goalWorld);

            int centerX = start.X;
            int centerY = start.Y;
            if (Math.Abs(goal.X - centerX) > GridRadius || Math.Abs(goal.Y - centerY) > GridRadius)
                return new DronePathResult(null, false, true);

            int width = GridRadius * 2 + 1;
            int total = width * width;
            sbyte[] blockedCache = new sbyte[total];

            int ToIndex(int x, int y) => (y - (centerY - GridRadius)) * width + (x - (centerX - GridRadius));
            bool InBounds(int x, int y) =>
                x >= centerX - GridRadius && x <= centerX + GridRadius &&
                y >= centerY - GridRadius && y <= centerY + GridRadius;

            bool IsBlockedCached(int x, int y)
            {
                if (!InBounds(x, y)) return isBlocked(x, y);
                int idx = ToIndex(x, y);
                sbyte cached = blockedCache[idx];
                if (cached != 0) return cached == 2;
                bool blocked = isBlocked(x, y);
                blockedCache[idx] = blocked ? (sbyte)2 : (sbyte)1;
                return blocked;
            }

            if (IsBlockedCached(goal.X, goal.Y))
            {
                if (!TryFindNearestWalkable(goal, centerX, centerY, IsBlockedCached, out goal))
                    return new DronePathResult(null, false, true);
            }

            if (start.Equals(goal))
                return new DronePathResult(new List<Vector2> { goalWorld }, true, false);

            int[] gScore = new int[total];
            int[] parent = new int[total];
            bool[] closed = new bool[total];
            for (int i = 0; i < total; i++)
            {
                gScore[i] = int.MaxValue;
                parent[i] = -1;
            }

            int startIdx = ToIndex(start.X, start.Y);
            int goalIdx = ToIndex(goal.X, goal.Y);
            gScore[startIdx] = 0;

            var open = new List<(int idx, int x, int y, int f)>(64);
            open.Add((startIdx, start.X, start.Y, OctileHeuristic(start.X, start.Y, goal.X, goal.Y)));

            int expansions = 0;
            bool found = false;

            while (open.Count > 0 && expansions < MaxExpansions)
            {
                int bestPos = 0;
                int bestF = open[0].f;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].f < bestF)
                    {
                        bestF = open[i].f;
                        bestPos = i;
                    }
                }

                var current = open[bestPos];
                open.RemoveAt(bestPos);

                if (closed[current.idx]) continue;
                closed[current.idx] = true;
                expansions++;

                if (current.idx == goalIdx)
                {
                    found = true;
                    break;
                }

                for (int d = 0; d < Directions.Length; d++)
                {
                    int nx = current.x + Directions[d].dx;
                    int ny = current.y + Directions[d].dy;
                    if (!InBounds(nx, ny)) continue;

                    int nIdx = ToIndex(nx, ny);
                    if (closed[nIdx]) continue;
                    if (IsBlockedCached(nx, ny)) continue;

                    // Prevent diagonal corner-cutting through solid blocks
                    if (Directions[d].dx != 0 && Directions[d].dy != 0)
                    {
                        if (IsBlockedCached(current.x + Directions[d].dx, current.y) ||
                            IsBlockedCached(current.x, current.y + Directions[d].dy))
                            continue;
                    }

                    int tentativeG = gScore[current.idx] + Directions[d].cost;
                    if (tentativeG < gScore[nIdx])
                    {
                        gScore[nIdx] = tentativeG;
                        parent[nIdx] = current.idx;
                        int f = tentativeG + OctileHeuristic(nx, ny, goal.X, goal.Y);
                        open.Add((nIdx, nx, ny, f));
                    }
                }
            }

            if (!found)
                return new DronePathResult(null, false, true);

            var cells = new List<DroneCell>();
            int trace = goalIdx;
            while (trace != -1 && trace != startIdx)
            {
                int ly = trace / width;
                int lx = trace % width;
                cells.Add(new DroneCell(centerX - GridRadius + lx, centerY - GridRadius + ly));
                trace = parent[trace];
            }
            cells.Reverse();

            var waypoints = new List<Vector2>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                waypoints.Add(i == cells.Count - 1 ? goalWorld : cells[i].ToWorldCenter());
            }
            if (waypoints.Count == 0) waypoints.Add(goalWorld);

            return new DronePathResult(waypoints, true, false);
        }

        private static bool TryFindNearestWalkable(
            DroneCell goal,
            int centerX,
            int centerY,
            Func<int, int, bool> isBlocked,
            out DroneCell adjusted)
        {
            adjusted = goal;
            for (int r = 1; r <= 2; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int nx = goal.X + dx;
                        int ny = goal.Y + dy;
                        if (Math.Abs(nx - centerX) > GridRadius || Math.Abs(ny - centerY) > GridRadius)
                            continue;
                        if (!isBlocked(nx, ny))
                        {
                            adjusted = new DroneCell(nx, ny);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static float Dist(Vector2 a, Vector2 b)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static int OctileHeuristic(int x1, int y1, int x2, int y2)
        {
            int dx = Math.Abs(x1 - x2);
            int dy = Math.Abs(y1 - y2);
            int min = Math.Min(dx, dy);
            int max = Math.Max(dx, dy);
            return 14 * min + 10 * (max - min);
        }
    }
}
