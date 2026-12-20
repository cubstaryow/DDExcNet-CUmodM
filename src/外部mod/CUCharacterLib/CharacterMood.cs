using System.Runtime.CompilerServices;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Generic happiness guard driven by CharacterModifierProfile.MoodFloor / NegativeMoodLossMultiplier /
    /// OrdinaryMoodGainMultiplier. The authority peer softens ordinary positive gains and negative losses
    /// once per late frame; every peer clamps the configured floor. Extensions explicitly whitelist intended
    /// positive changes with AllowGain (e.g. a food or kill reward) so those survive in full.
    /// Bodies are tracked only when their profile tunes mood; neutral characters pay no per-frame cost.
    /// </summary>
    public static class CharacterMood
    {
        private sealed class MoodState
        {
            internal float Baseline;
            internal float AllowedGain;
            internal bool HasBaseline;
        }

        private static readonly ConditionalWeakTable<Body, MoodState> States = new ConditionalWeakTable<Body, MoodState>();
        private static readonly System.Collections.Generic.List<Body> Tracked = new System.Collections.Generic.List<Body>();
        private static readonly System.Collections.Generic.HashSet<Body> TrackedSet = new System.Collections.Generic.HashSet<Body>();

        private static bool Tuned(CharacterModifierProfile profile)
        {
            if (profile == null) return false;
            if (profile.MoodFloor > -99.999f) return true;
            return !Mathf.Approximately(CharacterModifiers.SafeMoodMultiplier(profile.NegativeMoodLossMultiplier), 1f) ||
                   !Mathf.Approximately(CharacterModifiers.SafeMoodMultiplier(profile.OrdinaryMoodGainMultiplier), 1f);
        }

        /// <summary>Start tracking a body and capture its current happiness as the baseline if needed.</summary>
        public static void Track(Body body)
        {
            if (body == null || !Tuned(CharacterModifiers.Get(body))) return;
            if (TrackedSet.Add(body)) Tracked.Add(body);
            var state = State(body);
            if (state.HasBaseline) return;
            state.Baseline = body.happiness;
            state.AllowedGain = 0f;
            state.HasBaseline = true;
        }

        /// <summary>Whitelist an intentional positive mood change (full amount survives enforcement).</summary>
        public static void AllowGain(Body body, float delta)
        {
            if (body == null || !(delta > 0f) || float.IsInfinity(delta) || !CharacterRuntime.IsAuthoritative()) return;
            if (!States.TryGetValue(body, out var state))
            {
                // AllowGain is called after the reward has already been applied.
                Track(body);
                if (!States.TryGetValue(body, out state)) return;
                state.Baseline -= delta;
            }
            state.AllowedGain += delta;
        }

        internal static void Reset(Body body)
        {
            if (body == null) return;
            States.Remove(body);
            if (TrackedSet.Remove(body)) Tracked.Remove(body);
        }

        private static MoodState State(Body body) => States.GetValue(body, _ => new MoodState());

        internal static void Enforce()
        {
            if (Tracked.Count == 0) return;
            bool authority = CharacterRuntime.IsAuthoritative();
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                var body = Tracked[i];
                if (body == null)
                {
                    TrackedSet.Remove(body);
                    Tracked.RemoveAt(i);
                    continue;
                }
                var profile = CharacterModifiers.Get(body);
                if (!Tuned(profile))
                {
                    TrackedSet.Remove(body);
                    Tracked.RemoveAt(i);
                    States.Remove(body);
                    continue;
                }
                float floor = CharacterModifiers.SafeMoodFloor(profile.MoodFloor);
                var state = State(body);
                if (!authority || !state.HasBaseline)
                {
                    if (body.happiness < floor) body.happiness = floor;
                    // Keep a current baseline if this peer later takes authority.
                    state.Baseline = body.happiness;
                    state.AllowedGain = 0f;
                    state.HasBaseline = true;
                    continue;
                }
                // Exclude full rewards before scaling the remaining frame delta in either direction.
                // Never interpret vanilla's upper clamp as a loss to reimburse.
                float cap = state.Baseline + state.AllowedGain;
                if (body.happiness < cap)
                    cap = Mathf.Min(cap, Mathf.Max(body.happiness, body.charType == 2 ? 151.51515f : 100f));
                float excess = body.happiness - cap;
                if (excess > 0.0001f)
                {
                    body.happiness = cap + excess * CharacterModifiers.SafeMoodMultiplier(profile.OrdinaryMoodGainMultiplier);
                }
                else if (excess < -0.0001f)
                {
                    body.happiness = cap + excess * CharacterModifiers.SafeMoodMultiplier(profile.NegativeMoodLossMultiplier);
                }
                if (body.happiness < floor) body.happiness = floor;
                state.Baseline = body.happiness;
                state.AllowedGain = 0f;
            }
        }

    }
}
