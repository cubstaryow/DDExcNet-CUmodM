using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using LiteNetLib;
using LiteNetLib.Utils;
using Together;

namespace EmbeddedShrapnelOverhaul
{
    internal enum LinkRole
    {
        Offline = 0,
        Alive = 1,
        Host = 2,
        Guest = 4
    }

    /// <summary>
    /// The single seam crossing into Together. No other type in this assembly may mention a Together
    /// or LiteNetLib type. Every member is NoInlining and only reached when ShardHub.TransportAvailable.
    /// </summary>
    internal static class TogetherGateway
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static LinkRole Query()
        {
            LinkRole role = LinkRole.Alive;
            if (!Net.IsRunning) return LinkRole.Offline;
            if (Net.IsServer) role |= LinkRole.Host;
            if (Net.IsClient) role |= LinkRole.Guest;
            return role;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void OpenServerChannel(string channel)
        {
            Multiplayer.RegisterCustomServerReceiver(channel, OnGuestIntent);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void OpenClientChannel(string channel)
        {
            Multiplayer.RegisterCustomClientReceiver(channel, OnHostSnapshot);
        }

        private static void OnGuestIntent(ScavPlayer sender, NetDataReader packet)
        {
            try
            {
                if (packet == null) return;
                if (packet.GetByte() != ShardHub.TagIntent) return;
                byte cause = packet.GetByte();
                AnyObjectNetId lane;
                packet.Get(out lane);

                Limb limb;
                if (!lane.TryGetLimb(out limb) || limb == null || limb.body == null) return;
                ShardHub.ReceiveIntent(limb, cause, sender != null ? sender.body : null);
            }
            catch (Exception fault)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] guest intent packet rejected: " + fault.Message);
            }
        }

        private static void OnHostSnapshot(NetDataReader packet)
        {
            try
            {
                if (packet == null) return;
                byte tag = packet.GetByte();
                if (tag == ShardHub.TagLayout)
                {
                    AnyObjectNetId layoutLane;
                    packet.Get(out layoutLane);
                    byte total = packet.GetByte();
                    var layout = new byte[total];
                    for (int i = 0; i < total; i++) layout[i] = packet.GetByte();
                    Limb layoutLimb;
                    if (!layoutLane.TryGetLimb(out layoutLimb) || layoutLimb == null) return;
                    ShardHub.ReceiveLayout(layoutLimb, layout);
                    return;
                }
                if (tag != ShardHub.TagSnapshot) return;
                AnyObjectNetId lane;
                packet.Get(out lane);
                byte count = packet.GetByte();
                var kinds = new byte[packet.GetByte()];
                for (int i = 0; i < kinds.Length; i++) kinds[i] = packet.GetByte();

                Limb limb;
                if (!lane.TryGetLimb(out limb) || limb == null) return;
                ShardHub.ReceiveSnapshot(limb, count, kinds);
            }
            catch (Exception fault)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] host snapshot packet rejected: " + fault.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SendLayout(string channel, Limb limb, byte[] layout)
        {
            NetDataWriter packet = Multiplayer.CreateNamedWriter(channel);
            packet.Put(ShardHub.TagLayout);
            packet.Put(new AnyObjectNetId(limb));
            packet.Put((byte)layout.Length);
            foreach (byte slot in layout) packet.Put(slot);
            Net.Server_SendToClients(DeliveryMethod.ReliableOrdered, packet, ServerMain.AllClientIdsExceptHost);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SendIntent(string channel, Limb limb, byte cause)
        {
            NetDataWriter packet = Multiplayer.CreateNamedWriter(channel);
            packet.Put(ShardHub.TagIntent);
            packet.Put(cause);
            packet.Put(new AnyObjectNetId(limb));
            Net.Client_Send(DeliveryMethod.ReliableOrdered, packet);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SendSnapshot(string channel, Limb limb, byte count, byte[] kinds)
        {
            NetDataWriter packet = Multiplayer.CreateNamedWriter(channel);
            packet.Put(ShardHub.TagSnapshot);
            packet.Put(new AnyObjectNetId(limb));
            packet.Put(count);
            packet.Put((byte)kinds.Length);
            foreach (byte kind in kinds) packet.Put(kind);
            Net.Server_SendToClients(DeliveryMethod.ReliableOrdered, packet, ServerMain.AllClientIdsExceptHost);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ForEachBody(Action<Body> visit)
        {
            if (visit == null) return;
            foreach (ScavPlayer player in ScavPlayer.AllPlayers)
            {
                Body body = player != null ? player.body : null;
                if (body != null) visit(body);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AppendPlayerLimbs(List<Limb> destination, HashSet<Limb> filter)
        {
            if (destination == null || filter == null) return;
            foreach (ScavPlayer player in ScavPlayer.AllPlayers)
            {
                Body body = player != null ? player.body : null;
                if (body == null || body.limbs == null) continue;
                foreach (Limb limb in body.limbs)
                {
                    if (limb != null && filter.Add(limb)) destination.Add(limb);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void GrowClientOwnerList(int size)
        {
            List<ScavPlayer> owners = MinigameMPManager.ShrapnelMinigameSession.client_shrapnel_owners;
            while (owners.Count < size) owners.Add(null);
        }
    }
}
