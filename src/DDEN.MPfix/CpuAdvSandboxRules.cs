namespace DDEN.MPfix
{
    internal static class CpuAdvSandboxRules
    {
        /// <summary>
        /// Returns true when Together.CullWorld (cpuadv) should be bypassed:
        /// singleplayer (!isMultiplayerRunning) in a non-normal scene override
        /// (OverrideSceneType.Tutorial / Sandbox / Debug, i.e. biomeOverride != 0).
        /// </summary>
        internal static bool ShouldBypassCullWorld(
            bool featureActive,
            bool isMultiplayerRunning,
            bool worldExists,
            bool generatingWorld,
            int biomeOverride)
        {
            return featureActive
                && !isMultiplayerRunning
                && worldExists
                && !generatingWorld
                && biomeOverride != 0;
        }

        /// <summary>
        /// Returns true when Together.CullWorld.Flip must NOT deactivate a GameObject:
        /// whenever wantOn is false and either the world bypass applies, or the object
        /// is currently held/worn under Body/Limb, inside a parent Container, or grabbed
        /// by TutorialHandler's claw arm.
        /// </summary>
        internal static bool ShouldBlockDeactivate(
            bool featureActive,
            bool bypassWorld,
            bool wantOn,
            bool hasBodyOrLimbAncestor,
            bool hasContainerAncestor,
            bool isTutorialGrabbed)
        {
            if (!featureActive || wantOn) return false;
            return bypassWorld || hasBodyOrLimbAncestor || hasContainerAncestor || isTutorialGrabbed;
        }

        /// <summary>
        /// Returns true when Together's WorldInSimRange returned false in singleplayer
        /// even though the world is ready, so MPfix must fall back to local simulation range
        /// instead of freezing Item.rb.simulated every frame.
        /// </summary>
        internal static bool ShouldFallbackSingleplayerSimRange(
            bool featureActive,
            bool isMultiplayerRunning,
            bool currentResult,
            bool worldExists,
            bool generatingWorld)
        {
            return featureActive
                && !isMultiplayerRunning
                && !currentResult
                && worldExists
                && !generatingWorld;
        }

        /// <summary>
        /// Returns true when BuildingEntity.Update needs explicit Rigidbody2D state sync
        /// because Together's BuildingEntity_Update_MultiplayerPatch skips vanilla Update()
        /// while CullWorld is bypassed in singleplayer sandbox/tutorial/debug.
        /// </summary>
        internal static bool ShouldSyncSandboxBuildingBody(bool bypassWorld, bool ignoreBodyOptimize)
        {
            return bypassWorld && !ignoreBodyOptimize;
        }
    }
}
