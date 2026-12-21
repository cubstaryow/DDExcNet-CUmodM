using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Base class for a character ability instance attached to one Body. The library calls OnAttached/OnDetached,
    /// TickAuthority on the authority peer and TickLocal on the owning client only. Actual game effects belong to
    /// the character mod (usually a companion extension); persistent ability data can use CharacterStates.
    /// </summary>
    public abstract class CharacterAbility
    {
        public virtual void OnAttached(Body body) { }
        /// <summary>Called after a save or an owning client's full MP snapshot replaces CharacterStates.</summary>
        public virtual void OnStateRestored(Body body) { }
        public virtual void OnDetached(Body body) { }
        public virtual void TickAuthority(Body body, float deltaTime) { }
        public virtual void TickLocal(Body body, float deltaTime) { }
    }

    /// <summary>Registry/lifecycle for character abilities; only active instances are ticked, never a registry scan.</summary>
    public static class CharacterAbilities
    {
        private sealed class Entry
        {
            internal string Id;
            internal Func<CharacterAbility> Factory;
        }

        private sealed class Runtime
        {
            internal Body Body;
            internal CharacterLevels? Levels;
            internal void ResetLevels()
            {
                Levels = Body.skills == null ? (CharacterLevels?)null : new CharacterLevels(Body);
            }
            internal readonly List<KeyValuePair<string, CharacterBodyAbility>> BodyCallbacks =
                new List<KeyValuePair<string, CharacterBodyAbility>>();
            internal string CharacterId;
            internal readonly List<KeyValuePair<string, CharacterAbility>> Instances = new List<KeyValuePair<string, CharacterAbility>>();
        }

        private static readonly Dictionary<string, List<Entry>> Registrations = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConditionalWeakTable<Body, Runtime> ByBody = new ConditionalWeakTable<Body, Runtime>();
        private static readonly List<Runtime> Active = new List<Runtime>();
        private static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal);

        public static bool Register(string characterId, string abilityId, Func<CharacterAbility> factory)
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(abilityId) || factory == null) return false;
            characterId = characterId.Trim();
            abilityId = abilityId.Trim();
            if (!Registrations.TryGetValue(characterId, out var list))
                Registrations[characterId] = list = new List<Entry>();
            list.RemoveAll(e => string.Equals(e.Id, abilityId, StringComparison.OrdinalIgnoreCase));
            list.Add(new Entry { Id = abilityId, Factory = factory });
            return true;
        }

        /// <summary>Share one factory across characters. Each body still gets its own ability instance.</summary>
        public static int RegisterFor(IEnumerable<string> characterIds, string abilityId, Func<CharacterAbility> factory)
        {
            if (characterIds == null || factory == null || string.IsNullOrWhiteSpace(abilityId)) return 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in characterIds)
                if (!string.IsNullOrWhiteSpace(id) && seen.Add(id.Trim())) Register(id, abilityId, factory);
            return seen.Count;
        }

        internal static void NotifyRestored(Body body)
        {
            if (!ByBody.TryGetValue(body, out var runtime)) return;
            runtime.ResetLevels();
            for (int i = 0; i < runtime.Instances.Count; i++)
            {
                var pair = runtime.Instances[i];
                if (pair.Value is CharacterBodyAbility callback) callback.Elapsed = 0f;
                try { pair.Value.OnStateRestored(body); }
                catch (Exception ex) { LogOnce("restore-" + runtime.CharacterId + "-" + pair.Key,
                    "ability '" + pair.Key + "' OnStateRestored failed: " + ex.GetBaseException().Message); }
            }
        }

        public static IReadOnlyList<string> GetRegistered(string characterId)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(characterId)) return result;
            if (Registrations.TryGetValue(characterId.Trim(), out var list))
                foreach (var entry in list) result.Add(entry.Id);
            return result;
        }

        internal static void Attach(Body body, CharacterDefinition definition)
        {
            if (body == null || definition == null) return;
            Detach(body);
            if (!Registrations.TryGetValue(definition.Id ?? string.Empty, out var list) || list.Count == 0) return;
            var runtime = new Runtime { Body = body, CharacterId = definition.Id };
            foreach (var entry in list)
            {
                try
                {
                    var ability = entry.Factory();
                    if (ability == null) continue;
                    ability.OnAttached(body);
                    runtime.Instances.Add(new KeyValuePair<string, CharacterAbility>(entry.Id, ability));
                    if (ability is CharacterBodyAbility callback)
                        runtime.BodyCallbacks.Add(new KeyValuePair<string, CharacterBodyAbility>(entry.Id, callback));
                }
                catch (Exception ex) { LogOnce("attach-" + definition.Id + "-" + entry.Id, "ability '" + entry.Id + "' OnAttached failed: " + ex.GetBaseException().Message); }
            }
            if (runtime.Instances.Count == 0) return;
            ByBody.Remove(body);
            runtime.ResetLevels();
            ByBody.Add(body, runtime);
            Active.Add(runtime);
        }

        internal static void Detach(Body body)
        {
            if (body == null) return;
            if (!ByBody.TryGetValue(body, out var runtime)) return;
            ByBody.Remove(body);
            Active.Remove(runtime);
            for (int i = runtime.Instances.Count - 1; i >= 0; i--)
            {
                try { runtime.Instances[i].Value.OnDetached(body); }
                catch (Exception ex) { LogOnce("detach-" + runtime.CharacterId + "-" + runtime.Instances[i].Key, "ability '" + runtime.Instances[i].Key + "' OnDetached failed: " + ex.GetBaseException().Message); }
            }
            runtime.Instances.Clear();
            runtime.BodyCallbacks.Clear();
        }

        internal static void DispatchIntake(Body body, CharacterIntake intake)
        {
            if (!ByBody.TryGetValue(body, out var runtime)) return;
            for (int i = 0; i < runtime.BodyCallbacks.Count; i++)
            {
                var pair = runtime.BodyCallbacks[i];
                try { pair.Value.OnIntake(body, intake); }
                catch (Exception ex) { LogOnce("intake-" + runtime.CharacterId + "-" + pair.Key, ex.Message); }
            }
        }

        internal static void DispatchBody(Body body, CharacterUpdateContext context, bool before)
        {
            if (!ByBody.TryGetValue(body, out var runtime)) return;
            if (runtime.BodyCallbacks.Count == 0) return;
            var previous = runtime.Levels;
            bool changed = false;
            if (!before && context.IsAuthority && body.skills != null)
            {
                var levels = new CharacterLevels(body);
                changed = !previous.HasValue || !previous.Value.Matches(levels);
                if (changed) runtime.Levels = levels;
            }
            for (int i = 0; i < runtime.BodyCallbacks.Count; i++)
            {
                var pair = runtime.BodyCallbacks[i];
                var ability = pair.Value;
                try
                {
                    if (before) { ability.BeforeBodyUpdate(body, context); continue; }
                    if (changed)
                    {
                        try { ability.OnLevelsChanged(body, previous.GetValueOrDefault(), runtime.Levels.Value); }
                        catch (Exception ex) { LogOnce("levels-" + runtime.CharacterId + "-" + pair.Key, ex.Message); }
                        if (runtime.Instances.Count == 0) return;
                    }
                    ability.AfterBodyUpdate(body, context);
                    if (!context.IsAuthority || !(ability.IntervalSeconds > 0) || runtime.Instances.Count == 0) continue;
                    ability.Elapsed += context.DeltaTime;
                    if (ability.Elapsed < ability.IntervalSeconds) continue;
                    float elapsed = ability.Elapsed;
                    ability.Elapsed = 0;
                    ability.TickInterval(body, elapsed);
                }
                catch (Exception ex) { LogOnce("body-" + runtime.CharacterId + "-" + pair.Key,
                    "ability '" + pair.Key + "' body update failed: " + ex.GetBaseException().Message); }
            }
        }

        internal static void Tick()
        {
            if (Active.Count == 0) return;
            float dt = Time.deltaTime;
            bool authority = CharacterRuntime.IsAuthoritative();
            CharacterRuntime.TryGetLocalBody(out var localBody);
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var runtime = Active[i];
                var body = runtime.Body;
                if (body == null || !CharacterRuntime.Is(body, runtime.CharacterId))
                {
                    Detach(body);
                    if (i < Active.Count && ReferenceEquals(Active[i], runtime)) Active.RemoveAt(i);
                    continue;
                }
                bool local = body == localBody;
                if (!authority && !local) continue;
                for (int j = 0; j < runtime.Instances.Count; j++)
                {
                    var pair = runtime.Instances[j];
                    try
                    {
                        if (authority) pair.Value.TickAuthority(body, dt);
                        if (local && runtime.Instances.Count != 0) pair.Value.TickLocal(body, dt);
                    }
                    catch (Exception ex) { LogOnce("tick-" + runtime.CharacterId + "-" + pair.Key, "ability '" + pair.Key + "' Tick failed: " + ex.GetBaseException().Message); }
                }
            }
        }

        private static void LogOnce(string key, string message)
        {
            if (Logged.Add(key)) CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Abilities] " + message);
        }
    }
}
