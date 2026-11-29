using System;
using System.IO;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Owned, in-memory serialized assemblies exercise real reflection discovery.
// Reflection.Emit assemblies are deliberately excluded by the production scanner.
internal static class CatalogFixture
{
    internal static Assembly Create(int uniqueCallbacks, int inheritedTypes = 0)
    {
        string name = "OwnedCatalog_" + Guid.NewGuid().ToString("N");
        using (var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll))
        {
            var module = assembly.MainModule;
            var unityBase = module.ImportReference(typeof(UnityEngine.MonoBehaviour));
            var baseCtor = module.ImportReference(typeof(UnityEngine.MonoBehaviour).GetConstructor(Type.EmptyTypes));
            TypeDefinition first = null;
            MethodDefinition firstCtor = null;
            for (int i = 0; i < uniqueCallbacks; i++)
            {
                var type = AddType(module, "Entry" + i, unityBase, baseCtor, out var ctor);
                var update = new MethodDefinition("Update", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig, module.TypeSystem.Void);
                update.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                type.Methods.Add(update);
                if (first == null) { first = type; firstCtor = ctor; }
            }
            if (first == null) first = AddType(module, "NoCallbacks", unityBase, baseCtor, out firstCtor);
            for (int i = 0; i < inheritedTypes; i++)
                AddType(module, "Inherited" + i, first, firstCtor, out _);
            using (var bytes = new MemoryStream())
            {
                assembly.Write(bytes);
                return Assembly.Load(bytes.ToArray());
            }
        }
    }

    private static TypeDefinition AddType(ModuleDefinition module, string name, TypeReference baseType, MethodReference baseCtor, out MethodDefinition ctor)
    {
        var type = new TypeDefinition("OwnedCatalog", name, Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class, baseType);
        ctor = new MethodDefinition(".ctor", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig
            | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName, module.TypeSystem.Void);
        ctor.Body.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
        ctor.Body.Instructions.Add(Instruction.Create(OpCodes.Call, baseCtor));
        ctor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
        type.Methods.Add(ctor);
        module.Types.Add(type);
        return type;
    }
}
