using DDEN.LoongNova;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Newtonsoft.Json.Linq;

internal static class SpatialChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var activation = new SpatialPowerState();
        check(!activation.Activate(199.999f, true) && !activation.Cell.Loaded, "A cell below 200 energy is rejected without installing or draining it");
        check(activation.Activate(200, true) && activation.Cell.Loaded && activation.Activated && activation.Energy == 0,
            "Exactly 200 energy activates once and leaves a recoverable zero-energy installed cell");
        check(!activation.Activate(1000, false) && activation.Energy == 0, "An occupied socket cannot consume another activation fee");
        activation.SelfCharge(10);
        check(activation.Energy == 10 && activation.Cell.Favourite, "The installed source cell recovers exactly one energy per second");
        var resumed = new SpatialPowerState();
        check(resumed.Restore(activation.Capture()) && resumed.Activated && resumed.Energy == 10,
            "Activation is saved and restored without charging the startup fee again");
        resumed.SelfCharge(2000); check(resumed.Energy == 1000, "Source-cell self charging clamps at its original capacity");
        resumed.Clear(); resumed.SelfCharge(100); check(!resumed.Activated && resumed.Energy == 0, "Removing a source cell stops all self charging");
        check(!RecipeUnlockRules.Allows(2, SpatialCatalog.CrateId) && RecipeUnlockRules.Allows(2, SpatialCatalog.CrateId, true),
            "Obtaining an ordinary supply crate is an additional requirement for seeing or crafting the microspace crate");
        var box = new SpatialPowerState();
        check(box.Multiplier == 0.9f && !box.Cell.Loaded, "An empty socket retains ten-percent reduction");
        box.Load(1000, true);
        check(box.Multiplier == 0 && box.Cell.Favourite, "Powered space crates reduce contents weight by 100 percent");
        box.Advance(20000, false);
        check(box.Energy == 1000, "Empty crates consume no battery energy");
        for (int second = 1; second <= 10000; second++)
        {
            box.Advance(1, true);
            check(second == 10000 ? box.Energy == 0 && box.Multiplier == 0.9f : box.Energy > 0 && box.Multiplier == 0,
                "A full installed cell runs for precisely ten thousand occupied seconds");
        }
        check(box.Cell.Loaded, "A depleted installed cell remains available for ejection");
        check(!box.Powered,"An exhausted installed card does not stop decay");
        var iconItem=new Item{id=SpatialCatalog.CrateId,condition=0.2f};
        var indicator=new InvButton{Item=iconItem};
        var iconState=MicroSpaceCrate.For(iconItem).State;
        foreach(float energy in new[]{1000f,123.375f,0f})
        {
            iconState.Load(energy,true);indicator.itemCond.fillAmount=0.8f;indicator.itemCond.color=0.3f;
            InventoryStateVisuals.Refresh(indicator);
            check(indicator.itemCond.fillAmount==0.8f&&indicator.itemCond.color==0.3f,
                "Microspace charge never overwrites the native container capacity indicator");
        }
        iconState.Clear();InventoryStateVisuals.Refresh(indicator);
        check(indicator.itemCond.fillAmount==0.8f&&!iconState.Powered,"Unpowered crates retain the native capacity indicator and provide no stasis");
        indicator.Item=new Item{id=SupplyCrateRules.OpenId};indicator.itemCond.fillAmount=0.42f;
        InventoryStateVisuals.Refresh(indicator);
        check(indicator.itemCond.fillAmount==0.42f,"Ordinary supply containers keep their original indicator");
        box.Load(123.375f, true); box.Advance(0.125, true);
        var data = box.Capture(); var restored = new SpatialPowerState();
        check(restored.Restore(data) && Math.Abs(restored.Energy - 123.3625) < 1e-8 && restored.Cell.Favourite,
            "Fractional energy and favourites survive a complete save roundtrip");
        var bad = (JObject)data.DeepClone(); bad["exactEnergy"] = double.NaN;
        double before = restored.Energy;
        check(!restored.Restore(bad) && restored.Energy == before, "A corrupt precise-energy payload cannot mutate a good state");
        restored.Advance(double.PositiveInfinity, true); restored.Advance(-1, true);
        check(restored.Energy == before, "Invalid elapsed times cannot charge or drain a cell");
        check(restored.ScanMode == GogglesScanMode.Full && restored.PowerActive && restored.ScanEnabled && restored.TerrainScanEnabled && restored.GogglesDrainRate == 1.0,
            "Tactical goggles scan mode must default to Full at 1/s drain");
        long scanRev = restored.Cell.Revision;
        restored.CycleScanMode();
        check(restored.ScanMode == GogglesScanMode.UnitsOnly && restored.PowerActive && restored.ScanEnabled && !restored.TerrainScanEnabled && restored.GogglesDrainRate == 0.8 && restored.Cell.Revision > scanRev,
            "First cycle must switch goggles to UnitsOnly at 0.8/s drain");
        var unitsSaved = restored.Capture();
        restored.CycleScanMode();
        check(restored.ScanMode == GogglesScanMode.ZoomOnly && restored.PowerActive && !restored.ScanEnabled && !restored.TerrainScanEnabled && restored.GogglesDrainRate == 0.1,
            "Second cycle must switch goggles to ZoomOnly at 0.1/s drain");
        var zoomSaved = restored.Capture();
        restored.CycleScanMode();
        check(restored.ScanMode == GogglesScanMode.Off && !restored.PowerActive && !restored.ScanEnabled && !restored.TerrainScanEnabled && restored.GogglesDrainRate == 0.0,
            "Third cycle must switch goggles to Off at 0/s drain");
        var offSaved = restored.Capture();
        restored.Clear();
        check(restored.ScanMode == GogglesScanMode.Off, "Ejecting battery must preserve scan mode");
        restored.Load(400, false);
        check(restored.ScanMode == GogglesScanMode.Off, "Loading battery must preserve scan mode");
        restored.CycleScanMode();
        check(restored.ScanMode == GogglesScanMode.Full, "Fourth cycle must wrap back to Full");
        var scanRestored = new SpatialPowerState();
        check(scanRestored.Restore(unitsSaved) && scanRestored.ScanMode == GogglesScanMode.UnitsOnly, "UnitsOnly mode must survive save roundtrip");
        check(scanRestored.Restore(zoomSaved) && scanRestored.ScanMode == GogglesScanMode.ZoomOnly, "ZoomOnly mode must survive save roundtrip");
        check(scanRestored.Restore(offSaved) && scanRestored.ScanMode == GogglesScanMode.Off, "Off mode must survive save roundtrip");
        var scanLegacy = (JObject)unitsSaved.DeepClone(); scanLegacy.Remove("scanMode"); scanLegacy["terrainScan"] = false;
        check(scanRestored.Restore(scanLegacy) && scanRestored.ScanMode == GogglesScanMode.UnitsOnly, "Legacy terrainScan=false saves must map to UnitsOnly");
        var scanBlank = (JObject)unitsSaved.DeepClone(); scanBlank.Remove("scanMode");
        check(scanRestored.Restore(scanBlank) && scanRestored.ScanMode == GogglesScanMode.Full, "Legacy spatial saves without scanMode must default to Full");
        var scanBad = (JObject)offSaved.DeepClone(); scanBad["scanMode"] = 4;
        check(!scanRestored.Restore(scanBad) && scanRestored.ScanMode == GogglesScanMode.Full, "Out-of-range scanMode must fail atomically");
        scanBad["scanMode"] = "off";
        check(!scanRestored.Restore(scanBad) && scanRestored.ScanMode == GogglesScanMode.Full, "Non-integer scanMode must fail atomically");
        foreach (float capacity in new[] { 50f, 100f, 300f, 1000f })
        {
            check(Math.Abs(SpatialChargeRules.Charge(0, capacity, 1) - 5.4 / capacity) < 1e-7,
                "Every native and Dragonbreath battery charges at four times native station energy per second");
            check(SpatialChargeRules.Charge(0, capacity, capacity / 5.4 + 0.001) == 1, "Charging clamps at full and never overfills");
        }
        check(SpatialChargeRules.Charge(0.2f, 0, 1) == 0.2f && SpatialChargeRules.Charge(0.2f, 1000, double.NaN) == 0.2f,
            "Invalid battery capacities and times do not corrupt condition");
        check(!RecipeUnlockRules.Allows(1, SpatialCatalog.ComponentId) && RecipeUnlockRules.Allows(2, SpatialCatalog.CrateId, true)
            && RecipeUnlockRules.Allows(2, SpatialCatalog.ChargerId), "Spatial recipes retain the per-player wrench unlock requirement");
        check(SpatialCatalog.MaterialCrateId == "dden.loongnova.material-storage-crate"
            && SpatialCatalog.MaterialCrateWeight == 2f && SpatialCatalog.MaterialCrateCapacity == 24f
            && SpatialCatalog.MaterialCrateEncumbranceMult == 0.5f && SpatialCatalog.MaterialCrateDecayMinutes == 720f
            && SpatialCatalog.MaterialCrateDecayInfo == 1 && !SpatialCatalog.IsDevice(SpatialCatalog.MaterialCrateId),
            "Material storage crate constants and battery-free status match specification");
        check(SpatialCatalog.MaterialCrateV2Id == "dden.loongnova.material-storage-crate-v2"
            && SpatialCatalog.MaterialCrateV2Weight == 2f && SpatialCatalog.MaterialCrateV2Capacity == 48f
            && SpatialCatalog.MaterialCrateV2EncumbranceMult == 0.05f && SpatialCatalog.MaterialCrateV2Armor == 0.2f
            && !SpatialCatalog.IsDevice(SpatialCatalog.MaterialCrateV2Id),
            "Material storage crate v2 constants and battery-free status match specification");
    }
    internal static void Inspect(AssemblyDefinition assembly, Action<bool, string> check)
    {
        var types = assembly.MainModule.Types;
        var pod = types.Single(t => t.Name == "PodSalvage");
        var consume = pod.Methods.Single(m => m.Name == "Consume").Body.Instructions;
        check(!consume.Any(i => i.Operand is MethodReference m && m.Name == "set_health"), "Pod reclamation never invokes native death/loot by setting zero health");
        foreach (string field in new[] { "itemsDropOnDestroy", "alwaysDrop", "guaranteedDropAmount", "dropChanceMultiplier" })
            check(consume.Any(i => i.Operand is FieldReference f && f.Name == field), "No-drop reclamation clears every native loot route");
        var podConsume = pod.Methods.Single(m => m.Name == "Consume").Body.Instructions;
        check(pod.Methods.Any(m => m.Name == "Sync")
            && podConsume.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "TogetherCompat" && m.Name == "TryDestroyNetworkObject"),
            "MP pod removal resolves and calls native entity destruction via TogetherCompat");
        var drill = types.Single(t => t.Name == "DrillPodSource").Methods.Single(m => m.Name == "Give").Body.Instructions;
        int removed = drill.ToList().FindIndex(i => i.Operand is MethodReference m && m.DeclaringType.Name == "PodSalvage" && m.Name == "Consume");
        int charged = drill.ToList().FindIndex(i => i.Operand is FieldReference f && f.Name == "condition" && i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld);
        check(removed >= 0 && charged > removed, "The drill pod is consumed before charging wrench durability or cases");
        var capsule = types.Single(t => t.Name == "CapsuleMembraneSource");
        var eligible = capsule.Methods.Single(m => m.Name == "Eligible").Body.Instructions;
        check(eligible.Any(i => i.Operand is string s && s == "dropcapsule")
            && eligible.Any(i => i.Operand is FieldReference f && f.Name == "isKeypad"), "Only the native keypad drop capsule is reclaimed");
        var device = types.Single(t => t.Name == "MicroSpaceCrate");
        check(device.Methods.Single(m => m.Name == "Settle").Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "SpatialChargeRules" && m.Name == "Charge"),
            "The real device settling path executes the tested charge formula");
        var display = device.Methods.Single(m => m.Name == "Refresh").Body.Instructions;
        check(display.Any(i => i.Operand as string == SpatialCatalog.CrateId)
            && display.Any(i => i.Operand is MethodReference m && m.Name == "get_Energy"),
            "Spatial containers derive native charge display from the separately persisted exact source energy");
        var patches = types.Single(t => t.Name == "SpatialPatches");
        check(patches.Methods.Single(m => m.Name == "Frozen").Body.Instructions.Any(i => i.Operand is string s && s == SpatialCatalog.MaterialCrateId)
            && patches.Methods.Single(m => m.Name == "Frozen").Body.Instructions.Any(i => i.Operand is string s && s == SpatialCatalog.MaterialCrateV2Id),
            "Spatial stasis recognizes contents inside both battery-free material storage crates v1 and v2");
        check(patches.Methods.Single(m => m.Name == "Decay").CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPriority")
            && patches.Methods.Single(m => m.Name == "Decay").Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "Frozen"),
            "A first-priority decay guard covers native MP's inlined decay as well as ordinary item decay");
        check(patches.Methods.Single(m => m.Name == "Inventory").Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "Loaded"),
            "A second cell is stored for charging after the source socket has been filled");
        check(patches.Methods.Single(m => m.Name == "EmptyCrate").Body.Instructions.Any(i => i.Operand is string s && s == SpatialCatalog.CrateId),
            "Only the spatial upgrade ingredient is restricted to an empty ordinary crate");
        var registration = types.Single(t => t.Name == "Registration");
        var baseRecipes = registration.Methods.Single(m => m.Name == "RegisterRecipes").Body.Instructions;
        var calls = baseRecipes.Where(i => i.Operand is MethodReference m && (m.Name == "AddRecipe" || m.Name == "RegisterSpatialRecipes")).ToList();
        check(calls.Count == 4 && ((MethodReference)calls.Last().Operand).Name == "RegisterSpatialRecipes",
            "New spatial recipes append after all seven original equipment recipes, retaining the original eighteen recipe indices");
        var spatialItems = registration.Methods.Single(m => m.Name == "RegisterSpatialItems").Body.Instructions;
        foreach (float weight in new[] { 0.01f, 0.1f, 2.4f, 1.5f })
            check(spatialItems.Any(i => i.Operand is float value && value == weight), "Spatial registration must retain the requested item weight: " + weight);
        check(!types.Single(t => t.Name == "SpatialTradePatches").Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.Name == "preference"),
            "Spatial items retain native sale preferences without late mutation");
        var notice = types.Single(t => t.Name == "EnergyCellNotice").Methods.Single(m => m.Name == "Display").Body.Instructions;
        check(notice.Any(i => i.Operand is string value && value == "watch") && notice.Any(i => i.Operand is MethodReference m && m.Name == "TalkDelayed"),
            "Low-energy installation errors must use the native electronic-watch Talker presentation");
        var language = LocaleChecks.Chinese(assembly);
        check(language.Value<string>("rechargerActivationNeed") == "龙源心量卡剩余能源不足\n无法启动内置力场", "Activation failure retains the exact two-line head notice");
        var recipes = registration.Methods.Single(m => m.Name == "RegisterSpatialRecipes").Body.Instructions.Concat(types.Single(t=>t.Name=="BalancedRecipes").NestedTypes.SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions));
        foreach (string id in new[] { SpatialCatalog.ComponentId, SpatialCatalog.CrateId, SpatialCatalog.ChargerId, "handcrank", "titaniumsheet", Registration.QuantumRegisterId, SupplyCrateRules.OpenId })
            check(recipes.Any(i => i.Operand is string s && s == id), "All requested spatial recipes and materials are present: " + id);
        var materialCrate = registration.Methods.Single(m => m.Name == "RegisterMaterialStorageCrate").Body.Instructions;
        check(materialCrate.Any(i => i.Operand is string s && s == "material-storage-crate.png")
            && materialCrate.Any(i => i.Operand is string s && s == "materialpouch"),
            "Material storage crate loads its copied materialpouch sprite and tag restriction");
        var materialRecipes = registration.Methods.Single(m => m.Name == "RegisterMaterialStorageRecipes").Body.Instructions;
        foreach (string id in new[] { SpatialCatalog.MaterialCrateId, "materialpouch", "dden.loongnova.heavy-engineering-component", "scrappanel", SpatialCatalog.MembraneId, DisposableSupplyRules.Id })
            check(materialRecipes.Any(i => i.Operand is string s && s == id), "Material storage crate recipe retains required id: " + id);
        var registerCalls = registration.Methods.Single(m => m.Name == "Register").Body.Instructions
            .Where(i => i.Operand is MethodReference m && (m.Name == "RegisterFluidRecipes" || m.Name == "RegisterMaterialStorageRecipes"))
            .Select(i => ((MethodReference)i.Operand).Name).ToList();
        check(registerCalls.Count == 2 && registerCalls[0] == "RegisterFluidRecipes" && registerCalls[1] == "RegisterMaterialStorageRecipes",
            "Material storage crate recipe appends after fluid recipes to preserve existing recipe indices");
        check(assembly.MainModule.Resources.Any(r => r.Name.EndsWith("material-storage-crate.png", StringComparison.OrdinalIgnoreCase)),
            "Compiled assembly embeds material-storage-crate.png sprite resource");
        var materialCrateV2 = registration.Methods.Single(m => m.Name == "RegisterMaterialStorageCrateV2").Body.Instructions;
        check(materialCrateV2.Any(i => i.Operand is string s && s == "material-storage-crate-v2.png")
            && materialCrateV2.Any(i => i.Operand is string s && s == "materialpouch")
            && materialCrateV2.Any(i => i.Operand is FieldReference f && f.Name == "wearableHitDurabilityLossMultiplier"),
            "Material storage crate v2 loads its copied sprite, tag restriction, and zero hit durability loss");
        var materialV2Recipes = registration.Methods.Single(m => m.Name == "RegisterMaterialStorageV2Recipes").Body.Instructions;
        foreach (string id in new[] { SpatialCatalog.MaterialCrateV2Id, "dden.loongnova.heavy-engineering-component", SpatialCatalog.ComponentId, "materialpouch", SupplyCrateRules.OpenId, "flexiglass" })
            check(materialV2Recipes.Any(i => i.Operand is string s && s == id), "Material storage crate v2 recipe retains required id: " + id);
        var v2Order = registration.Methods.Single(m => m.Name == "Register").Body.Instructions
            .Where(i => i.Operand is MethodReference m && (m.Name == "RegisterDroneRecipes" || m.Name == "RegisterMaterialStorageV2Recipes"))
            .Select(i => ((MethodReference)i.Operand).Name).ToList();
        check(v2Order.Count == 2 && v2Order[0] == "RegisterDroneRecipes" && v2Order[1] == "RegisterMaterialStorageV2Recipes",
            "Material storage crate v2 recipe appends after drone recipes to preserve existing recipe indices");
        check(assembly.MainModule.Resources.Any(r => r.Name.EndsWith("material-storage-crate-v2.png", StringComparison.OrdinalIgnoreCase)),
            "Compiled assembly embeds material-storage-crate-v2.png sprite resource");
        var pouchTags = registration.Methods.Single(m => m.Name == "MaterialPouchTagRestrictions").Body.Instructions;
        check(!pouchTags.Any(i => i.Operand is MethodReference m && m.Name == "RemoveAll")
            && pouchTags.Any(i => i.Operand is string s && s == "bullet"),
            "MaterialPouchTagRestrictions preserves vanilla bullet tag for small batteries and casings");
        var compatEnsure = types.Single(t => t.Name == "MaterialCrateCompat").Methods.Single(m => m.Name == "EnsureContainer").Body.Instructions;
        check(compatEnsure.Any(i => i.Operand is MethodReference m && m.Name == "MaterialPouchTagRestrictions"),
            "MaterialCrateCompat reuses vanilla materialpouch tag restrictions instead of hardcoding material-only");
        var save = types.Single(t => t.Name == "GunSaveProvider");
        check(save.Methods.Single(m => m.Name == "Capture").Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "SpatialPowerState" && m.Name == "Capture")
            && save.Methods.Single(m => m.Name == "Restore").Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "SpatialPowerState" && m.Name == "Restore"),
            "The actual CCL save provider persists and restores the installed source cell");
        using var game = AssemblyDefinition.ReadAssembly(GameFiles.Native);
        check(game.MainModule.Types.Single(t => t.Name == "BatteryRecharger").Methods.Single(m => m.Name == "Update").Body.Instructions.Any(i => i.Operand is float value && value == 1.35f),
            "The installed native station still uses the measured 1.35 energy per second baseline");
    }
}
