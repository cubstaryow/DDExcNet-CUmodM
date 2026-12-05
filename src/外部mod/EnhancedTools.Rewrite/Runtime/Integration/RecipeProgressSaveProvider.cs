using CUCoreLib.Saving;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Rewrite;

// Use the character's CCL payload: MP loads each character separately, after its world.
// A world-only payload would be overwritten by the next native positional character load.
internal sealed class RecipeProgressSaveProvider : IBodySaveProvider
{
    internal const string Key = "com.a4kk.enhancedtools.recipes.v1";
    public int GetVersion() => 1;
    public JToken Capture(Body body) => body != null && !HostRecipeAuthority.IsClient ? RecipeProgressState.Capture() : null;
    public void Restore(Body body, JToken payload, int version, SaveRestoreContext context)
    {
        if (body == null || version != 1 || HostRecipeAuthority.IsClient) return;
        int count = RecipeProgressState.Restore(payload);
        if (count > 0) Plugin.Logger.LogInfo($"ET restored {count} recipes by content identity; learned INT and crafting history retained.");
    }
}
