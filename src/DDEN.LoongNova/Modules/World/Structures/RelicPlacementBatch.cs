using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    // Scope covers one explicit structure-placement frame. Ordinary world edits are untouched.
    [HarmonyPatch]
    internal static class RelicPlacementBatch
    {
        private static WorldGeneration _world;
        private static readonly HashSet<Vector2Int> Chunks = new HashSet<Vector2Int>();
        private static int _changed;
        internal static void Begin(WorldGeneration world)
        {
            if (_world != null) throw new InvalidOperationException("Nested relic placement");
            UtilityNativeSync.FlushBlocks();
            Chunks.Clear(); _changed = 0; _world = world;
        }
        internal static void End()
        {
            var world = _world; _world = null;
            if (world == null) return;
            try { foreach (var chunk in Chunks) world.UpdateChunk(chunk); }
            finally { Chunks.Clear(); UtilityNativeSync.FlushBlocks(); }
        }
        [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.UpdateChunk)), HarmonyPrefix]
        private static bool Defer(WorldGeneration __instance, Vector2Int chunk)
        {
            if (_world == null || __instance != _world) return true;
            Chunks.Add(chunk); return false;
        }
        [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.SetBlock), new[] { typeof(Vector2Int), typeof(ushort) }), HarmonyPostfix]
        private static void Flush(WorldGeneration __instance)
        {
            // Together's normal queue holds 96 entries. Flush well before it can overflow.
            if (_world != null && __instance == _world && ++_changed % 32 == 0) UtilityNativeSync.FlushBlocks();
        }
    }
}
