using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Decodes the PNG resources compiled into this assembly into runtime sprites.</summary>
    internal static class EmbeddedImage
    {
        internal static Sprite Decode(string resourceName, string spriteName)
        {
            try
            {
                byte[] png = ReadResource(resourceName);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.name = spriteName + " Texture";
                texture.filterMode = FilterMode.Point;

                if (!ImageConversion.LoadImage(texture, png, false))
                {
                    ShardOverhaulPlugin.LogError("[ESO] cannot decode embedded image " + resourceName);
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                var area = new Rect(0f, 0f, texture.width, texture.height);
                Sprite sprite = Sprite.Create(texture, area, new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
                sprite.name = spriteName;
                return sprite;
            }
            catch (Exception error)
            {
                ShardOverhaulPlugin.LogError("[ESO] embedded sprite " + resourceName + " failed: " + error);
                return null;
            }
        }

        private static byte[] ReadResource(string name)
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (input == null) throw new FileNotFoundException("Missing embedded resource", name);
                using (var memory = new MemoryStream())
                {
                    input.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }
    }
}
