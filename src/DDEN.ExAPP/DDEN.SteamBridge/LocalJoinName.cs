using System;

namespace DDEN.SteamBridge
{
    internal static class LocalJoinName
    {
        [ThreadStatic] private static Action _restore;

        // The placeholder is only for MP's pre-connection IP form validation.
        // Restore before MP serializes the introduction so normal nickname/Steam precedence survives.
        internal static void Connect(Func<string> read, Action<string> write, Func<string, string> sanitize, Action connect)
        {
            string original = read();
            Action previous = _restore;
            bool restored = false;
            Action restore = () => { if (!restored) { restored = true; write(original); } };
            try
            {
                _restore = restore;
                if (string.IsNullOrEmpty(original) || original.Length < 3 || sanitize(original) != original)
                    write("DDENLocalRelay");
                connect();
            }
            finally { restore(); _restore = previous; }
        }

        internal static void BeforeIntroduction() => _restore?.Invoke();
    }
}
