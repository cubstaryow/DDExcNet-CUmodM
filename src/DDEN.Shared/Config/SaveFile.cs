using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace DDEN.Shared
{
    // Linked by SaveEditor as well, so it can still run against older Shared v1 binaries.
    internal static class SaveFile
    {
        internal static string Decode(byte[] compressed)
        {
            using var input = new MemoryStream(compressed, false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.ASCII);
            return reader.ReadToEnd();
        }

        internal static string Hash(byte[] data)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(data));
        }

        internal static bool Matches(string path, string expectedHash)
        {
            using var input = File.OpenRead(path);
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(input)) == expectedHash;
        }

        // A null expectation preserves SaveCodec.Write's unconditional create/replace API.
        internal static bool TryWrite(string path, byte[] data, string expectedHash, out string backup)
        {
            backup = null;
            string dir = Path.GetDirectoryName(path);
            if (expectedHash == null && !string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".cumod-tmp";
            var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output) output.Write(data, 0, data.Length);
                string previous = File.Exists(path) ? path + ".cumod.bak" : null;
                // Stage the compressed bytes first, then check for external saves immediately before replacement.
                if (expectedHash != null && (previous == null || !Matches(path, expectedHash))) return false;
                if (previous != null) File.Replace(tmp, path, previous, true);
                else File.Move(tmp, path);
                backup = previous;
                return true;
            }
            finally
            {
                // Never delete or truncate the original as a fallback.
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }
}
