using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// TurretScript.Shoot (turrets, gun mines, traps, guard pistols). The vanilla method writes a
    /// fixed shrapnel value to whichever limb it hit. This hook parks only the limbs the shot can
    /// reach, then turns every detected write into a Gunshot / LightGunshot roll.
    /// </summary>
    [HarmonyPatch(typeof(TurretScript), nameof(TurretScript.Shoot))]
    internal static class GunHitHook
    {
        private static readonly LimbSentinelBatch Batch = new LimbSentinelBatch();
        private static readonly List<Limb> Reachable = new List<Limb>();

        [HarmonyPrefix]
        private static bool Before(FireInfo info)
        {
            Batch.RestoreAll();
            Reachable.Clear();
            CollectReachable(info);
            for (int i = 0; i < Reachable.Count; i++) Batch.Arm(Reachable[i]);
            return true;
        }

        [HarmonyPostfix]
        private static void After(FireInfo info)
        {
            if (Batch.IsEmpty) return;

            bool hostClaimWillRoll = ShardHub.ActiveGuest && TogetherBinding.BulletBridgeReady;
            List<LimbWrite> writes = Batch.ReleaseWritten();
            for (int i = 0; i < writes.Count; i++)
            {
                Limb limb = writes[i].Limb;
                int written = writes[i].Written;
                if (limb == null || written <= 0) continue;
                if (hostClaimWillRoll) continue;

                DamageCause cause = written <= 2 ? DamageCause.LightGunshot : DamageCause.Gunshot;
                if (ShardOverhaulPlugin.VerboseLog)
                {
                    ShardOverhaulPlugin.LogInfo("[ESO] gun hit write=" + written + " cause=" + cause);
                }
                ShardHub.Inject(limb, cause);
            }
        }

        /// <summary>Mirrors the raycast in TurretScript.Shoot and keeps only the closest limb of each hit body.</summary>
        private static void CollectReachable(FireInfo info)
        {
            if (info == null) return;
            RaycastHit2D[] rayHits = Physics2D.RaycastAll(info.pos, info.dir, 200f,
                LayerMask.GetMask("Ground", "Body", "Limb", "Descriptor"));
            for (int i = 0; i < rayHits.Length; i++)
            {
                RaycastHit2D rayHit = rayHits[i];
                if (rayHit.collider == null) continue;
                if (info.ignoreTrans != null && rayHit.transform == info.ignoreTrans) continue;

                Limb colliderLimb = rayHit.collider.GetComponent<Limb>();
                Body body = colliderLimb != null ? colliderLimb.body : rayHit.collider.GetComponent<Body>();
                if (body == null || body.limbs == null || body.limbs.Length == 0) continue;

                Limb target = info.forceHead ? body.limbs[0] : body.GetClosestLimb(rayHit.point);
                if (target != null && !Reachable.Contains(target)) Reachable.Add(target);
            }
        }

        internal static void Undo()
        {
            Batch.RestoreAll();
        }
    }
}
