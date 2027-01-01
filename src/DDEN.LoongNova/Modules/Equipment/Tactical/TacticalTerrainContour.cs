using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal readonly struct ContourEdge
    {
        internal readonly float Ax, Ay, Bx, By;
        internal readonly bool Danger;
        internal readonly sbyte Nx, Ny;
        internal ContourEdge(float ax, float ay, float bx, float by, bool danger, sbyte nx, sbyte ny)
        {
            Ax = ax; Ay = ay; Bx = bx; By = by; Danger = danger; Nx = nx; Ny = ny;
        }
    }

    internal static class TacticalTerrainContour
    {
        internal const int MaxEdges = 8192;

        internal static void Build(
            ushort[,] blocks,
            bool[] dangerTable,
            int minX,
            int minY,
            int maxX,
            int maxY,
            float halfWidth,
            float halfHeight,
            List<ContourEdge> output)
        {
            output.Clear();
            if (blocks == null) return;
            int width = blocks.GetLength(0), height = blocks.GetLength(1);
            if (width < 3 || height < 3) return;

            int x0 = Math.Max(1, minX), y0 = Math.Max(1, minY);
            int x1 = Math.Min(width - 2, maxX), y1 = Math.Min(height - 2, maxY);
            if (x0 > x1 || y0 > y1) return;

            for (int y = y0; y <= y1; y++)
            {
                ScanHorizontal(y, y + 1, y + 1 - halfHeight, 0, -1);
                if (output.Count >= MaxEdges) return;
                ScanHorizontal(y, y - 1, y - halfHeight, 0, 1);
                if (output.Count >= MaxEdges) return;
            }

            for (int x = x0; x <= x1; x++)
            {
                ScanVertical(x, x - 1, x - halfWidth, 1, 0);
                if (output.Count >= MaxEdges) return;
                ScanVertical(x, x + 1, x + 1 - halfWidth, -1, 0);
                if (output.Count >= MaxEdges) return;
            }

            bool IsDanger(ushort block) => dangerTable != null && block < dangerTable.Length && dangerTable[block];

            void ScanHorizontal(int y, int ny, float edgeY, sbyte normX, sbyte normY)
            {
                bool open = false, runDanger = false;
                int startX = 0;
                for (int x = x0; x <= x1; x++)
                {
                    ushort block = blocks[x, y];
                    bool hasEdge = block != 0 && blocks[x, ny] == 0;
                    bool danger = hasEdge && IsDanger(block);
                    if (hasEdge)
                    {
                        if (!open) { open = true; startX = x; runDanger = danger; }
                        else if (danger != runDanger)
                        {
                            if (output.Count >= MaxEdges) return;
                            output.Add(new ContourEdge(startX - halfWidth, edgeY, x - halfWidth, edgeY, runDanger, normX, normY));
                            startX = x; runDanger = danger;
                        }
                    }
                    else if (open)
                    {
                        if (output.Count >= MaxEdges) return;
                        output.Add(new ContourEdge(startX - halfWidth, edgeY, x - halfWidth, edgeY, runDanger, normX, normY));
                        open = false;
                    }
                }
                if (open && output.Count < MaxEdges)
                    output.Add(new ContourEdge(startX - halfWidth, edgeY, x1 + 1 - halfWidth, edgeY, runDanger, normX, normY));
            }

            void ScanVertical(int x, int nx, float edgeX, sbyte normX, sbyte normY)
            {
                bool open = false, runDanger = false;
                int startY = 0;
                for (int y = y0; y <= y1; y++)
                {
                    ushort block = blocks[x, y];
                    bool hasEdge = block != 0 && blocks[nx, y] == 0;
                    bool danger = hasEdge && IsDanger(block);
                    if (hasEdge)
                    {
                        if (!open) { open = true; startY = y; runDanger = danger; }
                        else if (danger != runDanger)
                        {
                            if (output.Count >= MaxEdges) return;
                            output.Add(new ContourEdge(edgeX, startY - halfHeight, edgeX, y - halfHeight, runDanger, normX, normY));
                            startY = y; runDanger = danger;
                        }
                    }
                    else if (open)
                    {
                        if (output.Count >= MaxEdges) return;
                        output.Add(new ContourEdge(edgeX, startY - halfHeight, edgeX, y - halfHeight, runDanger, normX, normY));
                        open = false;
                    }
                }
                if (open && output.Count < MaxEdges)
                    output.Add(new ContourEdge(edgeX, startY - halfHeight, edgeX, y1 + 1 - halfHeight, runDanger, normX, normY));
            }
        }
    }
}
