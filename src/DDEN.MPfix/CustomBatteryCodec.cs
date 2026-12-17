using System;
using System.Collections.Generic;

namespace DDEN.MPfix
{
    internal enum CustomBatteryCompatMode
    {
        Standalone = 0,
        CooperatingDoBattery = 1,
        YieldToPeer = 2
    }

    /// <summary>
    /// Deterministic, collision-free 1-byte encoder/decoder for custom battery IDs (slots 64..255).
    /// Vanilla Together.CurrentBattery uses 0..3 (None, smallbattery, mediumbattery, largebattery).
    /// </summary>
    internal sealed class CustomBatteryCodec
    {
        internal const byte FirstCustomCode = 64;
        internal const int CustomCodeSlots = 256 - FirstCustomCode; // 192

        private readonly object _gate = new object();
        private readonly Dictionary<string, byte> _typeToCode = new Dictionary<string, byte>(StringComparer.Ordinal);
        private readonly string[] _codeToType = new string[CustomCodeSlots];

        internal static bool IsVanillaBatteryName(string name)
        {
            return string.Equals(name, "None", StringComparison.Ordinal)
                || string.Equals(name, "smallbattery", StringComparison.Ordinal)
                || string.Equals(name, "mediumbattery", StringComparison.Ordinal)
                || string.Equals(name, "largebattery", StringComparison.Ordinal);
        }

        internal void PreloadCatalog(IEnumerable<string> batteryIds)
        {
            if (batteryIds == null) return;
            var sorted = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in batteryIds)
            {
                if (string.IsNullOrWhiteSpace(id) || IsVanillaBatteryName(id)) continue;
                if (seen.Add(id)) sorted.Add(id);
            }
            sorted.Sort(StringComparer.Ordinal);

            lock (_gate)
            {
                for (int i = 0; i < sorted.Count; i++)
                    RegisterLocked(sorted[i], out _);
            }
        }

        internal bool TryEncode(string batteryType, out byte code)
        {
            if (string.IsNullOrWhiteSpace(batteryType) || IsVanillaBatteryName(batteryType))
            {
                code = 0;
                return false;
            }

            lock (_gate)
            {
                return RegisterLocked(batteryType, out code);
            }
        }

        internal bool TryDecode(byte code, out string batteryType)
        {
            if (code < FirstCustomCode)
            {
                batteryType = null;
                return false;
            }

            lock (_gate)
            {
                batteryType = _codeToType[code - FirstCustomCode];
                return !string.IsNullOrEmpty(batteryType);
            }
        }

        private bool RegisterLocked(string batteryType, out byte code)
        {
            if (_typeToCode.TryGetValue(batteryType, out code))
                return true;

            uint hash = 2166136261u;
            for (int i = 0; i < batteryType.Length; i++)
            {
                hash ^= batteryType[i];
                hash *= 16777619u;
            }

            int start = (int)(hash % (uint)CustomCodeSlots);
            for (int offset = 0; offset < CustomCodeSlots; offset++)
            {
                int slot = (start + offset) % CustomCodeSlots;
                if (_codeToType[slot] == null)
                {
                    code = (byte)(FirstCustomCode + slot);
                    _codeToType[slot] = batteryType;
                    _typeToCode[batteryType] = code;
                    return true;
                }
            }

            code = 0;
            return false;
        }

        internal static CustomBatteryCompatMode EvaluatePeerMode(
            bool transpilerFoundBatteryTryParse,
            bool foreignPatchOnSync,
            bool foreignPatchOnDoBattery)
        {
            if (!transpilerFoundBatteryTryParse)
                return CustomBatteryCompatMode.YieldToPeer;

            if (foreignPatchOnSync && foreignPatchOnDoBattery)
                return CustomBatteryCompatMode.YieldToPeer;

            if (foreignPatchOnDoBattery)
                return CustomBatteryCompatMode.CooperatingDoBattery;

            return CustomBatteryCompatMode.Standalone;
        }
    }
}
