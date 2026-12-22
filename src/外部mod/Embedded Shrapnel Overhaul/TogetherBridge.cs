using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using LiteNetLib;
using LiteNetLib.Utils;
using Together;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Every direct reference to Together / LiteNetLib lives here. Each entry point is only called
    /// after ShrapnelNetwork.Available (CasualtiesMP is loaded and Together is in the plugin list),
    /// and every method is NoInlining so the JIT never has to resolve a Together type when the
    /// plugin is used in singleplayer without Together installed.
    /// </summary>
    internal static class TogetherBridge
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsRunning() { return Net.IsRunning; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsServer() { return Net.IsServer; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsClient() { return Net.IsClient; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsHostOnline() { return Net.IsRunning && Net.IsServer; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RegisterServerReceiver(string channel)
        {
            Multiplayer.RegisterCustomServerReceiver(channel, OnServerMessage);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RegisterClientReceiver(string channel)
        {
            Multiplayer.RegisterCustomClientReceiver(channel, OnClientMessage);
        }

        private static void OnServerMessage(ScavPlayer plr, NetDataReader reader)
        {
            try
            {
                if (reader == null) return;
                reader.Get(out byte kind);
                if (kind != ShrapnelNetwork.MsgRequest) return;
                reader.Get(out byte sourceRaw);
                reader.Get(out AnyObjectNetId target);
                if (!target.TryGetLimb(out Limb limb) || limb == null || limb.body == null) return;
                Body senderBody = plr != null ? plr.body : null;
                ShrapnelNetwork.HandleRequest(limb, sourceRaw, senderBody);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard server handler failed: " + ex.Message);
            }
        }

        private static void OnClientMessage(NetDataReader reader)
        {
            try
            {
                if (reader == null) return;
                reader.Get(out byte kind);
                if (kind != ShrapnelNetwork.MsgState) return;
                reader.Get(out AnyObjectNetId target);
                reader.Get(out byte count);
                reader.Get(out byte catsCount);
                byte[] cats = new byte[catsCount];
                for (int i = 0; i < catsCount; i++) reader.Get(out cats[i]);
                if (!target.TryGetLimb(out Limb limb) || limb == null) return;
                ShrapnelNetwork.HandleState(limb, count, cats);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] shard client handler failed: " + ex.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SendRequest(string channel, Limb limb, byte source)
        {
            AnyObjectNetId target = new AnyObjectNetId(limb);
            NetDataWriter writer = Multiplayer.CreateNamedWriter(channel);
            writer.Put(ShrapnelNetwork.MsgRequest);
            writer.Put(source);
            writer.Put(target);
            Net.Client_Send(DeliveryMethod.ReliableOrdered, writer);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SendState(string channel, Limb limb, byte count, byte[] categories)
        {
            NetDataWriter writer = Multiplayer.CreateNamedWriter(channel);
            writer.Put(ShrapnelNetwork.MsgState);
            writer.Put(new AnyObjectNetId(limb));
            writer.Put(count);
            writer.Put((byte)categories.Length);
            for (int i = 0; i < categories.Length; i++) writer.Put(categories[i]);
            Net.Server_SendToClients(DeliveryMethod.ReliableOrdered, writer, ServerMain.AllClientIdsExceptHost);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ForEachPlayerBody(Action<Body> action)
        {
            if (action == null) return;
            foreach (ScavPlayer plr in ScavPlayer.AllPlayers)
            {
                Body body = plr != null ? plr.body : null;
                if (body != null) action(body);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void CollectPlayerLimbs(List<Limb> limbs, HashSet<Limb> seen)
        {
            if (limbs == null || seen == null) return;
            foreach (ScavPlayer plr in ScavPlayer.AllPlayers)
            {
                Body body = plr != null ? plr.body : null;
                if (body == null || body.limbs == null) continue;
                for (int i = 0; i < body.limbs.Length; i++)
                {
                    Limb limb = body.limbs[i];
                    if (limb != null && seen.Add(limb)) limbs.Add(limb);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ExtendShrapnelSessionOwners(int need)
        {
            List<ScavPlayer> owners = MinigameMPManager.ShrapnelMinigameSession.client_shrapnel_owners;
            while (owners.Count < need) owners.Add(null);
        }
    }
}
