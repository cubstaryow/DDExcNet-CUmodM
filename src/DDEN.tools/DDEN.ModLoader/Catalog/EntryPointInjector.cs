using System;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DDEN.ModLoader
{
    // In-memory Cecil edits only. No Unity runtime type is resolved or loaded from this helper.
    internal static class EntryPointInjector
    {
        private const string TestedUnityMvid = "c39a522e-ee05-469b-8171-a6cfeb646c59";
        private const string ChainloaderName = "BepInEx.Bootstrap.Chainloader";
        private const string BootstrapName = "DDEN.ModLoader.Bootstrap";

        internal static bool TryInject(AssemblyDefinition assembly, out string reason, bool verifyIdentity = true)
        {
            reason = "entrypoint_unavailable";
            if (assembly == null || assembly.Name.Name != "UnityEngine.CoreModule") return false;
            var module = assembly.MainModule;
            if (verifyIdentity && module.Mvid.ToString("D") != TestedUnityMvid)
            { reason = "entrypoint_unreviewed_unity"; return false; }
            MethodDefinition initializer = null;
            foreach (var type in module.Types)
            {
                if (type.FullName != "UnityEngine.Application") continue;
                foreach (var method in type.Methods)
                {
                    if (method.Name != ".cctor") continue;
                    if (initializer != null) { reason = "entrypoint_ambiguous_initializer"; return false; }
                    initializer = method;
                }
            }
            if (initializer == null || !initializer.IsStatic || initializer.HasParameters || initializer.HasGenericParameters
                || initializer.ReturnType.FullName != "System.Void" || !initializer.HasBody)
            { reason = "entrypoint_initializer_shape"; return false; }

            Instruction initialize = null, start = null, existing = null;
            foreach (var instruction in initializer.Body.Instructions)
            {
                if (!(instruction.Operand is MethodReference method)) continue;
                if (method.DeclaringType.FullName == ChainloaderName && method.Name == "Initialize")
                {
                    if (initialize != null || !IsInitialize(instruction, method))
                    { reason = "entrypoint_initialize_signature"; return false; }
                    initialize = instruction;
                }
                else if (method.DeclaringType.FullName == ChainloaderName && method.Name == "Start")
                {
                    if (start != null || !IsStaticVoidCall(instruction, method, "BepInEx") || method.Parameters.Count != 0)
                    { reason = "entrypoint_start_signature"; return false; }
                    start = instruction;
                }
                else if (method.DeclaringType.FullName == BootstrapName && method.Name == "OnEngineReady")
                {
                    if (existing != null || !IsStaticVoidCall(instruction, method, "DDEN.ModLoader") || method.Parameters.Count != 0)
                    { reason = "entrypoint_existing_hook_shape"; return false; }
                    existing = instruction;
                }
            }
            if (initialize == null || start == null)
            { reason = "entrypoint_bepinex_sequence_missing"; return false; }
            if (existing != null)
            {
                bool exact = initialize.Next == existing && existing.Next == start;
                reason = exact ? "entrypoint_already_injected" : "entrypoint_existing_hook_position";
                return exact;
            }
            if (initialize.Next != start)
            { reason = "entrypoint_bepinex_sequence_changed"; return false; }

            int originalReferences = module.AssemblyReferences.Count;
            Instruction added = null;
            try
            {
                var callback = typeof(Bootstrap).GetMethod(nameof(Bootstrap.OnEngineReady), BindingFlags.Public | BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                if (callback == null || callback.ReturnType != typeof(void))
                { reason = "entrypoint_callback_unavailable"; return false; }
                added = Instruction.Create(OpCodes.Call, module.ImportReference(callback));
                // Keep all existing branch targets and exception-handler boundaries untouched.
                // A branch directly to Start still bypasses us; only successful Initialize fallthrough enters the callback.
                initializer.Body.GetILProcessor().InsertBefore(start, added);
                reason = "entrypoint_injected";
                return true;
            }
            catch (Exception error)
            {
                if (added != null && initializer.Body.Instructions.Contains(added)) initializer.Body.Instructions.Remove(added);
                while (module.AssemblyReferences.Count > originalReferences)
                    module.AssemblyReferences.RemoveAt(module.AssemblyReferences.Count - 1);
                reason = "entrypoint_injection_failed:" + error.GetType().Name;
                return false;
            }
        }

        private static bool IsInitialize(Instruction instruction, MethodReference method)
        {
            return IsStaticVoidCall(instruction, method, "BepInEx") && method.Parameters.Count == 3
                && method.Parameters[0].ParameterType.FullName == "System.String"
                && method.Parameters[1].ParameterType.FullName == "System.Boolean"
                && method.Parameters[2].ParameterType.FullName == "System.Collections.Generic.ICollection`1<BepInEx.Logging.LogEventArgs>";
        }
        private static bool IsStaticVoidCall(Instruction instruction, MethodReference method, string assembly)
        {
            return instruction.OpCode == OpCodes.Call && !method.HasThis && !method.ExplicitThis && !method.HasGenericParameters
                && !(method is GenericInstanceMethod) && method.CallingConvention == MethodCallingConvention.Default
                && method.ReturnType.FullName == "System.Void" && method.DeclaringType.Scope is AssemblyNameReference reference
                && reference.Name == assembly;
        }
    }
}
