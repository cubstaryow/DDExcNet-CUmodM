using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using DDEN.ModLoader;
using DDEN.ModManager.Core;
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
            TestZipLayoutsAndReplacement(tempRoot);
            TestHardlinkAndToggle(tempRoot);
            TestStaticConflicts(tempRoot);
            TestZipSlipRejected(tempRoot);
            TestTelemetryAndBridgeContract(tempRoot);
            Console.WriteLine($"PASS {_checks} mod manager & ModLoader telemetry checks (real Mono.Cecil/Zip/NTFS hardlinks, no game launched)");
        }
        finally
        {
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
        Check(resA.Success && resA.UsedHardlinks && HardlinkUtil.GetLinkCount(activeDllA) >= 2,
            "hardlink mode creates real NTFS hardlink (nNumberOfLinks >= 2)");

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

        // Disable & re-enable bundle
        ModToggleService.SetEnabled(game, packA, false);
        Check(!Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "PackA"))
            && File.Exists(Path.Combine(game, "BepInEx", "_disabled_mods", "plugins", "PackA", "PackA.dll")),
            "disabling bundle moves entire folder cleanly to _disabled_mods");
        ModToggleService.SetEnabled(game, ModScanner.ScanAll(game).Single(m => m.Guid == "com.test.packa"), true);
        Check(File.Exists(Path.Combine(game, "BepInEx", "plugins", "PackA", "PackA.dll")),
            "re-enabling bundle restores original plugins path");

        // Disable single DLL from multi-plugin folder without moving siblings
        ModToggleService.SetEnabled(game, packB, false);
        Check(!File.Exists(Path.Combine(ddenDir, "PackB.dll"))
            && File.Exists(Path.Combine(ddenDir, "PackC.dll"))
            && File.Exists(Path.Combine(game, "BepInEx", "_disabled_mods", "plugins", "MultiSuite", "PackB.dll")),
            "disabling one plugin inside multi-plugin folder leaves siblings active");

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
