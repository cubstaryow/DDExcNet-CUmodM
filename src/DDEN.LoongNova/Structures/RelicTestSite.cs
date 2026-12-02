using System;
using System.IO;
using CUCoreLib.Registries;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class RelicTestSite
    {
        internal const string Id = "dden.loongnova.relic-test-site";
        internal const int Width = 18, Height = 12;
        private static float _next;
        internal static void Register()
        {
            using (var stream = ContentResources.Open(typeof(RelicTestSite).Assembly, "Structures/relic-test-site.json"))
            using (var reader = new StreamReader(stream))
                if (!StructureRegistry.RegisterFromJson(Id, reader.ReadToEnd(), "LoongNova test site"))
                    throw new InvalidOperationException("Relic test structure registration failed");
            ConsoleCommandRegistry.Register("dden-relic-test", Registration.Text("relicTestCommand"), args => Place());
        }
        private static void Place()
        {
            if (Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady)) { Alert("relicHostOnly"); return; }
            var world = WorldGeneration.world;
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (world == null || !world.worldExists || body == null || !body.conscious) { Alert("jiahaoNeedsPlayer"); return; }
            if (Time.unscaledTime < _next) return;
            var center = world.WorldToBlockPos((Vector2)body.transform.position + new Vector2(24, 5));
            int left = center.x - Width / 2, bottom = center.y - Height / 2;
            if (left < 1 || bottom < 1 || left + Width >= world.width || bottom + Height >= world.height)
            { Alert("relicNoRoom"); return; }
            for (int x = left; x < left + Width; x++)
            for (int y = bottom; y < bottom + Height; y++)
                if (world.GetBlock(new Vector2Int(x,y)) == 14) { Alert("relicNoRoom"); return; }
            // Test placement intentionally replaces terrain, but never an occupied facility/player.
            var min = world.BlockToWorldPos(new Vector2Int(left, bottom));
            var max = world.BlockToWorldPos(new Vector2Int(left + Width, bottom + Height));
            foreach (var hit in Physics2D.OverlapAreaAll(min, max))
                if (hit.GetComponentInParent<Body>() != null || hit.GetComponentInParent<BuildingEntity>() != null)
                { Alert("relicNoRoom"); return; }
            _next = Time.unscaledTime + 2;
            bool placed = false;
            try
            {
                RelicPlacementBatch.Begin(world);
                try { placed = StructureRegistry.Place(Id, world.BlockToWorldPos(center)); }
                finally { RelicPlacementBatch.End(); }
            }
            catch (Exception error) { placed = false; LoongNovaPlugin.Log.Warn("Relic test placement: " + error.GetBaseException().Message); }
            Alert(placed ? "relicPlaced" : "relicFailed");
        }
        private static void Alert(string key) { if (ConsoleScript.instance != null) ConsoleScript.instance.Alert(Registration.Text(key)); }
    }
}
