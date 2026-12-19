using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using LiteNetLib;
using LiteNetLib.Utils;
using Together;
using UnityEngine;

namespace ShrapnelVariants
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
    }

    /// <summary>
    /// Multiplayer bridge for shrapnel gains.
    /// Singleplayer: apply locally.
    /// Host/server: apply locally, then broadcast the limb state to every other client.
    /// Client: do not roll locally; ask the host to roll for the target limb and wait for the broadcast.
    /// The wire identity is Together's AnyObjectNetId(new Limb): it carries the body net id and the limb index,
    /// and resolves back to the same limb on either endpoint.
    /// </summary>
    internal static class ShrapnelNetwork
    {
        private const string Channel = "shrapnelvariants.shard.sync.v1";
        private const byte MsgRequest = 1;
        private const byte MsgState = 2;

        private static bool _serverRegistered;
        private static bool _clientRegistered;
        private static bool _registerAnnounced;
        private static float _nextRetry;
        private static float _nextSweep;
        private static readonly Dictionary<Limb, int> LastBroadcast = new Dictionary<Limb, int>();

        /// <summary>Together is installed and the local process can talk to it.</summary>
        internal static bool Available => Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey("CasualtiesMP");

        private static bool IsOnline => Available && Net.IsRunning;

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
                default: return ShrapnelProfiles.GenericExplosion;
            }
        }

        /// <summary>Single entry for every shrapnel source hook.</summary>
        internal static void Gain(Limb limb, ShardSource source)
        {
            if (limb == null) return;
            ShrapnelProfile profile = ProfileOf(source);
            if (profile == null) return;

            if (!IsOnline)
            {
                ShrapnelState.ApplyProfile(limb, profile);
                return;
            }

            if (Net.IsServer)
            {
                // Host authority: roll here and tell the clients what the limb now carries.
                ShrapnelState.ApplyProfile(limb, profile);
                BroadcastState(limb);
            }
            else
            {
                SendRequest(limb, source);
            }
        }

        private static void SendRequest(Limb limb, ShardSource source)
        {
            try
            {
                AnyObjectNetId target = new AnyObjectNetId(limb);
                NetDataWriter writer = Multiplayer.CreateNamedWriter(Channel);
                writer.Put(MsgRequest);
                writer.Put((byte)source);
                writer.Put(target);
                Net.Client_Send(DeliveryMethod.ReliableOrdered, writer);
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[ShrapnelVariants] sent shard request source=" + source);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[ShrapnelVariants] shard request failed: " + ex.Message);
            }
        }

        // GroundGlass is a special case: Together 5.5.9 also owns the barefoot glass hit.
        // On the first hit Together's own claim applied the damage on the host copy (shrapnel 5).
        // Later hits Together skips the re-injury once the limb has shrapnel, so the host re-applies
        // the same barefoot damage here and queues a health publish; otherwise clients get the
        // one-hit server health back and only the first step seems to hurt.
        private static void HandleGroundGlass(ScavPlayer plr, Limb limb)
        {
            int recorded = ShrapnelState.RecordedCount(limb);
            int actual = limb.shrapnel;
            if (recorded == 0 && actual == 5)
            {
                limb.shrapnel = 0;
            }
            else
            {
                if (recorded > 0 && !limb.prostheticInfo.hasProsthetic)
                {
                    limb.skinHealth -= UnityEngine.Random.Range(25f, 40f);
                    limb.muscleHealth -= 20f;
                    limb.bleedAmount += UnityEngine.Random.Range(5f, 20f);
                    limb.pain += 80f;
                }
                limb.shrapnel = recorded;
            }
            ShrapnelState.ApplyProfile(limb, ProfileOf(ShardSource.GroundGlass));
            BroadcastState(limb);
        }

        private static void BroadcastState(Limb limb)
        {
            if (limb == null || !Net.IsRunning || !Net.IsServer) return;
            int count = Mathf.Clamp(limb.shrapnel, 0, 255);
            List<ShrapnelVisualCategory> cats = ShrapnelState.GetVisuals(limb, count);
            NetDataWriter writer = Multiplayer.CreateNamedWriter(Channel);
            writer.Put(MsgState);
            writer.Put(new AnyObjectNetId(limb));
            writer.Put((byte)count);
            writer.Put((byte)cats.Count);
            for (int i = 0; i < cats.Count; i++)
                writer.Put((byte)cats[i]);
            Net.Server_SendToClients(DeliveryMethod.ReliableOrdered, writer, ServerMain.AllClientIdsExceptHost);
            LastBroadcast[limb] = limb.shrapnel;
            if (Plugin.DebugLog)
                Plugin.LogInfo("[ShrapnelVariants] broadcast shard state count=" + count);
        }

        private static void ServerLoad(ScavPlayer plr, NetDataReader reader)
        {
            try
            {
                if (!Net.IsServer || reader == null) return;
                reader.Get(out byte kind);
                if (kind != MsgRequest) return;
                reader.Get(out byte sourceRaw);
                reader.Get(out AnyObjectNetId target);
                ShardSource source = (ShardSource)sourceRaw;
                if (source < ShardSource.GroundGlass || source > ShardSource.Syringe) return;
                if (!target.TryGetLimb(out Limb limb) || limb == null || limb.body == null) return;

                // The client never rolls. The host is the only place a shard list grows.
                if (source == ShardSource.GroundGlass)
                {
                    HandleGroundGlass(plr, limb);
                    return;
                }
                ShrapnelState.ApplyProfile(limb, ProfileOf(source));
                BroadcastState(limb);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[ShrapnelVariants] shard server handler failed: " + ex.Message);
            }
        }

        private static void ClientLoad(NetDataReader reader)
        {
            try
            {
                if (!Net.IsRunning || Net.IsServer || reader == null) return;
                reader.Get(out byte kind);
                if (kind != MsgState) return;
                reader.Get(out AnyObjectNetId target);
                reader.Get(out byte count);
                reader.Get(out byte catsCount);
                List<ShrapnelVisualCategory> cats = new List<ShrapnelVisualCategory>(catsCount);
                for (int i = 0; i < catsCount; i++)
                {
                    reader.Get(out byte c);
                    if (c <= (byte)ShrapnelVisualCategory.Metal) cats.Add((ShrapnelVisualCategory)c);
                }
                if (!target.TryGetLimb(out Limb limb) || limb == null) return;
                ShrapnelState.SetRemote(limb, count, cats);
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[ShrapnelVariants] applied shard state count=" + count);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[ShrapnelVariants] shard client handler failed: " + ex.Message);
            }
        }

        /// <summary>Host retry / registration + low-rate authority sweeper for limb changes made outside the hooks (pulling shards).</summary>
        internal static void Tick()
        {
            try
            {
                ShardPatchRecover.RecoverPending();
            }
            catch { }

            if ((!_serverRegistered || !_clientRegistered) && Available)
            {
                float now = Time.unscaledTime;
                if (now >= _nextRetry)
                {
                    _nextRetry = now + 5f;
                    if (!_serverRegistered)
                    {
                        try
                        {
                            Multiplayer.RegisterCustomServerReceiver(Channel, ServerLoad);
                            _serverRegistered = true;
                        }
                        catch (Exception ex)
                        {
                            Plugin.LogWarning("[ShrapnelVariants] shard server channel failed: " + ex.Message);
                        }
                    }
                    if (!_clientRegistered)
                    {
                        try
                        {
                            Multiplayer.RegisterCustomClientReceiver(Channel, ClientLoad);
                            _clientRegistered = true;
                        }
                        catch (Exception ex)
                        {
                            Plugin.LogWarning("[ShrapnelVariants] shard client channel failed: " + ex.Message);
                        }
                    }
                    if (_serverRegistered && _clientRegistered && !_registerAnnounced)
                    {
                        _registerAnnounced = true;
                        Plugin.LogInfo("[ShrapnelVariants] shard sync channel registered.");
                    }
                }
            }

            if (!IsOnline || !Net.IsServer) return;
            float t = Time.unscaledTime;
            if (t < _nextSweep) return;
            _nextSweep = t + 0.2f;
            try
            {
                SweepPlayers();
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[ShrapnelVariants] shard sweeper failed: " + ex.Message);
            }
        }

        private static void SweepPlayers()
        {
            foreach (ScavPlayer plr in ScavPlayer.AllPlayers)
            {
                Body body = plr != null ? plr.body : null;
                if (body == null || body.limbs == null) continue;
                CheckBody(body);
            }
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
                    continue;
                }
                if (last == now) continue;
                // A shrink normally comes from pulling shards out in ShrapnelMinigame; trim the recorded kinds to match.
                if (now < last) ShrapnelState.TrimToCount(limb, now);
                BroadcastState(limb);
            }
        }
    }
}
