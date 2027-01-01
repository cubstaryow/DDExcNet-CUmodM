using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using BepInEx.Configuration;
using DDEN.MPfix;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    { _checks++; if (!condition) throw new Exception(message); }
    private static void Main(string[] args)
    {
        string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath(".");
        string dir = Path.Combine(Path.GetTempPath(), "DDEN-mpfix-safety-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Names(); SandboxCullRules(); Dependencies(dir); Assemblies(root); DirectionNameReads(root);
            Console.WriteLine("PASS " + _checks + " checks (names, sandbox cpuadv guard, missing dependencies, authority override, installed API contracts, compiled spawn/identity boundaries)");
        }
        finally
        {
            string target = Path.GetFullPath(dir);
            if (!target.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
                || !Path.GetFileName(target).StartsWith("DDEN-mpfix-safety-", StringComparison.Ordinal)) throw new Exception("unexpected cleanup path");
            Directory.Delete(target, true);
        }
    }
    private static void SandboxCullRules()
    {
        Check(CpuAdvSandboxRules.ShouldBypassCullWorld(true, false, true, false, 1),
            "singleplayer tutorial/sandbox mode bypasses CpuAdv CullWorld");
        Check(CpuAdvSandboxRules.ShouldBypassCullWorld(true, false, true, false, 2),
            "singleplayer debug map bypasses CpuAdv CullWorld");
        Check(!CpuAdvSandboxRules.ShouldBypassCullWorld(false, false, true, false, 1),
            "disabled guard never alters CpuAdv behavior");
        Check(!CpuAdvSandboxRules.ShouldBypassCullWorld(true, true, true, false, 1),
            "multiplayer tutorial/sandbox keeps Together CullWorld active");
        Check(!CpuAdvSandboxRules.ShouldBypassCullWorld(true, false, true, false, 0),
            "normal singleplayer cave layers keep CpuAdv active");
        Check(!CpuAdvSandboxRules.ShouldBypassCullWorld(true, false, false, false, 1),
            "uninitialized world is not bypassed");
        Check(!CpuAdvSandboxRules.ShouldBypassCullWorld(true, false, true, true, 1),
            "generating world is not bypassed");

        Check(!CpuAdvSandboxRules.ShouldBlockDeactivate(true, true, true, true, true, true),
            "activating an entry is never blocked");
        Check(!CpuAdvSandboxRules.ShouldBlockDeactivate(false, true, false, true, true, true),
            "disabled guard never blocks deactivation");
        Check(CpuAdvSandboxRules.ShouldBlockDeactivate(true, true, false, false, false, false),
            "sandbox world bypass blocks deactivation");
        Check(CpuAdvSandboxRules.ShouldBlockDeactivate(true, false, false, true, false, false),
            "held/worn item under Body/Limb is never deactivated");
        Check(CpuAdvSandboxRules.ShouldBlockDeactivate(true, false, false, false, true, false),
            "item nested inside a parent Container is never deactivated");
        Check(CpuAdvSandboxRules.ShouldBlockDeactivate(true, false, false, false, false, true),
            "item grabbed by TutorialHandler claw arm is never deactivated");
        Check(!CpuAdvSandboxRules.ShouldBlockDeactivate(true, false, false, false, false, false),
            "normal distant world prop in standard cave can still deactivate");

        Check(CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(true, false, false, true, false),
            "singleplayer false WorldInSimRange triggers local fallback");
        Check(!CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(false, false, false, true, false)
            && !CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(true, true, false, true, false)
            && !CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(true, false, true, true, false)
            && !CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(true, false, false, false, false)
            && !CpuAdvSandboxRules.ShouldFallbackSingleplayerSimRange(true, false, false, true, true),
            "WorldInSimRange fallback respects feature gate, multiplayer, ready world, and existing true results");
        Check(CpuAdvSandboxRules.ShouldSyncSandboxBuildingBody(true, false)
            && !CpuAdvSandboxRules.ShouldSyncSandboxBuildingBody(false, false)
            && !CpuAdvSandboxRules.ShouldSyncSandboxBuildingBody(true, true),
            "sandbox BuildingEntity Rigidbody2D sync only runs when sandbox bypass is active and not ignored");
    }
    private static void Names()
    {
        const ulong steam = 76561198000000001;
        Check(NameDisplayRules.Choose("", "中文主机", steam) == "中文主机", "empty host name uses persona");
        Check(NameDisplayRules.Choose(steam.ToString(), "中文客机", steam) == "中文客机", "numeric fallback restored");
        Check(NameDisplayRules.Choose("???", "中文", steam) == "中文", "question marks restored");
        Check(NameDisplayRules.Choose("Ab_1", "中文Ab_1", steam) == "中文Ab_1", "partially stripped mixed name restored");
        Check(NameDisplayRules.Choose("ChosenAlias", "中文Ab_1", steam) == "ChosenAlias", "explicit different English alias preserved");
        Check(NameDisplayRules.Choose("Alpha", "Alpha", steam) == "Alpha", "English unaffected");
        string damaged = new string("中文Ab".Select(c => (char)(byte)c).ToArray());
        Check(NameDisplayRules.Choose(damaged, "中文Ab", steam) == "中文Ab", "lossy one-byte name matched to persona");
        Check(NameDisplayRules.Choose("LAN_user", null, 0) == "LAN_user", "LAN logical name preserved");
        Check(NameDisplayRules.Choose(null, null, 0) == "玩家", "unavailable persona never yields blank");
        Check(NameDisplayRules.Choose("EMPTY_STRING", steam.ToString(), steam) == "EMPTY_STRING", "numeric Steam lookup failure not treated as a recovered name");
        Check(NameDisplayRules.Clean("a\r\n\t\0\u202eb<color=red>\ud800c\udc00") == "abcolor=redc", "control, bidi, markup and isolated surrogates removed");
        string emoji = string.Concat(Enumerable.Repeat("😀", 40));
        string bounded = NameDisplayRules.Clean(emoji);
        Check(bounded.Length == 64 && bounded.EnumerateRunes().Count() == 32, "length bound never splits surrogate pairs");
        foreach (string original in new[] { "Alice", "中文", "", "??", steam.ToString() })
        {
            string copy = original;
            NameDisplayRules.Choose(original, "测试", steam);
            Check(original == copy, "display resolver never mutates input identity");
        }
    }
    private static void Dependencies(string dir)
    {
        var file = new ConfigFile(Path.Combine(dir, "client.cfg"), true);
        var master = file.Bind("总开关", "启用本模块（MasterEnabled）", true);
        var opt = file.Bind("总开关", "采用权威主机配置（UseHostAuthorityConfig）", true);
        AuthoritySetting<bool> craft = file.Bind("联机合成", "修（FixModItemCraftSpawn）", true);
        AuthoritySetting<bool> names = file.Bind("玩家名称", "尝试（FixPlayerNames）", true);
        AuthoritySetting<bool> damage = file.Bind("联机修正", "修（SyncBodyDamage）", true);
        AuthoritySetting<bool> quiet = file.Bind("联机修正", "商人界面不再刷“prefab 为空”（QuietTraderUIModItems）", true);
        AuthoritySetting<bool> entertainment = file.Bind("娱乐", "道生一 一生二（DoublePurchase）", true);
        var verbose = file.Bind("调试", "详细日志（Verbose）", true);
        var hotkey = file.Bind("界面", "热键", "F10");
        var entries = new ConfigEntryBase[] { master, opt, craft.Entry, names.Entry, damage.Entry, quiet.Entry, entertainment.Entry, verbose, hotkey };
        var absent = new FeatureDependencies(entries, _ => false);
        absent.EnforceAll();
        Check(master.Value && verbose.Value && absent.Available(hotkey), "missing MP leaves local master/debug/UI editable");
        Check(!opt.Value && !craft.Value && !names.Value && !damage.Value && !quiet.Value && !entertainment.Value, "missing MP forces all functional bools off");
        Check(!absent.Available(names.Entry) && absent.Reason(names.Entry).Contains("缺少"), "disabled controls have an explanation");
        names.Local.Value = true; absent.Enforce(names.Entry);
        Check(!names.Value, "external configuration edits can be re-enforced");

        var noCore = new FeatureDependencies(entries, guid => guid == "CasualtiesMP");
        foreach (var setting in new IAuthoritySetting[] { craft, names, damage, quiet, entertainment })
        { var item = setting; setting.Available = () => noCore.Available(item.Entry); }
        names.Value = damage.Value = entertainment.Value = true;
        noCore.EnforceAll();
        Check(names.Value && damage.Value && entertainment.Value, "missing CCL keeps independent MP display/damage/entertainment usable");
        Check(!craft.Value && !quiet.Value && !noCore.Available(opt), "missing CCL blocks generation, relay and host authority");
        var overlay = new AuthorityOverlay(new IAuthoritySetting[] { craft, names, damage, quiet, entertainment }, null);
        var snapshot = overlay.Capture(Guid.NewGuid().ToString("N"), 1, true);
        snapshot.Values[craft.Id].Text = "true";
        snapshot.Values[quiet.Id].Text = "true";
        Check(overlay.Apply(snapshot), "valid host snapshot decodes");
        Check(!craft.Value && !quiet.Value && names.Value, "host authority cannot reactivate a missing dependency");
        overlay.Release();
        Check(!craft.Value && names.Value, "releasing host authority preserves dependency restrictions");
        var ready = new FeatureDependencies(entries, _ => true);
        Check(entries.All(ready.Available), "all controls available when required mods exist");
        Check(!craft.Local.Value, "installing dependency does not silently re-enable a saved-off switch");
        bool mpReady = false, bridgeReady = false;
        var dynamic = new FeatureDependencies(entries, _ => true, () => mpReady, () => bridgeReady);
        craft.Local.Value = names.Local.Value = true;
        craft.Available = () => dynamic.Available(craft.Entry);
        names.Available = () => dynamic.Available(names.Entry);
        dynamic.EnforceAll();
        Check(!craft.Value && !names.Value && craft.Local.Value && names.Local.Value, "uninitialized MP masks values without destroying saved preferences");
        Check(dynamic.Reason(names.Entry) == "Together 未就绪", "installed but disabled MP has the explicit availability reason");
        mpReady = true;
        Check(names.Value && !craft.Value && dynamic.Reason(craft.Entry) == "CCL MP 未就绪", "bridge not ready only blocks CCL-dependent features");
        bridgeReady = true;
        Check(names.Value && craft.Value && dynamic.Available(opt), "late initialization restores availability dynamically");
        mpReady = false;
        Check(!craft.Value && !names.Value, "losing MP readiness disables effective values even without a manager");
    }
    private static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types)
    {
        foreach (var type in types)
        { yield return type; foreach (var child in Types(type.NestedTypes)) yield return child; }
    }
    private static void DirectionNameReads(string root)
    {
        // Execute the actual compiled transpiler against installed MP metadata; no Unity methods run.
        string game = System.Environment.GetEnvironmentVariable("CUMOD_GAME_DIR") ?? @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
        string output = Path.Combine(root, "src/DDEN.MPfix/bin/Release");
        string[] search = { output, Path.Combine(game, "BepInEx/core"), Path.Combine(game, "CasualtiesUnknown_Data/Managed"), Path.Combine(game, "BepInEx/plugins/Together") };
        System.Reflection.Assembly Resolve(System.Runtime.Loader.AssemblyLoadContext context, System.Reflection.AssemblyName name)
        {
            foreach (string folder in search)
            {
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        }
        var load = System.Runtime.Loader.AssemblyLoadContext.Default;
        load.Resolving += Resolve;
        try
        {
            var fix = load.LoadFromAssemblyPath(Path.Combine(output, "DDEN.MPfix.dll"));
            var shared = load.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(root, "src/DDEN.Shared/bin/Release/DDEN.Shared.dll")));
            var gate = shared.GetType("DDEN.Shared.DdenGate", true);
            var accepts = gate.GetMethod("AcceptsMpVersion");
            foreach (string version in new[] { "5.5.5", "5.5.6", "5.5.8", "5.5.9" })
                Check((bool)accepts.Invoke(null, new object[] { version }), "reviewed MP accepted: " + version);
            foreach (string version in new[] { null, "", "5.5.4", "5.5.7", "5.5.10", "5.5.8-custom" })
                Check(!(bool)accepts.Invoke(null, new object[] { version }), "unknown MP version remains guarded: " + version);
            Check((string)gate.GetField("ExpectedMp").GetRawConstantValue() == "5.5.9", "compatibility label names the current audit");
            var mp = load.LoadFromAssemblyPath(Path.Combine(game, "BepInEx/plugins/Together/CasualtiesMP.dll"));
            var harmony = load.LoadFromAssemblyPath(Path.Combine(game, "BepInEx/core/0Harmony.dll"));
            var type = fix.GetType("DDEN.MPfix.PlayerNameRepair", true);
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var body = mp.GetType("Together.NetBody", true);
            var getter = body.GetProperty("playerName").GetMethod;
            type.GetField("_bodyNameGetter", flags).SetValue(null, getter);
            type.GetField("_nativeName", flags).SetValue(null, mp.GetType("Together.ScavPlayer").GetField("playerName"));
            type.GetField("_netApply", flags).SetValue(null, body.GetMethods().Single(m => m.Name == "ApplyNameAndColor"));
            var original = mp.GetType("Together.UIInGame").GetMethod("_GUI__DrawPlayerDirection", flags);
            var instructionType = harmony.GetType("HarmonyLib.CodeInstruction", true);
            var transpile = type.GetMethod("DisplayReads", flags);
            var operand = instructionType.GetField("operand");
            var opcode = instructionType.GetField("opcode");
            var noop = typeof(string).GetProperty("Length").GetMethod;
            foreach (var call in new[] { System.Reflection.Emit.OpCodes.Callvirt, System.Reflection.Emit.OpCodes.Call })
            {
                object instruction = Activator.CreateInstance(instructionType, new object[] { call, getter });
                object unrelated = Activator.CreateInstance(instructionType, new object[] { System.Reflection.Emit.OpCodes.Callvirt, noop });
                var input = Array.CreateInstance(instructionType, 2);
                input.SetValue(instruction, 0); input.SetValue(unrelated, 1);
                var rewritten = ((System.Collections.IEnumerable)transpile.Invoke(null, new object[] { input, original })).Cast<object>().ToArray();
                Check(rewritten.Length == 2 && ReferenceEquals(rewritten[0], instruction), "getter rewrite keeps instruction identity/labels");
                Check(((System.Reflection.MethodInfo)operand.GetValue(rewritten[0])).Name == "GuiBodyName"
                    && (System.Reflection.Emit.OpCode)opcode.GetValue(rewritten[0]) == System.Reflection.Emit.OpCodes.Call,
                    "installed NetBody property read routes to display resolver: " + call);
                Check(ReferenceEquals(operand.GetValue(rewritten[1]), noop), "unrelated property calls remain unchanged");
            }
        }
        finally { load.Resolving -= Resolve; }
    }
    private static void Assemblies(string root)
    {
        string game = System.Environment.GetEnvironmentVariable("CUMOD_GAME_DIR") ?? @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
        using var mpfix = AssemblyDefinition.ReadAssembly(Path.Combine(root, "src/DDEN.MPfix/bin/Release/DDEN.MPfix.dll"));
        using var shared = AssemblyDefinition.ReadAssembly(Path.Combine(root, "src/DDEN.Shared/bin/Release/DDEN.Shared.dll"));
        string cclPath = Path.Combine(game, "BepInEx/plugins/CUCoreLib.dll");
        if (!File.Exists(cclPath)) cclPath = Path.Combine(game, "BepInEx/plugins/Together/CUCoreLib.dll");
        using var ccl = AssemblyDefinition.ReadAssembly(cclPath);
        using var mp = AssemblyDefinition.ReadAssembly(Path.Combine(game, "BepInEx/plugins/Together/CasualtiesMP.dll"));
        var all = Types(mpfix.MainModule.Types).ToArray();
        var spawn = all.Single(t => t.FullName == "DDEN.MPfix.Utils_Create_ModItemPatch");
        var prefix = spawn.Methods.Single(m => m.Name == "Prefix");
        Check(prefix.ReturnType.FullName == "System.Void", "generation prefix never suppresses normal generation");
        var prefixCalls = prefix.Body.Instructions.Where(i => i.Operand is MethodReference).Select(i => (MethodReference)i.Operand).ToArray();
        Check(prefixCalls.Length == 1 && prefixCalls[0].Name == "NoteId", "generation prefix observes purchases and cannot instantiate/register items");
        var recovery = spawn.Methods.Single(m => m.Name == "TryFailedSpawn");
        Check(recovery.Body.Instructions.Count(i => i.Operand is MethodReference m && m.DeclaringType.Name == "ModItemFactory" && m.Name == "Create") == 1,
            "recovery contains one complete factory call, no alternate second construction path");
        Check(!recovery.Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.FullName == "UnityEngine.Object" && m.Name.StartsWith("Instantiate")), "recovery never clones inactive templates itself");
        foreach (var asm in new[] { mpfix, shared })
            Check(!asm.MainModule.AssemblyReferences.Any(r => r.Name == "CUCoreLib"), asm.Name.Name + " can load without its optional CCL assembly");
        var name = all.Single(t => t.Name == "PlayerNameRepair");
        var lifecycle = name.Methods.Single(m => m.Name == "UpdateLifecycle");
        Check(!lifecycle.Body.Instructions.Any(i => i.Operand is MethodReference m
            && (m.Name == "Invoke" || m.Name == "GetValue" || m.Name == "Display" || m.Name == "GetComponent"
                || m.DeclaringType.Name == "PlayerNameFonts" && m.Name == "Tick")),
            "lifecycle never polls players, redraws labels or invokes native name refresh");
        Check(name.Methods.Single(m => m.Name == "RefreshLabel").Body.Instructions.Any(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "PlayerNameRepair" && m.Name == "Display")
            && name.Methods.Single(m => m.Name == "Install").Body.Instructions.Any(i => i.Operand is string s && s == "LateUpdate"),
            "native visual refresh reads unified display names without invoking native name/color refresh");
        Check(!name.Methods.Any(m => m.Name == "BodyName"), "display repair no longer rewrites NetBody name callback arguments");
        foreach (string method in new[] { "Display", "ChatName" })
            Check(name.Methods.Single(m => m.Name == method).Body.Instructions.Any(i => i.Operand is MethodReference m
                && m.DeclaringType.Name == "NameDisplayCache" && m.Name == "Resolve"), method + " uses the shared name resolver");
        Check(!name.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "NameDisplayRules" && m.Name == "Choose"), "UI adapters contain no duplicate name recovery rules");
        var fonts = all.Single(t => t.Name == "PlayerNameFonts");
        Check(!Types(new[] { fonts }).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i => i.Operand is MethodReference m && (m.Name == "GetOSInstalledFontNames" || m.Name == "CreateDynamicFontFromOSFont" || m.DeclaringType.FullName == "TMPro.TMP_FontAsset" && m.Name == "CreateFontAsset")), "name font repair never queries or creates system fonts or generated fallback atlases");
        Check(!name.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
            i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.Name == "playerName" && f.DeclaringType.FullName == "Together.ScavPlayer"), "name repair never writes logical name identity");
        var nativeTypes = Types(mp.MainModule.Types).ToDictionary(t => t.FullName);
        var direction = nativeTypes["Together.UIInGame"].Methods.Single(m => m.Name == "_GUI__DrawPlayerDirection");
        Check(direction.Body.Instructions.Any(i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference m
            && m.Name == "get_playerName" && m.DeclaringType.FullName == "Together.NetBody"), "installed Shift pointer uses the property getter regression case");
        foreach (var target in new[] {
            ("Together.NetBody", "DoMouseHoverTooltip"),
            ("Together.UIInGame", "_UpdateCheckInteractKeybinds"),
            ("Together.PlayerCamera_ToggleWoundView_MultiplayerPatch", "WoundView_SetTargetBody"),
            ("Together.PlayerCamera_ToggleWoundView_MultiplayerPatch", "WoundViewName"),
            ("Together.WoundView_UpdateView_MultiplayerPatch", "GeneratePlayerList"),
            ("Together.CharStatusVisuals", "TryMakeNametagFancy"),
            ("Together.UIManager", "SetUITooltip"), ("Together.UIBullshit", "DoFontThings") })
            Check(nativeTypes.TryGetValue(target.Item1, out var targetType) && targetType.Methods.Any(m => m.Name == target.Item2), "Together 5.5.5 Chinese presentation contract: " + target.Item1 + "." + target.Item2);
        var localeGet = nativeTypes["Together.Lang"].Methods.Single(m=>m.Name=="Get");
        Check(localeGet.Parameters.Count==2 && localeGet.Parameters.All(p=>p.ParameterType.IsByReference), "Together 5.5.5 language parameters remain readonly references");
        var template = all.Single(t => t.Name == "ModItemTemplateRepair");
        Check(!Types(new[] { template }).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference m && (m.Name == "Instantiate" || m.Name == "InstantiateReturn" || m.Name == "SetActive" || m.Name == "Destroy")),
            "template repair never spawns, activates, protects or destroys item objects");
        var cclTypes = Types(ccl.MainModule.Types).ToDictionary(t => t.FullName);
        var cclFactory = cclTypes["CUCoreLib.Helpers.CustomInstantiate"];
        Check(cclFactory.Fields.Any(f => f.Name == "_templateCache")
            && cclFactory.Methods.Any(m => m.Name == "ClearTemplateCache" && m.Parameters.Count == 1)
            && cclFactory.Methods.Any(m => m.Name == "GetOrCreateTemplate" && m.ReturnType.FullName == "UnityEngine.GameObject"), "installed CCL cache rebuild API matches");
        Check(cclTypes["CUCoreLib.Registries.ItemRegistry"].Fields.Any(f => f.Name == "RegisteredItems"), "installed CCL registration table is a field");
        foreach (var spec in new[] {
            ("Together.ScavPlayer", "ApplyNameAndColor"), ("Together.ScavPlayer", "get_AllPlayers"),
            ("Together.KSteam", "GetSteamUsername"), ("Together.KSteam", "OnPersonaStateChange"),
            ("Together.NetBody", "ApplyNameAndColor"), ("Together.CharStatusVisuals", "ApplyNameAndColor"),
            ("Together.CharStatusVisuals", "LateUpdate"), ("Together.Chat", "MeasureChatLine"),
            ("Together.UIMainMenu", "_GUI___DrawPlayerInList"), ("Together.UIMainMenu", "_GUI__PlrListDrawPlr"),
            ("Together.UIInGame", "_GUI__DrawPlayerDirection"), ("Together.UIInGame", "_GUI_DoGeneralMPGui"),
            ("Together.UIInGame", "_GUI_PlayerInteractionGui"), ("Together.UI.TeammateList.Roster", "Touch"),
            ("Together.UI.TeammateList.Roster", "ReadBlood"), ("Together.UI.TeammateList.Roster", "GameFont"),
            ("Together.MinigameMPManager/MinigameRemotePeerHand", "Start"),
            ("Together.MinigameMPManager/MinigameRemotePeerHand", "Update"),
            ("Together.Chat", "Client_ChatMessageReceive"), ("Together.Chat", "_GUI_DrawChat"),
            ("Together.UIBullshit", "FocusedChatFont"),
            ("Together.Chat/ChatMsgContainer", "Compile"),
            ("Together.PlayerCamera_TryCraft_MultiplayerPatch", "RecipeResult_SpawnResult") })
            Check(nativeTypes.TryGetValue(spec.Item1, out var nativeType) && nativeType.Methods.Any(m => m.Name == spec.Item2), "installed MP hook exists: " + spec);
        Check(mpfix.MainModule.Types.Single(t => t.FullName == "DDEN.MPfix.MPfixPlugin")
            .Methods.Single(m => m.Name == "InstallRuntimeSupport").Body.Instructions
            .Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "CpuAdvSandboxFix" && m.Name == "Install"),
            "MPfix runtime installation wires CpuAdvSandboxFix");
        var sandboxFix = all.Single(t => t.FullName == "DDEN.MPfix.CpuAdvSandboxFix");
        var sandboxStrings = sandboxFix.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand as string).Where(s => s != null).ToHashSet();
        Check(sandboxStrings.Contains("Together.CullWorld")
            && sandboxStrings.Contains("CpuOptimizationAdv.CullWorld")
            && sandboxStrings.Contains("Together.SharedMain")
            && sandboxStrings.Contains("WorldInSimRange"),
            "CpuAdvSandboxFix targets Together/standalone CullWorld and SharedMain.WorldInSimRange via reflection");
        if (nativeTypes.TryGetValue("Together.CullWorld", out var cullWorld))
        {
            Check(cullWorld.Methods.Any(m => m.Name == "Watching" && m.Parameters.Count == 1)
                && cullWorld.Methods.Any(m => m.Name == "Tick" && m.Parameters.Count == 0)
                && cullWorld.Methods.Any(m => m.Name == "Flip" && m.Parameters.Count == 3)
                && cullWorld.Methods.Any(m => m.Name == "RestoreAndClear" && m.Parameters.Count == 1)
                && cullWorld.Fields.Any(f => f.Name == "Entries")
                && cullWorld.Fields.Any(f => f.Name == "_scanned")
                && nativeTypes.TryGetValue("Together.CullWorld/Entry", out var cullEntry)
                && cullEntry.Fields.Any(f => f.Name == "Go"),
                "Installed Together.CullWorld culling hooks and fields match CpuAdvSandboxFix");
        }
        if (nativeTypes.TryGetValue("Together.SharedMain", out var sharedMain)
            && nativeTypes.TryGetValue("Together.BuildingEntity_Update_MultiplayerPatch", out var buildingPatch))
        {
            Check(sharedMain.Methods.Any(m => m.Name == "WorldInSimRange" && m.Parameters.Count == 1)
                && sharedMain.Methods.Any(m => m.Name == "PositionIsInSimulatedChunk" && m.Parameters.Count == 1)
                && buildingPatch.Methods.Any(m => m.Name == "NoteWindowMoved" && m.Parameters.Count == 0),
                "Installed Together.SharedMain sim-range hooks match CpuAdvSandboxFix");
        }
        string decompMp = Path.Combine(root, "decomp/MPMod_5.5.8_fullgame1.0.2_bepinex5.4.23.5/mod/BepInEx/plugins/Together/CasualtiesMP.dll");
        if (File.Exists(decompMp))
        {
            using var mp558 = AssemblyDefinition.ReadAssembly(decompMp);
            var mp558Types = Types(mp558.MainModule.Types).ToDictionary(t => t.FullName);
            var cw558 = mp558Types["Together.CullWorld"];
            var cwEntry558 = mp558Types["Together.CullWorld/Entry"];
            var sm558 = mp558Types["Together.SharedMain"];
            var bp558 = mp558Types["Together.BuildingEntity_Update_MultiplayerPatch"];
            Check(cw558.Methods.Any(m => m.Name == "Watching" && m.Parameters.Count == 1)
                && cw558.Methods.Any(m => m.Name == "Tick" && m.Parameters.Count == 0)
                && cw558.Methods.Any(m => m.Name == "Flip" && m.Parameters.Count == 3)
                && cw558.Methods.Any(m => m.Name == "RestoreAndClear" && m.Parameters.Count == 1)
                && cw558.Fields.Any(f => f.Name == "Entries")
                && cw558.Fields.Any(f => f.Name == "_scanned")
                && cwEntry558.Fields.Any(f => f.Name == "Go")
                && sm558.Methods.Any(m => m.Name == "WorldInSimRange" && m.Parameters.Count == 1)
                && sm558.Methods.Any(m => m.Name == "PositionIsInSimulatedChunk" && m.Parameters.Count == 1)
                && bp558.Methods.Any(m => m.Name == "NoteWindowMoved" && m.Parameters.Count == 0),
                "Together 5.5.8 CullWorld and SharedMain contract match CpuAdvSandboxFix");
        }
        var bridge = Types(ccl.MainModule.Types).Single(t => t.FullName == "CUCoreLib.Networking.MultiplayerBridge");
        foreach (var spec in new[] {
            ("Broadcast", new[] { "System.String", "System.Object", "System.Boolean", "System.Boolean" }),
            ("SendToServer", new[] { "System.String", "System.Object", "System.Boolean" }),
            ("RequestServer", new[] { "System.String", "System.Object", "System.Action`1<Newtonsoft.Json.Linq.JToken>", "System.Boolean" }),
            ("RegisterClientHandler", new[] { "System.String", "System.Action`1<Newtonsoft.Json.Linq.JToken>" }),
            ("RegisterServerHandler", new[] { "System.String", "System.Func`2<Newtonsoft.Json.Linq.JToken,Newtonsoft.Json.Linq.JToken>" }) })
            Check(bridge.Methods.Any(m => m.IsPublic && m.Name == spec.Item1 && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(spec.Item2)), "installed bridge signature matches: " + spec.Item1);

        Check(!DDEN.Shared.DdenGate.Blocked, "DdenGate.Blocked stays false under contract-first policy");

        // Universal custom battery codec & MPfix wiring
        Check(DDEN.MPfix.CustomBatteryCodec.IsVanillaBatteryName("None")
            && DDEN.MPfix.CustomBatteryCodec.IsVanillaBatteryName("smallbattery")
            && DDEN.MPfix.CustomBatteryCodec.IsVanillaBatteryName("mediumbattery")
            && DDEN.MPfix.CustomBatteryCodec.IsVanillaBatteryName("largebattery")
            && !DDEN.MPfix.CustomBatteryCodec.IsVanillaBatteryName("dden.loongnova.dragon-breath-cell"),
            "CustomBatteryCodec distinguishes vanilla and custom battery IDs");

        var codecA = new DDEN.MPfix.CustomBatteryCodec();
        var codecB = new DDEN.MPfix.CustomBatteryCodec();
        Check(!codecA.TryEncode("smallbattery", out _) && !codecA.TryEncode("", out _),
            "CustomBatteryCodec never overrides vanilla or empty battery IDs");
        string[] sampleCatalog =
        {
            "dden.loongnova.dragon-breath-cell",
            "other.mod.plasma-cell",
            "third.mod.nuclear-cell",
            "smallbattery"
        };
        codecA.PreloadCatalog(sampleCatalog);
        codecB.PreloadCatalog(sampleCatalog.Reverse());
        foreach (string id in new[] { "dden.loongnova.dragon-breath-cell", "other.mod.plasma-cell", "third.mod.nuclear-cell" })
        {
            Check(codecA.TryEncode(id, out byte codeA) && codeA >= DDEN.MPfix.CustomBatteryCodec.FirstCustomCode
                && codecB.TryEncode(id, out byte codeB) && codeA == codeB
                && codecA.TryDecode(codeA, out string decoded) && decoded == id,
                "CustomBatteryCodec preloads identically regardless of catalog order: " + id);
        }

        // Force two colliding hashes by filling many distinct IDs and verify zero collisions
        var collisionCodec = new DDEN.MPfix.CustomBatteryCodec();
        var seenCodes = new HashSet<byte>();
        for (int i = 0; i < 150; i++)
        {
            string id = "mod.battery." + i;
            Check(collisionCodec.TryEncode(id, out byte c) && seenCodes.Add(c)
                && collisionCodec.TryDecode(c, out string roundtrip) && roundtrip == id,
                "CustomBatteryCodec resolves hash collisions via linear probing");
        }

        // Peer-compatibility policy tests
        Check(DDEN.MPfix.CustomBatteryCodec.EvaluatePeerMode(true, false, false) == DDEN.MPfix.CustomBatteryCompatMode.Standalone,
            "EvaluatePeerMode returns Standalone when no peer battery patches exist");
        Check(DDEN.MPfix.CustomBatteryCodec.EvaluatePeerMode(true, false, true) == DDEN.MPfix.CustomBatteryCompatMode.CooperatingDoBattery,
            "EvaluatePeerMode returns CooperatingDoBattery when peer only patches DoBattery");
        Check(DDEN.MPfix.CustomBatteryCodec.EvaluatePeerMode(false, false, false) == DDEN.MPfix.CustomBatteryCompatMode.YieldToPeer,
            "EvaluatePeerMode returns YieldToPeer when Enum.TryParse<CurrentBattery> is already replaced or native");
        Check(DDEN.MPfix.CustomBatteryCodec.EvaluatePeerMode(true, true, true) == DDEN.MPfix.CustomBatteryCompatMode.YieldToPeer,
            "EvaluatePeerMode returns YieldToPeer when peer patches both sender sync and DoBattery");

        var mpfixPluginType = mpfix.MainModule.Types.Single(t => t.FullName == "DDEN.MPfix.MPfixPlugin");
        Check(mpfixPluginType.Fields.Any(f => f.Name == "CfgCustomBatteryCompat"),
            "MPfixPlugin defines CfgCustomBatteryCompat read-only switch");
        Check(mpfixPluginType.Fields.Any(f => f.Name == "CfgCclMpSaveFix"),
            "MPfixPlugin defines CfgCclMpSaveFix switch");
        var installRuntimeInstrs = mpfixPluginType
            .Methods.Single(m => m.Name == "InstallRuntimeSupport").Body.Instructions;
        Check(installRuntimeInstrs.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "CustomBatterySyncFix" && m.Name == "Install"),
            "MPfix runtime installation wires CustomBatterySyncFix");
        Check(installRuntimeInstrs.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "TogetherCompat" && m.Name == "EnsureInstalled"),
            "MPfix runtime installation wires TogetherCompat.EnsureInstalled");
        Check(installRuntimeInstrs.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "CclMpSaveFix" && m.Name == "Install"),
            "MPfix runtime installation wires CclMpSaveFix.Install");
        Check(!installRuntimeInstrs.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "TogetherMultiSlotSaveFix"),
            "MPfix runtime installation does not touch TogetherMultiSlotSaveFix");

        // CclMpSaveFix dependency check: requires CasualtiesMP + net.cucorelib, does not require CCL network bridge readiness.
        var cclSaveCfg = new ConfigFile(Path.Combine(Path.GetTempPath(), "dden-cclsavefix-test.cfg"), false);
        var cclSaveEntry = cclSaveCfg.Bind("联机修正", "CCL 联机存档兼容修复（CclMpSaveFix）", true);
        var cclSaveDepEntries = new ConfigEntryBase[] { cclSaveEntry };
        var depNoMp = new FeatureDependencies(cclSaveDepEntries, _ => false);
        var depMpNoCcl = new FeatureDependencies(cclSaveDepEntries, g => g == "CasualtiesMP");
        var depMpCclNoBridge = new FeatureDependencies(cclSaveDepEntries, _ => true, () => true, () => false);
        Check(!depNoMp.Available(cclSaveEntry), "CclMpSaveFix disabled when CasualtiesMP missing");
        Check(!depMpNoCcl.Available(cclSaveEntry) && depMpNoCcl.Reason(cclSaveEntry).Contains("缺少社区前置"),
            "CclMpSaveFix disabled when CUCoreLib missing");
        Check(depMpCclNoBridge.Available(cclSaveEntry),
            "CclMpSaveFix remains available when CCL is loaded even if network bridge is not ready");

        // Mono.Cecil contract checks against installed Together
        var savesType = nativeTypes["Together.SavesystemPatch"];
        bool hasWriteBody = savesType.Methods.Any(m => m.Name == "WriteSaveForBody" || m.Name == "WriteBodyFile");
        bool hasLoadField = savesType.Fields.Any(f => f.Name == "ContextLoadingFile" || f.Name == "LastLoadedFile");
        Check(hasWriteBody && hasLoadField,
            "installed Together SavesystemPatch exposes supported write method and load context field");

        // Mono.Cecil contract checks against installed Together 5.5.9
        var syncInfoType = nativeTypes["Together.SyncInfo"];
        Check(syncInfoType.Methods.Any(m => m.Name == "InactiveChanged")
            && syncInfoType.Methods.Any(m => m.Name == "WriteObjectIntoPacket")
            && syncInfoType.Methods.Any(m => m.Name == "DoBattery"),
            "installed Together SyncInfo exposes InactiveChanged, WriteObjectIntoPacket, and DoBattery");
        Check(nativeTypes["Together.Con"].Methods.Any(m => m.Name == "UpdatePlayerListAutocomplete")
            && nativeTypes["Together.Con"].Methods.Any(m => m.Name == "TryGetPlayerFromPartialName"),
            "installed Together.Con exposes UpdatePlayerListAutocomplete and TryGetPlayerFromPartialName");

        // Console Chinese autocomplete & partial lookup hooks
        Check(name.Methods.Any(m => m.Name == "InstallConsoleHooks")
            && name.Methods.Any(m => m.Name == "RepairConsoleAutocomplete")
            && name.Methods.Any(m => m.Name == "FindPlayerByDisplayName")
            && name.Methods.Any(m => m.Name == "PrepareConsoleFonts"),
            "PlayerNameRepair includes Together.Con console autocomplete/lookup/font hooks");
    }
}
