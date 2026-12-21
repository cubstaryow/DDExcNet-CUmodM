using System;
using System.Collections.Generic;
using UnityEngine;
using CUCoreLib.Networking;

namespace CUCharacterLib
{
    /// <summary>Multiplicative renderer colors. A missing channel leaves that part untouched.</summary>
    public struct CharacterVisualStyle
    {
        public Color? Body, Eyes, Tail;
    }

    internal sealed class CharacterVisuals
    {
        private enum Part { Body, Eyes, Tail }

        private sealed class Layer
        {
            internal SpriteRenderer Renderer;
            internal Part Part;
            private Color _original, _applied;
            private bool _owned;

            internal void Apply(Color? tint)
            {
                if (Renderer == null) return;
                var current = Renderer.color;
                if (!_owned || current != _applied) _original = current;
                if (!tint.HasValue)
                {
                    if (_owned && current == _applied) Renderer.color = _original;
                    _owned = false;
                    return;
                }
                Color c = tint.Value;
                _applied = _original * new Color(Channel(c.r), Channel(c.g), Channel(c.b), Channel(c.a));
                if (_applied != current)
                {
                    Renderer.color = _applied;
                    _applied = Renderer.color;
                }
                _owned = true;
            }

            private static float Channel(float value) => float.IsNaN(value) ? 1f : Mathf.Clamp01(value);
        }

        private static readonly List<CharacterVisuals> Active = new List<CharacterVisuals>();
        private readonly List<Layer> _layers = new List<Layer>();
        private readonly Body _body;
        private readonly Func<Body, CharacterVisualStyle> _resolve;
        private bool _attached;

        private CharacterVisuals(Body body, Func<Body, CharacterVisualStyle> resolve)
        {
            _body = body;
            _resolve = resolve;
        }

        internal static CharacterVisuals Attach(Body body, string id)
        {
            if (!CharacterRegistry.TryGet(id, out var def) || def.VisualStyle == null ||
                (MultiplayerBridge.IsRunning && MultiplayerBridge.IsServer && !MultiplayerBridge.IsHost)) return null;
            var style = new CharacterVisuals(body, def.VisualStyle);
            style._attached = true;
            Active.Add(style);
            return style;
        }

        internal void Detach()
        {
            if (!_attached) return;
            _attached = false;
            Active.Remove(this);
            foreach (var layer in _layers) layer.Apply(null);
        }

        private void Add(SpriteRenderer renderer, Part part)
        {
            if (renderer == null || renderer.GetComponentInParent<Item>() != null ||
                renderer.GetComponentInParent<Body>() != _body) return;
            foreach (var layer in _layers)
                if (layer.Renderer == renderer) { layer.Part = part; return; }
            _layers.Add(new Layer { Renderer = renderer, Part = part });
        }

        private bool _collected;
        private void Update()
        {
            if (_body == null) { Detach(); return; }
            if (!_collected)
            {
                if (_body.limbs == null || _body.limbs.Length == 0) return;
                foreach (var limb in _body.limbs)
                    if (limb != null) Add(limb.GetComponent<SpriteRenderer>(), Part.Body);
                foreach (var face in _body.GetComponentsInChildren<FacialExpression>(true))
                {
                    Add(face.head, Part.Body);
                    Add(face.eyes, Part.Eyes);
                }
                foreach (var tail in _body.GetComponentsInChildren<TailScript>(true))
                    Add(tail.GetComponent<SpriteRenderer>(), Part.Tail);
                _collected = true;
            }
            var style = _resolve(_body);
            if (!_attached) return;
            foreach (var layer in _layers)
                layer.Apply(layer.Part == Part.Eyes ? style.Eyes : layer.Part == Part.Tail ? style.Tail : style.Body);
        }

        internal static void Tick()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                if (i >= Active.Count) continue;
                var item = Active[i];
                try { item.Update(); }
                catch (Exception ex)
                {
                    item.Detach();
                    CharacterLibPlugin.Log?.LogWarning("Visual style disabled: " + ex.Message);
                }
            }
        }

        internal static void Reset()
        {
            while (Active.Count > 0) Active[Active.Count - 1].Detach();
        }
    }
}
