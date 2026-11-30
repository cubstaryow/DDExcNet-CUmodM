using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DDEN.ModLoader;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class EntryPointTests
{
    private static void Check(bool value, string message) => Program.Check(value, message);
    internal static void Run()
    {
        using (var graph = new Graph())
        {
            var original = graph.Cctor.Body.Instructions.ToArray();
            Check(EntryPointInjector.TryInject(graph.Assembly, out var reason, false) && reason == "entrypoint_injected", "unique reviewed startup sequence accepts an engine-ready trampoline");
            var hook = graph.Init.Next;
            Check(hook.OpCode == OpCodes.Call && ((MethodReference)hook.Operand).Name == "OnEngineReady" && hook.Next == graph.Start,
                "trampoline occurs strictly after Initialize returns and before Start");
            Check(original.SequenceEqual(graph.Cctor.Body.Instructions.Where(instruction => instruction != hook)),
                "injection preserves every original instruction object and its order");
            // Source-linked tests own a different assembly identity; normalize only the
            // synthetic call reference to the identity used by the actual production DLL.
            NormalizeHookIdentity(graph, hook);
            int count = graph.Cctor.Body.Instructions.Count;
            Check(EntryPointInjector.TryInject(graph.Assembly, out reason, false) && reason == "entrypoint_already_injected"
                && graph.Cctor.Body.Instructions.Count == count, "canonical production trampoline is idempotent");
            using (var copy = AssemblyDefinition.ReadAssembly(new MemoryStream(Bytes(graph.Assembly))))
                Check(copy.MainModule.Types.Single(type => type.FullName == "UnityEngine.Application").Methods.Single(method => method.Name == ".cctor")
                    .Body.Instructions.Count(instruction => instruction.Operand is MethodReference method && method.Name == "OnEngineReady") == 1,
                    "Cecil serialization round-trips exactly one engine-ready call");
        }
        Reject("unknown Unity MVID", graph => { }, true);
        Reject("wrong target assembly", graph => graph.Assembly.Name.Name = "Assembly-CSharp");
        Reject("missing Application initializer", graph => graph.Application.Methods.Remove(graph.Cctor));
        Reject("ambiguous initializer", graph => graph.Application.Methods.Add(new MethodDefinition(".cctor", graph.Cctor.Attributes, graph.Module.TypeSystem.Void)));
        Reject("instance initializer", graph => graph.Cctor.IsStatic = false);
        Reject("initializer parameters", graph => graph.Cctor.Parameters.Add(new ParameterDefinition(graph.Module.TypeSystem.Int32)));
        Reject("Initialize wrong return", graph => ((MethodReference)graph.Init.Operand).ReturnType = graph.Module.TypeSystem.Int32);
        Reject("Initialize wrong argument", graph => ((MethodReference)graph.Init.Operand).Parameters[1].ParameterType = graph.Module.TypeSystem.Int32);
        Reject("Initialize wrong source assembly", graph => ((MethodReference)graph.Init.Operand).DeclaringType.Scope = new AssemblyNameReference("UnreviewedLoader", new Version(1, 0)));
        Reject("Initialize virtual dispatch", graph => graph.Init.OpCode = OpCodes.Callvirt);
        Reject("Start wrong return", graph => ((MethodReference)graph.Start.Operand).ReturnType = graph.Module.TypeSystem.Boolean);
        Reject("Start arguments", graph => ((MethodReference)graph.Start.Operand).Parameters.Add(new ParameterDefinition(graph.Module.TypeSystem.Int32)));
        Reject("missing Initialize", graph => graph.Cctor.Body.Instructions.Remove(graph.Init));
        Reject("duplicate Start", graph => graph.Cctor.Body.Instructions.Insert(5, Instruction.Create(OpCodes.Call, (MethodReference)graph.Start.Operand)));
        Reject("changed sequence", graph => graph.Cctor.Body.Instructions.Insert(4, Instruction.Create(OpCodes.Nop)));
        using (var graph = new Graph())
        {
            Check(EntryPointInjector.TryInject(graph.Assembly, out _, false), "branch/EH fixture accepts the sequence");
            var hook = graph.Init.Next; NormalizeHookIdentity(graph, hook);
            var branch = Instruction.Create(OpCodes.Br, graph.Start); graph.Cctor.Body.Instructions.Insert(0, branch);
            var handler = new ExceptionHandler(ExceptionHandlerType.Finally)
            { TryStart = graph.Init, TryEnd = graph.Start, HandlerStart = graph.Start, HandlerEnd = graph.Cctor.Body.Instructions.Last() };
            graph.Cctor.Body.ExceptionHandlers.Add(handler);
            Check(EntryPointInjector.TryInject(graph.Assembly, out _, false) && ReferenceEquals(branch.Operand, graph.Start)
                && ReferenceEquals(handler.TryStart, graph.Init) && ReferenceEquals(handler.TryEnd, graph.Start)
                && ReferenceEquals(handler.HandlerStart, graph.Start), "idempotent inspection never retargets branches or exception boundaries");
            graph.Cctor.Body.Instructions.Remove(hook);
            Check(EntryPointInjector.TryInject(graph.Assembly, out _, false) && ReferenceEquals(branch.Operand, graph.Start)
                && ReferenceEquals(handler.TryEnd, graph.Start) && ReferenceEquals(handler.HandlerStart, graph.Start),
                "fresh insertion preserves direct-to-Start branches and existing exception region boundaries");
        }
        Lifecycle(false, false, true, false);
        Lifecycle(true, false, true, false);
        Lifecycle(false, true, true, false);
        Lifecycle(false, false, false, false);
        Lifecycle(false, false, true, true);
    }

    private static void Reject(string description, Action<Graph> mutate, bool verify = false)
    {
        using (var graph = new Graph())
        {
            mutate(graph);
            var instructions = graph.Cctor.Body.Instructions.ToArray();
            var references = graph.Module.AssemblyReferences.ToArray();
            string operands = string.Join("\n", instructions.Select(instruction => instruction.ToString()));
            Check(!EntryPointInjector.TryInject(graph.Assembly, out _, verify)
                && instructions.SequenceEqual(graph.Cctor.Body.Instructions)
                && references.SequenceEqual(graph.Module.AssemblyReferences)
                && operands == string.Join("\n", graph.Cctor.Body.Instructions.Select(instruction => instruction.ToString())),
                "unrecognized entrypoint fails open without partial edits: " + description);
        }
    }

    private static void Lifecycle(bool failInitialize, bool failStart, bool inject, bool directStart)
    {
        using (var graph = new Graph())
        {
            if (inject) Check(EntryPointInjector.TryInject(graph.Assembly, out _, false), "owned executable fixture is instrumented");
            else Check(!EntryPointInjector.TryInject(graph.Assembly, out _, true), "unreviewed executable fixture retains its original startup path");
            if (directStart) graph.Cctor.Body.Instructions.Insert(0, Instruction.Create(OpCodes.Br, graph.Start));
            // Only owned synthetic IL is remapped here. No real Unity/BepInEx assembly
            // is loaded or invoked; this tests managed lifecycle and exception semantics.
            foreach (var instruction in graph.Cctor.Body.Instructions)
            {
                if (!(instruction.Operand is MethodReference called)) continue;
                string name = called.Name == "OnEngineReady" ? "Ready" : called.Name;
                instruction.Operand = graph.Module.ImportReference(typeof(OwnedLifecycle).GetMethod(name, BindingFlags.Static | BindingFlags.Public));
            }
            graph.Assembly.Name.Name = "OwnedLifecycle" + Guid.NewGuid().ToString("N");
            graph.Application.Namespace = "Owned"; graph.Application.Name = "Entry";
            OwnedLifecycle.Trace.Clear(); OwnedLifecycle.FailInitialize = failInitialize; OwnedLifecycle.FailStart = failStart;
            Exception caught = null;
            try
            {
                var loaded = System.Reflection.Assembly.Load(Bytes(graph.Assembly));
                RuntimeHelpers.RunClassConstructor(loaded.GetType("Owned.Entry").TypeHandle);
            }
            catch (Exception error) { caught = error; while (caught.InnerException != null) caught = caught.InnerException; }
            string expected = directStart ? "start" : failInitialize ? "initialize" : inject ? "initialize,ready,start" : "initialize,start";
            Check(string.Join(",", OwnedLifecycle.Trace) == expected, "actual owned IL preserves successful-init ordering and one call per stage: " + expected);
            Check(failInitialize || failStart ? ReferenceEquals(caught, OwnedLifecycle.Failure) : caught == null,
                "actual owned IL preserves original lifecycle exception identity without retry");
        }
    }

    private static void NormalizeHookIdentity(Graph graph, Instruction hook)
    {
        var reference = new AssemblyNameReference("DDEN.ModLoader", new Version(0, 1, 1, 0));
        graph.Module.AssemblyReferences.Add(reference);
        ((MethodReference)hook.Operand).DeclaringType.Scope = reference;
    }
    private static byte[] Bytes(AssemblyDefinition assembly)
    { using (var stream = new MemoryStream()) { assembly.Write(stream); return stream.ToArray(); } }
    private sealed class Graph : IDisposable
    {
        internal readonly AssemblyDefinition Assembly;
        internal ModuleDefinition Module => Assembly.MainModule;
        internal readonly TypeDefinition Application;
        internal readonly MethodDefinition Cctor;
        internal readonly Instruction Init, Start;
        internal Graph()
        {
            Assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("UnityEngine.CoreModule", new Version(0, 0)), "UnityEngine.CoreModule.dll", ModuleKind.Dll);
            Application = new TypeDefinition("UnityEngine", "Application", Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Abstract | Mono.Cecil.TypeAttributes.Sealed, Module.TypeSystem.Object);
            Module.Types.Add(Application);
            Cctor = new MethodDefinition(".cctor", Mono.Cecil.MethodAttributes.Private | Mono.Cecil.MethodAttributes.Static | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName, Module.TypeSystem.Void);
            Application.Methods.Add(Cctor);
            var owner = new AssemblyNameReference("BepInEx", new Version(5, 4, 23, 6)); Module.AssemblyReferences.Add(owner);
            var loader = new TypeReference("BepInEx.Bootstrap", "Chainloader", Module, owner);
            var initialize = new MethodReference("Initialize", Module.TypeSystem.Void, loader) { HasThis = false };
            initialize.Parameters.Add(new ParameterDefinition(Module.TypeSystem.String)); initialize.Parameters.Add(new ParameterDefinition(Module.TypeSystem.Boolean));
            var collection = new GenericInstanceType(new TypeReference("System.Collections.Generic", "ICollection`1", Module, Module.TypeSystem.CoreLibrary));
            collection.GenericArguments.Add(new TypeReference("BepInEx.Logging", "LogEventArgs", Module, owner));
            initialize.Parameters.Add(new ParameterDefinition(collection));
            Init = Instruction.Create(OpCodes.Call, initialize);
            Start = Instruction.Create(OpCodes.Call, new MethodReference("Start", Module.TypeSystem.Void, loader) { HasThis = false });
            foreach (var instruction in new[] { Instruction.Create(OpCodes.Ldnull), Instruction.Create(OpCodes.Ldc_I4_0), Instruction.Create(OpCodes.Ldnull), Init, Start, Instruction.Create(OpCodes.Ret) }) Cctor.Body.Instructions.Add(instruction);
        }
        public void Dispose() { Assembly.Dispose(); }
    }
}

public static class OwnedLifecycle
{
    public static readonly List<string> Trace = new List<string>();
    public static readonly Exception Failure = new InvalidOperationException("owned-startup-failure");
    public static bool FailInitialize, FailStart;
    public static void Initialize(string path, bool console, ICollection<BepInEx.Logging.LogEventArgs> events)
    { Trace.Add("initialize"); if (FailInitialize) throw Failure; }
    public static void Ready() { Trace.Add("ready"); }
    public static void Start() { Trace.Add("start"); if (FailStart) throw Failure; }
}
