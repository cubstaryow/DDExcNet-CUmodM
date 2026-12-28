using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Finds Together's host-side writers by reflection and wires HostBridges callbacks onto them.</summary>
    internal static class TogetherBinding
    {
        internal static bool BulletBridgeReady { get; private set; }
        internal static bool BoomBridgeReady { get; private set; }
        internal static bool GlassBridgeReady { get; private set; }
        internal static bool SyringeBridgeReady { get; private set; }
        internal static bool SessionBridgeReady { get; private set; }
        internal static bool SessionTickBridgeReady { get; private set; }

        private static Harmony _patchSet;
        private static float _nextAttempt;
        private static MethodInfo _applyGlass;
        private static bool _warnedClaim;
        private static bool _warnedBullet;
        private static bool _warnedSyringe;
        private static bool _warnedSession;
        private static bool _warnedSessionTick;
        private static bool _warnedGroup;

        internal static void Install(Harmony patchSet)
        {
            _patchSet = patchSet;
            TryWire();
        }

        internal static void Maintain()
        {
            if (_patchSet == null) return;
            if (BulletBridgeReady && BoomBridgeReady && GlassBridgeReady && SyringeBridgeReady && SessionBridgeReady && SessionTickBridgeReady) return;
            if (!ShardHub.TransportAvailable) return;
            float now = Time.unscaledTime;
            if (now < _nextAttempt) return;
            _nextAttempt = now + 5f;
            TryWire();
        }

        private static void TryWire()
        {
            if (_patchSet == null || !ShardHub.TransportAvailable) return;
            // Reflection lookups in HarmonyX can throw when Together is mid-load or partially loaded.
            // A failing group must never escape Maintain (it runs inside Plugin.Update) or abort the other groups.
            try { WireClaimGroup(); }
            catch (Exception error) { WarnOnce(ref _warnedGroup, "[ESO] Together claim bridges failed: " + error.Message); }
            try { WireGunGroup(); }
            catch (Exception error) { WarnOnce(ref _warnedGroup, "[ESO] Together gun bridges failed: " + error.Message); }
            try { WireNeedleGroup(); }
            catch (Exception error) { WarnOnce(ref _warnedGroup, "[ESO] Together needle bridges failed: " + error.Message); }
            try { WireSessionGroup(); }
            catch (Exception error) { WarnOnce(ref _warnedGroup, "[ESO] Together session bridge failed: " + error.Message); }
        }

        private static void WireClaimGroup()
        {
            if (!BoomBridgeReady || !GlassBridgeReady)
            {
                Type claim = FindType("Together", "TrapClaim");
                if (claim == null)
                {
                    WarnOnce(ref _warnedClaim, "[ESO] Together.TrapClaim not found; host blast/glass bridges off.");
                }
                else
                {
                    if (!BoomBridgeReady)
                    {
                        MethodInfo blast = AccessTools.Method(claim, "ApplyBoomLimb",
                            new[] { typeof(Limb), typeof(ExplosionParams), typeof(bool) });
                        if (blast != null && AddPair(blast, nameof(HostBridges.BoomBefore), nameof(HostBridges.BoomAfter), "Together.TrapClaim.ApplyBoomLimb"))
                            BoomBridgeReady = true;
                    }
                    if (!GlassBridgeReady)
                    {
                        MethodInfo glass = AccessTools.Method(claim, "ApplyGlassLimb", new[] { typeof(Limb) });
                        if (glass != null && AddPair(glass, nameof(HostBridges.GlassBefore), nameof(HostBridges.GlassAfter), "Together.TrapClaim.ApplyGlassLimb"))
                            GlassBridgeReady = true;
                    }
                }
            }
        }

        private static void WireGunGroup()
        {
            if (!BulletBridgeReady)
            {
                Type shoot = FindType("Together", "TurretScript_Shoot_MultiplayerPatch");
                MethodInfo hit = shoot != null ? AccessTools.Method(shoot, "Stolen_ShootApplyDamageLimb") : null;
                if (hit != null && AddPair(hit, nameof(HostBridges.BulletBefore), nameof(HostBridges.BulletAfter), "Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb"))
                    BulletBridgeReady = true;
                else if (hit == null)
                    WarnOnce(ref _warnedBullet, "[ESO] Together.Stolen_ShootApplyDamageLimb not found.");
            }
        }

        private static void WireNeedleGroup()
        {
            if (!SyringeBridgeReady)
            {
                Type endPatch = FindType("Together", "MinigameBase_EndMinigame_MultiplayerPatch");
                MethodInfo broke = endPatch != null ? AccessTools.Method(endPatch, "Server_SyringMinigame_BrokeNeedle") : null;
                if (broke != null && AddPair(broke, nameof(HostBridges.SyringeBefore), nameof(HostBridges.SyringeAfter), "Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle"))
                    SyringeBridgeReady = true;
                else if (broke == null)
                    WarnOnce(ref _warnedSyringe, "[ESO] Together.Server_SyringMinigame_BrokeNeedle not found.");
            }
        }

        private static void WireSessionGroup()
        {
            Type session = FindNestedSession();
            if (!SessionBridgeReady)
            {
                MethodInfo init = session != null ? AccessTools.Method(session, "Init") : null;
                if (init != null)
                {
                    try
                    {
                        _patchSet.Patch(init, prefix: new HarmonyMethod(typeof(HostBridges), nameof(HostBridges.SessionInitBefore)));
                        SessionBridgeReady = true;
                        ShardOverhaulPlugin.LogInfo("[ESO] hooked: Together.MinigameMPManager+ShrapnelMinigameSession.Init");
                    }
                    catch (Exception error)
                    {
                        ShardOverhaulPlugin.LogWarn("[ESO] session Init hook failed: " + error.Message);
                    }
                }
                else
                {
                    WarnOnce(ref _warnedSession, "[ESO] Together.ShrapnelMinigameSession.Init not found.");
                }
            }
            if (!SessionTickBridgeReady)
            {
                MethodInfo tick = session != null ? AccessTools.Method(session, "FixedUpdate") : null;
                if (tick != null)
                {
                    try
                    {
                        _patchSet.Patch(tick, postfix: new HarmonyMethod(typeof(HostBridges), nameof(HostBridges.SessionFixedAfter)));
                        SessionTickBridgeReady = true;
                        ShardOverhaulPlugin.LogInfo("[ESO] hooked: Together.MinigameMPManager+ShrapnelMinigameSession.FixedUpdate");
                    }
                    catch (Exception error)
                    {
                        ShardOverhaulPlugin.LogWarn("[ESO] session FixedUpdate hook failed: " + error.Message);
                    }
                }
                else
                {
                    WarnOnce(ref _warnedSessionTick, "[ESO] Together.ShrapnelMinigameSession.FixedUpdate not found.");
                }
            }
        }

        private static bool AddPair(MethodInfo target, string beforeName, string afterName, string label)
        {
            if (target == null || _patchSet == null) return false;
            try
            {
                _patchSet.Patch(target,
                    prefix: new HarmonyMethod(typeof(HostBridges), beforeName),
                    postfix: new HarmonyMethod(typeof(HostBridges), afterName));
                ShardOverhaulPlugin.LogInfo("[ESO] hooked: " + label);
                return true;
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] hook failed for " + label + ": " + error.Message);
                return false;
            }
        }

        private static void WarnOnce(ref bool seen, string message)
        {
            if (seen) return;
            seen = true;
            ShardOverhaulPlugin.LogWarn(message);
        }

        internal static void ApplyGlassOnce(Limb limb)
        {
            HostBridges.ApplyGlassOnce(limb);
        }

        internal static void InvokeApplyGlass(Limb limb)
        {
            if (_applyGlass == null)
            {
                Type claim = FindType("Together", "TrapClaim");
                if (claim != null) _applyGlass = AccessTools.Method(claim, "ApplyGlassLimb", new[] { typeof(Limb) });
            }
            if (_applyGlass != null) _applyGlass.Invoke(null, new object[] { limb });
        }

        internal static void RecoverBridges()
        {
            HostBridges.Recover();
        }

        private static Type FindNestedSession()
        {
            try
            {
                Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    Type[] types;
                    try { types = loaded[i].GetTypes(); } catch { continue; }
                    for (int j = 0; j < types.Length; j++)
                    {
                        Type type = types[j];
                        if (type.Name == "ShrapnelMinigameSession" && type.DeclaringType != null
                            && type.DeclaringType.Name == "MinigameMPManager")
                            return type;
                    }
                }
            }
            catch { }
            return null;
        }

        private static Type FindType(string ns, string name)
        {
            Type direct = AccessTools.TypeByName(ns + "." + name);
            if (direct != null) return direct;
            try
            {
                Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    Type[] types;
                    try { types = loaded[i].GetTypes(); } catch { continue; }
                    for (int j = 0; j < types.Length; j++)
                    {
                        if (types[j].Name == name && types[j].Namespace == ns) return types[j];
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
