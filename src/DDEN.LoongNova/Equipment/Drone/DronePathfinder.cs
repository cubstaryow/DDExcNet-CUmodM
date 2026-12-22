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
        public const int MaxExpansions = 384;

        private const int GridWidth = GridRadius * 2 + 1;
        private const int GridTotal = GridWidth * GridWidth;

        // Reusable scratch buffers (stamped per call) to avoid ~34KB allocations per path request.
        [ThreadStatic] private static int _stamp;
        [ThreadStatic] private static int[] _blockedStamp;
        [ThreadStatic] private static sbyte[] _blockedVal;
        [ThreadStatic] private static int[] _gStamp;
        [ThreadStatic] private static int[] _gScore;
        [ThreadStatic] private static int[] _parent;
        [ThreadStatic] private static int[] _closedStamp;
        [ThreadStatic] private static int[] _openStamp;
        [ThreadStatic] private static int[] _heapIdx;
        [ThreadStatic] private static int[] _heapF;
        [ThreadStatic] private static int[] _heapX;
        [ThreadStatic] private static int[] _heapY;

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

        private static void EnsureBuffers()
        {
            if (_blockedStamp == null || _blockedStamp.Length != GridTotal)
            {
                _blockedStamp = new int[GridTotal];
                _blockedVal = new sbyte[GridTotal];
                _gStamp = new int[GridTotal];
                _gScore = new int[GridTotal];
                _parent = new int[GridTotal];
                _closedStamp = new int[GridTotal];
                _openStamp = new int[GridTotal];
                _heapIdx = new int[GridTotal];
                _heapF = new int[GridTotal];
                _heapX = new int[GridTotal];
                _heapY = new int[GridTotal];
                _stamp = 0;
            }
            if (++_stamp == int.MaxValue)
            {
                Array.Clear(_blockedStamp, 0, GridTotal);
                Array.Clear(_gStamp, 0, GridTotal);
                Array.Clear(_closedStamp, 0, GridTotal);
                Array.Clear(_openStamp, 0, GridTotal);
                _stamp = 1;
            }
        }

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

            EnsureBuffers();
            int curStamp = _stamp;
            int minX = centerX - GridRadius;
            int minY = centerY - GridRadius;

            int ToIndex(int x, int y) => (y - minY) * GridWidth + (x - minX);
            bool InBounds(int x, int y) =>
                x >= minX && x <= centerX + GridRadius &&
                y >= minY && y <= centerY + GridRadius;

            bool IsBlockedCached(int x, int y)
            {
                if (!InBounds(x, y)) return isBlocked(x, y);
                int idx = ToIndex(x, y);
                if (_blockedStamp[idx] == curStamp) return _blockedVal[idx] == 2;
                bool blocked = isBlocked(x, y);
                _blockedStamp[idx] = curStamp;
                _blockedVal[idx] = blocked ? (sbyte)2 : (sbyte)1;
                return blocked;
            }

            if (IsBlockedCached(goal.X, goal.Y))
            {
                if (!TryFindNearestWalkable(goal, centerX, centerY, IsBlockedCached, out goal))
                    return new DronePathResult(null, false, true);
            }

            if (start.Equals(goal))
                return new DronePathResult(new List<Vector2> { goalWorld }, true, false);

            int startIdx = ToIndex(start.X, start.Y);
            int goalIdx = ToIndex(goal.X, goal.Y);
            _gStamp[startIdx] = curStamp;
            _gScore[startIdx] = 0;
            _parent[startIdx] = -1;

            int heapCount = 0;
            HeapPush(ref heapCount, startIdx, start.X, start.Y, OctileHeuristic(start.X, start.Y, goal.X, goal.Y));
            _openStamp[startIdx] = curStamp;

            int expansions = 0;
            bool found = false;

            while (heapCount > 0 && expansions < MaxExpansions)
            {
                HeapPop(ref heapCount, out int curIdx, out int curX, out int curY, out _);
                if (_closedStamp[curIdx] == curStamp) continue;
                _closedStamp[curIdx] = curStamp;
                expansions++;

                if (curIdx == goalIdx)
                {
                    found = true;
                    break;
                }

                int curG = _gScore[curIdx];
                for (int d = 0; d < Directions.Length; d++)
                {
                    int nx = curX + Directions[d].dx;
                    int ny = curY + Directions[d].dy;
                    if (!InBounds(nx, ny)) continue;

                    int nIdx = ToIndex(nx, ny);
                    if (_closedStamp[nIdx] == curStamp) continue;
                    if (IsBlockedCached(nx, ny)) continue;

                    // Prevent diagonal corner-cutting through solid blocks
                    if (Directions[d].dx != 0 && Directions[d].dy != 0)
                    {
                        if (IsBlockedCached(curX + Directions[d].dx, curY) ||
                            IsBlockedCached(curX, curY + Directions[d].dy))
                            continue;
                    }

                    int tentativeG = curG + Directions[d].cost;
                    if (_gStamp[nIdx] != curStamp || tentativeG < _gScore[nIdx])
                    {
                        _gStamp[nIdx] = curStamp;
                        _gScore[nIdx] = tentativeG;
                        _parent[nIdx] = curIdx;
                        int f = tentativeG + OctileHeuristic(nx, ny, goal.X, goal.Y);
                        if (heapCount < GridTotal)
                        {
                            HeapPush(ref heapCount, nIdx, nx, ny, f);
                            _openStamp[nIdx] = curStamp;
                        }
                    }
                }
            }

            if (!found)
                return new DronePathResult(null, false, true);

            var cells = new List<DroneCell>();
            int trace = goalIdx;
            int guard = 0;
            while (trace != -1 && trace != startIdx && guard++ <= GridTotal)
            {
                int ly = trace / GridWidth;
                int lx = trace % GridWidth;
                cells.Add(new DroneCell(minX + lx, minY + ly));
                trace = _parent[trace];
            }
            if (guard > GridTotal)
                return new DronePathResult(null, false, true);

            cells.Reverse();

            var waypoints = new List<Vector2>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                waypoints.Add(i == cells.Count - 1 ? goalWorld : cells[i].ToWorldCenter());
            }
            if (waypoints.Count == 0) waypoints.Add(goalWorld);

            return new DronePathResult(waypoints, true, false);
        }

        private static void HeapPush(ref int count, int idx, int x, int y, int f)
        {
            int i = count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_heapF[p] <= f) break;
                _heapIdx[i] = _heapIdx[p];
                _heapF[i] = _heapF[p];
                _heapX[i] = _heapX[p];
                _heapY[i] = _heapY[p];
                i = p;
            }
            _heapIdx[i] = idx;
            _heapF[i] = f;
            _heapX[i] = x;
            _heapY[i] = y;
        }

        private static void HeapPop(ref int count, out int idx, out int x, out int y, out int f)
        {
            idx = _heapIdx[0];
            x = _heapX[0];
            y = _heapY[0];
            f = _heapF[0];
            count--;
            if (count <= 0) return;

            int lIdx = _heapIdx[count];
            int lX = _heapX[count];
            int lY = _heapY[count];
            int lF = _heapF[count];

            int i = 0;
            int half = count >> 1;
            while (i < half)
            {
                int child = (i << 1) + 1;
                int right = child + 1;
                if (right < count && _heapF[right] < _heapF[child])
                    child = right;
                if (lF <= _heapF[child]) break;
                _heapIdx[i] = _heapIdx[child];
                _heapF[i] = _heapF[child];
                _heapX[i] = _heapX[child];
                _heapY[i] = _heapY[child];
                i = child;
            }
            _heapIdx[i] = lIdx;
            _heapF[i] = lF;
            _heapX[i] = lX;
            _heapY[i] = lY;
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
