using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using DDEN.ModLoader;
using DDEN.ModManager;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;
using Mono.Cecil;

internal static class Program
{
    private static int _checks;

    private static void Check(bool cond, string message)
    {
        if (!cond) throw new Exception("FAIL: " + message);
        _checks++;
    }

    private static void Main()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "dden-mm-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            ManagerPaths.OverrideDataRoot = Path.Combine(tempRoot, "DDENCUmodM");
            TestZipLayoutsAndReplacement(tempRoot);
            TestHardlinkAndToggle(tempRoot);
            TestStaticConflicts(tempRoot);
            TestZipSlipRejected(tempRoot);
            TestTelemetryAndBridgeContract(tempRoot);
            TestExportAndPrivateSkinFiltering(tempRoot);
            TestPackageClassificationAndFullPackImport(tempRoot);
            TestTelemetryEventDeduplication();
            TestPortableStorageAndSettings(tempRoot);
            TestPresetStagingNewModsPinnedAndDeploy(tempRoot);
            TestPresetExportProfileRoundtrip(tempRoot);
            TestThemeScaleAndAppIcon(tempRoot);
            TestArcticLightTooltipPalette();
            TestHardlinkModeSwitchAndMirrorLibrary(tempRoot);
            TestExportTreeTwoStateCheckboxBehavior();
            TestPerFileIgnoreDuringImport(tempRoot);
            TestDuplicateReplacementDifferentFileAndFolderNames(tempRoot);
            TestDdenFullExportCompleteReplacement(tempRoot);
            TestWpfWindowInstantiationSmoke(tempRoot);
            Console.WriteLine($"PASS {_checks} mod manager & ModLoader telemetry checks (real Mono.Cecil/Zip/NTFS hardlinks + STA WPF UI smoke, no game launched)");
        }
        finally
        {
            ManagerPaths.OverrideDataRoot = null;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static void TestZipLayoutsAndReplacement(string root)
    {
        string game = CreateMockGame(root, "game-zip");

        // 1. Wrapped BepInEx archive + existing config preservation
        string cfgPath = Path.Combine(game, "BepInEx", "config", "sample.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(cfgPath)!);
        File.WriteAllText(cfgPath, "keep-user-setting=true");

        string modDll1 = CreatePluginDll(root, "SampleAlpha.dll", "com.test.alpha", "Alpha", "1.0.0",
            harmonyTargets: new[] { ("Body", "Update") });
        string zip1 = Path.Combine(root, "alpha.zip");
        BuildZip(zip1, z =>
        {
            AddFile(z, "pkg/BepInEx/plugins/AlphaPack/SampleAlpha.dll", File.ReadAllBytes(modDll1));
            AddText(z, "pkg/BepInEx/plugins/AlphaPack/assets/icon.png", "png");
            AddText(z, "pkg/BepInEx/config/sample.cfg", "overwrite-attempt=false");
        });
        var res1 = ZipModInstaller.InstallFromPath(game, zip1, DeployMode.StandardReplace);
        Check(res1.Success && res1.ConfigsPreserved == 1, "wrapped BepInEx zip installs and preserves existing config");
        Check(File.ReadAllText(cfgPath) == "keep-user-setting=true", "existing .cfg file content preserved");
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "AlphaPack", "SampleAlpha.dll")), "plugin installed into target folder");

        // 2. Folder-wrapped update with versioned outer folder replaces existing AlphaPack in-place
        string modDll2 = CreatePluginDll(root, "SampleAlpha_v2.dll", "com.test.alpha", "Alpha", "2.0.0");
        string zip2 = Path.Combine(root, "alpha-v2.zip");
        BuildZip(zip2, z =>
        {
            AddFile(z, "AlphaPack-v2.0/SampleAlpha.dll", File.ReadAllBytes(modDll2));
            AddText(z, "AlphaPack-v2.0/readme.txt", "v2");
        });
        var res2 = ZipModInstaller.InstallFromPath(game, zip2, DeployMode.StandardReplace);
        Check(res2.Success && res2.ReplacedExisting, "single-folder update detects existing GUID and replaces in-place");
        Check(!Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "AlphaPack-v2.0")),
            "in-place folder replacement does not create duplicate versioned folder");
        var scanned = ModScanner.ScanAll(game);
        Check(scanned.Count(m => m.Guid == "com.test.alpha") == 1 && scanned.Single(m => m.Guid == "com.test.alpha").Version == "2.0.0",
            "replaced plugin reflects updated version cleanly with zero duplicates");

        // 3. Loose DLL + assets archive
        string looseDll = CreatePluginDll(root, "LooseMod.dll", "com.test.loose", "Loose", "1.2.3");
        string zip3 = Path.Combine(root, "LoosePackage.zip");
        BuildZip(zip3, z =>
        {
            AddFile(z, "LooseMod.dll", File.ReadAllBytes(looseDll));
            AddText(z, "data/defs.json", "{}");
        });
        var res3 = ZipModInstaller.InstallFromPath(game, zip3, DeployMode.StandardReplace);
        Check(res3.Success && File.Exists(Path.Combine(game, "BepInEx", "plugins", "LoosePackage", "LooseMod.dll")),
            "loose DLL + assets archive installs cleanly under bundle folder");
    }

    private static void TestHardlinkAndToggle(string root)
    {
        string game = CreateMockGame(root, "game-hardlink");
        string dllA = CreatePluginDll(root, "PackA.dll", "com.test.packa", "PackA", "1.0.0");
        string dllB = CreatePluginDll(root, "PackB.dll", "com.test.packb", "PackB", "1.0.0");
        string dllC = CreatePluginDll(root, "PackC.dll", "com.test.packc", "PackC", "1.0.0");

        string zipA = Path.Combine(root, "PackA.zip");
        BuildZip(zipA, z =>
        {
            AddFile(z, "PackA/PackA.dll", File.ReadAllBytes(dllA));
            AddText(z, "PackA/tex.png", "tex");
        });
        var resA = ZipModInstaller.InstallFromPath(game, zipA, DeployMode.HardlinkLibrary);
        string activeDllA = Path.Combine(game, "BepInEx", "plugins", "PackA", "PackA.dll");
        string mirrorDllA = Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "PackA", "PackA.dll");
        Check(resA.Success && resA.UsedHardlinks
            && File.Exists(mirrorDllA)
            && HardlinkUtil.AreSameFile(activeDllA, mirrorDllA)
            && HardlinkUtil.GetLinkCount(activeDllA) >= 2,
            "hardlink mode mirrors 1:1 into DDENCUmodM\\library\\BepInEx\\ and creates real NTFS hardlink");

        // Multi-plugin directory (like DDEN/) exposes granular plugins
        string ddenDir = Path.Combine(game, "BepInEx", "plugins", "MultiSuite");
        Directory.CreateDirectory(ddenDir);
        File.Copy(dllB, Path.Combine(ddenDir, "PackB.dll"));
        File.Copy(dllC, Path.Combine(ddenDir, "PackC.dll"));

        // Legacy .dll.disabled
        string dllLegacy = CreatePluginDll(root, "LegacyDisabled.dll", "com.test.legacy", "LegacyMod", "1.0.0");
        File.Copy(dllLegacy, Path.Combine(game, "BepInEx", "plugins", "LegacyDisabled.dll.disabled"));

        var list = ModScanner.ScanAll(game);
        var packA = list.Single(m => m.Guid == "com.test.packa");
        var packB = list.Single(m => m.Guid == "com.test.packb");
        var legacy = list.Single(m => m.IsLegacyDisabledSuffix);

        Check(packA.IsFolderUnit && packA.Enabled, "single-plugin folder scanned as folder bundle");
        Check(!packB.IsFolderUnit && packB.Enabled, "multi-plugin folder exposes individual plugins");
        Check(!legacy.Enabled, "legacy .dll.disabled scanned as disabled");

        // Disable & re-enable bundle (moves to portable DDENCUmodM\disabled_mods)
        ModToggleService.SetEnabled(game, packA, false);
        Check(!Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "PackA"))
            && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "PackA", "PackA.dll")),
            "disabling bundle moves entire folder cleanly to DDENCUmodM\\disabled_mods");
        ModToggleService.SetEnabled(game, ModScanner.ScanAll(game).Single(m => m.Guid == "com.test.packa"), true);
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "PackA", "PackA.dll")),
            "re-enabling bundle restores original plugins path");

        // Disable single DLL from multi-plugin folder without moving siblings
        ModToggleService.SetEnabled(game, packB, false);
        Check(!File.Exists(Path.Combine(ddenDir, "PackB.dll"))
            && File.Exists(Path.Combine(ddenDir, "PackC.dll"))
            && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "MultiSuite", "PackB.dll")),
            "disabling one plugin inside multi-plugin folder leaves siblings active");

        // Legacy BepInEx\_disabled_mods compatibility check
        string legacyDisabledDll = CreatePluginDll(root, "LegacyMoved.dll", "com.test.legacymoved", "LegacyMoved", "1.0.0");
        string legacyFolder = Path.Combine(game, "BepInEx", "_disabled_mods", "plugins");
        Directory.CreateDirectory(legacyFolder);
        File.Copy(legacyDisabledDll, Path.Combine(legacyFolder, "LegacyMoved.dll"));
        var scannedLegacy = ModScanner.ScanAll(game).Single(m => m.Guid == "com.test.legacymoved");
        Check(!scannedLegacy.Enabled, "legacy BepInEx/_disabled_mods entry still detected as disabled");
        ModToggleService.SetEnabled(game, scannedLegacy, true);
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "LegacyMoved.dll")),
            "legacy BepInEx/_disabled_mods entry re-enables cleanly to active plugins");

        // Enable legacy .dll.disabled
        ModToggleService.SetEnabled(game, legacy, true);
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "LegacyDisabled.dll")),
            "enabling legacy .dll.disabled strips suffix");
    }

    private static void TestStaticConflicts(string root)
    {
        string game = CreateMockGame(root, "game-conflicts");
        string plugins = Path.Combine(game, "BepInEx", "plugins");
        Directory.CreateDirectory(plugins);

        File.Copy(CreatePluginDll(root, "Together.dll", "CasualtiesMP", "Together", "5.5.8",
            harmonyTargets: new[] { ("Item", "Update") }), Path.Combine(plugins, "CasualtiesMP.dll"));
        File.Copy(CreatePluginDll(root, "CpuAdv.dll", "com.local.cpuoptimizationadv", "CpuOptimizationAdv", "1.0.15",
            harmonyTargets: new[] { ("Item", "Update") }), Path.Combine(plugins, "CpuOptimizationAdv.dll"));
        File.Copy(CreatePluginDll(root, "NeedsCore.dll", "com.test.child", "ChildMod", "1.0.0",
            hardDeps: new[] { "com.missing.core" }), Path.Combine(plugins, "NeedsCore.dll"));
        File.Copy(CreatePluginDll(root, "Dup1.dll", "com.test.dup", "DupOne", "1.0.0"), Path.Combine(plugins, "DupOne.dll"));
        File.Copy(CreatePluginDll(root, "Dup2.dll", "com.test.dup", "DupTwo", "1.0.0"), Path.Combine(plugins, "DupTwo.dll"));

        var mods = ModScanner.ScanAll(game);
        var issues = StaticConflictAnalyzer.Analyze(mods);

        Check(issues.Any(i => i.Code == "DUP_GUID"), "detects duplicate plugin GUID");
        Check(issues.Any(i => i.Code == "MISSING_DEP"), "detects missing hard dependency");
        Check(issues.Any(i => i.Code == "DUP_CPUADV"), "detects Together 5.5.8 + standalone CpuOptimizationAdv conflict");
        Check(issues.Any(i => i.Code == "HARMONY_OVERLAP" && i.Title.Contains("Item.Update", StringComparison.Ordinal)),
            "detects static Harmony target overlap across plugins");
    }

    private static void TestZipSlipRejected(string root)
    {
        string game = CreateMockGame(root, "game-zipslip");
        string evilZip = Path.Combine(root, "evil.zip");
        BuildZip(evilZip, z => AddText(z, "../../escaped.dll", "nope"));
        var res = ZipModInstaller.InstallFromPath(game, evilZip, DeployMode.StandardReplace);
        Check(!res.Success && res.Message.Contains("Zip-Slip", StringComparison.OrdinalIgnoreCase),
            "rejects Zip-Slip traversal entries safely");
    }

    private static void TestTelemetryAndBridgeContract(string root)
    {
        string game = CreateMockGame(root, "game-telemetry");
        Check(LoaderTelemetry.ComputePipeName(game) == ModLoaderBridge.ComputePipeName(game + "\\"),
            "ModLoader and ModManager compute identical deterministic pipe name");

        Check(LoaderTelemetry.ClassifyOverlapRisk(2, 0, 2) == "high"
            && LoaderTelemetry.ClassifyOverlapRisk(0, 1, 2) == "medium"
            && LoaderTelemetry.ClassifyOverlapRisk(0, 0, 2) == "info",
            "overlap risk classification prioritizes prefix/transpiler collisions");

        LoadingProgress.Start(false);
        LoadingProgress.BeginPlugins(2);
        LoadingProgress.BeginPlugin("Together 5.5.8");
        LoadingProgress.CompletePlugin("Together 5.5.8");
        LoaderTelemetry.RecordEvent("Error", "Together", "patch_fail", "Failed to patch ScarfPhysics");
        LoaderTelemetry.UpdateRuntimeOverlaps(new List<RuntimeOverlapEntry>
        {
            new RuntimeOverlapEntry
            {
                Target = "Item.Update()",
                Owners = new[] { "CasualtiesMP", "com.test.other" },
                Prefixes = 2,
                Postfixes = 1,
                Transpilers = 0,
                Risk = LoaderTelemetry.ClassifyOverlapRisk(2, 0, 2)
            }
        });

        string json = LoaderTelemetry.SerializeSnapshot();
        var decoded = JsonSerializer.Deserialize<TelemetrySnapshot>(json);
        Check(decoded != null && decoded.Completed == 1 && decoded.Total == 2
            && decoded.PluginTimings.Any(t => t.Name == "Together 5.5.8")
            && decoded.RuntimeEvents.Any(e => e.Category == "patch_fail")
            && decoded.RuntimeOverlaps.Any(o => o.Target == "Item.Update()" && o.Risk == "high"),
            "cross-process JSON schema roundtrips cleanly between ModLoader and ModManager");

        // Embedded ModLoader inspection
        Check(ModLoaderBridge.HasEmbeddedModLoader(), "DDEN.ModLoader.dll is embedded as resource in DDEN.ModManager");
        var deploy = ModLoaderBridge.InstallOrUpdateEmbeddedModLoader(game);
        var info = ModLoaderBridge.InspectModLoader(game);
        Check(deploy.Success && info.Installed && info.UpToDate,
            "embedded DDEN.ModLoader.dll deploys and verifies SHA256 match");
    }

    private static void TestExportAndPrivateSkinFiltering(string root)
    {
        string game = CreateMockGame(root, "game-export");
        File.WriteAllText(Path.Combine(game, "winhttp.dll"), "doorstop");
        File.WriteAllText(Path.Combine(game, "doorstop_config.ini"), "[General]\nenabled=true");
        File.WriteAllText(Path.Combine(game, ".doorstop_version"), "4.0");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "core"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "core", "BepInEx.dll"), "core");
        File.WriteAllText(Path.Combine(game, "BepInEx", "patchers", "DDEN.ModLoader.dll"), "patcher");

        string modDll = CreatePluginDll(root, "ModA.dll", "com.test.moda", "ModA", "1.0.0");
        string modDir = Path.Combine(game, "BepInEx", "plugins", "ModA");
        Directory.CreateDirectory(modDir);
        File.Copy(modDll, Path.Combine(modDir, "ModA.dll"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "plugins", "Old.dll.noload"), "disabled-legacy");

        string pubSkinDir = Path.Combine(game, "BepInEx", "plugins", "CustomSprites", "PublicSkin");
        string privSkinDir = Path.Combine(game, "BepInEx", "plugins", "CustomSprites", "PrivateSkin");
        Directory.CreateDirectory(pubSkinDir);
        Directory.CreateDirectory(privSkinDir);
        File.WriteAllText(Path.Combine(pubSkinDir, "body.png"), "pub-png");
        File.WriteAllText(Path.Combine(privSkinDir, "body.png"), "priv-png");

        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "config"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "config", "BepInEx.cfg"), "cfg=1");
        Directory.CreateDirectory(Path.Combine(game, "CasualtiesUnknown_Data", "Lang"));
        File.WriteAllText(Path.Combine(game, "CasualtiesUnknown_Data", "Lang", "zh-CN.json"), "{\"hello\":\"你好\"}");

        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "cache"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "cache", "skip.tmp"), "tmp");
        File.WriteAllText(Path.Combine(game, "BepInEx", "LogOutput.log"), "log");

        var tree = ModPackExporter.BuildExportTree(game, ExportPreset.FullPack);
        Check(tree.Any(r => r.Category == "Doorstop")
            && tree.Any(r => r.Category == "BepInExCore")
            && tree.Any(r => r.Category == "Plugins")
            && tree.Any(r => r.Category == "Lang"),
            "export tree includes Doorstop, Core, Plugins, and Lang sections");

        var preSelected = ModPackExporter.CollectSelectedFiles(tree);
        Check(!preSelected.Any(f => f.RelativePath.Contains("cache/") || f.RelativePath.Contains("LogOutput.log")),
            "export tree excludes cache and LogOutput.log automatically");
        Check(!preSelected.Any(f => f.RelativePath.EndsWith("Old.dll.noload", StringComparison.OrdinalIgnoreCase)),
            "export tree leaves .noload disabled files unchecked by default");

        // Uncheck PrivateSkin only
        ModPackExporter.SetCategoryOrPathChecked(tree, "BepInEx/plugins/CustomSprites/PrivateSkin", false);
        string exportZip = Path.Combine(root, "exported-full.zip");
        var expRes = ModPackExporter.ExportToZip(game, tree, exportZip, ExportPreset.FullPack, writeManifest: true, note: "no private skin");
        Check(expRes.Success && File.Exists(exportZip), "ExportToZip creates full package archive");

        using (var zip = ZipFile.OpenRead(exportZip))
        {
            var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Check(names.Contains("winhttp.dll")
                && names.Contains("BepInEx/core/BepInEx.dll")
                && names.Contains("BepInEx/plugins/ModA/ModA.dll")
                && names.Contains("BepInEx/plugins/CustomSprites/PublicSkin/body.png")
                && names.Contains("CasualtiesUnknown_Data/Lang/zh-CN.json")
                && names.Contains(ModPackExporter.ManifestRelPath),
                "exported zip preserves exact unzip-to-game-root layout with manifest");
            Check(!names.Contains("BepInEx/plugins/CustomSprites/PrivateSkin/body.png")
                && !names.Contains("BepInEx/plugins/Old.dll.noload")
                && !names.Contains("BepInEx/LogOutput.log"),
                "unchecked private skin, .noload, and logs are excluded from exported zip");
        }
    }

    private static void TestPackageClassificationAndFullPackImport(string root)
    {
        string targetGame = CreateMockGame(root, "game-import-target");
        string singleDll = CreatePluginDll(root, "SoloPlugin.dll", "com.test.solo", "SoloPlugin", "1.0.0");
        string modTwoDll = CreatePluginDll(root, "SecondPlugin.dll", "com.test.second", "SecondPlugin", "1.1.0");

        // 1. Single bare DLL
        var insDll = ZipModInstaller.InspectPackage(targetGame, singleDll);
        Check(insDll.Success && insDll.Kind == PackageKind.SingleDll, "classifies standalone .dll as SingleDll");

        // 2. Single mod zip
        string zipSingleMod = Path.Combine(root, "single-mod.zip");
        BuildZip(zipSingleMod, z => AddFile(z, "SoloPack/SoloPlugin.dll", File.ReadAllBytes(singleDll)));
        var insSingle = ZipModInstaller.InspectPackage(targetGame, zipSingleMod);
        Check(insSingle.Success && insSingle.Kind == PackageKind.SingleModArchive, "classifies single-plugin zip as SingleModArchive");

        // 3. Multi-mod bundle
        string zipMulti = Path.Combine(root, "multi-mod.zip");
        BuildZip(zipMulti, z =>
        {
            AddFile(z, "BepInEx/plugins/SoloPlugin.dll", File.ReadAllBytes(singleDll));
            AddFile(z, "BepInEx/plugins/SecondPlugin.dll", File.ReadAllBytes(modTwoDll));
        });
        var insMulti = ZipModInstaller.InspectPackage(targetGame, zipMulti);
        Check(insMulti.Success && insMulti.Kind == PackageKind.MultiModBundle, "classifies multi-plugin archive as MultiModBundle");

        // 4. Language pack
        string zipLang = Path.Combine(root, "lang-only.zip");
        BuildZip(zipLang, z => AddText(z, "Lang/zh-CN.json", "{\"k\":\"v\"}"));
        var insLang = ZipModInstaller.InspectPackage(targetGame, zipLang);
        Check(insLang.Success && insLang.Kind == PackageKind.LanguagePack
            && insLang.Mappings.Any(m => m.TargetRelPath == "CasualtiesUnknown_Data/Lang/zh-CN.json"),
            "classifies Lang/ archive as LanguagePack and maps to CasualtiesUnknown_Data/Lang/");

        // 5. Asset/skin pack
        string zipSkin = Path.Combine(root, "skin-only.zip");
        BuildZip(zipSkin, z => AddText(z, "CustomSprites/MySkin/head.png", "png"));
        var insSkin = ZipModInstaller.InspectPackage(targetGame, zipSkin);
        Check(insSkin.Success && insSkin.Kind == PackageKind.AssetPack
            && insSkin.Mappings.Any(m => m.TargetRelPath == "BepInEx/plugins/CustomSprites/MySkin/head.png"),
            "classifies CustomSprites archive as AssetPack");

        // 6. Exported full pack AND wrapped third-party full pack
        string exportedZip = Path.Combine(root, "exported-full.zip");
        var insExported = ZipModInstaller.InspectPackage(targetGame, exportedZip);
        Check(insExported.Success && insExported.Kind == PackageKind.FullBepInExPack && insExported.HasManifest
            && insExported.ContainsDoorstopRoot && insExported.ContainsBepInExCore && insExported.ContainsLanguageFiles,
            "classifies DDEN exported package as FullBepInExPack with manifest");

        string thirdPartyFull = Path.Combine(root, "thirdparty-full.zip");
        BuildZip(thirdPartyFull, z =>
        {
            AddText(z, "PackRoot/winhttp.dll", "doorstop");
            AddText(z, "PackRoot/BepInEx/core/BepInEx.dll", "core");
            AddFile(z, "PackRoot/BepInEx/plugins/SoloPlugin.dll", File.ReadAllBytes(singleDll));
        });
        var insThird = ZipModInstaller.InspectPackage(targetGame, thirdPartyFull);
        Check(insThird.Success && insThird.Kind == PackageKind.FullBepInExPack && !insThird.HasManifest,
            "classifies wrapped BepInEx core + Doorstop archive without manifest as FullBepInExPack");

        // Deploy exported full pack cleanly into clean targetGame (excluding .dden-pack.json metadata)
        var installFull = ZipModInstaller.InstallFromPath(targetGame, exportedZip, new InstallOptions());
        Check(installFull.Success
            && File.Exists(Path.Combine(targetGame, "winhttp.dll"))
            && File.Exists(Path.Combine(targetGame, "BepInEx", "core", "BepInEx.dll"))
            && File.Exists(Path.Combine(targetGame, "BepInEx", "plugins", "ModA", "ModA.dll"))
            && File.Exists(Path.Combine(targetGame, "CasualtiesUnknown_Data", "Lang", "zh-CN.json"))
            && !File.Exists(Path.Combine(targetGame, "BepInEx", ".dden-pack.json")),
            "full pack imports Doorstop, Core, Plugins, and Lang while omitting .dden-pack.json metadata");

        // Selective install skipping core & preserving config
        string cfgFile = Path.Combine(targetGame, "BepInEx", "config", "BepInEx.cfg");
        File.WriteAllText(cfgFile, "user-custom=keep");
        File.Delete(Path.Combine(targetGame, "winhttp.dll"));
        var selective = ZipModInstaller.InstallFromPath(targetGame, exportedZip, new InstallOptions
        {
            IncludeBepInExCoreAndDoorstop = false,
            OverwriteExistingConfigs = false
        });
        Check(selective.Success && !File.Exists(Path.Combine(targetGame, "winhttp.dll"))
            && File.ReadAllText(cfgFile) == "user-custom=keep",
            "selective import skips unchecked Doorstop/Core and preserves existing config");
    }

    private static void TestTelemetryEventDeduplication()
    {
        for (int i = 0; i < 10; i++)
            LoaderTelemetry.RecordEvent("Warning", "HarmonyX", "missing_member", "Duplicate warning message for ResetHealth");

        string json = LoaderTelemetry.SerializeSnapshot();
        var decoded = JsonSerializer.Deserialize<TelemetrySnapshot>(json);
        var matches = decoded?.RuntimeEvents.Where(e => e.Message == "Duplicate warning message for ResetHealth").ToList();
        Check(matches != null && matches.Count == 1 && matches[0].Count == 10,
            "LoaderTelemetry collapses identical runtime events into single row with incremented count");
    }

    private static void TestPortableStorageAndSettings(string root)
    {
        var s = new ManagerSettings
        {
            GameRoot = Path.Combine(root, "fake-game"),
            EnableRuntimeMonitoring = false,
            EventMonitorMode = EventMonitorMode.ErrorsOnly,
            MonitorHarmonyOverlaps = false
        };
        SettingsStore.Save(s);
        Check(File.Exists(Path.Combine(ManagerPaths.DataRoot, "settings.json")),
            "settings.json saves inside DDENCUmodM data folder");

        var loaded = SettingsStore.Load();
        Check(!loaded.EnableRuntimeMonitoring
            && loaded.EventMonitorMode == EventMonitorMode.ErrorsOnly
            && !loaded.MonitorHarmonyOverlaps,
            "monitor switches roundtrip cleanly via DDENCUmodM\\settings.json");
    }

    private static void TestPresetStagingNewModsPinnedAndDeploy(string root)
    {
        string isolatedData = Path.Combine(root, "DDENCUmodM-preset");
        string prev = ManagerPaths.OverrideDataRoot;
        ManagerPaths.OverrideDataRoot = isolatedData;
        try
        {
            string game = CreateMockGame(root, "game-presets");
            string plugins = Path.Combine(game, "BepInEx", "plugins");
            File.Copy(CreatePluginDll(root, "ModAlpha.dll", "com.preset.alpha", "ModAlpha", "1.0.0"), Path.Combine(plugins, "ModAlpha.dll"));
            File.Copy(CreatePluginDll(root, "ModBeta.dll", "com.preset.beta", "ModBeta", "1.0.0"), Path.Combine(plugins, "ModBeta.dll"));

            var initialMods = ModScanner.ScanAll(game);
            ModToggleService.SetEnabled(game, initialMods.Single(m => m.Guid == "com.preset.beta"), false);
            var baselineMods = ModScanner.ScanAll(game);
            var presetA = PresetStore.CreateFromCurrent("联机预设", "仅启用 Alpha", baselineMods);

            var store = new PresetStoreData();
            store.Presets.Add(presetA);
            PresetStore.Save(store);
            Check(File.Exists(Path.Combine(isolatedData, "presets.json")), "presets.json persists inside DDENCUmodM");

            // Install brand-new ModGamma after presetA was saved
            File.Copy(CreatePluginDll(root, "ModGamma.dll", "com.preset.gamma", "ModGamma", "1.0.0"), Path.Combine(plugins, "ModGamma.dll"));
            var scannedAfterNew = ModScanner.ScanAll(game);

            // Stage presetA -> must NOT touch disk yet, must detect ModGamma as newly installed & default OFF
            var plan = PresetStore.ComputePresetStage(presetA, scannedAfterNew);
            string gammaKey = scannedAfterNew.Single(m => m.Guid == "com.preset.gamma").Key;
            Check(plan.NewlyInstalledKeys.Contains(gammaKey)
                && plan.StagedStates[gammaKey] == false
                && File.Exists(Path.Combine(plugins, "ModGamma.dll")),
                "preset switch stages newly installed mod as disabled by default without mutating disk before deploy");
            Check(plan.ToDisableCount == 1 && plan.ToEnableCount == 0,
                "preset diff accurately counts pending disable of newly installed mod");

            // Deploy staged plan -> moves ModGamma to DDENCUmodM\disabled_mods and updates KnownModKeys
            var deploy = PresetStore.DeployStagedPlan(game, scannedAfterNew, plan.StagedStates, presetA);
            Check(deploy.Success && deploy.DisabledCount == 1
                && !File.Exists(Path.Combine(plugins, "ModGamma.dll"))
                && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "ModGamma.dll")),
                "deploying staged preset moves newly installed mod into DDENCUmodM\\disabled_mods");

            var afterDeployPlan = PresetStore.ComputePresetStage(presetA, ModScanner.ScanAll(game));
            Check(afterDeployPlan.NewlyInstalledKeys.Count == 0 && afterDeployPlan.ToEnableCount == 0 && afterDeployPlan.ToDisableCount == 0,
                "deployed preset records baseline KnownModKeys so deployed mods are no longer flagged as new");
        }
        finally
        {
            ManagerPaths.OverrideDataRoot = prev;
        }
    }

    private static void TestPresetExportProfileRoundtrip(string root)
    {
        string game = CreateMockGame(root, "game-export-profile");
        File.Copy(CreatePluginDll(root, "CoreMod.dll", "com.exp.core", "CoreMod", "1.0.0"),
            Path.Combine(game, "BepInEx", "plugins", "CoreMod.dll"));
        string privSkinDir = Path.Combine(game, "BepInEx", "plugins", "CustomSprites", "MyPrivateSkin");
        string pubSkinDir = Path.Combine(game, "BepInEx", "plugins", "CustomSprites", "SharedSkin");
        Directory.CreateDirectory(privSkinDir);
        Directory.CreateDirectory(pubSkinDir);
        File.WriteAllText(Path.Combine(privSkinDir, "body.png"), "priv");
        File.WriteAllText(Path.Combine(pubSkinDir, "body.png"), "pub");
        Directory.CreateDirectory(Path.Combine(game, "CasualtiesUnknown_Data", "Lang"));
        File.WriteAllText(Path.Combine(game, "CasualtiesUnknown_Data", "Lang", "zh-CN.json"), "{}");

        // Build export tree, uncheck only MyPrivateSkin, and capture profile
        var tree1 = ModPackExporter.BuildExportTree(game, ExportPreset.FullPack);
        ModPackExporter.SetCategoryOrPathChecked(tree1, "BepInEx/plugins/CustomSprites/MyPrivateSkin", false);
        var profile = ModPackExporter.CaptureExportProfile(tree1, ExportPreset.FullPack, writeManifest: true, note: "shared");

        var store = new PresetStoreData();
        store.Presets.Add(new ModPreset { Id = "p1", Name = "ExportPreset", ExportProfile = profile });
        PresetStore.Save(store);

        // Add a brand-new plugin later, reload preset, rebuild tree, apply saved profile
        File.Copy(CreatePluginDll(root, "AddedLater.dll", "com.exp.added", "AddedLater", "1.0.0"),
            Path.Combine(game, "BepInEx", "plugins", "AddedLater.dll"));

        var reloadedProfile = PresetStore.Load().Presets.Single(p => p.Id == "p1").ExportProfile!;
        var tree2 = ModPackExporter.BuildExportTree(game, reloadedProfile.PresetType);
        ModPackExporter.ApplyExportProfile(tree2, reloadedProfile);

        var selected = ModPackExporter.CollectSelectedFiles(tree2).Select(f => f.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Check(!selected.Contains("BepInEx/plugins/CustomSprites/MyPrivateSkin/body.png")
            && selected.Contains("BepInEx/plugins/CustomSprites/SharedSkin/body.png")
            && selected.Contains("BepInEx/plugins/AddedLater.dll")
            && selected.Contains("CasualtiesUnknown_Data/Lang/zh-CN.json"),
            "saved export profile remembers excluded private skin across reloads while automatically including new plugins");
    }

    private static void TestThemeScaleAndAppIcon(string root)
    {
        var prev = ManagerPaths.OverrideDataRoot;
        ManagerPaths.OverrideDataRoot = Path.Combine(root, "DDENCUmodM-theme");
        try
        {
            var s = new ManagerSettings { Theme = AppTheme.DeepCaveAmber, UiScalePercent = 125 };
            SettingsStore.Save(s);
            var loaded = SettingsStore.Load();
            Check(loaded.Theme == AppTheme.DeepCaveAmber && loaded.UiScalePercent == 125,
                "AppTheme and UiScalePercent roundtrip cleanly via settings.json");

            var accents = Enum.GetValues<AppTheme>()
                .Select(t => ThemeManager.GetPalette(t).AccentCyan)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            Check(accents == 4, "all 4 AppTheme palettes expose distinct accent colors");
            Check(ThemeManager.ClampScalePercent(50) == 75
                && ThemeManager.ClampScalePercent(250) == 175
                && ThemeManager.ClampScalePercent(125) == 125,
                "ClampScalePercent clamps bounds cleanly");

            string icoPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "DDEN.ExAPP", "DDEN.ModManager", "Assets", "app.ico"));
            if (!File.Exists(icoPath))
                icoPath = @"L:\github\game\CUmod\src\DDEN.ExAPP\DDEN.ModManager\Assets\app.ico";
            Check(File.Exists(icoPath), "vector-rendered app.ico exists");

            byte[] bytes = File.ReadAllBytes(icoPath);
            Check(bytes.Length > 4096 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0,
                "app.ico contains valid ICO header");
            int count = bytes[4] | (bytes[5] << 8);
            bool has256 = false;
            for (int i = 0; i < count; i++)
            {
                int entryOff = 6 + i * 16;
                if (bytes[entryOff] == 0 && bytes[entryOff + 1] == 0) has256 = true;
            }
            Check(count >= 5 && has256, "app.ico packs >= 5 resolutions including 256x256 PNG frame");
        }
        finally
        {
            ManagerPaths.OverrideDataRoot = prev;
        }
    }

    private static void TestWpfWindowInstantiationSmoke(string root)
    {
        string prev = ManagerPaths.OverrideDataRoot;
        string wpfData = Path.Combine(root, "DDENCUmodM-wpf");
        ManagerPaths.OverrideDataRoot = wpfData;
        string mockGame = CreateMockGame(root, "game-wpf-smoke");
        // Seed duplicate GUIDs (active + disabled + second active copy) to verify MainWindow never throws ArgumentException
        string core1 = CreatePluginDll(root, "CUCoreLib.dll", "net.cucorelib", "CUCoreLib", "1.2.0");
        File.Copy(core1, Path.Combine(mockGame, "BepInEx", "plugins", "CUCoreLib.dll"));
        File.Copy(core1, Path.Combine(mockGame, "BepInEx", "plugins", "CUCoreLib_copy.dll"));
        string legacyDis = Path.Combine(mockGame, "BepInEx", "_disabled_mods", "plugins");
        Directory.CreateDirectory(legacyDis);
        File.Copy(core1, Path.Combine(legacyDis, "CUCoreLib.dll"));
        SettingsStore.Save(new ManagerSettings
        {
            GameRoot = mockGame,
            Theme = AppTheme.TacticalCyan,
            UiScalePercent = 125,
            EnableRuntimeMonitoring = true,
            MonitorHarmonyOverlaps = true
        });

        Exception caught = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var dict = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/DDEN.ModManager;component/Theme/SciFiTheme.xaml", UriKind.Absolute)
                };
                app.Resources.MergedDictionaries.Add(dict);

                foreach (var theme in Enum.GetValues<AppTheme>())
                    ThemeManager.ApplyTheme(theme, app.Resources);
                ThemeManager.ApplyTheme(AppTheme.ArcticLight, app.Resources);
                ThemeManager.ApplyScale(125, app.Resources);

                var main = new MainWindow();
                main.Close();

                var exportDlg = new ExportDialog(mockGame);
                exportDlg.Close();

                var importDlg = new ImportPreviewDialog(new[]
                {
                    new PackageInspectionResult
                    {
                        Success = true,
                        PackageName = "SmokePack.zip",
                        Kind = PackageKind.FullBepInExPack,
                        LayoutDescription = "标准 BepInEx",
                        TotalFileCount = 1,
                        TotalBytes = 512,
                        Mappings = new List<PlannedFileMapping>
                        {
                            new() { TargetRelPath = "BepInEx/plugins/Smoke.dll", Category = "Plugins", SizeBytes = 512 }
                        }
                    }
                }, DeployMode.StandardReplace);
                importDlg.Close();

                var presetDlg = new PresetManagerDialog(
                    new PresetStoreData(),
                    new List<ModEntry>(),
                    new Dictionary<string, bool>(),
                    "");
                presetDlg.Close();

                app.Shutdown();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        ManagerPaths.OverrideDataRoot = prev;
        Check(caught == null, "STA WPF instantiation smoke test succeeded cleanly: " + caught);
    }

    private static void TestArcticLightTooltipPalette()
    {
        var light = ThemeManager.GetPalette(AppTheme.ArcticLight);
        var dark = ThemeManager.GetPalette(AppTheme.TacticalCyan);
        Check(light.BgTooltip.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase)
            && light.FgTooltip.Equals("#0F172A", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(light.BgTooltip, dark.BgTooltip, StringComparison.OrdinalIgnoreCase),
            "ArcticLight uses crisp white tooltip surface with dark high-contrast text");
    }

    private static void TestHardlinkModeSwitchAndMirrorLibrary(string root)
    {
        string prev = ManagerPaths.OverrideDataRoot;
        string dataRoot = Path.Combine(root, "DDENCUmodM-mirror");
        ManagerPaths.OverrideDataRoot = dataRoot;
        try
        {
            string game = CreateMockGame(root, "game-mirror");
            string subModDir = Path.Combine(game, "BepInEx", "plugins", "SkinPack", "Nested");
            Directory.CreateDirectory(subModDir);
            string mod1Dll = Path.Combine(game, "BepInEx", "plugins", "SkinPack", "SkinMod.dll");
            File.Copy(CreatePluginDll(root, "SkinMod.dll", "com.mirror.skin", "SkinMod", "1.0.0"), mod1Dll);
            File.WriteAllText(Path.Combine(subModDir, "body.png"), "png-bytes");

            string soloDll = Path.Combine(game, "BepInEx", "plugins", "SoloMod.dll");
            File.Copy(CreatePluginDll(root, "SoloMod.dll", "com.mirror.solo", "SoloMod", "1.0.0"), soloDll);

            string patcherDll = Path.Combine(game, "BepInEx", "patchers", "PrePatcher.dll");
            File.WriteAllText(patcherDll, "patcher-bin");

            // Disabled mod already stored in DDENCUmodM\disabled_mods before switching
            string disabledSub = Path.Combine(ManagerPaths.DisabledModsRoot, "plugins");
            Directory.CreateDirectory(disabledSub);
            File.Copy(CreatePluginDll(root, "OffMod.dll", "com.mirror.off", "OffMod", "1.0.0"), Path.Combine(disabledSub, "OffMod.dll"));

            // Switch Standard -> HardlinkLibrary
            var toHardlink = HardlinkLibraryService.SwitchMode(game, DeployMode.HardlinkLibrary);
            string libSkinDll = Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "SkinPack", "SkinMod.dll");
            string libSkinPng = Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "SkinPack", "Nested", "body.png");
            string libPatcher = Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "patchers", "PrePatcher.dll");
            string libOff = Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "OffMod.dll");

            Check(toHardlink.Success && toHardlink.MirroredFiles == 4 && toHardlink.HardlinkedFiles == 4
                && File.Exists(libSkinDll) && File.Exists(libSkinPng) && File.Exists(libPatcher) && File.Exists(libOff),
                "SwitchMode(HardlinkLibrary) creates full 1:1 BepInEx directory mirror and archives disabled mods");
            Check(HardlinkUtil.AreSameFile(mod1Dll, libSkinDll)
                && HardlinkUtil.AreSameFile(Path.Combine(subModDir, "body.png"), libSkinPng)
                && HardlinkUtil.GetLinkCount(mod1Dll) >= 2,
                "active game files and DDENCUmodM\\library\\BepInEx files share real NTFS hardlink identity");
            Check(!File.Exists(Path.Combine(game, "BepInEx", "plugins", "OffMod.dll")),
                "disabled mod stays unlinked from game folder in mirror library");

            // Toggle SkinPack OFF -> ON in HardlinkLibrary mode
            var list1 = ModScanner.ScanAll(game);
            var skinEntry = list1.Single(m => m.Guid == "com.mirror.skin");
            var offEntry = list1.Single(m => m.Guid == "com.mirror.off");
            Check(skinEntry.Enabled && skinEntry.IsHardlinked && !offEntry.Enabled,
                "ModScanner reports hardlink active mod and unlinked disabled mirror mod accurately");

            ModToggleService.SetEnabled(game, skinEntry, false, DeployMode.HardlinkLibrary);
            Check(!File.Exists(mod1Dll) && !File.Exists(Path.Combine(subModDir, "body.png"))
                && File.Exists(libSkinDll) && File.Exists(libSkinPng),
                "disabling folder mod in HardlinkLibrary unlinks game copy while keeping mirror intact");

            var list2 = ModScanner.ScanAll(game);
            var skinDisabled = list2.Single(m => m.Guid == "com.mirror.skin");
            Check(!skinDisabled.Enabled && skinDisabled.IsFolderUnit,
                "unlinked mirror folder mod remains visible as disabled bundle in ModScanner");

            ModToggleService.SetEnabled(game, skinDisabled, true, DeployMode.HardlinkLibrary);
            Check(File.Exists(mod1Dll) && File.Exists(Path.Combine(subModDir, "body.png"))
                && HardlinkUtil.AreSameFile(mod1Dll, libSkinDll),
                "re-enabling folder mod in HardlinkLibrary restores all asset/plugin hardlinks");

            // Delete SoloMod -> removes both game link and library mirror
            var soloEntry = ModScanner.ScanAll(game).Single(m => m.Guid == "com.mirror.solo");
            ModToggleService.DeleteMod(game, soloEntry);
            Check(!File.Exists(soloDll) && !File.Exists(Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "SoloMod.dll")),
                "DeleteMod cleans both game link and library mirror copy");

            // Switch HardlinkLibrary -> StandardReplace
            var toStd = HardlinkLibraryService.SwitchMode(game, DeployMode.StandardReplace);
            Check(toStd.Success && toStd.DecoupledFiles >= 2 && toStd.MovedDisabledFiles == 1,
                "SwitchMode(StandardReplace) decouples active hardlinks and moves disabled mods to disabled_mods");
            Check(File.Exists(mod1Dll) && HardlinkUtil.GetLinkCount(mod1Dll) == 1
                && !File.Exists(libSkinDll)
                && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "OffMod.dll")),
                "after switching back to StandardReplace, active link count drops to 1 and disabled mod returns to disabled_mods");
        }
        finally
        {
            ManagerPaths.OverrideDataRoot = prev;
        }
    }

    private static void TestExportTreeTwoStateCheckboxBehavior()
    {
        var parent = new ExportTreeNode { Name = "Root", RelativePath = "BepInEx/plugins", IsDirectory = true, IsChecked = true };
        var child1 = new ExportTreeNode { Name = "A.dll", RelativePath = "BepInEx/plugins/A.dll", IsDirectory = false, Parent = parent, IsChecked = true };
        var child2 = new ExportTreeNode { Name = "B.dll", RelativePath = "BepInEx/plugins/B.dll", IsDirectory = false, Parent = parent, IsChecked = true };
        parent.Children.Add(child1);
        parent.Children.Add(child2);

        // User unchecking a checked node or setting null must coerce directly to false (never true -> null)
        parent.IsChecked = null;
        Check(parent.IsChecked == false && child1.IsChecked == false && child2.IsChecked == false,
            "direct null coercion on ExportTreeNode.IsChecked unchecks parent and all children");

        parent.IsChecked = true;
        Check(parent.IsChecked == true && child1.IsChecked == true && child2.IsChecked == true,
            "re-checking parent checks all children");

        // Partial child state still sets parent to indeterminate (null) via RecomputeFromChildren
        child1.IsChecked = false;
        Check(parent.IsChecked == null && child2.IsChecked == true,
            "unchecking one child still shows indeterminate parent");

        // Clicking an indeterminate parent moves cleanly to false (unchecks remaining children)
        parent.IsChecked = false;
        Check(parent.IsChecked == false && child1.IsChecked == false && child2.IsChecked == false,
            "unchecking indeterminate parent unchecks all children");
    }

    private static void TestPerFileIgnoreDuringImport(string root)
    {
        string game = CreateMockGame(root, "game-ignore-file");
        string dll = CreatePluginDll(root, "IgnoreMod.dll", "com.test.ignore", "IgnoreMod", "1.0.0");
        string zipPath = Path.Combine(root, "IgnorePack.zip");
        BuildZip(zipPath, z =>
        {
            AddFile(z, "IgnoreMod.dll", File.ReadAllBytes(dll));
            AddText(z, "README.md", "ignore-me");
            AddText(z, "notes.txt", "keep-me");
        });

        var options = new InstallOptions
        {
            DeployMode = DeployMode.StandardReplace,
            ExcludedTargetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BepInEx/plugins/IgnorePack/README.md"
            }
        };

        var res = ZipModInstaller.InstallFromPath(game, zipPath, options);
        Check(res.Success && res.FilesWritten == 2 && res.SkippedFiles == 1,
            "per-file exclusion skips ignored file and counts SkippedFiles accurately");
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "IgnorePack", "IgnoreMod.dll"))
            && File.Exists(Path.Combine(game, "BepInEx", "plugins", "IgnorePack", "notes.txt"))
            && !File.Exists(Path.Combine(game, "BepInEx", "plugins", "IgnorePack", "README.md")),
            "excluded README.md is not written while included files deploy");
    }

    private static void TestDuplicateReplacementDifferentFileAndFolderNames(string root)
    {
        // Case 3: Loose DLL with different filename (e.g. 性能优化-PerfMod.dll -> PerfMod/PerfMod.dll)
        string game = CreateMockGame(root, "game-dup-replace");
        string oldLoosePath = Path.Combine(game, "BepInEx", "plugins", "性能优化-PerfMod.dll");
        File.Copy(CreatePluginDll(root, "PerfOld.dll", "com.test.perf", "PerfMod", "0.1.9"), oldLoosePath);

        string newPerfDll = CreatePluginDll(root, "PerfMod.dll", "com.test.perf", "PerfMod", "0.1.10");
        string perfZip = Path.Combine(root, "PerfMod_0.1.10.zip");
        BuildZip(perfZip, z =>
        {
            AddFile(z, "PerfMod/PerfMod.dll", File.ReadAllBytes(newPerfDll));
            AddText(z, "PerfMod/README.md", "docs");
        });

        var inspect = ZipModInstaller.InspectPackage(game, perfZip);
        Check(inspect.Success && inspect.ReplacedExisting
            && inspect.Mappings.Any(m => m.ReplacesDifferentPath && m.ReplacedModPaths.Any(p => p.Contains("性能优化-PerfMod.dll"))),
            "InspectPackage detects cross-filename duplicate mod and marks ReplacesDifferentPath without mutating disk");
        Check(File.Exists(oldLoosePath), "InspectPackage never deletes existing files before confirmation");

        // Ignoring README.md still replaces old DLL cleanly and removes 性能优化-PerfMod.dll
        var resPerf = ZipModInstaller.InstallFromPath(game, perfZip, new InstallOptions
        {
            ExcludedTargetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BepInEx/plugins/PerfMod/README.md"
            }
        });
        Check(resPerf.Success && resPerf.ReplacedExisting && resPerf.RemovedDuplicateFiles == 1 && resPerf.SkippedFiles == 1,
            "deploying cross-filename replacement removes old differently-named DLL and respects ignored README");
        Check(!File.Exists(oldLoosePath)
            && File.Exists(Path.Combine(game, "BepInEx", "plugins", "PerfMod", "PerfMod.dll"))
            && !File.Exists(Path.Combine(game, "BepInEx", "plugins", "PerfMod", "README.md")),
            "new folderized PerfMod.dll exists cleanly without old loose DLL or ignored README");
        var perfScan = ModScanner.ScanAll(game).Where(m => m.Guid == "com.test.perf").ToList();
        Check(perfScan.Count == 1 && perfScan[0].Version == "0.1.10",
            "ModScanner sees single updated v0.1.10 entry with zero DUP_GUID");

        // Case 4A: Different folder name in BepInEx/plugins/ layout
        string oldDir = Path.Combine(game, "BepInEx", "plugins", "OldPerfDir");
        Directory.CreateDirectory(oldDir);
        File.Copy(CreatePluginDll(root, "OldPerf.dll", "com.test.folderdup", "FolderDup", "1.0.0"), Path.Combine(oldDir, "OldPerf.dll"));
        File.WriteAllText(Path.Combine(oldDir, "extra.txt"), "old");

        string newDirZip = Path.Combine(root, "NewPerfDir.zip");
        BuildZip(newDirZip, z =>
        {
            AddFile(z, "BepInEx/plugins/NewPerfDir/NewPerf.dll", File.ReadAllBytes(
                CreatePluginDll(root, "NewPerf.dll", "com.test.folderdup", "FolderDup", "2.0.0")));
        });
        var inspectFolder = ZipModInstaller.InspectPackage(game, newDirZip);
        Check(inspectFolder.Success && inspectFolder.ReplacedExisting
            && inspectFolder.Mappings.Any(m => m.ReplacesDifferentPath),
            "InspectPackage detects duplicate mod across differently-named BepInEx/plugins folders");

        var resFolder = ZipModInstaller.InstallFromPath(game, newDirZip, DeployMode.StandardReplace);
        Check(resFolder.Success && resFolder.RemovedDuplicateFiles == 1
            && !Directory.Exists(oldDir)
            && File.Exists(Path.Combine(game, "BepInEx", "plugins", "NewPerfDir", "NewPerf.dll")),
            "deploying differently-named folder replaces and deletes OldPerfDir");

        // Case 4B: Different DLL filename inside same folder (Layout 4 in-place)
        string sameFolder = Path.Combine(game, "BepInEx", "plugins", "MyFolder");
        Directory.CreateDirectory(sameFolder);
        File.Copy(CreatePluginDll(root, "OldFile.dll", "com.test.samefolder", "SameFolder", "1.0.0"), Path.Combine(sameFolder, "OldFile.dll"));
        string sameFolderZip = Path.Combine(root, "MyFolder-v2.zip");
        BuildZip(sameFolderZip, z =>
        {
            AddFile(z, "MyFolder-v2/NewFile.dll", File.ReadAllBytes(
                CreatePluginDll(root, "NewFile.dll", "com.test.samefolder", "SameFolder", "2.0.0")));
        });
        var resSame = ZipModInstaller.InstallFromPath(game, sameFolderZip, DeployMode.StandardReplace);
        Check(resSame.Success && resSame.RemovedDuplicateFiles == 1
            && File.Exists(Path.Combine(sameFolder, "NewFile.dll"))
            && !File.Exists(Path.Combine(sameFolder, "OldFile.dll"))
            && !Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "MyFolder-v2")),
            "Layout 4 in-place replacement removes OldFile.dll when NewFile.dll has a different filename");

        // Case 4C: Multi-plugin directory safety (never deletes sibling plugins)
        string suiteDir = Path.Combine(game, "BepInEx", "plugins", "Suite");
        Directory.CreateDirectory(suiteDir);
        string suiteAOld = Path.Combine(suiteDir, "ModA_old.dll");
        string suiteB = Path.Combine(suiteDir, "ModB.dll");
        File.Copy(CreatePluginDll(root, "ModA_old.dll", "com.suite.a", "SuiteA", "1.0.0"), suiteAOld);
        File.Copy(CreatePluginDll(root, "ModB.dll", "com.suite.b", "SuiteB", "1.0.0"), suiteB);
        string suiteAZip = Path.Combine(root, "SuiteA_v2.zip");
        BuildZip(suiteAZip, z => AddFile(z, "ModA_new.dll", File.ReadAllBytes(
            CreatePluginDll(root, "ModA_new.dll", "com.suite.a", "SuiteA", "2.0.0"))));
        var resSuite = ZipModInstaller.InstallFromPath(game, suiteAZip, DeployMode.StandardReplace);
        Check(resSuite.Success && !File.Exists(suiteAOld)
            && File.Exists(Path.Combine(suiteDir, "ModA_new.dll"))
            && File.Exists(suiteB),
            "multi-plugin directory replacement removes only old ModA_old.dll and preserves sibling ModB.dll");

        // Case 4D: Ignoring replacement DLL must NOT delete existing mod
        var resIgnoredDll = ZipModInstaller.InstallFromPath(game, suiteAZip, new InstallOptions
        {
            ExcludedTargetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BepInEx/plugins/Suite/ModA_new.dll"
            }
        });
        Check(!resIgnoredDll.Success && File.Exists(Path.Combine(suiteDir, "ModA_new.dll")),
            "ignoring the replacement DLL never deletes the existing mod");
    }

    private static void TestDdenFullExportCompleteReplacement(string root)
    {
        string prev = ManagerPaths.OverrideDataRoot;
        ManagerPaths.OverrideDataRoot = Path.Combine(root, "DDENCUmodM-full-replace");
        try
        {
            // 1. Create source game and export a DDEN full pack with PackModA
            string sourceGame = CreateMockGame(root, "game-dden-src");
            File.Copy(CreatePluginDll(root, "PackModA.dll", "com.dden.packa", "PackModA", "2.0.0"),
                Path.Combine(sourceGame, "BepInEx", "plugins", "PackModA.dll"));
            var tree = ModPackExporter.BuildExportTree(sourceGame, ExportPreset.FullPack);
            string fullZip = Path.Combine(root, "DDEN-FullPack.zip");
            var exp = ModPackExporter.ExportToZip(sourceGame, tree, fullZip, ExportPreset.FullPack, writeManifest: true, note: "full replace");
            Check(exp.Success, "exported DDEN full pack with manifest");

            // 2. Target game (StandardReplace) has old disabled PackModA_old.dll + two extra enabled mods
            string targetGame = CreateMockGame(root, "game-dden-target");
            string disDir = Path.Combine(ManagerPaths.DisabledModsRoot, "plugins");
            Directory.CreateDirectory(disDir);
            File.Copy(CreatePluginDll(root, "PackModA_old.dll", "com.dden.packa", "PackModA", "1.0.0"),
                Path.Combine(disDir, "PackModA_old.dll"));
            File.Copy(CreatePluginDll(root, "ExtraLoose.dll", "com.extra.loose", "ExtraLoose", "1.0.0"),
                Path.Combine(targetGame, "BepInEx", "plugins", "ExtraLoose.dll"));
            string extraFolder = Path.Combine(targetGame, "BepInEx", "plugins", "ExtraFolder");
            Directory.CreateDirectory(extraFolder);
            File.Copy(CreatePluginDll(root, "ExtraFolder.dll", "com.extra.folder", "ExtraFolder", "1.0.0"),
                Path.Combine(extraFolder, "ExtraFolder.dll"));

            var ins = ZipModInstaller.InspectPackage(targetGame, fullZip);
            Check(ins.Success && ins.HasManifest && ins.ExtraEnabledModsToRetire.Count == 2,
                "InspectPackage previews 2 extra enabled mods to retire on DDEN full export");

            var resStd = ZipModInstaller.InstallFromPath(targetGame, fullZip, new InstallOptions
            {
                DeployMode = DeployMode.StandardReplace,
                FullReplaceOnDdenExport = true
            });
            Check(resStd.Success && resStd.RetiredExtraMods == 2 && resStd.RemovedDuplicateFiles == 1,
                "DDEN full export retires extra enabled mods and cleans old duplicate disabled copy");
            Check(File.Exists(Path.Combine(targetGame, "BepInEx", "plugins", "PackModA.dll"))
                && !File.Exists(Path.Combine(disDir, "PackModA_old.dll"))
                && !File.Exists(Path.Combine(targetGame, "BepInEx", "plugins", "ExtraLoose.dll"))
                && !Directory.Exists(extraFolder)
                && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "ExtraLoose.dll"))
                && File.Exists(Path.Combine(ManagerPaths.DisabledModsRoot, "plugins", "ExtraFolder", "ExtraFolder.dll")),
                "StandardReplace DDEN full export activates PackModA and moves extra mods to DDENCUmodM\\disabled_mods");

            // 3. HardlinkLibrary mode: re-enable ExtraLoose, switch to mirror library, then apply DDEN full export
            var extraEntry = ModScanner.ScanAll(targetGame).Single(m => m.Guid == "com.extra.loose");
            ModToggleService.SetEnabled(targetGame, extraEntry, true, DeployMode.StandardReplace);
            HardlinkLibraryService.SwitchMode(targetGame, DeployMode.HardlinkLibrary);

            var resLink = ZipModInstaller.InstallFromPath(targetGame, fullZip, new InstallOptions
            {
                DeployMode = DeployMode.HardlinkLibrary,
                FullReplaceOnDdenExport = true
            });
            Check(resLink.Success && resLink.RetiredExtraMods == 1
                && !File.Exists(Path.Combine(targetGame, "BepInEx", "plugins", "ExtraLoose.dll"))
                && File.Exists(Path.Combine(ManagerPaths.LibraryRoot, "BepInEx", "plugins", "ExtraLoose.dll")),
                "HardlinkLibrary DDEN full export unlinks extra mod from game folder and keeps it mirrored in library");

            // 4. Turning off FullReplaceOnDdenExport keeps extra enabled mods active
            ModToggleService.SetEnabled(targetGame, ModScanner.ScanAll(targetGame).Single(m => m.Guid == "com.extra.loose"), true, DeployMode.HardlinkLibrary);
            var resMerge = ZipModInstaller.InstallFromPath(targetGame, fullZip, new InstallOptions
            {
                DeployMode = DeployMode.HardlinkLibrary,
                FullReplaceOnDdenExport = false
            });
            Check(resMerge.Success && resMerge.RetiredExtraMods == 0
                && File.Exists(Path.Combine(targetGame, "BepInEx", "plugins", "ExtraLoose.dll")),
                "FullReplaceOnDdenExport=false preserves extra enabled mods");
        }
        finally
        {
            ManagerPaths.OverrideDataRoot = prev;
        }
    }

    private static string CreateMockGame(string root, string name)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "plugins"));
        Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "patchers"));
        File.WriteAllText(Path.Combine(dir, GameLocator.ExeName), "");
        return dir;
    }

    private static string CreatePluginDll(
        string root,
        string fileName,
        string guid,
        string name,
        string version,
        string[] hardDeps = null,
        (string TypeName, string MethodName)[] harmonyTargets = null)
    {
        string path = Path.Combine(root, "gen_" + Guid.NewGuid().ToString("N") + "_" + fileName);
        var asmName = new AssemblyNameDefinition(Path.GetFileNameWithoutExtension(fileName), Version.Parse(version));
        using var asm = AssemblyDefinition.CreateAssembly(asmName, Path.GetFileName(fileName), ModuleKind.Dll);
        var module = asm.MainModule;

        var strRef = module.TypeSystem.String;
        var voidRef = module.TypeSystem.Void;

        var pluginType = new TypeDefinition("TestPlugin", "PluginEntry",
            TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(pluginType);

        // [BepInPlugin(guid, name, version)]
        var bepScope = new AssemblyNameReference("BepInEx", new Version(5, 4, 23, 6));
        module.AssemblyReferences.Add(bepScope);
        var bepAttrType = new TypeReference("BepInEx", "BepInPlugin", module, bepScope);
        var bepCtor = new MethodReference(".ctor", voidRef, bepAttrType) { HasThis = true };
        bepCtor.Parameters.Add(new ParameterDefinition(strRef));
        bepCtor.Parameters.Add(new ParameterDefinition(strRef));
        bepCtor.Parameters.Add(new ParameterDefinition(strRef));
        var pluginAttr = new CustomAttribute(bepCtor);
        pluginAttr.ConstructorArguments.Add(new CustomAttributeArgument(strRef, guid));
        pluginAttr.ConstructorArguments.Add(new CustomAttributeArgument(strRef, name));
        pluginAttr.ConstructorArguments.Add(new CustomAttributeArgument(strRef, version));
        pluginType.CustomAttributes.Add(pluginAttr);

        if (hardDeps != null)
        {
            var depAttrType = new TypeReference("BepInEx", "BepInDependency", module, bepScope);
            var depCtor = new MethodReference(".ctor", voidRef, depAttrType) { HasThis = true };
            depCtor.Parameters.Add(new ParameterDefinition(strRef));
            foreach (string dep in hardDeps)
            {
                var a = new CustomAttribute(depCtor);
                a.ConstructorArguments.Add(new CustomAttributeArgument(strRef, dep));
                pluginType.CustomAttributes.Add(a);
            }
        }

        if (harmonyTargets != null)
        {
            var harmScope = new AssemblyNameReference("0Harmony", new Version(2, 9, 0, 0));
            module.AssemblyReferences.Add(harmScope);
            var hpType = new TypeReference("HarmonyLib", "HarmonyPatch", module, harmScope);
            var hpCtor = new MethodReference(".ctor", voidRef, hpType) { HasThis = true };
            hpCtor.Parameters.Add(new ParameterDefinition(strRef));
            hpCtor.Parameters.Add(new ParameterDefinition(strRef));
            foreach (var (t, m) in harmonyTargets)
            {
                var a = new CustomAttribute(hpCtor);
                a.ConstructorArguments.Add(new CustomAttributeArgument(strRef, t));
                a.ConstructorArguments.Add(new CustomAttributeArgument(strRef, m));
                pluginType.CustomAttributes.Add(a);
            }
        }

        asm.Write(path);
        return path;
    }

    private static void BuildZip(string zipPath, Action<ZipArchive> populate)
    {
        using var fs = File.Create(zipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        populate(zip);
    }

    private static void AddFile(ZipArchive zip, string entryName, byte[] bytes)
    {
        var e = zip.CreateEntry(entryName);
        using var s = e.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    private static void AddText(ZipArchive zip, string entryName, string content)
    {
        var e = zip.CreateEntry(entryName);
        using var w = new StreamWriter(e.Open());
        w.Write(content);
    }
}
