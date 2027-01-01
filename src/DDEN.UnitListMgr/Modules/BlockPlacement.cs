using UnityEngine;

namespace DDEN.UnitListMgr
{
    internal static class BlockPlacement
    {
        internal static bool Target(WorldGeneration world, Vector2 point, ushort id, out Vector2Int cell)
        {
            cell = default;
            if (world == null || !world.worldExists || world.generatingWorld || !BlockRules.Allowed(id)
                || world.tiles == null || id >= world.tiles.Length || world.tiles[id] == null
                || !SpawnRules.Finite(point.x) || !SpawnRules.Finite(point.y)) return false;
            // SetBlock clamps invalid positions to the map edge. Reject them before writing.
            cell = world.WorldToBlockPos(point);
            if (!BlockRules.InBounds(cell.x, cell.y, world.width, world.height) || world.GetBlock(cell) != 0)
                return false;
            return Physics2D.OverlapBox(world.BlockToWorldPos(cell), new Vector2(.96f, .96f), 0f) == null;
        }
    }
}
