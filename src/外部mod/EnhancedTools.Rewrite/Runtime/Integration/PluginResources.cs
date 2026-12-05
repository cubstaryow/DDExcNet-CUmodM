using CUCoreLib.Helpers;
using UnityEngine;

namespace EnhancedTools;

internal static class PluginResources
{
    internal static Sprite LoadSprite(string path)
    {
#if ET_SINGLE_FILE
        return AssetLoader.LoadEmbeddedSprite("EnhancedTools.Files/" + path, 8f, typeof(PluginResources).Assembly);
#else
        return AssetLoader.LoadSpriteFromPluginFolder(Plugin.Instance, path);
#endif
    }

    internal static AudioClip LoadAudio(string path)
    {
#if ET_SINGLE_FILE
        return AssetLoader.LoadEmbeddedAudio("EnhancedTools.Files/" + path, typeof(PluginResources).Assembly);
#else
        return AssetLoader.LoadAudioFromPluginFolder(Plugin.Instance, path);
#endif
    }
}
