using DDEN.ModManager.Core;

int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    checks++;
}

string Component(string folder, string name) => Path.GetFullPath(Path.Combine("src", folder, "bin", "Release", name));
const string loader = "DDEN.ModLoader.dll";
const string shared = "DDEN.Shared.dll";
const string tracker = "DDEN.NetPerfTracker.dll";
string hash = ModScanner.ComputeSha256(Component("DDEN.tools/DDEN.ModLoader", loader));
Check(hash.Length == 64 && ModLoaderBridge.HasEmbeddedModLoader() && ModLoaderBridge.GetEmbeddedModLoaderSha256() == hash,
    "WPF build embeds the current ModLoader artifact");

var sandbox = Directory.CreateTempSubdirectory("CUmod-ManagerTests-");
try
{
    ManagerPaths.OverrideDataRoot = Path.Combine(sandbox.FullName, "data");
    string game = Path.Combine(sandbox.FullName, "game");
    string core = Directory.CreateDirectory(Path.Combine(GameLocator.GetBepInExRoot(game), "core")).FullName;
    File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures", "BepInEx.dll"), Path.Combine(core, "BepInEx.dll"));
    string plugins = GameLocator.GetPluginsDir(game);
    string group = Directory.CreateDirectory(Path.Combine(plugins, "DDEN")).FullName;
    string support = Path.Combine(group, shared);
    string manager = Path.Combine(group, "DDExcNet-CUmodM.dll");
    File.Copy(Component("DDEN.tools/DDEN.NetPerfTracker", tracker), Path.Combine(plugins, tracker));
    File.Copy(Component("DDExcNet.CUmodM", Path.GetFileName(manager)), manager);
    File.WriteAllText(support, "invalid");
    var mods = ModScanner.ScanAll(game, out bool hasShared);
    var issues = StaticConflictAnalyzer.Analyze(mods, hasShared);
    Check(mods.Single(m => m.FullPath == manager).Dependencies.Any(d => d.Guid == "CasualtiesMP" && d.IsSoft)
        && issues.All(i => i.Code != "MISSING_DEP"), "BepInEx dependency flags are resolved without loading the game");
    Check(!hasShared && issues.Any(i => i.Code == "MISSING_SHARED" && i.Severity == ConflictSeverity.Error),
        "invalid Shared is reported as a missing assembly");
    Check(issues.Any(i => i.Code == "OPTIONAL_MODLOADER" && i.Severity == ConflictSeverity.Info),
        "missing optional preloader is informational");
    File.Copy(Component("DDEN.Shared", shared), support, true);
    foreach (var mode in new[] { DeployMode.StandardReplace, DeployMode.HardlinkLibrary })
    {
        mods = ModScanner.ScanAll(game, out hasShared);
        Check(hasShared && !mods.Any(m => m.FileName == shared) && mods.Single(m => m.FileName == tracker).RequiresShared,
            "Shared is detected as a library outside the tracker folder");
        var mod = mods.Single(m => m.FullPath == manager);
        Check(!mod.IsFolderUnit, "single plugin sharing a directory with Shared is file-scoped");
        ModToggleService.SetEnabled(game, mod, false, mode);
        mods = ModScanner.ScanAll(game, out hasShared);
        Check(hasShared && File.Exists(support) && !File.Exists(manager), "disabling a sibling preserves Shared in " + mode);
        ModToggleService.SetEnabled(game, mods.Single(m => m.FileName == mod.FileName), true, mode);
        Check(File.Exists(manager) && File.Exists(support), "re-enable preserves both files in " + mode);
    }

    string target = Path.Combine(Directory.CreateDirectory(GameLocator.GetPatchersDir(game)).FullName, loader);
    string mirror = HardlinkLibraryService.GetMirrorFilePath(game, ModKind.Patcher, loader);
    string disabled = Path.Combine(Directory.CreateDirectory(Path.Combine(GameLocator.GetDisabledRoot(game), "patchers")).FullName, loader);
    Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
    File.WriteAllText(target, "old");
    File.WriteAllText(disabled, "disabled");
    bool links = HardlinkUtil.TryCreateHardlink(target, mirror);
    if (!links) File.Copy(target, mirror);
    bool Install(bool hardlink, Func<bool> running) => ModLoaderBridge.InstallOrUpdateEmbeddedModLoader(game, hardlink, running).Success;
    Check(!Install(true, () => true), "running game blocks writes");
    int probe = 0;
    Check(!Install(true, () => ++probe == 2), "a launch during staging aborts deployment");
    using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        Check(!Install(true, () => false), "locked destination rejects replacement");
    Check(File.ReadAllText(target) == "old" && File.ReadAllText(mirror) == "old" && File.ReadAllText(disabled) == "disabled",
        "failed deployment never truncates active, mirror or disabled files");
    Check(!Directory.EnumerateFiles(sandbox.FullName, "*.tmp", SearchOption.AllDirectories).Any(), "staged files are removed");
    Check(Install(false, () => false) && File.ReadAllText(mirror) == "old" && !File.Exists(disabled),
        "standard deployment replaces the link without modifying other links");
    Check(Install(true, () => false) && ModLoaderBridge.InspectModLoader(game).UpToDate && ModScanner.ComputeSha256(mirror) == hash,
        "mirror and game match the embedded preloader");
    Check(!links || HardlinkUtil.AreSameFile(target, mirror), "deployment retains hardlink when supported");
    mods = ModScanner.ScanAll(game, out hasShared);
    Check(!StaticConflictAnalyzer.Analyze(mods, hasShared).Any(i => i.Code is "OPTIONAL_MODLOADER" or "MISSING_SHARED"),
        "resolved dependency diagnostics disappear");

    // UI redesign defaults
    var defaults = new ManagerSettings();
    Check(!defaults.ProMode && defaults.GroupByFolder && !defaults.CollapseGroupsByDefault,
        "ManagerSettings defaults match clean grouped layout");

    // HARMONY_OVERLAP stays Info and never paints mod cards; actionable fixes are populated
    var syntheticMods = new List<ModEntry>
    {
        new() { Key = "k:a", Kind = ModKind.Plugin, Enabled = true, Guid = "a.mod", Name = "Mod A", FileName = "A.dll", RelativePath = "plugins/A.dll", Version = "1.0.0",
            HarmonyTargets = { "Body.CombineItems" }, Dependencies = { new ModDependencyInfo { Guid = "dep.mod", IsSoft = false } } },
        new() { Key = "k:b", Kind = ModKind.Plugin, Enabled = true, Guid = "b.mod", Name = "Mod B", FileName = "B.dll", RelativePath = "plugins/B.dll", Version = "1.0.0",
            HarmonyTargets = { "Body.CombineItems" } },
        new() { Key = "k:dep", Kind = ModKind.Plugin, Enabled = false, Guid = "dep.mod", Name = "Dep Mod", FileName = "Dep.dll", RelativePath = "plugins/Dep.dll", Version = "1.0.0" },
        new() { Key = "k:mp", Kind = ModKind.Plugin, Enabled = true, Guid = "CasualtiesMP", Name = "Together", FileName = "CasualtiesMP.dll", RelativePath = "plugins/CasualtiesMP.dll", Version = "5.5.9" },
        new() { Key = "k:cpu", Kind = ModKind.Plugin, Enabled = true, Guid = "com.local.cpuoptimizationadv", Name = "CpuAdv", FileName = "CpuAdv.dll", RelativePath = "plugins/CpuAdv.dll", Version = "1.0.0" }
    };
    var synIssues = StaticConflictAnalyzer.Analyze(syntheticMods, hasShared: true);
    var overlap = synIssues.Single(i => i.Code == "HARMONY_OVERLAP");
    Check(overlap.Severity == ConflictSeverity.Info, "HARMONY_OVERLAP is informational only");
    Check(syntheticMods[0].ConflictSeverity == ConflictSeverity.Error && syntheticMods[1].ConflictSeverity == ConflictSeverity.None,
        "HARMONY_OVERLAP does not paint clean mod cards as warning/error");
    var missingDep = synIssues.Single(i => i.Code == "MISSING_DEP");
    Check(missingDep.ActionType == "ENABLE_MOD" && missingDep.ActionTargetKey == syntheticMods[2].Key,
        "disabled hard dependency exposes ENABLE_MOD one-click action");
    var dupCpu = synIssues.Single(i => i.Code == "DUP_CPUADV");
    Check(dupCpu.ActionType == "DISABLE_MOD" && dupCpu.ActionTargetKey == syntheticMods[4].Key,
        "Together 5.5.9 + CpuAdv exposes DISABLE_MOD one-click action");
}
finally
{
    ManagerPaths.OverrideDataRoot = null;
    sandbox.Delete(recursive: true);
}
Console.WriteLine($"PASS {checks} ModManager checks in isolated directories");
