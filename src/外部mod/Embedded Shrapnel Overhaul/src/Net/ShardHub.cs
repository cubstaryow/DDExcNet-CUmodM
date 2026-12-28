using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Replication brain. Everything Together-specific is behind TogetherGateway; this class only
    /// decides who rolls (host) and how limb state is pushed around. New v2 channel, new packet tags.
    /// </summary>
    internal static class ShardHub
    {
        internal const string WireChannel = "embeddedshrapneloverhaul.shard.sync.v2";
        internal const byte TagIntent = 1;
        internal const byte TagSnapshot = 2;
        internal const byte TagLayout = 3;

        private const int IntentsPerSecond = 30;
        private const float Reach = 20f;
        private const float SnapshotEvery = 5f;
        private const float CountEvery = 0.2f;
        private const float CleanupEvery = 5f;

        private static bool _serverListening;
        private static bool _clientListening;
        private static bool _announced;
        private static float _nextListen;
        private static float _nextCount;
        private static float _nextSnapshot;
        private static float _nextCleanup;

        private static readonly Dictionary<Limb, int> SentCount = new Dictionary<Limb, int>();

        private sealed class LeakBucket
        {
            internal float Tokens;
            internal float Stamp;
        }

        private static readonly Dictionary<Body, LeakBucket> Buckets = new Dictionary<Body, LeakBucket>();

        internal static bool TransportAvailable
        {
            get { return Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey("CasualtiesMP"); }
        }

        internal static bool InSession
        {
            get { return TransportAvailable && (TogetherGateway.Query() & LinkRole.Alive) != 0; }
        }

        /// <summary>Online and the local process is the authority.</summary>
        internal static bool ActiveHost
        {
            get { return InSession && (TogetherGateway.Query() & LinkRole.Host) != 0; }
        }

        /// <summary>Online and the local process is a joining guest.</summary>
        internal static bool ActiveGuest
        {
            get { return InSession && (TogetherGateway.Query() & LinkRole.Guest) != 0; }
        }

        /// <summary>Every source hook ends here.</summary>
        internal static void Inject(Limb limb, DamageCause cause)
        {
            if (limb == null) return;
            ShardRule rule = CauseTable.RuleFor(cause);
            if (rule == null) return;
            if (limb.shrapnel < 0) return;
            int before = limb.shrapnel;
            bool online = InSession;
            bool host = ActiveHost;
            // A guest whose limb is already at the cap must still report GroundGlass: the host has
            // suppressed Together's own glass claim for remote limbs, and ResolveGlassIntent still
            // applies the barefoot damage even though no further shard can be added. Every other
            // source only contributes shards, so a full limb can stop here.
            bool reportFullGlass = online && !host && cause == DamageCause.GlassStep;
            if (before >= LimbInventory.MaxShards && !reportFullGlass) return;

            if (!online)
            {
                LimbInventory.AddRoll(limb, rule);
                TraceInject(cause, before, limb);
                return;
            }

            if (host)
            {
                LimbInventory.AddRoll(limb, rule);
                TraceInject(cause, before, limb);
                Publish(limb);
            }
            else
            {
                SendIntent(limb, cause);
            }
        }

        private static void TraceInject(DamageCause cause, int before, Limb limb)
        {
            if (!ShardOverhaulPlugin.VerboseLog || limb == null) return;
            ShardOverhaulPlugin.LogInfo("[ESO] inject cause=" + cause + " limb=" + Label(limb)
                + " before=" + before + " after=" + limb.shrapnel);
        }

        private static string Label(Limb limb)
        {
            if (limb == null) return "null";
            int slot = -1;
            if (limb.body != null && limb.body.limbs != null) slot = Array.IndexOf(limb.body.limbs, limb);
            return (limb.body != null ? limb.body.name : "?") + "#" + slot;
        }

        private static void SendIntent(Limb limb, DamageCause cause)
        {
            try
            {
                TogetherGateway.SendIntent(WireChannel, limb, (byte)cause);
                if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogInfo("[ESO] intent sent cause=" + cause);
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] intent send failed: " + error.Message);
            }
        }

        private static void Publish(Limb limb)
        {
            if (limb == null || !InSession || !ShardHub.ActiveHost || limb.shrapnel < 0) return;
            int count = Mathf.Clamp(limb.shrapnel, 0, LimbInventory.MaxShards);
            List<MaterialKind> kinds = LimbInventory.ReadKinds(limb, count);
            var wireKinds = new byte[kinds.Count];
            for (int i = 0; i < kinds.Count; i++) wireKinds[i] = (byte)kinds[i];
            try
            {
                TogetherGateway.SendSnapshot(WireChannel, limb, (byte)count, wireKinds);
            }
            catch (Exception error)
            {
                // A network hiccup must never break the game hook that called Inject or a host sweep.
                ShardOverhaulPlugin.LogWarn("[ESO] snapshot send failed: " + error.Message);
                return;
            }
            SentCount[limb] = limb.shrapnel;
            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] publish limb=" + Label(limb) + " count=" + count + " kinds=" + kinds.Count);
            }
        }

        /// <summary>Host side of a guest intent; called by TogetherGateway after decoding.</summary>
        internal static void ReceiveIntent(Limb limb, byte rawCause, Body sender)
        {
            try
            {
                if (!InSession || !ShardHub.ActiveHost) return;
                if (limb == null || limb.body == null) return;
                if (limb.shrapnel < 0) return; // parked sentinel: not a real state

                DamageCause cause = (DamageCause)rawCause;
                if (!CauseTable.GuestMayReport(cause)) return;
                if (sender == null) return;
                // A glass step is always reported by the player whose own limb stepped on the shard
                // (GlassFootstepHook only snapshots the local camera body). Never let a guest name another
                // player's limb for a GlassStep intent: ResolveGlassIntent applies barefoot damage directly.
                if (cause == DamageCause.GlassStep && limb.body != sender) return;
                if (Vector2.Distance(sender.transform.position, limb.body.transform.position) > Reach) return;
                if (!SpendToken(sender)) return;
                // Even a full limb still takes GroundGlass damage through ResolveGlassIntent (the shard roll
                // itself is a no-op at the cap); other causes are pure shard additions and stop here.
                if (limb.shrapnel >= LimbInventory.MaxShards && cause != DamageCause.GlassStep) return;

                if (ShardOverhaulPlugin.VerboseLog)
                {
                    ShardOverhaulPlugin.LogInfo("[ESO] intent accepted cause=" + cause + " limb=" + Label(limb) + " before=" + limb.shrapnel);
                }

                if (cause == DamageCause.GlassStep)
                {
                    ResolveGlassIntent(limb);
                    return;
                }

                LimbInventory.AddRoll(limb, CauseTable.RuleFor(cause));
                Publish(limb);
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] host intent handling failed: " + error.Message);
            }
        }

        /// <summary>
        /// Glass needs special ordering: Together's own glass claim is unreliable and may arrive first.
        /// Its claim-side ApplyGlassLimb is suppressed for remote limbs; this ordered intent runs the
        /// vanilla glass damage exactly once, then adds the GlassStep roll on top.
        /// </summary>
        private static void ResolveGlassIntent(Limb limb)
        {
            if (limb == null) return;
            int recorded = LimbInventory.KindsCount(limb);
            int actual = limb.shrapnel;
            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] glass intent recorded=" + recorded + " actual=" + actual);
            }
            if (limb.prostheticInfo.hasProsthetic) return;

            if (TogetherBinding.GlassBridgeReady)
            {
                TogetherBinding.ApplyGlassOnce(limb);
                LimbInventory.Normalize(limb);
            }
            else
            {
                // Unexpected Together version: its claim already ran ApplyGlassLimb (damage + shrapnel=5).
                if (recorded == 0 && actual == 5)
                {
                    limb.shrapnel = 0;
                }
                else
                {
                    if (recorded > 0)
                    {
                        limb.skinHealth -= UnityEngine.Random.Range(25f, 40f);
                        limb.muscleHealth -= 20f;
                        limb.bleedAmount += UnityEngine.Random.Range(5f, 20f);
                        limb.pain += 80f;
                    }
                    limb.shrapnel = Math.Min(recorded, LimbInventory.MaxShards);
                }
            }

            LimbInventory.AddRoll(limb, CauseTable.GlassStep);
            Publish(limb);
        }

        /// <summary>Guest side of a host snapshot; called by TogetherGateway after decoding.</summary>
        internal static void ReceiveSnapshot(Limb limb, byte count, byte[] rawKinds)
        {
            try
            {
                if (limb == null || limb.shrapnel < 0) return;
                if (!InSession || ShardHub.ActiveHost) return;

                int n = Math.Min((int)count, LimbInventory.MaxShards);
                var kinds = new List<MaterialKind>(n);
                for (int i = 0; i < n; i++)
                {
                    byte raw = rawKinds != null && i < rawKinds.Length ? rawKinds[i] : (byte)MaterialKind.Metal;
                    kinds.Add(raw <= (byte)MaterialKind.Stalactite ? (MaterialKind)raw : MaterialKind.Metal);
                }
                LimbInventory.OverwriteFromHost(limb, n, kinds);
                if (ShardOverhaulPlugin.VerboseLog)
                {
                    ShardOverhaulPlugin.LogInfo("[ESO] snapshot applied limb=" + Label(limb) + " count=" + n + " kinds=" + kinds.Count);
                }
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] guest snapshot handling failed: " + error.Message);
            }
        }

        /// <summary>
        /// Guest side of the host's active extraction layout: per object index material kind (0..3 live,
        /// 4..7 pulled but still visible above the line), or ExtractLayoutBook.NoPiece for a slot with no
        /// piece. Kept in ExtractLayoutBook and applied by ExtractionTickHook / ExtractionStartHook.
        /// </summary>
        internal static void ReceiveLayout(Limb limb, byte[] layout)
        {
            if (limb == null || layout == null || limb.shrapnel < 0) return;
            if (!InSession) return;
            ExtractLayoutBook.Set(limb, layout);
        }

        private static bool SpendToken(Body body)
        {
            if (body == null) return false;
            float now = Time.unscaledTime;
            LeakBucket bucket;
            if (!Buckets.TryGetValue(body, out bucket))
            {
                bucket = new LeakBucket { Tokens = IntentsPerSecond, Stamp = now };
                Buckets[body] = bucket;
            }
            bucket.Tokens = Mathf.Min(IntentsPerSecond, bucket.Tokens + (now - bucket.Stamp) * IntentsPerSecond);
            bucket.Stamp = now;
            if (bucket.Tokens < 1f) return false;
            bucket.Tokens -= 1f;
            return true;
        }

        internal static void Pump()
        {
            try
            {
                PendingRestore.RecoverAll();
            }
            catch (Exception error)
            {
                if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] restore failed: " + error.Message);
            }

            float now = Time.unscaledTime;
            if (now >= _nextCleanup)
            {
                _nextCleanup = now + CleanupEvery;
                try { Cleanup(); }
                catch (Exception error) { if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] cleanup failed: " + error.Message); }
            }

            if ((!_serverListening || !_clientListening) && TransportAvailable && now >= _nextListen)
            {
                _nextListen = now + 5f;
                if (!_serverListening)
                {
                    try
                    {
                        TogetherGateway.OpenServerChannel(WireChannel);
                        _serverListening = true;
                    }
                    catch (Exception error)
                    {
                        ShardOverhaulPlugin.LogWarn("[ESO] server listener open failed: " + error.Message);
                    }
                }
                if (!_clientListening)
                {
                    try
                    {
                        TogetherGateway.OpenClientChannel(WireChannel);
                        _clientListening = true;
                    }
                    catch (Exception error)
                    {
                        ShardOverhaulPlugin.LogWarn("[ESO] client listener open failed: " + error.Message);
                    }
                }
                if (_serverListening && _clientListening && !_announced)
                {
                    _announced = true;
                    ShardOverhaulPlugin.LogInfo("[ESO] shard channel open: " + WireChannel);
                }
            }

            if (!InSession || !ShardHub.ActiveHost) return;

            HostBridges.RefreshLayouts(now);

            if (now >= _nextSnapshot)
            {
                _nextSnapshot = now + SnapshotEvery;
                try { PushAll(); }
                catch (Exception error) { if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] push-all failed: " + error.Message); }
            }

            if (now < _nextCount) return;
            _nextCount = now + CountEvery;
            try { ScanAllBodies(); }
            catch (Exception error) { ShardOverhaulPlugin.LogWarn("[ESO] count scan failed: " + error.Message); }
            try { SpreadLayouts(); }
            catch (Exception error) { ShardOverhaulPlugin.LogWarn("[ESO] layout broadcast failed: " + error.Message); }
        }

        private static void SpreadLayouts()
        {
            List<Limb> limbs = HostBridges.ActiveLayoutLimbs;
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                byte[] layout;
                if (limb == null || !ExtractLayoutBook.TryGet(limb, out layout)) continue;
                try
                {
                    TogetherGateway.SendLayout(WireChannel, limb, layout);
                }
                catch (Exception error)
                {
                    ShardOverhaulPlugin.LogWarn("[ESO] layout send failed: " + error.Message);
                }
            }
        }

        private static void PushAll()
        {
            TogetherGateway.ForEachBody(PushIfOccupied);
            Body local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (local != null) PushIfOccupied(local);
        }

        private static void PushIfOccupied(Body body)
        {
            if (body == null || body.limbs == null) return;
            foreach (Limb limb in body.limbs)
            {
                if (limb == null) continue;
                if (limb.shrapnel > 0 || LimbInventory.KindsCount(limb) > 0) Publish(limb);
            }
        }

        private static void ScanAllBodies()
        {
            TogetherGateway.ForEachBody(InspectBody);
            Body local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            if (local != null) InspectBody(local);
        }

        private static void InspectBody(Body body)
        {
            if (body == null || body.limbs == null) return;
            foreach (Limb limb in body.limbs)
            {
                if (limb == null) continue;
                int now = limb.shrapnel;
                int last;
                if (!SentCount.TryGetValue(limb, out last))
                {
                    SentCount[limb] = now;
                    if (LimbInventory.KindsCount(limb) != now)
                    {
                        if (ShardOverhaulPlugin.VerboseLog)
                        {
                            ShardOverhaulPlugin.LogInfo("[ESO] first count mismatch limb=" + Label(limb)
                                + " count=" + now + " kinds=" + LimbInventory.KindsCount(limb));
                        }
                        Publish(limb);
                    }
                    continue;
                }
                if (last == now) continue;

                // While an extraction session is active the host layout already keeps the ledger in
                // session-index order; trimming from the end here would corrupt the order of the survivors.
                if (now < last && !HostBridges.HasActiveLayout(limb)) LimbInventory.ShrinkTo(limb, now);
                if (ShardOverhaulPlugin.VerboseLog)
                {
                    ShardOverhaulPlugin.LogInfo("[ESO] count drift limb=" + Label(limb) + " " + last + " -> " + now);
                }
                Publish(limb);
            }
        }

        private static void Cleanup()
        {
            try { LimbInventory.DropDead(); } catch { }
            try { ExtractionViewBook.PurgeDead(); } catch { }
            try { ExtractLayoutBook.PruneDead(); } catch { }
            try { ExtractionBases.PruneDead(); } catch { }

            if (SentCount.Count > 0)
            {
                var deadLimbs = new List<Limb>();
                foreach (var entry in SentCount)
                {
                    if (entry.Key == null) deadLimbs.Add(entry.Key);
                }
                for (int i = 0; i < deadLimbs.Count; i++) SentCount.Remove(deadLimbs[i]);
            }

            if (Buckets.Count > 0)
            {
                float now = Time.unscaledTime;
                var stale = new List<Body>();
                foreach (var entry in Buckets)
                {
                    if (entry.Key == null || now - entry.Value.Stamp > 5f) stale.Add(entry.Key);
                }
                for (int i = 0; i < stale.Count; i++) Buckets.Remove(stale[i]);
            }
        }
    }
}
