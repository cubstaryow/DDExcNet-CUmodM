namespace DDEN.LoongNova
{
    /// <summary>
    /// Single source of truth for all Together / CasualtiesMP / CasualtiesTogetherUtils / CCL bridge symbol names.
    /// Zero Unity or game references so offline tests and NetFx fixtures can compile this table directly.
    /// </summary>
    internal static class TogetherSymbols
    {
        // Assemblies
        internal const string AssemblyTogether = "Together";
        internal const string AssemblyCasualtiesMp = "CasualtiesMP";

        // CUCoreLib bridge
        internal const string MultiplayerBridge = "CUCoreLib.Networking.MultiplayerBridge";

        // Core Together / utility types
        internal const string Net = "Together.Net";
        internal const string Multiplayer = "Together.Multiplayer";
        internal const string ScavPlayer = "Together.ScavPlayer";
        internal const string NetBody = "Together.NetBody";
        internal const string SharedMain = "Together.SharedMain";
        internal const string ServerMain = "Together.ServerMain";
        internal const string SyncInfo = "Together.SyncInfo";
        internal const string SyncInfoGameObjectTracker = "Together.SyncInfoGameObjectTracker";
        internal const string NetObjectRegistry = "Together.NetObjectRegistry";
        internal const string KnetId = "Together.knetid";
        internal const string ItemSync = "Together.ItemSync";
        internal const string ItemSyncInfoNested = "Together.ItemSync+SyncInfo";
        internal const string ItemSyncInfoSlash = "Together.ItemSync/SyncInfo";
        internal const string MedicalSync = "Together.MedicalSync";
        internal const string BodyDamageEvent = "Together.BodyDamageEvent";
        internal const string TrapClaim = "Together.TrapClaim";
        internal const string WorldChunkSync = "Together.WorldChunkSync";
        internal const string Vector2UInt8 = "Together.Vector2UInt8";
        internal const string LayerPlaced = "Together.LayerPlaced";
        internal const string KeepForJoiners = "Together.KeepForJoiners";
        internal const string TrackerClimbableEntity = "Together.TrackerClimbableEntity";
        internal const string TrackerGunScript = "Together.TrackerGunScript";
        internal const string CraftCommit = "Together.CraftCommit";
        internal const string SavesystemPatch = "Together.SavesystemPatch";
        internal const string CasualtiesTogetherUtil = "CasualtiesTogetherUtils.Util";

        // Together Harmony patch types
        internal const string ShootPatch = "Together.TurretScript_Shoot_MultiplayerPatch";
        internal const string GunFirePatch = "Together.GunScript_Fire_MultiplayerPatch";
        internal const string CombineItemsPatch = "Together.Body_CombineItems_MultiplayerPatch";
        internal const string GunEjectMagPatch = "Together.PlayerCamera_GunEjectMag_MultiplayerPatch";
        internal const string GunRackPatch = "Together.PlayerCamera_GunRack_MultiplayerPatch";
        internal const string UseItemPatch = "Together.Body_UseItem_MultiplayerPatch";
        internal const string DrillPodOnUsePatch = "Together.DrillPod_OnUse_MultiplayerPatch";
        internal const string TryPerformInventoryActionPatch = "Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch";
        internal const string HandleWhileDraggingPatch = "Together.PlayerCamera_HandleWhileDragging_MultiplayerPatch";
        internal const string TryCraftPatch = "Together.PlayerCamera_TryCraft_MultiplayerPatch";
        internal const string SetBlockPatch = "Together.WorldGeneration_SetBlock_MultiplayerPatch";
        internal const string ItemHandleDecayPatch = "Together.Item_HandleDecay_MultiplayerPatch";
        internal const string BodyAttackPatch = "Together.Body_Attack_MultiplayerPatch";
        internal const string SaveSystemLoadGamePatch = "Together.SaveSystem_LoadGame_MultiplayerPatch";

        // Member names
        internal const string BodyAttackStolenHit = "BodyAttack_StolenHitEffectsOrWhatever";
        internal const string BodyAttackPvpMelee = "DoPVPMeleeDamage";
        internal const string ApplyShootDamages = "ApplyShootDamages";
        internal const string ServerSendFluidChunk = "Server_SendFluidChunk";
        internal const string FlushChangedBlocks = "FlushChangedBlocks";
        internal const string RestoreDetachedLimb = "RestoreDetachedLimb";
        internal const string IgnoreOwnLimbCollisions = "IgnoreOwnLimbCollisions";
        internal const string RebindLimbHinges = "RebindLimbHinges";
        internal const string ForceHealth = "ForceHealth";
        internal const string ForceUpdatePlayerLists = "ForceUpdatePlayerLists";
        internal const string ServerAnnounceSound = "Server_AnnounceSound";
        internal const string AllClientIdsExceptHost = "AllClientIdsExceptHost";
        internal const string ServerAnnounce = "Server_Announce";
        internal const string ContainerForceLoadItem = "Container_ForceLoadItem";
        internal const string TryGetItemSyncInfo = "TryGetItemSyncInfo";
        internal const string WriteContainerInfo = "WriteContainerInfo";
        internal const string SetHealth = "SetHealth";
        internal const string DestroyMethod = "Destroy";
    }
}
