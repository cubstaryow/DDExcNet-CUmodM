using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace DDEN.ModLoader
{
    internal sealed class CapabilityEntry
    {
        internal string Key, AssemblyName, TypeName, MethodName, Phase, Flags, Reason, Mvid;
        internal bool Protected;
        internal MethodInfo Method;
    }

    internal sealed class CapabilityScanResult
    {
        internal readonly List<CapabilityEntry> Entries = new List<CapabilityEntry>();
        internal bool Truncated;
    }

    // Metadata only: never instantiate a plugin, invoke a method or read a static field.
    // An absence of known hazards is NOT proof that changing invocation frequency is safe.
    internal static class CapabilityScanner
    {
        internal const int MaximumEntriesPerAssembly = 128;
        [Flags]
        private enum Capability
        {
            None = 0, Scan = 1, Physics = 2, Network = 4, Input = 8, UI = 16,
            FileIO = 32, Threading = 64, Reflection = 128, Timing = 256, StateWrite = 512, Unknown = 1024
        }
        private const Capability Critical = Capability.Physics | Capability.Network | Capability.Input | Capability.UI
            | Capability.FileIO | Capability.Threading | Capability.Reflection | Capability.Timing;
        private static readonly Dictionary<short, OpCode> Opcodes = BuildOpcodes();
        private static readonly string[] Phases = { "Update", "LateUpdate", "FixedUpdate" };

        internal static List<CapabilityEntry> Scan(Assembly assembly) => Scan(assembly, MaximumEntriesPerAssembly).Entries;

        internal static CapabilityScanResult Scan(Assembly assembly, int entryLimit)
        {
            var result = new CapabilityScanResult();
            var entries = result.Entries;
            entryLimit = Math.Max(0, Math.Min(MaximumEntriesPerAssembly, entryLimit));
            if (assembly == null || assembly.IsDynamic) return result;
            string name = assembly.GetName().Name;
            if (ExcludedAssembly(name)) return result;
            Type[] types;
            bool incomplete = false;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException error) { types = error.Types; incomplete = true; }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in types)
            {
                if (type == null || type.ContainsGenericParameters || !IsBehaviour(type)) continue;
                foreach (string phase in Phases)
                {
                    MethodInfo method;
                    try { method = type.GetMethod(phase, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, Type.EmptyTypes, null); }
                    catch { continue; }
                    if (!EligibleShape(method) || method.DeclaringType.Assembly != assembly) continue;
                    // ReflectedType differs when an inherited callback is obtained from
                    // a derived component. The declaration/token is the actual hook.
                    string mvid = method.Module.ModuleVersionId.ToString("D");
                    string key = mvid + ":" + method.MetadataToken.ToString("X8");
                    if (!seen.Add(key)) continue;
                    method = method.DeclaringType.GetMethod(method.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                        null, Type.EmptyTypes, null);
                    if (method == null) continue;
                    // A full catalog is not necessarily truncated. Confirm one additional
                    // unique declaration before reporting a limit; do not analyze the overflow.
                    if (entries.Count >= entryLimit) { result.Truncated = true; return result; }
                    int work = 0;
                    Capability capabilities = Analyze(method, assembly, new HashSet<MethodBase>(), 0, ref work);
                    if (incomplete) capabilities |= Capability.Unknown;
                    bool fixedStep = phase == "FixedUpdate";
                    bool guarded = fixedStep || (capabilities & Critical) != 0;
                    entries.Add(new CapabilityEntry
                    {
                        Key = key, AssemblyName = name,
                        TypeName = method.DeclaringType.FullName, MethodName = method.Name, Phase = phase,
                        Flags = capabilities.ToString(), Protected = guarded, Mvid = mvid, Method = method,
                        Reason = fixedStep ? "fixed_step_preserved" : guarded ? "critical_capability"
                            : (capabilities & Capability.Unknown) != 0 ? "incomplete_analysis_explicit_opt_in" : "frequency_change_requires_opt_in"
                    });
                }
            }
            return result;
        }

        internal static bool ExcludedAssembly(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            foreach (string prefix in new[] { "DDEN", "DDExcNet", "BepInEx", "Unity", "System", "Microsoft", "Mono", "Harmony", "0Harmony", "mscorlib", "netstandard" })
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsBehaviour(Type type)
        {
            try
            {
                for (int depth = 0; type != null && depth < 64; depth++, type = type.BaseType)
                    if (type.FullName == "UnityEngine.MonoBehaviour") return true;
            }
            catch { }
            return false;
        }

        private static bool EligibleShape(MethodInfo method)
        {
            if (method == null || method.IsStatic || method.IsAbstract || method.IsGenericMethod || method.ContainsGenericParameters
                || method.ReturnType != typeof(void) || method.GetParameters().Length != 0
                || (method.Attributes & MethodAttributes.PinvokeImpl) != 0) return false;
            try { return method.GetMethodBody() != null; } catch { return false; }
        }

        private static Capability Analyze(MethodBase method, Assembly root, HashSet<MethodBase> visited, int depth, ref int work)
        {
            if (depth > 6 || work >= 16384 || visited.Count >= 128) return Capability.Unknown;
            if (!visited.Add(method)) return Capability.None;
            byte[] il;
            try { il = method.GetMethodBody()?.GetILAsByteArray(); }
            catch { return Capability.Unknown; }
            if (il == null) return Capability.Unknown;
            Capability result = Capability.None;
            int position = 0;
            try
            {
                while (position < il.Length)
                {
                    if (++work > 16384) return result | Capability.Unknown;
                    short code = il[position++];
                    if (code == 0xfe) code = (short)(0xfe00 | il[position++]);
                    if (!Opcodes.TryGetValue(code, out OpCode opcode)) return result | Capability.Unknown;
                    if (opcode == OpCodes.Stfld || opcode == OpCodes.Stsfld || opcode == OpCodes.Stobj
                        || opcode.Name.StartsWith("stelem", StringComparison.Ordinal) || opcode.Name.StartsWith("stind", StringComparison.Ordinal))
                        result |= Capability.StateWrite;
                    if (opcode == OpCodes.Calli) result |= Capability.Unknown;
                    int size;
                    switch (opcode.OperandType)
                    {
                        case OperandType.InlineNone: size = 0; break;
                        case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: size = 1; break;
                        case OperandType.InlineVar: size = 2; break;
                        case OperandType.InlineI8: case OperandType.InlineR: size = 8; break;
                        case OperandType.InlineSwitch:
                            if (position + 4 > il.Length) return result | Capability.Unknown;
                            int count = BitConverter.ToInt32(il, position);
                            if (count < 0 || count > (il.Length - position - 4) / 4) return result | Capability.Unknown;
                            size = 4 + count * 4; break;
                        default: size = 4; break;
                    }
                    if (position + size > il.Length) return result | Capability.Unknown;
                    if (opcode.OperandType == OperandType.InlineMethod)
                    {
                        MethodBase called;
                        try
                        {
                            called = method.Module.ResolveMethod(BitConverter.ToInt32(il, position),
                                method.DeclaringType?.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null);
                        }
                        catch { called = null; }
                        if (called == null) result |= Capability.Unknown;
                        else
                        {
                            result |= Classify(called);
                            if (called.DeclaringType?.Assembly == root)
                                result |= Analyze(called, root, visited, depth + 1, ref work);
                            else if (!RecognizedExternal(called)) result |= Capability.Unknown;
                            if (called is MethodInfo info && info.IsVirtual && !info.IsFinal && !(info.DeclaringType?.IsSealed ?? false))
                                result |= Capability.Unknown;
                        }
                    }
                    position += size;
                }
            }
            catch { result |= Capability.Unknown; }
            return result;
        }

        private static Capability Classify(MethodBase method)
        {
            string type = method.DeclaringType?.FullName ?? "", name = method.Name;
            string assembly = method.DeclaringType?.Assembly.GetName().Name ?? "";
            Capability result = Capability.None;
            if (type.StartsWith("UnityEngine.", StringComparison.Ordinal))
            {
                if (name.StartsWith("FindObject", StringComparison.Ordinal) || name.StartsWith("GetComponent", StringComparison.Ordinal)
                    || name == "GetRootGameObjects" || name == "FindObjectsOfTypeAll") result |= Capability.Scan;
                if (type.IndexOf("Physics", StringComparison.Ordinal) >= 0 || type.IndexOf("Rigidbody", StringComparison.Ordinal) >= 0
                    || type.IndexOf("Collider", StringComparison.Ordinal) >= 0 || type.IndexOf("Joint", StringComparison.Ordinal) >= 0)
                    result |= Capability.Physics;
                if (type.StartsWith("UnityEngine.Input", StringComparison.Ordinal) || type == "UnityEngine.Event") result |= Capability.Input;
                if (type.StartsWith("UnityEngine.GUI", StringComparison.Ordinal) || type.StartsWith("UnityEngine.UI.", StringComparison.Ordinal)
                    || type.StartsWith("UnityEngine.EventSystems.", StringComparison.Ordinal)) result |= Capability.UI;
                if (type == "UnityEngine.Time") result |= Capability.Timing;
                if (name == "StartCoroutine" || name == "Invoke" || name == "InvokeRepeating") result |= Capability.Threading;
                if (type.StartsWith("UnityEngine.Networking.", StringComparison.Ordinal)) result |= Capability.Network;
            }
            if (type.StartsWith("Steamworks.", StringComparison.Ordinal) || type.StartsWith("LiteNetLib.", StringComparison.Ordinal)
                || type.StartsWith("LiteEntitySystem.", StringComparison.Ordinal) || type.StartsWith("System.Net.", StringComparison.Ordinal)
                || type.StartsWith("Together.Net", StringComparison.Ordinal) || type.StartsWith("Together.Sync", StringComparison.Ordinal)
                || type.StartsWith("Together.Transport", StringComparison.Ordinal) || type.StartsWith("CUCoreLib.Multiplayer", StringComparison.Ordinal)
                || assembly.IndexOf("Steamworks", StringComparison.OrdinalIgnoreCase) >= 0) result |= Capability.Network;
            if (type.StartsWith("System.IO.", StringComparison.Ordinal) || type == "UnityEngine.PlayerPrefs") result |= Capability.FileIO;
            if (type.StartsWith("System.Threading.", StringComparison.Ordinal)) result |= Capability.Threading;
            if (type.StartsWith("System.Reflection.", StringComparison.Ordinal) || type == "System.Activator" || typeof(Delegate).IsAssignableFrom(method.DeclaringType))
                result |= Capability.Reflection;
            if (type == "System.DateTime" || type == "System.Diagnostics.Stopwatch" || type == "System.Environment" && name.StartsWith("get_TickCount", StringComparison.Ordinal))
                result |= Capability.Timing;
            if (type.StartsWith("TMPro.", StringComparison.Ordinal) || type.StartsWith("UnityEngine.InputSystem.", StringComparison.Ordinal)) result |= Capability.UI;
            if (type.StartsWith("System.Collections.", StringComparison.Ordinal)
                && (name == "Add" || name == "Clear" || name == "Remove" || name == "RemoveAt" || name == "set_Item"
                    || name == "Enqueue" || name == "Dequeue" || name == "Push" || name == "Pop")) result |= Capability.StateWrite;
            return result;
        }

        private static bool RecognizedExternal(MethodBase method)
        {
            string name = method.DeclaringType?.FullName ?? "";
            return Classify(method) != Capability.None || name == "System.Object" || name == "System.String"
                || name == "System.Math" || name == "System.MathF" || name == "System.Convert"
                || name.StartsWith("System.Collections.", StringComparison.Ordinal)
                || name.StartsWith("UnityEngine.Vector", StringComparison.Ordinal) || name == "UnityEngine.Mathf";
        }

        private static Dictionary<short, OpCode> BuildOpcodes()
        {
            var result = new Dictionary<short, OpCode>();
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public))
                if (field.FieldType == typeof(OpCode)) { var opcode = (OpCode)field.GetValue(null); result[opcode.Value] = opcode; }
            return result;
        }
    }
}
