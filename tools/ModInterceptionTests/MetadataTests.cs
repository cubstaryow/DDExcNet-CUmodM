using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class MetadataTests
{
    internal static void Run()
    {
        string game = Environment.GetEnvironmentVariable("CUMOD_GAME_DIR") ?? @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
        Version installedBepVersion;
        using (var bepin = AssemblyDefinition.ReadAssembly(Path.Combine(game, "BepInEx/core/BepInEx.dll")))
        {
            string installedBepMvid = bepin.MainModule.Mvid.ToString("D");
            installedBepVersion = bepin.Name.Version;
            bool supportedBep = bepin.Name.Version == new Version(5, 4, 23, 5) && installedBepMvid == "d1b92069-86c2-41dc-ad96-bb21eee55a97"
                || bepin.Name.Version == new Version(5, 4, 23, 6) && installedBepMvid == "83313e36-e388-498e-a597-9931cf0d08bb";
            Program.Check(supportedBep,
                "unreviewed BepInEx binary " + installedBepVersion + " / " + installedBepMvid);
            var type = bepin.MainModule.Types.Single(candidate => candidate.FullName == "BepInEx.Bootstrap.Chainloader");
            var start = type.Methods.Single(method => method.Name == "Start");
            Program.Check(start.IsStatic && start.Parameters.Count == 0 && start.ReturnType.FullName == "System.Void"
                && start.HasBody && start.Body.CodeSize == 1982, "real Chainloader.Start matches the reviewed managed entry shape and body size");
            var creations = start.Body.Instructions.Where(instruction => (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt)
                && instruction.Operand is MethodReference called && called.DeclaringType.FullName == "UnityEngine.GameObject"
                && called.Name == "AddComponent" && called.Parameters.Count == 1 && called.Parameters[0].ParameterType.FullName == "System.Type").ToArray();
            Program.Check(creations.Length == 1 && ((MethodReference)creations[0].Operand).ReturnType.FullName == "UnityEngine.Component",
                "real loader contains exactly one reviewed AddComponent(Type) callsite returning Component");
            int creationIndex = start.Body.Instructions.IndexOf(creations[0]);
            Program.Check(start.Body.Instructions.Take(creationIndex).Any(instruction => instruction.Operand is MethodReference called
                    && called.Name == "set_Item" && called.DeclaringType.FullName.StartsWith("System.Collections.Generic.Dictionary`2", StringComparison.Ordinal))
                && start.Body.Instructions.Skip(creationIndex + 1).Any(instruction => instruction.Operand is MethodReference called
                    && called.Name == "set_Instance" && called.DeclaringType.FullName == "BepInEx.PluginInfo"),
                "loader publishes metadata before creation and stores the instance only after creation/Awake returns");
        }
        using (var harmony = AssemblyDefinition.ReadAssembly(Path.Combine(game, "BepInEx/core/0Harmony.dll")))
            Program.Check(harmony.Name.Version == new Version(2, 9, 0, 0)
                && harmony.MainModule.Mvid.ToString("D") == "474744d6-5d8e-460f-a08c-d5fd82b5d65f",
                "runtime harness uses the reviewed actual HarmonyX 2.9 binary");
        string root = Path.GetFullPath(".");
        using (var patcher = AssemblyDefinition.ReadAssembly(Path.Combine(root, "src/DDEN.tools/DDEN.ModLoader/bin/Release/DDEN.ModLoader.dll")))
        {
            Program.Check(!patcher.MainModule.AssemblyReferences.Any(reference => reference.Name == "DDEN.Shared" || reference.Name == "Assembly-CSharp"
                    || reference.Name == "DDEN.reducer" || reference.Name == "CasualtiesMP"),
                "preloader has no Shared, game or ordinary plugin assembly dependency");
            var bootstrap = patcher.MainModule.Types.Single(type => type.FullName == "DDEN.ModLoader.Bootstrap");
            Program.Check(patcher.Name.Version == new Version(0, 1, 5, 0), "catalog coverage fix has independent bootstrap version 0.1.5");
            var targets = bootstrap.Methods.Single(method => method.Name == "get_TargetDLLs");
            Program.Check(targets.IsPublic && targets.IsStatic && targets.Body.Instructions.Count(instruction => instruction.Operand is string) == 1
                && targets.Body.Instructions.Any(instruction => Equals(instruction.Operand, "UnityEngine.CoreModule.dll")),
                "actual preloader targets only the in-memory engine entrypoint assembly");
            var initialize = bootstrap.Methods.Single(method => method.Name == "Initialize");
            Program.Check(initialize.IsPublic && initialize.IsStatic && initialize.Parameters.Count == 0
                && !bootstrap.Fields.Any(field => field.FieldType.FullName.StartsWith("UnityEngine.", StringComparison.Ordinal)),
                "actual Bootstrap initializer and type fields have no Unity signature dependency");
            var patch = bootstrap.Methods.Single(method => method.Name == "Patch");
            CheckColdGraph(patcher.MainModule, new[] { initialize, patch, targets, bootstrap.Methods.Single(method => method.Name == "Finish") });
            var ready = bootstrap.Methods.Single(method => method.Name == "OnEngineReady");
            Program.Check(ready.IsPublic && ready.IsStatic && ready.Parameters.Count == 0 && ready.ReturnType.FullName == "System.Void"
                && (ready.ImplAttributes & MethodImplAttributes.NoInlining) != 0
                && ready.Body.Instructions.Any(instruction => instruction.Operand is MethodReference called
                    && called.DeclaringType.FullName == "DDEN.ModLoader.RuntimeHooks" && called.Name == "InstallBootstrap"),
                "only the non-inlined runtime trampoline installs the loader Harmony patch");
            var injector = patcher.MainModule.Types.Single(type => type.Name == "EntryPointInjector").Methods.Single(method => method.Name == "TryInject");
            Program.Check(patcher.Name.Name == "DDEN.ModLoader"
                && injector.Body.Instructions.Any(instruction => instruction.Operand is TypeReference type && type.FullName == bootstrap.FullName)
                && injector.Body.Instructions.Any(instruction => Equals(instruction.Operand, "OnEngineReady")),
                "actual injector imports the callback from the canonical product assembly identity");
            var hooks = patcher.MainModule.Types.Single(type => type.FullName == "DDEN.ModLoader.RuntimeHooks");
            Program.Check(!hooks.IsBeforeFieldInit, "runtime hooks cannot initialize their Harmony/Unity metadata ahead of an explicit runtime call");
            // Verify the installed MVID above, then check what the compiled
            // patcher actually targets. Unused string constants prove neither.
            var install = hooks.Methods.Single(method => method.Name == "InstallBootstrap").Body.Instructions;
            Program.Check(install.Any(i => i.Operand is TypeReference t && t.FullName == "BepInEx.Bootstrap.Chainloader"
                    && t.Scope is AssemblyNameReference reference && reference.Name == "BepInEx" && reference.Version == installedBepVersion)
                && install.Any(i => Equals(i.Operand, "Start"))
                && install.Any(i => i.Operand is MethodReference call && call.Name == "Patch" && call.DeclaringType.FullName == "HarmonyLib.Harmony"),
                "compiled preloader targets the reviewed BepInEx Chainloader.Start");
            var after = hooks.Methods.Single(method => method.Name == "After");
            Program.Check(after.ReturnType.FullName == "System.Void" && after.Parameters.Count == 2
                && after.Parameters.All(parameter => !parameter.ParameterType.IsByReference)
                && after.Parameters[1].ParameterType.FullName == "System.Exception",
                "actual observer finalizer cannot replace, suppress or wrap the original exception");
            var constructor = hooks.Methods.Single(method => method.Name == ".cctor");
            Program.Check(!constructor.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Stsfld
                    && instruction.Operand is FieldReference field && (field.Name == "_observe" || field.Name == "_scheduling")),
                "actual runtime observation and scheduling retain CLR-false startup defaults");
        }
    }

    private static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types)
    { foreach (var type in types) { yield return type; foreach (var nested in Types(type.NestedTypes)) yield return nested; } }
    private static void CheckColdGraph(ModuleDefinition module, IEnumerable<MethodDefinition> roots)
    {
        var all = Types(module.Types).ToArray();
        var methods = all.SelectMany(type => type.Methods).ToDictionary(method => method.FullName, StringComparer.Ordinal);
        var types = all.ToDictionary(type => type.FullName, StringComparer.Ordinal);
        var violations = new List<string>();
        var visited = new HashSet<MethodDefinition>(); var queue = new Queue<MethodDefinition>(roots);
        foreach (var type in all.Where(type => type.Name == "Bootstrap"))
            foreach (var initializer in type.Methods.Where(method => method.Name == ".cctor")) queue.Enqueue(initializer);
        while (queue.Count > 0)
        {
            var method = queue.Dequeue(); if (!visited.Add(method) || !method.HasBody) continue;
            foreach (var instruction in method.Body.Instructions)
            {
                string owner = instruction.Operand is MethodReference call ? call.DeclaringType.FullName
                    : instruction.Operand is FieldReference field ? field.DeclaringType.FullName
                    : instruction.Operand is TypeReference type ? type.FullName : "";
                if (owner.StartsWith("UnityEngine.", StringComparison.Ordinal) || owner.StartsWith("HarmonyLib.", StringComparison.Ordinal)
                    || owner.StartsWith("MonoMod.", StringComparison.Ordinal) || owner == "DDEN.ModLoader.RuntimeHooks")
                { violations.Add(method.FullName + " -> " + owner); continue; }
                if (instruction.Operand is MethodReference called && methods.TryGetValue(called.FullName, out var owned)) queue.Enqueue(owned);
                if (types.TryGetValue(owner, out var ownedType))
                    foreach (var initializer in ownedType.Methods.Where(candidate => candidate.Name == ".cctor")) queue.Enqueue(initializer);
            }
        }
        Program.Check(visited.Count > 4, "cold-start audit follows actual owned helper call paths rather than checking only direct Finish instructions");
        Program.Check(violations.Count == 0, "preloader-reachable methods/static initializers must not touch Unity/Harmony/runtime hooks: " + string.Join("; ", violations.Take(3)));
    }
}
