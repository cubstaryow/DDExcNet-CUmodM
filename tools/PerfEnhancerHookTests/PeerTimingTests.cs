using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DDEN.NetPerfTracker.Enhanced;
using HarmonyLib;

internal static partial class Program
{
    private static int _peerOtherCalls;
    private static void PeerOther() { _peerOtherCalls++; }
    private static MethodInfo PeerMethod(int slot)
    {
        var spec = TimingTargets.All[slot];
        return spec.Resolve(DDEN.Shared.Reflect.FindAssembly(spec.Assembly)?.GetType(spec.Type, false));
    }
    private static bool HasTiming(MethodInfo method)
    {
        var info = Harmony.GetPatchInfo(method);
        return info != null && info.Prefixes.Concat(info.Finalizers).Any(patch => patch.owner == "com.dden.perfdeep");
    }
    private static void SendFromWorker(Together.PeerBase peer, byte[] bytes) => peer.SendUnreliable(bytes);
    private static unsafe void PeerTiming()
    {
        bool hasBuildings = typeof(Together.NetObjectRegistry).Assembly.GetType("Together.LayerBuildingStream") != null;
        var hooks = new DeepHooks(); var foreign = new Harmony("fixture.peer.other");
        var peer = new Together.LESKrokNetServerPeer(); Together.PeerBase receiver = peer;
        var serializer = new LiteEntitySystem.Internal.StateSerializer();
        var player = new LiteEntitySystem.NetPlayer { Value = 17 };
        byte[] input = { 4, 7, 9 }, output = new byte[8]; int position = 0;
        // Explicit NoInlining on the owned fixture proves signatures and side effects;
        // it cannot prove that previously JIT-inlined calls in Unity will be intercepted.
        fixed (byte* source = input) fixed (byte* target = output)
        {
            Check(serializer.MakeDiff(player, 7, target, ref position, true) && position == 1 && serializer.Visits == 1,
                "unpatched mutable struct receiver/ref int/pointer path works");
            Check(K4os.Compression.LZ4.LZ4Codec.Encode(source, 3, target, 8) == 3, "unpatched pointer encoder works");
        }
        receiver.SendReliableOrdered(input); receiver.SendUnreliable(input);
        try
        {
            hooks.Start(20);
            Check(Enumerable.Range(53, 10).All(slot => PeerMethod(slot) != null && !HasTiming(PeerMethod(slot))),
                "all ten optional signatures resolve while their default-off state installs no patches");
            foreign.Patch(PeerMethod(61), prefix: new HarmonyMethod(typeof(Program), nameof(PeerOther)));
            hooks.Start(21, true);
            var initial = hooks.Capture(21, true);
            Check(initial.Expected == 63 && initial.Patched == 63 - (hasBuildings ? 0 : 1)
                && initial.Status == (hasBuildings ? "active" : "partial") && initial.Rows.Skip(53).All(row => row.Available),
                "enabling peer timing installs all ten new signatures without moving old slots");
            Check(Enumerable.Range(53, 10).All(slot => HasTiming(PeerMethod(slot))), "new hooks are physically installed across Together, LES and LZ4 assemblies");

            new Together.SharedMain().RunUpdate();
            KrokV5Optimization.FixSimRange.Value = true;
            Check(KrokV5Optimization.FixSimRange.RunRebuild(), "static bool true result is unchanged by timing");
            KrokV5Optimization.FixSimRange.Value = false;
            Check(!KrokV5Optimization.FixSimRange.RunRebuild(), "static bool false result is unchanged by timing");
            var scav = new Together.ScavPlayer(); var body = new Together.NetBody();
            scav.RunUpdate(); scav.RunFixedUpdate(); body.RunUpdate(); body.RunFixedUpdate();
            Check(scav.Updates == 1 && scav.FixedUpdates == 1 && body.Updates == 1 && body.FixedUpdates == 1,
                "private role callbacks preserve every original instance update");
            fixed (byte* source = input) fixed (byte* target = output)
            {
                position = 2;
                Check(serializer.MakeDiff(player, 7, target, ref position, true) && position == 3 && output[2] == 17 && serializer.Visits == 2,
                    "timed struct receiver, output pointer, ref position and true result are unchanged");
                Check(!serializer.MakeDiff(player, 7, target, ref position, false) && position == 4 && serializer.Visits == 3,
                    "timed struct false return and single original mutation are unchanged");
                Check(K4os.Compression.LZ4.LZ4Codec.Encode(source, 3, target, 2) == 2 && output[0] == 4 && output[1] == 7,
                    "timed pointer encoder preserves buffer writes and integer return");
                LiteEntitySystem.EntityTrace.Throw = true; Exception caught = null;
                try { serializer.MakeDiff(player, 7, target, ref position, true); } catch (Exception error) { caught = error; }
                finally { LiteEntitySystem.EntityTrace.Throw = false; }
                Check(ReferenceEquals(caught, LiteEntitySystem.EntityTrace.Failure) && serializer.Visits == 4 && position == 4,
                    "value-type method exception identity and partial original effects are preserved");
                K4os.Compression.LZ4.CodecTrace.Throw = true; caught = null;
                try { K4os.Compression.LZ4.LZ4Codec.Encode(source, 3, target, 8); } catch (Exception error) { caught = error; }
                finally { K4os.Compression.LZ4.CodecTrace.Throw = false; }
                Check(ReferenceEquals(caught, K4os.Compression.LZ4.CodecTrace.Failure), "pointer method exception propagates unchanged");
            }
            receiver.SendReliableOrdered(input); receiver.SendUnreliable(input);
            Check(peer.Sum == 80 && peer.Reliable == 2 && peer.Unreliable == 2 && _peerOtherCalls == 1,
                "virtual ReadOnlySpan payload behavior and another owner's prefix are preserved");
            Together.Trace.Throw = true; Exception spanError = null;
            try { receiver.SendReliableOrdered(input); } catch (Exception error) { spanError = error; }
            finally { Together.Trace.Throw = false; }
            Check(ReferenceEquals(spanError, Together.Trace.Failure) && peer.Reliable == 3 && peer.Sum == 80,
                "ReadOnlySpan method executes once and preserves its original exception");
            serializer.MakeDiff(1); K4os.Compression.LZ4.LZ4Codec.Encode(input, output); peer.SendUnreliable(input);
            hooks.Ledger.CompleteFrame(22); var snapshot = hooks.Capture(22, true);
            Check(snapshot.Rows[53].Calls == 1 && snapshot.Rows[54].Calls == 3 && snapshot.Rows.Skip(55).Take(4).All(row => row.Calls == 1),
                "region and four role slots record the expected private/direct invocation counts");
            Check(snapshot.Rows[59].Calls == 3 && snapshot.Rows[59].Errors == 1 && snapshot.Rows[60].Calls == 2 && snapshot.Rows[60].Errors == 1
                && snapshot.Rows[61].Calls == 2 && snapshot.Rows[61].Errors == 1 && snapshot.Rows[62].Calls == 1,
                "exact pointer/ref/Span overloads are timed with exceptional calls separated");
            Check(snapshot.Rows.Skip(53).All(row => row.Inclusive), "new nested phases retain inclusive semantics");
            Check(!HasTiming(typeof(LiteEntitySystem.Internal.StateSerializer).GetMethod("MakeDiff", new[] { typeof(int) }))
                && !HasTiming(typeof(K4os.Compression.LZ4.LZ4Codec).GetMethod("Encode", new[] { typeof(byte[]), typeof(byte[]) }))
                && !HasTiming(typeof(Together.LESKrokNetServerPeer).GetMethod("SendUnreliable", new[] { typeof(byte[]) })),
                "same-name unrelated overloads remain unpatched");
            var evidence = Newtonsoft.Json.Linq.JObject.Parse(DeepPatchEvidence.Capture());
            foreach (var spec in TimingTargets.All.Skip(53))
            {
                var row = evidence["Targets"].Single(item => (string)item["Name"] == spec.Name);
                Check((bool)row["Available"] && (string)row["Assembly"] == spec.Assembly
                    && row["Prefixes"].Any(patch => (string)patch["Owner"] == "com.dden.perfdeep"),
                    "export metadata resolves the exact new signature across assembly boundaries: " + spec.Name);
            }
            Task.Run(() => SendFromWorker(receiver, input)).GetAwaiter().GetResult();
            var offThread = hooks.Capture(22.5, true);
            Check(offThread.OffThread == 1 && offThread.Rows[62].Calls == 0 && peer.Unreliable == 3,
                "worker-thread Span call retains behavior but is excluded from main-thread timing");
            hooks.Start(23, false);
            var disabled = hooks.Capture(23, true);
            Check(disabled.Active && disabled.Expected == 53 && disabled.Patched == 53 - (hasBuildings ? 0 : 1)
                && disabled.Rows.Skip(53).All(row => !row.Available && row.Note == "peer_timing_disabled"),
                "disabling optional timing leaves the existing diagnostic set active with an unchanged expected count");
            Check(Enumerable.Range(53, 10).All(slot => !HasTiming(PeerMethod(slot))), "disabling optional timing physically removes every added hook");
            Check(Harmony.GetPatchInfo(PeerMethod(61)).Prefixes.Any(patch => patch.owner == foreign.Id), "mode change preserves another owner's Span prefix");
            new Together.SharedMain().RunUpdate(); receiver.SendReliableOrdered(input); Together.ChunkSleep.Tick();
            hooks.Ledger.CompleteFrame(24); var baseline = hooks.Capture(24, true);
            Check(baseline.Rows[0].Calls == 1 && baseline.Rows[53].Calls == 0 && baseline.Rows[61].Calls == 0 && _peerOtherCalls == 3,
                "baseline timing continues after optional removal while original peer methods still execute");
            hooks.Start(25, true); new Together.SharedMain().RunUpdate(); hooks.Ledger.CompleteFrame(26);
            Check(hooks.Capture(26, true).Rows[53].Calls == 1, "re-enabling optional timing starts clean without duplicate detours");
        }
        finally { hooks.Stop(27); foreign.UnpatchSelf(); Together.Trace.Throw = LiteEntitySystem.EntityTrace.Throw = K4os.Compression.LZ4.CodecTrace.Throw = false; }
        Check(Enumerable.Range(53, 10).All(slot => !HasTiming(PeerMethod(slot))), "final stop releases all new diagnostic hooks");
        SignatureBoundaries();
    }
    private static void SignatureBoundaries()
    {
        var region = TimingTargets.All[54]; var diff = TimingTargets.All[59]; var codec = TimingTargets.All[60];
        Check(region.Resolve(typeof(KrokV5Optimization.FixSimRange)).ReturnType == typeof(bool), "signature resolver explicitly permits only the allowlisted bool return");
        var wrongReturn = new TargetSpec(region.Type, region.Method, region.Group, returnTypeName: "System.Void");
        Check(wrongReturn.Resolve(typeof(KrokV5Optimization.FixSimRange)) == null, "wrong return type does not match an allowed method name");
        Check(diff.Resolve(typeof(LiteEntitySystem.Internal.StateSerializer)).DeclaringType.IsValueType,
            "resolver retains the actual value-type declaring method without boxing a receiver");
        var wrongPointer = new TargetSpec(codec.Type, codec.Method, codec.Group, assembly: codec.Assembly, returnTypeName: codec.ReturnTypeName,
            parameterTypeNames: new[] { "System.Byte&", "System.Int32", "System.Byte*", "System.Int32", "K4os.Compression.LZ4.LZ4Level" });
        Check(wrongPointer.Resolve(typeof(K4os.Compression.LZ4.LZ4Codec)) == null, "ref byte cannot be confused with an unsafe pointer signature");
        Check(TargetSpec.TypeName(typeof(ReadOnlySpan<byte>)) == "System.ReadOnlySpan`1<System.Byte>",
            "generic ref-struct signature formatting is independent of assembly-qualified runtime names");
    }
}
