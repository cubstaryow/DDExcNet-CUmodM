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
using LiteNetLib;
using LiteNetLib.Utils;
using Together;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShrapnelVariants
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
            try
            {
                foreach (ScavPlayer plr in ScavPlayer.AllPlayers)
                {
                    Body body = plr != null ? plr.body : null;
                    if (body == null || body.limbs == null) continue;
                    for (int i = 0; i < body.limbs.Length; i++)
                    {
                        Limb limb = body.limbs[i];
                        if (limb != null && seen.Add(limb)) Limbs.Add(limb);
                    }
                }
            }
            catch { }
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
            catch { }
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
        [HarmonyPrefix]
        private static bool Prefix(GroundGlass __instance, Collision2D collision)
        {
            if (__instance == null || collision == null) return true;

            if (!collision.gameObject.TryGetComponent<Body>(out var component) ||
                !(__instance.transform.position.y < component.transform.position.y))
                return false;

            Item wearableBySlotID = component.GetWearableBySlotID("feet");
            if (wearableBySlotID != null)
            {
                wearableBySlotID.SetCondition(wearableBySlotID.condition -
                    0.1f * wearableBySlotID.Stats.wearableHitDurabilityLossMultiplier);
                Sound.Play("glassshard", __instance.transform.position);
                Sound.Play("glass", __instance.transform.position);
                UnityEngine.Object.Destroy(__instance.gameObject);
                return false;
            }

            Limb limb = ((UnityEngine.Random.value > 0.5f) ? component.limbs[11] : component.limbs[14]);
            while (limb.dismembered)
                limb = limb.connectedLimbs[0];
            if (limb.prostheticInfo.hasProsthetic)
            {
                limb.skinHealth -= 10f;
                Sound.Play("glass", __instance.transform.position);
                UnityEngine.Object.Destroy(__instance.gameObject);
                return false;
            }

            limb.skinHealth -= UnityEngine.Random.Range(25f, 40f);
            limb.muscleHealth -= 20f;
            limb.bleedAmount += UnityEngine.Random.Range(5f, 20f);
            limb.pain += 80f;
            ShrapnelNetwork.Gain(limb, ShardSource.GroundGlass);
            limb.body.adrenaline = 70f;
            limb.CreateTemporarySprite(Resources.Load<Sprite>("Special/footglass"), 0f, null, scaleLimb: false, 60f,
                (Limb x) => !x.hasShrapnel);
            WoundView.view.AddImageToLimb(limb, Resources.Load<Sprite>("Special/footglasshealthpanel"), flip: false,
                (Limb x) => !x.hasShrapnel || x.dismembered);
            Sound.Play("glassshard", __instance.transform.position);
            component.DoGoreSound();
            component.talker.Invoke("TalkGlass", 30f);
            UnityEngine.Object.Destroy(__instance.gameObject);
            return false;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // Lightbulb: the original CustomItemBehaviour.Update writes component2.shrapnel = 5 when the bulb
    // in head slot 2 survives 1500 ms. We keep the whole Update method, but while it runs on a lightbulb
    // we park the target limb's shrapnel at -1. If the Update ends with a different value the bulb burst:
    // restore the previous count and roll the Lightbulb profile through the authority layer.
    // ------------------------------------------------------------------------------------------------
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
    // old count and roll Bullet (4-5 metal). Unhit limbs are restored untouched.
    // ------------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(TurretScript), nameof(TurretScript.Shoot))]
    internal static class TurretShootPatch
    {
        private static readonly Dictionary<Limb, int> Prevs = new Dictionary<Limb, int>();

        [HarmonyPrefix]
        private static bool Prefix(FireInfo info)
        {
            Prevs.Clear();
            ShardPatchUtil.CollectLimbs();
            List<Limb> limbs = ShardPatchUtil.Limbs;
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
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
            List<Limb> limbs = new List<Limb>(Prevs.Keys);
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                int prev;
                if (!Prevs.TryGetValue(limb, out prev)) continue;
                if (limb == null) continue;
                int now = limb.shrapnel;
                limb.shrapnel = prev;
                if (now != -1)
                    ShrapnelNetwork.Gain(limb, ShardSource.Bullet);
            }
            Prevs.Clear();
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
        private static readonly Dictionary<Limb, int> Prevs = new Dictionary<Limb, int>();

        [HarmonyPrefix]
        private static bool Prefix(ExplosionParams param)
        {
            Prevs.Clear();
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
            ShardSource source = ResolveExplosionSource();
            List<Limb> limbs = new List<Limb>(Prevs.Keys);
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                int prev;
                if (!Prevs.TryGetValue(limb, out prev)) continue;
                if (limb == null) continue;
                int now = limb.shrapnel;
                if (now == prev) continue;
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

    /// <summary>Called every frame from ShrapnelNetwork.Tick; restores limbs parked by a prefix whose postfix did not run (e.g. an exception path).</summary>
    internal static class ShardPatchRecover
    {
        internal static void RecoverPending()
        {
            CustomItemBehaviourUpdatePatch.RecoverPending();
            TurretShootPatch.RecoverPending();
            SyringeMinigamePatch.RecoverPending();
            WorldGenerationCreateExplosionPatch.RecoverPending();
        }
    }
}
