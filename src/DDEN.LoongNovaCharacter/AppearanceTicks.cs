using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    /// <summary>
    /// Self-contained skin resources for the dragonkin: 幼龙云 PNGs are embedded in the DLL by default,
    /// with an optional external directory override (config Appearance/SkinDirectory). Exposes a resolver
    /// for CUCharacterLib's native BodySpriteResolver pipeline; no per-frame polling and no SkinSyncMod calls.
    /// </summary>
    internal static partial class AppearanceTicks
    {
        internal const string SkinName = "幼龙云";
        private const string Prefix = "LNC:";
        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Sprite> CreatedSprites = new List<Sprite>();
        private static readonly List<Texture2D> CreatedTextures = new List<Texture2D>();
        private static bool _loaded;
        private static string _externalDirectory = string.Empty;

        internal static void Configure(string externalDirectory)
        {
            _externalDirectory = (externalDirectory ?? string.Empty).Trim();
        }

        internal static Sprite Resolve(string currentName)
        {
            if (string.IsNullOrEmpty(currentName)) return null;
            EnsureLoaded();
            string name = currentName.StartsWith(Prefix, StringComparison.Ordinal) ? currentName.Substring(Prefix.Length) : currentName;
            foreach (var candidate in Candidates(name))
                if (Sprites.TryGetValue(candidate, out var sprite)) return sprite;
            return null;
        }

        private static IEnumerable<string> Candidates(string name)
        {
            yield return name;
            string n = name;
            if (n.StartsWith("R_", StringComparison.OrdinalIgnoreCase)) n = n.Substring(2);
            yield return n;
            if (n.EndsWith("F", StringComparison.OrdinalIgnoreCase) || n.EndsWith("B", StringComparison.OrdinalIgnoreCase))
                yield return n.Substring(0, n.Length - 1);
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            int externalCount = 0;
            if (!string.IsNullOrEmpty(_externalDirectory) && Directory.Exists(_externalDirectory))
            {
                try
                {
                    foreach (var file in Directory.GetFiles(_externalDirectory, "*.png", SearchOption.AllDirectories))
                    {
                        string rel = file.Substring(_externalDirectory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (rel.StartsWith("Menu" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                            rel.StartsWith("WoundView" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                        string key = Path.GetFileNameWithoutExtension(file);
                        if (string.IsNullOrEmpty(key) || Sprites.ContainsKey(key)) continue;
                        if (TryLoadBytes(key, File.ReadAllBytes(file))) externalCount++;
                    }
                }
                catch (Exception ex)
                {
                    Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] external skin directory read failed: " + ex.GetBaseException().Message);
                }
            }
            if (externalCount == 0)
            {
                try
                {
                    var assembly = typeof(AppearanceTicks).Assembly;
                    foreach (var resource in assembly.GetManifestResourceNames())
                    {
                        if (!resource.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                        int marker = resource.IndexOf(".skin.", StringComparison.OrdinalIgnoreCase);
                        if (marker < 0) continue;
                        string tail = resource.Substring(marker + 6);
                        // Resource tail looks like "Body.experimentUpArm.png" or "Head.experimentHead.png".
                        string stem = tail.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? tail.Substring(0, tail.Length - 4) : tail;
                        int lastDot = stem.LastIndexOf('.');
                        string key = lastDot >= 0 ? stem.Substring(lastDot + 1) : stem;
                        if (string.IsNullOrEmpty(key) || Sprites.ContainsKey(key)) continue;
                        using (var stream = assembly.GetManifestResourceStream(resource))
                        {
                            if (stream == null) continue;
                            using (var memory = new MemoryStream())
                            {
                                stream.CopyTo(memory);
                                TryLoadBytes(key, memory.ToArray());
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] embedded skin load failed: " + ex.GetBaseException().Message);
                }
            }
            Traits.Log?.LogInfo("[DDEN.LoongNovaCharacter] dragonkin skin resources ready: " + Sprites.Count + " sprites (" +
                                (externalCount > 0 ? "external: " + _externalDirectory : "embedded 幼龙云") + ").");
        }

        private static bool TryLoadBytes(string key, byte[] data, bool medical = false)
        {
            if (data == null || data.Length == 0 || Sprites.ContainsKey(key)) return false;
            Texture2D texture = null;
            try
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                bool readable = key.IndexOf("tail", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!ImageConversion.LoadImage(texture, data, !readable)) { UnityEngine.Object.Destroy(texture); return false; }
                var bounds = new Rect(0f, 0f, texture.width, texture.height);
                var pivot = new Vector2(0.5f, 0.5f);
                var sprite = medical
                    ? Sprite.Create(texture, bounds, pivot, 100f, 0, SpriteMeshType.FullRect)
                    : Sprite.Create(texture, bounds, pivot, 8f);
                sprite.name = Prefix + key;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                Sprites[key] = sprite;
                CreatedSprites.Add(sprite);
                CreatedTextures.Add(texture);
                return true;
            }
            catch (Exception ex)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
                Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] skin sprite '" + key + "' failed: " + ex.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>Release all dynamic textures/sprites when the plugin is destroyed.</summary>
        internal static void Release()
        {
            foreach (var sprite in CreatedSprites) if (sprite != null) UnityEngine.Object.Destroy(sprite);
            foreach (var texture in CreatedTextures) if (texture != null) UnityEngine.Object.Destroy(texture);
            CreatedSprites.Clear();
            CreatedTextures.Clear();
            Sprites.Clear();
            _medicalHead = default;
            _headReady = false;
            _loaded = false;
        }
    }
}
