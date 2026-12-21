using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Three vanilla stats and their experience-gain multipliers.</summary>
    public sealed class CharacterStats
    {
        public int Strength = 9;
        public int Resilience = 8;
        public int Intelligence = 7;
        public float StrengthGain = 1f;
        public float ResilienceGain = 1f;
        public float IntelligenceGain = 1f;
    }

    /// <summary>Small bilingual text holder; resolves by the active game language.</summary>
    public sealed class LocalizedText
    {
        public string Chinese;
        public string English;

        public LocalizedText()
        {
        }

        public LocalizedText(string chinese, string english)
        {
            Chinese = chinese;
            English = english;
        }

        public string Resolve()
        {
            string lang = Locale.currentLangName ?? string.Empty;
            if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                return Chinese ?? English ?? string.Empty;
            return English ?? Chinese ?? string.Empty;
        }
    }

    /// <summary>Per-key dialogue override for a custom character.</summary>
    public sealed class CharacterDialogueLine
    {
        public string Key;
        public List<string> Chinese = new List<string>();
        public List<string> English = new List<string>();

        public List<string> Resolve()
        {
            bool zh = (Locale.currentLangName ?? string.Empty).StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            List<string> source = zh ? Chinese : English;
            if ((source == null || source.Count == 0) && zh) source = English;
            else if ((source == null || source.Count == 0) && !zh) source = Chinese;
            return source != null && source.Count > 0 ? new List<string>(source) : null;
        }

        private List<string> _cachedChinese;
        private List<string> _cachedEnglish;

        /// <summary>Shared read-only-by-convention cached list for the hot Locale.GetCharacter path.</summary>
        internal List<string> ResolveShared()
        {
            bool zh = (Locale.currentLangName ?? string.Empty).StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            if (zh)
            {
                if (_cachedChinese == null)
                {
                    List<string> source = Chinese != null && Chinese.Count > 0 ? Chinese : English;
                    _cachedChinese = source != null && source.Count > 0 ? new List<string>(source) : new List<string>();
                }
                return _cachedChinese.Count > 0 ? _cachedChinese : null;
            }
            if (_cachedEnglish == null)
            {
                List<string> source = English != null && English.Count > 0 ? English : Chinese;
                _cachedEnglish = source != null && source.Count > 0 ? new List<string>(source) : new List<string>();
            }
            return _cachedEnglish.Count > 0 ? _cachedEnglish : null;
        }
    }

    /// <summary>
    /// A playable character registered with CUCharacterLib.
    /// The template species supplies prefab, skeleton and vanilla mechanics (0..2 stay untouched).
    /// </summary>
    public sealed class CharacterDefinition
    {
    /// <summary>Globally unique id, e.g. "com.example.mymod:dragon". Saved as the identity string.</summary>
    public string Id;

    /// <summary>Logical custom slot id; defaults to Id. Never use Body.charType as identity/slot.</summary>
    public string SlotId;

    /// <summary>Optional registered CharacterTemplates id for a dedicated custom body prefab/factory.</summary>
    public string TemplateId;

    /// <summary>Optional physical body base: "experiment", "milky" or "dune" (empty = resolve from SlotId, default experiment).</summary>
    public string Template = "";

        public LocalizedText Name = new LocalizedText();
        public LocalizedText Description = new LocalizedText();
        public LocalizedText Quirks = new LocalizedText();
        public LocalizedText ShortName = new LocalizedText();
        public CharacterStats Stats = new CharacterStats();

        /// <summary>Optional gallery/selection portrait. Falls back to the template species portrait tinted by Tint.</summary>
        public Sprite Portrait;

        /// <summary>Multiplicative tint applied to body SpriteRenderers. White = untouched.</summary>
        public Color Tint = Color.white;

        public List<CharacterDialogueLine> Dialogue = new List<CharacterDialogueLine>();

        /// <summary>Fallback line for any dialogue key without an explicit Dialogue entry (prevents vanilla text leaking).</summary>
        public LocalizedText DefaultDialogue = new LocalizedText();

        /// <summary>Pause-screen quotes keyed by Locale.GetPauseQuote types: normal, labescape, cargoembedded, combat, combatelder, dying, happy, depressed.</summary>
        public List<CharacterDialogueLine> PauseQuotes = new List<CharacterDialogueLine>();

        /// <summary>Literal Talker bubble tokens (e.g. "..!", "..?", "...", "AAAHHHHHH!!!") mapped to custom text.</summary>
        public Dictionary<string, LocalizedText> TalkReplacements = new Dictionary<string, LocalizedText>(StringComparer.Ordinal);

        /// <summary>Optional hook invoked after the identity, stats and appearance were applied.</summary>
        public Action<Body> OnApply;

        /// <summary>Optional hook invoked after the character identity is cleared from a body.</summary>
        public Action<Body> OnClear;

        /// <summary>
        /// Optional appearance pipeline: receives the current sprite name and returns a replacement Sprite
        /// (or null to keep it). Applied to Limb, TailScript and FacialExpression on local and remote bodies.
        /// </summary>
        public Func<string, Sprite> BodySpriteResolver;

        public LocalizedText MedicalDisplayName;
        // Local UI only. Both sprites are required. The provider retains ownership.
        public Func<MedicalHead> MedicalHeadResolver;
        public Func<Body, CharacterVisualStyle> VisualStyle;
        public Func<Body, CharacterInjury, Limb, bool> PreventInjury;

        /// <summary>Reserved for the unlock UI; the demo currently treats every character as unlocked.</summary>
        public bool AlwaysUnlocked = true;

        /// <summary>Items granted once on a fresh run (authority peer only; never re-granted on save load).</summary>
        public List<CharacterStartItem> StartingItems = new List<CharacterStartItem>();

        /// <summary>Standard character modifier profile shared by library/extension rules.</summary>
        public CharacterModifierProfile Modifiers = new CharacterModifierProfile();

        // Host values belong only to this session. Never overwrite the mod's registered defaults.
        internal CharacterModifierProfile HostModifiers;
        public CharacterModifierProfile EffectiveModifiers => HostModifiers ?? Modifiers;

        /// <summary>Optional Talker bubble color/font/size (applied to local and remote bodies of this character).</summary>
        public CharacterTalkerStyle TalkerStyle = new CharacterTalkerStyle();

        /// <summary>True when this definition was learned from the host's CCL content snapshot and has no local mod hooks.</summary>
        public bool IsNetworkPlaceholder;
    }
}
