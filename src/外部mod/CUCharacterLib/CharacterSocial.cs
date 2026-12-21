using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    public static class CharacterSocial
    {
        // Together sets Actor only while it executes a validated trader job. Never use the server camera.
        private static readonly PropertyInfo Actor = AccessTools.TypeByName("Together.TraderCommit")?
            .GetProperty("Actor", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        internal static Body HugActor()
        {
            if (!CharacterRuntime.IsAuthoritative() || CharacterBoundItems.Loading) return null;
            if (!CharacterRuntime.IsMultiplayerActive)
                return CharacterRuntime.TryGetLocalBody(out var local) ? local : null;
            try { return Actor?.GetValue(null) as Body; }
            catch { return null; }
        }

        /// <summary>Distance check for server-side auras. Includes vanilla players, excludes self and dead bodies.</summary>
        public static bool InRange(Body source, Body other, float radius)
        {
            if (source == null || other == null || other == source || !source.alive || !other.alive ||
                !(radius > 0) || float.IsInfinity(radius)) return false;
            Vector2 offset = source.transform.position - other.transform.position;
            return offset.sqrMagnitude <= radius * radius;
        }

        public static int VisitNearby(Body source, float radius, Action<Body> visit)
        {
            if (visit == null || !CharacterRuntime.IsAuthoritative() || !CharacterRuntime.TryGetId(source, out _) ||
                !CharacterRuntime.IsBodySyncReady(source)) return 0;
            int count = 0;
            foreach (var other in CharacterRuntime.GetPlayerBodies())
            {
                if (!InRange(source, other, radius)) continue;
                visit(other);
                count++;
            }
            return count;
        }
    }

    [HarmonyPatch(typeof(TraderScript), nameof(TraderScript.TryHug))]
    internal static class CharacterHug
    {
        internal struct Frame
        {
            internal Body Actor;
            internal float Mood, Reputation;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(TraderScript __instance, out Frame __state, bool __runOriginal)
        {
            __state = default;
            if (!__runOriginal) return;
            var body = CharacterSocial.HugActor();
            if (!CharacterRuntime.TryGetId(body, out _)) return;
            __state = new Frame { Actor = body, Mood = body.happiness, Reputation = __instance.reputation };
        }

        [HarmonyPriority(Priority.First)]
        private static void Postfix(TraderScript __instance, Frame __state, bool __runOriginal)
        {
            var body = __state.Actor;
            if (!__runOriginal || body == null || !body.alive) return;
            var p = CharacterModifiers.Get(body);
            Boost(ref body.happiness, __state.Mood, p.HugMoodMultiplier);
            Boost(ref __instance.reputation, __state.Reputation, p.HugReputationMultiplier);
        }

        private static void Boost(ref float value, float before, float factor)
        {
            if (value <= before || factor == 1) return;
            value = Mathf.Min(Mathf.Max(value, 100), before + (value - before) * CharacterModifiers.SafeFactor(factor, 0, 10));
        }
    }
}
