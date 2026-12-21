using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Where a shrapnel gain comes from. Sent over the wire as a byte; keep existing values stable.
    /// </summary>
    internal enum ShardSource : byte
    {
        None = 0,
        GroundGlass = 1,
        Lightbulb = 2,
        Bullet = 3,
        MineExplosion = 4,
        DynamiteExplosion = 5,
        TurretExplosion = 6,
        GenericExplosion = 7,
        Syringe = 8,
        SmallBullet = 9,
        Stalactite = 10,
    }

    /// <summary>
    /// Multiplayer bridge for shrapnel gains. Everything Together / LiteNetLib specific goes through
    /// TogetherBridge; this class only holds plain logic so the plugin can load without Together.
    /// Singleplayer: apply locally.
    /// Host/server: apply locally, then broadcast the limb state to every other client.
    /// Client: do not roll locally; ask the host to roll for the target limb and wait for the broadcast.
    /// The wire identity is Together's AnyObjectNetId(new Limb): it carries the body net id and the limb index,
    /// and resolves back to the same limb on either endpoint.
    /// </summary>
    internal static class ShrapnelNetwork
    {
        internal const string Channel = "shrapnelvariants.shard.sync.v1";
        internal const byte MsgRequest = 1;
        internal const byte MsgState = 2;

        private const int MaxRequestsPerSecond = 30;
        private const float MaxInteractionDistance = 20f;
        private const float FullSyncInterval = 5f;
        private const float PruneInterval = 5f;

        private static bool _serverRegistered;
        private static bool _clientRegistered;
        private static bool _registerAnnounced;
        private static float _nextRetry;
        private static float _nextSweep;
        private static float _nextFullSync;
        private static float _nextPrune;
        private static readonly Dictionary<Limb, int> LastBroadcast = new Dictionary<Limb, int>();

        private sealed class RequestBudget
        {
            internal float Energy;
            internal float Last;
        }

        private static readonly Dictionary<Body, RequestBudget> RequestBudgets = new Dictionary<Body, RequestBudget>();

        /// <summary>Together is installed and the local process can talk to it.</summary>
        internal static bool Available => Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey("CasualtiesMP");

        /// <summary>Online (Together running). Short-circuits on Available so no Together type is touched in singleplayer.</summary>
        internal static bool IsOnline => Available && TogetherBridge.IsRunning();

        internal static ShrapnelProfile ProfileOf(ShardSource source)
        {
            switch (source)
            {
                case ShardSource.GroundGlass: return ShrapnelProfiles.GroundGlass;
                case ShardSource.Lightbulb: return ShrapnelProfiles.Lightbulb;
                case ShardSource.Bullet: return ShrapnelProfiles.Bullet;
                case ShardSource.MineExplosion: return ShrapnelProfiles.MineExplosion;
                case ShardSource.DynamiteExplosion: return ShrapnelProfiles.DynamiteExplosion;
                case ShardSource.TurretExplosion: return ShrapnelProfiles.TurretExplosion;
                case ShardSource.Syringe: return ShrapnelProfiles.Syringe;
                case ShardSource.SmallBullet: return ShrapnelProfiles.SmallBullet;
                case ShardSource.Stalactite: return ShrapnelProfiles.Stalactite;
                default: return ShrapnelProfiles.GenericExplosion;
            }
        }

        /// <summary>Single entry for every shrapnel source hook.</summary>
        internal static void Gain(Limb limb, ShardSource source)
        {
            if (limb == null) return;
            ShrapnelProfile profile = ProfileOf(source);
            if (profile == null) return;
            int before = limb.shrapnel;
            if (before >= ShrapnelState.MaxShrapnel) return;

            if (!IsOnline)
            {
                ShrapnelState.ApplyProfile(limb, profile);
                DebugGain(source, before, limb);
                return;
            }

            if (TogetherBridge.IsServer())
            {
                // Host authority: roll here and tell the clients what the limb now carries.
                ShrapnelState.ApplyProfile(limb, profile);
                DebugGain(source, before, limb);
                BroadcastState(limb);
            }
            else
            {
                SendRequest(limb, source);
            }
        }

        private static void DebugGain(ShardSource source, int before, Limb limb)
        {
            if (!Plugin.DebugLog || limb == null) return;
            Plugin.LogInfo("[Embedded Shrapnel Overhaul] gain source=" + source + " limb=" + LimbLabel(limb) + " before=" + before + " after=" + limb.shrapnel);
        }

        private static string LimbLabel(Limb limb)
        {
            if (limb == null) return "null";
            int index = -1;
            if (limb.body != null && limb.body.limbs != null) index = Array.IndexOf(limb.body.limbs, limb);
            return (limb.body != null ? limb.body.name : "?") + "#" + index;
        }

        private static void SendRequest(Limb limb, ShardSource source)
        {
            try
            {
                TogetherBridge.SendRequest(Channel, limb, (byte)source);
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] sent shard request source=" + source);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard request failed: " + ex.Message);
            }
        }

        // GroundGlass is a special case: Together 5.5.9 also owns the barefoot glass hit. Its claim is
        // sent ReliableUnordered while this request is ReliableOrdered, so either can arrive first.
        // TrapClaimGlassPatch suppresses Together's claim-side ApplyGlassLimb for remote limbs; here the
        // same method is run exactly once through AllowApplyOnce (damage, sprite, sound) and then the
        // GroundGlass profile (3-5 glass, additive) is rolled on top of the limb's current count.
        private static void HandleGroundGlass(Limb limb)
        {
            if (limb == null) return;
            int recorded = ShrapnelState.RecordedCount(limb);
            int actual = limb.shrapnel;
            if (Plugin.DebugLog)
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] glass request: recorded=" + recorded + " actual=" + actual);
            if (limb.prostheticInfo.hasProsthetic) return;
            if (TogetherShrapnelPatches.GlassInstalled)
            {
                TrapClaimGlassPatch.AllowApplyOnce(limb);
                ShrapnelState.Reconcile(limb);
            }
            else
            {
                // Bridge missing (unexpected Together version): Together's AcceptGlass already ran
                // ApplyGlassLimb (damage + shrapnel = 5) before this request. Normalise its write and only
                // re-apply the barefoot damage when the limb already had shrapnel and Together skipped it.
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
                    limb.shrapnel = Math.Min(recorded, ShrapnelState.MaxShrapnel);
                }
            }
            ShrapnelState.ApplyProfile(limb, ProfileOf(ShardSource.GroundGlass));
            BroadcastState(limb);
        }

        private static void BroadcastState(Limb limb)
        {
            if (limb == null || !IsOnline || !TogetherBridge.IsServer()) return;
            int count = Mathf.Clamp(limb.shrapnel, 0, ShrapnelState.MaxShrapnel);
            List<ShrapnelVisualCategory> cats = ShrapnelState.GetVisuals(limb, count);
            byte[] bytes = new byte[cats.Count];
            for (int i = 0; i < cats.Count; i++) bytes[i] = (byte)cats[i];
            TogetherBridge.SendState(Channel, limb, (byte)count, bytes);
            LastBroadcast[limb] = limb.shrapnel;
            if (Plugin.DebugLog)
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] broadcast limb=" + LimbLabel(limb) + " count=" + count + " cats=" + cats.Count);
        }

        /// <summary>Server side of a client request, called by TogetherBridge after the packet was read.</summary>
        internal static void HandleRequest(Limb limb, byte sourceRaw, Body senderBody)
        {
            try
            {
                if (!IsOnline || !TogetherBridge.IsServer()) return;
                if (limb == null || limb.body == null) return;
                ShardSource source = (ShardSource)sourceRaw;
                if (!IsClientSourceAllowed(source)) return;
                if (senderBody == null) return;
                if (Vector2.Distance(senderBody.transform.position, limb.body.transform.position) > MaxInteractionDistance) return;
                if (!AllowRequest(senderBody)) return;
                if (limb.shrapnel >= ShrapnelState.MaxShrapnel) return;
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] request source=" + source + " limb=" + LimbLabel(limb) + " before=" + limb.shrapnel);

                // The client never rolls. The host is the only place a shard list grows.
                if (source == ShardSource.GroundGlass)
                {
                    HandleGroundGlass(limb);
                    return;
                }
                ShrapnelState.ApplyProfile(limb, ProfileOf(source));
                BroadcastState(limb);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard server handler failed: " + ex.Message);
            }
        }

        /// <summary>Client side of a host state message, called by TogetherBridge after the packet was read.</summary>
        internal static void HandleState(Limb limb, byte count, byte[] rawCats)
        {
            try
            {
                if (limb == null) return;
                if (!IsOnline || TogetherBridge.IsServer()) return;
                int n = Math.Min((int)count, ShrapnelState.MaxShrapnel);
                List<ShrapnelVisualCategory> cats = new List<ShrapnelVisualCategory>(n);
                for (int i = 0; i < n; i++)
                {
                    byte c = rawCats != null && i < rawCats.Length ? rawCats[i] : (byte)ShrapnelVisualCategory.Metal;
                    cats.Add(c <= (byte)ShrapnelVisualCategory.Stalactite ? (ShrapnelVisualCategory)c : ShrapnelVisualCategory.Metal);
                }
                ShrapnelState.SetRemote(limb, n, cats);
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] client state limb=" + LimbLabel(limb) + " count=" + n + " cats=" + cats.Count);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard client handler failed: " + ex.Message);
            }
        }

        private static bool IsClientSourceAllowed(ShardSource source)
        {
            return source == ShardSource.GroundGlass
                || source == ShardSource.Lightbulb
                || source == ShardSource.Bullet
                || source == ShardSource.SmallBullet
                || source == ShardSource.Syringe
                || source == ShardSource.Stalactite;
        }

        private static bool AllowRequest(Body body)
        {
            if (body == null) return false;
            float now = Time.unscaledTime;
            RequestBudget b;
            if (!RequestBudgets.TryGetValue(body, out b))
            {
                b = new RequestBudget { Energy = MaxRequestsPerSecond, Last = now };
                RequestBudgets[body] = b;
            }
            b.Energy = Mathf.Min(MaxRequestsPerSecond, b.Energy + (now - b.Last) * MaxRequestsPerSecond);
            b.Last = now;
            if (b.Energy < 1f) return false;
            b.Energy -= 1f;
            return true;
        }

        /// <summary>Host retry / registration + low-rate authority sweeper for limb changes made outside the hooks (pulling shards).</summary>
        internal static void Tick()
        {
            try
            {
                ShardPatchRecover.RecoverPending();
            }
            catch (Exception ex)
            {
                if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] pending restore failed: " + ex.Message);
            }

            float t = Time.unscaledTime;
            if (t >= _nextPrune)
            {
                _nextPrune = t + PruneInterval;
                try { PruneStale(); } catch (Exception ex) { if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] prune failed: " + ex.Message); }
            }

            if ((!_serverRegistered || !_clientRegistered) && Available)
            {
                if (t >= _nextRetry)
                {
                    _nextRetry = t + 5f;
                    if (!_serverRegistered)
                    {
                        try
                        {
                            TogetherBridge.RegisterServerReceiver(Channel);
                            _serverRegistered = true;
                        }
                        catch (Exception ex)
                        {
                            Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard server channel failed: " + ex.Message);
                        }
                    }
                    if (!_clientRegistered)
                    {
                        try
                        {
                            TogetherBridge.RegisterClientReceiver(Channel);
                            _clientRegistered = true;
                        }
                        catch (Exception ex)
                        {
                            Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard client channel failed: " + ex.Message);
                        }
                    }
                    if (_serverRegistered && _clientRegistered && !_registerAnnounced)
                    {
                        _registerAnnounced = true;
                        Plugin.LogInfo("[Embedded Shrapnel Overhaul] shard sync channel registered.");
                    }
                }
            }

            if (!IsOnline || !TogetherBridge.IsServer()) return;

            // Periodic full resend: late joiners / reconnecting clients have no categories yet because
            // the host only broadcasts on change. Every limb that carries shrapnel is re-sent.
            if (t >= _nextFullSync)
            {
                _nextFullSync = t + FullSyncInterval;
                try { FullSync(); } catch (Exception ex) { if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] full sync failed: " + ex.Message); }
            }

            if (t < _nextSweep) return;
            _nextSweep = t + 0.2f;
            try
            {
                SweepPlayers();
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard sweeper failed: " + ex.Message);
            }
        }

        private static void FullSync()
        {
            TogetherBridge.ForEachPlayerBody(CheckBodyForFullSync);
            if (PlayerCamera.main != null && PlayerCamera.main.body != null)
                CheckBodyForFullSync(PlayerCamera.main.body);
        }

        private static void CheckBodyForFullSync(Body body)
        {
            if (body == null || body.limbs == null) return;
            for (int i = 0; i < body.limbs.Length; i++)
            {
                Limb limb = body.limbs[i];
                if (limb == null) continue;
                if (limb.shrapnel > 0 || ShrapnelState.RecordedCount(limb) > 0) BroadcastState(limb);
            }
        }

        private static void SweepPlayers()
        {
            TogetherBridge.ForEachPlayerBody(CheckBody);
            if (PlayerCamera.main != null && PlayerCamera.main.body != null)
                CheckBody(PlayerCamera.main.body);
        }

        private static void CheckBody(Body body)
        {
            Limb[] limbs = body.limbs;
            if (limbs == null) return;
            for (int i = 0; i < limbs.Length; i++)
            {
                Limb limb = limbs[i];
                if (limb == null) continue;
                int now = limb.shrapnel;
                int last;
                if (!LastBroadcast.TryGetValue(limb, out last))
                {
                    LastBroadcast[limb] = now;
                    if (ShrapnelState.RecordedCount(limb) != now)
                    {
                        if (Plugin.DebugLog)
                            Plugin.LogInfo("[Embedded Shrapnel Overhaul] sweep initial mismatch limb=" + LimbLabel(limb) + " count=" + now + " recorded=" + ShrapnelState.RecordedCount(limb));
                        BroadcastState(limb);
                    }
                    continue;
                }
                if (last == now) continue;
                // A shrink normally comes from pulling shards out in ShrapnelMinigame; trim the recorded kinds to match.
                if (now < last) ShrapnelState.TrimToCount(limb, now);
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] sweep limb=" + LimbLabel(limb) + " " + last + " -> " + now);
                BroadcastState(limb);
            }
        }

        /// <summary>Removes dictionary entries whose Unity object was destroyed (world regen, player left, ...).</summary>
        private static void PruneStale()
        {
            try { ShrapnelState.PruneStale(); } catch { }
            try { ShrapnelMinigameStartPatch.PruneStale(); } catch { }
            if (LastBroadcast.Count > 0)
            {
                List<Limb> dead = null;
                foreach (KeyValuePair<Limb, int> pair in LastBroadcast)
                {
                    if (pair.Key == null) (dead ?? (dead = new List<Limb>())).Add(pair.Key);
                }
                if (dead != null) for (int i = 0; i < dead.Count; i++) LastBroadcast.Remove(dead[i]);
            }
            if (RequestBudgets.Count > 0)
            {
                float now = Time.unscaledTime;
                List<Body> dead = null;
                foreach (KeyValuePair<Body, RequestBudget> pair in RequestBudgets)
                {
                    if (pair.Key == null || now - pair.Value.Last > 5f) (dead ?? (dead = new List<Body>())).Add(pair.Key);
                }
                if (dead != null) for (int i = 0; i < dead.Count; i++) RequestBudgets.Remove(dead[i]);
            }
        }
    }
}
