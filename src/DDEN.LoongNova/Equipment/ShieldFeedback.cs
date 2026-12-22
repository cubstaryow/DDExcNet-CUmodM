using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ShieldFeedback
    {
        internal sealed class Scope
        {
            internal Vector2? Source;
            internal Component Component;
            internal Dictionary<Body, int> Protected;
            internal HashSet<Body> FreeGuards;
            internal List<PendingTalk> Talks;
            internal Body ClaimVictim;
            internal bool Relayed, DamageAttempted;
        }
        internal sealed class PendingTalk
        {
            internal Talker Talker;
            internal Body Body;
            internal MethodBase Method;
            internal object[] Arguments;
        }
        [ThreadStatic] private static Scope _scope;
        private static Vector2? _source => _scope?.Source;
        internal static Vector2? SourcePosition => _source;
        internal static Component SourceComponent => _scope?.Component;
        internal static void Attempt(Body body) { if (_scope != null && body == _scope.ClaimVictim) _scope.DamageAttempted = true; }
        internal static void FreeGuard(Body body)
        {
            Attempt(body);
            if (_scope == null) return;
            if (_scope.FreeGuards == null) _scope.FreeGuards = new HashSet<Body>();
            _scope.FreeGuards.Add(body);
        }
        internal static bool FeedbackProtected(Body body) => Receipt(body, out _) || body && _scope?.FreeGuards != null && _scope.FreeGuards.Contains(body);
        internal static bool Receipt(Body body, out int tier)
        { tier = 0; return body && _scope?.Protected != null && _scope.Protected.TryGetValue(body, out tier); }
        internal static void Record(Body body, int tier)
        { if (_scope != null) { if (_scope.Protected == null) _scope.Protected = new Dictionary<Body, int>(); _scope.Protected[body] = tier; } }
        internal static void Install(Harmony harmony)
        {
            foreach (var method in typeof(Sound).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (method.Name == "Play" && method.GetParameters()[0].ParameterType == typeof(string))
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(ShieldFeedback), nameof(SoundBefore)));
            foreach (var method in typeof(Talker).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                if (method.Name == "Talk" || method.Name == "TalkDelayed")
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(ShieldFeedback), nameof(TalkBefore)));
            Attach(harmony, AccessTools.Method(typeof(TurretScript), "Shoot"), nameof(Shot));
            Attach(harmony, AccessTools.Method(typeof(WorldGeneration), "CreateExplosion"), nameof(Blast));
            var traps = Reflect.Type("Together.TrapClaim");
            if (traps != null)
            {
                foreach (var method in traps.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (method.Name.StartsWith("Accept", StringComparison.Ordinal) && method.GetParameters().Length > 1
                        && method.GetParameters()[0].ParameterType.Name == "knetid")
                        Attach(harmony, method, nameof(NetworkSource));
                var relay = AccessTools.Method(traps, "Relay");
                if (relay != null) harmony.Patch(relay, prefix: new HarmonyMethod(typeof(ShieldFeedback), nameof(Relayed)));
            }
        }
        internal static HarmonyMethod PrefixMethod(string prefix)
            => new HarmonyMethod(typeof(ShieldFeedback), prefix) { priority = Priority.First };
        internal static HarmonyMethod FinalizerMethod()
            => new HarmonyMethod(typeof(ShieldFeedback), nameof(Finish));
        internal static void Attach(Harmony harmony, MethodBase method, string prefix = null)
        {
            harmony.Patch(method,
                prefix: PrefixMethod(prefix ?? (method.IsStatic ? nameof(StaticSource) : nameof(InstanceSource))),
                finalizer: FinalizerMethod());
        }
        private static void Set(Vector2? value, out Scope state, Component component = null)
        {
            state = _scope;
            if (_scope == null) _scope = new Scope { Source = value, Component = component };
            else if (!_scope.Source.HasValue && value.HasValue) { _scope.Source = value; _scope.Component = component; }
        }
        private static void InstanceSource(object __instance, out Scope __state) => ComponentSource(__instance, out __state);
        private static void StaticSource(object __0, out Scope __state) => ComponentSource(__0, out __state);
        private static void NoSource(out Scope __state) => Set(null, out __state);
        private static void NetworkSource(object __0, object __1, out Scope __state)
        {
            var entity = Reflect.GetInstance(__0, "id") is ushort id ? PodSalvage.Building(id) : null;
            Set(entity ? (Vector2?)entity.transform.position : null, out __state, entity);
            _scope.ClaimVictim = Reflect.GetInstance(__1, "body") as Body;
        }
        private static void Relayed() { if (_scope?.ClaimVictim) _scope.Relayed = true; }
        private static void BodyBlast(ExplosionParams __1, out Scope __state) => Set(__1.position, out __state);
        private static void MeleeSource(Body __0, out Scope __state) => Set(__0 ? (Vector2?)__0.transform.position : null, out __state);
        private static void GunSource(object __0, out Scope __state)
            => Set(__0 is Component c ? (Vector2?)c.transform.position : null, out __state);
        private static void ComponentSource(object candidate, out Scope state)
        {
            var source = ShieldDamageGuard.Source(candidate);
            Set(source ? (Vector2?)source.transform.position : null, out state, source);
        }
        private static void Shot(FireInfo __0, out Scope __state) => Set(__0.pos, out __state);
        private static void Blast(ExplosionParams __0, out Scope __state) => Set(__0.position, out __state);
        private static void Finish(Scope __state)
        {
            var ended = _scope;
            // Some native MP claims validate and relay an impulse, but only clients execute its
            // body effect. Charge the host exactly once after that validated relay, not on receipt.
            if (!ReferenceEquals(ended, __state) && ended != null && ended.Relayed && !ended.DamageAttempted
                && ended.ClaimVictim && ended.Source.HasValue)
                BlastShield.Protects(ended.ClaimVictim, ended.Source.Value, true, true);
            _scope = __state;
            if (ReferenceEquals(ended, __state) || ended?.Talks == null) return;
            // Damage scripts can announce pain before writing health. Defer those lines until the
            // attack finishes; ordinary dialogue is replayed if no real interception occurred.
            foreach (var talk in ended.Talks)
                if (talk.Talker && (ended.Protected == null || !ended.Protected.ContainsKey(talk.Body))
                    && (ended.FreeGuards == null || !ended.FreeGuards.Contains(talk.Body)))
                    talk.Method.Invoke(talk.Talker, talk.Arguments);
        }
        private static bool TalkBefore(Talker __instance, MethodBase __originalMethod, object[] __args)
        {
            var body = __instance.GetComponentInParent<Body>();
            if (!_source.HasValue || !body || !BlastShield.Protects(body, _source.Value, true, false)) return true;
            if (_scope.Talks == null) _scope.Talks = new List<PendingTalk>();
            _scope.Talks.Add(new PendingTalk { Talker = __instance, Body = body, Method = __originalMethod, Arguments = __args });
            return false;
        }
        private static bool SoundBefore(string __0, ref AudioSource __result)
        {
            if (!_source.HasValue || !PlayerCamera.main || !BlastShield.Protects(PlayerCamera.main.body, _source.Value, false, false)) return true;
            // Keep attack/charge/impact sounds. Suppress victim-only tinnitus and sonic injury audio.
            if (__0 != "tinnitus" && __0 != "sonarouch" && __0 != "sonarmegaouchfixed" && __0 != "sonarouchblocked") return true;
            __result = null;
            return false;
        }
    }
}
