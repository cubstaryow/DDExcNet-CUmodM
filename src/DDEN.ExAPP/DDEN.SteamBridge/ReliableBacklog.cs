using System;
using System.Collections.Generic;

namespace DDEN.SteamBridge
{
    internal sealed class ReliableBacklog
    {
        private readonly Queue<(byte[] Data, double At)> _queue = new Queue<(byte[], double)>();
        private int _bytes;
        internal int Count => _queue.Count;
        internal void Enqueue(byte[] data, double now)
        {
            if (_queue.Count >= 4096 || _bytes + data.Length > 8 * 1024 * 1024)
                throw new InvalidOperationException("Reliable queue capacity exceeded");
            _queue.Enqueue((data, now)); _bytes += data.Length;
        }
        internal void Drain(double now, Func<byte[], bool> send)
        {
            int budget = 1024 * 1024, messages = 64;
            while (_queue.Count > 0 && budget > 0 && messages-- > 0)
            {
                var item = _queue.Peek();
                if (now - item.At > 15) throw new InvalidOperationException("Reliable queue timeout (15s)");
                if (!send(item.Data)) return;
                _queue.Dequeue(); _bytes -= item.Data.Length; budget -= item.Data.Length;
            }
        }
        internal void Clear() { _queue.Clear(); _bytes = 0; }
    }
}
