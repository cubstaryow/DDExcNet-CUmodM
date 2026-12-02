using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicPlanChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var templates = JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Structures/relay-rooms.json"));
        var variants = new HashSet<string>();
        for (int seed = 0; seed < 256; seed++)
        {
            var plan = new RelicPlan(templates, seed);
            var same = new RelicPlan(templates, seed);
            check(plan.Tiles.SequenceEqual(same.Tiles) && plan.Entities.Select(E).SequenceEqual(same.Entities.Select(E)), "A seed must reproduce both layout and entity sockets without Unity random state");
            variants.Add(plan.Width + ":" + plan.Height + ":" + string.Join(",", plan.Rooms.Select(r => r.Name)));
            check(plan.Width is 94 or 110 && plan.Height is 64 or 84, "Large schematics retain bounded dimensions");
            check(plan.Rooms.Count == plan.Floors * 2 && plan.Rooms.Select(r => r.Name).Distinct().Count() == 6, "Every layout contains the six functional modules");
            check(plan.Rooms.Single(r=>r.Name=="core").Y == (plan.Floors-1)*20+3, "The relay core remains on the top floor as the exploration destination");
            check(plan.Entities.Count(e => e.Id == RelicPlan.BeaconId) == 1 && plan.Entities.Last().Id == RelicPlan.BeaconId, "Only one completion/locator beacon, spawned last");
            check(plan.Entities.Count(e => e.Id == DisposableSupplyRules.Id) == 1, "Prototype reward remains exactly one weighted LoongNova item, not one per random room");
            check(plan.Entities.Count(e => e.Id is "medcrate" or "containercrate" or "foodbox") >= 4, "Ordinary room rewards use native crates");
            check(plan.Entities.Count(e => e.Id == "ladder") == 2, "Both climbing routes must exist in every layout");
            foreach (var entity in plan.Entities)
                check(entity.X >= 3 && entity.X < plan.Width - 3 && entity.Y >= 3 && entity.Y < plan.Height - 4
                    && plan.At(entity.X, entity.Floor) != 0, "Entities have an in-bounds socket with real floor support");
            foreach (var room in plan.Rooms)
            {
                bool clear = true;
                for (int x = 3; x < plan.Width - 3; x++) for (int y = room.Y; y < room.Y + 12; y++)
                    clear &= plan.At(x,y) == 0;
                check(clear, "Room templates cannot obstruct the twelve-tile-high cross-floor corridor");
            }
            foreach (int ladder in new[] { plan.LeftLadder, plan.RightLadder })
            {
                bool clear = true;
                for (int y = 3; y < plan.Height - 4; y++) for (int dx = -1; dx <= 1; dx++) clear &= plan.At(ladder + dx,y) == 0;
                check(clear, "Ladder shafts remain continuous through every floor");
                // Ladders reach every upper landing; no jump across a five-tile shaft required.
                check(ladder == 12 || ladder == plan.Width - 13, "Climbing route is within two tiles of the landing edge");
            }
            bool enclosed = true;
            for (int x = 0; x < plan.Width; x++) enclosed &= plan.At(x,0) != 0 && plan.At(x,plan.Height-1) != 0;
            for (int y = 0; y < plan.Height; y++)
                if (!plan.Entrance(0,y)) enclosed &= plan.At(0,y) != 0 && plan.At(plan.Width-1,y) != 0;
            check(enclosed, "The load-bearing envelope has no holes other than the planned entrances");
            check(plan.Fits(16,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(15,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,15,plan.Width+32,plan.Height+32)
                && !plan.Fits(17,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,17,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,16,50,50), "All four map edges retain a sixteen-tile setback; undersized worlds refuse placement");
        }
        check(variants.Count > 150, "Room order, width and floor count produce genuinely different layouts");
        // Together uses ReliableUnordered block messages. Delivery in reverse order must be harmless.
        var large = new RelicPlan(templates, 17);
        var changes = new List<(int Index, ushort Tile)>();
        for (int phase = 0; phase < 3; phase++)
        for (int start = 0; start < large.Tiles.Length; start += RelicPlan.CellsPerFrame)
            large.WriteFrame(phase,start,(x,y,tile) => changes.Add((y*large.Width+x,tile)));
        var client = Enumerable.Repeat((ushort)14,large.Tiles.Length).ToArray();
        foreach (var change in changes.AsEnumerable().Reverse()) client[change.Index] = change.Tile;
        check(changes.Count == large.Tiles.Length && changes.Select(c=>c.Index).Distinct().Count() == changes.Count
            && client.SequenceEqual(large.Tiles), "Out-of-order delivery cannot reopen walls or reclose entrances: each cell is assigned once");
    }
    private static string E(RelicPlan.Entity e) => e.Id + ":" + e.X + ":" + e.Y + ":" + e.LadderHeight;
}
