using System;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Falling ordinary stalactite. Ice stalactites share the same DamagingCrate hit method, so the
    /// object's BuildingEntity.id is the discriminator. Only when this hit really removed at least
    /// 15 muscleHealth does it roll 70% for 1-2 stalactite shards; the damage itself is never touched.
    /// </summary>
    [HarmonyPatch(typeof(DamagingCrate), "OnCollisionEnter2D")]
    internal static class IcicleHook
    {
        private const string NormalId = "stalactite";
        private const float RollChance = 0.7f;
        private const float MuscleFloor = 15f;

        private static Limb _target;
        private static float _muscleBefore;
        private static bool _armed;

        [HarmonyPrefix]
        private static bool Before(DamagingCrate __instance, Collision2D collision)
        {
            _armed = false;
            _target = null;
            if (__instance == null || collision == null || collision.gameObject == null) return true;
            try
            {
                BuildingEntity entity = __instance.GetComponent<BuildingEntity>();
                if (entity == null || entity.id != NormalId) return true;

                Limb limb = Body.LimbFromObject(collision.gameObject, collision.GetContact(0).point);
                if (limb == null) return true;

                _target = limb;
                _muscleBefore = limb.muscleHealth;
                _armed = true;
            }
            catch (Exception error)
            {
                _armed = false;
                _target = null;
                if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] stalactite probe failed: " + error.Message);
            }
            return true;
        }

        [HarmonyPostfix]
        private static void After(DamagingCrate __instance, Collision2D collision)
        {
            if (!_armed) return;
            _armed = false;
            Limb limb = _target;
            _target = null;
            if (limb == null) return;

            float drop = _muscleBefore - limb.muscleHealth;
            if (drop < MuscleFloor) return;
            if (UnityEngine.Random.value >= RollChance) return;

            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] stalactite hit drop=" + drop + " limb=" + limb.body.name);
            }
            ShardHub.Inject(limb, DamageCause.Stalactite);
        }

        internal static void Undo()
        {
            _armed = false;
            _target = null;
        }
    }
}
