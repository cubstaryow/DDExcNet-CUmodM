using System;
using System.Collections.Generic;
using CUCoreLib.Networking;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Public API v1 incremental body/identity queries plus internal runtime application.</summary>
    public static class CharacterRuntime
    {
        private static WoundView _lastWoundView;
        private static Body _lastWoundBody;
        private static CharacterDefinition _lastWoundDefinition;
        private static Body _lastWoundTarget;

        // ------------------------------------------------------------ public incremental API (v1)

        public static bool TryGetId(Body body, out string id)
        {
            return CharacterIdentity.TryGetActiveId(body, out id);
        }

        public static bool Is(Body body, string id)
        {
            return !string.IsNullOrEmpty(id) && CharacterIdentity.TryGetActiveId(body, out var current) &&
                   string.Equals(current, id, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Resolve the registered definition currently attached to a body.</summary>
        public static bool TryGetDefinition(Body body, out CharacterDefinition definition)
        {
            definition = null;
            return TryGetId(body, out var id) && CharacterRegistry.TryGet(id, out definition);
        }

        /// <summary>Logical custom slot of a body (CharacterDefinition.SlotId, defaulting to CharacterId).</summary>
        public static bool TryGetSlotId(Body body, out string slotId)
        {
            slotId = null;
            if (!TryGetDefinition(body, out var definition)) return false;
            slotId = string.IsNullOrWhiteSpace(definition.SlotId) ? definition.Id : definition.SlotId;
            return !string.IsNullOrWhiteSpace(slotId);
        }

        public static string GetSlotId(Body body)
        {
            return TryGetSlotId(body, out var slotId) ? slotId : string.Empty;
        }

        public static bool IsSlot(Body body, string slotId)
        {
            return TryGetSlotId(body, out var actual) && string.Equals(actual, slotId, StringComparison.OrdinalIgnoreCase);
        }

        public static List<Body> GetActiveBodies(string id)
        {
            return CharacterIdentity.SnapshotActiveBodies(id);
        }

        public static bool IsLocalBody(Body body)
        {
            return CharacterSaveProvider.IsLocalBody(body);
        }

        public static bool IsAuthoritative()
        {
            return !(MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning && MultiplayerBridge.IsClient);
        }

        /// <summary>True while a CCL/Together multiplayer session is running on this peer.</summary>
        public static bool IsMultiplayerActive
        {
            get { return MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning; }
        }

        /// <summary>Resolve a CCL client id to that player's current Body (host and client peers where CCL exposes it).</summary>
        public static bool TryGetBodyForClientId(uint clientId, out Body body)
        {
            return CharacterNetwork.TryResolveBody(clientId, out body);
        }

        /// <summary>Resolve a player's Body to its CCL client id when available.</summary>
        public static bool TryGetClientIdForBody(Body body, out uint clientId)
        {
            return CharacterNetwork.TryResolveClientId(body, out clientId);
        }

        /// <summary>Snapshot of currently known player bodies (local body plus CCL-enumerated players).</summary>
        public static List<Body> GetPlayerBodies()
        {
            return CharacterNetwork.SnapshotPlayerBodies();
        }

        /// <summary>Resolve this peer's local player body using the same rules as save/network gating.</summary>
        public static bool TryGetLocalBody(out Body body)
        {
            body = null;
            try
            {
                if (MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning)
                {
                    if (MultiplayerBridge.IsServer && !MultiplayerBridge.IsHost) return false;
                    return CharacterNetwork.TryResolveLocalBody(out body);
                }
                var main = PlayerCamera.main;
                body = main != null ? main.body : null;
                return body != null;
            }
            catch
            {
                body = null;
                return false;
            }
        }

        // ------------------------------------------------------------ runtime

        /// <summary>Called periodically by the plugin; re-applies the local character when Together replaces the body.</summary>
        internal static void RefreshLocalBody()
        {
            string id = CharacterSession.LocalId;
            if (string.IsNullOrEmpty(id)) return;
            // Use the CCL local-body resolver instead of PlayerCamera.main.body: during Together's
            // per-player load the camera body is temporarily swapped to a remote player's body.
            if (!TryGetLocalBody(out var body)) return;
            if (!CharacterRegistry.TryGet(id, out var definition)) return;

            if (CharacterIdentity.TryGetActive(body, out var saved) && saved.RestoredFromSave &&
                !string.Equals(saved.CharacterId, id, StringComparison.OrdinalIgnoreCase))
            {
                CharacterSession.LocalId = saved.CharacterId;
                return;
            }
            if (!CharacterIdentity.TryGetActiveId(body, out var activeId) || !string.Equals(activeId, id, StringComparison.OrdinalIgnoreCase))
            {
                bool fresh = Apply(definition, body, applyStats: !IsMultiplayerActive);
                if (fresh)
                {
                    CharacterLibPlugin.Log?.LogInfo(
                        "[CUCharacterLib] re-applied local character '" + id + "' after body change (charType=" + body.charType +
                        ", skills " + body.skills?.STR + "/" + body.skills?.RES + "/" + body.skills?.INT + ").");
                }
                RefreshWoundView(definition, body);
            }
            else
            {
                var view = WoundView.view;
                var target = view != null ? view.body : null;
                if (!ReferenceEquals(_lastWoundView, view) || !ReferenceEquals(_lastWoundBody, body) ||
                    !ReferenceEquals(_lastWoundDefinition, definition) || !ReferenceEquals(_lastWoundTarget, target))
                    RefreshWoundView(definition, body);
            }
        }

        internal static void RefreshWoundView(CharacterDefinition definition)
        {
            RefreshWoundView(definition, PlayerCamera.main != null ? PlayerCamera.main.body : null);
        }

        internal static void RefreshWoundView(CharacterDefinition definition, Body body)
        {
            if (definition == null) return;
            try
            {
                var view = WoundView.view;
                _lastWoundView = view;
                _lastWoundBody = body;
                _lastWoundDefinition = definition;
                _lastWoundTarget = view != null ? view.body : null;
                if (view == null || view.speciesText == null) return;
                // Only the local player's own panel may be relabelled. Other players' health panels (even for
                // another dragonkin body) keep the vanilla/Together name and species display.
                if (body == null || view.body == null || !ReferenceEquals(view.body, body)) return;
                string label = definition.ShortName != null ? definition.ShortName.Resolve() : string.Empty;
                if (string.IsNullOrEmpty(label) && definition.Name != null) label = definition.Name.Resolve();
                if (!string.IsNullOrEmpty(label))
                {
                    string upper = label.ToUpperInvariant();
                    if (view.speciesText.text != upper) view.speciesText.text = upper;
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] WoundView species label refresh failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Legacy-save rescue: older saves lack the character id but already contain the custom
        /// skill values. Only accept an exact, unique match of STR/RES/INT and gain multipliers.
        /// </summary>
        internal static CharacterDefinition FindUniqueByStats(Body body)
        {
            if (body == null || body.skills == null) return null;
            var skills = body.skills;
            CharacterDefinition found = null;
            foreach (var definition in CharacterRegistry.All)
            {
                if (definition == null || definition.IsNetworkPlaceholder || definition.Stats == null) continue;
                var stats = definition.Stats;
                if (skills.STR != stats.Strength || skills.RES != stats.Resilience || skills.INT != stats.Intelligence) continue;
                if (!Mathf.Approximately(skills.STRGainMult, stats.StrengthGain)) continue;
                if (!Mathf.Approximately(skills.RESGainMult, stats.ResilienceGain)) continue;
                if (!Mathf.Approximately(skills.INTGainMult, stats.IntelligenceGain)) continue;
                if (found != null) return null; // ambiguous
                found = definition;
            }
            return found;
        }

        internal static CharacterDefinition GetDefinition(Body body)
        {
            if (!CharacterIdentity.TryGetActiveId(body, out var id)) return null;
            return CharacterRegistry.TryGet(id, out var definition) ? definition : null;
        }

        internal static string GetIdentityId(Body body)
        {
            return CharacterIdentity.TryGetActiveId(body, out var id) ? id : null;
        }

        /// <summary>Apply a new character to a freshly spawned body.</summary>
        internal static bool Apply(CharacterDefinition definition, Body body, bool applyStats)
        {
            return ApplyCore(definition, body, applyStats, restored: false);
        }

        /// <summary>Apply identity/appearance after a save was loaded; keeps saved skill levels.</summary>
        internal static void ApplyRestored(CharacterDefinition definition, Body body, Newtonsoft.Json.Linq.JObject states = null, string instanceId = null)
        {
            ApplyCore(definition, body, applyStats: false, restored: true, states: states, instanceId: instanceId);
        }

        private static bool ApplyCore(CharacterDefinition definition, Body body, bool applyStats, bool restored, Newtonsoft.Json.Linq.JObject states = null, string instanceId = null)
        {
            if (definition == null || body == null) return false;
            if (!CharacterRegistry.TryGetTemplate(definition, out int template)) return false;
            var identity = body.GetComponent<CharacterIdentity>();
            string previousId = identity != null ? identity.CharacterId : null;
            bool fresh = identity == null || !string.Equals(previousId, definition.Id, StringComparison.Ordinal);
            if (fresh && identity != null && !string.IsNullOrEmpty(previousId))
            {
                // Switching directly from character A to B: tear down A's runtime, restore its
                // appearance and run its OnClear before applying B on the same component.
                ResetAttachment(body);
                RestoreAppearance(identity);
                CharacterRegistry.TryGet(previousId, out var previous);
                identity.CharacterId = null;
                identity.SlotId = null;
                identity.TemplateIndex = 0;
                identity.NotifyCharacterChanged();
                if (previous != null) InvokeClearHook(previous, body);
            }
            if (identity == null) identity = body.gameObject.AddComponent<CharacterIdentity>();
            CharacterSaveProvider.ForgetMissing(body);
            if (fresh || restored)
            {
                identity.RestoredFromSave = restored;
                identity.InstanceId = !string.IsNullOrWhiteSpace(instanceId) ? instanceId :
                    (IsAuthoritative() ? Guid.NewGuid().ToString("N") : null);
            }
            identity.CharacterId = definition.Id;
            identity.SlotId = string.IsNullOrWhiteSpace(definition.SlotId) ? definition.Id : definition.SlotId;
            identity.TemplateIndex = template;
            identity.NotifyCharacterChanged();

            if (restored)
            {
                CharacterBoundItems.BeginRestore(body);
                // Make the saved state visible to OnApply and OnAttached before they initialise defaults.
                CharacterStates.Clear(body);
                CharacterStates.RestoreFromSave(body, states);
                CharacterMood.Reset(body);
                CharacterMood.Track(body);
                CharacterLoadout.Cancel(body);
            }
            if (!fresh) ApplyGainMultipliers(definition, body);
            if (fresh)
            {
                if (applyStats) ApplyStats(definition, body, reset: true);
                else ApplyGainMultipliers(definition, body);
                ApplyAppearance(definition, body, identity);
                InvokeHook(definition, body);
                CharacterTalkerStyles.ApplyTo(body);
                CharacterAbilities.Attach(body, definition);
                if (applyStats) CharacterLoadout.QueueFor(body, definition);
                if (!restored) CharacterMood.Track(body);
            }
            if (fresh || restored) CharacterBoundItems.QueueEnsure(body);
            if (restored) CharacterAbilities.NotifyRestored(body);
            return fresh;
        }

        internal static void Clear(Body body)
        {
            if (body == null) return;
            var identity = body.GetComponent<CharacterIdentity>();
            string previousId = identity != null ? identity.CharacterId : null;
            if (identity == null || string.IsNullOrEmpty(previousId)) return; // already cleared / never applied
            CharacterDefinition definition = null;
            CharacterRegistry.TryGet(previousId, out definition);
            ResetAttachment(body);
            RestoreAppearance(identity);
            // Keep the component as a reusable, dormant marker instead of Destroy(): Unity defers
            // destruction to the end of frame, so a same-frame Clear + Apply would otherwise reuse
            // a component that is already scheduled to disappear.
            identity.RestoredFromSave = false;
            identity.InstanceId = null;
            identity.CharacterId = null;
            identity.SlotId = null;
            identity.TemplateIndex = 0;
            identity.NotifyCharacterChanged();
            if (definition != null) InvokeClearHook(definition, body);
        }

        private static void ResetAttachment(Body body)
        {
            CharacterAbilities.Detach(body);
            CharacterLoadout.Cancel(body);
            CharacterBoundItems.CancelPending(body);
            CharacterBoundItems.RemoveAll(body);
            CharacterStates.Clear(body);
            CharacterMood.Reset(body);
        }

        /// <summary>Restore every renderer color and sprite that the current identity changed.</summary>
        private static void RestoreAppearance(CharacterIdentity identity)
        {
            if (identity == null) return;
            foreach (var state in identity.OriginalColors.Values)
            {
                if (state != null && state.Renderer != null) state.Renderer.color = state.OriginalColor;
            }
            identity.OriginalColors.Clear();
            foreach (var state in identity.OriginalSprites.Values)
            {
                if (state != null && state.Renderer != null) state.Renderer.sprite = state.Original;
            }
            identity.OriginalSprites.Clear();
            foreach (var snapshot in identity.OriginalFaces.Values)
            {
                var face = snapshot != null ? snapshot.Face : null;
                if (face == null) continue;
                face.defaultHead = snapshot.DefaultHead;
                face.defaultHeadMouth = snapshot.DefaultHeadMouth;
                face.defaultHeadMouthHalf = snapshot.DefaultHeadMouthHalf;
                face.eyesGone = snapshot.EyesGone;
                face.eyesGoneHealed = snapshot.EyesGoneHealed;
                CopyInto(face.disfiguredHead, snapshot.DisfiguredHead);
                CopyInto(face.disfiguredHeadHeal, snapshot.DisfiguredHeadHeal);
                if (face.eyeList != null && snapshot.EyeFront != null && snapshot.EyeBack != null)
                {
                    int count = Mathf.Min(face.eyeList.Count, Mathf.Min(snapshot.EyeFront.Length, snapshot.EyeBack.Length));
                    for (int i = 0; i < count; i++)
                    {
                        var eye = face.eyeList[i];
                        eye.front = snapshot.EyeFront[i];
                        eye.back = snapshot.EyeBack[i];
                        face.eyeList[i] = eye;
                    }
                }
            }
            identity.OriginalFaces.Clear();
        }

        private static void CopyInto(Sprite[] target, Sprite[] source)
        {
            if (target == null || source == null) return;
            int count = Mathf.Min(target.Length, source.Length);
            for (int i = 0; i < count; i++) target[i] = source[i];
        }

        private static void InvokeClearHook(CharacterDefinition definition, Body body)
        {
            if (definition == null || definition.OnClear == null) return;
            try { definition.OnClear(body); }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] OnClear hook for '" + definition.Id + "' threw: " + ex);
            }
        }

        private static void ApplyStats(CharacterDefinition definition, Body body, bool reset)
        {
            var skills = body.skills;
            if (skills == null) return;
            ApplyGainMultipliers(definition, body);
            if (!reset) return;

            skills.STR = definition.Stats.Strength;
            skills.RES = definition.Stats.Resilience;
            skills.INT = definition.Stats.Intelligence;
            skills.UpdateExpBoundaries();
            skills.expSTR = skills.minSTR;
            skills.expRES = skills.minRES;
            skills.expINT = skills.minINT;
        }

        private static void ApplyGainMultipliers(CharacterDefinition definition, Body body)
        {
            var skills = body.skills;
            if (skills == null) return;
            skills.STRGainMult = definition.Stats.StrengthGain;
            skills.RESGainMult = definition.Stats.ResilienceGain;
            skills.INTGainMult = definition.Stats.IntelligenceGain;
        }

        private static void ApplyAppearance(CharacterDefinition definition, Body body, CharacterIdentity identity)
        {
            Color tint = definition.Tint;
            if (!(tint.r == 1f && tint.g == 1f && tint.b == 1f && tint.a == 1f))
            {
                foreach (var renderer in body.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (renderer == null || renderer.GetComponentInParent<Item>() != null) continue;
                    int key = renderer.GetInstanceID();
                    if (!identity.OriginalColors.ContainsKey(key))
                        identity.OriginalColors[key] = new CharacterIdentity.RendererColorState { Renderer = renderer, OriginalColor = renderer.color };
                    renderer.color = tint;
                }
            }
            ApplyBodySprites(definition, body, identity);
        }

        /// <summary>Apply optional per-character sprite replacement to limbs, tail and face (skips Item subtrees).</summary>
        internal static void ApplyBodySprites(CharacterDefinition definition, Body body, CharacterIdentity identity)
        {
            var resolver = definition != null ? definition.BodySpriteResolver : null;
            if (resolver == null || body == null || identity == null) return;
            try
            {
                foreach (var limb in body.GetComponentsInChildren<Limb>(true))
                {
                    if (limb == null || limb.GetComponentInParent<Item>() != null) continue;
                    var renderer = limb.GetComponent<SpriteRenderer>();
                    if (renderer == null) continue;
                    var replacement = ResolveSprite(resolver, renderer.sprite);
                    if (replacement != null && !ReferenceEquals(renderer.sprite, replacement))
                    {
                        RememberSprite(identity, renderer);
                        renderer.sprite = replacement;
                    }
                }
                foreach (var tail in body.GetComponentsInChildren<TailScript>(true))
                {
                    if (tail == null || tail.GetComponentInParent<Item>() != null) continue;
                    var renderer = tail.GetComponent<SpriteRenderer>();
                    if (renderer == null) continue;
                    var replacement = ResolveSprite(resolver, renderer.sprite);
                    if (replacement != null && !ReferenceEquals(renderer.sprite, replacement))
                    {
                        RememberSprite(identity, renderer);
                        renderer.sprite = replacement;
                    }
                }
                foreach (var face in body.GetComponentsInChildren<FacialExpression>(true))
                {
                    if (face == null || face.GetComponentInParent<Item>() != null) continue;
                    RememberFace(identity, face);
                    ReplaceFaceSprite(ref face.defaultHead, resolver);
                    ReplaceFaceSprite(ref face.defaultHeadMouth, resolver);
                    ReplaceFaceSprite(ref face.defaultHeadMouthHalf, resolver);
                    ReplaceFaceSprite(ref face.eyesGone, resolver);
                    ReplaceFaceSprite(ref face.eyesGoneHealed, resolver);
                    ReplaceFaceArray(face.disfiguredHead, resolver);
                    ReplaceFaceArray(face.disfiguredHeadHeal, resolver);
                    if (face.eyeList != null)
                    {
                        for (int i = 0; i < face.eyeList.Count; i++)
                        {
                            var eye = face.eyeList[i];
                            bool changed = false;
                            var front = ResolveSprite(resolver, eye.front);
                            if (front != null && !ReferenceEquals(front, eye.front)) { eye.front = front; changed = true; }
                            var back = ResolveSprite(resolver, eye.back);
                            if (back != null && !ReferenceEquals(back, eye.back)) { eye.back = back; changed = true; }
                            if (changed) face.eyeList[i] = eye;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] BodySpriteResolver failed for '" + definition.Id + "': " + ex);
            }
        }

        private static void RememberSprite(CharacterIdentity identity, SpriteRenderer renderer)
        {
            if (identity == null || renderer == null) return;
            int key = renderer.GetInstanceID();
            if (!identity.OriginalSprites.ContainsKey(key))
                identity.OriginalSprites[key] = new CharacterIdentity.RendererSpriteState { Renderer = renderer, Original = renderer.sprite };
        }

        private static void RememberFace(CharacterIdentity identity, FacialExpression face)
        {
            if (identity == null || face == null) return;
            int key = face.GetInstanceID();
            if (identity.OriginalFaces.ContainsKey(key)) return;
            var snapshot = new CharacterIdentity.FaceSpriteState
            {
                Face = face,
                DefaultHead = face.defaultHead,
                DefaultHeadMouth = face.defaultHeadMouth,
                DefaultHeadMouthHalf = face.defaultHeadMouthHalf,
                EyesGone = face.eyesGone,
                EyesGoneHealed = face.eyesGoneHealed,
                DisfiguredHead = CloneSprites(face.disfiguredHead),
                DisfiguredHeadHeal = CloneSprites(face.disfiguredHeadHeal)
            };
            if (face.eyeList != null)
            {
                snapshot.EyeFront = new Sprite[face.eyeList.Count];
                snapshot.EyeBack = new Sprite[face.eyeList.Count];
                for (int i = 0; i < face.eyeList.Count; i++)
                {
                    var eye = face.eyeList[i];
                    snapshot.EyeFront[i] = eye.front;
                    snapshot.EyeBack[i] = eye.back;
                }
            }
            identity.OriginalFaces[key] = snapshot;
        }

        private static Sprite[] CloneSprites(Sprite[] source)
        {
            if (source == null) return null;
            var copy = new Sprite[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }

        private static Sprite ResolveSprite(Func<string, Sprite> resolver, Sprite current)
        {
            if (resolver == null || current == null) return null;
            try { return resolver(current.name); }
            catch { return null; }
        }

        private static void ReplaceFaceSprite(ref Sprite field, Func<string, Sprite> resolver)
        {
            var replacement = ResolveSprite(resolver, field);
            if (replacement != null && !ReferenceEquals(field, replacement)) field = replacement;
        }

        private static void ReplaceFaceArray(Sprite[] fields, Func<string, Sprite> resolver)
        {
            if (fields == null) return;
            for (int i = 0; i < fields.Length; i++)
            {
                var replacement = ResolveSprite(resolver, fields[i]);
                if (replacement != null && !ReferenceEquals(fields[i], replacement)) fields[i] = replacement;
            }
        }

        private static void InvokeHook(CharacterDefinition definition, Body body)
        {
            if (definition.OnApply == null) return;
            try
            {
                definition.OnApply(body);
            }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib] OnApply hook for '" + definition.Id + "' threw: " + ex);
            }
        }
    }
}
