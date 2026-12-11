using Mono.Cecil;

internal static class FluidSyncChecks
{
    internal static void Inspect(AssemblyDefinition assembly, Action<bool, string> check)
    {
        var types = assembly.MainModule.Types;
        var sync = types.Single(type => type.Name == "FluidSlotSync");
        var receive = sync.Methods.Single(method => method.Name == "Receive");
        check(receive.Parameters.Count == 2 && receive.Parameters[0].ParameterType.FullName == "System.UInt32"
            && receive.Parameters[1].ParameterType.FullName == "Newtonsoft.Json.Linq.JToken",
            "Fluid slot updates must use the sender-aware bridge handler signature");
        var receiveCalls = receive.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
            .Where(method => method != null).ToList();
        check(receiveCalls.Any(method => method.DeclaringType.Name == "NetworkAccess" && method.Name == "Body")
            && receiveCalls.Any(method => method.DeclaringType.Name == "NetworkAccess" && method.Name == "CanAccess"),
            "Fluid slot updates must authorize access to held and reachable world containers");
        var tick = sync.Methods.Single(method => method.Name == "Tick").Body.Instructions;
        check(tick.Any(instruction => instruction.Operand is string text && text == "RegisterServerHandler")
            && tick.Any(instruction => instruction.Operand is MethodReference method && method.DeclaringType.Name == "Delegate" && method.Name == "CreateDelegate"),
            "Fluid slot synchronization must register the sender-aware bridge delegate directly");

        var flush = sync.Methods.Single(method => method.Name == "Flush");
        check(flush.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method
                && method.DeclaringType.Name == "Mp" && method.Name == "RequestServer"),
            "Slot selections must be acknowledged by the host and retried until accepted");

        var drainSync = types.Single(type => type.Name == "FluidDrainSync");
        check(drainSync.Methods.Single(method => method.Name == "Record").Parameters.Count == 3,
            "Fluid draining must record the drained liquid id together with the amount");
        var apply = drainSync.Methods.Single(method => method.Name == "Apply");
        var applyCalls = apply.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
            .Where(method => method != null).ToList();
        check(applyCalls.Any(method => method.DeclaringType.Name == "WaterContainerItem" && method.Name == "CalculateDrainSingleLiquid"),
            "The host must drain exactly the liquid the client named");
        check(applyCalls.Any(method => method.DeclaringType.Name == "NetworkAccess" && method.Name == "PublishItem"),
            "The host must publish the drained container state to peers");
        check(!applyCalls.Any(method => method.DeclaringType.Name == "FluidSlots" && method.Name == "SetCache"),
            "Server-side draining must not move the slot selected by the player");

        var slots = types.Single(type => type.Name == "FluidSlots");
        var actionSync = slots.Methods.Single(method => method.Name == "SyncSelectionForAction").Body.Instructions;
        check(actionSync.Any(instruction => instruction.Operand is MethodReference method && method.DeclaringType.Name == "FluidSlotSync" && method.Name == "MarkDirty")
            && actionSync.Any(instruction => instruction.Operand is MethodReference method && method.DeclaringType.Name == "FluidSlotSync" && method.Name == "FlushNow"),
            "Fluid actions must immediately flush a pending slot selection");

        var transfer = types.Single(type => type.Name == "FluidTransferPatches");
        var pour = transfer.NestedTypes.Single(type => type.Name == "Pour").Methods.Single(method => method.Name == "Prefix");
        var drain = transfer.NestedTypes.Single(type => type.Name == "DrainSelectedSlot").Methods.Single(method => method.Name == "Postfix");
        var tryDrain = transfer.Methods.Single(method => method.Name == "TryDrain");
        foreach (var method in new[] { pour, tryDrain })
            check(method.Body.Instructions.Any(instruction => instruction.Operand is MethodReference call
                && call.DeclaringType.Name == "FluidSlots" && call.Name == "SyncSelectionForAction"),
                "Every fluid transfer, drink, and injection path must flush the selected slot before acting");
        check(drain.Body.Instructions.Any(instruction => instruction.Operand is MethodReference call
            && call.DeclaringType.Name == "FluidDrainSync" && call.Name == "get_NativeDrain"),
            "Tank draining must suppress native cumulative settlement");
    }
}
