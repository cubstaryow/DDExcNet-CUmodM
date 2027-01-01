using BepInEx.Configuration;
using BepInEx.Logging;
using DDEN.Shared;
using DDExcNet.CUmodM;
using UnityEngine;
using Mono.Cecil;
using Mono.Cecil.Cil;
using DLog = DDEN.Shared.Log;

int checks = 0;
var panelMouse = new PanelMouseState();
Check(!panelMouse.Active, "closed panel leaves mouse alone");
panelMouse.Observe(true, k => k == KeyCode.Mouse1);
Check(panelMouse.Blocks(KeyCode.Mouse0) && panelMouse.Blocks(KeyCode.Mouse1)
    && !panelMouse.Blocks(KeyCode.Space), "modal blocks mouse attack including rebound buttons only");
panelMouse.Observe(false, k => true);
Check(!panelMouse.Blocks(KeyCode.Mouse0) && panelMouse.Blocks(KeyCode.Mouse1), "closing only retains the held button");
panelMouse.Observe(false, k => false);
Check(!panelMouse.Active && !panelMouse.Blocks(KeyCode.Mouse1), "release restores attacks");
void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
var busy = new HashSet<KeyCode>();
KeyCode Choose(KeyCode key = KeyCode.F11, bool modified = false, bool auto = true) => ManagerHotkeyPolicy.Choose(key, modified, auto, busy.Contains);
Check(Choose() == KeyCode.F11, "default F11 retained when free");
foreach (var key in new[] { KeyCode.F11, KeyCode.F10, KeyCode.F9, KeyCode.F8, KeyCode.F7, KeyCode.F6, KeyCode.F5, KeyCode.F4, KeyCode.F3, KeyCode.F2 })
{ busy.Add(key); Check((int)Choose() == (int)key - 1, "conflict walks downwards: " + key); }
busy.Add(KeyCode.F1); Check(Choose() == KeyCode.F10, "all occupied still yields a usable key (never empty, never F12)");
busy.Clear(); Check(Choose(KeyCode.F12, auto:false) == KeyCode.F10, "F12 stays reserved; falls back to the preferred key even with auto-fix off");
Check(Choose(KeyCode.None) != KeyCode.None, "empty binding is replaced by a usable key (never empty)");
Check(Choose(KeyCode.Insert) == KeyCode.Insert, "custom free key is retained");
busy.Add(KeyCode.F11); Check(Choose(modified:true) == KeyCode.F11 && Choose(auto:false) == KeyCode.F11, "modified binding and manual conflict policy retained");

var capture = new ShortcutCapture();
Check(capture.TryRead(k => k == KeyCode.F8, k => k == KeyCode.LeftControl, out var alone)
    && alone.MainKey == KeyCode.F8 && !alone.Modifiers.Any(), "stale held Ctrl cannot turn F8 into a chord");
capture = new ShortcutCapture();
Check(!capture.TryRead(k => k == KeyCode.LeftControl || k == KeyCode.Mouse0,
    k => k == KeyCode.LeftControl, out _), "modifier and mouse do not finish capture");
Check(capture.TryRead(k => k == KeyCode.F8 || k == KeyCode.RightShift,
    k => k == KeyCode.LeftControl || k == KeyCode.RightShift, out var chord)
    && chord.MainKey == KeyCode.F8 && chord.Modifiers.Count() == 2
    && ManagerHotkeyInput.Matches(chord, KeyCode.F8, k => k == KeyCode.LeftControl || k == KeyCode.RightShift),
    "prior-frame Ctrl plus same-frame Shift and F8 capture a usable chord");
capture = new ShortcutCapture();
capture.TryRead(k => k == KeyCode.LeftAlt, k => k == KeyCode.LeftAlt, out _);
Check(capture.TryRead(k => k == KeyCode.F8, _ => false, out var released)
    && !released.Modifiers.Any(), "released Alt is excluded");
var heldKeys = new HashSet<KeyCode>();
Func<KeyCode, bool> held = heldKeys.Contains;
var plainShortcut = new KeyboardShortcut(KeyCode.F11);
var ctrlShortcut = new KeyboardShortcut(KeyCode.F11, KeyCode.LeftControl);
Check(ManagerHotkeyInput.Matches(plainShortcut, KeyCode.F11, held), "plain shortcut matches GUI keydown without requiring polled down state");
Check(!ManagerHotkeyInput.Matches(plainShortcut, KeyCode.F10, held), "unrelated event cannot toggle manager");
Check(!ManagerHotkeyInput.Matches(KeyboardShortcut.Empty, KeyCode.None, held), "disabled shortcut never matches");
heldKeys.Add(KeyCode.W); heldKeys.Add(KeyCode.JoystickButton0);
Check(ManagerHotkeyInput.Matches(plainShortcut, KeyCode.F11, held), "movement and controller buttons do not veto global UI shortcut");
Check(!ManagerHotkeyInput.Matches(ctrlShortcut, KeyCode.F11, held), "configured modifier remains required");
heldKeys.Add(KeyCode.LeftControl);
Check(ManagerHotkeyInput.Matches(ctrlShortcut, KeyCode.F11, held), "configured combo works while movement and controller keys are held");
Check(!ManagerHotkeyInput.Matches(plainShortcut, KeyCode.F11, held), "extra control modifier does not activate plain shortcut");
heldKeys.Add(KeyCode.LeftShift);
Check(!ManagerHotkeyInput.Matches(ctrlShortcut, KeyCode.F11, held), "extra shift preserves distinction between shortcuts");
heldKeys.Clear();
var unusualShortcut = new KeyboardShortcut(KeyCode.F11, KeyCode.K);
Check(!ManagerHotkeyInput.Matches(unusualShortcut, KeyCode.F11, held), "non-modifier configured companion remains required");
heldKeys.Add(KeyCode.K);
Check(ManagerHotkeyInput.Matches(unusualShortcut, KeyCode.F11, held), "custom companion key remains supported");
heldKeys.Clear(); heldKeys.Add(KeyCode.F11);
var hotkey = new ManagerHotkeyInput();
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 10, 1, freshPress:true), "polled down edge opens manager");
Check(hotkey.HandledPress && !hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 10, 1), "same frame GUI fallback cannot close manager again");
hotkey.ObserveHeld(true, true);
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 20, 2), "held key and GUI repeat never toggle twice");
heldKeys.Clear(); hotkey.ObserveHeld(false, true); heldKeys.Add(KeyCode.F11);
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 21, 2.1), "release then press toggles again");
hotkey.Release(); heldKeys.Clear();
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 30, 3), "GUI event can open manager when polling missed keydown");
hotkey.ObserveHeld(false, true);
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 31, 4), "GUI-only press stays latched across polling frames to reject auto repeat");
hotkey.Release();
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 32, 4.1), "GUI keyup release permits next GUI press");
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 33, 5, freshPress:true), "new polled edge recovers when previous GUI keyup was consumed");
hotkey.Release();
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 33, 5.05), "one frame cannot toggle twice even with a release event");
hotkey.Release();
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 34, 5.1), "quarter-second debounce remains active");
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 35, 6), "rejected rapid press does not become delayed auto-repeat toggle");
hotkey.Release();
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, true, 40, 7), "key capture blocks a manager toggle");
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 41, 8), "captured key cannot toggle on later repeat");
hotkey.ObserveHeld(false, false);
Check(hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 42, 9), "focus loss clears stale latch");
hotkey.Release(); heldKeys.Add(KeyCode.LeftAlt);
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 43, 10), "wrong modifiers reject keydown");
heldKeys.Clear();
Check(!hotkey.TryTrigger(plainShortcut, KeyCode.F11, held, false, 44, 11), "releasing wrong modifier alone does not turn repeat into valid press");

using var manager = new ManualLogSource("Manager");
using var tracker = new ManualLogSource("Perf");
using var module = new ManualLogSource("Module");
var managerLines = new List<LogEventArgs>(); var trackerLines = new List<LogEventArgs>(); var moduleLines = new List<LogEventArgs>();
manager.LogEvent += (_, e) => managerLines.Add(e); tracker.LogEvent += (_, e) => trackerLines.Add(e); module.LogEvent += (_, e) => moduleLines.Add(e);
var channel = DLog.For(module, "MPfix");
DLog.RegisterSink("manager", manager, 10); DLog.Verbose = false;
channel.Warn("warning"); Check(managerLines.Count == 1 && moduleLines.Count == 0, "all module logs flow to manager without tracker");
DLog.RegisterSink("perf", tracker, 20); DLog.Attach(manager,"Shared",false);
channel.Error("error"); DLog.Info("shared");
Check(trackerLines.Count == 2 && trackerLines[0].Data.ToString().Contains("[MPfix]") && trackerLines[0].Level == LogLevel.Error, "tracker receives original module tag and error level");
channel.Debug("hidden"); Check(trackerLines.Count == 2, "global verbosity starts off");
DLog.Verbose = true; var later = DLog.For(module,"Later",false); later.Debug("shown");
Check(trackerLines.Count == 3 && channel.Verbose && later.Verbose, "manager toggle applies immediately to existing and later channels");
DLog.RegisterSink("manager",manager,10); channel.Info("still perf"); Check(trackerLines.Count == 4, "manager load order cannot steal tracker sink");
DLog.UnregisterSink("perf"); channel.Info("fallback"); Check(managerLines.Count == 2, "tracker unload restores manager sink");
DLog.UnregisterSink("manager");
string temp = Path.Combine(Path.GetTempPath(),"dden-policy-"+Guid.NewGuid().ToString("N")+".cfg");
try
{
    File.WriteAllText(temp,"[UI]\nStandaloneKey = F9\nScale = 1.75\n[Debug]\nVerbose = true\n");
    string oldPath = temp + ".legacy";
    try
    {
        File.WriteAllText(oldPath, "[UI]\nScale = 2\nLegacy = true\n[Other]\nLegacy = true\n");
        var migrated = new ConfigFile(temp, false) { SaveOnConfigSet = false };
        ConfigImport.ImportMissing(migrated, Path.GetFileName(oldPath), "UI");
        Check(migrated.Bind("UI", "Legacy", false).Value && migrated.Bind("UI", "Scale", 1f).Value == 1.75f
            && !migrated.Bind("Other", "Legacy", false).Value, "legacy import only supplies missing settings in approved sections");
    }
    finally { File.Delete(oldPath); }
    var config = new ConfigFile(temp,false); var keep = config.Bind("UI","Scale",1f);
    ConfigMigration.Retire(config,"UI/StandaloneKey","Debug/Verbose");
    var toggle = config.Bind("UI","ToggleKey",plainShortcut);
    toggle.Value = chord;
    config.Save();
    var restored = new ConfigFile(temp,false).Bind("UI","ToggleKey",plainShortcut).Value;
    Check(restored.MainKey == chord.MainKey && restored.Modifiers.ToHashSet().SetEquals(chord.Modifiers),
        "captured shortcut survives a real configuration reload");
    var saved = File.ReadAllText(temp);
    Check(!saved.Contains("StandaloneKey") && !saved.Contains("Verbose"), "orphaned retired definitions are removed from saved config");
    Check(saved.Contains("Scale") && keep.Value == 1.75f, "unrelated existing user setting is retained");
    var bound = config.Bind("UI","OldBound",true); ConfigMigration.Retire(config,"UI/OldBound");
    Check(!config.ContainsKey(new ConfigDefinition("UI","OldBound")), "bound retired definitions are removed too");
}
finally { if(File.Exists(temp)) File.Delete(temp); }

string root = Path.GetFullPath(".");
var modules = new[] { ("DDExcNet.CUmodM","DDExcNet-CUmodM"), ("DDEN.MPfix","DDEN.MPfix"), ("DDEN.tools/DDEN.NetPerfTracker","DDEN.NetPerfTracker"), ("DDEN.LoongNova","DDEN.LoongNova"), ("DDEN.tools/DDEN.SaveEditor","DDEN.SaveEditor"), ("DDEN.UnitListMgr","DDEN.UnitListMgr") };
foreach(var (folder,binary) in modules)
{
    using var assembly = AssemblyDefinition.ReadAssembly(Path.Combine(root,"src",folder,"bin/Release",binary+".dll"));
    var plugin = assembly.MainModule.Types.Single(t=>t.CustomAttributes.Any(a=>a.AttributeType.Name=="BepInPlugin"));
    var pluginVersion = (string)plugin.CustomAttributes.Single(a=>a.AttributeType.Name=="BepInPlugin").ConstructorArguments[2].Value;
    Check(Version.Parse(pluginVersion) == new Version(assembly.Name.Version.Major,assembly.Name.Version.Minor,assembly.Name.Version.Build), "loader and assembly versions match: "+binary);
    var awake = plugin.Methods.Single(m=>m.Name=="Awake");
    var configBinds = awake.Body.Instructions.Where(i=>i.Operand is MethodReference m && m.Name=="Bind").ToArray();
    if(binary!="DDExcNet-CUmodM")
        Check(!awake.Body.Instructions.Any(i=>i.Operand is MethodReference m && m.Name=="DrawStandalone"), "no standalone UI load: "+binary);
    Check(!plugin.Methods.Any(m=>m.HasBody && m.Body.Instructions.Any(i=>i.Operand is MethodReference call && call.Name=="DrawStandalone")), "all module windows route through manager: "+binary);
    if(binary=="DDEN.MPfix") Check(!assembly.MainModule.Types.Any(t=>t.Name.StartsWith("InventoryRetry")), "retired client sync patch removed from assembly");
    if(binary == "DDEN.NetPerfTracker")
    {
        const string key = "启用采样（Enabled）";
        var all = awake.Body.Instructions; int at=all.ToList().FindIndex(i=>i.Operand is string s && s==key);
        Check(at>=0 && all[at+1].OpCode==OpCodes.Ldc_I4_0, "performance master defaults off: "+folder);
        int cpu=all.ToList().FindIndex(i=>i.Operand is string s && s=="CPU与GPU阶段计时");
        Check(cpu>=0 && all[cpu+1].OpCode==OpCodes.Ldc_I4_1,"CPU stage tracking defaults on");
    }
}
Console.WriteLine("PASS "+checks+" manager policy/config/logging checks; no game started");
