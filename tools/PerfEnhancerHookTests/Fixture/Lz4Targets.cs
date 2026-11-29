using System;
using System.Runtime.CompilerServices;

namespace K4os.Compression.LZ4
{
    public enum LZ4Level { L00_FAST, L03_HC = 3 }
    public static class CodecTrace
    {
        public static bool Throw;
        public static readonly Exception Failure = new InvalidOperationException("original codec fixture exception");
    }
    public static class LZ4Codec
    {
        // Simple owned buffer work, not an implementation of the external compression library.
        [MethodImpl(MethodImplOptions.NoInlining)] public unsafe static int Encode(byte* source, int sourceLength,
            byte* target, int targetLength, LZ4Level level = LZ4Level.L00_FAST)
        {
            if (CodecTrace.Throw) throw CodecTrace.Failure;
            int size = Math.Min(sourceLength, targetLength);
            for (int i = 0; i < size; i++) target[i] = source[i];
            return size;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] public static int Encode(byte[] source, byte[] target) => source.Length;
    }
}
