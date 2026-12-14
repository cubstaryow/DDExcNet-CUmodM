using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DDEN.DualProcess.Isolation
{
    // Opt-in clone-only preloader; no Unity runtime or Harmony references.
    public static class Patcher
    {
        private static bool _active, _patched, _consoleHookRegistered;
        private static FileStream _lease;
        public static bool DedicatedConsoleSuppressed { get; private set; }
        public static string LastSuppressionError { get; private set; }
        public static IEnumerable<string> TargetDLLs => _active ? new[] { "UnityEngine.CoreModule.dll" } : Array.Empty<string>();
        public static void Initialize()
        {
            string root = Path.GetFullPath(BepInEx.Paths.GameRootPath);
            if (Environment.GetEnvironmentVariable("DDEN_DUAL_PROCESS") != "1" && !File.Exists(Path.Combine(root, "dden-instance.txt"))) return;
            try
            {
                string role = File.ReadAllText(Path.Combine(root, "dden-instance.txt")).Trim();
                if (role != "server" && role != "client") throw new InvalidDataException("Invalid clone role");
                string profile = Path.Combine(root, "DDEN-Profile");
                Directory.CreateDirectory(profile);
                if ((new DirectoryInfo(profile).Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Profile must not be a linked directory");
                _lease = new FileStream(Path.Combine(profile, "instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                ProfileRuntime.Initialize(profile);
                _active = true;
                if (role == "server" && ShouldSuppressDedicatedConsole(root)) RegisterDedicatedConsoleSuppression();
            }
            catch (Exception error) { Abort(error); }
        }
        public static bool ShouldSuppressDedicatedConsole(string root)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(root)) return true;
                string cfg = Path.Combine(root, "BepInEx", "config", "com.dden.servermanager.support.cfg");
                if (!File.Exists(cfg)) return true;
                bool inConsole = false;
                foreach (string raw in File.ReadLines(cfg))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    if (line[0] == '[' && line[line.Length - 1] == ']')
                    {
                        inConsole = string.Equals(line, "[Console]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inConsole) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    if (!string.Equals(key, "SuppressDedicatedConsole", StringComparison.OrdinalIgnoreCase)) continue;
                    string value = line.Substring(eq + 1).Trim();
                    if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) || value == "0") return false;
                    return true;
                }
            }
            catch { }
            return true;
        }
        private static void RegisterDedicatedConsoleSuppression()
        {
            if (_consoleHookRegistered) return;
            _consoleHookRegistered = true;
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    if (string.Equals(assembly.GetName().Name, "CasualtiesMP", StringComparison.OrdinalIgnoreCase))
                        TrySuppressDedicatedConsole(assembly);
                AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            }
            catch { }
        }
        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            try
            {
                var assembly = args?.LoadedAssembly;
                if (assembly != null && string.Equals(assembly.GetName().Name, "CasualtiesMP", StringComparison.OrdinalIgnoreCase))
                    TrySuppressDedicatedConsole(assembly);
            }
            catch { }
        }
        public static bool TrySuppressDedicatedConsole(Assembly mpAssembly, Assembly harmonyAssembly = null)
        {
            try
            {
                Type dc = mpAssembly?.GetType("Together.DedicatedConsole", throwOnError: false);
                MethodInfo open = dc?.GetMethod("Open", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (open == null) { LastSuppressionError = "DedicatedConsole.Open not found"; return false; }
                Assembly harmonyAsm = harmonyAssembly ?? AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, "0Harmony", StringComparison.OrdinalIgnoreCase));
                Type harmonyType = harmonyAsm?.GetType("HarmonyLib.Harmony", throwOnError: false)
                    ?? Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: false);
                Type harmonyMethodType = harmonyAsm?.GetType("HarmonyLib.HarmonyMethod", throwOnError: false)
                    ?? Type.GetType("HarmonyLib.HarmonyMethod, 0Harmony", throwOnError: false);
                if (harmonyType == null || harmonyMethodType == null) { LastSuppressionError = "0Harmony types not found"; return false; }
                object harmony = Activator.CreateInstance(harmonyType, new object[] { "com.dden.dualprocess.isolation.noconsole" });
                MethodInfo skip = typeof(Patcher).GetMethod(nameof(SkipDedicatedConsoleOpen), BindingFlags.NonPublic | BindingFlags.Static);
                object prefix = Activator.CreateInstance(harmonyMethodType, new object[] { skip });
                MethodInfo patchMethod = harmonyType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(m => m.Name == "Patch")
                    .Select(m => (Method: m, Params: m.GetParameters()))
                    .Where(x => x.Params.Length >= 2
                        && x.Params[0].ParameterType == typeof(MethodBase)
                        && x.Params[1].ParameterType == harmonyMethodType
                        && x.Params.Skip(2).All(p => p.ParameterType == harmonyMethodType))
                    .OrderBy(x => x.Params.Length)
                    .Select(x => x.Method)
                    .FirstOrDefault();
                if (patchMethod == null) { LastSuppressionError = "Harmony.Patch overload not found"; return false; }
                var ps = patchMethod.GetParameters();
                object[] callArgs = new object[ps.Length];
                callArgs[0] = open;
                callArgs[1] = prefix;
                patchMethod.Invoke(harmony, callArgs);
                DedicatedConsoleSuppressed = true;
                LastSuppressionError = null;
                return true;
            }
            catch (Exception error) { LastSuppressionError = error.ToString(); return false; }
        }
        private static bool SkipDedicatedConsoleOpen() => false;
        public static void Patch(AssemblyDefinition assembly)
        {
            if (!_active) return;
            try { Rewrite(assembly); _patched = true; }
            catch (Exception error) { Abort(error); }
        }
        public static void Finish()
        {
            if (!_active) return;
            if (!_patched) { Abort(new InvalidOperationException("Isolation target was not patched")); return; }
            File.WriteAllText(Path.Combine(ProfileRuntime.GetDataPath(), "isolation-ready.txt"), "Managed data path and PlayerPrefs isolated");
        }
        private static void Abort(Exception error)
        {
            try { Console.Error.WriteLine("DDEN isolated instance refused to start: " + error); } catch { }
            // Only reached in an explicitly marked clone or launcher opt-in process.
            // Continuing into the original save paths would be unsafe.
            Environment.Exit(86);
        }
        public static void Rewrite(AssemblyDefinition assembly)
        {
            if (assembly.Name.Name != "UnityEngine.CoreModule" || assembly.MainModule.Mvid.ToString("D") != "c39a522e-ee05-469b-8171-a6cfeb646c59")
                throw new NotSupportedException("Unreviewed Unity engine; isolation not applied");
            var module = assembly.MainModule;
            var path = module.Types.Single(t => t.FullName == "UnityEngine.Application").Methods.Single(m => m.Name == "get_persistentDataPath");
            var prefs = module.Types.Single(t => t.FullName == "UnityEngine.PlayerPrefs").Methods.Where(m => m.IsStatic).ToArray();
            var replacements = new List<(MethodDefinition Target, MethodInfo Source)>();
            replacements.Add((path, typeof(ProfileRuntime).GetMethod(nameof(ProfileRuntime.GetDataPath))));
            foreach (var method in prefs)
            {
                var candidate = typeof(ProfileRuntime).GetMethods(BindingFlags.Public | BindingFlags.Static).SingleOrDefault(m => m.Name == method.Name
                    && m.ReturnType.FullName == method.ReturnType.FullName
                    && m.GetParameters().Select(p => p.ParameterType.FullName).SequenceEqual(method.Parameters.Select(p => p.ParameterType.FullName)));
                if (candidate == null) throw new NotSupportedException("Unreviewed PlayerPrefs method: " + method.FullName);
                replacements.Add((method, candidate));
            }
            if (prefs.Length != 16) throw new NotSupportedException("Unreviewed PlayerPrefs shape");
            foreach (var pair in replacements)
            {
                var method = pair.Target;
                method.ImplAttributes = Mono.Cecil.MethodImplAttributes.IL | Mono.Cecil.MethodImplAttributes.Managed;
                method.IsPInvokeImpl = false;
                method.Body = new Mono.Cecil.Cil.MethodBody(method);
                var il = method.Body.GetILProcessor();
                foreach (var parameter in method.Parameters) il.Append(il.Create(OpCodes.Ldarg, parameter));
                il.Append(il.Create(OpCodes.Call, module.ImportReference(pair.Source)));
                il.Append(il.Create(OpCodes.Ret));
            }
        }
    }
}
