using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Helpers shared by the modern HarmonyX patches (no IL transpilers).</summary>
    internal static class ShardPatchUtil
    {
        internal static readonly List<Limb> Limbs = new List<Limb>();

        /// <summary>Collects every limb of every known player (plus the local camera body), once each.</summary>
        internal static void CollectLimbs()
        {
            Limbs.Clear();
            HashSet<Limb> seen = new HashSet<Limb>();
            if (ShrapnelNetwork.Available)
            {
                try { TogetherBridge.CollectPlayerLimbs(Limbs, seen); }
                catch (Exception ex) { if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] CollectLimbs (players) failed: " + ex.Message); }
            }
            try
            {
                Body local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (local != null && local.limbs != null)
                {
                    for (int i = 0; i < local.limbs.Length; i++)
                    {
                        Limb limb = local.limbs[i];
                        if (limb != null && seen.Add(limb)) Limbs.Add(limb);
                    }
                }
            }
            catch (Exception ex) { if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] CollectLimbs (local) failed: " + ex.Message); }
        }
    }

    // ------------------------------------------------------------------------------------------------
    // GroundGlass.OnCollisionEnter2D : modern replacement prefix.
    // The original writes limb.shrapnel = 5. This body is the original logic with only that line
    // replaced by ShrapnelNetwork.Gain(limb, ShardSource.GroundGlass) so the amount accumulates and
    // the rolled kinds are recorded.
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(GroundGlass), "OnCollisionEnter2D")]
    internal static class GroundGlassPatch
    {
        private sealed class Snap
        {
            internal int Shrap;
            internal float Pain;
        }

        private static readonly Dictionary<Limb, Snap> Snaps = new Dictionary<Limb, Snap>();
        private static Body _snappedBody;

        // Together 5.5.9 has its own GroundGlass prefix (TrapClaim.GlassHitLocal) for multiplayer.
        // This prefix runs first only to take a snapshot, then lets Together / the original method run.
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        private static bool Prefix(GroundGlass __instance, Collision2D collision)
        {
            Snaps.Clear();
            _snappedBody = null;
            if (collision == null || collision.gameObject == null) return true;
            if (!collision.gameObject.TryGetComponent<Body>(out var body) || body == null || body.limbs == null) return true;
            _snappedBody = body;
            for (int i = 0; i < body.limbs.Length; i++)
            {
                Limb limb = body.limbs[i];
                if (limb == null) continue;
                Snaps[limb] = new Snap { Shrap = limb.shrapnel, Pain = limb.pain };
            }
            return true;
        }

        // After Together's prefix (or the original method in singleplayer) ran:
        // a barefoot hit raised the chosen limb's pain and wrote shrapnel = 5.
        // Restore that limb's old count and roll GroundGlass (3-5 glass) through the authority layer.
        [HarmonyPostfix]
        private static void Postfix(GroundGlass __instance, Collision2D collision)
        {
            Body body = _snappedBody;
            _snappedBody = null;
            if (body == null || Snaps.Count == 0)
            {
                Snaps.Clear();
                return;
            }
            bool isLocal = PlayerCamera.main != null && PlayerCamera.main.body == body;
            if (!isLocal)
            {
                Snaps.Clear();
                return;
            }
            foreach (KeyValuePair<Limb, Snap> pair in Snaps)
            {
                Limb limb = pair.Key;
                if (limb == null) continue;
                Snap sn = pair.Value;
                if (limb.prostheticInfo.hasProsthetic) continue;
                if (limb.pain == sn.Pain) continue; // boots wore, or no limb was injured
                limb.shrapnel = sn.Shrap;
                ShrapnelNetwork.Gain(limb, ShardSource.GroundGlass);
            }
            Snaps.Clear();
        }

        internal static void RecoverPending()
        {
            if (Snaps.Count == 0) return;
            foreach (KeyValuePair<Limb, Snap> pair in Snaps)
                if (pair.Key != null) pair.Key.shrapnel = pair.Value.Shrap;
            Snaps.Clear();
            _snappedBody = null;
        }
    }

    [HarmonyPatch(typeof(CustomItemBehaviour), nameof(CustomItemBehaviour.Update))]
    internal static class CustomItemBehaviourUpdatePatch
    {
        private static Limb _bulbLimb;
        private static int _bulbPrev;

        [HarmonyPrefix]
        private static bool Prefix(CustomItemBehaviour __instance)
        {
            _bulbLimb = null;
            if (__instance == null) return true;
            Item it = __instance.GetComponent<Item>();
            if (it == null || it.id != "lightbulb") return true;
            Transform parent = it.transform.parent;
            if (parent == null) return true;
            InventorySlot slot = parent.GetComponent<InventorySlot>();
            if (slot == null) return true;
            Limb limb = slot.limb;
            if (limb == null) return true;
            _bulbLimb = limb;
            _bulbPrev = limb.shrapnel;
            limb.shrapnel = -1;
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(CustomItemBehaviour __instance)
        {
            Limb limb = _bulbLimb;
            if (limb == null) return;
            _bulbLimb = null;
            int prev = _bulbPrev;
            int now = limb.shrapnel;
            limb.shrapnel = prev;
            if (now != -1)
                ShrapnelNetwork.Gain(limb, ShardSource.Lightbulb);
        }

        internal static void RecoverPending()
        {
            Limb limb = _bulbLimb;
            if (limb == null) return;
            _bulbLimb = null;
            limb.shrapnel = _bulbPrev;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // TurretScript.Shoot: every hit limb is written to Clamp(...) by the original. Park all limbs at -1
    // before the shot and compare after: any limb no longer at -1 was hit by this shot -> restore its
    // old count and roll a bullet profile. The count the original wrote decides the profile:
    // 1-2 (the employee guard's pistol, playerDamageMultiplier 0.35) -> SmallBullet (1-2 metal),
    // 3-5 (turret / gunmine, multiplier 1) -> Bullet (4-5 metal).
    // Online clients skip the gain here: Together's own claim re-applies this hit on the host through
    // Stolen_ShootApplyDamageLimb, which is bridged to the profile layer as well. Sending a request
    // from the client as well would stack 5 (Together) + 4-5 (this mod) on the host.
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(TurretScript), nameof(TurretScript.Shoot))]
    internal static class TurretShootPatch
    {
        private static readonly Dictionary<Limb, int> Prevs = new Dictionary<Limb, int>();
        private static readonly List<Limb> Candidates = new List<Limb>();

        [HarmonyPrefix]
        private static bool Prefix(FireInfo info)
        {
            Prevs.Clear();
            Candidates.Clear();
            CollectCandidateLimbs(info);
            for (int i = 0; i < Candidates.Count; i++)
            {
                Limb limb = Candidates[i];
                if (limb == null) continue;
                Prevs[limb] = limb.shrapnel;
                limb.shrapnel = -1;
            }
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(FireInfo info)
        {
            if (Prevs.Count == 0) return;
            bool togetherOwnsClientShot = ShrapnelNetwork.IsOnline && TogetherBridge.IsClient() && TogetherShrapnelPatches.BulletInstalled;
            List<Limb> limbs = new List<Limb>(Prevs.Keys);
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                int prev;
                if (!Prevs.TryGetValue(limb, out prev)) continue;
                if (limb == null) continue;
                int now = limb.shrapnel;
                limb.shrapnel = prev;
                if (now <= 0) continue;
                if (togetherOwnsClientShot) continue;
                ShardSource source = now <= 2 ? ShardSource.SmallBullet : ShardSource.Bullet;
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] turret write: prev=" + prev + " rolled=" + now + " source=" + source);
                ShrapnelNetwork.Gain(limb, source);
            }
            Prevs.Clear();
        }

        /// <summary>
        /// Parks only the limbs this shot can actually write: replicate the raycast TurretScript.Shoot
        /// does and take the closest limb (or the head when forceHead) per hit body. Other players'
        /// limbs keep their real shrapnel value while the shot is being resolved.
        /// </summary>
        private static void CollectCandidateLimbs(FireInfo info)
        {
            if (info == null) return;
            RaycastHit2D[] hits = Physics2D.RaycastAll(info.pos, info.dir, 200f, LayerMask.GetMask("Ground", "Body", "Limb", "Descriptor"));
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit2D hit = hits[i];
                if (hit.collider == null) continue;
                if (info.ignoreTrans != null && hit.transform == info.ignoreTrans) continue;
                Body body = null;
                Limb limbComponent = hit.collider.GetComponent<Limb>();
                if (limbComponent != null) body = limbComponent.body;
                if (body == null) body = hit.collider.GetComponent<Body>();
                if (body == null || body.limbs == null || body.limbs.Length == 0) continue;
                Limb limb = info.forceHead ? body.limbs[0] : body.GetClosestLimb(hit.point);
                if (limb != null && !Candidates.Contains(limb)) Candidates.Add(limb);
            }
        }

        internal static void RecoverPending()
        {
            if (Prevs.Count == 0) return;
            foreach (KeyValuePair<Limb, int> pair in Prevs)
            {
                if (pair.Key != null) pair.Key.shrapnel = pair.Value;
            }
            Prevs.Clear();
        }
    }

    // ------------------------------------------------------------------------------------------------
    // ShyringeMinigame.Update: original sets limbh.shrapnel = Math.Max(limbh.shrapnel, 1) on the
    // syringe accident branch. Park that limb at -1; if the Update changed it, the accident ran:
    // restore and roll Syringe (1 metal).
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(SyringeMinigame), nameof(SyringeMinigame.Update))]
    internal static class SyringeMinigamePatch
    {
        private static readonly FieldInfo LimbField = AccessTools.Field(typeof(SyringeMinigame), "limb");
        private static Limb _pendingLimb;
        private static int _pendingPrev;

        [HarmonyPrefix]
        private static bool Prefix(SyringeMinigame __instance, List<RaycastResult> uiCasts)
        {
            _pendingLimb = null;
            if (__instance == null) return true;
            Limb limb = (Limb)LimbField.GetValue(__instance);
            if (limb == null) return true;
            _pendingLimb = limb;
            _pendingPrev = limb.shrapnel;
            limb.shrapnel = -1;
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(SyringeMinigame __instance, List<RaycastResult> uiCasts)
        {
            Limb limb = _pendingLimb;
            if (limb == null) return;
            _pendingLimb = null;
            int prev = _pendingPrev;
            int now = limb.shrapnel;
            limb.shrapnel = prev;
            if (now != -1)
                ShrapnelNetwork.Gain(limb, ShardSource.Syringe);
        }

        internal static void RecoverPending()
        {
            Limb limb = _pendingLimb;
            if (limb == null) return;
            _pendingLimb = null;
            limb.shrapnel = _pendingPrev;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // WorldGeneration.CreateExplosion: original sets item.shrapnel = 5 (when the chance roll passes)
    // only if the limb has no shrapnel yet. Snapshot every limb before, compare after: a limb whose
    // value changed was hit by this explosion -> restore the old count and roll the explosion profile.
    // The source is decided from the call stack exactly like the original mod (MineScript / DynamiteExplode
    // / TurretScript.Update / anything else).
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.CreateExplosion))]
    internal static class WorldGenerationCreateExplosionPatch
    {
        private const int MaxRememberedSources = 256;
        private static readonly Dictionary<Limb, int> Prevs = new Dictionary<Limb, int>();
        // FIFO table: never Clear() the whole map (that could drop a source whose Together boom claim
        // is still in flight); only the oldest entries are evicted once the cap is exceeded.
        private static readonly Dictionary<ExplosionParams, ShardSource> Sources = new Dictionary<ExplosionParams, ShardSource>();
        private static readonly List<ExplosionParams> SourcesOrder = new List<ExplosionParams>();

        /// <summary>Source remembered for an ExplosionParams instance (Together's boom claims reuse the same instance).</summary>
        internal static ShardSource SourceFor(ExplosionParams param)
        {
            if (param == null) return ShardSource.GenericExplosion;
            ShardSource source;
            if (Sources.TryGetValue(param, out source)) return source;
            return ShardSource.GenericExplosion;
        }

        private static void RememberSource(ExplosionParams param, ShardSource source)
        {
            if (param == null) return;
            if (!Sources.ContainsKey(param))
            {
                SourcesOrder.Add(param);
                if (SourcesOrder.Count > MaxRememberedSources)
                {
                    int drop = SourcesOrder.Count - MaxRememberedSources;
                    for (int i = 0; i < drop; i++)
                        if (SourcesOrder[i] != null) Sources.Remove(SourcesOrder[i]);
                    SourcesOrder.RemoveRange(0, drop);
                }
            }
            Sources[param] = source;
        }

        [HarmonyPrefix]
        private static bool Prefix(ExplosionParams param)
        {
            Prevs.Clear();
            // Stack trace resolution is only needed where a profile is picked (singleplayer / host).
            bool needSource = !ShrapnelNetwork.IsOnline || TogetherBridge.IsServer();
            if (param != null && needSource)
                RememberSource(param, ResolveExplosionSource());
            ShardPatchUtil.CollectLimbs();
            List<Limb> limbs = ShardPatchUtil.Limbs;
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                if (limb == null) continue;
                Prevs[limb] = limb.shrapnel;
            }
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(ExplosionParams param)
        {
            if (Prevs.Count == 0) return;
            ShardSource source = SourceFor(param);
            List<Limb> limbs = new List<Limb>(Prevs.Keys);
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                int prev;
                if (!Prevs.TryGetValue(limb, out prev)) continue;
                if (limb == null) continue;
                int now = limb.shrapnel;
                if (now <= prev) continue; // no hit (or a decrease made by something else)
                limb.shrapnel = prev;
                ShrapnelNetwork.Gain(limb, source);
            }
            Prevs.Clear();
        }

        private static ShardSource ResolveExplosionSource()
        {
            StackTrace stackTrace = new StackTrace();
            for (int i = 0; i < stackTrace.FrameCount; i++)
            {
                MethodBase methodBase = stackTrace.GetFrame(i)?.GetMethod();
                if (methodBase != null)
                {
                    string text = methodBase.DeclaringType?.Name;
                    string name = methodBase.Name;
                    if (text == "TrapClaim" && name == "ConsumeMine") return ShardSource.MineExplosion;
                    if (text == "MineScript" && (name == "Update" || name == "OnDestroy")) return ShardSource.MineExplosion;
                    if (text == "CustomItemBehaviour" && name == "DynamiteExplode") return ShardSource.DynamiteExplosion;
                    if (text == "TurretScript" && name == "Update") return ShardSource.TurretExplosion;
                }
            }
            return ShardSource.GenericExplosion;
        }

        internal static void RecoverPending()
        {
            if (Prevs.Count == 0) return;
            foreach (KeyValuePair<Limb, int> pair in Prevs)
            {
                if (pair.Key != null) pair.Key.shrapnel = pair.Value;
            }
            Prevs.Clear();
        }
    }

    // ------------------------------------------------------------------------------------------------
    // DamagingCrate.OnCollisionEnter2D: a falling stalactite strikes a player's limb. That method is
    // the shared hit code of ordinary "stalactite" and ice "icestalactite" (both type == 1), so the
    // source is identified by the sibling BuildingEntity.id. Only ordinary stalactite is handled here.
    // The original damage is left untouched; the prefix snapshots the target limb's musleHealth
    // before it is hit. The postfix only enters the roll when this hit really lowered musleHealth
    // (the original passed its speed/type guards and applied damage) by at least 15 points.
    // Then 70% chance, then 1-2 stalactite shards.
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(DamagingCrate), "OnCollisionEnter2D")]
    internal static class StalactiteHitPatch
    {
        private const string NormalStalactiteId = "stalactite";
        private const float ShardChance = 0.7f;
        private const float MinMuscleLoss = 15f;

        private static Limb _pendingLimb;
        private static float _beforeMuscle;
        private static bool _pending;

        [HarmonyPrefix]
        private static bool Prefix(DamagingCrate __instance, Collision2D collision)
        {
            _pending = false;
            _pendingLimb = null;
            if (__instance == null || collision == null || collision.gameObject == null) return true;
            try
            {
                BuildingEntity build = __instance.GetComponent<BuildingEntity>();
                if (build == null || build.id != NormalStalactiteId) return true;
                Limb limb = Body.LimbFromObject(collision.gameObject, collision.GetContact(0).point);
                if (limb == null) return true;
                _pendingLimb = limb;
                _beforeMuscle = limb.muscleHealth;
                _pending = true;
            }
            catch (Exception ex)
            {
                _pending = false;
                _pendingLimb = null;
                if (Plugin.DebugLog) Plugin.LogWarning("[Embedded Shrapnel Overhaul] stalactite snapshot failed: " + ex.Message);
            }
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(DamagingCrate __instance, Collision2D collision)
        {
            if (!_pending) return;
            _pending = false;
            Limb limb = _pendingLimb;
            _pendingLimb = null;
            if (limb == null) return;
            // Only a hit that actually lowered musleHealth by at least 15 points may roll.
            // Early returns of the original (slow fall, relative speed <= 6, ...) leave it unchanged.
            float musleLoss = _beforeMuscle - limb.muscleHealth;
            if (musleLoss < MinMuscleLoss) return;
            if (UnityEngine.Random.value >= ShardChance) return;
            if (Plugin.DebugLog)
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] ordinary stalactite hit: limb=" + limb.body.name + " musleLoss=" + musleLoss + " beforeMuscle=" + _beforeMuscle + " afterMuscle=" + limb.muscleHealth);
            ShrapnelNetwork.Gain(limb, ShardSource.Stalactite);
        }
    }

    /// <summary>Called every frame from ShrapnelNetwork.Tick; restores limbs parked by a prefix whose postfix did not run (e.g. an exception path).</summary>
    internal static class ShardPatchRecover
    {
        internal static void RecoverPending()
        {
            GroundGlassPatch.RecoverPending();
            CustomItemBehaviourUpdatePatch.RecoverPending();
            TurretShootPatch.RecoverPending();
            SyringeMinigamePatch.RecoverPending();
            WorldGenerationCreateExplosionPatch.RecoverPending();
            TrapClaimBulletPatch.RecoverPending();
            TrapClaimBoomPatch.RecoverPending();
            TrapClaimGlassPatch.RecoverPending();
            SyringeBrokePatch.RecoverPending();
        }
    }
}
