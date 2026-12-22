#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

// Check the Support reflection contract without loading the plugin or Unity.
internal static class QolContracts
{
    internal static IEnumerable<(string Name, bool Found)> Inspect(ModuleDefinition module)
    {
        TypeDefinition? Find(string type) => module.GetType("QoL_Unknown." + type);
        bool Method(string type, string name, int count, Func<MethodDefinition, bool>? signature = null)
            => Find(type)?.Methods.Any(m => m.IsStatic && m.Name == name && m.Parameters.Count == count
                && (signature == null || signature(m))) == true;
        bool Member(string type, string name) => Find(type)?.Fields.Any(f => f.IsStatic && f.Name == name) == true
            || Find(type)?.Properties.Any(p => p.Name == name && p.GetMethod?.IsStatic == true) == true;

        const string menu = "SaveSaveMenuPatcher", compat = "MultiplayerCompat";
        yield return ("RefreshSlots()", Method(menu, "RefreshSlots", 0));
        foreach (string name in new[] { "DoSaveCore", "DoLoadCore" })
            yield return (name + "(string,int)", Method(menu, name, 2, m =>
                m.Parameters[0].ParameterType.FullName == "System.String" && m.Parameters[1].ParameterType.FullName == "System.Int32"));
        yield return ("SaveFolder", Member(menu, "SaveFolder"));
        yield return ("StageSingleplayerSlotAsHostBundle", Method("MultiplayerSaveBundle", "StageSingleplayerSlotAsHostBundle", 3));
        yield return ("TryGetExpectedHostPersistentPlayerId", Method(compat, "TryGetExpectedHostPersistentPlayerId", 0));
        yield return ("TeleportClientsToHostAfterDelay", Method(compat, "TeleportClientsToHostAfterDelay", 1,
            m => m.Parameters[0].ParameterType.FullName == "System.Single"));
        yield return ("TryTeleportClientsToHost", Method(compat, "TryTeleportClientsToHost", 0));
        yield return ("TryCaptureHostWorldgenState", Method(compat, "TryCaptureHostWorldgenState", 1,
            m => m.Parameters[0].IsOut || m.Parameters[0].ParameterType.IsByReference));
        foreach (string name in new[] { "GetIGT", "GetRTA" })
            yield return (name, Method("TimerMenuPatcher", name, 0));
        yield return ("CaptureLoadedMods", Method("ModManagementSettings", "CaptureLoadedMods", 0));
        foreach (string name in new[] { "InputString", "CurrentSeed", "SeedFormatVersion" })
            yield return (name, Member("SeedManager", name));
        yield return ("LoadedFromMenu", Member("SaveSystemPatcher", "LoadedFromMenu"));
    }
}
