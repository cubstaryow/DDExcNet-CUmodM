using System;
using System.IO;
using CUCharacterLib;

namespace DDEN.LoongNovaCharacter
{
    internal static partial class AppearanceTicks
    {
        private static bool _headReady;
        private static MedicalHead _medicalHead;

        internal static MedicalHead ResolveMedicalHead()
        {
            if (_headReady) return _medicalHead;
            _headReady = true;
            if (!string.IsNullOrEmpty(_externalDirectory))
            {
                try
                {
                    string dir = Path.Combine(_externalDirectory, "WoundView");
                    string outline = Path.Combine(dir, "headoutline.png");
                    string fill = Path.Combine(dir, "headMiddle.png");
                    if (File.Exists(outline) && File.Exists(fill) &&
                        LoadPair("medical.external.", File.ReadAllBytes(outline), File.ReadAllBytes(fill)))
                        return _medicalHead;
                }
                catch (Exception ex) { Traits.Log?.LogWarning("WoundView: " + ex.Message); }
            }

            // Exported from the dragon skin with SkinSync's front-facing medical silhouette algorithm.
            if (!LoadPair("medical.default.", ReadMask("headoutline"), ReadMask("headMiddle")))
                Traits.Log?.LogWarning("Dragonkin medical sprites unavailable, keeping stock head.");
            return _medicalHead;
        }

        private static bool LoadPair(string prefix, byte[] outline, byte[] fill)
        {
            if (!TryLoadBytes(prefix + "outline", outline, medical: true) ||
                !TryLoadBytes(prefix + "fill", fill, medical: true)) return false;
            _medicalHead = new MedicalHead(Sprites[prefix + "outline"], Sprites[prefix + "fill"], fitToStock: true);
            return true;
        }

        private static byte[] ReadMask(string name)
        {
            using var stream = typeof(AppearanceTicks).Assembly.GetManifestResourceStream(
                "DDEN.LoongNovaCharacter.assets.medical." + name + ".png");
            if (stream == null) return null;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
