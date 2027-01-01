using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Ground glass hits. Together (multiplayer) or the vanilla method runs first and writes a fixed
    /// shrapnel count; this hook snapshots the touched body, then replaces only that write with the
    /// additive GlassStep roll on the local player.
    /// </summary>
    [HarmonyPatch(typeof(GroundGlass), "OnCollisionEnter2D")]
    internal static class GlassFootstepHook
    {
        private struct Footprint
        {
            internal int Shrapnel;
            internal float Pain;
        }

        private static readonly Dictionary<Limb, Footprint> Marks = new Dictionary<Limb, Footprint>();
        private static Body _markedBody;

        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        private static bool Before(GroundGlass __instance, Collision2D collision)
        {
            Marks.Clear();
            _markedBody = null;
            if (collision == null || collision.gameObject == null) return true;

            Body body;
            if (!collision.gameObject.TryGetComponent(out body) || body == null || body.limbs == null) return true;

            _markedBody = body;
            for (int i = 0; i < body.limbs.Length; i++)
            {
                Limb limb = body.limbs[i];
                if (limb != null) Marks[limb] = new Footprint { Shrapnel = limb.shrapnel, Pain = limb.pain };
            }
            return true;
        }

        [HarmonyPostfix]
        private static void After(GroundGlass __instance, Collision2D collision)
        {
            Body body = _markedBody;
            _markedBody = null;
            if (body == null || Marks.Count == 0)
            {
                Marks.Clear();
                return;
            }

            bool local = PlayerCamera.main != null && PlayerCamera.main.body == body;
            if (!local)
            {
                Marks.Clear();
                return;
            }

            foreach (var entry in Marks)
            {
                Limb limb = entry.Key;
                if (limb == null) continue;
                Footprint mark = entry.Value;
                if (limb.prostheticInfo.hasProsthetic) continue;
                if (limb.pain == mark.Pain) continue; // boots absorbed it or no limb was hit
                limb.shrapnel = mark.Shrapnel;
                ShardHub.Inject(limb, DamageCause.GlassStep);
            }
            Marks.Clear();
        }

        internal static void Undo()
        {
            if (Marks.Count == 0) return;
            foreach (var entry in Marks)
            {
                if (entry.Key != null) entry.Key.shrapnel = entry.Value.Shrapnel;
            }
            Marks.Clear();
            _markedBody = null;
        }
    }
}
