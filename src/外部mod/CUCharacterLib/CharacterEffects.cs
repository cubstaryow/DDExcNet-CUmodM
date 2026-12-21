using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUCharacterLib
{
    public enum EffectStacking { Refresh, Stack, Independent, Replace }
    public enum ModifierOperation { Add, Multiply, Override, Minimum, Maximum }

    /// <summary>Attribute is a public float field name from CharacterModifierProfile. Duration zero lasts until removal.</summary>
    public sealed class CharacterEffect
    {
        public string Id;
        public string Attribute;
        public ModifierOperation Operation;
        public float Value;
        public float Duration;
        public int MaxStacks = 1;
        public EffectStacking Stacking;
        public bool Persistent = true;
        internal CharacterEffect Copy() => (CharacterEffect)MemberwiseClone();
    }

    /// <summary>Per-body effects. Only the authority advances timers and publishes changes to the owning client.</summary>
    public static class CharacterEffects
    {
        internal const string StateKey = "cucharacterlib.effects.v1";
        internal const string Timer = "$timer";
        private const int Limit = 128;
        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
        static CharacterEffects()
        {
            foreach (var field in typeof(CharacterModifierProfile).GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (field.FieldType == typeof(float)) Fields[field.Name] = field;
        }

        internal sealed class Set
        {
            internal readonly List<CharacterEffect> Entries = new List<CharacterEffect>();
            internal CharacterModifierProfile Cached, Source;
        }

        private static bool Valid(CharacterEffect e) => e != null && !string.IsNullOrWhiteSpace(e.Id) &&
            !string.IsNullOrEmpty(e.Attribute) && (Fields.ContainsKey(e.Attribute) || (e.Attribute == Timer && e.Duration > 0)) &&
            !float.IsNaN(e.Value) && !float.IsInfinity(e.Value) && e.Duration >= 0 && !float.IsInfinity(e.Duration) &&
            e.MaxStacks > 0 && e.MaxStacks <= Limit && (uint)e.Operation <= (uint)ModifierOperation.Maximum &&
            (uint)e.Stacking <= (uint)EffectStacking.Replace;

        public static bool Apply(Body body, CharacterEffect effect)
        {
            if (!Valid(effect) || !CharacterRuntime.IsAuthoritative() || !CharacterIdentity.TryGetActive(body, out var identity) ||
                string.IsNullOrEmpty(identity.CharacterId)) return false;
            var set = identity.Effects ??= new Set();
            var entries = set.Entries;
            int count = 0, first = -1;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Id != effect.Id) continue;
                if (first < 0) first = i;
                count++;
            }
            if (count > 0 && effect.Stacking == EffectStacking.Replace) entries.RemoveAll(e => e.Id == effect.Id);
            else if (count > 0 && effect.Stacking == EffectStacking.Refresh)
            {
                entries[first].Duration = effect.Duration;
                Publish(body);
                return true;
            }
            else if (effect.Stacking == EffectStacking.Stack)
            {
                if (count < effect.MaxStacks && entries.Count >= Limit) return false;
                foreach (var entry in entries) if (entry.Id == effect.Id) entry.Duration = effect.Duration;
                if (count >= effect.MaxStacks) { Publish(body); return true; }
            }
            else if (count >= effect.MaxStacks) return false;
            if (entries.Count >= Limit) return false;
            entries.Add(effect.Copy());
            Changed(body, identity);
            return true;
        }

        public static bool Remove(Body body, string id)
        {
            if (!CharacterRuntime.IsAuthoritative() || !CharacterIdentity.TryGetActive(body, out var identity) ||
                identity.Effects == null || identity.Effects.Entries.RemoveAll(e => e.Id == id) == 0) return false;
            Changed(body, identity);
            return true;
        }

        public static int Stacks(Body body, string id)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity) || identity.Effects == null) return 0;
            int count = 0;
            foreach (var e in identity.Effects.Entries) if (e.Id == id) count++;
            return count;
        }

        /// <summary>Longest remaining duration in simulation seconds. Permanent effects return infinity.</summary>
        public static float Remaining(Body body, string id)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity) || identity.Effects == null) return 0;
            float result = 0;
            foreach (var entry in identity.Effects.Entries)
                if (entry.Id == id) result = Mathf.Max(result, entry.Duration == 0 ? float.PositiveInfinity : entry.Duration);
            return result;
        }

        internal static void Advance(Body body, CharacterIdentity identity, float dt)
        {
            var set = identity.Effects;
            if (set == null || !(dt > 0) || float.IsInfinity(dt)) return;
            bool changed = false;
            for (int i = set.Entries.Count - 1; i >= 0; i--)
            {
                var entry = set.Entries[i];
                if (entry.Duration == 0 || (entry.Duration -= dt) > 0) continue;
                set.Entries.RemoveAt(i);
                changed = true;
            }
            if (changed) Changed(body, identity);
        }

        private static void Changed(Body body, CharacterIdentity identity)
        {
            if (identity.Effects.Entries.Count == 0) identity.Effects = null;
            else identity.Effects.Cached = null;
            CharacterMood.Track(body);
            Publish(body);
        }

        private static void Publish(Body body)
        {
            if (!CharacterRuntime.IsMultiplayerActive) return;
            var data = Capture(body, false);
            if (data == null) CharacterStates.Remove(body, StateKey);
            else CharacterStates.Set(body, StateKey, data);
        }

        internal static CharacterModifierProfile Resolve(Set set, CharacterModifierProfile profile)
        {
            if (set == null) return profile;
            if (set.Cached != null && ReferenceEquals(set.Source, profile)) return set.Cached;
            set.Source = profile;
            var result = profile.Copy();
            // Fixed order across peers: additive, multiplicative, overrides, then lower and upper limits.
            for (int op = 0; op <= (int)ModifierOperation.Maximum; op++)
                foreach (var e in set.Entries)
                {
                    if ((int)e.Operation != op || e.Attribute == Timer) continue;
                    var field = Fields[e.Attribute];
                    float value = (float)field.GetValue(result);
                    switch (e.Operation)
                    {
                        case ModifierOperation.Add: value += e.Value; break;
                        case ModifierOperation.Multiply: value *= e.Value; break;
                        case ModifierOperation.Override: value = e.Value; break;
                        case ModifierOperation.Minimum: value = Mathf.Max(value, e.Value); break;
                        case ModifierOperation.Maximum: value = Mathf.Min(value, e.Value); break;
                    }
                    if (!float.IsNaN(value) && !float.IsInfinity(value)) field.SetValue(result, value);
                }
            return set.Cached = result;
        }

        internal static JArray Capture(Body body, bool save)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity) || identity.Effects == null) return null;
            var array = new JArray();
            foreach (var e in identity.Effects.Entries)
                if (!save || e.Persistent) array.Add(JObject.FromObject(e));
            return array.Count == 0 ? null : array;
        }

        internal static void Restore(Body body, JToken data)
        {
            if (!CharacterIdentity.TryGetActive(body, out var identity)) return;
            identity.Effects = null;
            if (!(data is JArray array)) return;
            foreach (var token in array)
            {
                if (!(token is JObject)) continue;
                try
                {
                    var e = token.ToObject<CharacterEffect>();
                    if (!Valid(e)) continue;
                    var set = identity.Effects ??= new Set();
                    set.Entries.Add(e);
                    if (set.Entries.Count >= Limit) break;
                }
                catch (Newtonsoft.Json.JsonException) { }
            }
            CharacterMood.Track(body);
        }
    }
}
