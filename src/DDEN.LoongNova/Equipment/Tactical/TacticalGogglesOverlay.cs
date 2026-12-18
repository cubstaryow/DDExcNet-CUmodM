using System.Collections.Generic;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class TacticalGogglesOverlay : MonoBehaviour
    {
        private sealed class Target
        {
            internal GameObject Host;
            internal BuildingEntity Building;
            internal SpriteRenderer[] Renderers;
            internal Collider2D Collider;
            internal TraderScript Trader;
            internal TacticalKind Kind;
            internal TacticalIcon Icon;
            internal TurretScript Turret;
            internal CeilingTurret Ceiling;
            internal SoundCannon Sound;
            internal LaserDroneScript Drone;
            internal GuardScript Guard;
            internal CoilScript Coil;
            internal RadioactiveObject Radiation;
            internal BearTrap BearTrap;
            internal SpikeStabberScript Spike;
            internal MineScript Mine;
            internal GunmineScript Gunmine;
            internal GeyserScript Geyser;
            internal StalactiteDropper Stalactite;
            internal Rigidbody2D Body2D;
            internal bool Elder;
            internal bool Relic;
        }
        private struct Mark { internal Vector2 Position; internal float Range; internal string Label; internal Color Color; internal bool Below; internal TacticalKind Kind; internal TacticalIcon Icon; internal float Proximity; internal bool Urgent; }
        private static readonly List<Target> Targets = new List<Target>();
        private static readonly Dictionary<GameObject, Target> Known = new Dictionary<GameObject, Target>();
        private static bool _seeded;
        private WorldGeneration _world;
        private BuildingEntity[] _seed;
        private int _seedIndex, _targetIndex;
        private TacticalLineMesh _terrain, _hazards;
        private readonly List<Mark> _warnings = new List<Mark>(TacticalRules.MaxWarnings);
        private readonly List<Mark> _nextWarnings = new List<Mark>(TacticalRules.MaxWarnings);
        private readonly List<Mark> _onScreenIcons = new List<Mark>(16);
        private readonly List<Mark> _nextOnScreenIcons = new List<Mark>(16);
        private float _nextTargets, _nextTerrain, _nextTerrainMove;
        private Rect _lastTerrainView;
        private ushort[,] _worldBlocks;
        private bool[] _dangerBlocks;
        private readonly List<ContourEdge> _contourEdges = new List<ContourEdge>(1024);
        private readonly List<Mark> _bosses = new List<Mark>(3), _nextBosses = new List<Mark>(3);
        private readonly List<Mark> _traders=new List<Mark>(4), _nextTraders=new List<Mark>(4);
        private readonly List<Mark> _relics = new List<Mark>(3), _nextRelics = new List<Mark>(3);
        private TacticalCanvasSurface _markers;
        private float _nextDiscovery,_nextMoveDiscovery;private Vector2 _discoveryPosition;
        private struct SoundAlert{internal Vector2 Position;internal float Until;}
        private static readonly List<SoundAlert> SoundAlerts=new List<SoundAlert>(4);
        private static readonly System.Reflection.FieldInfo SoundCharging=HarmonyLib.AccessTools.Field(typeof(SoundCannon),"charging"),SoundSpent=HarmonyLib.AccessTools.Field(typeof(SoundCannon),"spent"),CrystalEffects=HarmonyLib.AccessTools.Field(typeof(CrystalBehaviour),"effects"),
            BearActivated=HarmonyLib.AccessTools.Field(typeof(BearTrap),"activated"),SpikeActivated=HarmonyLib.AccessTools.Field(typeof(SpikeStabberScript),"activated"),
            MinePressed=HarmonyLib.AccessTools.Field(typeof(MineScript),"pressed"),MineExploded=HarmonyLib.AccessTools.Field(typeof(MineScript),"exploded"),
            GeyserRumble=HarmonyLib.AccessTools.Field(typeof(GeyserScript),"rumbleTime"),GeyserActivate=HarmonyLib.AccessTools.Field(typeof(GeyserScript),"activateTime"),
            CeilingSaw=HarmonyLib.AccessTools.Field(typeof(CeilingTurret),"timeSawMovement"),StalactiteCounting=HarmonyLib.AccessTools.Field(typeof(StalactiteDropper),"counting"),
            StalactiteDropped=HarmonyLib.AccessTools.Field(typeof(StalactiteDropper),"dropped");
        private readonly Rect[] _labelRects=new Rect[24];private int _labelCount;
        internal static void SoundWarning(Vector2 position)
        {
            for(int i=0;i<SoundAlerts.Count;i++)if((SoundAlerts[i].Position-position).sqrMagnitude<4)
            {SoundAlerts[i]=new SoundAlert{Position=position,Until=Time.unscaledTime+5.5f};return;}
            if(SoundAlerts.Count<8)SoundAlerts.Add(new SoundAlert{Position=position,Until=Time.unscaledTime+5.5f});
        }
        private Camera _camera;
        private bool _locatorOnly;
        private bool _terrainEnabled = true;
        private Rect _view;
        private Vector2 _player;
        private static readonly Color TerrainColor = new Color(0.32f, 0.96f, 1f, 0.88f),
            DangerColor = new Color(1f, 0.28f, 0.10f, 0.95f),
            TraderColor = new Color(0.20f, 0.92f, 1f, 0.95f),
            BossColor = new Color(1f, 0.35f, 0.95f, 1f),
            TurretColor = new Color(1f, 0.55f, 0.12f, 0.95f),
            TrapColor = new Color(1f, 0.22f, 0.16f, 0.95f),
            CreatureColor = new Color(1f, 0.32f, 0.24f, 0.95f),
            ElectricColor = new Color(1f, 0.89f, 0.22f, 0.98f),
            RadiationColor = new Color(0.66f, 1f, 0.16f, 0.98f),
            SoundColor = new Color(1f, 0.22f, 0.11f, 0.98f),
            LavaColor = new Color(1f, 0.36f, 0.04f, 0.98f);
        internal static void Observe(BuildingEntity building,bool refresh=false)
        {
            if (!_seeded || building == null) return;
            var host = building.gameObject;
            if (Known.ContainsKey(host) && !refresh) return;
            var turret = building.GetComponentInChildren<TurretScript>(true);
            var ceiling = building.GetComponentInChildren<CeilingTurret>(true);
            var sound = building.GetComponentInChildren<SoundCannon>(true);
            var drone = building.GetComponentInChildren<LaserDroneScript>(true);
            var guard = building.GetComponentInChildren<GuardScript>(true);
            var coil = building.GetComponentInChildren<CoilScript>(true);
            var radiation = building.GetComponentInChildren<RadioactiveObject>(true);
            var bearTrap = building.GetComponentInChildren<BearTrap>(true);
            var spike = building.GetComponentInChildren<SpikeStabberScript>(true);
            var mine = building.GetComponentInChildren<MineScript>(true);
            var gunmine = building.GetComponentInChildren<GunmineScript>(true);
            var geyser = building.GetComponentInChildren<GeyserScript>(true);
            var stalactite = building.GetComponentInChildren<StalactiteDropper>(true);
            var crystalEnemy = building.GetComponentInChildren<CrystalEnemy>(true);
            var crystal = building.GetComponentInChildren<CrystalBehaviour>(true);
            bool crystalElectric = false, crystalRadiation = false, crystalTrap = false;
            if (crystal != null && CrystalEffects?.GetValue(crystal) is System.Collections.IList effects)
            {
                for (int i = 0; i < effects.Count; i++)
                {
                    var eff = effects[i];
                    if (eff == null) continue;
                    string effName = eff.GetType().Name;
                    if (effName == "CrystalElectric" || effName == "CrystalEMP") crystalElectric = true;
                    else if (effName == "CrystalIrradiated") crystalRadiation = true;
                    else if (effName == "CrystalUnstable" || effName == "CrystalMimic"
                        || effName == "CrystalBurning" || effName == "CrystalSeptic" || effName == "CrystalGravity") crystalTrap = true;
                }
            }
            bool elder = building.GetComponent<ElderThornbackBehaviour>() != null;
            bool relic = building.id == RelicPlan.BeaconId;
            if(relic && !RelicBeacon.IsWorldInstance(building,WorldGeneration.world)) return;
            var trader=building.GetComponentInChildren<TraderScript>(true);
            bool stationary=BreachTargets.IsTrapId(building.id) || crystalTrap;
            foreach(var script in building.GetComponentsInChildren<MonoBehaviour>(true))
                if(script!=null && TacticalRules.HazardScript(script.GetType().Name))stationary=true;
            bool isRadiationId = string.Equals(building.id, "spentfuel", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(building.id, "radbarrel", System.StringComparison.OrdinalIgnoreCase);
            bool hazard = building.animal || stationary || coil != null || radiation != null || crystalElectric || crystalRadiation || crystalEnemy != null || isRadiationId;
            if(!hazard && turret==null && ceiling==null && sound==null && drone==null && guard==null && !elder && trader==null && !relic)return;
            var kind = sound != null ? TacticalKind.Sound
                : (coil != null || crystalElectric) ? TacticalKind.Electric
                : (radiation != null || crystalRadiation || isRadiationId) ? TacticalKind.Radiation
                : (turret != null || ceiling != null || drone != null || guard != null) ? TacticalKind.Turret
                : (crystalEnemy != null || (building.animal && !stationary)) ? TacticalKind.Creature
                : TacticalKind.Trap;
            var icon = ResolveIcon(kind, mine, gunmine, spike, building.id);
            var fresh=new Target { Host = host, Building = building, Renderers = building.GetComponentsInChildren<SpriteRenderer>(true), Collider=building.GetComponentInChildren<Collider2D>(true), Trader=trader, Turret = turret, Ceiling = ceiling, Sound = sound, Drone = drone, Guard = guard, Coil = coil, Radiation = radiation,
                BearTrap = bearTrap, Spike = spike, Mine = mine, Gunmine = gunmine, Geyser = geyser, Stalactite = stalactite, Body2D = building.GetComponent<Rigidbody2D>(), Elder = elder, Relic = relic, Kind = kind, Icon = icon };
            if(Known.TryGetValue(host,out var cached))
            {
                cached.Host=host;cached.Building=building;cached.Renderers=fresh.Renderers;cached.Collider=fresh.Collider;cached.Trader=fresh.Trader;cached.Kind=fresh.Kind;cached.Icon=fresh.Icon;
                cached.Turret=fresh.Turret;cached.Ceiling=fresh.Ceiling;cached.Sound=fresh.Sound;
                cached.Drone=fresh.Drone;cached.Guard=fresh.Guard;cached.Coil=fresh.Coil;cached.Radiation=fresh.Radiation;
                cached.BearTrap=fresh.BearTrap;cached.Spike=fresh.Spike;cached.Mine=fresh.Mine;cached.Gunmine=fresh.Gunmine;cached.Geyser=fresh.Geyser;cached.Stalactite=fresh.Stalactite;cached.Body2D=fresh.Body2D;
                cached.Elder=fresh.Elder;cached.Relic=fresh.Relic;
            }
            else {Known.Add(host,fresh);Targets.Add(fresh);}
        }
        private static TacticalIcon ResolveIcon(TacticalKind kind, MineScript mine, GunmineScript gunmine, SpikeStabberScript spike, string id)
        {
            if (kind == TacticalKind.Sound) return TacticalIcon.Sound;
            if (kind == TacticalKind.Electric) return TacticalIcon.Electric;
            if (kind == TacticalKind.Radiation) return TacticalIcon.Radiation;
            if (kind == TacticalKind.Turret) return TacticalIcon.Turret;
            if (mine != null || gunmine != null
                || string.Equals(id, "landmine", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "gunmine", System.StringComparison.OrdinalIgnoreCase))
                return TacticalIcon.Mine;
            if (spike != null
                || string.Equals(id, "spikestabber", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "sidestabber", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "sidestabberflip", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "skullcrusher", System.StringComparison.OrdinalIgnoreCase))
                return TacticalIcon.Spike;
            return TacticalIcon.None;
        }
        private static void ObserveStandalone(Component component)
        {
            if (!_seeded || component == null) return;
            if (component.GetComponentInParent<Body>() != null) return;
            var parentBuilding = component.GetComponentInParent<BuildingEntity>();
            if (parentBuilding != null) { Observe(parentBuilding, true); return; }
            var host = component.gameObject;
            var sound = host.GetComponentInChildren<SoundCannon>(true);
            var coil = host.GetComponentInChildren<CoilScript>(true);
            var radiation = host.GetComponentInChildren<RadioactiveObject>(true);
            var bearTrap = host.GetComponentInChildren<BearTrap>(true);
            var spike = host.GetComponentInChildren<SpikeStabberScript>(true);
            var mine = host.GetComponentInChildren<MineScript>(true);
            var gunmine = host.GetComponentInChildren<GunmineScript>(true);
            var geyser = host.GetComponentInChildren<GeyserScript>(true);
            var stalactite = host.GetComponentInChildren<StalactiteDropper>(true);
            var glass = host.GetComponentInChildren<GroundGlass>(true);
            var sucker = host.GetComponentInChildren<BloodSuckerScript>(true);
            var cactus = host.GetComponentInChildren<CactusScript>(true);
            if (sound == null && coil == null && radiation == null && bearTrap == null && spike == null && mine == null && gunmine == null && geyser == null && stalactite == null && glass == null && sucker == null && cactus == null) return;
            var kind = sound != null ? TacticalKind.Sound
                : coil != null ? TacticalKind.Electric
                : radiation != null ? TacticalKind.Radiation
                : TacticalKind.Trap;
            var icon = ResolveIcon(kind, mine, gunmine, spike, null);
            var renderers = host.GetComponentsInChildren<SpriteRenderer>(true);
            var collider = host.GetComponentInChildren<Collider2D>(true);
            var body2d = host.GetComponent<Rigidbody2D>();
            if (Known.TryGetValue(host, out var cached))
            {
                cached.Renderers = renderers; cached.Collider = collider; cached.Body2D = body2d;
                cached.Sound = sound; cached.Coil = coil; cached.Radiation = radiation;
                cached.BearTrap = bearTrap; cached.Spike = spike; cached.Mine = mine; cached.Gunmine = gunmine; cached.Geyser = geyser; cached.Stalactite = stalactite;
                cached.Kind = kind; cached.Icon = icon;
                return;
            }
            var target = new Target { Host = host, Renderers = renderers, Collider = collider, Body2D = body2d, Sound = sound, Coil = coil, Radiation = radiation,
                BearTrap = bearTrap, Spike = spike, Mine = mine, Gunmine = gunmine, Geyser = geyser, Stalactite = stalactite, Kind = kind, Icon = icon };
            Known.Add(host, target); Targets.Add(target);
        }
        private static void SeedStandaloneHazards()
        {
            var rads = Object.FindObjectsByType<RadioactiveObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < rads.Length; i++) ObserveStandalone(rads[i]);
            var coils = Object.FindObjectsByType<CoilScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < coils.Length; i++) ObserveStandalone(coils[i]);
            var sounds = Object.FindObjectsByType<SoundCannon>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sounds.Length; i++) ObserveStandalone(sounds[i]);
            var bears = Object.FindObjectsByType<BearTrap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bears.Length; i++) ObserveStandalone(bears[i]);
            var spikes = Object.FindObjectsByType<SpikeStabberScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < spikes.Length; i++) ObserveStandalone(spikes[i]);
            var mines = Object.FindObjectsByType<MineScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < mines.Length; i++) ObserveStandalone(mines[i]);
            var gunmines = Object.FindObjectsByType<GunmineScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < gunmines.Length; i++) ObserveStandalone(gunmines[i]);
            var glasses = Object.FindObjectsByType<GroundGlass>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < glasses.Length; i++) ObserveStandalone(glasses[i]);
            var suckers = Object.FindObjectsByType<BloodSuckerScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < suckers.Length; i++) ObserveStandalone(suckers[i]);
            var cacti = Object.FindObjectsByType<CactusScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cacti.Length; i++) ObserveStandalone(cacti[i]);
        }
        internal static bool IsLocalScanDisplayAllowed(PlayerCamera cam)
        {
            var world = WorldGeneration.world;
            bool worldReady = world != null && world.worldExists && !world.generatingWorld;
            bool saveOpen = world != null && world.savePanel != null && world.savePanel.activeSelf;
            bool minigameOpen = MinigameBase.main != null && MinigameBase.main.currentMinigame != null;
            return TacticalRules.ShouldScanDisplay(
                Camera.main != null,
                cam != null && cam.mainCanvas != null,
                worldReady,
                PauseHandler.paused,
                DdenHub.AnyPanelVisible,
                cam != null && cam.craftingPanel != null && cam.craftingPanel.activeSelf,
                cam != null && cam.radialOpen,
                cam != null && cam.woundView != null && cam.woundView.activeSelf,
                cam != null && cam.tradeMenu != null && cam.tradeMenu.activeSelf,
                saveOpen,
                minigameOpen);
        }

        internal static bool IsScanActiveFor(Body body)
        {
            var world = WorldGeneration.world;
            if (world == null || !world.worldExists || world.generatingWorld || PauseHandler.paused) return false;
            var cam = PlayerCamera.main;
            if (cam != null && body == cam.body) return IsLocalScanDisplayAllowed(cam);
            return true;
        }

        private bool VisibleOverlay() => _camera != null && IsLocalScanDisplayAllowed(PlayerCamera.main)
            && (PlayerCamera.main.craftingPanel == null || !PlayerCamera.main.craftingPanel.activeSelf)
            && (TacticalGogglesPatches.Active(PlayerCamera.main) || SupplyAccessCard.Active(PlayerCamera.main));
        private void LateUpdate()
        {
            _camera = Camera.main;
            if (_world != WorldGeneration.world || _world != null && _world.generatingWorld)
            { ClearTargets(); _world=WorldGeneration.world; _seed=null; _worldBlocks=null; _dangerBlocks=null; }
            if (!VisibleOverlay()) { _terrain?.Show(false); _hazards?.Show(false); _markers?.Show(false); return; }
            if (!_seeded)
            {
                _seeded = true;
                // One discovery snapshot per world, processed in bounded batches, never a per-frame scene search.
                _seed = Object.FindObjectsByType<BuildingEntity>(FindObjectsInactive.Include,FindObjectsSortMode.None); _nextDiscovery=Time.unscaledTime+15;_nextMoveDiscovery=Time.unscaledTime+2; _discoveryPosition=PlayerCamera.main.body.transform.position; _seedIndex = _targetIndex = 0;
                _terrain?.Begin(); _terrain?.Commit(); _hazards?.Begin(); _hazards?.Commit();
                _nextTerrain = _nextTerrainMove = _nextTargets = 0; _warnings.Clear(); _bosses.Clear(); _traders.Clear(); _relics.Clear(); _onScreenIcons.Clear();
                SeedStandaloneHazards();
            }
            if (_terrain == null) { _terrain = new TacticalLineMesh("LoongNova local terrain",94,transform); _hazards = new TacticalLineMesh("LoongNova local warnings",96,transform); }
            bool locatorOnly=!TacticalGogglesPatches.Active(PlayerCamera.main);
            if(_locatorOnly!=locatorOnly)
            {
                _locatorOnly=locatorOnly;_targetIndex=0;_nextTargets=0;_nextTerrain=0;_nextTerrainMove=0;
                _warnings.Clear();_bosses.Clear();_traders.Clear();_relics.Clear();_onScreenIcons.Clear();
            }
            bool terrainEnabled=!locatorOnly && TacticalGogglesPatches.TerrainScanEnabled(PlayerCamera.main);
            if(_terrainEnabled!=terrainEnabled)
            {
                _terrainEnabled=terrainEnabled;
                if(terrainEnabled){_nextTerrain=0;_nextTerrainMove=0;}
                else{_terrain?.Begin();_terrain?.Commit();}
            }
            _terrain.Show(terrainEnabled); _hazards.Show(!_locatorOnly);
            // MP can enable or rebuild a region without calling native Start again. Reconcile locally.
            if(_seed==null && (Time.unscaledTime>=_nextDiscovery || Time.unscaledTime>=_nextMoveDiscovery && ((Vector2)PlayerCamera.main.body.transform.position-_discoveryPosition).sqrMagnitude>=32*32))
            {
                _seed=Object.FindObjectsByType<BuildingEntity>(FindObjectsInactive.Include,FindObjectsSortMode.None);_seedIndex=0;
                _nextDiscovery=Time.unscaledTime+15;_nextMoveDiscovery=Time.unscaledTime+2;_discoveryPosition=PlayerCamera.main.body.transform.position;
                SeedStandaloneHazards();
            }
            int seeded = 0;
            while (_seed != null && _seedIndex < _seed.Length && seeded++ < TacticalRules.TargetsPerFrame) Observe(_seed[_seedIndex++],true);
            if (_seed != null && _seedIndex >= _seed.Length) _seed = null;
            var a = _camera.ViewportToWorldPoint(new Vector3(0,0,0)); var b = _camera.ViewportToWorldPoint(new Vector3(1,1,0));
            _view = Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
            _player = PlayerCamera.main.body.transform.position;
            if(terrainEnabled)ScanTerrain(); ScanTargets(); DrawHud();
        }
        private void ScanTargets()
        {
            if (Time.unscaledTime < _nextTargets) return;
            if (_targetIndex == 0) { _hazards.Begin(); _nextWarnings.Clear(); _nextBosses.Clear(); _nextTraders.Clear(); _nextRelics.Clear(); _nextOnScreenIcons.Clear(); }
            int processed = 0;
            while (_targetIndex < Targets.Count && processed++ < TacticalRules.TargetsPerFrame)
            {
                var target = Targets[_targetIndex]; var host = target.Host; var building = target.Building;
                if (host == null)
                { Known.Remove(host); Targets[_targetIndex] = Targets[Targets.Count-1]; Targets.RemoveAt(Targets.Count-1); continue; }
                _targetIndex++;
                bool sceneLoaded=host.scene.IsValid()&&host.scene.isLoaded;
                bool locator=target.Elder||target.Trader!=null||target.Relic;
                bool living=building==null||building.health>0||building.indestructible||(building.cantHit&&!building.animal);
                bool available=TacticalRules.LocatorAvailable(sceneLoaded,living);
                if(!available || building!=null&&building.animal&&building.health<=0&&!building.indestructible&&target.Trader==null)continue;
                if(target.Kind==TacticalKind.Radiation && target.Radiation!=null && target.Radiation.radAtZero<=0.1f && building==null)continue;
                Vector2 position = host.transform.position;
                if (target.Relic && building != null)
                {
                    if(!RelicBeacon.IsWorldInstance(building,_world)) continue;
                    float distance = (position - _player).sqrMagnitude;
                    if (distance <= 1000 * 1000)
                    {
                        var mark = new Mark { Position = position, Range = distance,
                            Label = string.Format(Registration.Text(RelicInteriorSync.IsMaintenanceAt(_world,position)
                                ? "tacticalFacilitySignal" : "tacticalRelicSignal"), Mathf.Sqrt(distance)) };
                        int index = 0;
                        while (index < _nextRelics.Count && _nextRelics[index].Range < distance) index++;
                        int limit=_locatorOnly?1:3;
                        if (index < limit) { _nextRelics.Insert(index, mark); if (_nextRelics.Count > limit) _nextRelics.RemoveAt(limit); }
                    }
                    continue;
                }
                if(_locatorOnly)continue;
                var bounds=new Bounds(position,new Vector3(1,1,0)); bool hasBounds=false;
                foreach(var renderer in target.Renderers)
                {
                    if(renderer==null || renderer.bounds.size.sqrMagnitude<0.001f)continue;
                    if(!hasBounds){bounds=renderer.bounds;hasBounds=true;}else bounds.Encapsulate(renderer.bounds);
                }
                if(!hasBounds && target.Collider!=null)bounds=target.Collider.bounds;
                var size=bounds.size;
                size.x=Mathf.Max(size.x,_view.width/Screen.width*14);size.y=Mathf.Max(size.y,_view.height/Screen.height*14);
                bounds.size=size;
                bounds.Expand(0.3f);
                bool inside = _view.Overlaps(Rect.MinMaxRect(bounds.min.x,bounds.min.y,bounds.max.x,bounds.max.y));
                if(target.Trader!=null)
                {
                    if(TacticalRules.TraderSignal((position-_player).sqrMagnitude) && _nextTraders.Count<4)
                        _nextTraders.Add(new Mark{Position=position,Range=(position-_player).sqrMagnitude,
                            Label=string.Format(Registration.Text("tacticalTraderSignal"),Vector2.Distance(position,_player))});
                    if(inside)_hazards.BracketBox(bounds,TraderColor);
                    continue;
                }
                bool soundSpent = false;
                if(target.Sound!=null)
                {
                    soundSpent=SoundSpent?.GetValue(target.Sound) is bool done&&done;
                    if(!soundSpent && SoundCharging?.GetValue(target.Sound) is bool charging&&charging && Vector2.Distance(position,_player)<=target.Sound.maxDistance)
                        SoundWarning(position);
                    if(soundSpent)for(int k=SoundAlerts.Count-1;k>=0;k--)if((SoundAlerts[k].Position-position).sqrMagnitude<4)SoundAlerts.RemoveAt(k);
                }
                if (soundSpent) continue;
                if (target.BearTrap != null && BearActivated?.GetValue(target.BearTrap) is bool bearDone && bearDone) continue;
                if (target.Spike != null && SpikeActivated?.GetValue(target.Spike) is bool spikeDone && spikeDone) continue;
                if (target.Mine != null && MineExploded?.GetValue(target.Mine) is bool mineDone && mineDone) continue;
                bool cooling = (target.Coil != null && target.Coil.cooldown > 0f) || (target.Gunmine != null && target.Gunmine.cooldown > 0.5f);
                bool suppressOffscreen = target.Coil != null && target.Coil.cooldown > 2f;
                bool urgent = (target.Turret != null && target.Turret.didBeep)
                    || (target.Ceiling != null && CeilingSaw?.GetValue(target.Ceiling) is float saw && saw > 0.1f)
                    || (target.Drone != null && target.Drone.open)
                    || (target.Guard != null && target.Guard.isAiming)
                    || (target.Mine != null && MinePressed?.GetValue(target.Mine) is bool minePressed && minePressed)
                    || (target.Geyser != null && ((GeyserRumble?.GetValue(target.Geyser) is float rumble && rumble > 0f)
                        || (GeyserActivate?.GetValue(target.Geyser) is float act && Time.time - act >= 0f && Time.time - act < 4.5f)))
                    || (target.Stalactite != null && ((StalactiteCounting?.GetValue(target.Stalactite) is bool counting && counting)
                        || (StalactiteDropped?.GetValue(target.Stalactite) is bool dropped && dropped && target.Body2D != null && target.Body2D.velocity.sqrMagnitude > 4f)));
                bool boss = target.Elder && TacticalRules.ElderSignal(_world.biomeDepth,building!=null&&building.health>0,available,(position-_player).sqrMagnitude);
                float edgeDist = 0f; bool belowDrop = false;
                bool extra = !inside && !suppressOffscreen && TacticalRules.InOffscreenMargin(target.Kind, _view.xMin, _view.yMin, _view.xMax, _view.yMax, position.x, position.y, out edgeDist, out belowDrop);
                if (!inside && !extra && !boss) continue;
                if (boss && _nextBosses.Count < 3)
                    _nextBosses.Add(new Mark { Position=position, Range=(position-_player).sqrMagnitude,
                        Label=string.Format(Registration.Text("tacticalElderSignal"),Vector2.Distance(position,_player)) });
                Color boxColor = target.Elder ? BossColor
                    : target.Geyser != null && target.Geyser.isLava ? LavaColor
                    : target.Kind == TacticalKind.Sound ? SoundColor
                    : target.Kind == TacticalKind.Electric ? ElectricColor
                    : target.Kind == TacticalKind.Radiation ? RadiationColor
                    : target.Kind == TacticalKind.Turret ? TurretColor
                    : target.Kind == TacticalKind.Trap ? TrapColor
                    : CreatureColor;
                if (cooling) boxColor.a *= 0.38f;
                if (urgent) boxColor = Color.Lerp(boxColor, Color.white, Mathf.PingPong(Time.unscaledTime * 8f, 0.55f));
                if (inside)
                {
                    _hazards.BracketBox(bounds, boxColor);
                    if (urgent) { var outer = bounds; outer.Expand(0.22f); _hazards.BracketBox(outer, new Color(boxColor.r, boxColor.g, boxColor.b, 0.65f)); }
                    if (TacticalIcons.HasIcon(target.Icon))
                        _nextOnScreenIcons.Add(new Mark { Position = new Vector2(bounds.center.x, bounds.max.y), Color = boxColor, Kind = target.Kind, Icon = target.Icon, Urgent = urgent });
                }
                else if (!boss)
                {
                    AddWarning(position, boxColor, target.Kind, target.Icon, belowDrop, edgeDist, TacticalRules.EdgeProximity(target.Kind, edgeDist), urgent);
                }
                if (host.activeInHierarchy)
                {
                    if (target.Turret != null && target.Turret.barrel != null)
                        Beam(target.Turret.barrel.position, target.Turret.transform.right * target.Turret.transform.localScale.x,200);
                    else if (target.Ceiling != null && target.Ceiling.lowerGun != null)
                        Beam(target.Ceiling.lowerGun.position,-target.Ceiling.lowerGun.up,200);
                    else if (target.Drone != null && target.Drone.barrel != null && target.Drone.open)
                        Beam(target.Drone.barrel.position,target.Drone.shootTarget-(Vector2)target.Drone.barrel.position,200);
                    else if (target.Guard != null && target.Guard.barrel != null && target.Guard.isAiming)
                        Beam(target.Guard.barrel.position,target.Guard.barrel.right*(target.Guard.transform.localScale.x<0?-1:1),200);
                }
            }
            if (_targetIndex < Targets.Count) return;
            _hazards.Commit(); _warnings.Clear(); _warnings.AddRange(_nextWarnings); _bosses.Clear(); _bosses.AddRange(_nextBosses); _traders.Clear(); _traders.AddRange(_nextTraders);
            _relics.Clear(); _relics.AddRange(_nextRelics); _onScreenIcons.Clear(); _onScreenIcons.AddRange(_nextOnScreenIcons);
            _targetIndex = 0; _nextTargets = Time.unscaledTime + 0.2f;
        }
        private void Beam(Vector2 start, Vector2 direction, float distance)
        {
            Vector2 end = start + direction.normalized * distance;
            if (_world.Linecast(start + direction.normalized * 0.6f,end,out var hit,out _)) end = hit;
            _hazards.Line(start,end,new Color(1f,0.52f,0.12f,0.55f));
        }
        private void AddWarning(Vector2 position, Color color, TacticalKind kind, TacticalIcon icon, bool below, float edgeDistance, float proximity, bool urgent)
        {
            var mark = new Mark { Position = position, Range = edgeDistance, Color = color, Below = below, Kind = kind, Icon = icon, Proximity = proximity, Urgent = urgent };
            int index = _nextWarnings.Count;
            while (index > 0 && ((_nextWarnings[index-1].Urgent == mark.Urgent && _nextWarnings[index-1].Range > mark.Range) || (!_nextWarnings[index-1].Urgent && mark.Urgent))) index--;
            if (index >= TacticalRules.MaxWarnings) return;
            _nextWarnings.Insert(index,mark);
            if (_nextWarnings.Count > TacticalRules.MaxWarnings) _nextWarnings.RemoveAt(TacticalRules.MaxWarnings);
        }
        private void EnsureTerrainCache()
        {
            if (_world == null) return;
            if (_worldBlocks == null) _worldBlocks = Reflect.GetInstance(_world, "worldBlocks") as ushort[,];
            if (_dangerBlocks == null)
            {
                var table = new bool[64];
                for (ushort id = 1; id < table.Length; id++)
                {
                    var info = _world.GetBlockInfo(id);
                    table[id] = info != null && (info.hot || info.toxicity > 0);
                }
                _dangerBlocks = table;
            }
        }
        private void ScanTerrain()
        {
            float now = Time.unscaledTime;
            bool viewMoved = Mathf.Abs(_view.x - _lastTerrainView.x) >= 4f
                || Mathf.Abs(_view.y - _lastTerrainView.y) >= 4f
                || Mathf.Abs(_view.width - _lastTerrainView.width) >= 4f;
            if (now < _nextTerrain && (!viewMoved || now < _nextTerrainMove)) return;
            EnsureTerrainCache();
            if (_worldBlocks == null || _dangerBlocks == null) return;

            var min = _world.WorldToBlockPos(_view.min - Vector2.one * 8f);
            var max = _world.WorldToBlockPos(_view.max + Vector2.one * 8f);
            TacticalTerrainContour.Build(_worldBlocks, _dangerBlocks, min.x, min.y, max.x, max.y,
                _world.halfWidth, _world.halfHeight, _contourEdges);
            _terrain.Begin();
            for (int i = 0; i < _contourEdges.Count; i++)
            {
                var edge = _contourEdges[i];
                _terrain.Line(new Vector2(edge.Ax, edge.Ay), new Vector2(edge.Bx, edge.By),
                    edge.Danger ? DangerColor : TerrainColor, new Vector2(edge.Nx, edge.Ny));
            }

            _terrain.Commit();
            _lastTerrainView = _view;
            _nextTerrain = now + 0.25f;
            _nextTerrainMove = now + 0.08f;
        }
        private void DrawHud()
        {
            if(!VisibleOverlay())return;
            if(!_locatorOnly){_terrain?.Draw(_camera);_hazards?.Draw(_camera);}_labelCount=0;
            if(_markers==null)_markers=new TacticalCanvasSurface("LoongNova direction markers");
            _markers.Begin();
                for(int i=0;i<_warnings.Count+_bosses.Count+_traders.Count+_relics.Count;i++)
                {
                    int n=i-_warnings.Count;
                    bool boss=n>=0&&n<_bosses.Count;
                    bool trader=n>=_bosses.Count&&n<_bosses.Count+_traders.Count;
                    int ri = n - _bosses.Count - _traders.Count;
                    bool relic = ri >= 0 && ri < _relics.Count;
                    bool labelled = boss || trader || relic;
                    var warning=i<_warnings.Count?_warnings[i]:boss?_bosses[n]:trader?_traders[n-_bosses.Count]:_relics[ri];
                    var color=boss?BossColor:trader?TraderColor:relic?new Color(1,0.72f,0.2f,1):warning.Color;
                    var v=_camera.WorldToViewportPoint(warning.Position);
                    if(v.x>=0&&v.x<=1&&v.y>=0&&v.y<=1)
                    {
                        if(labelled)Plate(new Vector2(v.x*Screen.width,(1-v.y)*Screen.height+24),warning.Label,color);
                        continue;
                    }
                    var playerScreen=_camera.WorldToScreenPoint(_player);
                    var origin=new Vector2(Mathf.Clamp(playerScreen.x,100,Screen.width-100),Mathf.Clamp(Screen.height-playerScreen.y,100,Screen.height-100));
                    var targetScreen=new Vector2(v.x*Screen.width,(1-v.y)*Screen.height);
                    TacticalScreenGeometry.Edge(origin.x,origin.y,targetScreen.x,targetScreen.y,70,70,Screen.width-70,Screen.height-70,out float px,out float py);
                    var point=new Vector2(px,py);
                    var direction=targetScreen-origin;
                    float pulse=warning.Urgent?Mathf.PingPong(Time.unscaledTime*10f,1f):0f;
                    float alphaScale=labelled||warning.Urgent?1f:Mathf.Lerp(0.45f,1f,warning.Proximity);
                    var drawColor=new Color(color.r,color.g,color.b,color.a*alphaScale);
                    float arrowSize=labelled?25f:Mathf.Lerp(14f,warning.Below?24f:21f,warning.Proximity)+pulse*4f;
                    Arrow(point,direction,drawColor,arrowSize);
                    if(warning.Below&&!labelled&&direction.sqrMagnitude>=0.001f)
                        Arrow(point-direction.normalized*8f,direction,drawColor,Mathf.Lerp(9f,14f,warning.Proximity));
                    if(!labelled&&TacticalIcons.HasIcon(warning.Icon)&&direction.sqrMagnitude>=0.001f)
                        TacticalIcons.Draw(_markers,warning.Icon,point-direction.normalized*24f,Mathf.Lerp(7.5f,10f,warning.Proximity)+pulse*1.5f,drawColor);
                    if(labelled)Plate(point-direction.normalized*38,warning.Label,drawColor);
                }
                if(!_locatorOnly)
                {
                    for(int i=0;i<_onScreenIcons.Count;i++)
                    {
                        var icon=_onScreenIcons[i];
                        var v=_camera.WorldToViewportPoint(icon.Position);
                        if(v.x<0||v.x>1||v.y<0||v.y>1)continue;
                        var screenPos=new Vector2(v.x*Screen.width,(1f-v.y)*Screen.height-14f);
                        float r=icon.Urgent?8.5f+Mathf.PingPong(Time.unscaledTime*10f,2f):8.5f;
                        TacticalIcons.Draw(_markers,icon.Icon,screenPos,r,icon.Color);
                    }
                    var radLine=RadiationLine.line;
                    if(radLine!=null&&radLine.active)
                    {
                        float radY=radLine.transform.position.y;
                        if(radY>=_view.yMin&&radY<=_view.yMax)
                        {
                            var rv=_camera.WorldToViewportPoint(new Vector3(_player.x,radY,0f));
                            if(rv.y>=0f&&rv.y<=1f)
                            {
                                float sy=(1f-rv.y)*Screen.height;
                                _markers.Line(new Vector2(40f,sy),new Vector2(Screen.width-40f,sy),5f,new Color(0.01f,0.02f,0.03f,0.85f));
                                _markers.Line(new Vector2(40f,sy),new Vector2(Screen.width-40f,sy),2.2f,RadiationColor);
                            }
                        }
                        float dy=radY-_player.y;
                        string radLabel=dy>0f?string.Format(Registration.Text("tacticalRadLine"),dy):Registration.Text("tacticalRadLineInside");
                        Plate(new Vector2(Screen.width*0.5f,38f),radLabel,RadiationColor);
                        TacticalIcons.Draw(_markers,TacticalIcon.Radiation,new Vector2(Screen.width*0.5f-96f,38f),9.5f,RadiationColor);
                    }
                }
                for(int i=_locatorOnly?-1:SoundAlerts.Count-1;i>=0;i--)
                {
                    var alert=SoundAlerts[i];if(Time.unscaledTime>alert.Until){SoundAlerts.RemoveAt(i);continue;}
                    var v=_camera.WorldToScreenPoint(alert.Position);var center=new Vector2(v.x,Screen.height-v.y);
                    var origin=_camera.WorldToScreenPoint(_player);origin.y=Screen.height-origin.y;
                    TacticalScreenGeometry.Edge(origin.x,origin.y,center.x,center.y,90,90,Screen.width-90,Screen.height-90,out float x,out float y);
                    bool inside=center.x>=90&&center.x<=Screen.width-90&&center.y>=90&&center.y<=Screen.height-90;
                    var point=inside?center:new Vector2(x,y);
                    Arrow(point,center-(Vector2)origin,new Color(1,0.18f,0.08f,1),30);
                    float pulse=10f+Mathf.Sin(Time.unscaledTime*16f)*1.5f;
                    TacticalIcons.Draw(_markers,TacticalIcon.Sound,point-Vector2.up*22f,pulse,SoundColor);
                    Plate(point+Vector2.up*34,Registration.Text("tacticalSoundCharging"),new Color(1,0.18f,0.08f,1));
                }
            _markers.Finish();
        }
        private void Plate(Vector2 point,string label,Color color)
        {
            var rect=new Rect(Mathf.Clamp(point.x-83,8,Screen.width-174),Mathf.Clamp(point.y-14,8,Screen.height-38),166,28);
            for(int attempt=0;attempt<18;attempt++)
            {
                bool overlap=false;for(int i=0;i<_labelCount;i++)if(rect.Overlaps(_labelRects[i])){overlap=true;break;}
                if(!overlap)break;
                rect.y=rect.y>Screen.height/2?rect.y-32:rect.y+32;
                rect.y=Mathf.Clamp(rect.y,8,Screen.height-38);
            }
            if(_labelCount<_labelRects.Length)_labelRects[_labelCount++]=rect;
            _markers.Rect(rect, new Color(0.015f, 0.025f, 0.04f, 0.80f));
            _markers.Rect(new Rect(rect.x, rect.y, rect.width, 1.5f), new Color(color.r, color.g, color.b, 0.65f));
            _markers.Rect(new Rect(rect.x, rect.y, 3f, rect.height), color);
            _markers.Label(rect, label);
        }
        private void Arrow(Vector2 point,Vector2 direction,Color color,float size)
        {
            if(direction.sqrMagnitude<0.001f)return;
            var d=direction.normalized;var side=new Vector2(-d.y,d.x);
            var a=point-d*size+side*(size*0.65f);var c=point-d*size-side*(size*0.65f);
            var outline=new Color(0.01f,0.02f,0.03f,0.9f*color.a);
            _markers.Line(a,point,6f,outline);_markers.Line(point,c,6f,outline);
            _markers.Line(a,point,3f,color);_markers.Line(point,c,3f,color);
        }
        private static void ClearTargets() { Targets.Clear(); Known.Clear(); SoundAlerts.Clear(); _seeded=false; }
        private void OnDisable() { _terrain?.Show(false); _hazards?.Show(false); _markers?.Show(false); TacticalGogglesPatches.Reset(); }
        private void OnDestroy() { _terrain?.Dispose(); _hazards?.Dispose(); _markers?.Dispose(); TacticalCanvasSurface.ReleaseRoot(); ClearTargets(); TacticalGogglesPatches.Reset(); }
    }
}
