using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Self-contained corpse penalty immunity for characters whose CharacterModifierProfile sets
    /// CorpsePenaltyImmunity. Instead of borrowing the vanilla Dune branch by mutating Body.charType,
    /// the guard snapshots only the penalised fields (happiness / sicknessAmount / eyeScareTime) for
    /// matching bodies, lets the original method run unchanged (so sound, drops, comments, desensitisation
    /// and look-at behaviour still happen), and rolls the penalised fields back afterwards and in a finalizer.
    /// Body.charType is never written. Non-matching characters are never snapshotted or restored.
    /// </summary>
    internal static class CharacterCorpseGuard
    {
        internal struct Entry
        {
            internal Body Body;
            internal float Happiness;
            internal float Sickness;
            internal float EyeScare;
        }

        [ThreadStatic] private static List<Entry> _vanillaDigBuffer;
        [ThreadStatic] private static List<Entry> _vanillaSightBuffer;
        [ThreadStatic] private static List<Entry> _slowBuffer;
        [ThreadStatic] private static List<Entry> _willRenderBuffer;
        [ThreadStatic] private static List<Entry> _destroyBuffer;
        [ThreadStatic] private static List<Body> _activeBodyBuffer;

        private static List<Entry> CaptureLocal(ref List<Entry> buffer)
        {
            if (buffer == null) buffer = new List<Entry>();
            buffer.Clear();
            try
            {
                var main = PlayerCamera.main;
                var body = main != null ? main.body : null;
                if (body != null && CharacterModifiers.HasCorpsePenaltyImmunity(body)) Add(buffer, body);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Corpse] local snapshot failed: " + ex.GetBaseException().Message);
            }
            return buffer;
        }

        private static List<Entry> CaptureAll(ref List<Entry> buffer)
        {
            if (buffer == null) buffer = new List<Entry>();
            buffer.Clear();
            try
            {
                if (_activeBodyBuffer == null) _activeBodyBuffer = new List<Body>();
                CharacterIdentity.CopyActiveBodies(_activeBodyBuffer);
                for (int i = 0; i < _activeBodyBuffer.Count; i++)
                {
                    var body = _activeBodyBuffer[i];
                    if (body != null && CharacterModifiers.HasCorpsePenaltyImmunity(body)) Add(buffer, body);
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Corpse] active-body snapshot failed: " + ex.GetBaseException().Message);
            }
            return buffer;
        }

        private static void Add(List<Entry> entries, Body body)
        {
            entries.Add(new Entry
            {
                Body = body,
                Happiness = body.happiness,
                Sickness = body.sicknessAmount,
                EyeScare = body.eyeScareTime
            });
        }

        private static void Restore(List<Entry> entries, bool happiness, bool sickness, bool eyeScare)
        {
            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var body = entry.Body;
                if (body == null) continue;
                if (happiness && body.happiness < entry.Happiness) body.happiness = entry.Happiness;
                if (sickness && body.sicknessAmount > entry.Sickness) body.sicknessAmount = entry.Sickness;
                if (eyeScare && body.eyeScareTime > entry.EyeScare) body.eyeScareTime = entry.EyeScare;
            }
            // A successful postfix consumes the snapshot. Finalizers only need it on failure.
            entries.Clear();
        }

        // ---- vanilla CorpseScript: acts on PlayerCamera.main.body only ----

        [HarmonyPatch(typeof(CorpseScript), "OnDestroy")]
        internal static class VanillaDigPatch
        {
            [HarmonyPrefix]
            private static void Prefix(out List<Entry> __state)
            {
                __state = CaptureLocal(ref _vanillaDigBuffer);
            }

            [HarmonyPostfix]
            private static void Postfix(List<Entry> __state)
            {
                // Vanilla digging: happiness -= 5 and eyeScareTime = 5 are inside the non-Dune branch.
                Restore(__state, happiness: true, sickness: false, eyeScare: true);
            }

            [HarmonyFinalizer]
            private static Exception Finalizer(List<Entry> __state, Exception __exception)
            {
                Restore(__state, happiness: true, sickness: false, eyeScare: true);
                return __exception;
            }
        }

        [HarmonyPatch(typeof(CorpseScript), "OnWillRenderObject")]
        internal static class VanillaSightPatch
        {
            [HarmonyPrefix]
            private static void Prefix(out List<Entry> __state)
            {
                __state = CaptureLocal(ref _vanillaSightBuffer);
            }

            [HarmonyPostfix]
            private static void Postfix(List<Entry> __state)
            {
                // Vanilla sight: mood loss, sickness gain and eye scare are all inside the non-Dune branch.
                Restore(__state, happiness: true, sickness: true, eyeScare: true);
            }

            [HarmonyFinalizer]
            private static Exception Finalizer(List<Entry> __state, Exception __exception)
            {
                Restore(__state, happiness: true, sickness: true, eyeScare: true);
                return __exception;
            }
        }

        // ---- optional Together CorpseScriptMultiplayerRewrite (installed by reflection) ----

        internal static class TogetherHooks
        {
            internal static void SlowPrefix(out List<Entry> __state)
            {
                __state = CaptureAll(ref _slowBuffer);
            }

            internal static void SlowPostfix(List<Entry> __state)
            {
                // Together SlowUpdate guards only mood loss and sickness gain with charType != 2;
                // desensitisation, corpsesSeen, talk and eyeScareTime = 4 still run in both branches.
                Restore(__state, happiness: true, sickness: true, eyeScare: false);
            }

            internal static Exception SlowFinalizer(List<Entry> __state, Exception __exception)
            {
                Restore(__state, happiness: true, sickness: true, eyeScare: false);
                return __exception;
            }

            internal static void WillPrefix(out List<Entry> __state)
            {
                __state = CaptureAll(ref _willRenderBuffer);
            }

            internal static void WillPostfix(List<Entry> __state)
            {
                // Together OnWillRenderObject only sets eyeScareTime = 0.5 inside the non-Dune branch.
                Restore(__state, happiness: false, sickness: false, eyeScare: true);
            }

            internal static Exception WillFinalizer(List<Entry> __state, Exception __exception)
            {
                Restore(__state, happiness: false, sickness: false, eyeScare: true);
                return __exception;
            }

            internal static void DestroyPrefix(out List<Entry> __state)
            {
                __state = CaptureAll(ref _destroyBuffer);
            }

            internal static void DestroyPostfix(List<Entry> __state)
            {
                // Together OnDestroy: mood loss and eye scare live in the non-Dune branch.
                Restore(__state, happiness: true, sickness: false, eyeScare: true);
            }

            internal static Exception DestroyFinalizer(List<Entry> __state, Exception __exception)
            {
                Restore(__state, happiness: true, sickness: false, eyeScare: true);
                return __exception;
            }
        }

        internal static void Install(Harmony harmony)
        {
            if (harmony == null) return;
            try
            {
                var type = AccessTools.TypeByName("Together.CorpseScriptMultiplayerRewrite");
                if (type == null)
                {
                    CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][Corpse] Together corpse rewrite not loaded; vanilla guard active, Together hooks skipped.");
                    return;
                }
                int installed = 0;
                installed += Patch(harmony, type, "SlowUpdate", nameof(TogetherHooks.SlowPrefix), nameof(TogetherHooks.SlowPostfix), nameof(TogetherHooks.SlowFinalizer));
                installed += Patch(harmony, type, "OnWillRenderObject", nameof(TogetherHooks.WillPrefix), nameof(TogetherHooks.WillPostfix), nameof(TogetherHooks.WillFinalizer));
                installed += Patch(harmony, type, "OnDestroy", nameof(TogetherHooks.DestroyPrefix), nameof(TogetherHooks.DestroyPostfix), nameof(TogetherHooks.DestroyFinalizer));
                if (installed > 0)
                    CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][Corpse] Together CorpseScriptMultiplayerRewrite snapshot hooks installed: " + installed + ".");
                else
                    CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Corpse] Together corpse rewrite found but no hook target matched; vanilla guard only.");
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Corpse] Together hook installation failed: " + ex.GetBaseException().Message);
            }
        }

        private static int Patch(Harmony harmony, Type type, string methodName, string prefix, string postfix, string finalizer)
        {
            var method = AccessTools.Method(type, methodName, Type.EmptyTypes);
            if (method == null) return 0;
            var hooks = typeof(TogetherHooks);
            harmony.Patch(method,
                prefix: new HarmonyMethod(AccessTools.Method(hooks, prefix)),
                postfix: new HarmonyMethod(AccessTools.Method(hooks, postfix)),
                finalizer: new HarmonyMethod(AccessTools.Method(hooks, finalizer)));
            return 1;
        }
    }
}
