using System;
using UnityEngine;
using UnityEngine.UI;

namespace CUCharacterLib
{
    public readonly struct MedicalHead
    {
        public readonly Sprite Outline, Fill;
        public readonly bool FitToStock;
        public MedicalHead(Sprite outline, Sprite fill) : this(outline, fill, false) { }
        public MedicalHead(Sprite outline, Sprite fill, bool fitToStock)
        {
            Outline = outline;
            Fill = fill;
            FitToStock = fitToStock;
        }
    }

    // Together repopulates both text fields and sprites when the inspection target changes.
    internal static class CharacterMedical
    {
        private static Body _owner;
        private static CharacterDefinition _definition;
        private static WoundView _view;
        private static string _label, _original, _template, _language;
        private static bool _changedName;
        private static Layer _outer, _inner;

        private struct Layer
        {
            private Image _image;
            private Sprite _previous, _mask;
            private Vector2 _originalSize, _size;
            private bool _resize;

            internal void Bind(Image image, Sprite mask, bool fit)
            {
                _image = image;
                _mask = mask;
                _originalSize = image.rectTransform.sizeDelta;
                var stock = image.sprite;
                if (!fit || stock == null || stock.rect.width <= 0 || stock.rect.height <= 0) return;
                // Fit once per view. Reapplying after a skin refresh must not multiply the size again.
                _size = new Vector2(_originalSize.x * mask.rect.width / stock.rect.width,
                    _originalSize.y * mask.rect.height / stock.rect.height);
                _resize = true;
            }

            internal void Show()
            {
                if (_image == null || _mask == null || _image.sprite == _mask) return;
                _previous = _image.sprite;
                _image.sprite = _mask;
                if (_resize) _image.rectTransform.sizeDelta = _size;
            }

            internal void Release()
            {
                if (_image != null && _image.sprite == _mask)
                {
                    _image.sprite = _previous;
                    if (_resize && _image.rectTransform.sizeDelta == _size)
                        _image.rectTransform.sizeDelta = _originalSize;
                }
                this = default;
            }
        }

        internal static void Bind(CharacterDefinition definition, Body body)
        {
            if (_owner == body && _definition == definition) return;
            if (body == null || !CharacterRuntime.IsLocalBody(body)) return;
            Reset();
            _owner = body;
            _definition = definition;
        }

        internal static void Unbind(Body body)
        {
            if (_owner == body) Reset();
        }

        internal static void Reset()
        {
            Release();
            _owner = null;
            _definition = null;
        }

        private static void Release()
        {
            _outer.Release();
            _inner.Release();
            if (_view != null && _owner != null && _view.body == _owner)
            {
                if (_view.speciesText != null && _view.speciesText.text == _label) _view.speciesText.text = _original;
                if (_changedName && _view.nameText != null && _view.nameText.text == _label) _view.nameText.text = _template;
            }
            _view = null;
            _changedName = false;
        }

        internal static void Tick()
        {
            if (_definition == null) return;
            var view = WoundView.view;
            if (_owner == null)
            {
                Reset();
                return;
            }
            if (view == null || view.body != _owner || !view.isActiveAndEnabled ||
                !CharacterRuntime.Is(_owner, _definition.Id))
            {
                if (!ReferenceEquals(_view, null)) Release();
                return;
            }
            if (_view != view || _language != Locale.currentLangName)
            {
                Release();
                if (!CharacterRuntime.IsLocalBody(_owner) || view.speciesText == null) return;
                _view = view;
                _language = Locale.currentLangName;
                _original = view.speciesText.text;
                _label = _definition.MedicalDisplayName?.Resolve();
                if (string.IsNullOrEmpty(_label)) _label = _definition.ShortName?.Resolve();
                if (string.IsNullOrEmpty(_label)) _label = _definition.Name?.Resolve();
                _label = _label?.ToUpperInvariant();
                int type = Mathf.Clamp(_owner.charType, 0, 2);
                _template = Locale.GetOther(type == 1 ? "milky" : type == 2 ? "dune" : "experiment")?.ToUpper();
                try
                {
                    if (_definition.MedicalHeadResolver != null && view.limbImages?.Length > 0)
                    {
                        var outer = view.limbImages[0];
                        if (outer != null && outer.transform.childCount > 0)
                        {
                            var inner = outer.transform.GetChild(0).GetComponent<Image>();
                            var head = _definition.MedicalHeadResolver();
                            if (inner != null && head.Outline != null && head.Fill != null)
                            {
                                _outer.Bind(outer, head.Outline, head.FitToStock);
                                _inner.Bind(inner, head.Fill, head.FitToStock);
                            }
                        }
                    }
                }
                catch (Exception ex) { CharacterLibPlugin.Log?.LogWarning("Medical head: " + ex.Message); }
            }
            if (!string.IsNullOrEmpty(_label))
            {
                if (view.speciesText != null && view.speciesText.text != _label) view.speciesText.text = _label;
                if (view.nameText != null && view.nameText.text != _label && view.nameText.text == _template && !string.IsNullOrEmpty(_template)
                    && CharacterRuntime.IsMultiplayerActive)
                {
                    view.nameText.text = _label;
                    _changedName = true;
                }
            }
            // Together assigns sprite then calls SetNativeSize. Leave overrideSprite alone.
            _outer.Show();
            _inner.Show();
        }
    }
}
