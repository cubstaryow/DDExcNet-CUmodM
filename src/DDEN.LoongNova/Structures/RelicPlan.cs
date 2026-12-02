using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    // Pure, seeded schematic assembly. Coordinates are bottom-up, like the game's tile grid.
    internal sealed class RelicPlan
    {
        internal const string BeaconId = "dden.loongnova.relay-beacon";
        internal const int Margin = 16, CellsPerFrame = 96;
        internal sealed class Entity
        {
            internal string Id;
            internal int X, Y, Floor;
            internal float LadderHeight;
        }
        internal sealed class Room { internal string Name; internal int X, Y, Width; }
        internal readonly int Width, Height, Floors, Seed;
        internal readonly ushort[] Tiles;
        internal readonly List<Entity> Entities = new List<Entity>();
        internal readonly List<Room> Rooms = new List<Room>();
        internal readonly int LeftLadder = 12;
        internal int RightLadder => Width - 13;
        internal ushort At(int x, int y) => Tiles[y * Width + x];
        internal bool Entrance(int x, int y) => y >= 3 && y < 15 && (x < 3 || x >= Width - 3);
        internal bool Fits(int x, int y, int mapWidth, int mapHeight) =>
            x >= Margin && y >= Margin && (long)x + Width + Margin <= mapWidth && (long)y + Height + Margin <= mapHeight;

        internal void WriteFrame(int phase, int start, Action<int,int,ushort> write)
        {
            if (phase < 0 || phase > 2 || start < 0) throw new ArgumentOutOfRangeException();
            int end = Math.Min(Tiles.Length, start + CellsPerFrame);
            for (int i = start; i < end; i++)
            {
                int x = i % Width, y = i / Width;
                int targetPhase = Entrance(x,y) ? 2 : Tiles[i] == 0 ? 1 : 0;
                if (phase == targetPhase) write(x,y,Tiles[i]);
            }
        }

        internal RelicPlan(JObject templates, int seed)
        {
            Seed = seed;
            var random = new Random(seed);
            int roomWidth = random.Next(2) == 0 ? 32 : 40;
            Floors = random.Next(2) + 3;
            Width = roomWidth * 2 + 30; Height = Floors * 20 + 4;
            Tiles = new ushort[Width * Height];
            Fill(0, 0, Width, 3, 6);
            Fill(0, Height - 4, Width, 4, 6);
            Fill(0, 3, 3, Height - 7, 5); Fill(Width - 3, 3, 3, Height - 7, 5);
            for (int floor = 0; floor < Floors; floor++)
            {
                int y = floor * 20;
                if (floor > 0) Fill(14, y, Width - 28, 3, 6);
                // Doorways retain twelve tiles of headroom on every floor.
                Fill(14 + roomWidth, y + 15, 2, 5, 5);
                Fill(14 + roomWidth, y + 17, 2, 2, 7);
                // Window bands vary without weakening the continuous outer shell.
                int window = random.Next(2) == 0 ? 15 : 16;
                Fill(1, y + window, 1, 3, 7); Fill(Width - 2, y + window, 1, 3, 7);
            }
            Fill(0, 3, 3, 12, 0); Fill(Width - 3, 3, 3, 12, 0);
            var definitions = (JArray)templates["rooms"];
            if (definitions == null || definitions.Count != 6) throw new FormatException("Six relay room templates required");
            var order = new List<int> { 0, 1, 2, 3, 4, 5 };
            for (int i = order.Count - 1; i > 0; i--) { int j = random.Next(i + 1); int v = order[i]; order[i] = order[j]; order[j] = v; }
            while (order.Count < Floors * 2) order.Add(random.Next(4));
            // Keep an exploration destination upstairs while the remaining room modules move freely.
            int coreIndex = order.IndexOf(5), coreSlot = (Floors - 1) * 2 + random.Next(2);
            int displaced = order[coreSlot]; order[coreSlot] = 5; order[coreIndex] = displaced;
            for (int slot = 0; slot < order.Count; slot++)
            {
                var definition = (JObject)definitions[order[slot]];
                int x = slot % 2 == 0 ? 14 : 16 + roomWidth;
                int y = slot / 2 * 20 + 3;
                bool mirror = random.Next(2) == 0;
                Rooms.Add(new Room { Name = (string)definition["name"], X = x, Y = y, Width = roomWidth });
                // Templates use a 32x17 module; wider rooms receive symmetric margins.
                int inset = (roomWidth - 32) / 2;
                foreach (var panel in (JArray)definition["panels"])
                {
                    int px = (int)panel[0], py = (int)panel[1], w = (int)panel[2], h = (int)panel[3];
                    if (px < 0 || px + w > 32 || py < 12 || py + h > 17) throw new FormatException("Panel obstructs room passage");
                    Fill(x + inset + (mirror ? 32 - px - w : px), y + py, w, h, (ushort)(int)panel[4]);
                }
                foreach (var entry in (JArray)definition["entities"])
                {
                    int px = (int)entry["x"];
                    if (px < 4 || px > 27) throw new FormatException("Room entity outside safe bay");
                    Entities.Add(new Entity { Id = (string)entry["id"], X = x + inset + (mirror ? 31 - px : px), Y = y, Floor = y - 1 });
                }
                Entities.Add(new Entity { Id = "lightbulb", X = x + roomWidth / 2, Y = y + 10, Floor = y - 1 });
            }
            // Two continuous native ladders give a loop route even with no flight equipment.
            foreach (int x in new[] { LeftLadder, RightLadder })
                Entities.Add(new Entity { Id = "ladder", X = x, Y = (Height - 4) / 2 + 1, Floor = 2, LadderHeight = Height - 8 });
            Entities.Add(new Entity { Id = BeaconId, X = 5, Y = 4, Floor = 2 });
        }
        private void Fill(int x, int y, int width, int height, ushort tile)
        {
            for (int yy = y; yy < y + height; yy++) for (int xx = x; xx < x + width; xx++) Tiles[yy * Width + xx] = tile;
        }
    }
}
