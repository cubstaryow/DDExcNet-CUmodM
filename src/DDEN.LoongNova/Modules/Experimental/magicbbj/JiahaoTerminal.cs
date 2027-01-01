using System;

namespace DDEN.LoongNova
{
    // Shared deterministic presentation clock. Network sends one line, never individual letters.
    internal sealed class JiahaoTerminal
    {
        internal const double CharactersPerSecond = 18;
        internal readonly string Message;
        private readonly double[] _reveal;
        internal readonly double FinishedAt;
        internal enum Stage { Signal, Scramble, Waiting, Printing, Hold, Off }
        internal readonly struct Frame
        {
            internal readonly Stage Phase;
            internal readonly int Count;
            internal readonly bool Cursor;
            internal Frame(Stage phase, int count, bool cursor) { Phase = phase; Count = count; Cursor = cursor; }
            internal int Key => (int)Phase | Count << 4 | (Cursor ? 1 << 20 : 0);
        }
        internal JiahaoTerminal(string message)
        {
            Message = message ?? string.Empty;
            if (Message.Length > 512) Message = Message.Substring(0, 512);
            _reveal = new double[Message.Length];
            double time = 1.4;
            for (int i = 0; i < Message.Length; i++)
            {
                time += 1 / CharactersPerSecond;
                _reveal[i] = time;
                if (Message[i] == '.' && (i == Message.Length - 1 || Message[i + 1] != '.')) time += 0.22;
            }
            FinishedAt = time + 4.6;
        }
        internal Frame Sample(double elapsed)
        {
            if (double.IsNaN(elapsed) || elapsed < 0 || double.IsInfinity(elapsed)) return new Frame(Stage.Off, 0, false);
            bool cursor = (int)(elapsed / 0.3) % 2 == 0;
            if (elapsed < 0.65) return new Frame(Stage.Signal, 0, (int)(elapsed / 0.12) % 2 == 0);
            if (elapsed < 1.05) return new Frame(Stage.Scramble, (int)((elapsed - 0.65) * 14), true);
            if (elapsed < 1.4) return new Frame(Stage.Waiting, 0, cursor);
            if (elapsed >= FinishedAt) return new Frame(Stage.Off, 0, false);
            int index = Array.BinarySearch(_reveal, elapsed);
            int count = index < 0 ? ~index : index + 1;
            if (count < Message.Length) return new Frame(Stage.Printing, count, cursor);
            bool fading = elapsed >= FinishedAt - 0.6;
            return new Frame(Stage.Hold, Message.Length, fading ? cursor : true);
        }
        internal string Render(Frame frame, string signal)
        {
            switch (frame.Phase)
            {
                case Stage.Signal: return frame.Cursor ? signal : string.Empty;
                case Stage.Scramble:
                    const string noise = "01/#->?";
                    var chars = new char[12];
                    for (int i = 0; i < chars.Length; i++) chars[i] = noise[(i * 3 + frame.Count * 5) % noise.Length];
                    return new string(chars);
                case Stage.Waiting: return frame.Cursor ? "_" : string.Empty;
                case Stage.Printing: return Message.Substring(0, frame.Count) + (frame.Cursor ? "_" : " ");
                case Stage.Hold: return frame.Cursor ? Message : string.Empty;
                default: return string.Empty;
            }
        }
    }
}
