using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Keeps the material list that belongs to every limb's shrapnel count. limb.shrapnel is the
    /// authoritative number; this ledger only supplies the kinds and keeps both in step.
    /// </summary>
    internal static class LimbInventory
    {
        internal const int MaxShards = 15;

        private static readonly Dictionary<Limb, List<MaterialKind>> Stacks =
            new Dictionary<Limb, List<MaterialKind>>();

        /// <summary>Aligns the stored kinds with limb.shrapnel after any outside write; missing kinds become Metal.</summary>
        internal static void Normalize(Limb limb)
        {
            if (limb == null) return;
            if (limb.shrapnel < 0) return; // sentinel held by a hook, do not touch

            int count = limb.shrapnel > MaxShards ? MaxShards : limb.shrapnel;
            if (limb.shrapnel != count) limb.shrapnel = count;

            if (count == 0)
            {
                Stacks.Remove(limb);
                return;
            }

            List<MaterialKind> kinds;
            if (!Stacks.TryGetValue(limb, out kinds) || kinds == null)
            {
                kinds = new List<MaterialKind>(count);
                Stacks[limb] = kinds;
            }

            if (kinds.Count > count) kinds.RemoveRange(count, kinds.Count - count);
            for (int i = kinds.Count; i < count; i++) kinds.Add(MaterialKind.Metal);
        }

        /// <summary>Draws amount + kinds from rule and adds them; never goes past MaxShards.</summary>
        internal static void AddRoll(Limb limb, ShardRule rule)
        {
            if (limb == null || rule == null || limb.shrapnel < 0) return;

            Normalize(limb);
            int before = limb.shrapnel;
            int room = MaxShards - before;
            if (room <= 0) return;

            int draw = rule.DrawCount();
            int added = draw < room ? draw : room;
            limb.shrapnel = before + added;
            if (added <= 0) return;

            List<MaterialKind> kinds = StackFor(limb);
            for (int i = 0; i < added; i++) kinds.Add(rule.DrawKind());
        }

        internal static void ShrinkTo(Limb limb, int count)
        {
            if (limb == null) return;
            if (count > MaxShards) count = MaxShards;
            if (count <= 0)
            {
                Stacks.Remove(limb);
                return;
            }
            List<MaterialKind> kinds;
            if (!Stacks.TryGetValue(limb, out kinds) || kinds == null) return;
            if (kinds.Count > count) kinds.RemoveRange(count, kinds.Count - count);
            if (kinds.Count == 0) Stacks.Remove(limb);
        }

        internal static void ReplaceKinds(Limb limb, List<MaterialKind> kinds)
        {
            if (limb == null) return;
            if (kinds == null || kinds.Count == 0)
            {
                Stacks.Remove(limb);
                return;
            }
            Stacks[limb] = new List<MaterialKind>(kinds);
        }

        internal static int KindsCount(Limb limb)
        {
            if (limb == null) return 0;
            List<MaterialKind> kinds;
            return Stacks.TryGetValue(limb, out kinds) && kinds != null ? kinds.Count : 0;
        }

        /// <summary>Overwrites a client limb with the host's authoritative count and material list.</summary>
        internal static void OverwriteFromHost(Limb limb, int count, List<MaterialKind> kinds)
        {
            if (limb == null) return;
            if (count < 0) count = 0;
            if (count > MaxShards) count = MaxShards;
            limb.shrapnel = count;
            if (count == 0)
            {
                Stacks.Remove(limb);
                return;
            }

            var copy = new List<MaterialKind>(count);
            for (int i = 0; i < count; i++)
            {
                copy.Add(kinds != null && i < kinds.Count ? kinds[i] : MaterialKind.Metal);
            }
            Stacks[limb] = copy;
        }

        /// <summary>Fresh list for display. Does not append to or trim the stored list beyond Normalize.</summary>
        internal static List<MaterialKind> ReadKinds(Limb limb, int count)
        {
            if (count < 0) count = 0;
            if (count > MaxShards) count = MaxShards;
            var view = new List<MaterialKind>(count);
            if (limb == null) return view;

            Normalize(limb);
            List<MaterialKind> stored;
            Stacks.TryGetValue(limb, out stored);
            for (int i = 0; i < count; i++)
            {
                view.Add(stored != null && i < stored.Count ? stored[i] : MaterialKind.Metal);
            }
            return view;
        }

        internal static Sprite PickSprite(MaterialKind kind, Sprite fallback)
        {
            if (kind == MaterialKind.Metal) return ShardOverhaulPlugin.MetalShardSprite ?? fallback;
            if (kind == MaterialKind.Glass) return ShardOverhaulPlugin.GlassShardSprite ?? fallback;
            if (kind == MaterialKind.Stalactite) return ShardOverhaulPlugin.StalactiteShardSprite ?? fallback;
            return fallback;
        }

        internal static void DropDead()
        {
            if (Stacks.Count == 0) return;
            var gone = new List<Limb>();
            foreach (var entry in Stacks)
            {
                if (entry.Key == null) gone.Add(entry.Key);
            }
            for (int i = 0; i < gone.Count; i++) Stacks.Remove(gone[i]);
        }

        private static List<MaterialKind> StackFor(Limb limb)
        {
            List<MaterialKind> kinds;
            if (!Stacks.TryGetValue(limb, out kinds) || kinds == null)
            {
                kinds = new List<MaterialKind>();
                Stacks[limb] = kinds;
            }
            return kinds;
        }
    }
}
