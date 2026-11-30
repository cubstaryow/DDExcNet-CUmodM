using System;
using System.Runtime.CompilerServices;
namespace LiteEntitySystem
{
    public sealed class NetPlayer { public byte Value; }
    public static class EntityTrace
    {
        public static bool Throw;
        public static readonly Exception Failure = new InvalidOperationException("original entity fixture exception");
    }
    public class EntityManager { [MethodImpl(MethodImplOptions.NoInlining)] public virtual void Update() {} }
    public class ServerEntityManager : EntityManager { [MethodImpl(MethodImplOptions.NoInlining)] public void OnLogicTick() {} }
    public class ClientEntityManager : EntityManager
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public override void Update() { base.Update(); OnLogicTick(); }
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnLogicTick() {}
    }
}

namespace LiteEntitySystem.Internal
{
    public struct StateSerializer
    {
        public int Visits;
        [MethodImpl(MethodImplOptions.NoInlining)] public unsafe bool MakeDiff(LiteEntitySystem.NetPlayer player, ushort minimalTick,
            byte* resultData, ref int position, bool includeUnchanged = false)
        {
            Visits++;
            if (LiteEntitySystem.EntityTrace.Throw) throw LiteEntitySystem.EntityTrace.Failure;
            resultData[position++] = player.Value;
            return includeUnchanged && minimalTick == 7;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] public bool MakeDiff(int unused) { Visits++; return false; }
    }
}
