using System;
using System.Runtime.CompilerServices;

namespace Together
{
    public class SharedMain
    {
        [MethodImpl(MethodImplOptions.NoInlining)] private void Update() { KrokV5Optimization.FixSimRange.Rebuild(); }
        [MethodImpl(MethodImplOptions.NoInlining)] public void RunUpdate() => Update();
    }
    public class ScavPlayer
    {
        public int Updates, FixedUpdates;
        [MethodImpl(MethodImplOptions.NoInlining)] private void Update() { Updates++; }
        [MethodImpl(MethodImplOptions.NoInlining)] private void FixedUpdate() { FixedUpdates++; }
        [MethodImpl(MethodImplOptions.NoInlining)] public void RunUpdate() => Update();
        [MethodImpl(MethodImplOptions.NoInlining)] public void RunFixedUpdate() => FixedUpdate();
    }
    public class NetBody
    {
        public int Updates, FixedUpdates;
        [MethodImpl(MethodImplOptions.NoInlining)] private void Update() { Updates++; }
        [MethodImpl(MethodImplOptions.NoInlining)] private void FixedUpdate() { FixedUpdates++; }
        [MethodImpl(MethodImplOptions.NoInlining)] public void RunUpdate() => Update();
        [MethodImpl(MethodImplOptions.NoInlining)] public void RunFixedUpdate() => FixedUpdate();
    }
    public abstract class PeerBase
    {
        public abstract void SendReliableOrdered(ReadOnlySpan<byte> data);
        public abstract void SendUnreliable(ReadOnlySpan<byte> data);
    }
    public sealed class LESKrokNetServerPeer : PeerBase
    {
        public int Sum, Reliable, Unreliable;
        [MethodImpl(MethodImplOptions.NoInlining)] public override void SendReliableOrdered(ReadOnlySpan<byte> data)
        { Reliable++; if (Trace.Throw) throw Trace.Failure; foreach (byte value in data) Sum += value; }
        [MethodImpl(MethodImplOptions.NoInlining)] public override void SendUnreliable(ReadOnlySpan<byte> data)
        { Unreliable++; if (Trace.Throw) throw Trace.Failure; foreach (byte value in data) Sum += value; }
        // A same-name unrelated overload must not be instrumented.
        [MethodImpl(MethodImplOptions.NoInlining)] public void SendUnreliable(byte[] data) { Sum += data.Length; }
    }
}
namespace KrokV5Optimization
{
    public static class FixSimRange
    {
        public static bool Value;
        public static int Calls;
        [MethodImpl(MethodImplOptions.NoInlining)] internal static bool Rebuild() { Calls++; return Value; }
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool RunRebuild() => Rebuild();
    }
}
