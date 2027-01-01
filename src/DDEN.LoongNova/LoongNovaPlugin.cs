using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CUCoreLib.Registries;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    [BepInPlugin(Guid, "DDEN LoongNova", ReleaseVersion)]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(TogetherSymbols.AssemblyCasualtiesMp, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class LoongNovaPlugin : BaseUnityPlugin, IDdenModule, IDdenModuleVersion, IDdenModuleHealth
    {
        public const string Guid = "com.dden.loongnova";
        public const string ReleaseVersion = "1.3.0";
        internal static LogChannel Log;
        internal static readonly WeaponService Service = new WeaponService();
        private Harmony _harmony;
        private string _problem;
        private readonly ModuleItemPage _itemPage = new ModuleItemPage();

        public string Id => "loongnova";
        public string DisplayName => Registration.Text("module");
        public string Version => ReleaseVersion;
        public string Summary => Registration.Text("summary");
        public bool Ready => _problem == null && (!Mp.IsRunning || Service.Ready && RecipeUnlocks.MultiplayerReady);
        public DdenHealth Health => _problem != null ? DdenHealth.Severe : Ready && ExoFeature.Healthy ? DdenHealth.Ok : DdenHealth.Warn;
        public string HealthNote => _problem != null ? Registration.Text("loadFailed") : !ExoFeature.Healthy
            ? ExoFeature.FailureNote : (Ready ? "" : Registration.Text("unavailable"));
        public string MinimumManagerVersion => "2.0.0";
        public string TestedManagerVersion => "2.2.0";
        public string MinimumSharedVersion => "2.0.1";
        public string TestedSharedVersion => "2.1.0";
        public int RequiredSharedApiVersion => DdenApi.Version;
        public IEnumerable<ConfigEntryBase> ConfigEntries => Config.Entries();

        private void Awake()
        {
            var totalSw = System.Diagnostics.Stopwatch.StartNew();
            Log = DDEN.Shared.Log.For(Logger, "LoongNova");
            ConfigMigration.Retire(Config, "UI/StandaloneKey");
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Registration.Register();
                long regMs = sw.ElapsedMilliseconds;
                DdenLocalization.Changed += LoongLocalization.RefreshItems;
                MultiSlotSaveCompat.RegisterItemProvider(Guid + ".energy.v1", new GunSaveProvider());
                MultiSlotSaveCompat.RegisterItemProvider(Guid + ".fluid.v1", new FluidSlotSaveProvider());
                MultiSlotSaveCompat.RegisterBodyProvider(Guid + ".recipes.v1", new RecipeUnlocks.SaveProvider());
                MultiSlotSaveCompat.RegisterBodyProvider(Guid + ".jiahao.v1", new JiahaoCommands.SaveProvider());
                _harmony = new Harmony(Guid);

                sw.Restart();
                SafePatch("SaveCompat", () => MultiSlotSaveCompat.Install(_harmony));
                SafePatch("CorePatches", () =>
                {
                    _harmony.PatchAll(typeof(JiahaoItemAlias));
                    _harmony.PatchAll(typeof(JiahaoCommands));
                    _harmony.PatchAll(typeof(LoongLocalePatches));
                    _harmony.PatchAll(typeof(BodyUpdateDispatcher));
                    _harmony.PatchAll(typeof(InventoryStateVisuals));
                    _harmony.PatchAll(typeof(InventoryActionGuard));
                    _harmony.PatchAll(typeof(LootPoolPatches));
                });
                SafePatch("Weapons", () =>
                {
                    _harmony.PatchAll(typeof(WeaponPatches));
                    _harmony.PatchAll(typeof(ChargeHudPatch));
                    _harmony.PatchAll(typeof(CannonRackControls));
                    _harmony.PatchAll(typeof(CannonSightPatch));
                    _harmony.PatchAll(typeof(CannonInterruption));
                    _harmony.PatchAll(typeof(CannonPurchaseAmmoPatch));
                    _harmony.PatchAll(typeof(CannonDropAmmoPatch));
                });
                MicroSpaceCrate.GogglesScanActive = TacticalGogglesOverlay.IsScanActiveFor;
                SafePatch("EquipmentAndToggles", () =>
                {
                    _harmony.PatchAll(typeof(TacticalGogglesPatches));
                    gameObject.AddComponent<TacticalGogglesOverlay>();
                    _harmony.PatchAll(typeof(CellRefillMatching));
                    _harmony.PatchAll(typeof(EquipmentPatches));
                    _harmony.PatchAll(typeof(SmeltingRecipePatches));
                    _harmony.PatchAll(typeof(SmelterRepair));
                    _harmony.PatchAll(typeof(RecipeUnlockPatches));
                    _harmony.PatchAll(typeof(DragonizationPatches));
                    _harmony.PatchAll(typeof(BeltInteractionPatches));
                    _harmony.PatchAll(typeof(BeltWearPatches));
                    _harmony.PatchAll(typeof(EquipmentTogglePatches));
                    _harmony.PatchAll(typeof(DronePatches));
                    _harmony.PatchAll(typeof(MaterialCrateCompat));
                    _harmony.PatchAll(typeof(SupplyCratePatches));
                });
                SafePatch("Medical", () =>
                {
                    _harmony.PatchAll(typeof(MedicalPatches));
                    _harmony.PatchAll(typeof(NutritionPatches));
                    _harmony.PatchAll(typeof(NutritionMoodleFrame));
                    _harmony.PatchAll(typeof(MedicalTradePatch));
                    _harmony.PatchAll(typeof(InjectorGrip));
                    _harmony.PatchAll(typeof(SupportMedicalPatch));
                    _harmony.PatchAll(typeof(RawDragonPlasmaLastStandPatch));
                    _harmony.PatchAll(typeof(NeuralBoosterTolerance));
                    _harmony.PatchAll(typeof(MedicalTreatmentPatch));
                });
                long corePatchMs = sw.ElapsedMilliseconds;

                sw.Restart();
                SafePatch("Shield", () =>
                {
                    ShieldProtection.Install(_harmony);
                    ShieldDamageGuard.Install(_harmony);
                    ShieldFeedback.Install(_harmony);
                });
                long shieldMs = sw.ElapsedMilliseconds;

                sw.Restart();
                SafePatch("WorldAndFluids", () =>
                {
                    _harmony.PatchAll(typeof(RelicPlacementBatch));
                    _harmony.PatchAll(typeof(RelicInteriorColors));
                    gameObject.AddComponent<RelicInteriorSync>();
                    gameObject.AddComponent<RelicFacility>().Register();
                    _harmony.PatchAll(typeof(DrillPodSource));
                    _harmony.PatchAll(typeof(CapsuleMembraneSource));
                    _harmony.PatchAll(typeof(SpatialPatches));
                    _harmony.PatchAll(typeof(SpatialTradePatches));
                    _harmony.PatchAll(typeof(PermissionCardTrade));
                    _harmony.PatchAll(typeof(ElderDragonDrop));
                    _harmony.PatchAll(typeof(FluidSlotScroll));
                    FluidDrainSync.Install(_harmony);
                    _harmony.PatchAll(typeof(FluidDrainSync.DragScope));
                    _harmony.PatchAll(typeof(FluidDrainSync.TrackDrain));
                    _harmony.PatchAll(typeof(FluidTransferPatches.Pour));
                    _harmony.PatchAll(typeof(FluidTransferPatches.Drink));
                    _harmony.PatchAll(typeof(FluidTransferPatches.ApplyToLimb));
                    _harmony.PatchAll(typeof(FluidTransferPatches.Inject));
                    _harmony.PatchAll(typeof(FluidTransferPatches.DrainSelectedSlot));
                    _harmony.PatchAll(typeof(FluidTransferPatches.Weight));
                    _harmony.PatchAll(typeof(FluidTransferPatches.WoundUsable));
                    _harmony.PatchAll(typeof(FluidVisualPatches.TransferBarColor));
                    _harmony.PatchAll(typeof(FluidVisualPatches.SlotLine));
                });
                long worldMs = sw.ElapsedMilliseconds;

                CannonHudConfig.Initialize(Config);
                ExoFeature.Initialize(Config);
                SafePatch("MultiplayerDiagnostics", TogetherCompat.LogDiagnostics);
                Log.Info($"LoongNova startup complete in {totalSw.ElapsedMilliseconds}ms (register={regMs}ms, corePatches={corePatchMs}ms, shield={shieldMs}ms/{ShieldDamageGuard.PatchedMethods} methods, world={worldMs}ms).");
            }
            catch (Exception error)
            {
                _problem = error.Message;
                Log.Exception(error, "LoongNova initialization");
            }
            DdenHub.Register(this);
        }

        private void SafePatch(string domain, Action install)
        {
            try { install(); }
            catch (Exception error)
            {
                Log?.Exception(error, "LoongNova patch domain " + domain);
            }
        }



        private void Update()
        {
            if (_problem != null) return;
            Service.Tick();
            ExoFeature.Tick();
            RecipeUnlocks.Tick();
            MicroSpaceCrate.Tick();
            CompanionDrone.Tick();
            FluidSlotSync.Tick();
            PulseVisual.Tick();
            HealingFields.Tick();
            try { CannonUtility.Tick(); }
            catch (Exception error) { CannonUtility.Clear(); Log.Exception(error, "Utility ammunition update"); }
        }

        public void DrawPage(Rect area) => _itemPage.Draw(area);
        public bool DrawSettings(Rect area) => false;



        private void OnDestroy()
        {
            DdenLocalization.Changed -= LoongLocalization.RefreshItems;
            ExoFeature.Stop();
            SpatialDecayGuard.Stop();
            RecipeUnlockPatches.Stop();
            RecipeUnlocks.ResetView();
            MicroSpaceCrate.ClearRegistry();
            CompanionDrone.ClearRegistry();
            _harmony?.UnpatchSelf();
            NutritionMoodleFrame.Dispose();
            new Harmony(Guid + ".mp").UnpatchSelf();
            PulseVisual.Dispose();
            HealingFields.Clear();
            CannonUtility.Clear();
            CannonBreach.ClearDoors();
            CannonChargeAudio.Dispose();
            JiahaoOutfit.Dispose();
            EquipmentToggleBadge.Dispose();
            DdenHub.SetPanelVisible(Id, false);
        }
    }
}
