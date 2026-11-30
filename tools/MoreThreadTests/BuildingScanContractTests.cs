using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BuildingScanBinaryContract
{
    // Read metadata only: never load the installed game or Unity into the test process.
    internal static int Verify(string game, Action<bool, string> observe = null, Type timingFixture = null)
    {
        int checks = 0;
        Action<bool, string> check = (value, message) =>
        { observe?.Invoke(value, message); if (!value) throw new Exception(message); checks++; };
        using (var module = ModuleDefinition.ReadModule(Path.Combine(game, "BepInEx/plugins/Together/CasualtiesMP.dll")))
        {
            check(module.Mvid.ToString() == "b3b58466-cc0d-42b6-910c-d744dd135db2", "building adapter pins the reviewed Together 5.5.5 binary");
            var stream = module.Types.Single(type => type.FullName == "Together.LayerBuildingStream");
            var register = stream.Methods.Single(method => method.Name == "HostRegister");
            check(register.IsStatic && register.ReturnType.FullName == "System.Void" && register.Parameters.Count == 0 && register.HasBody,
                "actual HostRegister is a managed parameterless static void entry");
            check(MethodBodyHash(module.FileName, register.RVA) == "7AB9416AF6D3A171C7453A4129B668176884F4F9F1CB6AF9B70156D9CF1F2735",
                "actual HostRegister raw IL matches the independently reviewed production hash");
            var searches = register.Body.Instructions.Where(instruction => instruction.Operand is MethodReference method
                && method.DeclaringType.FullName == "UnityEngine.Object" && method.Name.StartsWith("FindObjects", StringComparison.Ordinal)).ToArray();
            string[] types = { "CeilingTurret", "BloodSuckerScript", "BlueHeart" };
            check(searches.Length == 3, "actual HostRegister contains exactly three object searches");
            for (int i = 0; i < types.Length; i++)
            {
                var search = searches[i];
                var call = search.Operand as GenericInstanceMethod;
                check(search.OpCode == OpCodes.Call && call != null && call.Name == "FindObjectsOfType"
                    && call.GenericArguments.Count == 1 && call.GenericArguments[0].FullName == types[i]
                    && call.Parameters.Count == 1 && call.Parameters[0].ParameterType.FullName == "System.Boolean",
                    "actual search type and bool overload: " + types[i]);
                check(search.Previous.OpCode == OpCodes.Ldc_I4_1, "actual search includes inactive objects: " + types[i]);
            }
            var calls = register.Body.Instructions.Select(row => row.Operand as MethodReference).Where(call => call != null).ToArray();
            check(calls.Count(call => call.DeclaringType.FullName == stream.FullName && call.Name == "Try") == 3,
                "three native category registration loops remain in the actual entry");
            check(register.Body.Instructions.Count(row => row.OpCode == OpCodes.Stfld && row.Operand is FieldReference field
                && field.DeclaringType.FullName == "BuildingEntity" && field.Name == "id") == 2,
                "native entry still owns two missing building ID repairs");
            var attempt = stream.Methods.Single(method => method.Name == "Try");
            var attemptCalls = attempt.Body.Instructions.Select(row => row.Operand as MethodReference).Where(call => call != null).ToArray();
            foreach (string name in new[] { "ObjectShouldNotBeSynced", "IsRegistered", "NewGO" })
                check(attemptCalls.Any(call => call.DeclaringType.FullName == "Together.NetObjectRegistry" && call.Name == name),
                    "native registration retains " + name);
            check(attemptCalls.Any(call => call is GenericInstanceMethod generic && generic.Name == "GetOrAddComponent"
                && generic.GenericArguments.Any(type => type.FullName == "Together.KeepForJoiners")),
                "native registration retains the late-join marker");
            check(attemptCalls.Any(call => call.DeclaringType.FullName == "Together.SharedMain" && call.Name == "WorldInSimRange"),
                "native registration retains its simulation range gate");
            var net = module.Types.Single(type => type.FullName == "Together.Net");
            foreach (string name in new[] { "IsRunning", "IsServer" })
            {
                var getter = net.Properties.Single(property => property.Name == name).GetMethod;
                check(getter.IsStatic && getter.ReturnType.FullName == "System.Boolean" && getter.Parameters.Count == 0,
                    "actual host gate signature: " + name);
            }
        }
        using (var module = ModuleDefinition.ReadModule(Path.Combine(game, "CasualtiesUnknown_Data/Managed/UnityEngine.CoreModule.dll")))
        {
            var unityObject = module.Types.Single(type => type.FullName == "UnityEngine.Object");
            var original = unityObject.Methods.Single(method => method.Name == "FindObjectsOfType" && method.HasGenericParameters
                && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "System.Boolean");
            check(original.IsStatic && original.GenericParameters.Count == 1 && original.ReturnType is ArrayType,
                "installed Unity exposes the original generic bool search");
            var replacement = unityObject.Methods.Single(method => method.Name == "FindObjectsByType" && method.HasGenericParameters
                && method.Parameters.Count == 2 && method.Parameters[0].ParameterType.FullName == "UnityEngine.FindObjectsInactive"
                && method.Parameters[1].ParameterType.FullName == "UnityEngine.FindObjectsSortMode");
            check(replacement.IsStatic && replacement.GenericParameters.Count == 1 && replacement.ReturnType is ArrayType,
                "installed Unity exposes the exact inactive/sort generic replacement");
            check(Convert.ToInt32(module.Types.Single(type => type.FullName == "UnityEngine.FindObjectsInactive").Fields.Single(field => field.Name == "Include").Constant) == 1,
                "installed Unity Include enum means inactive objects are retained");
            check(Convert.ToInt32(module.Types.Single(type => type.FullName == "UnityEngine.FindObjectsSortMode").Fields.Single(field => field.Name == "None").Constant) == 0,
                "installed Unity None enum requests no sorting");
        }
        using (var module = ModuleDefinition.ReadModule(Path.Combine(game, "BepInEx/plugins/DDEN/DDEN.NetPerfTracker.Enhanced.dll")))
        {
            var hooks = module.Types.Single(type => type.FullName == "DDEN.NetPerfTracker.Enhanced.DeepHooks");
            var stamp = module.Types.Single(type => type.FullName == "DDEN.NetPerfTracker.Enhanced.CallStamp");
            check(stamp.IsValueType, "installed timing state has the expected value type");
            var before = hooks.Methods.Single(method => method.Name == "Before");
            var after = hooks.Methods.Single(method => method.Name == "After");
            check(before.IsStatic && before.ReturnType.FullName == "System.Void" && before.Parameters.Count == 2
                && before.Parameters[0].ParameterType.FullName == "System.Reflection.MethodBase" && before.Parameters[1].IsOut
                && before.Parameters[1].ParameterType is ByReferenceType reference && reference.ElementType.FullName == stamp.FullName,
                "actual Enhanced prefix is the reviewed timing-only signature");
            check(after.IsStatic && after.ReturnType.FullName == "System.Void" && after.Parameters.Count == 2
                && after.Parameters[0].ParameterType.FullName == stamp.FullName && after.Parameters[1].ParameterType.FullName == "System.Exception",
                "actual Enhanced finalizer does not replace exceptions");
            if (timingFixture != null)
                foreach (var method in new[] { before, after })
                {
                    var fixture = timingFixture.GetMethod(method.Name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                    check(fixture != null && fixture.ReturnType.FullName == method.ReturnType.FullName
                        && fixture.GetParameters().Select(parameter => parameter.ParameterType.FullName).SequenceEqual(method.Parameters.Select(parameter => parameter.ParameterType.FullName))
                        && fixture.GetParameters().Select(parameter => parameter.IsOut).SequenceEqual(method.Parameters.Select(parameter => parameter.IsOut)),
                        "fixture reproduces installed Enhanced signature: " + method.Name);
                }
        }
        return checks;
    }

    private static string MethodBodyHash(string file, int rva)
    {
        byte[] bytes = File.ReadAllBytes(file);
        int pe = BitConverter.ToInt32(bytes, 0x3c);
        int sections = BitConverter.ToUInt16(bytes, pe + 6);
        int table = pe + 24 + BitConverter.ToUInt16(bytes, pe + 20);
        for (int i = 0; i < sections; i++)
        {
            int section = table + 40 * i;
            uint address = BitConverter.ToUInt32(bytes, section + 12);
            uint rawSize = BitConverter.ToUInt32(bytes, section + 16);
            if (rva < address || (uint)rva - address >= rawSize) continue;
            int offset = checked((int)(BitConverter.ToUInt32(bytes, section + 20) + (uint)rva - address));
            int header, length;
            if ((bytes[offset] & 3) == 2) { header = 1; length = bytes[offset] >> 2; }
            else if ((bytes[offset] & 3) == 3)
            { header = (BitConverter.ToUInt16(bytes, offset) >> 12) * 4; length = BitConverter.ToInt32(bytes, offset + 4); }
            else throw new InvalidDataException("Unrecognized CLI method header");
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes, offset + header, length)).Replace("-", "");
        }
        throw new InvalidDataException("Method RVA is outside executable data");
    }
}
