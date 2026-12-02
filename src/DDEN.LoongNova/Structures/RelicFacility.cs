using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class RelicFacility : MonoBehaviour
    {
        private JObject _templates;
        private bool _busy;

        internal void Register()
        {
            using (var stream = ContentResources.Open(typeof(RelicFacility).Assembly, "Structures/relay-rooms.json"))
            using (var reader = new StreamReader(stream)) _templates = JObject.Parse(reader.ReadToEnd());
            // A normal CCL building provides persistence, late-join synchronization and a unique scan identity.
            // It has no scripted loot, artificial ticking or independent networking protocol.
            BuildingEntityRegistry.Register(RelicPlan.BeaconId, new CustomBuildingEntityDefinition
            {
                Name = Registration.Text("relicRelayName"), Description = Registration.Text("relicRelayDescription"),
                RenderReferenceId = "rechargingstation", Sprite = Resources.Load<GameObject>("rechargingstation").GetComponent<SpriteRenderer>().sprite,
                RequireGround = false, ColliderIsTrigger = true, CantHit = true, Health = 10000,
                RandomFlip = false, SpawnMinPerChunk = 0, SpawnMaxPerChunk = 0,
                Components = new[] { typeof(RelicBeacon) },
                ConfigurePrefab = obj => obj.GetComponent<BuildingEntity>().indestructible = true
            });
            ConsoleCommandRegistry.Register("dden-relic", Registration.Text("relicRelayCommand"), args =>
            {
                if (_busy) { Alert("relicRelayBusy"); return; }
                if (Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady)) { Alert("relicHostOnly"); return; }
                var world = WorldGeneration.world;
                var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (world == null || !world.worldExists || world.generatingWorld || body == null || !body.conscious)
                { Alert("jiahaoNeedsPlayer"); return; }
                int seed = UnityEngine.Random.Range(0, int.MaxValue);
                if (args.Length > 1 && !int.TryParse(args[1], out seed)) { Alert("relicRelayCommand"); return; }
                var plan = new RelicPlan(_templates, seed);
                _busy = true;
                StartCoroutine(Guarded(Build(world, body, plan)));
            });
        }

        private IEnumerator Guarded(IEnumerator work)
        {
            try
            {
                while (true)
                {
                    bool next;
                    try { next = work.MoveNext(); }
                    catch (Exception error)
                    {
                        LoongNovaPlugin.Log.Exception(error, "Relay station placement");
                        Alert("relicFailed"); yield break;
                    }
                    if (!next) yield break;
                    yield return work.Current;
                }
            }
            finally { (work as IDisposable)?.Dispose(); _busy = false; }
        }

        private IEnumerator Build(WorldGeneration world, Body body, RelicPlan plan)
        {
            bool network = Mp.IsRunning; int layer = world.biomeDepth;
            Func<bool> current = () => body != null && world != null && world == WorldGeneration.world && world.worldExists
                && !world.generatingWorld && world.biomeDepth == layer && network == Mp.IsRunning
                && (!network || Mp.IsServer && Mp.CoreReady);
            RelicBeacon.CheckNetwork();
            // Resolve every resource before any terrain edits; native crates retain native rewards and opening behavior.
            foreach (var entity in plan.Entities)
            {
                var prefab = CustomInstantiate.ResolvePrefab(entity.Id);
                if (prefab == null) throw new InvalidOperationException("Missing relay resource: " + entity.Id);
                if (entity.Id == "ladder" && prefab.GetComponent<Climbable>() == null)
                    throw new InvalidOperationException("Native ladder has no Climbable");
            }
            var origin = world.WorldToBlockPos(body.transform.position);
            Vector2Int corner = default;
            bool found = false;
            // One snapshot for a user-requested generation, never a repeating world scan.
            var buildings = UnityEngine.Object.FindObjectsByType<BuildingEntity>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (int vertical in new[] { -3, -23, 17 })
            foreach (int side in new[] { 1, -1 })
            {
                if (found) break;
                int x = side > 0 ? origin.x + 20 : origin.x - plan.Width - 20;
                int y = Mathf.Clamp(origin.y + vertical, RelicPlan.Margin, (int)world.height - plan.Height - RelicPlan.Margin);
                if (!plan.Fits(x, y, (int)world.width, (int)world.height)) continue;
                bool clear = true;
                foreach (var building in buildings)
                {
                    if (building == null) continue;
                    var support = building.blockPlacedOn;
                    if (support.x >= x - 4 && support.x < x + plan.Width + 4 && support.y >= y - 4 && support.y < y + plan.Height + 4)
                    { clear = false; break; }
                }
                if (!clear) continue;
                // Do not excavate beneath existing traps, structures, players or dropped possessions.
                var min = world.BlockToWorldPos(new Vector2Int(x - 8, y - 8));
                var max = world.BlockToWorldPos(new Vector2Int(x + plan.Width + 8, y + plan.Height + 8));
                foreach (var hit in Physics2D.OverlapAreaAll(min, max))
                    if (hit.GetComponentInParent<Body>() != null || hit.GetComponentInParent<BuildingEntity>() != null || hit.GetComponentInParent<Item>() != null)
                    { clear = false; break; }
                if (!clear) continue;
                for (int i = 0; i < plan.Tiles.Length; i++)
                {
                    if (!current()) yield break;
                    var cell = new Vector2Int(x + i % plan.Width, y + i / plan.Width);
                    if (world.GetBlock(cell) == 14 || FluidManager.main != null && FluidManager.main.GetLiquid(cell) != 0)
                    { clear = false; break; }
                    if (i % 512 == 511) yield return null;
                }
                if (clear) { corner = new Vector2Int(x, y); found = true; }
            }
            if (!found) { Alert("relicRelayNoRoom"); yield break; }
            if (!current()) yield break;
            Alert("relicRelayBuilding");
            // Pass 0 installs the final support shell.
            // Pass 1 carves rooms. Pass 2 opens entrances only after all native entities are placed.
            // Every cell has exactly one final write: native reliable-unordered packets cannot undo a newer phase.
            for (int phase = 0; phase < 2; phase++)
            for (int start = 0; start < plan.Tiles.Length; start += RelicPlan.CellsPerFrame)
            {
                if (!current()) yield break;
                RelicPlacementBatch.Begin(world);
                try
                {
                    plan.WriteFrame(phase, start, (x,y,target) =>
                    {
                        var cell = corner + new Vector2Int(x, y);
                        if (world.GetBlock(cell) != target) world.SetBlock(cell, target);
                    });
                }
                finally { RelicPlacementBatch.End(); }
                yield return null;
            }
            int spawned = 0;
            // Beacon is last: a station is not advertised until terrain and rewards exist.
            foreach (var entry in plan.Entities)
            {
                if (entry.Id == RelicPlan.BeaconId) continue;
                if (!current()) yield break;
                Spawn(world, corner, entry);
                if (++spawned % 2 == 0) yield return null;
            }
            if (!current()) yield break;
            for (int start = 0; start < plan.Width * 15; start += RelicPlan.CellsPerFrame)
            {
                if (!current()) yield break;
                RelicPlacementBatch.Begin(world);
                try
                {
                    plan.WriteFrame(2, start, (x,y,target) =>
                    {
                        var cell = corner + new Vector2Int(x,y);
                        if (world.GetBlock(cell) != target) world.SetBlock(cell,target);
                    });
                }
                finally { RelicPlacementBatch.End(); }
                yield return null;
            }
            if (!current()) yield break;
            Spawn(world, corner, plan.Entities[plan.Entities.Count - 1]);
            LoongNovaPlugin.Log.Info("Relay station seed=" + plan.Seed + " size=" + plan.Width + "x" + plan.Height + " corner=" + corner);
            Alert("relicRelayPlaced");
        }

        private static void Spawn(WorldGeneration world, Vector2Int corner, RelicPlan.Entity entry)
        {
            Vector2 position = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Y));
            var made = CustomInstantiate.InstantiateReturn(entry.Id, position, Quaternion.identity, 1);
            if (made == null) throw new InvalidOperationException("Relay entity creation failed: " + entry.Id);
            var building = made.GetComponent<BuildingEntity>();
            if (building != null) building.blockPlacedOn = corner + new Vector2Int(entry.X, entry.Floor);
            if (entry.Id == "ladder")
            {
                var sprite = made.GetComponent<SpriteRenderer>();
                sprite.drawMode = SpriteDrawMode.Tiled; sprite.size = new Vector2(1.5f, entry.LadderHeight);
                var climb = made.GetComponent<Climbable>();
                climb.autoSet = false; climb.localPoints = false;
                climb.points = new List<Vector2> { position + Vector2.down * entry.LadderHeight / 2, position + Vector2.up * entry.LadderHeight / 2 };
                climb.CalculateTotalLength();
                var collider = made.GetComponent<BoxCollider2D>();
                if (collider != null) collider.size = new Vector2(1.5f, entry.LadderHeight);
                if (building != null) building.requireGround = false;
            }
            else if (entry.Id == "lightbulb")
            {
                if (building != null) building.requireGround = false;
            }
            else
            {
                var sprite = made.GetComponentInChildren<SpriteRenderer>();
                if (sprite != null)
                {
                    float surface = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Floor)).y + 0.55f;
                    made.transform.position += Vector3.up * (surface - sprite.bounds.min.y);
                }
            }
        }
        private static void Alert(string key) { if (ConsoleScript.instance != null) ConsoleScript.instance.Alert(Registration.Text(key)); }
    }
}
