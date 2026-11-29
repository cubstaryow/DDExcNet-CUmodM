using System;

namespace DDEN.SteamBridge
{
    // Steamworks.NET requires the array length to equal nMaxMessages, not merely cover it.
    internal sealed class SteamReceiveBuffer
    {
        private readonly IntPtr[][] _buffers = new IntPtr[33][];
        internal IntPtr[] ForCount(int count)
        {
            if (count < 1 || count > 32) throw new ArgumentOutOfRangeException(nameof(count));
            return _buffers[count] ?? (_buffers[count] = new IntPtr[count]);
        }
    }
}
