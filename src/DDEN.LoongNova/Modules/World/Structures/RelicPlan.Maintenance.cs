using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal sealed partial class RelicPlan
    {
        internal bool IsMaintenance { get; }
        internal int MaintenanceModuleCount => IsMaintenance ? Rooms.Count : 0;
        // Final, cropped planning coordinates. Clients receive the existing tile manifest.
        internal int MaintenanceShaftX { get; private set; }
        internal int MaintenanceShaftBottom { get; private set; }
        internal int MaintenanceShaftTop { get; private set; }
        internal int MaintenanceHallY { get; private set; }
        internal int MaintenanceHallHeight => 9;
        internal int MaintenanceDoorHeight => 6;
        internal int MaintenanceHallLeft { get; private set; }
        internal int MaintenanceHallRight { get; private set; }
        internal int MaintenanceEntranceLeft { get; private set; }
        internal int MaintenanceEntranceRight { get; private set; }
        internal sealed class MaintenanceDoor { internal int RoomIndex, X, Y; }
        internal readonly List<MaintenanceDoor> MaintenanceDoors = new List<MaintenanceDoor>();

        // The command and the separate per-layer facility roll share this exact plan.
        internal static RelicPlan Maintenance(int seed) => new RelicPlan(seed, true);

        private sealed class MaintenanceBay
        {
            internal int Left, Right, Floor;
            internal bool LeftOfShaft;
            internal Room Room;
        }

        private sealed class MaintenanceCanvas
        {
            internal const int W = 128, H = 96;
            private readonly bool[] _inside = new bool[W * H], _air = new bool[W * H];
            internal void Cell(int x, int y, bool air)
            {
                if (x < 0 || x >= W || y < 0 || y >= H)
                    throw new InvalidOperationException("Maintenance module exceeds its canvas");
                int i = y * W + x;
                _inside[i] = true;
                _air[i] |= air;
            }
            internal void Rect(int left, int floor, int right, int roof)
            {
                for (int y = floor; y <= roof; y++)
                for (int x = left; x <= right; x++)
                    Cell(x, y, x > left && x < right && y > floor && y < roof);
            }
            internal ushort[] Finish()
            {
                var result = new ushort[_inside.Length];
                for (int i = 0; i < result.Length; i++)
                    result[i] = !_inside[i] ? Keep : _air[i] ? (ushort)0 : (ushort)6;
                return result;
            }
        }

        private RelicPlan(int seed, bool maintenance)
        {
            Seed = seed;
            IsMaintenance = maintenance;
            var random = new Random(seed);
            int count = random.Next(6, 16), rows = (count + 1) / 2;
            // One cross, not an upper service corridor for every room. Its seam varies.
            int split = random.Next(1, rows), shaftX = 36, hallFloor = 0;
            int missingSide = random.Next(2), missingRow = rows - 1;
            // One facade per wing. Only the optional top bay may step back.
            int leftWidth = random.Next(19, 24), rightWidth = random.Next(19, 24);
            int coreIndex = random.Next(count);
            // Exactly one rest chamber per facility, never the core bay.
            int restIndex = random.Next(count);
            if (restIndex == coreIndex) restIndex = (restIndex + 1) % count;
            var bays = new List<MaintenanceBay>();
            var kinds = new[] { "medical", "stores", "canteen", "engineering", "archive", "reactor",
                "ore", "capsule", "trader", "airdrop" };
            // Retain useful variety even in six-room stations.
            for (int i = kinds.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1); string swap = kinds[i]; kinds[i] = kinds[j]; kinds[j] = swap;
            }
            int kindOffset = random.Next(kinds.Length);
            int nextFloor = 1;
            for (int row = 0; row < rows; row++)
            {
                if (row == split) { hallFloor = nextFloor; nextFloor += 10; }
                for (int side = 0; side < 2; side++)
                {
                    if ((count & 1) != 0 && row == missingRow && side == missingSide) continue;
                    int width = side == 0 ? leftWidth : rightWidth;
                    int floor = nextFloor;
                    bool left = side == 0, core = bays.Count == coreIndex;
                    bool rest = !core && bays.Count == restIndex;
                    int near = left ? shaftX - 2 : shaftX + 2;
                    var room = new Room { Name = core ? "core" : rest ? "rest" : kinds[(bays.Count + kindOffset) % kinds.Length],
                        X = left ? near - width : near + 1, Y = floor + 1, Width = width, Height = 9,
                        Damaged = !core && random.NextDouble() < 0.2 };
                    var bay = new MaintenanceBay { Left = room.X - 1, Right = room.X + width,
                        Floor = floor, LeftOfShaft = left, Room = room };
                    bays.Add(bay); Rooms.Add(room);
                    MaintenanceDoors.Add(new MaintenanceDoor { RoomIndex = Rooms.Count - 1,
                        X = left ? bay.Right - 1 : bay.Left + 1, Y = floor + 1 });
                }
                nextFloor += 10;
            }

            int minRoomX = MaintenanceCanvas.W, maxRoomX = 0;
            foreach (var bay in bays) { minRoomX = Math.Min(minRoomX, bay.Left); maxRoomX = Math.Max(maxRoomX, bay.Right); }
            int hallLeft = minRoomX, hallRight = maxRoomX;
            int bottomFloor = bays[0].Floor, topRoof = nextFloor;
            var canvas = new MaintenanceCanvas();
            canvas.Rect(hallLeft, hallFloor, hallRight, hallFloor + 10);
            canvas.Rect(shaftX - 2, bottomFloor, shaftX + 2, topRoof);
            foreach (var bay in bays)
            {
                canvas.Rect(bay.Left, bay.Floor, bay.Right, bay.Floor + bay.Room.Height + 1);
                int doorWall = bay.LeftOfShaft ? bay.Right : bay.Left;
                // Solid lintels leave exactly six clear tiles at every bay doorway.
                for (int y = bay.Floor + 1; y <= bay.Floor + MaintenanceDoorHeight; y++) canvas.Cell(doorWall, y, true);
            }
            // Both exterior portals have a two-tile projecting lintel and a matching
            // supported apron. The portal air is opened only in the final write phase.
            foreach (int side in new[] { -1, 1 })
            {
                int face = side < 0 ? hallLeft : hallRight;
                for (int offset = 0; offset <= 2; offset++)
                {
                    int x = face + side * offset;
                    canvas.Cell(x, hallFloor, false);
                    for (int y = hallFloor + 1; y <= hallFloor + MaintenanceDoorHeight; y++) canvas.Cell(x, y, true);
                    for (int y = hallFloor + MaintenanceDoorHeight + 1; y <= hallFloor + MaintenanceDoorHeight + 2; y++) canvas.Cell(x, y, false);
                }
            }
            var source = canvas.Finish();

            foreach (var bay in bays)
            {
                // Do not damage a floor that supports another room or its fixtures.
                int roof = bay.Floor + bay.Room.Height + 1;
                int window = bay.LeftOfShaft ? bay.Left + 6 : bay.Right - 8;
                // Capsules embed half a tile into each slab; keep their roof intact.
                for (int x = window; bay.Room.Name != "capsule" && x < window + 3; x++)
                {
                    int at = roof * MaintenanceCanvas.W + x;
                    if (source[at] == 6 && (roof + 1 >= MaintenanceCanvas.H || source[at + MaintenanceCanvas.W] == Keep))
                        source[at] = bay.Room.Damaged && x < window + 2 ? (ushort)0 : (ushort)7;
                }
                // Lamps sit on the door side, clear of tall stacked medical boxes.
                int lampX = bay.LeftOfShaft ? bay.Right - 4 : bay.Left + 4;
                Entities.Add(new Entity { Id = "LifePodLight", X = lampX, Y = roof - 1, Floor = roof });
                if (bay.Room.Name == "core") continue;
                int FromWall(int offset) => bay.LeftOfShaft ? bay.Left + offset : bay.Right - offset;
                if (bay.Room.Name == "ore")
                {
                    // A seven-square debris reserve, nine copper tiles and six titanium
                    // tiles step down toward the door, leaving at least six clear tiles.
                    for (int column = 0; column < 13; column++)
                    {
                        int height = column < 7 ? 7 : column < 10 ? 3 : 2;
                        ushort ore = column < 7 ? (ushort)3 : column < 10 ? (ushort)34 : (ushort)35;
                        for (int y = bay.Floor + 1; y <= bay.Floor + height; y++)
                            source[y * MaintenanceCanvas.W + FromWall(column + 1)] = ore;
                    }
                }
                else if (bay.Room.Name == "capsule")
                {
                    // Native 5x10 capsules embed half a tile into the floor and roof
                    // of the nine-high bay, without protruding into the adjoining bays.
                    for (int i = 0; i < 2; i++)
                        Entities.Add(new Entity { Id = "dropcapsule", X = FromWall(4 + 6 * i),
                            Y = bay.Floor + 1, Floor = bay.Floor, Rotation = 0, Elevation = -0.55f });
                }
                else if (bay.Room.Name == "trader")
                {
                    int traders = random.Next(1, 3);
                    for (int i = 0; i < traders; i++)
                        Entities.Add(new Entity { Id = "trader" + random.Next(1, 4), X = FromWall(5 + 8 * i),
                            Y = bay.Floor + 1, Floor = bay.Floor });
                }
                else if (bay.Room.Name == "airdrop")
                {
                    // These are native merchant-free drop supply chests, not traders.
                    int chests = random.Next(3, 5);
                    for (int i = 0; i < chests; i++)
                        Entities.Add(new Entity { Id = "lifepodchest", X = FromWall(3 + 4 * i),
                            Y = bay.Floor + 1, Floor = bay.Floor });
                }
                else if (bay.Room.Name == "rest")
                {
                    // Native RestSpot pattern: two rubber layers, the only block whose
                    // BlockInfo.sleep is Good. The lower layer is this chamber's own floor
                    // slab; the upper one is a raised pad that stops three columns short of
                    // the doorway, so the six-high door keeps a flat three-wide landing.
                    for (int offset = 1; offset <= bay.Room.Width; offset++)
                    {
                        int x = FromWall(offset);
                        source[bay.Floor * MaintenanceCanvas.W + x] = RelicPlan.Rubber;
                        if (offset <= bay.Room.Width - 3)
                            source[(bay.Floor + 1) * MaintenanceCanvas.W + x] = RelicPlan.Rubber;
                    }
                }
                else
                {
                    string reward = MaintenanceReward(bay.Room.Name);
                    int spacing = reward == "medcrate" ? 5 : reward == "containercrate" ? 4 : 3;
                    float height = reward == "medcrate" ? 4 : reward == "containercrate" ? 3 : 1.625f;
                    int crates = random.Next(3, 7), bottom = (crates + 1) / 2;
                    // Three to six boxes use at most three columns and two tiers.
                    // Elevation is relative to the shared supporting floor; native
                    // rigidbodies settle the quarter-tile gap after spawning.
                    for (int i = 0; i < crates; i++)
                        Entities.Add(new Entity { Id = reward, X = FromWall(3 + spacing * (i % bottom)),
                            Y = bay.Floor + 1, Floor = bay.Floor, Elevation = i < bottom ? 0 : height + 0.25f });
                }
            }
            foreach (int x in new[] { hallLeft + 3, hallRight - 3 })
                Entities.Add(new Entity { Id = "LifePodLight", X = x, Y = hallFloor + 9, Floor = hallFloor + 10 });
            // A low, openable food-cache cluster on one side of the hall. Both gates
            // and the shaft remain clear; no crate-specific ladder is ever created.
            bool hallCacheLeft = random.Next(2) == 0;
            for (int i = 0; i < 2; i++)
                Entities.Add(new Entity { Id = "foodbox", X = hallCacheLeft ? hallLeft + 6 + 3 * i : hallRight - 6 - 3 * i,
                    Y = hallFloor + 1, Floor = hallFloor });

            // Every segment is in this one shaft and stops at the outermost real bays.
            int ladderTop = topRoof - 2;
            for (int start = bottomFloor + 1; start <= ladderTop;)
            {
                int end = Math.Min(ladderTop, start + 22), middle = (start + end) / 2;
                Entities.Add(new Entity { Id = "ladder", X = shaftX, Y = middle, Floor = start - 1,
                    LadderHeight = 2 * Math.Max(middle - start, end - middle) + 1 });
                if (end == ladderTop) break;
                start = end - 1;
            }
            var coreBay = bays[coreIndex];
            if (random.Next(2) == 0)
                Entities.Add(new Entity { Id = "rechargingstation",
                    X = coreBay.LeftOfShaft ? coreBay.Left + 10 : coreBay.Right - 10,
                    Y = coreBay.Floor + 1, Floor = coreBay.Floor });
            Entities.Add(new Entity { Id = BeaconId,
                X = coreBay.LeftOfShaft ? coreBay.Left + 4 : coreBay.Right - 4,
                Y = coreBay.Floor + 1, Floor = coreBay.Floor });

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
                _entrance[destination] = (xx <= hallLeft || xx >= hallRight)
                    && yy > hallFloor && yy <= hallFloor + MaintenanceDoorHeight;
            }
            EntryX = hallLeft - 1 - minX; EntryY = hallFloor + 1 - minY;
            MaintenanceShaftX = shaftX - minX;
            MaintenanceShaftBottom = bottomFloor + 1 - minY;
            MaintenanceShaftTop = topRoof - 1 - minY;
            MaintenanceHallY = hallFloor + 1 - minY;
            MaintenanceHallLeft = hallLeft + 1 - minX;
            MaintenanceHallRight = hallRight - 1 - minX;
            MaintenanceEntranceLeft = hallLeft - 2 - minX;
            MaintenanceEntranceRight = hallRight + 2 - minX;
            if (Mirrored)
            {
                EntryX = Width - 1 - EntryX; MaintenanceShaftX = Width - 1 - MaintenanceShaftX;
                int left = MaintenanceHallLeft;
                MaintenanceHallLeft = Width - 1 - MaintenanceHallRight;
                MaintenanceHallRight = Width - 1 - left;
                left = MaintenanceEntranceLeft;
                MaintenanceEntranceLeft = Width - 1 - MaintenanceEntranceRight;
                MaintenanceEntranceRight = Width - 1 - left;
            }
            foreach (var room in Rooms)
            {
                room.X -= minX; room.Y -= minY;
                if (Mirrored) room.X = Width - room.X - room.Width;
            }
            foreach (var door in MaintenanceDoors)
            {
                door.X -= minX; door.Y -= minY;
                if (Mirrored) door.X = Width - 1 - door.X;
            }
            foreach (var e in Entities)
            {
                e.X -= minX; e.Y -= minY; e.Floor -= minY;
                if (Mirrored) e.X = Width - 1 - e.X;
            }
            for (int i = 0; i < Tiles.Length; i++) if (Tiles[i] != Keep) Footprint.Add(i);
        }

        private static string MaintenanceReward(string kind)
            => kind == "medical" ? "medcrate" : kind == "canteen" ? "foodbox" : "containercrate";
    }
}
