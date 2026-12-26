using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Helpers;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class CompanionDrone : MonoBehaviour
    {
        private static readonly Dictionary<int, CompanionDrone> ByItem = new Dictionary<int, CompanionDrone>();
        private static readonly Dictionary<int, double> DropCooldowns = new Dictionary<int, double>();
        private static readonly HashSet<int> PlayerDroppedItems = new HashSet<int>();
        private static float _nextBroadcastAt;
        private static int _groundMask;
        private static WorldGeneration _cachedWorld;
        private static ushort[,] _cachedBlocks;

        private readonly PendingActions _requests = new PendingActions();
        private readonly Dictionary<int, float> _unreachableItems = new Dictionary<int, float>();
        private bool _cycleQueued;
        private bool _loggedError;
        private double _pendingDrain;
        private Vector2 _lastPublishedPos;
        private bool _hasPublishedPos;
        private Vector2 _lastPathGoal;
        private bool _hasPathGoal;
        private bool _lastPathPartial;

        private static bool _mpLookupAttempted;
        private static MethodInfo _forceLoadMethod;
        private static MethodInfo _tryGetSyncInfoMethod;
        private static MethodInfo _writeContainerInfoMethod;

        public Item Item { get; private set; }
        public DronePowerState State { get; } = new DronePowerState();
        public bool Known { get; internal set; }

        // Extension hooks for combat / trap disarm modules
        public IDroneCombatModule CombatModule { get; set; } = new DroneSentryModule();
        public IDroneTrapDisarmModule TrapDisarmModule { get; set; }

        private double _settledAt;
        private int _lastPublishedRevision = -1;
        private bool _wasWorking;

        private DroneFollowerVisual _visual;
        private GameObject _dockedVisual;
        private SpriteRenderer _dockedRenderer;
        private Vector2 _dronePos;
        private bool _hasDronePos;
        private Vector2 _remoteTargetPos;
        private bool _hasRemotePos;
        private float _nextScanAt;
        private Item _targetItem;
        private readonly List<Vector2> _waypoints = new List<Vector2>();
        private int _waypointIndex;
        private float _nextPathAt;
        private DroneVisualPhase _phase = DroneVisualPhase.Docked;
        private float _recallElapsed;
        private Vector2 _velocity;
        private float _smoothFacing = 1f;
        private bool _hasFacing;
        private float _smoothTilt;
        private float _hoverPhase;
        private Vector2 _lastPointerTarget;
        private bool _hasPointerTarget;

        public static CompanionDrone For(Item item)
        {
            if (item == null) return null;
            if (!item.TryGetComponent<CompanionDrone>(out var drone))
                drone = item.gameObject.AddComponent<CompanionDrone>();
            drone.Bind(item);
            return drone;
        }

        private void Awake() => Bind(GetComponent<Item>());

        private void Bind(Item item)
        {
            if (item == null) return;
            Item = item;
            ByItem[item.GetInstanceID()] = this;
            _hoverPhase = (item.GetInstanceID() & 255) * 0.05f;
            if (double.IsNaN(_settledAt) || _settledAt <= 0.0)
                _settledAt = WorldTime();
        }

        private void OnDestroy()
        {
            if (Item != null && ByItem.TryGetValue(Item.GetInstanceID(), out var existing) && ReferenceEquals(existing, this))
                ByItem.Remove(Item.GetInstanceID());
            DestroyDockedVisual();
            DestroyVisual();
        }

        public static void ClearRegistry()
        {
            foreach (var kv in ByItem)
            {
                if (kv.Value != null)
                {
                    kv.Value.DestroyDockedVisual();
                    kv.Value.DestroyVisual();
                }
            }
            ByItem.Clear();
            DropCooldowns.Clear();
            PlayerDroppedItems.Clear();
            _nextBroadcastAt = 0f;
            _cachedWorld = null;
            _cachedBlocks = null;
        }

        internal static CompanionDrone Worn(Body body)
        {
            if (body == null) return null;
            var item = body.GetWearableBySlotID(DroneCatalog.WearSlotId);
            return item != null && item.id == DroneCatalog.Id ? For(item) : null;
        }

        internal static void MarkPlayerDropped(Item item)
        {
            if (item != null) PlayerDroppedItems.Add(item.GetInstanceID());
        }

        internal static void ClearPlayerDropped(Item item)
        {
            if (item != null) PlayerDroppedItems.Remove(item.GetInstanceID());
        }

        internal static void RecordDroppedItem(Item item)
        {
            if (item == null) return;
            DropCooldowns[item.GetInstanceID()] = Time.unscaledTime + DroneCatalog.DropIgnoreSeconds;
        }

        private static bool IsInDropCooldown(Item item)
        {
            if (item == null) return true;
            if (!DropCooldowns.TryGetValue(item.GetInstanceID(), out double until))
                return false;
            if (DronePickupRules.ShouldIgnoreForDrop(Time.unscaledTime, until))
                return true;
            DropCooldowns.Remove(item.GetInstanceID());
            return false;
        }

        public static void Tick()
        {
            float dt = Time.deltaTime;
            bool authoritative = !Mp.IsRunning || Mp.IsServer;
            List<int> stale = null;

            foreach (var kv in ByItem)
            {
                var drone = kv.Value;
                if (drone == null || drone.Item == null)
                {
                    if (stale == null) stale = new List<int>();
                    stale.Add(kv.Key);
                    continue;
                }
                try
                {
                    drone.Step(dt, authoritative);
                }
                catch (Exception error)
                {
                    if (!drone._loggedError)
                    {
                        drone._loggedError = true;
                        LoongNovaPlugin.Log?.Warn("CompanionDrone step failed: " + error.GetBaseException().Message);
                    }
                }
            }

            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                    ByItem.Remove(stale[i]);
            }

            if (Mp.IsRunning && Mp.IsServer && Time.unscaledTime >= _nextBroadcastAt)
            {
                _nextBroadcastAt = Time.unscaledTime + (1f / 12f);
                foreach (var kv in ByItem)
                {
                    var drone = kv.Value;
                    if (drone != null && drone.Item != null)
                        drone.PublishVisualState(false);
                }
            }
        }

        public void Refresh()
        {
            Settle();
            if (Item == null) return;
            if (Item.TryGetComponent<Container>(out var cont))
            {
                cont.maxWeight = DroneCatalog.Capacity;
                cont.maxWeightPerItem = DroneCatalog.MaxWeightPerItem;
                cont.encumberanceMult = DroneCatalog.EncumbranceMultiplier(State.HasPower);
            }
        }

        public void Settle()
        {
            double now = WorldTime();
            if (_settledAt <= 0.0)
            {
                _settledAt = now;
                return;
            }
            double elapsed = Math.Max(0.0, now - _settledAt);
            _settledAt = now;

            if (Mp.IsRunning && !Mp.IsServer) return;
            if (elapsed <= 0.0001 || Item == null) return;

            var owner = FindWearer();
            if (owner == null || !State.IsDeployedActive) return;

            double rate = State.DrainRate(_wasWorking);
            if (rate > 0.0)
            {
                _pendingDrain += elapsed * rate;
                if (_pendingDrain >= 0.1 || State.Energy - _pendingDrain <= 0.0)
                {
                    double amount = _pendingDrain;
                    _pendingDrain = 0.0;
                    State.Drain(amount);
                }
            }
        }

        private void Step(float dt, bool authoritative)
        {
            var owner = FindWearer();
            if (owner == null)
            {
                (CombatModule as DroneSentryModule)?.ClearTarget();
                _phase = DroneVisualPhase.Docked;
                _recallElapsed = 0f;
                _wasWorking = false;
                _targetItem = null;
                _waypoints.Clear();
                _hasDronePos = false;
                _hasRemotePos = false;
                _velocity = Vector2.zero;
                _smoothTilt = 0f;
                _hasFacing = false;
                DestroyDockedVisual();
                DestroyVisual();
                return;
            }

            if (authoritative)
                Settle();

            Vector2 dockPos = Item != null ? (Vector2)Item.transform.position : (Vector2)owner.transform.position;
            bool active = State.IsDeployedActive;
            bool arrived = !_hasDronePos || Vector2.Distance(_dronePos, dockPos) <= DroneCatalog.RecallArriveDistance;
            var prev = _phase;
            _phase = DroneVisualRules.NextPhase(_phase, true, active, arrived, _recallElapsed >= DroneCatalog.RecallTimeoutSeconds);

            if (_phase == DroneVisualPhase.Docked)
            {
                (CombatModule as DroneSentryModule)?.ClearTarget();
                _recallElapsed = 0f;
                _wasWorking = false;
                _targetItem = null;
                _waypoints.Clear();
                _hasDronePos = false;
                _hasRemotePos = false;
                _velocity = Vector2.zero;
                _smoothTilt = 0f;
                _hasFacing = false;
                DestroyVisual();
                SyncDockedVisual(owner, DroneVisualRules.ShowDockedOnArm(true, _phase));
                return;
            }

            if (_phase == DroneVisualPhase.Recalling)
            {
                (CombatModule as DroneSentryModule)?.ClearTarget();
                _wasWorking = false;
                _targetItem = null;
                _waypoints.Clear();
                _recallElapsed += dt;
                DestroyDockedVisual();
                EnsureVisual(owner);
                _velocity = DroneFlightMotion.StepVelocity(_velocity, _dronePos, dockPos, Vector2.Distance(_dronePos, dockPos), dt, false, true);
                _dronePos += _velocity * dt;
                UpdateVisualTransform(false, dt, false);
                if (Vector2.Distance(_dronePos, dockPos) <= DroneCatalog.RecallArriveDistance ||
                    _recallElapsed >= DroneCatalog.RecallTimeoutSeconds)
                {
                    _phase = DroneVisualPhase.Docked;
                    _recallElapsed = 0f;
                    _hasDronePos = false;
                    _hasRemotePos = false;
                    _velocity = Vector2.zero;
                    _smoothTilt = 0f;
                    DestroyVisual();
                    SyncDockedVisual(owner, true);
                }
                return;
            }

            _recallElapsed = 0f;
            if (prev == DroneVisualPhase.Docked)
            {
                _dronePos = dockPos;
                _hasDronePos = true;
                _remoteTargetPos = dockPos;
                _smoothFacing = owner.isRight ? 1f : -1f;
                _hasFacing = true;
                _velocity = new Vector2(-_smoothFacing * 3.5f, 4.5f);
            }

            DestroyDockedVisual();
            EnsureVisual(owner);

            if (authoritative)
                StepAuthoritative(owner, dt);
            else
                StepClientVisual(owner, dt);
        }

        private void StepAuthoritative(Body owner, float dt)
        {
            Vector2 homePos = GetHoverTarget(owner, dt);
            if (!_hasDronePos)
            {
                _dronePos = homePos;
                _hasDronePos = true;
            }

            Vector2 goalPos = homePos;
            bool working = false;
            bool allowRecallTeleport = true;

            if (!State.IsSentryActive)
                (CombatModule as DroneSentryModule)?.ClearTarget();

            if (State.IsPickupActive)
            {
                if (Time.unscaledTime >= _nextScanAt)
                {
                    _nextScanAt = Time.unscaledTime + 0.12f;
                    RefreshPickupTarget(owner);
                }

                if (IsTargetStillValid(_targetItem, owner))
                {
                    goalPos = _targetItem.transform.position;
                    working = true;
                }
                else
                {
                    _targetItem = null;
                }
            }
            else if (State.IsLightActive)
            {
                _targetItem = null;
                if (owner.conscious)
                {
                    goalPos = ResolveLightGoal(owner, homePos);
                    working = true;
                    allowRecallTeleport = false;
                }
            }
            else if (State.IsSentryActive)
            {
                _targetItem = null;
                if (CombatModule is DroneSentryModule sentry)
                {
                    if (Time.unscaledTime >= _nextScanAt)
                    {
                        _nextScanAt = Time.unscaledTime + 0.12f;
                        sentry.UpdateTargeting(owner, _dronePos, Time.unscaledTime);
                    }
                    if (sentry.TryGetPursuitGoal(owner, _dronePos, out Vector2 pursuitGoal))
                    {
                        goalPos = pursuitGoal;
                        working = true;
                        allowRecallTeleport = false;
                    }
                }
            }
            else
            {
                _targetItem = null;
            }

            _wasWorking = working;

            if (Vector2.Distance(_dronePos, homePos) > DroneCatalog.MaxTetherRadius)
            {
                _dronePos = homePos;
                _velocity = Vector2.zero;
                _waypoints.Clear();
            }

            bool allowPartial = State.IsLightActive;
            bool goalBlocked = IsWorldCellBlocked(goalPos);
            bool directLos = !goalBlocked && HasLineOfSight(_dronePos, goalPos);
            if (directLos)
            {
                // Open sightline: update live target directly every frame with zero A* latency.
                if (_waypoints.Count == 1)
                    _waypoints[0] = goalPos;
                else
                {
                    _waypoints.Clear();
                    _waypoints.Add(goalPos);
                }
                _waypointIndex = 0;
                _lastPathGoal = goalPos;
                _hasPathGoal = true;
                _lastPathPartial = false;
            }
            else if (_waypoints.Count > 0 && !_lastPathPartial && !goalBlocked
                     && Vector2.Distance(goalPos, _lastPathGoal) <= 2.5f
                     && HasLineOfSight(_waypoints[_waypoints.Count - 1], goalPos))
            {
                _waypoints[_waypoints.Count - 1] = goalPos;
                _lastPathGoal = goalPos;
            }
            else
            {
                float cooldown = State.IsLightActive ? 0.08f : 0.15f;
                bool movedEnough = !_hasPathGoal || Vector2.Distance(goalPos, _lastPathGoal) > 0.6f;
                if (_waypoints.Count == 0 || (Time.unscaledTime >= _nextPathAt && movedEnough))
                {
                    _nextPathAt = Time.unscaledTime + cooldown;
                    _lastPathGoal = goalPos;
                    _hasPathGoal = true;
                    RecomputePath(goalPos, homePos, allowRecallTeleport, allowPartial);
                }
            }

            FollowPath(goalPos, dt, homePos, working);

            if (State.IsPickupActive && working && _targetItem != null &&
                Vector2.Distance(_dronePos, _targetItem.transform.position) <= DroneCatalog.PickupDistance)
            {
                TryPickupTarget(_targetItem);
                _targetItem = null;
                _waypoints.Clear();
            }

            if (State.IsSentryActive && CombatModule != null && CombatModule.IsEnabled)
                CombatModule.Tick(new DroneModuleContext(Item, owner, _dronePos, State.Mode, State.HasPower, dt));
            if (TrapDisarmModule != null && TrapDisarmModule.IsEnabled)
                TrapDisarmModule.Tick(new DroneModuleContext(Item, owner, _dronePos, State.Mode, State.HasPower, dt));

            UpdateVisualTransform(State.IsDeployedActive, dt, State.IsLightActive);
        }

        private Vector2 ResolveLightGoal(Body owner, Vector2 fallbackPos)
        {
            Vector2 ownerPos = owner.transform.position;
            Vector2 rawPointer = owner.targetLookPos;
            bool isLocalOwner = PlayerCamera.main != null && PlayerCamera.main.body == owner;
            if (isLocalOwner)
            {
                bool overUi = UnityEngine.EventSystems.EventSystem.current != null &&
                              UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
                if ((overUi || PauseHandler.paused) && _hasPointerTarget)
                {
                    rawPointer = _lastPointerTarget;
                }
                else
                {
                    _lastPointerTarget = rawPointer;
                    _hasPointerTarget = true;
                }
            }

            Vector2 clamped = DroneSentryRules.ComputeLightTarget(ownerPos, rawPointer, DroneCatalog.LightFollowRadius);
            int groundMask = GroundMask;
            if (Physics2D.OverlapCircle(clamped, 0.25f, groundMask) != null)
            {
                if (_hasDronePos)
                {
                    Vector2 delta = clamped - _dronePos;
                    float len = delta.magnitude;
                    if (len > 0.01f)
                    {
                        var hit = Physics2D.Linecast(_dronePos, clamped, groundMask);
                        if (hit.collider != null)
                        {
                            Vector2 dir = delta / len;
                            Vector2 pulled = hit.point - dir * 0.65f;
                            if (Physics2D.OverlapCircle(pulled, 0.25f, groundMask) == null)
                                return pulled;
                        }
                    }
                }
                // Let DronePathfinder (allowPartial: true) stop at the closest reachable open cell instead of snapping back to player.
                return clamped;
            }
            return clamped;
        }

        private void StepClientVisual(Body owner, float dt)
        {
            Vector2 target = _hasRemotePos ? _remoteTargetPos : GetHoverTarget(owner, dt);
            if (!_hasDronePos)
            {
                _dronePos = target;
                _hasDronePos = true;
                _velocity = Vector2.zero;
            }
            else
            {
                float dist = Vector2.Distance(_dronePos, target);
                if (dist > DroneCatalog.MaxTetherRadius)
                {
                    _dronePos = target;
                    _velocity = Vector2.zero;
                }
                else
                {
                    bool clientWorking = State.IsLightActive || State.IsPickupActive || State.IsSentryActive;
                    _velocity = DroneFlightMotion.StepVelocity(_velocity, _dronePos, target, dist, dt, clientWorking, _phase == DroneVisualPhase.Recalling);
                    _dronePos += _velocity * dt;
                }
            }
            UpdateVisualTransform(State.IsDeployedActive, dt, State.IsLightActive);
        }

        private void RecomputePath(Vector2 goalPos, Vector2 homePos, bool allowRecallTeleport, bool allowPartial)
        {
            _waypoints.Clear();
            _waypointIndex = 0;

            var result = DronePathfinder.FindPath(_dronePos, goalPos, IsCellBlocked, HasLineOfSight, allowPartial);
            _lastPathPartial = result.IsPartial;
            if (result.NeedsRecall)
            {
                if (State.IsPickupActive && _targetItem != null)
                {
                    _unreachableItems[_targetItem.GetInstanceID()] = Time.unscaledTime + 3.0f;
                    _targetItem = null;
                    _hasPathGoal = false;
                }
                if (State.IsSentryActive && CombatModule is DroneSentryModule sentry && sentry.CurrentTarget != null)
                {
                    sentry.MarkTargetUnreachable(sentry.CurrentTarget, Time.unscaledTime);
                    _waypoints.Add(homePos);
                    return;
                }
                if (allowRecallTeleport)
                {
                    _dronePos = homePos;
                    _velocity = Vector2.zero;
                    _waypoints.Add(homePos);
                    return;
                }

                _waypoints.Add(_dronePos);
                return;
            }
            if (result.Waypoints != null && result.Waypoints.Count > 0)
                _waypoints.AddRange(result.Waypoints);
            else
                _waypoints.Add(allowPartial ? _dronePos : goalPos);
        }

        private void FollowPath(Vector2 goalPos, float dt, Vector2 homePos, bool isWorking)
        {
            if (_waypoints.Count == 0)
            {
                MoveTowards(goalPos, dt, isWorking);
                return;
            }

            if (_waypointIndex >= _waypoints.Count)
                _waypointIndex = _waypoints.Count - 1;

            // Lookahead shortcut: skip intermediate corners once the next waypoint is directly visible.
            while (_waypointIndex < _waypoints.Count - 1 &&
                   HasLineOfSight(_dronePos, _waypoints[_waypointIndex + 1]))
            {
                _waypointIndex++;
            }

            float arriveRadius = Mathf.Max(0.75f, _velocity.magnitude * dt * 1.6f);
            while (_waypointIndex < _waypoints.Count - 1)
            {
                Vector2 curWp = _waypoints[_waypointIndex];
                float distToWp = Vector2.Distance(_dronePos, curWp);
                if (distToWp <= arriveRadius)
                {
                    _waypointIndex++;
                    continue;
                }
                Vector2 nextWp = _waypoints[_waypointIndex + 1];
                if (distToWp <= 1.8f && Vector2.Dot(nextWp - curWp, _dronePos - curWp) > 0f)
                {
                    _waypointIndex++;
                    continue;
                }
                break;
            }

            Vector2 wp = _waypoints[_waypointIndex];
            // Measure remaining distance along the actual smoothed path (handles partial wall-side hovers cleanly).
            float remainingDist = Vector2.Distance(_dronePos, wp);
            for (int i = _waypointIndex; i < _waypoints.Count - 1; i++)
                remainingDist += Vector2.Distance(_waypoints[i], _waypoints[i + 1]);

            _velocity = DroneFlightMotion.StepVelocity(_velocity, _dronePos, wp, remainingDist, dt, isWorking, false);
            _dronePos += _velocity * dt;

            if (Vector2.Distance(_dronePos, homePos) > DroneCatalog.MaxTetherRadius)
            {
                _dronePos = homePos;
                _velocity = Vector2.zero;
            }
        }

        private void MoveTowards(Vector2 target, float dt, bool isWorking)
        {
            float dist = Vector2.Distance(_dronePos, target);
            if (dist > DroneCatalog.MaxTetherRadius)
            {
                _dronePos = target;
                _velocity = Vector2.zero;
            }
            else
            {
                _velocity = DroneFlightMotion.StepVelocity(_velocity, _dronePos, target, dist, dt, isWorking, false);
                _dronePos += _velocity * dt;
            }
        }

        private static int GroundMask
        {
            get
            {
                if (_groundMask == 0) _groundMask = LayerMask.GetMask("Ground");
                return _groundMask;
            }
        }

        private static bool IsWorldCellBlocked(Vector2 worldPos) =>
            IsCellBlocked((int)Math.Floor(worldPos.x), (int)Math.Floor(worldPos.y));

        private static bool IsCellBlocked(int x, int y)
        {
            var world = WorldGeneration.world;
            if (world == null) return false;
            if (!ReferenceEquals(_cachedWorld, world))
            {
                _cachedWorld = world;
                _cachedBlocks = Reflect.GetInstance(world, "worldBlocks") as ushort[,];
            }
            var blocks = _cachedBlocks;
            if (blocks != null)
            {
                int bx = x + (int)world.halfWidth;
                int by = y + (int)world.halfHeight;
                if (bx < 0 || by < 0 || bx >= blocks.GetLength(0) || by >= blocks.GetLength(1))
                    return true;
                return blocks[bx, by] != 0;
            }
            try
            {
                return Physics2D.OverlapBox(new Vector2(x + 0.5f, y + 0.5f), new Vector2(0.75f, 0.75f), 0f, GroundMask) != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            try
            {
                return Physics2D.Linecast(from, to, GroundMask).collider == null;
            }
            catch
            {
                return true;
            }
        }

        private void RefreshPickupTarget(Body owner)
        {
            if (Item == null || !Item.TryGetComponent<Container>(out var cont))
            {
                _targetItem = null;
                return;
            }

            if (IsTargetStillValid(_targetItem, owner))
                return;

            _targetItem = null;
            Vector2 center = owner.transform.position;
            Collider2D[] hits = Physics2D.OverlapCircleAll(center, DroneCatalog.PickupRadius);
            float bestDist = float.MaxValue;
            Item best = null;

            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var candidate = col.GetComponentInParent<Item>();
                if (candidate == null || candidate == Item) continue;
                if (!IsTargetStillValid(candidate, owner)) continue;

                float d = Vector2.Distance(center, candidate.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = candidate;
                }
            }

            _targetItem = best;
        }

        private bool IsTargetStillValid(Item candidate, Body owner)
        {
            if (candidate == null || owner == null || Item == null) return false;
            if (Item.TryGetParentContainer(out _)) return false;
            if (!Item.TryGetComponent<Container>(out var cont)) return false;
            if (PlayerDroppedItems.Contains(candidate.GetInstanceID())) return false;
            if (_unreachableItems.TryGetValue(candidate.GetInstanceID(), out float retryAt))
            {
                if (Time.unscaledTime < retryAt) return false;
                _unreachableItems.Remove(candidate.GetInstanceID());
            }

            bool isValid = candidate.gameObject.activeInHierarchy && candidate.rb != null;
            bool inContainer = candidate.transform.parent != null &&
                               candidate.transform.parent.GetComponent<Container>() != null;
            bool isNonEmptyContainer = candidate.TryGetComponent<Container>(out var childCont) &&
                                       childCont.GetHoldingWeight() > 0f;
            bool isEquippedOrHeld = candidate.transform.parent != null &&
                                    candidate.transform.parent.GetComponentInParent<Body>() != null;
            bool noAutoPickup = candidate.Stats != null && candidate.Stats.HasTag("noautopickup");
            float ownerDist = Vector2.Distance(owner.transform.position, candidate.transform.position);
            float itemDist = Vector2.Distance(Item.transform.position, candidate.transform.position);
            float speed = candidate.rb != null ? candidate.rb.velocity.magnitude : 0f;

            return DronePickupRules.IsEligibleCandidate(
                isValid,
                isEquippedOrHeld,
                inContainer,
                isNonEmptyContainer,
                noAutoPickup,
                ownerDist <= DroneCatalog.PickupRadius && itemDist < 9.8f,
                speed,
                IsInDropCooldown(candidate),
                CanHoldOrMergeScrap(cont, candidate));
        }

        private static bool CanHoldOrMergeScrap(Container cont, Item candidate)
        {
            if (cont == null || candidate == null) return false;
            if (cont.CanHoldItem(candidate)) return true;
            if (!DroneScrapMerger.IsAutoMergeScrap(candidate.id) || candidate.Stats == null || !candidate.Stats.combineable)
                return false;

            float holding = cont.GetHoldingWeight();
            foreach (Transform child in cont.transform)
            {
                if (!child.TryGetComponent<Item>(out var existing) || existing.id != candidate.id)
                    continue;
                float transfer = DroneScrapMerger.ComputeTransfer(existing.condition, candidate.condition);
                if (transfer <= 0f) continue;
                float addedWeight = existing.Stats != null ? existing.Stats.weight * transfer : 0f;
                if (holding + addedWeight <= cont.maxWeight + 0.001f &&
                    (existing.Stats == null || existing.Stats.weight * (existing.condition + transfer) <= cont.maxWeightPerItem + 0.001f))
                {
                    return true;
                }
            }
            return false;
        }

        private void TryPickupTarget(Item target)
        {
            if (target == null || Item == null || !Item.TryGetComponent<Container>(out var cont)) return;

            if (DroneScrapMerger.IsAutoMergeScrap(target.id) && target.Stats != null && target.Stats.combineable)
            {
                bool mergedAny = false;
                float holding = cont.GetHoldingWeight();
                foreach (Transform child in cont.transform)
                {
                    if (!child.TryGetComponent<Item>(out var existing) || existing.id != target.id)
                        continue;
                    float transfer = DroneScrapMerger.ComputeTransfer(existing.condition, target.condition);
                    if (transfer <= 0f) continue;
                    float unitWeight = existing.Stats != null ? existing.Stats.weight : 0f;
                    if (holding + unitWeight * transfer > cont.maxWeight + 0.001f)
                        continue;
                    if (unitWeight * (existing.condition + transfer) > cont.maxWeightPerItem + 0.001f)
                        continue;

                    existing.condition += transfer;
                    target.condition -= transfer;
                    holding += unitWeight * transfer;
                    mergedAny = true;
                    if (target.condition <= 0.001f) break;
                }

                if (mergedAny)
                    Sound.Play("combine", cont.transform.position);

                if (target.condition <= 0.001f)
                {
                    UnityEngine.Object.Destroy(target.gameObject);
                    if (PlayerCamera.main != null && PlayerCamera.main.currentContainer == cont)
                        PlayerCamera.main.RepopulateContainer();
                    return;
                }
            }

            if (!cont.CanHoldItem(target)) return;

            bool loaded = false;
            if (!Mp.IsRunning)
            {
                cont.LoadItem(target);
                loaded = target.transform.parent == cont.transform;
            }
            else if (Mp.IsServer)
            {
                EnsureMpSyncMethods();
                if (_forceLoadMethod != null)
                {
                    _forceLoadMethod.Invoke(null, new object[] { target, cont });
                    loaded = target.transform.parent == cont.transform;
                    if (loaded && _tryGetSyncInfoMethod != null && _writeContainerInfoMethod != null)
                    {
                        object[] args = { target, null };
                        if ((bool)_tryGetSyncInfoMethod.Invoke(null, args) && args[1] != null)
                            _writeContainerInfoMethod.Invoke(args[1], null);
                    }
                }
            }

            if (loaded && PlayerCamera.main != null && PlayerCamera.main.currentContainer == cont)
                PlayerCamera.main.RepopulateContainer();
            else if (!loaded)
                RecordDroppedItem(target);
        }

        private static void EnsureMpSyncMethods()
        {
            if (_mpLookupAttempted) return;
            _mpLookupAttempted = true;
            try
            {
                var itemSync = Reflect.Type("Together.ItemSync");
                if (itemSync == null) return;
                _forceLoadMethod = itemSync.GetMethod("Container_ForceLoadItem", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                _tryGetSyncInfoMethod = itemSync.GetMethod("TryGetItemSyncInfo", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                var syncInfo = Reflect.Type("Together.ItemSync+SyncInfo") ?? Reflect.Type("Together.ItemSync/SyncInfo");
                if (syncInfo != null)
                    _writeContainerInfoMethod = syncInfo.GetMethod("WriteContainerInfo", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch (Exception ex)
            {
                LoongNovaPlugin.Log?.Warn("CompanionDrone MP sync lookup failed: " + ex.Message);
            }
        }

        private Vector2 GetHoverTarget(Body owner, float dt)
        {
            float targetFacing = owner.isRight ? 1f : -1f;
            if (!_hasFacing)
            {
                _smoothFacing = targetFacing;
                _hasFacing = true;
            }
            else
            {
                float blend = dt > 0f ? 1f - Mathf.Exp(-3.2f * dt) : 0f;
                _smoothFacing += (targetFacing - _smoothFacing) * blend;
            }

            var head = owner.LimbByName("Head");
            Vector2 anchor = (head != null && !head.dismembered)
                ? (Vector2)head.transform.position
                : (Vector2)owner.transform.position + Vector2.up * 1.4f;

            float t = Time.unscaledTime + _hoverPhase;
            float swayX = Mathf.Sin(t * 1.35f) * 0.28f;
            float swayY = Mathf.Sin(t * 2.15f) * 0.22f + Mathf.Cos(t * 0.85f) * 0.10f;

            int groundMask = GroundMask;
            Vector2 candidate = anchor + new Vector2(-_smoothFacing * DroneCatalog.HoverOffsetX + swayX, DroneCatalog.HoverOffsetY + swayY);
            if (Physics2D.OverlapCircle(candidate, 0.35f, groundMask) == null)
                return candidate;

            Vector2 lowered = anchor + new Vector2(-_smoothFacing * 1.35f + swayX * 0.5f, 0.35f + swayY * 0.4f);
            if (Physics2D.OverlapCircle(lowered, 0.3f, groundMask) == null)
                return lowered;

            return anchor + Vector2.up * 0.2f;
        }

        private Body FindWearer()
        {
            if (Item == null) return null;
            var body = Item.GetComponentInParent<Body>();
            if (body == null) return null;
            var limb = body.LimbByName(DroneCatalog.WearLimb);
            if (limb != null && !limb.dismembered && body.GetWearableBySlotID(DroneCatalog.WearSlotId, limb) == Item)
                return body;
            return body.GetWearableBySlotID(DroneCatalog.WearSlotId) == Item ? body : null;
        }

        private void EnsureVisual(Body owner)
        {
            if (_visual != null) return;
            var go = new GameObject("LoongNovaCompanionDroneVisual");
            int descLayer = LayerMask.NameToLayer("Descriptor");
            if (descLayer >= 0) go.layer = descLayer;
            _visual = go.AddComponent<DroneFollowerVisual>();
            _visual.Initialize(this, owner);
        }

        private void UpdateVisualTransform(bool active, float dt, bool boostLight = false)
        {
            if (_visual != null)
            {
                float targetTilt = DroneFlightMotion.BankAngleDegrees(_velocity.x);
                float blend = dt > 0f ? 1f - Mathf.Exp(-10f * dt) : 0f;
                _smoothTilt += (targetTilt - _smoothTilt) * blend;
                _visual.UpdateVisual(_dronePos, active, _smoothTilt, boostLight);
            }
        }

        private void DestroyVisual()
        {
            if (_visual != null)
            {
                Destroy(_visual.gameObject);
                _visual = null;
            }
        }

        public void Request(string op, Body body, Item arg = null)
        {
            if (Item == null || body == null) return;
            if (!Mp.IsRunning || Mp.IsServer)
            {
                Execute(op, body, arg);
                return;
            }

            if (op == "read" && Known) return;
            _requests.Expire(Time.unscaledTime, out _);
            if (_requests.Count >= 4 || !LoongNovaPlugin.Service.Ready)
            {
                if (op == "cycle-mode") _cycleQueued = true;
                return;
            }

            int itemId = NetworkAccess.Id(Item);
            int argId = arg != null ? NetworkAccess.Id(arg) : 0;
            if (itemId == 0 || (arg != null && argId == 0)) return;

            string request = Guid.NewGuid().ToString("N");
            var connection = NetworkAccess.Connection;
            _requests.Add(request, op, Time.unscaledTime);
            bool sent = Mp.RequestServer(WeaponService.Channel, new JObject
            {
                ["operation"] = op,
                ["request"] = request,
                ["gun"] = itemId,
                ["arg"] = argId
            }, reply =>
            {
                if (!_requests.Finish(request) || !ReferenceEquals(connection, NetworkAccess.Connection))
                    return;
                if (reply is JObject obj && obj.Value<bool?>("ok") == true && obj["state"] != null)
                {
                    Known = true;
                    State.Restore(obj["state"]);
                }
                if (_cycleQueued && _requests.Count == 0)
                {
                    _cycleQueued = false;
                    var owner = FindWearer() ?? body;
                    if (owner != null) Request("cycle-mode", owner);
                }
            });
            if (!sent) _requests.Finish(request);
        }

        internal JObject Execute(string op, Body body, Item arg)
        {
            if (Item == null || body == null || !NetworkAccess.CanAccess(body, Item))
                return new JObject { ["ok"] = false };

            Settle();
            if (op == "load")
            {
                if (arg == null || arg.id != Registration.CellId || State.Loaded || !BeltPowerState.Finite(arg.condition)
                    || !NetworkAccess.CanAccess(body, arg))
                    return new JObject { ["ok"] = false, ["state"] = State.Capture() };
                float energy = Mathf.Clamp01(arg.condition) * EnergyState.Capacity;
                State.SetEnergy(true, energy, arg.favourited);
                UnityEngine.Object.Destroy(arg.gameObject);
                Sound.Play("batteryinsert", transform.position);
            }
            else if (op == "eject")
            {
                if (!State.Loaded)
                    return new JObject { ["ok"] = false, ["state"] = State.Capture() };
                SpawnEjectedCell(body, (float)State.Energy, State.Favourite);
                State.SetEnergy(false, 0f, false);
                Sound.Play("batteryinsert", transform.position);
            }
            else if (op == "cycle-mode")
            {
                State.CycleMode();
            }
            else if (op != "read")
            {
                return new JObject { ["ok"] = false };
            }

            Known = true;
            if (Mp.IsRunning && Mp.IsServer)
                PublishVisualState(true);

            return new JObject
            {
                ["ok"] = true,
                ["state"] = State.Capture()
            };
        }

        private static void SpawnEjectedCell(Body body, float energy, bool fav)
        {
            Vector2 pos = body != null ? (Vector2)body.transform.position : Vector2.zero;
            var made = CustomInstantiate.InstantiateReturn(
                Registration.CellId,
                pos,
                Quaternion.identity,
                Mathf.Clamp01(energy / EnergyState.Capacity));
            var spawned = made != null ? made.GetComponent<Item>() : null;
            if (spawned == null)
            {
                if (made != null) UnityEngine.Object.Destroy(made);
                return;
            }
            spawned.favourited = fav;
            if (spawned.GetComponent<FreshItemDrop>() == null)
                spawned.gameObject.AddComponent<FreshItemDrop>();
            try
            {
                if (body != null) body.AutoPickUpItem(spawned);
            }
            catch (Exception ex)
            {
                LoongNovaPlugin.Log?.Warn("CompanionDrone cell pickup: " + ex.Message);
            }
        }

        private void PublishVisualState(bool force)
        {
            if (!Mp.IsRunning || !Mp.IsServer || Item == null) return;
            int id = NetworkAccess.Id(Item);
            if (id == 0) return;
            bool posMoved = _hasDronePos && (!_hasPublishedPos || (_dronePos - _lastPublishedPos).sqrMagnitude > 0.0064f);
            if (!force && State.Revision == _lastPublishedRevision && !posMoved) return;
            _lastPublishedRevision = State.Revision;
            if (_hasDronePos)
            {
                _lastPublishedPos = _dronePos;
                _hasPublishedPos = true;
            }

            var packet = new JObject
            {
                ["drone"] = id,
                ["state"] = State.Capture()
            };
            if (_hasDronePos)
            {
                packet["x"] = Math.Round(_dronePos.x, 3);
                packet["y"] = Math.Round(_dronePos.y, 3);
            }
            Mp.Broadcast(WeaponService.VisualChannel, packet);
        }

        public static void Receive(JToken data)
        {
            if (!(data is JObject obj)) return;
            int id = obj.Value<int?>("drone") ?? 0;
            if (id == 0) return;
            var item = NetworkAccess.Item(id);
            if (item == null || item.id != DroneCatalog.Id) return;
            var drone = For(item);
            drone.Known = true;
            if (obj["state"] != null)
                drone.State.Restore(obj["state"]);
            if (obj["x"] != null && obj["y"] != null)
            {
                drone._remoteTargetPos = new Vector2(obj.Value<float>("x"), obj.Value<float>("y"));
                drone._hasRemotePos = true;
            }
        }

        public static JObject CaptureSnapshot()
        {
            var arr = new JArray();
            foreach (var kv in ByItem)
            {
                var drone = kv.Value;
                if (drone == null || drone.Item == null) continue;
                int id = NetworkAccess.Id(drone.Item);
                if (id == 0) continue;
                drone.Settle();
                arr.Add(new JObject
                {
                    ["id"] = id,
                    ["state"] = drone.State.Capture()
                });
            }
            return new JObject { ["drones"] = arr };
        }

        public static void ReceiveSnapshot(JToken data)
        {
            if (!(data is JObject obj) || !(obj["drones"] is JArray arr)) return;
            for (int i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is JObject entry)) continue;
                int id = entry.Value<int?>("id") ?? 0;
                if (id == 0) continue;
                var item = NetworkAccess.Item(id);
                if (item == null || item.id != DroneCatalog.Id) continue;
                var drone = For(item);
                drone.Known = true;
                if (entry["state"] != null)
                    drone.State.Restore(entry["state"]);
            }
        }

        private void SyncDockedVisual(Body owner, bool show)
        {
            if (!show || owner == null || Item == null || Item.transform.parent == null || Registration.DroneBodySprite == null)
            {
                DestroyDockedVisual();
                return;
            }

            var armRenderer = Item.GetComponent<SpriteRenderer>();
            if (armRenderer == null)
            {
                DestroyDockedVisual();
                return;
            }

            if (_dockedVisual == null)
            {
                _dockedVisual = new GameObject("LoongNovaDockedDroneVisual");
                _dockedRenderer = _dockedVisual.AddComponent<SpriteRenderer>();
            }

            Transform limbTransform = Item.transform.parent;
            if (_dockedVisual.transform.parent != limbTransform)
                _dockedVisual.transform.SetParent(limbTransform, false);

            _dockedVisual.transform.localPosition = Item.transform.localPosition + new Vector3(0f, DroneCatalog.DockedOffsetY, 0f);
            _dockedVisual.transform.localRotation = Item.transform.localRotation;
            _dockedVisual.transform.localScale = Item.transform.localScale * DroneCatalog.DockedScale;

            _dockedRenderer.sprite = Registration.DroneBodySprite;
            _dockedRenderer.sortingLayerID = armRenderer.sortingLayerID;
            _dockedRenderer.sortingOrder = armRenderer.sortingOrder + 1;
            _dockedRenderer.sharedMaterial = armRenderer.sharedMaterial;
            _dockedRenderer.color = armRenderer.color;
            _dockedRenderer.enabled = armRenderer.enabled;
        }

        private void DestroyDockedVisual()
        {
            if (_dockedVisual != null)
            {
                Destroy(_dockedVisual);
                _dockedVisual = null;
                _dockedRenderer = null;
            }
        }

        private static double WorldTime() =>
            WorldGeneration.world != null ? Time.time : Time.unscaledTime;
    }

    internal sealed class DroneFollowerVisual : MonoBehaviour
    {
        private CompanionDrone _drone;
        private Body _owner;
        private SpriteRenderer _renderer;
        private object _lightComp;
        private PropertyInfo _propIntensity;
        private PropertyInfo _propInnerRadius;
        private PropertyInfo _propOuterRadius;
        private PropertyInfo _propFalloff;
        private PropertyInfo _propColor;
        private bool _lightBoosted;

        internal CompanionDrone Drone => _drone;
        internal SpriteRenderer Renderer => _renderer;

        public void Initialize(CompanionDrone drone, Body owner)
        {
            _drone = drone;
            _owner = owner;

            _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = Registration.DroneBodySprite;
            _renderer.sortingOrder = 12;

            var col = gameObject.AddComponent<CircleCollider2D>();
            col.radius = 0.65f;
            col.isTrigger = true;

            var usable = gameObject.AddComponent<UsableObject>();
            usable.didLangString = true;
            usable.toggleString = Registration.Text("utilityDroneUsePrompt");
            usable.rangeMultiplier = 1.5f;

            AttachLight();
        }

        private void AttachLight()
        {
            try
            {
                var lightType = typeof(LightItem).GetField("light")?.FieldType;
                if (lightType == null) return;
                _lightComp = gameObject.AddComponent(lightType);
                if (_lightComp == null) return;
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var ltEnum = lightType.GetProperty("lightType", flags)?.PropertyType;
                if (ltEnum != null && Enum.IsDefined(ltEnum, "Point"))
                    lightType.GetProperty("lightType", flags)?.SetValue(_lightComp, Enum.Parse(ltEnum, "Point"));
                _propColor = lightType.GetProperty("color", flags);
                _propIntensity = lightType.GetProperty("intensity", flags);
                _propInnerRadius = lightType.GetProperty("pointLightInnerRadius", flags);
                _propOuterRadius = lightType.GetProperty("pointLightOuterRadius", flags);
                _propFalloff = lightType.GetProperty("falloffIntensity", flags);
                ApplyLightProfile(false);
            }
            catch { }
        }

        private void ApplyLightProfile(bool boost)
        {
            _lightBoosted = boost;
            if (_lightComp == null) return;
            try
            {
                _propColor?.SetValue(_lightComp, boost
                    ? new Color(0.88f, 0.96f, 1.0f, 1f)
                    : new Color(0.76f, 0.94f, 1.0f, 1f));
                _propIntensity?.SetValue(_lightComp, boost
                    ? DroneCatalog.BoostLightIntensity
                    : DroneCatalog.DefaultLightIntensity);
                _propInnerRadius?.SetValue(_lightComp, boost
                    ? DroneCatalog.BoostLightInnerRadius
                    : DroneCatalog.DefaultLightInnerRadius);
                _propOuterRadius?.SetValue(_lightComp, boost
                    ? DroneCatalog.BoostLightOuterRadius
                    : DroneCatalog.DefaultLightOuterRadius);
                _propFalloff?.SetValue(_lightComp, boost
                    ? DroneCatalog.BoostLightFalloff
                    : DroneCatalog.DefaultLightFalloff);
            }
            catch { }
        }

        public void UpdateVisual(Vector2 pos, bool active, float tiltDegrees = 0f, bool boostLight = false)
        {
            transform.position = new Vector3(pos.x, pos.y, 0f);
            transform.localRotation = Quaternion.Euler(0f, 0f, tiltDegrees);
            if (_renderer != null)
            {
                if (Registration.DroneBodySprite != null && _renderer.sprite != Registration.DroneBodySprite)
                    _renderer.sprite = Registration.DroneBodySprite;
                _renderer.color = active ? Color.white : new Color(0.65f, 0.7f, 0.76f, 0.85f);
            }
            if (boostLight != _lightBoosted)
                ApplyLightProfile(boostLight);
        }

        // Invoked by native UsableObject right-click interaction
        public void OnUse()
        {
            if (_drone == null || _drone.Item == null) return;
            var cam = PlayerCamera.main;
            if (cam == null || cam.body == null) return;
            if (Vector2.Distance(cam.body.transform.position, transform.position) > 15f) return;
            if (_drone.Item.TryGetComponent<Container>(out var cont))
                cam.OpenContainer(cont);
        }
    }
}
