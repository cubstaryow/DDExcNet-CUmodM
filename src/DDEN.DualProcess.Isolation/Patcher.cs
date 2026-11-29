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
        private static bool _active, _patched;
        private static FileStream _lease;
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
            }
            catch (Exception error) { Abort(error); }
        }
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
