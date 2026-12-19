using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Marks a Body as a registered custom character. charType itself stays the template species.</summary>
    public sealed class CharacterIdentity : MonoBehaviour
    {
        public string CharacterId;
        public int TemplateIndex;

        internal sealed class RendererColorState
        {
            public SpriteRenderer Renderer;
            public Color OriginalColor;
        }

        internal readonly Dictionary<int, RendererColorState> OriginalColors = new Dictionary<int, RendererColorState>();

        private static readonly Dictionary<Body, CharacterIdentity> Active = new Dictionary<Body, CharacterIdentity>();
        private static readonly Dictionary<string, HashSet<Body>> ByCharacter =
            new Dictionary<string, HashSet<Body>>(StringComparer.OrdinalIgnoreCase);
        private string _registeredId;

        private void OnEnable()
        {
            RegisterActive();
        }

        private void OnDisable()
        {
            UnregisterActive();
        }

        private void OnDestroy()
        {
            UnregisterActive();
        }

        /// <summary>Called by CharacterRuntime after assigning CharacterId/TemplateIndex.</summary>
        internal void NotifyCharacterChanged()
        {
            UnregisterActive();
            RegisterActive();
        }

        private void RegisterActive()
        {
            var body = GetComponent<Body>();
            if (body == null) return;
            Active[body] = this;
            if (string.IsNullOrWhiteSpace(CharacterId)) return;
            _registeredId = CharacterId.Trim();
            if (!ByCharacter.TryGetValue(_registeredId, out var set))
            {
                set = new HashSet<Body>();
                ByCharacter[_registeredId] = set;
            }
            set.Add(body);
        }

        private void UnregisterActive()
        {
            var body = GetComponent<Body>();
            if (body != null)
            {
                if (Active.TryGetValue(body, out var current) && ReferenceEquals(current, this)) Active.Remove(body);
                if (!string.IsNullOrEmpty(_registeredId) && ByCharacter.TryGetValue(_registeredId, out var set))
                    set.Remove(body);
            }
            _registeredId = null;
        }

        internal static bool TryGetActive(Body body, out CharacterIdentity identity)
        {
            identity = null;
            return body != null && Active.TryGetValue(body, out identity) && identity != null;
        }

        internal static bool TryGetActiveId(Body body, out string id)
        {
            id = null;
            if (body == null || !Active.TryGetValue(body, out var identity) || identity == null) return false;
            id = identity.CharacterId;
            return !string.IsNullOrEmpty(id);
        }

        internal static List<Body> SnapshotActiveBodies(string id)
        {
            var result = new List<Body>();
            if (string.IsNullOrWhiteSpace(id) || !ByCharacter.TryGetValue(id.Trim(), out var set)) return result;
            foreach (var body in set)
                if (body != null) result.Add(body);
            return result;
        }
    }
}
