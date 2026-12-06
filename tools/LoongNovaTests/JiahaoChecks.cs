using DDEN.LoongNova;
using Mono.Cecil;
using Newtonsoft.Json.Linq;

internal static class JiahaoChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var first = new JiahaoClaim(); int creates = 0;
        check(!first.TryGrant(() => { creates++; return false; }) && !first.Claimed,
            "Failed outfit creation must leave this character eligible");
        check(first.TryGrant(() => { creates++; return true; }) && first.Claimed,
            "A successful creation permanently claims this character's reward");
        check(!first.TryGrant(() => { creates++; return true; }) && creates == 2,
            "Duplicate commands must not even create a second outfit");
        var loaded = new JiahaoClaim(); loaded.Restore(JObject.Parse(first.Capture().ToString()));
        check(!loaded.TryGrant(() => true) && loaded.Claimed,
            "Claim restrictions must survive a real JSON save round trip");
        var second = new JiahaoClaim();
        check(second.TryGrant(() => true), "Another character/save must have an independent entitlement");
        var pending = new JiahaoClaim();
        check(pending.TryGrant(() => !pending.TryGrant(() => true)) && pending.Claimed,
            "Reentrant creation callbacks cannot duplicate a claim before commit");
        var failure = new JiahaoClaim();
        try { failure.TryGrant(() => throw new InvalidOperationException()); } catch (InvalidOperationException) { }
        check(failure.TryGrant(() => true), "A throwing creation callback must release its in-flight guard");
        var entrance = new JiahaoClaim();
        check(entrance.Introduce() && !entrance.Introduce() && !entrance.Claimed,
            "First-wear entrance and command entitlement must be separate per-character flags");
        loaded.Restore(JObject.Parse(entrance.Capture().ToString()));
        check(loaded.Introduced && !loaded.Introduce() && !loaded.Claimed,
            "Saved first wear must not repeat on layer/load, even for a borrowed outfit");
        loaded.Acknowledge(new JObject { ["claimed"] = true, ["introduced"] = false });
        check(loaded.Claimed && loaded.Introduced, "Delayed grant acknowledgements cannot undo a newer first-wear event");
        loaded.Restore(new JObject { ["claimed"] = true });
        check(loaded.Claimed && !loaded.Introduced, "Old claim payloads without a first-wear flag still show the entrance");
        foreach (var flag in new JToken[] { JValue.CreateNull(), new JValue("true"), new JValue(1) })
        {
            loaded.Restore(new JObject { ["claimed"] = flag, ["introduced"] = flag.DeepClone() });
            check(!loaded.Claimed && !loaded.Introduced, "Only actual persisted booleans count as claim/entrance flags");
        }
        const int lines = 14;
        for (int previous = -1; previous < JiahaoPrescripts.Count(lines); previous++)
        for (int roll = 0; roll < lines; roll++)
        {
            int line = JiahaoPrescripts.RandomLine(previous, lines, _ => roll);
            check(line >= JiahaoPrescripts.BootCount && line < JiahaoPrescripts.BootCount + lines && line != previous,
                "Random prescripts must not repeat the last line or replay the boot sequence");
        }
        check(JiahaoPrescripts.BootKey(-1) == null && JiahaoPrescripts.BootKey(JiahaoPrescripts.BootCount) == null,
            "Out-of-range boot line indices must have no text key");
        var terminal = new JiahaoTerminal("...SYSTEM INIT...");
        check(terminal.Sample(0).Phase == JiahaoTerminal.Stage.Signal && terminal.Sample(0.7).Phase == JiahaoTerminal.Stage.Scramble
            && terminal.Sample(1.1).Phase == JiahaoTerminal.Stage.Waiting && terminal.Sample(1.5).Phase == JiahaoTerminal.Stage.Printing,
            "The terminal must clear/blink, scramble, wait and print in order");
        int letters = 0;
        for (double time = 1.4; time < terminal.FinishedAt - 4.6; time += 1d / 144)
        {
            var frame = terminal.Sample(time);
            check(frame.Count >= letters && frame.Count <= terminal.Message.Length,
                "Visible characters must advance monotonically regardless of render framerate");
            letters = frame.Count;
        }
        check(terminal.Sample(terminal.FinishedAt - 1).Phase == JiahaoTerminal.Stage.Hold
            && terminal.Render(terminal.Sample(terminal.FinishedAt - 1), "SIGNAL") == terminal.Message
            && terminal.Sample(terminal.FinishedAt).Phase == JiahaoTerminal.Stage.Off,
            "Completed prescripts must remain legible, then clear instead of accumulating text");
        foreach (double bad in new[] { -1d, double.NaN, double.PositiveInfinity })
            check(terminal.Sample(bad).Phase == JiahaoTerminal.Stage.Off, "Invalid animation clocks must not produce visible text");
    }
    internal static void Inspect(AssemblyDefinition assembly, Action<bool,string> check)
    {
        var types = assembly.MainModule.Types;
        var commands = types.Single(t => t.Name == "JiahaoCommands");
        check(commands.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .All(i => i.Operand is not MethodReference m || m.Name != "CheckForCheats"),
            "The Easter egg must not invoke or disable native cheat checking");
        var grants = commands.Methods.Single(m => m.Name == "Grant");
        check(grants.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "TryGrant"),
            "The real host grant path must use the tested one-time transaction");
        var receive = types.Single(t => t.Name == "WeaponService").Methods.Single(m => m.Name == "Receive");
        var instructions = receive.Body.Instructions;
        int call = instructions.ToList().FindIndex(i => i.Operand is MethodReference m && m.DeclaringType.Name == "JiahaoCommands" && m.Name == "Grant");
        check(call > 0 && instructions.Take(call).Reverse().Take(3).Any(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "NetworkAccess" && m.Name == "Body"),
            "Remote rewards must resolve the authenticated sender's body on the host");
        var cards = types.Single(t => t.Name == "ModuleItemPage").Methods.Single(m => m.Name == ".cctor");
        check(!cards.Body.Instructions.Any(i => i.Operand as string == Registration.JiahaoId),
            "The Easter egg outfit must not appear on the arsenal homepage");
        var register = types.Single(t => t.Name == "Registration").Methods.Single(m => m.Name == "RegisterJiahao");
        foreach ((string property, float expected) in new[] { ("Capacity",20f), ("MaxWeightPerItem",20f), ("EncumbranceReduction",0.9f) })
            check(register.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == property
                && i.Previous.Operand is float number && Math.Abs(number - expected) < 0.00001f),
                "Outfit container must retain its requested " + property);
        foreach (string property in new[] { "wearableHitDurabilityLossMultiplier", "destroyAtZeroCondition", "rotSpeed", "decayMinutes", "decayInfo" })
            check(register.Body.Instructions.Any(i => (i.Operand is FieldReference f && f.Name == property
                || i.Operand is MethodReference setter && setter.Name == "set_" + property)
                && (Equals(i.Previous.Operand, 0f) || i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0)),
                "Indestructible outfit must disable native wear/break/decay field: " + property);
        check(register.Body.Instructions.Any(i => i.Operand as string == "nospawn")
            && !types.Single(t => t.Name == "ArsenalLootPool").Methods.Where(m => m.HasBody)
                .SelectMany(m => m.Body.Instructions).Any(i => i.Operand as string == Registration.JiahaoId),
            "Outfit must stay outside both native spawning and the CCL arsenal entry");
        var outfit = types.Single(t => t.Name == "JiahaoOutfit");
        var queue = outfit.Methods.Single(m => m.Name == "Queue");
        check(queue.Body.Instructions.Any(i => i.Operand as string == "watch")
            && !queue.Body.Instructions.Any(i => i.Operand is FieldReference f && f.DeclaringType.Name == "Talker" && f.Name == "body"),
            "Prescripts must reuse the native watch prefab without driving player chat/mouth animations");
        check(!outfit.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference m && (m.DeclaringType.Name == "AudioClip" || m.DeclaringType.Name == "AudioSource" && m.Name == "Play")),
            "Only native one-shot watch beeps are allowed; cancelled music must leave no decoding/loop playback");
    }
}
