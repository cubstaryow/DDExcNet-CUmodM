using System;
using EnhancedTools.Fixes;
using UnityEngine.SceneManagement;

namespace EnhancedTools.Rewrite;

internal static class RecipeMenuControl
{
    internal static bool CanEdit => PreRunScript.instance != null && PreRunScript.instance.isActiveAndEnabled &&
        SceneManager.GetActiveScene().name == "PreGen" && !MultiplayerAuthority.IsRunning &&
        (WorldGeneration.world == null || (!WorldGeneration.world.worldExists && !WorldGeneration.world.generatingWorld));

    internal static void Tick()
    {
        HostRecipeAuthority.Tick();
        if (HostRecipeAuthority.ControlsRecipes) return;
        SavedRecipeMode.Tick();
        if (SavedRecipeMode.ControlsRecipes) return;
        if (FixSettings.DdenOverride == null || FixSettings.DeepRecipeOptimization == null ||
            (FixSettings.DdenOverride.Value == RecipeOverrides.Applied && FixSettings.DeepRecipeOptimization.Value == RecipeOverrides.DeepRequested)) return;
        bool previous = RecipeOverrides.Applied;
        bool previousDeep = RecipeOverrides.DeepRequested;
        // Config editors and manual reloads must obey the same boundary as the DDEN panel.
        if (!CanEdit) { FixSettings.DdenOverride.Value = previous; FixSettings.DeepRecipeOptimization.Value = previousDeep; return; }
        try { Rebuild(FixSettings.DdenOverride.Value, FixSettings.DeepRecipeOptimization.Value); }
        catch (Exception ex)
        {
            Plugin.Logger.LogError("ET recipe switch failed: " + ex);
            try { Rebuild(previous, previousDeep); }
            finally { FixSettings.DdenOverride.Value = previous; FixSettings.DeepRecipeOptimization.Value = previousDeep; }
        }
    }

    internal static void Rebuild(bool enabled, bool deep = false)
    {
        FixedRecipeCatalog.Switch(enabled, deep);
    }
}
