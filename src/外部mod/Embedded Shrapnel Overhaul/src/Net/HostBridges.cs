using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// Bodies patched onto Together's own host-side shrapnel writers. TogetherBinding finds those
    /// methods and attaches these callbacks; nothing here references a Together type directly.
    /// </summary>
    internal static class HostBridges
    {
        private static readonly SentinelSlot BulletSlot = new SentinelSlot();
        private static readonly SentinelSlot BoomSlot = new SentinelSlot();
        private static readonly SentinelSlot GlassSlot = new SentinelSlot();
        private static readonly LimbBaseline SyringeMarks = new LimbBaseline();
        private static readonly List<Limb> SyringeScan = new List<Limb>();

        private static bool _glassAllowed;
        private static PropertyInfo _sessionLimbProperty;
        private static FieldInfo _sessionLocationsField;

        private sealed class SessionSeat
        {
            internal object Session;
            internal Limb Limb;
            internal IList Places;
            internal List<int> KindAt;
            internal float LastSeen;
        }

        // Host's active extraction sessions: index -> material kind, so kinds can follow the exact
        // Together host session index (which is also the object index on every client) across pulls.
        private static readonly Dictionary<Limb, SessionSeat> Seats = new Dictionary<Limb, SessionSeat>();
        private static readonly Dictionary<object, SessionSeat> SeatsBySession = new Dictionary<object, SessionSeat>();
        internal static readonly List<Limb> ActiveLayoutLimbs = new List<Limb>();

        internal static bool HasActiveLayout(Limb limb)
        {
            return limb != null && Seats.ContainsKey(limb);
        }

        // ---- Together.TrapClaim.ApplyBoomLimb(Limb, ExplosionParams, bool) ----

        internal static void BoomBefore(Limb limb, ExplosionParams param, bool local)
        {
            BoomSlot.Restore();
            if (!ShardHub.ActiveHost || limb == null) return;
            BoomSlot.Park(limb);
        }

        internal static void BoomAfter(Limb limb, ExplosionParams param, bool local)
        {
            Limb target;
            int written;
            int before;
            if (!BoomSlot.Unpark(out target, out written, out before)) return;
            if (target == null || written <= 0) return;

            DamageCause cause = BlastHook.CauseOf(param);
            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] host blast bridge before=" + before + " written=" + written + " cause=" + cause);
            }
            ShardHub.Inject(target, cause);
        }

        // ---- Together.TrapClaim.ApplyGlassLimb(Limb) ----

        internal static bool GlassBefore(Limb limb)
        {
            GlassSlot.Restore();
            if (!ShardHub.ActiveHost || limb == null) return true;
            if (!_glassAllowed && !IsLocalBody(limb.body)) return false; // remote claim: ordered intent owns it
            GlassSlot.Park(limb);
            return true;
        }

        internal static void GlassAfter(Limb limb)
        {
            Limb target;
            int written;
            int before;
            GlassSlot.Unpark(out target, out written, out before);
        }

        private static bool IsLocalBody(Body body)
        {
            return body != null && PlayerCamera.main != null && PlayerCamera.main.body == body;
        }

        internal static void ApplyGlassOnce(Limb limb)
        {
            if (limb == null) return;
            bool previous = _glassAllowed;
            _glassAllowed = true;
            try
            {
                TogetherBinding.InvokeApplyGlass(limb);
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] ApplyGlassLimb call failed: " + error.Message);
            }
            finally
            {
                _glassAllowed = previous;
            }
        }

        // ---- Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb ----

        internal static void BulletBefore(Limb limb, bool use_pvp_damage_model)
        {
            BulletSlot.Restore();
            if (!ShardHub.ActiveHost || limb == null) return;
            BulletSlot.Park(limb);
        }

        internal static void BulletAfter(Limb limb, bool use_pvp_damage_model)
        {
            Limb target;
            int written;
            int before;
            if (!BulletSlot.Unpark(out target, out written, out before)) return;
            if (target == null || written <= 0) return;

            // PvP branch uses Math.Max(shrapnel, Random.Range(0,N)): it never lowers and only adds when the roll beats the current count.
            if (use_pvp_damage_model && written <= before) return;

            DamageCause cause = written <= 2 ? DamageCause.LightGunshot : DamageCause.Gunshot;
            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] host bullet bridge before=" + before + " written=" + written + " cause=" + cause);
            }
            ShardHub.Inject(target, cause);
        }

        // ---- Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle ----

        internal static void SyringeBefore()
        {
            SyringeMarks.Clear();
            if (!ShardHub.ActiveHost) return;
            LimbScan.Fill(SyringeScan);
            SyringeMarks.Capture(SyringeScan);
        }

        internal static void SyringeAfter()
        {
            if (SyringeMarks.IsEmpty) return;
            List<Limb> changed = SyringeMarks.RestoreChanged();
            if (changed.Count > 0 && ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] host broke-needle write undone on " + changed.Count + " limb(s)");
            }
        }

        // ---- Together.MinigameMPManager+ShrapnelMinigameSession.Init ----

        [HarmonyPriority(Priority.First)]
        internal static void SessionInitBefore(object __instance)
        {
            try
            {
                if (__instance == null) return;
                if (!ShardHub.InSession || !ShardHub.ActiveHost) return;

                Type type = __instance.GetType();
                if (_sessionLimbProperty == null) _sessionLimbProperty = type.GetProperty("limb");
                if (_sessionLocationsField == null) _sessionLocationsField = type.GetField("shrapnel_locations");

                Limb limb = _sessionLimbProperty != null ? _sessionLimbProperty.GetValue(__instance) as Limb : null;
                if (limb == null) return;
                IList places = _sessionLocationsField != null ? _sessionLocationsField.GetValue(__instance) as IList : null;
                if (places == null || places.Count == 0) return;

                int wanted = Math.Min(limb.shrapnel, LimbInventory.MaxShards);
                if (wanted <= 0) return;
                if (wanted > places.Count)
                {
                    int seedCount = places.Count;
                    while (places.Count < wanted)
                    {
                        Vector2 start = (Vector2)places[places.Count % seedCount];
                        places.Add(start + UnityEngine.Random.insideUnitCircle * 20f);
                    }
                }

                // Map the visible starting pieces (in the same order as the opening client's Minigame.Start)
                // to the session's object indices BEFORE Init hides/pushes the vanilla leading slots.
                // If wanted > 5 the list was just grown to wanted and all slots are visible from index 0;
                // otherwise the session keeps the 5 vanilla slots and only its tail [5-wanted, 5) is visible.
                var kindAt = new List<int>(places.Count);
                for (int i = 0; i < places.Count; i++) kindAt.Add(-1);
                List<MaterialKind> initial = LimbInventory.ReadKinds(limb, wanted);
                int firstIndex = places.Count == wanted ? 0 : Math.Max(0, places.Count - wanted);
                for (int j = 0; j < wanted && firstIndex + j < kindAt.Count; j++)
                    kindAt[firstIndex + j] = (int)initial[j];

                var seat = new SessionSeat
                {
                    Session = __instance,
                    Limb = limb,
                    Places = places,
                    KindAt = kindAt,
                    LastSeen = UnityEngine.Time.unscaledTime
                };
                Seats[limb] = seat;
                SeatsBySession[__instance] = seat;
                if (ShardOverhaulPlugin.VerboseLog)
                {
                    ShardOverhaulPlugin.LogInfo("[ESO] session layout ready slots=" + places.Count + " wanted=" + wanted + " first=" + firstIndex);
                }
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogWarn("[ESO] session Init bridge failed: " + error.Message);
            }
        }

        /// <summary>Postfix for Together's ShrapnelMinigameSession.FixedUpdate: just a heartbeat for the active session.</summary>
        internal static void SessionFixedAfter(object __instance)
        {
            if (__instance == null) return;
            SessionSeat seat;
            if (SeatsBySession.TryGetValue(__instance, out seat) && seat != null)
                seat.LastSeen = UnityEngine.Time.unscaledTime;
        }

        /// <summary>
        /// Host each tick: from the live Together session positions, derive which session indices are still
        /// live, update the host limb's material ledger in index order (so normal snapshots are in the right
        /// order), and publish an index -> kind layout for every client.
        /// </summary>
        internal static void RefreshLayouts(float now)
        {
            ActiveLayoutLimbs.Clear();
            if (Seats.Count == 0) return;
            var stale = new List<Limb>();
            foreach (var entry in Seats)
            {
                Limb limb = entry.Key;
                SessionSeat seat = entry.Value;
                if (limb == null || seat == null || now - seat.LastSeen > 1.0f)
                {
                    stale.Add(limb);
                    continue;
                }
                try
                {
                    IList places = seat.Places;
                    if (places == null) continue;
                    int total = Math.Min(seat.KindAt.Count, places.Count);
                    var layout = new byte[total];
                    var liveKinds = new List<MaterialKind>(total);
                    for (int i = 0; i < total; i++)
                    {
                        int raw = seat.KindAt[i];
                        Vector2 pos = (Vector2)places[i];
                        if (raw >= 0 && raw <= (int)MaterialKind.Stalactite)
                        {
                            if (pos.y < 34f)
                            {
                                layout[i] = (byte)raw;
                                liveKinds.Add((MaterialKind)raw);
                            }
                            else
                            {
                                // Pulled pieces stay visible above the line in vanilla/Together. Keep their
                                // kind (4..7) so a late opener can draw the right sprite for them too.
                                layout[i] = (byte)(raw + ExtractLayoutBook.PulledOffset);
                            }
                        }
                        else
                        {
                            layout[i] = ExtractLayoutBook.NoPiece;
                        }
                    }
                    ExtractLayoutBook.Set(limb, layout);
                    LimbInventory.ReplaceKinds(limb, liveKinds);
                    if (limb.shrapnel != liveKinds.Count) limb.shrapnel = liveKinds.Count;
                    ActiveLayoutLimbs.Add(limb);
                }
                catch (Exception error)
                {
                    ShardOverhaulPlugin.LogWarn("[ESO] session layout tick failed: " + error.Message);
                }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                Limb limb = stale[i];
                SessionSeat seat;
                if (Seats.TryGetValue(limb, out seat) && seat != null)
                {
                    if (seat.Session != null) SeatsBySession.Remove(seat.Session);
                    Seats.Remove(limb);
                    ExtractLayoutBook.Clear(limb);
                }
            }
        }

        internal static void Recover()
        {
            BulletSlot.Restore();
            BoomSlot.Restore();
            GlassSlot.Restore();
            SyringeMarks.RestoreAll();
        }
    }
}
