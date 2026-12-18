using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
        /// <summary>原版在 <c>biomeDepth == 11</c> 生成结局实验室（<c>WorldGeneration</c> 的 <c>Special/EndLab</c> 分支），
        /// 自动生成跳过该层以免抢占/覆盖结局区域；手动命令 <c>dden-maintenance</c> 不受影响。</summary>
        private const int EndLabDepth = 11;

        private JObject _templates;
        private bool _busy;
        private readonly RelicLayerLease _layerLease=new RelicLayerLease();
        private object _observedBlocks;
        private WorldGeneration _observedWorld;
        private int _observedLayer=int.MinValue;
        private float _checkAt,_readyAt;

        private void Update()
        {
            if(_templates==null || _busy || Time.unscaledTime<_checkAt)return;
            _checkAt=Time.unscaledTime+0.5f;
            if(Mp.IsRunning&&(!Mp.IsServer||!Mp.CoreReady))return;
            var world=WorldGeneration.world;
            if(world==null||!world.worldExists||world.generatingWorld||(Reflect.GetInstance(world,"doingRegen") is bool regenerating && regenerating)||world.biomeOverride!=WorldGeneration.OverrideSceneType.None)
            { _readyAt=Time.unscaledTime+1;return; }
            var blocks=Reflect.GetInstance(world,"worldBlocks");
            if(blocks==null)return;
            if(world!=_observedWorld||!ReferenceEquals(blocks,_observedBlocks)||world.biomeDepth!=_observedLayer)
            { _observedWorld=world;_observedBlocks=blocks;_observedLayer=world.biomeDepth;_readyAt=Time.unscaledTime+1;return; }
            if(world.biomeDepth>=EndLabDepth)return;
            if(Time.unscaledTime<_readyAt||!_layerLease.Claim(blocks,world.biomeDepth))return;
            LoongNovaPlugin.Log.Info("Automatic relay starting layer="+world.biomeDepth);
            _busy=true;StartCoroutine(Guarded(GenerateLayer(world,blocks)));
        }

        private IEnumerator GenerateLayer(WorldGeneration world,object blocks)
        {
            bool network=Mp.IsRunning;int layer=world.biomeDepth;
            if(layer>=EndLabDepth) yield break;   // 结局实验室层不生成（WorldGeneration 的 Special/EndLab 分支）
            object connection=NetworkAccess.Connection;
            Func<bool> current=()=>Current(world,blocks,connection,network,layer);
            int seed=UnityEngine.Random.Range(0,int.MaxValue),wanted=RelicLayerSites.Count(seed),placed=0;
            var random=new System.Random(seed);
            var occupied=new RelicOccupancy(world);
            var discovery=Discover(world,occupied,current);
            while(discovery.MoveNext())yield return discovery.Current;
            if(!current())yield break;
            // Reserve the large footprint before the small relays. This independent
            // per-layer budget is rolled once, on the authority; retries only refine siting.
            int maintenanceWanted=RelicLayerSites.MaintenanceCount(seed);
            if(maintenanceWanted!=0)
            {
                var plan=RelicPlan.Maintenance(random.Next());
                bool completed=false;
                for(int attempt=0;attempt<2&&!completed;attempt++)
                {
                    if(!current())yield break;
                    var work=Build(world,null,plan,occupied,true,attempt==0?8:4,done=>completed=done);
                    try {while(work.MoveNext())yield return work.Current;}
                    finally {(work as IDisposable)?.Dispose();}
                }
                if(!current())yield break;
                LoongNovaPlugin.Log.Info("Automatic abandoned facility layer="+layer+" seed="+plan.Seed+" completed="+completed);
            }
            var compact=(JObject)_templates.DeepClone();
            foreach(var module in (JArray)compact["modules"])module["chance"]=0;
            for(int n=0;n<wanted;n++)
            {
                bool completed=false;
                for(int attempt=0;attempt<2&&!completed;attempt++)
                {
                    if(!current())yield break;
                    var plan=new RelicPlan(attempt==0?_templates:compact,random.Next());
                    var work=Build(world,null,plan,occupied,true,attempt==0?8:4,done=>completed=done);
                    try {while(work.MoveNext())yield return work.Current;}
                    finally {(work as IDisposable)?.Dispose();}
                }
                if(!current())yield break;
                if(!completed)
                {
                    LoongNovaPlugin.Log.Warn("Automatic relay placement found no safe site even for the compact core; layer="+layer+" completed="+placed+" requested="+wanted);
                    break;
                }
                placed++;
            }
            LoongNovaPlugin.Log.Info("Automatic relay layer="+layer+" seed="+seed+" completed="+placed+" requested="+wanted);
        }

        private static bool Current(WorldGeneration world,object blocks,object connection,bool network,int layer)
            => world!=null&&world==WorldGeneration.world&&world.worldExists&&!world.generatingWorld&&!(Reflect.GetInstance(world,"doingRegen") is bool regenerating && regenerating)
                &&world.biomeDepth==layer&&ReferenceEquals(blocks,Reflect.GetInstance(world,"worldBlocks"))
                &&ReferenceEquals(connection,NetworkAccess.Connection)&&network==Mp.IsRunning
                &&(!network||Mp.IsServer&&Mp.CoreReady);

        private static IEnumerator Discover(WorldGeneration world,RelicOccupancy occupied,Func<bool> current)
        {
            RelicInteriorSync.MarkOccupied(world,occupied.MarkCell);
            var obstacles=new List<Component>();
            obstacles.AddRange(UnityEngine.Object.FindObjectsByType<BuildingEntity>(FindObjectsInactive.Include,FindObjectsSortMode.None));
            obstacles.AddRange(UnityEngine.Object.FindObjectsByType<Body>(FindObjectsInactive.Include,FindObjectsSortMode.None));
            obstacles.AddRange(UnityEngine.Object.FindObjectsByType<Item>(FindObjectsInactive.Include,FindObjectsSortMode.None));
            for(int i=0;i<obstacles.Count;i++)
            {
                if(!current())yield break;
                occupied.Observe(obstacles[i]);
                if(i%64==63)yield return null;
            }
        }

        internal void Register()
        {
            using (var stream = ContentResources.Open(typeof(RelicFacility).Assembly, "Structures/relay-rooms.json"))
            using (var reader = new StreamReader(stream)) _templates = JObject.Parse(reader.ReadToEnd());
            // A normal CCL building provides persistence, late-join synchronization and a unique scan identity.
            // It has no scripted loot, artificial ticking or independent networking protocol.
            BuildingEntityRegistry.Register(RelicPlan.BeaconId, new CustomBuildingEntityDefinition
            {
                Name = Registration.Text("relicRelayName"), Description = Registration.Text("relicRelayDescription"),
                RenderReferenceId = "rechargingstation", Sprite = RelicCoreSprite.Load(Resources.Load<GameObject>("rechargingstation").GetComponent<SpriteRenderer>().sprite),
                RequireGround = false, ColliderIsTrigger = false, Layer = LayerMask.NameToLayer("Descriptor"), CantHit = true, Health = 10000,
                RandomFlip = false, SpawnMinPerChunk = 0, SpawnMaxPerChunk = 0,
                GenerationStyle = BuildingGenerationStyle.None,
                Components = new[] { typeof(RelicBeacon), typeof(RelicCoreSalvage), typeof(UsableObject) },
                ConfigurePrefab = obj =>
                {
                    obj.GetComponent<BuildingEntity>().indestructible = true;
                    var use=obj.GetComponent<UsableObject>();
                    use.didLangString=true;use.toggleString=Registration.Text("relayClaimUse");use.rangeMultiplier=1;
                }
            });
            RegisterManualCommand("dden-relic", "relicRelayCommand", seed => new RelicPlan(_templates, seed));
            RegisterManualCommand("dden-maintenance", "maintenanceTestCommand", RelicPlan.Maintenance);
        }

        private void RegisterManualCommand(string command, string helpKey, Func<int, RelicPlan> createPlan)
        {
            ConsoleCommandRegistry.Register(command, Registration.Text(helpKey), args =>
            {
                if (_busy) { Alert("relicRelayBusy"); return; }
                if (Mp.IsRunning && (!Mp.IsServer || !Mp.CoreReady)) { Alert("relicHostOnly"); return; }
                var world = WorldGeneration.world;
                var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (world == null || !world.worldExists || world.generatingWorld || body == null || !body.conscious)
                { Alert("jiahaoNeedsPlayer"); return; }
                int seed = UnityEngine.Random.Range(0, int.MaxValue);
                if (args.Length > 2 || args.Length > 1 && !int.TryParse(args[1], out seed)) { Alert(helpKey); return; }
                var plan = createPlan(seed);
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

        private IEnumerator Build(WorldGeneration world, Body body, RelicPlan plan, RelicOccupancy occupied=null, bool automatic=false, int gridStep=8, Action<bool> completed=null)
        {
            bool network = Mp.IsRunning; int layer = world.biomeDepth;
            object blocks=Reflect.GetInstance(world,"worldBlocks"),connection=NetworkAccess.Connection;
            Func<bool> current=()=> (automatic||body!=null)&&Current(world,blocks,connection,network,layer);
            RelicBeacon.CheckNetwork();
            RelicInteriorSync.CheckReady(world);
            // Resolve every resource before any terrain edits; native crates retain native rewards and opening behavior.
            foreach (var entity in plan.Entities)
            {
                var prefab = CustomInstantiate.ResolvePrefab(entity.Id);
                if (prefab == null) throw new InvalidOperationException("Missing relay resource: " + entity.Id);
                if (entity.Id == "ladder" && prefab.GetComponent<Climbable>() == null)
                    throw new InvalidOperationException("Native ladder has no Climbable");
            }
            var origin = body!=null?world.WorldToBlockPos(body.transform.position):default;
            Vector2Int corner = default;
            bool found = false;
            if(!automatic)Alert("relicRelaySearching");
            if(occupied==null)
            {
                occupied=new RelicOccupancy(world);
                var discovery=Discover(world,occupied,current);
                while(discovery.MoveNext())yield return discovery.Current;
            }
            if(!current())yield break;
            IEnumerable<RelicSites.Site> candidates=automatic
                ?RelicLayerSites.Candidates(plan,(int)world.width,(int)world.height,plan.Seed,gridStep)
                :RelicSites.Candidates(plan,origin.x,origin.y,(int)world.width,(int)world.height);
            int checkedSites=0,budget=0,objects=0,rock=0,water=0;
            foreach(var site in candidates)
            {
                if(!current()) yield break;
                checkedSites++;bool clear=true;
                foreach(int i in plan.Footprint)
                {
                    if(++budget>=2048) {budget=0;yield return null;if(!current()) yield break;}
                    var cell=new Vector2Int(site.X+i%plan.Width,site.Y+i/plan.Width);
                    if(occupied.Blocked(cell.x,cell.y)) {objects++;clear=false;break;}
                    ushort existing=world.GetBlock(cell);
                    if(existing==14 || existing==42 || automatic&&RelicLayerSites.ProtectedTile(existing)) {rock++;clear=false;break;}
                    if(FluidManager.main!=null&&FluidManager.main.GetLiquid(cell)!=0) {water++;clear=false;break;}
                }
                if(clear)
                {
                    // Recheck physical occupants after yielding, but only where the schematic actually writes.
                    var min=world.BlockToWorldPos(new Vector2Int(site.X,site.Y));
                    var max=world.BlockToWorldPos(new Vector2Int(site.X+plan.Width,site.Y+plan.Height));
                    foreach(var hit in Physics2D.OverlapAreaAll(min,max))
                    {
                        Component occupant=hit.GetComponentInParent<Body>();
                        if(occupant==null) occupant=hit.GetComponentInParent<BuildingEntity>();
                        if(occupant==null) occupant=hit.GetComponentInParent<Item>();
                        if(occupant!=null) occupied.Observe(occupant);
                    }
                    foreach(int i in plan.Footprint) if(occupied.Blocked(site.X+i%plan.Width,site.Y+i/plan.Width)) {clear=false;objects++;break;}
                }
                if(clear) {corner=new Vector2Int(site.X,site.Y);found=true;break;}
            }
            LoongNovaPlugin.Log.Info("Relay survey seed="+plan.Seed+" candidates="+checkedSites+" occupied="+objects+" infinirock="+rock+" liquid="+water+" found="+found);
            if (!found) { if(!automatic)Alert("relicRelayNoRoom");completed?.Invoke(false);yield break; }
            if (!current()) yield break;
            if(!automatic)Alert("relicRelayBuilding");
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
            for (int start = 0; start < plan.Tiles.Length; start += RelicPlan.CellsPerFrame)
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
            // Advertise only a completed structure, even if another plugin rejected a terrain write.
            for (int n = 0; n < plan.Footprint.Count; n++)
            {
                if (!current()) yield break;
                int i = plan.Footprint[n];
                var cell = corner + new Vector2Int(i % plan.Width, i / plan.Width);
                if (world.GetBlock(cell) != plan.Tiles[i])
                    throw new InvalidOperationException("Relay terrain verification failed at " + cell);
                if (n % 512 == 511) yield return null;
            }
            if (!current()) yield break;
            RelicInteriorSync.Publish(world, corner, plan);
            Spawn(world, corner, plan.Entities[plan.Entities.Count - 1]);
            LoongNovaPlugin.Log.Info("Relay station seed=" + plan.Seed + " size=" + plan.Width + "x" + plan.Height + " corner=" + corner);
            if(automatic)
                for(int y=corner.y-12;y<corner.y+plan.Height+12;y++)
                for(int x=corner.x-12;x<corner.x+plan.Width+12;x++)occupied.MarkCell(x,y);
            completed?.Invoke(true);
            if(!automatic)Alert("relicRelayPlaced");
        }

        private static void Spawn(WorldGeneration world, Vector2Int corner, RelicPlan.Entity entry)
        {
            Vector2 position = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Y));
            var rotation = Quaternion.Euler(0, 0, entry.Id == "LifePodLight" ? 180 : entry.Rotation);
            var made = CustomInstantiate.InstantiateReturn(entry.Id, position, rotation, 1);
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
                AnnounceTogetherLadder(made);
            }
            else if (entry.Id == "LifePodLight")
            {
                if (building != null) building.requireGround = true;
                var sprite = made.GetComponentInChildren<SpriteRenderer>();
                if (sprite != null)
                {
                    float ceiling = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Floor)).y - 0.5f;
                    made.transform.position += Vector3.up * (ceiling - sprite.bounds.max.y);
                }
            }
            else if (made.TryGetComponent<TraderScript>(out var trader))
            {
                // Native traders have a large debug sprite at the root. Their collider,
                // not that sprite, defines the feet; keep their native movement in this bay.
                float surface = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Floor)).y + 0.55f;
                var collider = made.GetComponent<BoxCollider2D>();
                float bottom = collider != null ? collider.bounds.min.y : made.transform.position.y;
                made.transform.position += Vector3.up * (surface - bottom);
                trader.MoveRange = new RangeF(made.transform.position.x - 2, made.transform.position.x + 2);
            }
            else
            {
                var sprite = made.GetComponentInChildren<SpriteRenderer>();
                if (sprite != null)
                {
                    // Elevated boxes share the ground support coordinate. A small initial
                    // gap leaves native gravity to settle the stack without intersecting it.
                    float surface = world.BlockToWorldPos(corner + new Vector2Int(entry.X, entry.Floor)).y + 0.55f + entry.Elevation;
                    made.transform.position += Vector3.up * (surface - sprite.bounds.min.y);
                }
            }
        }
        private static void AnnounceTogetherLadder(GameObject ladder)
        {
            if (ladder == null || !Mp.IsRunning || !Mp.IsServer) return;
            try
            {
                Type trackerType = Reflect.Type("Together.TrackerClimbableEntity");
                if (trackerType == null) return;
                Component tracker = ladder.GetComponent(trackerType) ?? ladder.AddComponent(trackerType);
                if (tracker == null) return;
                MethodInfo announce = trackerType.GetMethod("Server_Announce",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                announce?.Invoke(tracker, null);
            }
            catch (Exception error)
            {
                LoongNovaPlugin.Log?.Warn("Relay ladder sync failed: " + error.GetBaseException().Message);
            }
        }
        private static void Alert(string key) { if (ConsoleScript.instance != null) ConsoleScript.instance.Alert(Registration.Text(key)); }
    }
}
