using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal sealed partial class RelicPlan
    {
        internal bool IsMaintenance { get; }
        internal int MaintenanceModuleCount => IsMaintenance ? Rooms.Count : 0;
        internal int MaintenanceLoopCount { get; }
        internal sealed class MaintenanceLink { internal int A, B; }
        internal readonly List<MaintenanceLink> MaintenanceConnections = new List<MaintenanceLink>();

        // Opt-in test layout only. The ordinary layer generator retains its own seed stream.
        internal static RelicPlan Maintenance(int seed) => new RelicPlan(seed, true);

        private sealed class MaintenanceNode
        {
            internal int Col, Row, Left, Right, Floor, Rail, Roof, Rewards;
            internal bool DoorLeft;
            internal Room Room;
        }

        private sealed class MaintenanceLadder
        {
            internal int X, Bottom, Top;
        }

        // Union complete shells first and preserve every requested opening. In particular,
        // a corridor meeting a chamber must not put its end wall back across that doorway.
        private sealed class MaintenanceCanvas
        {
            internal const int W = 128, H = 96;
            internal readonly bool[] Inside = new bool[W * H], Air = new bool[W * H];
            internal void Cell(int x, int y, bool air)
            {
                if (x < 0 || x >= W || y < 0 || y >= H)
                    throw new InvalidOperationException("Maintenance module exceeds its canvas");
                int i = y * W + x;
                Inside[i] = true;
                Air[i] |= air;
            }
            internal void Rect(int left, int floor, int right, int roof)
            {
                for (int y = floor; y <= roof; y++)
                for (int x = left; x <= right; x++)
                    Cell(x, y, x > left && x < right && y > floor && y < roof);
            }
            internal void Chamber(MaintenanceNode node, int shoulder, bool bevelLeft, bool bevelRight)
            {
                int roof = node.Floor + node.Room.Height + 1 + shoulder;
                node.Roof = roof;
                bool Within(int x, int y)
                {
                    if (y < node.Floor || y > roof) return false;
                    int inset = Math.Max(0, y - node.Floor - node.Room.Height - 1);
                    return x >= node.Left + (bevelLeft ? inset : 0)
                        && x <= node.Right - (bevelRight ? inset : 0);
                }
                for (int y = node.Floor; y <= roof; y++)
                for (int x = node.Left; x <= node.Right; x++)
                    if (Within(x, y)) Cell(x, y, Within(x - 1, y) && Within(x + 1, y)
                        && Within(x, y - 1) && Within(x, y + 1));
                // Short structural feet, not a foundation slab across unoccupied terrain.
                for (int x = node.Left + 2; x < node.Left + 5; x++) Cell(x, node.Floor - 1, false);
                for (int x = node.Right - 4; x < node.Right - 1; x++) Cell(x, node.Floor - 1, false);
            }
            internal ushort[] Finish()
            {
                var result = new ushort[Inside.Length];
                for (int i = 0; i < result.Length; i++)
                    result[i] = !Inside[i] ? Keep : Air[i] ? (ushort)0 : (ushort)6;
                return result;
            }
        }

        private RelicPlan(int seed, bool maintenance)
        {
            Seed = seed;
            IsMaintenance = maintenance;
            var random = new Random(seed);
            var nodes = new List<MaintenanceNode>();
            var occupied = new int[5, 4];
            for (int col = 0; col < 5; col++) for (int row = 0; row < 4; row++) occupied[col, row] = -1;
            var linked = new HashSet<int>();
            int AddNode(int col, int row)
            {
                int index = nodes.Count;
                nodes.Add(new MaintenanceNode { Col = col, Row = row });
                occupied[col, row] = index;
                return index;
            }
            void Link(int a, int b)
            {
                int key = Math.Min(a, b) * 32 + Math.Max(a, b);
                if (linked.Add(key)) MaintenanceConnections.Add(new MaintenanceLink { A = a, B = b });
            }

            // Start with one navigable circuit, then grow a connected, sparse graph.
            // Fifteen chambers still leave at least five absent sockets/native rock pockets.
            int count = random.Next(6, 16), firstCol = random.Next(4), firstRow = random.Next(3);
            int a0 = AddNode(firstCol, firstRow), a1 = AddNode(firstCol + 1, firstRow);
            int a2 = AddNode(firstCol + 1, firstRow + 1), a3 = AddNode(firstCol, firstRow + 1);
            Link(a0, a1); Link(a1, a2); Link(a2, a3); Link(a3, a0);
            while (nodes.Count < count)
            {
                var choices = new List<int[]>();
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    foreach (var d in new[] { new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { 0, 1 } })
                    {
                        int c = n.Col + d[0], r = n.Row + d[1];
                        if (c >= 0 && c < 5 && r >= 0 && r < 4 && occupied[c, r] < 0)
                            choices.Add(new[] { c, r, i });
                    }
                }
                var choice = choices[random.Next(choices.Count)];
                Link(choice[2], AddNode(choice[0], choice[1]));
            }
            for (int a = 0; a < nodes.Count; a++) for (int b = a + 1; b < nodes.Count; b++)
                if (Math.Abs(nodes[a].Col - nodes[b].Col) + Math.Abs(nodes[a].Row - nodes[b].Row) == 1
                    && random.NextDouble() < 0.22) Link(a, b);
            MaintenanceLoopCount = MaintenanceConnections.Count - nodes.Count + 1;

            // Rooms form the structure itself. There is no second circulation floor
            // above every chamber: neighbouring rooms meet through short doorways.
            var column = new int[6];
            for (int c = 0; c < 5; c++) column[c + 1] = column[c] + random.Next(20, 23);
            var entry = nodes[0];
            foreach (var n in nodes)
                if (n.Col < entry.Col || n.Col == entry.Col && n.Row < entry.Row) entry = n;
            int coreIndex = random.Next(nodes.Count);
            var kinds = new[] { "medical", "engineering", "stores", "canteen", "archive", "reactor" };
            var degrees = new int[nodes.Count];
            foreach (var link in MaintenanceConnections) { degrees[link.A]++; degrees[link.B]++; }
            // The outside entrance is a real second passage even if this node is a
            // leaf in the internal module graph. Keep its landing free of reward boxes.
            degrees[nodes.IndexOf(entry)]++;
            var rowHeight = new int[4];
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                bool core = i == coreIndex;
                n.Room = new Room { Name = core ? "core" : kinds[random.Next(kinds.Length)],
                    Height = degrees[i] >= 2 ? random.Next(12, 14) : random.Next(8, 11),
                    Damaged = !core && random.NextDouble() < 0.2 };
                if (degrees[i] >= 2 && n.Room.Name == "medical") n.Room.Height = 13;
                rowHeight[n.Row] = Math.Max(rowHeight[n.Row], n.Room.Height);
                Rooms.Add(n.Room);
            }
            var level = new int[4];
            for (int r = 1; r < 4; r++) level[r] = level[r - 1] + Math.Max(11, rowHeight[r - 1] + 3 + random.Next(2));
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.Left = column[n.Col] + random.Next(2);
                n.Right = column[n.Col + 1] - 1 - random.Next(2);
                n.Floor = level[n.Row] + 1 + random.Next(3);
                n.Rail = column[n.Col] + 3;
                // The far side of a single right-facing branch is the left wall.
                bool rightOnly = MaintenanceConnections.Exists(e => e.A == i && nodes[e.B].Col > n.Col
                    || e.B == i && nodes[e.A].Col > n.Col)
                    && !MaintenanceConnections.Exists(e => e.A == i && nodes[e.B].Col <= n.Col
                    || e.B == i && nodes[e.A].Col <= n.Col);
                n.DoorLeft = n == entry || !rightOnly;
                n.Room.X = n.Left + 1; n.Room.Y = n.Floor + 1;
                n.Room.Width = n.Right - n.Left - 1;
            }
            var canvas = new MaintenanceCanvas();
            var ladders = new List<MaintenanceLadder>();
            void Ladder(int x, int bottom, int top)
                => ladders.Add(new MaintenanceLadder { X = x, Bottom = bottom, Top = top });
            foreach (var n in nodes)
            {
                int shoulder = n.Room.Name == "core" ? 2 : random.Next(3);
                // A chamfer may share the next chamber's floor, but never hollow it out.
                int above = occupied[n.Col, Math.Min(3, n.Row + 1)];
                if (n.Row < 3 && above >= 0)
                    shoulder = Math.Min(shoulder, Math.Max(0, nodes[above].Floor - n.Floor - n.Room.Height - 1));
                canvas.Chamber(n, shoulder, n.Room.Name == "core" || !n.DoorLeft,
                    n.Room.Name == "core" || n.DoorLeft);
            }
            foreach (var edge in MaintenanceConnections)
            {
                var a = nodes[edge.A]; var b = nodes[edge.B];
                if (a.Row == b.Row)
                {
                    if (a.Col > b.Col) { var swap = a; a = b; b = swap; }
                    int floor = Math.Min(a.Floor, b.Floor), roof = Math.Max(a.Floor, b.Floor) + 9;
                    // The extra two cells inside either frame keep a 3-wide body clear
                    // while climbing a one/two-cell difference in adjacent floor levels.
                    canvas.Rect(a.Right - 3, floor, b.Left + 3, roof);
                    if (a.Floor != b.Floor)
                        Ladder(a.Floor > b.Floor ? a.Right - 1 : b.Left + 1,
                            floor + 1, Math.Max(a.Floor, b.Floor) + 8);
                }
                else
                {
                    if (a.Floor > b.Floor) { var swap = a; a = b; b = swap; }
                    canvas.Rect(a.Rail - 2, a.Floor, a.Rail + 2, b.Floor + 9);
                    Ladder(a.Rail, a.Floor + 1, b.Floor + 8);
                }
            }

            int entranceX = column[entry.Col], entranceY = entry.Floor + 1;
            for (int x = entranceX; x <= entry.Left + 2; x++)
            {
                canvas.Cell(x, entry.Floor, false);
                for (int y = entranceY; y < entranceY + 8; y++) canvas.Cell(x, y, true);
            }
            var source = canvas.Finish();
            var slots = new List<int>[nodes.Count];
            for (int index = 0; index < nodes.Count; index++)
            {
                var n = nodes[index];
                // Exposed roof damage never removes a floor supporting another room,
                // a crate, a doorway, or a lamp.
                for (int x = n.Left + 5; x <= n.Left + 7; x++)
                {
                    int at = n.Roof * MaintenanceCanvas.W + x;
                    if (source[at] == 6 && source[at + MaintenanceCanvas.W] == Keep)
                        source[at] = n.Room.Damaged && x < n.Left + 7 ? (ushort)0 : (ushort)7;
                }
                var supportedCenters = new List<int>();
                for (int x = n.Left + 3; x <= n.Right - 3; x++)
                {
                    bool supported = true;
                    for (int dx = -2; dx <= 2; dx++)
                        supported &= source[n.Floor * MaintenanceCanvas.W + x + dx] == 6;
                    if (supported) supportedCenters.Add(x);
                }
                var available = new List<int>();
                int direction = n.DoorLeft ? -1 : 1;
                int start = n.DoorLeft ? n.Right - 3 : n.Left + 3;
                if (degrees[index] >= 2 && index != coreIndex)
                {
                    // Keep the complete box group away from both doorways. Both ends
                    // need a clear three-wide standing strip and a short access ladder;
                    // room function still determines the reward, not the route solver.
                    int middle = (n.Left + n.Right) / 2, box = -1, partner = -1;
                    int bestPairDistance = int.MaxValue;
                    foreach (int x in supportedCenters)
                    {
                        if (x < n.Left + 6 || x > n.Right - 6) continue;
                        if (partner < 0 && (box < 0 || Math.Abs(x - middle) < Math.Abs(box - middle))) box = x;
                        foreach (int other in supportedCenters)
                        {
                            if (other != x + 5 || other > n.Right - 6) continue;
                            int distance = Math.Abs(x + other - 2 * middle);
                            if (distance >= bestPairDistance) continue;
                            box = x; partner = other; bestPairDistance = distance;
                        }
                    }
                    if (box < 0) throw new InvalidOperationException("Maintenance through-room lacks two-sided box access");
                    available.Add(box);
                    if (partner >= 0) available.Add(partner);
                }
                else for (int x = start; x >= n.Left + 3 && x <= n.Right - 3; x += direction)
                {
                    if (!supportedCenters.Contains(x)) continue;
                    available.Add(x); x += direction * 4;
                    if (available.Count == 2) break;
                }
                if (available.Count == 0) throw new InvalidOperationException("Maintenance chamber has no intact resource floor");
                slots[index] = available;
                n.Rewards = index == coreIndex ? 0 : 1;
                bool light = false;
                for (int x = n.Left + 2; x < n.Right - 1 && !light; x++)
                for (int y = n.Floor + n.Room.Height + 1; y <= n.Roof + 1; y++)
                    if (source[y * MaintenanceCanvas.W + x] == 6
                        && source[(y - 1) * MaintenanceCanvas.W + x] == 0)
                    {
                        Entities.Add(new Entity { Id = "LifePodLight", X = x, Y = y - 1, Floor = y });
                        light = true; break;
                    }
            }
            int rewardTotal = random.Next(Math.Max(8, count + 2), Math.Min(22, (count - 1) * 2) + 1);
            var extraChoices = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
                if (i != coreIndex && slots[i].Count > 1) extraChoices.Add(i);
            for (int extra = count - 1; extra < rewardTotal && extraChoices.Count > 0; extra++)
            {
                var terminals = extraChoices.FindAll(v => degrees[v] == 1);
                int selected = terminals.Count > 0 ? terminals[random.Next(terminals.Count)]
                    : extraChoices[random.Next(extraChoices.Count)];
                int pick = extraChoices.IndexOf(selected);
                nodes[extraChoices[pick]].Rewards++;
                extraChoices.RemoveAt(pick);
            }
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                int minBox = int.MaxValue, maxBox = int.MinValue;
                for (int j = 0; j < n.Rewards; j++)
                {
                    string reward = MaintenanceReward(n.Room.Name, j);
                    int x = slots[i][j];
                    Entities.Add(new Entity { Id = reward, X = x, Y = n.Floor + 1, Floor = n.Floor });
                    if (reward != "rechargingstation") { minBox = Math.Min(minBox, x); maxBox = Math.Max(maxBox, x); }
                }
                if (degrees[i] >= 2 && minBox != int.MaxValue)
                {
                    // Tall working chambers retain a standing-height route over native
                    // solid boxes. Short inspection rungs provide the ascent explicitly.
                    Ladder(minBox - 4, n.Floor + 1, n.Floor + 5);
                    Ladder(maxBox + 4, n.Floor + 1, n.Floor + 5);
                }
            }

            ladders.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Bottom.CompareTo(b.Bottom));
            for (int i = 0; i < ladders.Count;)
            {
                int x = ladders[i].X, bottom = ladders[i].Bottom, top = ladders[i].Top;
                i++;
                while (i < ladders.Count && ladders[i].X == x && ladders[i].Bottom <= top + 1)
                { top = Math.Max(top, ladders[i].Top); i++; }
                for (int start = bottom; start <= top;)
                {
                    int end = Math.Min(top, start + 22), middle = (start + end) / 2;
                    Entities.Add(new Entity { Id = "ladder", X = x, Y = middle, Floor = start - 1,
                        LadderHeight = 2 * Math.Max(middle - start, end - middle) + 1 });
                    if (end == top) break;
                    start = end - 1;
                }
            }
            var coreNode = nodes[coreIndex];
            Entities.Add(new Entity { Id = BeaconId, X = slots[coreIndex][0],
                Y = coreNode.Floor + 1, Floor = coreNode.Floor });

            int minX = MaintenanceCanvas.W, minY = MaintenanceCanvas.H, maxX = 0, maxY = 0;
            for (int i = 0; i < source.Length; i++) if (source[i] != Keep)
            {
                int x = i % MaintenanceCanvas.W, y = i / MaintenanceCanvas.W;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
            }
            Width = maxX - minX + 1; Height = maxY - minY + 1;
            Tiles = new ushort[Width * Height]; _entrance = new bool[Tiles.Length];
            Mirrored = random.Next(2) == 1;
            for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
            {
                int xx = x + minX, yy = y + minY, destination = y * Width + (Mirrored ? Width - 1 - x : x);
                Tiles[destination] = source[yy * MaintenanceCanvas.W + xx];
                _entrance[destination] = xx == entranceX && yy >= entranceY && yy < entranceY + 8;
            }
            EntryX = entranceX + 2 - minX; EntryY = entranceY - minY;
            if (Mirrored) EntryX = Width - 1 - EntryX;
            foreach (var r in Rooms)
            {
                r.X -= minX; r.Y -= minY;
                if (Mirrored) r.X = Width - r.X - r.Width;
            }
            foreach (var e in Entities)
            {
                e.X -= minX; e.Y -= minY; e.Floor -= minY;
                if (Mirrored) e.X = Width - 1 - e.X;
            }
            for (int i = 0; i < Tiles.Length; i++) if (Tiles[i] != Keep) Footprint.Add(i);
        }

        private static string MaintenanceReward(string kind, int slot)
        {
            if (kind == "medical") return "medcrate";
            if (kind == "canteen") return "foodbox";
            if ((kind == "engineering" || kind == "reactor") && slot == 0) return "rechargingstation";
            return "containercrate";
        }
    }
}
