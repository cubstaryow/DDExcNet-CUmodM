using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Together 5.5.9 re-implements several damage paths and writes Limb.shrapnel directly
    /// (Stolen_ShootApplyDamageLimb for turret / gunmine claims and PvP gun hits, ApplyBoomLimb for
    /// explosion claims, ApplyGlassLimb for the host's glass claim). Those writes bypass this mod's
    /// profile layer. On the host (the only peer that owns the authoritative limb state) the limb is
    /// parked before the original method and its fixed write is replaced with a profile roll.
    /// Clients keep Together's local prediction; the host's result arrives through BroadcastState.
    /// </summary>
    internal static class TogetherShrapnelPatches
    {
        internal static bool BulletInstalled { get; private set; }
        internal static bool BoomInstalled { get; private set; }
        internal static bool GlassInstalled { get; private set; }
        internal static bool BrokeInstalled { get; private set; }
        internal static bool SessionInitInstalled { get; private set; }

        internal static bool Installed => BulletInstalled || BoomInstalled || GlassInstalled || BrokeInstalled || SessionInitInstalled;

        internal static void Install(Harmony harmony)
        {
            if (harmony == null) return;
            if (!ShrapnelNetwork.Available) return; // Together is not installed: keep running as a singleplayer mod.

            Type trapClaim = FindTrapClaim();
            if (trapClaim == null)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] Together TrapClaim type not found; host-side shrapnel bridge disabled.");
            }
            else
            {
                BoomInstalled = Patch(harmony, trapClaim, "ApplyBoomLimb", new[] { typeof(Limb), typeof(ExplosionParams), typeof(bool) },
                    typeof(TrapClaimBoomPatch), nameof(TrapClaimBoomPatch.Prefix), nameof(TrapClaimBoomPatch.Postfix));
                GlassInstalled = Patch(harmony, trapClaim, "ApplyGlassLimb", new[] { typeof(Limb) },
                    typeof(TrapClaimGlassPatch), nameof(TrapClaimGlassPatch.Prefix), nameof(TrapClaimGlassPatch.Postfix));
            }

            Type shootType = FindNamedType("Together", "TurretScript_Shoot_MultiplayerPatch");
            MethodInfo shoot = shootType != null ? AccessTools.Method(shootType, "Stolen_ShootApplyDamageLimb") : null;
            if (shoot != null)
            {
                harmony.Patch(shoot,
                    prefix: new HarmonyMethod(typeof(TrapClaimBulletPatch), nameof(TrapClaimBulletPatch.Prefix)),
                    postfix: new HarmonyMethod(typeof(TrapClaimBulletPatch), nameof(TrapClaimBulletPatch.Postfix)));
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] patched: Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb");
                BulletInstalled = true;
            }
            else
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] Together Stolen_ShootApplyDamageLimb not found.");
            }

            Type endType = FindNamedType("Together", "MinigameBase_EndMinigame_MultiplayerPatch");
            MethodInfo brokeNeedle = endType != null ? AccessTools.Method(endType, "Server_SyringMinigame_BrokeNeedle") : null;
            if (brokeNeedle != null)
            {
                harmony.Patch(brokeNeedle,
                    prefix: new HarmonyMethod(typeof(SyringeBrokePatch), nameof(SyringeBrokePatch.Prefix)),
                    postfix: new HarmonyMethod(typeof(SyringeBrokePatch), nameof(SyringeBrokePatch.Postfix)));
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] patched: Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle");
                BrokeInstalled = true;
            }
            else
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] Together Server_SyringMinigame_BrokeNeedle not found.");
            }

            // ShrapnelMinigameSession.Init: host-side extension of the 5 vanilla shard locations.
            Type sessionType = FindShrapnelSessionType();
            MethodInfo init = sessionType != null ? AccessTools.Method(sessionType, "Init") : null;
            if (init != null)
            {
                harmony.Patch(init, prefix: new HarmonyMethod(typeof(ShrapnelSessionInitPatch), nameof(ShrapnelSessionInitPatch.Prefix)));
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] patched: Together.MinigameMPManager+ShrapnelMinigameSession.Init");
                SessionInitInstalled = true;
            }
            else
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] Together ShrapnelMinigameSession.Init not found.");
            }
        }

        private static Type FindShrapnelSessionType()
        {
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Type[] types;
                    try { types = assemblies[i].GetTypes(); } catch { continue; }
                    for (int j = 0; j < types.Length; j++)
                    {
                        Type type = types[j];
                        if (type.Name == "ShrapnelMinigameSession" && type.DeclaringType != null && type.DeclaringType.Name == "MinigameMPManager")
                            return type;
                    }
                }
            }
            catch { }
            return null;
        }

        internal static Type FindTrapClaim()
        {
            return FindNamedType("Together", "TrapClaim");
        }

        private static Type FindNamedType(string ns, string name)
        {
            Type type = AccessTools.TypeByName(ns + "." + name);
            if (type != null) return type;
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Type[] types;
                    try { types = assemblies[i].GetTypes(); } catch { continue; }
                    for (int j = 0; j < types.Length; j++)
                        if (types[j].Name == name && types[j].Namespace == ns) return types[j];
                }
            }
            catch { }
            return null;
        }

        private static bool Patch(Harmony harmony, Type type, string name, Type[] args, Type patchType, string prefix, string postfix)
        {
            MethodInfo method = AccessTools.Method(type, name, args);
            if (method == null)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] Together." + type.Name + "." + name + " not found.");
                return false;
            }
            harmony.Patch(method,
                prefix: new HarmonyMethod(patchType, prefix),
                postfix: new HarmonyMethod(patchType, postfix));
            Plugin.LogInfo("[Embedded Shrapnel Overhaul] patched: Together." + type.Name + "." + name);
            return true;
        }
    }

    /// <summary>Host-side bridge for Together's Stolen_ShootApplyDamageLimb (turret / gunmine / PvP gun damage).</summary>
    internal static class TrapClaimBulletPatch
    {
        private static Limb _limb;
        private static int _prev;
        private static bool _active;

        internal static void Prefix(Limb limb, bool use_pvp_damage_model)
        {
            _active = false;
            _limb = null;
            if (!TogetherBridge.IsHostOnline() || limb == null) return;
            _limb = limb;
            _prev = limb.shrapnel;
            _active = true;
            limb.shrapnel = -1;
        }

        internal static void Postfix(Limb limb, bool use_pvp_damage_model)
        {
            if (!_active) return;
            _active = false;
            _limb = null;
            if (limb == null) return;
            int now = limb.shrapnel;
            limb.shrapnel = _prev;
            if (now <= 0) return; // -1: Together did not write; 0: its roll gave no shrapnel
            // Together's PvP branch is Math.Max(shrapnel, Random.Range(0, N)): it never lowers the value
            // and adds nothing when the roll does not beat the current count. Respect that.
            if (use_pvp_damage_model && now <= _prev) return;
            ShardSource source = now <= 2 ? ShardSource.SmallBullet : ShardSource.Bullet;
            if (Plugin.DebugLog)
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] together bullet: prev=" + _prev + " rolled=" + now + " source=" + source);
            ShrapnelNetwork.Gain(limb, source);
        }

        internal static void RecoverPending()
        {
            if (_active && _limb != null) _limb.shrapnel = _prev;
            _active = false;
            _limb = null;
        }
    }

    /// <summary>Host-side bridge for Together's ApplyBoomLimb (explosion claims and host-local explosions).</summary>
    internal static class TrapClaimBoomPatch
    {
        private static Limb _limb;
        private static int _prev;
        private static bool _active;

        internal static void Prefix(Limb limb, ExplosionParams param, bool local)
        {
            _active = false;
            _limb = null;
            if (!TogetherBridge.IsHostOnline() || limb == null) return;
            _limb = limb;
            _prev = limb.shrapnel;
            _active = true;
            limb.shrapnel = -1;
        }

        internal static void Postfix(Limb limb, ExplosionParams param, bool local)
        {
            if (!_active) return;
            _active = false;
            _limb = null;
            if (limb == null) return;
            int now = limb.shrapnel;
            limb.shrapnel = _prev;
            if (now <= 0) return;
            ShardSource source = WorldGenerationCreateExplosionPatch.SourceFor(param);
            if (Plugin.DebugLog)
                Plugin.LogInfo("[Embedded Shrapnel Overhaul] together boom: prev=" + _prev + " rolled=" + now + " source=" + source);
            ShrapnelNetwork.Gain(limb, source);
        }

        internal static void RecoverPending()
        {
            if (_active && _limb != null) _limb.shrapnel = _prev;
            _active = false;
            _limb = null;
        }
    }

    /// <summary>
    /// Host-side bridge for Together's ApplyGlassLimb.
    /// Together's glass claim (AcceptGlass) runs on the host as soon as the unreliable claim arrives
    /// and only applies damage while the limb has no shrapnel yet. That write is suppressed here for
    /// remote limbs: the ordered request handler (HandleGroundGlass) then runs ApplyGlassLimb exactly
    /// once through AllowApplyOnce, so damage lands once no matter which message arrives first.
    /// For a host-local body (listen server) the vanilla damage path stays untouched and only the
    /// fixed shrapnel = 5 write is parked and restored; GroundGlassPatch.Postfix rolls the profile.
    /// </summary>
    internal static class TrapClaimGlassPatch
    {
        private static Limb _limb;
        private static int _prev;
        private static bool _active;
        private static bool _allowApply;
        private static MethodInfo _applyGlass;

        private static bool IsLocalBody(Body body)
        {
            return body != null && PlayerCamera.main != null && PlayerCamera.main.body == body;
        }

        internal static bool Prefix(Limb limb)
        {
            _active = false;
            _limb = null;
            if (!TogetherBridge.IsHostOnline() || limb == null) return true;
            if (!_allowApply && !IsLocalBody(limb.body))
            {
                // Together's AcceptGlass claim for a remote limb: leave the damage to HandleGroundGlass.
                return false;
            }
            _limb = limb;
            _prev = limb.shrapnel;
            _active = true;
            limb.shrapnel = -1;
            return true;
        }

        internal static void Postfix(Limb limb)
        {
            if (!_active) return;
            _active = false;
            _limb = null;
            if (limb == null) return;
            int now = limb.shrapnel;
            limb.shrapnel = _prev;
        }

        internal static void AllowApplyOnce(Limb limb)
        {
            if (limb == null) return;
            bool previous = _allowApply;
            _allowApply = true;
            try
            {
                ApplyGlassLimb(limb);
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[Embedded Shrapnel Overhaul] ApplyGlassLimb call failed: " + ex.Message);
            }
            finally
            {
                _allowApply = previous;
            }
        }

        private static void ApplyGlassLimb(Limb limb)
        {
            if (_applyGlass == null)
            {
                Type trapClaim = TogetherShrapnelPatches.FindTrapClaim();
                if (trapClaim != null) _applyGlass = AccessTools.Method(trapClaim, "ApplyGlassLimb", new[] { typeof(Limb) });
            }
            if (_applyGlass != null) _applyGlass.Invoke(null, new object[] { limb });
        }

        internal static void RecoverPending()
        {
            if (_active && _limb != null) _limb.shrapnel = _prev;
            _active = false;
            _limb = null;
        }
    }

    /// <summary>
    /// Together 5.5.9's MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle
    /// re-applies the needle-break shrapnel on the host with shrapnel = Max(shrapnel, 1). The client's
    /// ordered Syringe request from this mod also adds the profile roll, so the host count became
    /// 1 (Together) + 1 (mod) = 2 metal. This bridge snapshots every limb before that receiver and puts
    /// back any shrapnel write it made; the mod request is the only source of the metal shard.
    /// Pain (+20) and the sound are left untouched.
    /// </summary>
    internal static class SyringeBrokePatch
    {
        private static readonly Dictionary<Limb, int> Prevs = new Dictionary<Limb, int>();

        internal static void Prefix()
        {
            Prevs.Clear();
            if (!TogetherBridge.IsHostOnline()) return;
            ShardPatchUtil.CollectLimbs();
            List<Limb> limbs = ShardPatchUtil.Limbs;
            for (int i = 0; i < limbs.Count; i++)
            {
                Limb limb = limbs[i];
                if (limb != null) Prevs[limb] = limb.shrapnel;
            }
        }

        internal static void Postfix()
        {
            if (Prevs.Count == 0) return;
            foreach (KeyValuePair<Limb, int> pair in Prevs)
            {
                Limb limb = pair.Key;
                if (limb == null) continue;
                int prev = pair.Value;
                if (limb.shrapnel == prev) continue;
                if (Plugin.DebugLog)
                    Plugin.LogInfo("[Embedded Shrapnel Overhaul] together broke-needle shrapnel write suppressed: " + prev + " -> " + limb.shrapnel);
                limb.shrapnel = prev;
            }
            Prevs.Clear();
        }

        internal static void RecoverPending()
        {
            if (Prevs.Count == 0) return;
            foreach (KeyValuePair<Limb, int> pair in Prevs)
            {
                if (pair.Key != null && pair.Key.shrapnel != pair.Value) pair.Key.shrapnel = pair.Value;
            }
            Prevs.Clear();
        }
    }
}
