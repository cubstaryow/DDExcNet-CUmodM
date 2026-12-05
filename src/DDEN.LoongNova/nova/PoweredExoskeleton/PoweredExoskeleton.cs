using System;
using CUCoreLib.Helpers;
using CUCoreLib.Saving;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class PoweredExoskeleton : MonoBehaviour
    {
        internal const string ItemId = "dden.loongnova.powered-exoskeleton";
        internal const float LeaseSeconds = 3f;
        internal readonly ExoPowerState State = new ExoPowerState();
        internal readonly string Instance = Guid.NewGuid().ToString("N");
        internal Item Item { get; private set; }
        internal bool Known { get; private set; }
        internal string Status { get; private set; } = "";
        private float _leaseUntil, _nextRead, _pendingUntil, _nextPublish;
        private string _pending, _serverSession, _serverItem, _peer, _afterReadOperation;
        private Body _afterReadBody;
        private Item _afterReadCell;
        private long _lastSequence = -1, _sequence;
        private object _connection;
        private bool _hostEnabled, _hostActive, _lastEnabled, _lastActive;
        private Body _lastOwner;
        private Transform _ownerParent;
        private Limb _ownerLimb;
        private Body _ownerBody;
        private bool _faulted;

        internal static PoweredExoskeleton For(Item item) => item == null || item.id != ItemId ? null :
            item.GetComponent<PoweredExoskeleton>() ?? item.gameObject.AddComponent<PoweredExoskeleton>();
        internal static PoweredExoskeleton Worn(Body body) => ExoNetwork.Worn(body);
        internal Body Owner
        {
            get
            {
                if (Item == null) return null;
                var parent = transform.parent;
                if (parent != _ownerParent || parent != null && (_ownerLimb == null || _ownerBody == null || _ownerLimb.body != _ownerBody))
                {
                    _ownerParent = parent;
                    _ownerLimb = parent != null ? parent.GetComponent<Limb>() : null;
                    _ownerBody = _ownerLimb != null ? _ownerLimb.body : null;
                }
                return _ownerBody != null && _ownerLimb != null && !_ownerLimb.dismembered
                    && _ownerBody.limbs != null && _ownerBody.limbs.Length > (int)Body.LimbNum.UpTorso
                    && _ownerBody.limbs[(int)Body.LimbNum.UpTorso] == _ownerLimb ? _ownerBody : null;
            }
        }
        private bool LocallyPowered => !_faulted && isActiveAndEnabled && ExoNetwork.Enabled && (!Mp.IsRunning || ExoNetwork.Ready)
            && Item != null && Item.condition > 0 && State.Powered && ExoNetwork.HostOwnerAuthorized(Owner);
        internal bool Assisting(Body body) => ExoNetwork.Running && !_faulted && isActiveAndEnabled && body != null && Owner == body && body.conscious && GravityBelt.Local(body)
            && (Mp.IsRunning && !Mp.IsServer
                ? Known && _hostEnabled && _hostActive && Time.unscaledTime < _leaseUntil && State.Powered && Item.condition > 0
                : LocallyPowered);
        // The server also calculates remote wearers' stamina/overweight effects. Movement stays wearer-local.
        internal bool CarryAssisting(Body body) => Mp.IsRunning && Mp.IsServer
            ? body != null && Owner == body && body.conscious && LocallyPowered : Assisting(body);
        internal bool HostEnabled => Mp.IsRunning && !Mp.IsServer ? Known && _hostEnabled : ExoNetwork.Enabled;
        private void Awake() { Item = GetComponent<Item>(); ExoNetwork.Add(this); }
        private void OnDestroy() { ExoNetwork.Remove(this); }
        internal void InvalidateLease() { _faulted = true; _leaseUntil = 0; _hostActive = false; }
        internal void ResetConnection(object connection)
        {
            _connection = connection; Known = false; _leaseUntil = 0; _pending = null;
            _lastSequence = -1; _serverSession = _serverItem = _peer = null; _nextRead = _nextPublish = 0; _faulted = false;
            ClearDeferred();
            _hostEnabled = _hostActive = false;
        }
        internal void Tick(float elapsed)
        {
            if (Item == null || Item.id != ItemId) return;
            if (!ReferenceEquals(_connection, ExoNetwork.Connection)) ResetConnection(ExoNetwork.Connection);
            if (_faulted) return;
            var owner = Owner;
            if (!Mp.IsRunning || Mp.IsServer)
            {
                bool enabled = ExoNetwork.Enabled;
                bool wearing = !_faulted && isActiveAndEnabled && enabled && (!Mp.IsRunning || ExoNetwork.Ready)
                    && owner != null && Item.condition > 0 && ExoNetwork.HostOwnerAuthorized(owner);
                // Movement is observed on the host; clients never submit time, energy or movement flags.
                bool moving = owner != null && (owner.rb != null && owner.rb.velocity.sqrMagnitude > 0.25f
                    || owner.moveDir.sqrMagnitude > 0.01f);
                State.Advance(elapsed, wearing, moving);
                bool active = wearing && owner.conscious && State.Powered;
                Known = true;
                if (Mp.IsRunning && ExoNetwork.Ready && (enabled != _lastEnabled || active != _lastActive || owner != _lastOwner
                    || owner != null && Time.unscaledTime >= _nextPublish))
                {
                    ExoNetwork.Publish(this);
                    _nextPublish = Time.unscaledTime + 1;
                }
                _lastOwner = owner; _lastEnabled = enabled; _lastActive = active;
                return;
            }
            if (_pending != null && Time.unscaledTime >= _pendingUntil) { _pending = null; ClearDeferred(); Status = "timeout"; }
            if (_pending == null && Time.unscaledTime >= _nextRead)
            {
                _nextRead = Time.unscaledTime + (Known ? 2 : 1);
                var local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (local != null && (owner == local || owner == null && NetworkAccess.Carries(local, Item))) Request("read", local);
            }
        }
        internal JObject Capture() => State.Capture();
        internal bool Restore(JToken token)
        {
            bool restored = State.Restore(token);
            if (restored)
            {
                // A live reload invalidates any outstanding load/eject action against the earlier state.
                State.Epoch = Guid.NewGuid().ToString("N");
                Known = !Mp.IsRunning || Mp.IsServer; _nextPublish = _nextRead = 0;
            }
            return restored;
        }
        internal JObject Snapshot()
        {
            var owner = Owner;
            return new JObject { ["version"] = ExoNetwork.ProtocolVersion, ["item"] = NetworkAccess.Id(Item), ["session"] = ExoNetwork.Session, ["instance"] = Instance,
                ["sequence"] = ++_sequence, ["enabled"] = ExoNetwork.Enabled,
                ["active"] = LocallyPowered && owner != null && owner.conscious, ["state"] = State.Capture() };
        }
        internal bool Receive(JToken packet, bool handshake = false)
        {
            if (!Mp.IsRunning || Mp.IsServer || packet == null || packet.Value<int?>("version") != ExoNetwork.ProtocolVersion || packet["sequence"]?.Type != JTokenType.Integer
                || packet["enabled"]?.Type != JTokenType.Boolean || packet["active"]?.Type != JTokenType.Boolean
                || packet.Value<int?>("item") != NetworkAccess.Id(Item)) return false;
            string session = packet.Value<string>("session");
            string instance = packet.Value<string>("instance");
            if (!Guid.TryParseExact(session, "N", out _) || !Guid.TryParseExact(instance, "N", out _)) return false;
            bool changed = _serverSession != session || _serverItem != instance;
            if (changed && !handshake) return false;
            long sequence = packet.Value<long>("sequence");
            if (sequence < 0) return false;
            // A matching read reply can prove liveness after a newer broadcast without rolling state back.
            if (!changed && sequence <= _lastSequence) return handshake && new ExoPowerState().Restore(packet["state"]);
            if (!State.Restore(packet["state"])) return false;
            if (changed)
            {
                _serverSession = session; _serverItem = instance; _lastSequence = -1; _leaseUntil = 0;
            }
            _lastSequence = sequence; Known = true;
            _hostEnabled = packet.Value<bool>("enabled"); _hostActive = packet.Value<bool>("active");
            // Broadcasts update state only. Buffered reliable packets must never extend a dead connection's lease.
            return true;
        }
        internal void Request(string operation, Body body, Item cell = null)
        {
            if (Item == null || body == null || _pending != null) return;
            if (!Mp.IsRunning || Mp.IsServer)
            {
                var reply = Execute(operation, body, cell);
                Status = reply.Value<bool>("ok") ? "" : "rejected";
                return;
            }
            if (!ExoNetwork.Ready || NetworkAccess.Id(Item) == 0) { Status = "unavailable"; return; }
            if (operation != "read" && (!Known || string.IsNullOrEmpty(_peer) || Time.unscaledTime >= _leaseUntil))
            {
                _afterReadOperation = operation; _afterReadBody = body; _afterReadCell = cell;
                Request("read", body); Status = "waiting"; return;
            }
            string request = Guid.NewGuid().ToString("N");
            float expires = Time.unscaledTime + LeaseSeconds;
            _pending = request; _pendingUntil = expires;
            var connection = ExoNetwork.Connection;
            var packet = new JObject { ["version"] = ExoNetwork.ProtocolVersion, ["request"] = request, ["operation"] = operation, ["item"] = NetworkAccess.Id(Item),
                ["cell"] = cell != null ? NetworkAccess.Id(cell) : 0, ["session"] = _serverSession, ["instance"] = _serverItem,
                ["client"] = ExoNetwork.Session, ["peer"] = _peer, ["epoch"] = State.Epoch };
            bool sent = Mp.RequestServer(ExoNetwork.ActionChannel, packet, response =>
            {
                if (this == null || _pending != request || !ReferenceEquals(connection, ExoNetwork.Connection)) return;
                _pending = null;
                if (Time.unscaledTime >= expires) { ClearDeferred(); Status = "timeout"; return; }
                if (response?.Value<string>("request") != request) { ClearDeferred(); Status = "rejected"; return; }
                try
                {
                    bool accepted = Receive(response["snapshot"], operation == "read");
                    if (accepted && operation == "read" && response.Value<bool?>("ok") == true
                        && Guid.TryParseExact(response.Value<string>("peer"), "N", out _))
                    {
                        _peer = response.Value<string>("peer");
                        _leaseUntil = expires; // Measured from request send time, never from delayed arrival.
                    }
                }
                catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton response: " + error.GetBaseException().Message); }
                Status = response.Value<bool?>("ok") == true ? "" : "rejected";
                if (operation == "read")
                {
                    // A respawn/session change can invalidate a previously issued peer token. Re-bootstrap on the
                    // next scheduled read, without leaving stale local assistance active or sending an extra packet.
                    if (response.Value<bool?>("ok") != true) { _peer = null; _leaseUntil = 0; }
                    var deferred = _afterReadOperation; var wearer = _afterReadBody; var card = _afterReadCell;
                    ClearDeferred();
                    if (deferred != null && Known && Time.unscaledTime < _leaseUntil && !string.IsNullOrEmpty(_peer)
                        && response.Value<bool?>("ok") == true) Request(deferred, wearer, card);
                }
            });
            if (!sent) { _pending = null; ClearDeferred(); Status = "unavailable"; }
        }
        private void ClearDeferred() { _afterReadOperation = null; _afterReadBody = null; _afterReadCell = null; }
        internal JObject Execute(string operation, Body body, Item cell)
        {
            if (body == null || Item == null || Mp.IsRunning && !Mp.IsServer
                || Owner != null && Owner != body || !NetworkAccess.CanAccess(body, Item)) return Reply(false);
            if (operation == "read") return Reply(true);
            // Even when assistance is disabled, users can safely unload their stored card.
            if (!body.conscious) return Reply(false);
            if (operation == "load")
            {
                if (!ExoNetwork.Enabled || State.Cell.Loaded || cell == null || cell.id != Registration.CellId
                    || !ExoPowerState.Finite(cell.condition) || !NetworkAccess.CanAccess(body, cell)
                    || !ExoNetwork.ClaimCell(cell)) return Reply(false);
                State.Load(Mathf.Clamp01(cell.condition) * EnergyState.Capacity, cell.favourited);
                UnityEngine.Object.Destroy(cell.gameObject);
            }
            else if (operation == "eject")
            {
                if (!State.Cell.Loaded) return Reply(false);
                var created = CustomInstantiate.InstantiateReturn(Registration.CellId, transform.position, Quaternion.identity,
                    State.Cell.Energy / EnergyState.Capacity);
                var result = created != null ? created.GetComponent<Item>() : null;
                if (result == null) { if (created != null) UnityEngine.Object.Destroy(created); return Reply(false); }
                result.favourited = State.Cell.Favourite; State.Eject();
                try { body.AutoPickUpItem(result); }
                catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton card pickup: " + error.Message); }
            }
            else return Reply(false);
            Known = true; _nextPublish = 0;
            if (Mp.IsRunning) ExoNetwork.Publish(this);
            return Reply(true);
        }
        private JObject Reply(bool ok) => new JObject { ["ok"] = ok, ["snapshot"] = Snapshot() };
    }

    internal sealed class ExoSaveProvider : IItemSaveProvider
    {
        public int GetVersion() => 1;
        public JToken Capture(Item item, string key) => PoweredExoskeleton.For(item)?.Capture();
        public void Restore(Item item, string key, JToken data, int version, SaveRestoreContext context)
        { if (version == 1) PoweredExoskeleton.For(item)?.Restore(data); }
    }
}
